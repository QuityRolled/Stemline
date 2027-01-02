using System.Collections.ObjectModel;
using Avalonia.Media;
using Avalonia.Threading;
using Stemline.Core;

namespace Stemline.App.ViewModels;

public sealed class SlotViewModel : ObservableObject
{
    private static readonly IBrush FilledBackground = new SolidColorBrush(Color.Parse("#132f4a"));
    private static readonly IBrush FilledBorder = new SolidColorBrush(Color.Parse("#3FA9FF"));
    private static readonly IBrush EmptyBackground = new SolidColorBrush(Color.Parse("#141b2c"));
    private static readonly IBrush EmptyBorder = new SolidColorBrush(Color.Parse("#26314c"));

    public SlotViewModel(int index)
    {
        Index = index;
        _label = "—";
    }

    private string _label;
    public int Index { get; }
    public int Number => Index + 1;
    public bool HasPreset { get; private set; }
    public string Label { get => _label; private set => SetProperty(ref _label, value); }
    public IBrush Background => HasPreset ? FilledBackground : EmptyBackground;
    public IBrush BorderBrush => HasPreset ? FilledBorder : EmptyBorder;
    public string SlotTip => HasPreset ? L.F("SlotRunTip", Number, Label) : L.F("SlotEmptyTip", Number);

    public void Update(string? presetName)
    {
        HasPreset = !string.IsNullOrWhiteSpace(presetName);
        Label = HasPreset ? presetName! : "—";
        OnPropertyChanged(nameof(HasPreset));
        OnPropertyChanged(nameof(Background));
        OnPropertyChanged(nameof(BorderBrush));
        OnPropertyChanged(nameof(SlotTip));
    }
}

public sealed class PresetItemViewModel
{
    public PresetItemViewModel(Preset preset) => Preset = preset;
    public Preset Preset { get; }
    public string Name => Preset.Name;
    public bool IsMvsep => Preset.IsMvsepPreset;
    public bool IsGraph => Preset.IsGraphPreset;
    public bool CanEdit => !Preset.IsMvsepPreset;
    public string Detail => Preset.IsGraphPreset
        ? L.F("PresetGraphDetail", Preset.Graph!.AlgorithmNodes.Count(), Preset.Graph.OutputNodes.Count())
        : Preset.IsMvsepPreset
            ? L.F("PresetMvsepBadge", Preset.MvsepPresetId)
            : L.F("PresetStepsCount", Preset.Steps.Count);
    public string StepsText => Preset.IsGraphPreset
        ? PresetGraphSummary(Preset.Graph!)
        : string.Join(" → ", Preset.Steps.Select(s => string.IsNullOrWhiteSpace(s.ModelName) ? $"Model {s.ModelId}" : s.ModelName));

    public static string PresetGraphSummary(PresetGraph graph) => L.F("PresetGraphSummary",
        graph.Nodes.Count(n => n.Type == GraphNodeType.Input),
        graph.AlgorithmNodes.Count(),
        graph.EnsembleNodes.Count(),
        graph.OutputNodes.Count());
}

public sealed class StepRowViewModel
{
    public StepRowViewModel(int index, PresetStep step)
    {
        Index = index;
        Number = $"{index + 1:00}";
        Title = string.IsNullOrWhiteSpace(step.ModelName) ? $"Model {step.ModelId}" : step.ModelName;
        var options = step.Options.Count == 0 ? "" : " · " + string.Join(", ", step.Options.Select(kv => $"{kv.Key}={kv.Value}"));
        var format = step.OutputFormat == 2 ? "FLAC 16-bit" : "WAV 16-bit";
        Detail = $"sep_type {step.ModelId} · {format}{options}";
    }

    public int Index { get; }
    public string Number { get; }
    public string Title { get; }
    public string Detail { get; }
}

public sealed record GroupChoice(string Key, string Label);
public sealed record FormatChoice(int Value, string Label);
public sealed record OptionChoice(string Key, string Label);
public sealed record SlotChoice(int Index, string Label);

public sealed class OptionFieldViewModel : ObservableObject
{
    public OptionFieldViewModel(AlgorithmField field)
    {
        FieldName = field.Name;
        Label = field.Text;
        IsFreeText = !field.HasOptions;
        if (!IsFreeText)
        {
            foreach (var kv in field.Options)
                Choices.Add(new OptionChoice(kv.Key, $"{kv.Key} – {kv.Value}"));
            _selectedChoice = Choices.FirstOrDefault(c => c.Key == field.DefaultKey) ?? Choices.FirstOrDefault();
        }
    }

    public string FieldName { get; }
    public string Label { get; }
    public bool IsFreeText { get; }
    public ObservableCollection<OptionChoice> Choices { get; } = [];

    private OptionChoice? _selectedChoice;
    public OptionChoice? SelectedChoice
    {
        get => _selectedChoice;
        set => SetProperty(ref _selectedChoice, value);
    }

    private string _freeText = "";
    public string FreeText
    {
        get => _freeText;
        set => SetProperty(ref _freeText, value ?? "");
    }

