using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;
using Xunit;

namespace Stemline.UiSmokeTests;

public sealed class GraphEditorUiTests
{
    public GraphEditorUiTests() => L.Language = AppLanguage.English;

    private static Task<CatalogResult> BuiltInCatalog(CancellationToken _) =>
        Task.FromResult(new CatalogResult(ModelCatalog.BuiltInModels, CatalogSource.Live, "Model list: 5 models (live from MVSep)."));

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "src", "Stemline.App"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Directory.GetCurrentDirectory();
    }

    [AvaloniaFact]
    public async Task GraphEditor_OpensLinearPreset_EditsValidatesUndoPaste_ConvertsAndSaves()
    {
        var temp = Path.Combine(Path.GetTempPath(), "stemline-graph-ui-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "out");
        Directory.CreateDirectory(outDir);
        try
        {
            var store = new SettingsStore(Path.Combine(temp, "config"), useDpapi: false);
            store.Save(new AppSettings { ApiKey = "stored-key-not-real", ServerId = "global", TimeoutSeconds = 60, OutputFolder = outDir });
            var api = new PreviewApi();
            var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")), _ => null, null, BuiltInCatalog);
            var window = new MainWindow { DataContext = vm, Width = 1920, Height = 1080 };
            window.Show();
            await vm.InitializeAsync();
            vm.OpenPresets();
            await vm.LoadCatalogAsync(false);
            Dispatcher.UIThread.RunJobs();

            // "Edit" lineer preseti eşdeğer grafiğe çevirip editörde açar.
            vm.EditPreset(vm.Presets[0]);
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(80);
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.IsGraphEditorOpen);
            Assert.True(vm.Editor.IsLinearConversion);
            Assert.Equal("Standard vocal chain", vm.Editor.PresetName);
            Assert.True(vm.Editor.Nodes.Count >= 4);
            Assert.True(vm.Editor.IsValid, vm.Editor.ValidationSummary);
            Assert.Contains(vm.Editor.Nodes, n => n.IsInput);
            Assert.Contains(vm.Editor.Nodes, n => n.IsAlgorithm);
            Assert.Contains(vm.Editor.Nodes, n => n.IsOutput);

            // Düğüm kartları görsel ağaçta ve tuvalde yerleşmiş olmalı.
            var presenters = window.GetVisualDescendants().OfType<ContentPresenter>()
                .Where(p => p.DataContext is GraphNodeViewModel).ToList();
            Assert.True(presenters.Count >= 4, $"node presenters: {presenters.Count}");
            Assert.All(presenters, p => Assert.True(p.Bounds.Width > 100, $"node presenter bounds: {p.Bounds}"));

            // Ekran görüntüsü.
            var artifacts = Path.Combine(FindRepoRoot(), "artifacts");
            Directory.CreateDirectory(artifacts);
            Dispatcher.UIThread.RunJobs();
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-graph-editor.png"));

            // Düğüm ekle / sil / geri al / ileri al.
            var before = vm.Editor.Nodes.Count;
            var added = vm.Editor.AddNode(GraphNodeType.Algorithm, 420, 420);
            Assert.Equal(before + 1, vm.Editor.Nodes.Count);
            Assert.Contains("not connected", vm.Editor.ValidationSummary, StringComparison.OrdinalIgnoreCase);
            Assert.False(vm.SaveEditor());

            vm.Editor.SelectOnly(added);
            Assert.True(vm.Editor.DeleteSelection());
            Assert.Equal(before, vm.Editor.Nodes.Count);
            vm.Editor.Undo();
            Assert.Contains(vm.Editor.Nodes, n => n.Id == added.Id);
            vm.Editor.Redo();
            Assert.DoesNotContain(vm.Editor.Nodes, n => n.Id == added.Id);

            // Ensemble sınırları, ağırlık toplamı ve kopyala/yapıştır.
            var ensemble = vm.Editor.AddNode(GraphNodeType.Ensemble, 600, 500);
            Assert.Equal("2", ensemble.InputsText);
            Assert.Equal("1 1", string.Join(" ", ensemble.Weights.Select(w => w.Text)));
            ensemble.Weights[0].Text = "3";
            Assert.Contains("4", ensemble.WeightTotalText);
            ensemble.Weights[0].Text = "x";
            Assert.True(ensemble.WeightInvalid);
            ensemble.RemoveInput();
            Assert.Equal("2", ensemble.InputsText);
            vm.Editor.SelectOnly(ensemble);
            vm.Editor.CopySelection();
            Assert.True(vm.Editor.Paste());
            Assert.Equal(before + 2, vm.Editor.Nodes.Count);
            Dispatcher.UIThread.RunJobs();

            // Lineer preseti grafiğe çevirme onayı bir kez sorulur.
            vm.Editor.Undo();
            vm.Editor.Undo();
            vm.Editor.Undo();
            vm.Editor.Undo();
            Assert.True(vm.Editor.IsValid, vm.Editor.ValidationSummary);
            Assert.True(vm.SaveEditor());
            Assert.True(vm.Editor.ShowConvertConfirm);
            vm.EditorConfirmConvert();
            Dispatcher.UIThread.RunJobs();

            Assert.False(vm.IsGraphEditorOpen);
            Assert.True(vm.SelectedPreset!.IsGraph);
            Assert.Empty(vm.SelectedPreset.Preset.Steps);
            Assert.NotNull(vm.SelectedPreset.Preset.Graph);
            var persisted = new PresetStore(store.DirectoryPath, "presets.json").Load();
            Assert.True(persisted.Presets[0].IsGraphPreset);

            // Grafik presetini yeniden aç, bozuk etiketi doğrula, kaydetmeden kapatma onayı.
            vm.EditPreset(vm.Presets[0]);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.Editor.IsLinearConversion);
            var outputs = vm.Editor.Nodes.Where(n => n.IsOutput).ToList();
            Assert.True(outputs.Count >= 2);
            outputs[1].LabelText = outputs[0].LabelText;
            Assert.False(vm.Editor.IsValid);
            Assert.True(outputs[1].HasError);
            Assert.False(vm.SaveEditor());
            outputs[1].LabelText = "instrumental";
            Assert.True(vm.Editor.IsValid);

            vm.EditorRequestClose();
            Assert.True(vm.Editor.ShowCloseConfirm);
            vm.EditorDiscardAndClose();
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.IsGraphEditorOpen);
            Assert.True(vm.IsPresetsOpen);

            window.Close();
        }
        finally
        {
            L.Language = AppLanguage.English;
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
