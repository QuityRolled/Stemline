using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Stemline.App.ViewModels;
using Stemline.App.Views;
using Stemline.Core;
using Xunit;

namespace Stemline.UiSmokeTests;

public sealed class PresetUiTests
{
    public PresetUiTests() => L.Language = AppLanguage.English;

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

    private static (MainViewModel Vm, SettingsStore Store, string Temp, string Out) CreateVm()
    {
        var temp = Path.Combine(Path.GetTempPath(), "stemline-preset-ui-" + Guid.NewGuid().ToString("N"));
        var outDir = Path.Combine(temp, "out");
        Directory.CreateDirectory(outDir);
        var store = new SettingsStore(Path.Combine(temp, "config"), useDpapi: false);
        store.Save(new AppSettings { ApiKey = "stored-key-not-real", ServerId = "global", TimeoutSeconds = 60, OutputFolder = outDir });
        var api = new PreviewApi();
        var vm = new MainViewModel(store, api, new PipelineRunner(api, Path.Combine(temp, "work")), _ => null, null, BuiltInCatalog);
        return (vm, store, temp, outDir);
    }

    [AvaloniaFact]
    public async Task PresetManager_BuildsSavesCopiesImportsExports_AndShowsCatalogStatus()
    {
        var (vm, store, temp, _) = CreateVm();
        try
        {
            var window = new MainWindow { DataContext = vm, Width = 1920, Height = 1080 };
            window.Show();
            await vm.InitializeAsync();
            Dispatcher.UIThread.RunJobs();

            // Varsayılan preset yüklü.
            Assert.Single(vm.Presets);
            Assert.NotNull(vm.SelectedPreset);
            Assert.Equal(9, vm.Slots.Count);
            Assert.Equal("Standard vocal chain", vm.Slots[0].Label);

            vm.OpenPresets();
            await vm.LoadCatalogAsync(false);
            Dispatcher.UIThread.RunJobs();
            Dispatcher.UIThread.RunJobs();

            Assert.True(vm.IsPresetsOpen);
            Assert.Contains("live", vm.CatalogStatus, StringComparison.OrdinalIgnoreCase);
            Assert.True(vm.CatalogGroups.Count > 2);
            Assert.NotEmpty(vm.FilteredModels);

            // Yeni preset: Demucs4 HT (FLAC) → DeEffect (WAV)
            vm.NewPresetDraft();
            vm.DraftName = "My custom chain";
            vm.SelectedGroup = vm.CatalogGroups.First(g => g.Key == "vocal");
            vm.SelectedModel = vm.FilteredModels.First(m => m.RenderId == 20);
            Assert.Single(vm.OptionFields);
            vm.OptionFields[0].SelectedChoice = vm.OptionFields[0].Choices.First(c => c.Key == "1");
            vm.SelectedStepFormat = vm.StepFormats.First(f => f.Value == 2);
            vm.AddDraftStep();
            Dispatcher.UIThread.RunJobs();
            Assert.Single(vm.DraftSteps);
            Assert.Contains("FLAC", vm.DraftSteps[0].Detail);
            Assert.Contains("add_opt1=1", vm.DraftSteps[0].Detail);

            vm.SelectedModel = vm.FilteredModels.First(m => m.RenderId == 138);
            vm.SelectedStepFormat = vm.StepFormats.First(f => f.Value == 1);
            vm.AddDraftStep();
            vm.MoveDraftStep(1, -1);
            vm.MoveDraftStep(0, 1);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, vm.DraftSteps.Count);

            Assert.True(vm.SaveDraftAsNew());
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, vm.Presets.Count);
            Assert.Equal("My custom chain", vm.SelectedPreset!.Name);
            Assert.Equal(2, vm.SelectedPreset.Preset.Steps.Count);
            Assert.Equal(2, vm.SelectedPreset.Preset.Steps[0].OutputFormat);
            Assert.Equal("1", vm.SelectedPreset.Preset.Steps[0].Options["add_opt1"]);

            // Kalıcılık.
            var persisted = new PresetStore(store.DirectoryPath, "presets.json").Load();
            Assert.Contains(persisted.Presets, p => p.Name == "My custom chain");

            // Slot atama.
            var customId = vm.SelectedPreset.Preset.Id;
            vm.SelectedSlotChoice = vm.SlotChoices.First(c => c.Index == 3);
            Assert.Equal("My custom chain", vm.Slots[2].Label);
            var persisted2 = new PresetStore(store.DirectoryPath, "presets.json").Load();
            Assert.Equal(customId, PresetStore.SlotPreset(persisted2, 2)?.Id);

            // Kopyala, sonra kopyayı sil.
            vm.CopySelectedPreset();
            Assert.Equal(3, vm.Presets.Count);
            Assert.Contains("copy", vm.SelectedPreset!.Name, StringComparison.OrdinalIgnoreCase);
            vm.DeleteSelectedPreset();
            Assert.Equal(2, vm.Presets.Count);

            // Dışa aktar / içe aktar.
            var exported = Path.Combine(temp, "export.stemline-preset.json");
            vm.SelectedPreset = vm.Presets.First(p => p.Name == "My custom chain");
            vm.ExportSelectedPreset(exported);
            Assert.True(File.Exists(exported));
            var exportedText = File.ReadAllText(exported);
            Assert.Contains("\"graph\"", exportedText);
            Assert.Contains("\"render_id\": 20", exportedText);
            vm.ImportPresetFromFile(exported);
            Assert.Equal(3, vm.Presets.Count);
            Assert.True(vm.SelectedPreset!.Name.StartsWith("My custom chain", StringComparison.Ordinal));
            Assert.True(vm.SelectedPreset.IsGraph);
            Assert.True(vm.DraftIsGraph);
            Assert.False(vm.ShowDraftSteps);
            Assert.Equal(2, vm.SelectedPreset.Preset.Graph!.AlgorithmNodes.Count());