    public string Value => IsFreeText ? FreeText.Trim() : SelectedChoice?.Key ?? "";
}

public sealed partial class MainViewModel
{
    private PresetLibrary _library = new();
    private IReadOnlyList<AlgorithmModel> _allModels = [];
    private List<string> _activeStageIds = Chain.Steps.Select(s => s.Id).ToList();
    private bool _loadingDraft;
    private bool _catalogLoaded;
    private bool _isCatalogLoading;
    private bool _isPresetsOpen;
    private string _catalogStatus = "";
    private string _presetError = "";
    private string _draftName = "";
    private bool _draftIsMvsep;
    private string _draftMvsepText = "";
    private bool _draftIsGraph;
    private string _draftGraphText = "";
    private PresetItemViewModel? _selectedPreset;
    private PresetItemViewModel? _draftSource;
    private GroupChoice? _selectedGroup;
    private AlgorithmModel? _selectedModel;
    private FormatChoice? _selectedStepFormat;
    private SlotChoice? _selectedSlotChoice;
    private bool _isGraphEditorOpen;
    private string? _editorPresetId;
    private bool _editorFromLinear;

    public GraphEditorViewModel Editor { get; } = new();

    public bool IsGraphEditorOpen
    {
        get => _isGraphEditorOpen;
        private set => SetProperty(ref _isGraphEditorOpen, value);
    }

    // ------------------------------------------------------------------
    // Başlangıç
    // ------------------------------------------------------------------

    private void InitializePresetState()
    {
        for (var i = 0; i < PresetStore.SlotCount; i++) Slots.Add(new SlotViewModel(i));
        SlotChoices.Add(new SlotChoice(0, L.T("PresetNoSlot")));
        for (var i = 0; i < PresetStore.SlotCount; i++) SlotChoices.Add(new SlotChoice(i + 1, L.F("PresetSlotN", i + 1)));
        _selectedSlotChoice = SlotChoices[0];
        StepFormats.Add(new FormatChoice(1, L.T("PresetFormatWav")));
        StepFormats.Add(new FormatChoice(2, L.T("PresetFormatFlac")));
        _selectedStepFormat = StepFormats[0];
    }

    private void LoadPresetLibraryOnStartup()
    {
        _library = _presetStore.Load(msg => AppendLog(msg));
        var preferId = PresetStore.SlotPreset(_library, 0)?.Id ?? _library.Presets.FirstOrDefault()?.Id;
        RebuildPresetList(preferId);
    }

    private void SavePresetLibraryQuietly()
    {
        try
        {
            _presetStore.Save(_library);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppendLog("⚠ " + L.F("PresetSaveFailed", ex.Message));
        }
    }

    // ------------------------------------------------------------------
    // Özellikler
    // ------------------------------------------------------------------

    public ObservableCollection<PresetItemViewModel> Presets { get; } = [];
    public ObservableCollection<SlotViewModel> Slots { get; } = [];
    public ObservableCollection<GroupChoice> CatalogGroups { get; } = [];
    public ObservableCollection<AlgorithmModel> FilteredModels { get; } = [];
    public ObservableCollection<OptionFieldViewModel> OptionFields { get; } = [];
    public ObservableCollection<StepRowViewModel> DraftSteps { get; } = [];
    public ObservableCollection<FormatChoice> StepFormats { get; } = [];
    public ObservableCollection<SlotChoice> SlotChoices { get; } = [];

    public bool CanEditPresets => !IsRunning;
    public bool IsNotRunningForPresets => !IsRunning;