            // Bozuk dosya anlaşılır hata verir.
            var broken = Path.Combine(temp, "broken.json");
            File.WriteAllText(broken, "{ this is not json");
            vm.ImportPresetFromFile(broken);
            Assert.False(string.IsNullOrWhiteSpace(vm.PresetError));
            Assert.Equal(3, vm.Presets.Count);

            // MVSep grafiği içe aktarma (paralel dallar + ensemble).
            const string mvsepGraph = """
            {
              "name": "MVSep graph sample",
              "graph": {
                "version": 1,
                "nodes": {
                  "n1": { "type": "input", "pos": [40, 200], "params": {} },
                  "n2": { "type": "algorithm", "pos": [320, 80], "params": { "render_id": 20, "options": { "model_type": "0" } } },
                  "n3": { "type": "ensemble", "pos": [680, 180], "params": { "inputs": 2, "weights": "1 1", "mode": "avg_wave" } },
                  "n4": { "type": "output", "pos": [960, 180], "params": { "label": "vocals" } }
                },
                "edges": [
                  { "from": ["n1", "out"], "to": ["n2", "in"] },
                  { "from": ["n1", "out"], "to": ["n3", "in2"] },
                  { "from": ["n2", "vocals"], "to": ["n3", "in1"] },
                  { "from": ["n3", "out"], "to": ["n4", "in"] }
                ]
              }
            }
            """;
            Assert.True(vm.ImportPresetFromText(mvsepGraph));
            Assert.True(vm.SelectedPreset!.IsGraph);
            Assert.Contains("1 algorithms", vm.SelectedPreset.Detail);
            Assert.Contains("MVSep graph", vm.DraftGraphText);
            Assert.False(vm.ShowDraftSteps);
            var graphExport = Path.Combine(temp, "mvsep-export.json");
            vm.ExportSelectedPreset(graphExport);
            var graphExportText = File.ReadAllText(graphExport);
            Assert.Contains("\"weights\": \"1 1\"", graphExportText);
            Assert.Contains("\"label\": \"vocals\"", graphExportText);
            Assert.DoesNotContain("not documented", vm.Loc.PresetMvsepImportHelp, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("not publicly documented", vm.Loc.PresetMvsepImportHelp, StringComparison.OrdinalIgnoreCase);

            // MVSep bağlantısı ile içe aktarma (preset_id referansı).
            Assert.True(vm.ImportPresetFromText("https://mvsep.com/presets?load=1628"));
            Assert.True(vm.SelectedPreset!.IsMvsep);
            Assert.Contains("1628", vm.SelectedPreset.Detail);
            Assert.True(vm.DraftIsMvsep);
            Assert.False(vm.ShowDraftSteps);

            // Ekran görüntüsü için yerel preset'i seç.
            vm.SelectedPreset = vm.Presets.First(p => p.Name == "My custom chain");
            Dispatcher.UIThread.RunJobs();

            var artifacts = Path.Combine(FindRepoRoot(), "artifacts");
            Directory.CreateDirectory(artifacts);
            var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            frame!.Save(Path.Combine(artifacts, "ui-presets.png"));
            Assert.Equal(1920, frame.PixelSize.Width);
            Assert.Equal(1080, frame.PixelSize.Height);

            // İkinci dilde de metinler yenilenir.
            vm.SelectedLanguage = vm.Languages.First(l => l.Code == "tr");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Presetler", vm.Loc.PresetsButton);
            Assert.Equal("Yeni kaydet", vm.Loc.PresetSaveNew);

            window.Close();
        }
        finally
        {
            L.Language = AppLanguage.English;
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }

    [AvaloniaFact]
    public async Task Slot_Click_AssignsWhenEmpty_AndRunsAssignedPreset()
    {
        var (vm, _, temp, _) = CreateVm();
        try
        {
            await vm.InitializeAsync();

            // Yeni 2 adımlı preset oluştur ve 1. slota ata.
            vm.NewPresetDraft();
            vm.DraftName = "Slot chain";
            vm.SelectedModel = vm.FilteredModels.FirstOrDefault(m => m.RenderId == 20);
            if (vm.SelectedModel == null)
            {
                await vm.LoadCatalogAsync(false);
                vm.SelectedModel = vm.FilteredModels.First(m => m.RenderId == 20);
            }
            vm.AddDraftStep();
            vm.SelectedModel = vm.FilteredModels.First(m => m.RenderId == 138);
            vm.AddDraftStep();
            Assert.True(vm.SaveDraftAsNew());
            Assert.Equal("Slot chain", vm.SelectedPreset!.Name);

            // Boş slota tıklamak seçili preset'i atar.
            await vm.TriggerSlotAsync(1);
            Assert.Equal("Slot chain", vm.Slots[1].Label);
            Assert.Null(vm.Songs.FirstOrDefault());

            // Dolu slota tıklamak çalıştırır; sahte API iş oluşturmada hata verir ama preset kullanılır.
            var song = Path.Combine(temp, "song.mp3");
            File.WriteAllBytes(song, [1, 2, 3, 4]);
            vm.AddFiles([song]);
            await vm.TriggerSlotAsync(0);
            Assert.False(vm.IsRunning);
            Assert.Equal(SongRunState.Error, vm.Songs[0].Status);
            Assert.Contains("Preset: Standard vocal chain", vm.LogText);
            Assert.Contains("Stopped at Demucs4 HT", vm.LogText);
        }
        finally
        {
            try { Directory.Delete(temp, recursive: true); } catch { }
        }
    }
}