    public PresetItemViewModel? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (ReferenceEquals(_selectedPreset, value)) return;
            _selectedPreset = value;
            OnPropertyChanged();
            LoadDraft(_selectedPreset?.Preset);
            UpdateActivePreset();
        }
    }

    public bool IsPresetsOpen
    {
        get => _isPresetsOpen;
        private set => SetProperty(ref _isPresetsOpen, value);
    }

    public string CatalogStatus
    {
        get => _catalogStatus;
        private set => SetProperty(ref _catalogStatus, value ?? "");
    }

    public bool IsCatalogLoading
    {
        get => _isCatalogLoading;
        private set
        {
            if (!SetProperty(ref _isCatalogLoading, value)) return;
            OnPropertyChanged(nameof(CanRefreshCatalog));
            OnPropertyChanged(nameof(CatalogButtonText));
        }
    }

    public bool CanRefreshCatalog => !_isCatalogLoading;
    public string CatalogButtonText => _isCatalogLoading ? "…" : L.T("CatalogRefresh");

    public GroupChoice? SelectedGroup
    {
        get => _selectedGroup;
        set
        {
            if (!SetProperty(ref _selectedGroup, value)) return;
            RefreshFilteredModels();
        }
    }

    public AlgorithmModel? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (!SetProperty(ref _selectedModel, value)) return;
            BuildOptionFields(value);
        }
    }

    public FormatChoice? SelectedStepFormat
    {
        get => _selectedStepFormat;
        set => SetProperty(ref _selectedStepFormat, value);
    }

    public string DraftName
    {
        get => _draftName;
        set => SetProperty(ref _draftName, value ?? "");
    }

    public bool DraftIsMvsep
    {
        get => _draftIsMvsep;
        private set
        {
            if (!SetProperty(ref _draftIsMvsep, value)) return;
            OnPropertyChanged(nameof(ShowDraftSteps));
            OnPropertyChanged(nameof(ShowDraftStepEditor));
        }
    }

    public bool DraftIsGraph
    {
        get => _draftIsGraph;
        private set
        {
            if (!SetProperty(ref _draftIsGraph, value)) return;
            OnPropertyChanged(nameof(ShowDraftSteps));
            OnPropertyChanged(nameof(ShowDraftStepEditor));
        }
    }

    public string DraftGraphText
    {
        get => _draftGraphText;
        private set => SetProperty(ref _draftGraphText, value ?? "");
    }

    public bool ShowDraftSteps => !_draftIsMvsep && !_draftIsGraph;
    public bool ShowDraftStepEditor => !_draftIsMvsep && !_draftIsGraph;
    public bool HasDraftSteps => DraftSteps.Count > 0;
    public bool HasNoDraftSteps => DraftSteps.Count == 0;

    public string DraftMvsepText
    {
        get => _draftMvsepText;
        private set => SetProperty(ref _draftMvsepText, value ?? "");
    }

    public string PresetError
    {
        get => _presetError;
        private set
        {
            if (!SetProperty(ref _presetError, value ?? "")) return;
            OnPropertyChanged(nameof(HasPresetError));
        }
    }

    public bool HasPresetError => !string.IsNullOrEmpty(_presetError);

    public SlotChoice? SelectedSlotChoice
    {
        get => _selectedSlotChoice;
        set
        {
            if (!SetProperty(ref _selectedSlotChoice, value) || value == null) return;
            if (_loadingDraft || _selectedPreset == null) return;
            if (value.Index <= 0)
            {
                for (var i = 0; i < _library.Slots.Count; i++)
                    if (_library.Slots[i] == _selectedPreset.Preset.Id)
                        PresetStore.AssignSlot(_library, i, null);
            }
            else
            {
                PresetStore.AssignSlot(_library, value.Index - 1, _selectedPreset.Preset.Id);
                AppendLog(L.F("SlotAssigned", value.Index, _selectedPreset.Name));
            }
            SavePresetLibraryQuietly();
            RefreshSlots();
        }
    }

    // ------------------------------------------------------------------
    // Açma / kapatma
    // ------------------------------------------------------------------

    public void OpenPresets()
    {
        if (IsRunning) return;
        IsSettingsOpen = false;
        IsPathOpen = false;
        IsAboutOpen = false;
        IsPresetsOpen = true;
        IsOverlayOpen = true;
        CloseUpdatePrompt();
        PresetError = "";
        LoadDraft(SelectedPreset?.Preset);
        if (!_catalogLoaded) _ = LoadCatalogAsync(force: false);
    }

    public async Task LoadCatalogAsync(bool force)
    {
        if (IsCatalogLoading) return;
        if (_catalogLoaded && !force) return;
        IsCatalogLoading = true;
        CatalogStatus = L.T("CatalogLoading");
        CatalogResult? result = null;
        try
        {
            result = await _catalogLoader(CancellationToken.None);
        }
        catch (Exception ex)
        {
            result = CatalogResult.BuiltIn(L.F("CatalogBuiltIn", ModelCatalog.BuiltInModels.Count, ex.Message));
        }

        await RunOnUiAsync(() =>
        {
            result ??= CatalogResult.BuiltIn(L.F("CatalogBuiltIn", ModelCatalog.BuiltInModels.Count, "?"));
            _catalogLoaded = true;
            ApplyCatalog(result);
            CatalogStatus = result.Message;
            AppendLog(result.Message);
            IsCatalogLoading = false;
        });
    }

    private void ApplyCatalog(CatalogResult result)
    {
        var active = result.Models.Where(m => m.IsActive).ToList();
        _allModels = active.Count > 0 ? active : result.Models.ToList();

        var previousKey = _selectedGroup?.Key ?? "all";
        CatalogGroups.Clear();
        CatalogGroups.Add(new GroupChoice("all", L.T("ModelGroup.all")));
        var present = _allModels.Select(m => m.CategoryKey).Distinct().ToList();
        foreach (var key in ModelCatalog.CategoryOrder.Where(present.Contains))
            CatalogGroups.Add(new GroupChoice(key, L.T("ModelGroup." + key)));
        _selectedGroup = CatalogGroups.FirstOrDefault(g => g.Key == previousKey) ?? CatalogGroups[0];
        OnPropertyChanged(nameof(SelectedGroup));
        RefreshFilteredModels();
    }

    private void RefreshFilteredModels()
    {
        var key = _selectedGroup?.Key ?? "all";
        var previousId = _selectedModel?.RenderId;
        FilteredModels.Clear();
        foreach (var model in _allModels.Where(m => key == "all" || m.CategoryKey == key).OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
            FilteredModels.Add(model);
        SelectedModel = FilteredModels.FirstOrDefault(m => m.RenderId == previousId) ?? FilteredModels.FirstOrDefault();
    }

    private void BuildOptionFields(AlgorithmModel? model)
    {
        OptionFields.Clear();
        if (model == null) return;
        foreach (var field in model.Fields)
            OptionFields.Add(new OptionFieldViewModel(field));
    }

    // ------------------------------------------------------------------
    // Seçili preset ve görselleştirme
    // ------------------------------------------------------------------

    private void RebuildPresetList(string? selectId)
    {
        var previousId = selectId ?? SelectedPreset?.Preset.Id;
        Presets.Clear();
        foreach (var preset in _library.Presets)
            Presets.Add(new PresetItemViewModel(preset));
        var selected = Presets.FirstOrDefault(p => p.Preset.Id == previousId) ?? Presets.FirstOrDefault();
        _selectedPreset = selected;
        OnPropertyChanged(nameof(SelectedPreset));
        RefreshSlots();
        LoadDraft(selected?.Preset);
        UpdateActivePreset();
    }

    private void RefreshSlots()
    {
        for (var i = 0; i < Slots.Count; i++)
            Slots[i].Update(PresetStore.SlotPreset(_library, i)?.Name);
    }

    private void UpdateActivePreset()
    {
        var preset = _selectedPreset?.Preset;
        _activeStageIds = preset == null
            ? Chain.Steps.Select(s => s.Id).ToList()
            : SongCheckpoint.StepIds(preset);
        if (!IsRunning)
        {
            foreach (var song in Songs)
                song.ConfigureSteps(_activeStageIds.Select((_, i) => $"Step {i + 1}").ToList());
        }
        UpdatePipelineNodes();
        UpdatePipeline();
    }

    private void UpdatePipelineNodes()
    {
        var preset = _selectedPreset?.Preset;
        if (preset != null && preset.Graph != null)
        {
            var graph = preset.Graph;
            var algos = graph.AlgorithmNodes.ToList();
            string AlgoName(int i) => i < algos.Count
                ? (string.IsNullOrWhiteSpace(algos[i].ModelName) ? $"Model {algos[i].RenderId}" : algos[i].ModelName)
                : "—";
            var last = Math.Max(0, algos.Count - 1);
            DemucsNode.SetTexts(AlgoName(0), L.T("NodeDemucsSubtitle"), L.F("NodeStepBadge", 1));
            DeEffectNode.SetTexts(AlgoName(1), AlgoName(1) == "—" ? "" : L.T("NodeDeEffectSubtitle"), L.F("NodeStepBadge", algos.Count > 1 ? 2 : 0));
            CleanNode.SetTexts(AlgoName(last), AlgoName(last) == "—" ? L.T("NodeCleanSubtitle") : L.F("PresetGraphDetail", algos.Count, graph.OutputNodes.Count()), L.F("NodeStepBadge", last + 1));
        }
        else if (preset == null || preset.IsMvsepPreset)
        {
            var title = preset == null ? L.T("AppTitle") : L.F("PresetMvsepBadge", preset.MvsepPresetId);
            DemucsNode.SetTexts(title, L.T("PipelineCaption"), L.F("NodeStepBadge", 1));
            DeEffectNode.SetTexts("—", "", L.F("NodeStepBadge", 2));
            CleanNode.SetTexts("—", "", L.F("NodeStepBadge", 3));
        }
        else
        {
            var steps = preset.Steps;
            string Name(int i) => i < steps.Count
                ? (string.IsNullOrWhiteSpace(steps[i].ModelName) ? $"Model {steps[i].ModelId}" : steps[i].ModelName)
                : "—";
            var last = Math.Max(0, steps.Count - 1);
            DemucsNode.SetTexts(Name(0), L.T("NodeDemucsSubtitle"), L.F("NodeStepBadge", 1));
            DeEffectNode.SetTexts(Name(1), Name(1) == "—" ? "" : L.T("NodeDeEffectSubtitle"), L.F("NodeStepBadge", steps.Count > 1 ? 2 : 0));
            CleanNode.SetTexts(Name(last), steps.Count > 2 ? Name(last) : L.T("NodeCleanSubtitle"), L.F("NodeStepBadge", last + 1));
        }
    }

    private void RefreshPresetLocalization()
    {
        var slotChoices = SlotChoices.Select(c => c.Index).ToList();
        _loadingDraft = true;
        SlotChoices.Clear();
        SlotChoices.Add(new SlotChoice(0, L.T("PresetNoSlot")));
        for (var i = 0; i < PresetStore.SlotCount; i++) SlotChoices.Add(new SlotChoice(i + 1, L.F("PresetSlotN", i + 1)));
        var selectedIndex = _selectedSlotChoice?.Index ?? 0;
        _selectedSlotChoice = SlotChoices.FirstOrDefault(c => c.Index == selectedIndex) ?? SlotChoices[0];
        OnPropertyChanged(nameof(SelectedSlotChoice));
        _loadingDraft = false;

        StepFormats.Clear();
        StepFormats.Add(new FormatChoice(1, L.T("PresetFormatWav")));
        StepFormats.Add(new FormatChoice(2, L.T("PresetFormatFlac")));
        var formatValue = _selectedStepFormat?.Value ?? 1;
        _selectedStepFormat = StepFormats.FirstOrDefault(f => f.Value == formatValue) ?? StepFormats[0];
        OnPropertyChanged(nameof(SelectedStepFormat));

        var groupKey = _selectedGroup?.Key ?? "all";
        CatalogGroups.Clear();
        CatalogGroups.Add(new GroupChoice("all", L.T("ModelGroup.all")));
        if (_allModels.Count > 0)
        {
            var present = _allModels.Select(m => m.CategoryKey).Distinct().ToList();
            foreach (var key in ModelCatalog.CategoryOrder.Where(present.Contains))
                CatalogGroups.Add(new GroupChoice(key, L.T("ModelGroup." + key)));
        }
        _selectedGroup = CatalogGroups.FirstOrDefault(g => g.Key == groupKey) ?? CatalogGroups.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedGroup));
        OnPropertyChanged(nameof(CatalogButtonText));

        var selectId = SelectedPreset?.Preset.Id;
        var draftName = DraftName;
        var draftSteps = DraftSteps.Select(s => s.Index).ToList();
        if (_library.Presets.Count > 0)
        {
            var previous = _selectedPreset;
            Presets.Clear();
            foreach (var preset in _library.Presets) Presets.Add(new PresetItemViewModel(preset));
            _selectedPreset = Presets.FirstOrDefault(p => p.Preset.Id == selectId) ?? Presets.FirstOrDefault();
            OnPropertyChanged(nameof(SelectedPreset));
            LoadDraft(_selectedPreset?.Preset);
        }
        RefreshSlots();
        UpdatePipelineNodes();
        if (Editor.Nodes.Count > 0) Editor.RefreshLocalization();
    }

    // ------------------------------------------------------------------
    // Taslak düzenleme
    // ------------------------------------------------------------------

    private void LoadDraft(Preset? preset)
    {
        _loadingDraft = true;
        _draftSource = preset == null ? null : new PresetItemViewModel(preset);
        DraftName = preset?.Name ?? "";
        DraftIsMvsep = preset?.IsMvsepPreset == true;
        DraftMvsepText = DraftIsMvsep ? L.F("PresetMvsepBadge", preset!.MvsepPresetId) + " · " + L.T("PresetMvsepHint") : "";
        DraftIsGraph = preset?.IsGraphPreset == true;
        DraftGraphText = DraftIsGraph
            ? L.F("PresetGraphBadge", preset!.Graph!.Nodes.Count) + " · " + PresetItemViewModel.PresetGraphSummary(preset.Graph!)
            : "";
        _draftStepsBuffer.Clear();
        if (preset != null && !preset.IsMvsepPreset && !preset.IsGraphPreset)
            _draftStepsBuffer.AddRange(preset.Steps.Select(s => s.Clone()));
        RebuildDraftStepRows();

        var slotIndex = preset == null ? 0 : PresetStore.SlotOf(_library, preset.Id) + 1;
        _selectedSlotChoice = SlotChoices.FirstOrDefault(c => c.Index == slotIndex) ?? SlotChoices.FirstOrDefault();
        OnPropertyChanged(nameof(SelectedSlotChoice));
        _loadingDraft = false;
    }

    private void RebuildDraftStepRows()
    {
        DraftSteps.Clear();
        for (var i = 0; i < _draftStepsBuffer.Count; i++)
            DraftSteps.Add(new StepRowViewModel(i, _draftStepsBuffer[i]));
        OnPropertyChanged(nameof(HasDraftSteps));
        OnPropertyChanged(nameof(HasNoDraftSteps));
    }

    private readonly List<PresetStep> _draftStepsBuffer = [];

    public void NewPresetDraft()
    {
        _selectedPreset = null;
        OnPropertyChanged(nameof(SelectedPreset));
        PresetError = "";
        _loadingDraft = true;
        _draftSource = null;
        DraftName = "";
        DraftIsMvsep = false;
        DraftMvsepText = "";
        DraftIsGraph = false;
        DraftGraphText = "";
        _draftStepsBuffer.Clear();
        RebuildDraftStepRows();
        _selectedSlotChoice = SlotChoices[0];
        OnPropertyChanged(nameof(SelectedSlotChoice));
        _loadingDraft = false;
        UpdateActivePreset();
    }

    public void AddDraftStep()
    {
        PresetError = "";
        if (SelectedModel == null)
        {
            PresetError = L.T("PresetErrNeedModel");
            return;
        }
        var options = new Dictionary<string, string>();
        foreach (var field in OptionFields)
        {
            var value = field.Value;
            if (value.Length > 0) options[field.FieldName] = value;
        }
        _draftStepsBuffer.Add(new PresetStep
        {
            ModelId = SelectedModel.RenderId,
            ModelName = SelectedModel.Name,
            Options = options,
            OutputFormat = SelectedStepFormat?.Value == 2 ? 2 : 1,
        });
        RebuildDraftStepRows();
    }

    public void RemoveDraftStep(int index)
    {
        if (index < 0 || index >= _draftStepsBuffer.Count) return;
        _draftStepsBuffer.RemoveAt(index);
        RebuildDraftStepRows();
        PresetError = "";
    }

    public void MoveDraftStep(int index, int delta)
    {
        var target = index + delta;
        if (index < 0 || index >= _draftStepsBuffer.Count || target < 0 || target >= _draftStepsBuffer.Count) return;
        (_draftStepsBuffer[index], _draftStepsBuffer[target]) = (_draftStepsBuffer[target], _draftStepsBuffer[index]);
        RebuildDraftStepRows();
    }

    public void SelectDraftPreset(PresetItemViewModel? item)
    {
        SelectedPreset = item;
        _draftStepsBuffer.Clear();
        PresetError = "";
        LoadDraft(item?.Preset);
    }

    public bool SaveDraftAsNew()
    {
        PresetError = "";
        var name = (DraftName ?? "").Trim();
        if (name.Length == 0) { PresetError = L.T("PresetErrNeedName"); return false; }
        if (_draftIsGraph && _draftSource?.Preset.Graph == null)
        {
            PresetError = L.T("PresetErrNeedSteps");
            return false;
        }
        var steps = _draftIsMvsep || _draftIsGraph ? new List<PresetStep>() : _draftStepsBuffer.Select(s => s.Clone()).ToList();
        if (!_draftIsMvsep && !_draftIsGraph && steps.Count == 0)
        {
            PresetError = L.T("PresetErrNeedSteps");
            return false;
        }

        var unique = name;
        if (_library.Presets.Any(p => string.Equals(p.Name, unique, StringComparison.OrdinalIgnoreCase)))
            unique = $"{name} ({_library.Presets.Count + 1})";
        var preset = _draftIsGraph
            ? PresetStore.AddGraph(_library, unique, _draftSource!.Preset.Graph!)
            : PresetStore.Add(_library, unique, steps);
        if (_draftIsMvsep && _draftSource?.Preset.MvsepPresetId != null)
            preset.MvsepPresetId = _draftSource.Preset.MvsepPresetId;
        SavePresetLibraryQuietly();
        _draftStepsBuffer.Clear();
        RebuildPresetList(preset.Id);
        AppendLog(L.F("PresetSaved", preset.Name));
        ShowInfo(L.F("PresetSaved", preset.Name), InfoKind.Success);
        return true;
    }

    public bool SaveDraftChanges()
    {
        PresetError = "";
        if (SelectedPreset == null) return SaveDraftAsNew();
        var preset = SelectedPreset.Preset;
        var name = (DraftName ?? "").Trim();
        if (name.Length == 0) { PresetError = L.T("PresetErrNeedName"); return false; }

        if (preset.IsMvsepPreset || preset.IsGraphPreset)
        {
            PresetStore.Rename(_library, preset.Id, name);
        }
        else
        {
            var steps = _draftStepsBuffer.Select(s => s.Clone()).ToList();
            if (steps.Count == 0) { PresetError = L.T("PresetErrNeedSteps"); return false; }
            PresetStore.Update(_library, preset.Id, name, steps);
        }
        SavePresetLibraryQuietly();
        _draftStepsBuffer.Clear();
        RebuildPresetList(preset.Id);
        AppendLog(L.F("PresetUpdatedMsg", name));
        ShowInfo(L.F("PresetUpdatedMsg", name), InfoKind.Success);
        return true;
    }

    // ------------------------------------------------------------------
    // Kayıtlı preset işlemleri
    // ------------------------------------------------------------------

    public void CopySelectedPreset()
    {
        if (SelectedPreset == null) return;
        PresetError = "";
        var copy = PresetStore.Duplicate(_library, SelectedPreset.Preset.Id);
        SavePresetLibraryQuietly();
        _draftStepsBuffer.Clear();
        RebuildPresetList(copy.Id);
        AppendLog(L.F("PresetCopiedMsg", copy.Name));
    }

    public void DeleteSelectedPreset()
    {
        if (SelectedPreset == null) return;
        PresetError = "";
        if (!PresetStore.Delete(_library, SelectedPreset.Preset.Id))
        {
            PresetError = L.T("PresetLastDelete");
            return;
        }
        SavePresetLibraryQuietly();
        _draftStepsBuffer.Clear();
        RebuildPresetList(_library.Presets.FirstOrDefault()?.Id);
        AppendLog(L.T("PresetDeletedMsg"));
    }

    public void MoveSelectedPreset(int delta)
    {
        if (SelectedPreset == null) return;
        var id = SelectedPreset.Preset.Id;
        if (!PresetStore.Move(_library, id, delta)) return;
        SavePresetLibraryQuietly();
        _draftStepsBuffer.Clear();
        RebuildPresetList(id);
    }

    public void ExportSelectedPreset(string path)
    {
        if (SelectedPreset == null) return;
        try
        {
            File.WriteAllText(path, PresetStore.ExportJson(SelectedPreset.Preset, _allModels.Count > 0 ? _allModels : null), new System.Text.UTF8Encoding(false));
            AppendLog(L.F("PresetExportedMsg", path));
            ShowInfo(L.F("PresetExportedMsg", path), InfoKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var msg = L.F("PresetExportFailed", ex.Message);
            PresetError = msg;
            AppendLog("⚠ " + msg);
        }
    }

    public void ImportPresetFromFile(string path)
    {
        PresetError = "";
        try
        {
            ImportPresetFromText(File.ReadAllText(path, System.Text.Encoding.UTF8));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var msg = L.F("PresetImportFailed", ex.Message);
            PresetError = msg;
            AppendLog("⚠ " + msg);
        }
    }

    public bool ImportPresetFromText(string content)
    {
        PresetError = "";
        try
        {
            var imported = PresetStore.ImportJson(content, _allModels.Count > 0 ? _allModels : null);
            var name = imported.Name;
            if (_library.Presets.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
                name = $"{name} ({_library.Presets.Count + 1})";
            imported.Id = Guid.NewGuid().ToString("N");
            imported.Name = name;
            _library.Presets.Add(imported);
            SavePresetLibraryQuietly();
            _draftStepsBuffer.Clear();
            RebuildPresetList(imported.Id);
            AppendLog(L.F("PresetImportedMsg", imported.Name));
            ShowInfo(L.F("PresetImportedMsg", imported.Name), InfoKind.Success);
            return true;
        }
        catch (PresetFormatException ex)
        {
            var msg = L.F("PresetImportFailed", ex.Message);
            PresetError = msg;
            AppendLog("⚠ " + msg);
            ShowInfo(msg, InfoKind.Error);
            return false;
        }
    }

    /// <summary>Şarkı kartındaki adım başlıkları (lineer adımlar, graf düğümleri veya MVSep preset_id).</summary>
    public static List<string> StageTitlesFor(Preset preset)
    {
        if (preset.Graph != null)
            return preset.Graph.ExecutionOrder()
                .Select(n => n.Type == GraphNodeType.Algorithm
                    ? (string.IsNullOrWhiteSpace(n.ModelName) ? $"Model {n.RenderId}" : n.ModelName)
                    : n.Type == GraphNodeType.Ensemble ? $"Ensemble {n.Id}" : n.Label)
                .ToList();
        if (preset.IsMvsepPreset)
            return [L.T("PresetsButton") + " #" + preset.MvsepPresetId];
        return preset.Steps.Select(s => string.IsNullOrWhiteSpace(s.ModelName) ? $"Model {s.ModelId}" : s.ModelName).ToList();
    }

    // ------------------------------------------------------------------
    // Hızlı slotlar
    // ------------------------------------------------------------------

    public async Task TriggerSlotAsync(int slotIndex)
    {
        if (IsRunning) return;
        var preset = PresetStore.SlotPreset(_library, slotIndex);
        if (preset == null)
        {
            if (SelectedPreset == null) return;
            PresetStore.AssignSlot(_library, slotIndex, SelectedPreset.Preset.Id);
            SavePresetLibraryQuietly();
            RefreshSlots();
            AppendLog(L.F("SlotAssigned", slotIndex + 1, SelectedPreset.Name));
            return;
        }

        var item = Presets.FirstOrDefault(p => p.Preset.Id == preset.Id);
        if (item != null)
        {
            SelectedPreset = item;
            LoadDraft(item.Preset);
        }
        if (CanStart)
        {
            await RunQueueAsync();
        }
        else
        {
            AppendLog(L.F("SlotRunNeedsSongs", slotIndex + 1, preset.Name));
            ShowInfo(L.F("SlotRunNeedsSongs", slotIndex + 1, preset.Name), InfoKind.Info);
        }
    }

    // ------------------------------------------------------------------
    // Görsel grafik editörü (v1.4.0)
    // ------------------------------------------------------------------

    /// <summary>Preset listesindeki Edit düğmesi: grafik presetini veya lineer presetin grafına dönüştürülmüş halini editörde açar.</summary>
    public void EditPreset(PresetItemViewModel? item)
    {
        if (IsRunning || item == null || item.IsMvsep) return;
        var models = _allModels.Count > 0 ? _allModels : ModelCatalog.CachedOrBuiltIn();
        PresetGraph graph;
        var fromLinear = false;
        try
        {
            if (item.Preset.Graph != null) graph = item.Preset.Graph.Clone();
            else
            {
                graph = PresetGraph.FromSteps(item.Preset.Steps, models);
                fromLinear = true;
            }
            graph.AssignMissingPositions();
        }
        catch (PresetFormatException ex)
        {
            PresetError = ex.Message;
            AppendLog("⚠ " + ex.Message);
            ShowInfo(ex.Message, InfoKind.Error);
            return;
        }
        Editor.Load(graph, models, item.Preset.Name, fromLinear);
        _editorPresetId = item.Preset.Id;
        _editorFromLinear = fromLinear;
        PresetError = "";
        IsSettingsOpen = false;
        IsPathOpen = false;
        IsAboutOpen = false;
        IsPresetsOpen = false;
        IsGraphEditorOpen = true;
        IsOverlayOpen = true;
        CloseUpdatePrompt();
        if (!_catalogLoaded) _ = LoadCatalogAsync(false);
    }

    public void EditorRequestClose()
    {
        if (!IsGraphEditorOpen) return;
        if (Editor.IsDirty)
        {
            Editor.ShowCloseConfirm = true;
            return;
        }
        CloseGraphEditor();
    }

    public void EditorCancelConfirm()
    {
        Editor.ShowCloseConfirm = false;
        Editor.ShowConvertConfirm = false;
    }

    public void EditorDiscardAndClose()
    {
        Editor.ShowCloseConfirm = false;
        CloseGraphEditor();
    }

    public void CloseGraphEditor()
    {
        Editor.ShowCloseConfirm = false;
        Editor.ShowConvertConfirm = false;
        IsGraphEditorOpen = false;
        IsOverlayOpen = !IsRunning;
        IsSettingsOpen = false;
        IsPathOpen = false;
        IsPresetsOpen = IsOverlayOpen;
        MaybeShowPendingUpdatePrompt();
    }

    /// <summary>Editördeki kaydet düğmesi. Geçersiz grafik kaydedilmez; lineer dönüşümde bir kez onay ister.</summary>
    public bool SaveEditor()
    {
        var error = Editor.ValidateForSave();
        if (error != null)
        {
            Editor.StatusMessage = error;
            ShowInfo(L.T("GraphEditorInvalid"), InfoKind.Error);
            return false;
        }
        if (_editorFromLinear)
        {
            Editor.ShowConvertConfirm = true;
            return true;
        }
        return SaveEditorGraph();
    }

    public void EditorConfirmConvert()
    {
        Editor.ShowConvertConfirm = false;
        if (SaveEditorGraph()) CloseGraphEditor();
    }

    public void EditorSaveAndClose()
    {
        Editor.ShowCloseConfirm = false;
        if (!SaveEditor())
        {
            if (IsGraphEditorOpen) { /* hata editörde kalır */ }
            return;
        }
        if (!_editorFromLinear) CloseGraphEditor();
    }

    private bool SaveEditorGraph()
    {
        var name = (Editor.PresetName ?? "").Trim();
        if (name.Length == 0)
        {
            Editor.StatusMessage = L.T("PresetErrNeedName");
            return false;
        }
        var graph = Editor.ToGraph();
        try
        {
            Preset? saved;
            var existing = _editorPresetId == null ? null : _library.Presets.FirstOrDefault(p => p.Id == _editorPresetId);
            if (existing != null)
            {
                PresetStore.UpdateGraph(_library, existing.Id, name, graph);
                saved = existing;
            }
            else
            {
                var unique = name;
                if (_library.Presets.Any(p => string.Equals(p.Name, unique, StringComparison.OrdinalIgnoreCase)))
                    unique = $"{name} ({_library.Presets.Count + 1})";
                saved = PresetStore.AddGraph(_library, unique, graph);
                _editorPresetId = saved.Id;
            }
            SavePresetLibraryQuietly();
            _draftStepsBuffer.Clear();
            _editorFromLinear = false;
            RebuildPresetList(saved.Id);
            AppendLog(L.F("PresetSaved", saved.Name));
            ShowInfo(L.F("PresetSaved", saved.Name), InfoKind.Success);
            Editor.ShowConvertConfirm = false;
            return true;
        }
        catch (PresetFormatException ex)
        {
            Editor.StatusMessage = ex.Message;
            PresetError = ex.Message;
            AppendLog("⚠ " + ex.Message);
            ShowInfo(ex.Message, InfoKind.Error);
            return false;
        }
    }

    public void ExportEditorJson(string path)
    {
        try
        {
            var name = string.IsNullOrWhiteSpace(Editor.PresetName) ? L.T("PresetImportedName") : Editor.PresetName.Trim();
            File.WriteAllText(path, PresetGraphIO.Write(name, Editor.ToGraph()), new System.Text.UTF8Encoding(false));
            AppendLog(L.F("PresetExportedMsg", path));
            ShowInfo(L.F("PresetExportedMsg", path), InfoKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PresetFormatException)
        {
            var msg = L.F("PresetExportFailed", ex.Message);
            Editor.StatusMessage = msg;
            AppendLog("⚠ " + msg);
            ShowInfo(msg, InfoKind.Error);
        }
    }
}
