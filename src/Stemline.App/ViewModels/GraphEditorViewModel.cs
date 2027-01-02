using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using Stemline.Core;

namespace Stemline.App.ViewModels;

public sealed record GraphChoice(string Key, string Label);

public sealed class GraphPortViewModel : ObservableObject
{
    private bool _connected;

    public GraphPortViewModel(GraphNodeViewModel owner, string name, bool isInput)
    {
        Owner = owner;
        Name = name;
        IsInput = isInput;
        IsOutput = !isInput;
        Label = isInput ? name : GraphNodeViewModel.PortDisplayName(name);
        Brush = GraphNodeViewModel.PortBrush(name);
    }

    public GraphNodeViewModel Owner { get; }
    public string Name { get; }
    public bool IsInput { get; }
    public bool IsOutput { get; }
    public string Label { get; }
    public IBrush Brush { get; }
    public string Tip => $"{Owner.Id}.{Name}";

    public bool Connected
    {
        get => _connected;
        set
        {
            if (SetProperty(ref _connected, value)) OnPropertyChanged(nameof(SocketBorder));
        }
    }

    public IBrush SocketBorder => _connected
        ? new SolidColorBrush(Color.Parse("#f2f5ff"))
        : new SolidColorBrush(Color.Parse("#2b3653"));
}

public sealed class GraphOptionViewModel : ObservableObject
{
    private readonly Action _before;
    private readonly Action _after;
    private string _selectedKey;
    private string _freeText;
    private bool _loading;

    public GraphOptionViewModel(AlgorithmField field, string value, Action before, Action after)
    {
        FieldName = field.Name;
        ServerKey = field.ServerKeyOrName;
        Label = field.Text;
        IsFreeText = !field.HasOptions;
        _before = before;
        _after = after;
        _selectedKey = value;
        _freeText = value;
        Choices = [];
        if (!IsFreeText)
        {
            foreach (var kv in field.Options)
                Choices.Add(new GraphChoice(kv.Key, $"{kv.Key} – {kv.Value}"));
            if (value.Length > 0 && Choices.All(c => c.Key != value))
                Choices.Add(new GraphChoice(value, value));
            _selectedChoice = Choices.FirstOrDefault(c => c.Key == value) ?? Choices.FirstOrDefault();
        }
        _loading = true;
    }

    private GraphChoice? _selectedChoice;

    public string FieldName { get; }
    public string ServerKey { get; }
    public string Label { get; }
    public bool IsFreeText { get; }
    public bool IsChoice => !IsFreeText;
    public ObservableCollection<GraphChoice> Choices { get; }
    public string Value => IsFreeText ? (_freeText ?? "").Trim() : _selectedChoice?.Key ?? _selectedKey;

    public GraphChoice? SelectedChoice
    {
        get => _selectedChoice;
        set
        {
            if (ReferenceEquals(_selectedChoice, value)) return;
            _before();
            _selectedChoice = value;
            OnPropertyChanged();
            _loading = false;
            _after();
        }
    }

    public string FreeText
    {
        get => _freeText;
        set
        {
            if (_freeText == value) return;
            _before();
            _freeText = value ?? "";
            OnPropertyChanged();
            _loading = false;
            _after();
        }
    }

    public void RefreshLabels()
    {
        OnPropertyChanged(nameof(Label));
    }
}

public sealed class GraphWeightViewModel : ObservableObject
{
    private readonly GraphNodeViewModel _owner;
    private string _text;

    public GraphWeightViewModel(GraphNodeViewModel owner, int index, string text)
    {
        _owner = owner;
        Index = index;
        _text = text;
    }

    public int Index { get; }
    public string Label => $"in{Index + 1}";

    public string Text
    {
        get => _text;
        set
        {
            if (_text == value) return;
            _owner.BeforeWeightEdit();
            _text = value ?? "";
            OnPropertyChanged();
            _owner.AfterWeightEdit();
        }
    }

    public void SetSilent(string text)
    {
        _text = text;
        OnPropertyChanged(nameof(Text));
    }
}

public sealed class GraphChoiceViewModel
{
    public GraphChoiceViewModel(string key, string label) { Key = key; Label = label; }
    public string Key { get; }
    public string Label { get; }
}

public sealed class GraphNodeViewModel : ObservableObject
{
    private readonly GraphEditorViewModel _editor;
    private readonly bool _loading;
    private readonly Dictionary<string, string> _rawOptions;
    private double _x, _y;
    private bool _isSelected;
    private string _title = "";
    private string _errorText = "";
    private string _label = "";
    private int _inputs;
    private string _modeKey;
    private GraphChoice? _selectedFormat;
    private GraphChoice? _selectedMode;
    private AlgorithmModel? _selectedModel;
    private string _outputFormat;

    public GraphNodeViewModel(GraphEditorViewModel editor, PresetGraphNode node, IReadOnlyList<AlgorithmModel> models)
    {
        _editor = editor;
        _loading = true;
        Id = node.Id;
        Type = node.Type;
        _x = node.Pos is { Count: >= 2 } ? node.Pos[0] : 0;
        _y = node.Pos is { Count: >= 2 } ? node.Pos[1] : 0;
        _rawOptions = new Dictionary<string, string>(node.Options, StringComparer.Ordinal);
        _label = node.Label ?? "";
        _outputFormat = PresetStep.NormalizeFormat(node.OutputFormat) == 2 ? "2" : "1";
        _inputs = node.Inputs;
        _modeKey = string.IsNullOrWhiteSpace(node.Mode) ? PresetGraph.EnsembleModeAverage : node.Mode.Trim();
        AccentBrush = Type switch
        {
            GraphNodeType.Input => new SolidColorBrush(Color.Parse("#3FA9FF")),
            GraphNodeType.Algorithm => new SolidColorBrush(Color.Parse("#3EE08F")),
            GraphNodeType.Ensemble => new SolidColorBrush(Color.Parse("#9B8CFF")),
            _ => new SolidColorBrush(Color.Parse("#F5C451")),
        };
        HeaderBrush = Type switch
        {
            GraphNodeType.Input => new SolidColorBrush(Color.Parse("#15314c")),
            GraphNodeType.Algorithm => new SolidColorBrush(Color.Parse("#11352a")),
            GraphNodeType.Ensemble => new SolidColorBrush(Color.Parse("#232348")),
            _ => new SolidColorBrush(Color.Parse("#3a3020")),
        };
        InputPorts = new ObservableCollection<GraphPortViewModel>();
        OutputPorts = new ObservableCollection<GraphPortViewModel>();
        Options = new ObservableCollection<GraphOptionViewModel>();
        Weights = new ObservableCollection<GraphWeightViewModel>();
        FormatChoices =
        [
            new GraphChoice("1", L.T("GraphEditorFormatWav")),
            new GraphChoice("2", L.T("GraphEditorFormatFlac")),
        ];
        ModeChoices = new ObservableCollection<GraphChoice>
        {
            new("avg_wave", L.T("GraphEditorModeAvgWave")),
        };
        RebuildPorts(node, models);

        if (Type == GraphNodeType.Algorithm)
        {
            _selectedModel = models.FirstOrDefault(m => m.RenderId == node.RenderId);
            BuildOptions(node.Options);
            _title = _selectedModel?.Name ?? (string.IsNullOrWhiteSpace(node.ModelName) ? $"Model {node.RenderId}" : node.ModelName);
        }
        else if (Type == GraphNodeType.Input) _title = L.T("GraphEditorInput");
        else if (Type == GraphNodeType.Ensemble) _title = "Ensemble";
        else _title = "Output";

        if (Type == GraphNodeType.Ensemble)
        {
            var tokens = (node.Weights ?? "").Split([' ', '\t', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < Math.Max(1, Inputs); i++)
                Weights.Add(new GraphWeightViewModel(this, i, i < tokens.Length ? tokens[i] : ""));
            _selectedMode = ModeChoices.FirstOrDefault(c => c.Key == _modeKey) ?? ModeChoices[0];
        }
        if (Type == GraphNodeType.Output)
            _selectedFormat = FormatChoices.FirstOrDefault(c => c.Key == _outputFormat) ?? FormatChoices[0];
        RefreshWeightState();
        _loading = false;
    }

    public string Id { get; }
    public string Type { get; }
    public bool IsInput => Type == GraphNodeType.Input;
    public bool IsAlgorithm => Type == GraphNodeType.Algorithm;
    public bool IsEnsemble => Type == GraphNodeType.Ensemble;
    public bool IsOutput => Type == GraphNodeType.Output;
    public bool IsEditable => !IsInput;
    public IBrush AccentBrush { get; }
    public IBrush HeaderBrush { get; }
    public double Width => 236;
    public double Height { get; set; } = 140;
    public ObservableCollection<GraphPortViewModel> InputPorts { get; }
    public ObservableCollection<GraphPortViewModel> OutputPorts { get; }
    public ObservableCollection<GraphOptionViewModel> Options { get; }
    public ObservableCollection<GraphWeightViewModel> Weights { get; }
    public IReadOnlyList<GraphChoice> FormatChoices { get; }
    public ObservableCollection<GraphChoice> ModeChoices { get; }
    public ObservableCollection<AlgorithmModel> ModelChoices => _editor.Models;
    public string InputHint => L.T("GraphEditorNodeInput");
    public string InputsLabel => L.T("GraphEditorInputs");
    public string ModeLabel => L.T("GraphEditorMode");
    public string LabelCaption => L.T("GraphEditorLabel");
    public string ReencodeCaption => L.T("GraphEditorReencode");
    public string WeightsInvalidText => L.T("GraphEditorWeightsInvalid");

    public double X
    {
        get => _x;
        set
        {
            if (Math.Abs(_x - value) < 0.01) return;
            _x = value;
            OnPropertyChanged();
            _editor.NotifyNodeMoved();
        }
    }

    public double Y
    {
        get => _y;
        set
        {
            if (Math.Abs(_y - value) < 0.01) return;
            _y = value;
            OnPropertyChanged();
            _editor.NotifyNodeMoved();
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (!SetProperty(ref _isSelected, value)) return;
            OnPropertyChanged(nameof(CardBorderBrush));
            OnPropertyChanged(nameof(CardBorderThickness));
        }
    }

    public IBrush CardBorderBrush => _isSelected
        ? new SolidColorBrush(Color.Parse("#3FA9FF"))
        : new SolidColorBrush(Color.Parse("#2a3550"));

    public double CardBorderThickness => _isSelected ? 2 : 1;

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string ErrorText
    {
        get => _errorText;
        private set
        {
            if (!SetProperty(ref _errorText, value ?? "")) return;
            OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_errorText);

    public string LabelText
    {
        get => _label;
        set
        {
            if (_label == value) return;
            _editor.BeforeNodeEdit();
            _label = value ?? "";
            OnPropertyChanged();
            _editor.AfterNodeEdit(this, false);
        }
    }

    public string OutputFormatKey
    {
        get => _outputFormat;
        set
        {
            if (_outputFormat == value) return;
            _editor.BeforeNodeEdit();
            _outputFormat = value == "2" ? "2" : "1";
            OnPropertyChanged();
            _editor.AfterNodeEdit(this, false);
        }
    }

    public GraphChoice? SelectedFormat
    {
        get => _selectedFormat;
        set
        {
            if (ReferenceEquals(_selectedFormat, value) || value == null) return;
            _editor.BeforeNodeEdit();
            _selectedFormat = value;
            _outputFormat = value.Key;
            OnPropertyChanged();
            OnPropertyChanged(nameof(OutputFormatKey));
            _editor.AfterNodeEdit(this, false);
        }
    }

    public GraphChoice? SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (ReferenceEquals(_selectedMode, value) || value == null) return;
            _editor.BeforeNodeEdit();
            _selectedMode = value;
            _modeKey = value.Key;
            OnPropertyChanged();
            _editor.AfterNodeEdit(this, false);
        }
    }

    public AlgorithmModel? SelectedModel
    {
        get => _selectedModel;
        set
        {
            if (_loading || ReferenceEquals(_selectedModel, value) || value == null) return;
            _editor.BeforeNodeEdit();
            _selectedModel = value;
            _rawOptions.Clear();
            OnPropertyChanged();
            BuildOptions(new Dictionary<string, string>());
            var core = ToCore();
            RebuildPorts(core, _editor.Models);
            Title = value.Name;
            _editor.AfterNodeEdit(this, true);
        }
    }

    public int Inputs
    {
        get => _inputs;
        private set
        {
            if (!SetProperty(ref _inputs, value)) return;
            OnPropertyChanged(nameof(InputsText));
        }
    }

    public string InputsText => _inputs.ToString(CultureInfo.InvariantCulture);
    public string WeightTotalText { get; private set; } = "";
    public bool WeightInvalid { get; private set; }
    public bool WeightValid => !WeightInvalid;

    public void AddInput()
    {
        if (Inputs >= 16) return;
        _editor.BeforeNodeEdit();
        Inputs++;
        Weights.Add(new GraphWeightViewModel(this, Inputs - 1, "1"));
        var core = ToCore();
        RebuildPorts(core, _editor.Models);
        UpdateWeightsString();
        RefreshWeightState();
        _editor.AfterNodeEdit(this, true);
    }

    public void RemoveInput()
    {
        if (Inputs <= 2) return;
        _editor.BeforeNodeEdit();
        Inputs--;
        if (Weights.Count > Inputs) Weights.RemoveAt(Weights.Count - 1);
        var core = ToCore();
        RebuildPorts(core, _editor.Models);
        UpdateWeightsString();
        RefreshWeightState();
        _editor.AfterNodeEdit(this, true);
    }

    internal void BeforeWeightEdit() => _editor.BeforeNodeEdit();

    internal void AfterWeightEdit()
    {
        UpdateWeightsString();
        RefreshWeightState();
        _editor.AfterNodeEdit(this, false);
    }

    public void SetLabelSilent(string value)
    {
        _label = value;
        OnPropertyChanged(nameof(LabelText));
    }

    public void SetPositionSilent(double x, double y)
    {
        _x = x;
        _y = y;
        OnPropertyChanged(nameof(X));
        OnPropertyChanged(nameof(Y));
    }

    public void RefreshWeightState()
    {
        var values = new List<double>();
        var bad = false;
        foreach (var row in Weights)
        {
            if (double.TryParse((row.Text ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) && v >= 0)
                values.Add(v);
            else bad = true;
        }
        var countOk = Weights.Count == Inputs;
        var total = values.Sum();
        WeightInvalid = bad || !countOk || total <= 0;
        WeightTotalText = L.F("GraphEditorTotal", (bad ? 0 : total).ToString("0.##", CultureInfo.InvariantCulture));
        OnPropertyChanged(nameof(WeightTotalText));
        OnPropertyChanged(nameof(WeightInvalid));
        OnPropertyChanged(nameof(WeightValid));
    }

    private void UpdateWeightsString()
    {
        // PresetGraphNode'a yansıtılır; burada sadece uyarı metni yenilenir.
    }

    public void SetError(string text)
    {
        ErrorText = text ?? "";
    }

    public void RefreshLocalization()
    {
        if (IsInput) Title = L.T("GraphEditorInput");
        OnPropertyChanged(nameof(InputHint));
        OnPropertyChanged(nameof(InputsLabel));
        OnPropertyChanged(nameof(ModeLabel));
        OnPropertyChanged(nameof(LabelCaption));
        OnPropertyChanged(nameof(ReencodeCaption));
        OnPropertyChanged(nameof(WeightsInvalidText));
        foreach (var option in Options) option.RefreshLabels();
        RefreshWeightState();
        OnPropertyChanged(nameof(WeightTotalText));
        OnPropertyChanged(nameof(WeightInvalid));
        OnPropertyChanged(nameof(WeightValid));
    }

    private void BuildOptions(IReadOnlyDictionary<string, string> source)
    {
        Options.Clear();
        if (IsAlgorithm == false || _selectedModel == null) return;
        foreach (var field in _selectedModel.Fields)
        {
            var key = field.ServerKeyOrName;
            var value = _rawOptions.TryGetValue(key, out var raw) ? raw : field.DefaultKey;
            if (!_rawOptions.ContainsKey(key) && value.Length > 0)
                _rawOptions[key] = value;
            Options.Add(new GraphOptionViewModel(field, value,
                () => _editor.BeforeNodeEdit(),
                () => _editor.AfterNodeEdit(this, false)));
        }
    }

    private void RebuildPorts(PresetGraphNode core, IReadOnlyList<AlgorithmModel> models)
    {
        InputPorts.Clear();
        OutputPorts.Clear();
        foreach (var name in PresetGraph.InputPortsFor(core))
            InputPorts.Add(new GraphPortViewModel(this, name, true));
        foreach (var name in PresetGraph.OutputPortsFor(core, models))
            OutputPorts.Add(new GraphPortViewModel(this, name, false));
    }

    public PresetGraphNode ToCore()
    {
        var node = new PresetGraphNode
        {
            Id = Id,
            Type = Type,
            Pos = [X, Y],
            Label = _label,
            OutputFormat = _outputFormat == "2" ? 2 : 1,
            Inputs = Inputs,
            Mode = _modeKey,
        };
        if (IsAlgorithm)
        {
            node.RenderId = _selectedModel?.RenderId ?? 0;
            node.ModelName = _selectedModel?.Name ?? "";
            var options = new Dictionary<string, string>(_rawOptions, StringComparer.Ordinal);
            foreach (var field in Options)
            {
                var value = field.Value;
                if (value.Length == 0 && field.IsFreeText) options.Remove(field.ServerKey);
                else if (value.Length > 0) options[field.ServerKey] = value;
            }
            node.Options = options;
            if (PresetStep.NormalizeFormat(node.OutputFormat) == 2) node.OutputFormat = 2;
        }
        if (IsEnsemble)
        {
            node.Weights = string.Join(" ", Weights.Select(w => (w.Text ?? "").Trim()).Where(t => t.Length > 0));
        }
        return node;
    }

    public void UpdateWeightStringFromRows()
    {
        // ToCore() ağırlıkları satırlardan okur.
    }

    public static string PortDisplayName(string port) => port.Trim().ToLowerInvariant() switch
    {
        "vocals" => "Vocals",
        "vocal" => "Vocal",
        "instrum" => "Instrum",
        "instrumental" => "Instrumental",
        "other" => "Other",
        "drums" => "Drums",
        "bass" => "Bass",
        "piano" => "Piano",
        "guitar" => "Guitar",
        "out" => "Out",
        _ => port,
    };

    public static IBrush PortBrush(string port) => port.Trim().ToLowerInvariant() switch
    {
        "vocals" or "vocal" or "dry" => new SolidColorBrush(Color.Parse("#F5C451")),
        "instrum" or "instrumental" => new SolidColorBrush(Color.Parse("#3EE08F")),
        "other" => new SolidColorBrush(Color.Parse("#A78BFA")),
        "drums" => new SolidColorBrush(Color.Parse("#3FA9FF")),
        "bass" => new SolidColorBrush(Color.Parse("#7C6CFF")),
        "piano" => new SolidColorBrush(Color.Parse("#5FD7E8")),
        "guitar" => new SolidColorBrush(Color.Parse("#D6E04A")),
        "out" => new SolidColorBrush(Color.Parse("#B8C4E0")),
        _ => new SolidColorBrush(Color.Parse("#9aa8c8")),
    };
}

/// <summary>Grafik editörünün durumu: düğümler, bağlantılar, geri/ileri, kopyala/yapıştır ve doğrulama.</summary>
public sealed class GraphEditorViewModel : ObservableObject
{
    private readonly Stack<PresetGraph> _undo = new();
    private readonly Stack<PresetGraph> _redo = new();
    private PresetGraph? _clipboard;
    private PresetGraph? _pendingMove;
    private bool _suppress;
    private bool _dirty;
    private bool _isValid;
    private string _validationSummary = "";
    private string _statusMessage = "";
    private PresetGraphEdge? _selectedEdge;
    private string _presetName = "";
    private bool _isLinearConversion;
    private bool _showCloseConfirm;
    private bool _showConvertConfirm;

    public ObservableCollection<GraphNodeViewModel> Nodes { get; } = [];
    public ObservableCollection<PresetGraphEdge> Edges { get; } = [];
    public ObservableCollection<AlgorithmModel> Models { get; } = [];

    public event Action? GraphChanged;
    public event Action? ValidationChanged;

    public string PresetName
    {
        get => _presetName;
        set => SetProperty(ref _presetName, value ?? "");
    }

    public bool IsDirty
    {
        get => _dirty;
        private set => SetProperty(ref _dirty, value);
    }

    public bool IsValid
    {
        get => _isValid;
        private set
        {
            if (SetProperty(ref _isValid, value)) OnPropertyChanged(nameof(CanSave));
        }
    }

    public bool CanSave => _isValid;
    public bool HasErrors => !_isValid;
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool HasSelection => Nodes.Any(n => n.IsSelected) || _selectedEdge != null;
    public bool IsLinearConversion => _isLinearConversion;

    public string ValidationSummary
    {
        get => _validationSummary;
        private set => SetProperty(ref _validationSummary, value ?? "");
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value ?? "");
    }

    public PresetGraphEdge? SelectedEdge
    {
        get => _selectedEdge;
        set
        {
            if (ReferenceEquals(_selectedEdge, value)) return;
            _selectedEdge = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelection));
            GraphChanged?.Invoke();
        }
    }

    public bool ShowCloseConfirm
    {
        get => _showCloseConfirm;
        set => SetProperty(ref _showCloseConfirm, value);
    }

    public bool ShowConvertConfirm
    {
        get => _showConvertConfirm;
        set => SetProperty(ref _showConvertConfirm, value);
    }

    public void Load(PresetGraph graph, IReadOnlyList<AlgorithmModel> models, string presetName, bool linearConversion)
    {
        _presetName = presetName ?? "";
        _isLinearConversion = linearConversion;
        _suppress = true;
        Models.Clear();
        foreach (var model in models) Models.Add(model);
        var clone = graph.Clone();
        clone.AssignMissingPositions();
        foreach (var node in clone.AlgorithmNodes)
        {
            if (Models.All(m => m.RenderId != node.RenderId))
                Models.Add(new AlgorithmModel(node.RenderId,
                    string.IsNullOrWhiteSpace(node.ModelName) ? $"Model {node.RenderId}" : node.ModelName,
                    0, "Imported", "other", []));
        }
        ApplyGraph(clone);
        _undo.Clear();
        _redo.Clear();
        _dirty = false;
        _selectedEdge = null;
        ShowCloseConfirm = false;
        ShowConvertConfirm = false;
        StatusMessage = "";
        _suppress = false;
        OnPropertyChanged(nameof(PresetName));
        OnPropertyChanged(nameof(IsLinearConversion));
        RefreshValidation();
        RaiseHistory();
        GraphChanged?.Invoke();
    }

    private void ApplyGraph(PresetGraph graph)
    {
        Nodes.Clear();
        Edges.Clear();
        foreach (var edge in graph.Edges) Edges.Add(edge.Clone());
        foreach (var node in graph.Nodes)
            Nodes.Add(new GraphNodeViewModel(this, node, Models));
        OnPropertyChanged(nameof(HasSelection));
    }

    public PresetGraph ToGraph()
    {
        var graph = new PresetGraph
        {
            Version = PresetGraph.SupportedVersion,
            Nodes = Nodes.Select(n => n.ToCore()).ToList(),
            Edges = Edges.Select(e => e.Clone()).ToList(),
        };
        return graph;
    }

    public bool IsLoading => _suppress || Nodes.Any(n => false);

    public void BeforeNodeEdit()
    {
        if (_suppress) return;
        PushUndoSnapshot();
    }

    public void AfterNodeEdit(GraphNodeViewModel node, bool portsChanged)
    {
        if (_suppress) return;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
    }

    public void OnOptionChanged()
    {
        // GraphOptionViewModel callbacks call BeforeNodeEdit/AfterNodeEdit directly.
    }

    public void NotifyNodeMoved()
    {
        if (_suppress) return;
        GraphChanged?.Invoke();
    }

    public void BeginMove()
    {
        if (_suppress) return;
        _pendingMove ??= ToGraph();
    }

    public void EndMove(bool moved)
    {
        if (_pendingMove == null) return;
        if (moved)
        {
            _undo.Push(_pendingMove);
            _redo.Clear();
            _dirty = true;
            OnPropertyChanged(nameof(IsDirty));
            RaiseHistory();
            RefreshValidation();
            GraphChanged?.Invoke();
        }
        _pendingMove = null;
    }

    public void MoveSelected(double dx, double dy)
    {
        var selected = Nodes.Where(n => n.IsSelected).ToList();
        if (selected.Count == 0) return;
        BeforeNodeEdit();
        foreach (var node in selected)
            node.SetPositionSilent(node.X + dx, node.Y + dy);
        AfterNodeEdit(selected[0], false);
    }

    private void PushUndoSnapshot()
    {
        if (_suppress) return;
        var snapshot = ToGraph();
        _undo.Push(snapshot);
        while (_undo.Count > 120)
        {
            var arr = _undo.ToArray();
            _undo.Clear();
            foreach (var item in arr.Take(120).Reverse()) _undo.Push(item);
        }
        _redo.Clear();
        RaiseHistory();
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(ToGraph());
        var snapshot = _undo.Pop();
        _suppress = true;
        ApplyGraph(snapshot);
        _suppress = false;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        RefreshValidation();
        RaiseHistory();
        GraphChanged?.Invoke();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(ToGraph());
        var snapshot = _redo.Pop();
        _suppress = true;
        ApplyGraph(snapshot);
        _suppress = false;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        RefreshValidation();
        RaiseHistory();
        GraphChanged?.Invoke();
    }

    private void RaiseHistory()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    public GraphNodeViewModel AddNode(string type, double x, double y)
    {
        if (_suppress) return null!;
        PushUndoSnapshot();
        var graph = ToGraph();
        var core = graph.AddNode(type, x, y, Models);
        _suppress = true;
        var node = new GraphNodeViewModel(this, core, Models);
        Nodes.Add(node);
        _suppress = false;
        SelectOnly(node);
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
        return node;
    }

    public void SelectOnly(GraphNodeViewModel? node, bool additive = false)
    {
        if (!additive)
            foreach (var item in Nodes) item.IsSelected = ReferenceEquals(item, node);
        else if (node != null)
            node.IsSelected = !node.IsSelected;
        _selectedEdge = null;
        OnPropertyChanged(nameof(SelectedEdge));
        OnPropertyChanged(nameof(HasSelection));
        GraphChanged?.Invoke();
    }

    public void ClearSelection()
    {
        foreach (var node in Nodes) node.IsSelected = false;
        _selectedEdge = null;
        OnPropertyChanged(nameof(SelectedEdge));
        OnPropertyChanged(nameof(HasSelection));
        GraphChanged?.Invoke();
    }

    public void RefreshSelection()
    {
        OnPropertyChanged(nameof(HasSelection));
        GraphChanged?.Invoke();
    }

    public bool DeleteSelection()
    {
        var ids = Nodes.Where(n => n.IsSelected && n.IsEditable).Select(n => n.Id).ToList();
        if (ids.Count == 0 && _selectedEdge != null)
        {
            DeleteEdge(_selectedEdge);
            return true;
        }
        if (ids.Count == 0) return false;
        var graph = ToGraph();
        if (graph.DeleteNodes(ids) == 0) return false;
        PushUndoSnapshot();
        _suppress = true;
        foreach (var node in Nodes.Where(n => ids.Contains(n.Id)).ToList()) Nodes.Remove(node);
        foreach (var edge in Edges.Where(e => ids.Contains(e.FromNode) || ids.Contains(e.ToNode)).ToList()) Edges.Remove(edge);
        _selectedEdge = null;
        _suppress = false;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
        return true;
    }

    public void DeleteEdge(PresetGraphEdge edge)
    {
        if (!Edges.Contains(edge)) return;
        PushUndoSnapshot();
        Edges.Remove(edge);
        if (ReferenceEquals(_selectedEdge, edge)) _selectedEdge = null;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(SelectedEdge));
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
    }

    public bool Connect(GraphNodeViewModel from, GraphPortViewModel fromPort, GraphNodeViewModel to, GraphPortViewModel toPort)
    {
        var graph = ToGraph();
        if (!graph.TryConnect(from.Id, fromPort.Name, to.Id, toPort.Name, Models, out var error))
        {
            StatusMessage = error ?? "";
            return false;
        }
        var edge = graph.Edges[^1];
        PushUndoSnapshot();
        Edges.Add(edge);
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        StatusMessage = "";
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
        return true;
    }

    public void CopySelection()
    {
        var selected = Nodes.Where(n => n.IsSelected).ToList();
        if (selected.Count == 0) return;
        var ids = new HashSet<string>(selected.Select(n => n.Id), StringComparer.Ordinal);
        var graph = new PresetGraph
        {
            Nodes = selected.Select(n => n.ToCore().Clone()).ToList(),
            Edges = Edges.Where(e => ids.Contains(e.FromNode) && ids.Contains(e.ToNode)).Select(e => e.Clone()).ToList(),
        };
        _clipboard = graph;
        StatusMessage = $"{L.T("GraphCopy")}: {selected.Count}";
    }

    public bool Paste()
    {
        if (_clipboard == null || _clipboard.Nodes.Count == 0) return false;
        PushUndoSnapshot();
        var existing = new HashSet<string>(Nodes.Select(n => n.Id), StringComparer.Ordinal);
        var temp = ToGraph();
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        var added = new List<GraphNodeViewModel>();
        _suppress = true;
        foreach (var source in _clipboard.Nodes)
        {
            var copy = source.Clone();
            var newId = temp.NextNodeId();
            existing.Add(newId);
            temp.Nodes.Add(new PresetGraphNode { Id = newId, Type = source.Type });
            map[source.Id] = newId;
            copy.Id = newId;
            copy.Pos = [(source.Pos?[0] ?? 0) + 30, (source.Pos?[1] ?? 0) + 30];
            var vm = new GraphNodeViewModel(this, copy, Models);
            vm.SetPositionSilent(copy.Pos[0], copy.Pos[1]);
            Nodes.Add(vm);
            added.Add(vm);
        }
        foreach (var source in _clipboard.Edges)
        {
            if (!map.TryGetValue(source.FromNode, out var from) || !map.TryGetValue(source.ToNode, out var to)) continue;
            Edges.Add(new PresetGraphEdge { FromNode = from, FromPort = source.FromPort, ToNode = to, ToPort = source.ToPort });
        }
        _suppress = false;
        foreach (var node in Nodes) node.IsSelected = added.Contains(node);
        _selectedEdge = null;
        _dirty = true;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(SelectedEdge));
        OnPropertyChanged(nameof(HasSelection));
        RefreshValidation();
        RefreshPortStates();
        GraphChanged?.Invoke();
        return true;
    }

    public bool TryDeleteAt(double worldX, double worldY)
    {
        // Kenar isabet testi GraphEditorView tarafından yapılır; seçili kenarı siler.
        if (_selectedEdge != null)
        {
            DeleteEdge(_selectedEdge);
            return true;
        }
        return false;
    }

    public void RefreshValidation()
    {
        var issues = ToGraph().GetIssues(Models);
        IsValid = issues.Count == 0;
        var perNode = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var global = new List<string>();
        foreach (var issue in issues)
        {
            if (issue.IsGlobal || string.IsNullOrEmpty(issue.NodeId))
            {
                if (!global.Contains(issue.Message)) global.Add(issue.Message);
                continue;
            }
            if (!perNode.TryGetValue(issue.NodeId, out var list)) perNode[issue.NodeId] = list = [];
            if (!list.Contains(issue.Message)) list.Add(issue.Message);
        }
        foreach (var node in Nodes)
            node.SetError(perNode.TryGetValue(node.Id, out var list) ? string.Join(" · ", list) : "");
        if (!IsValid)
        {
            var nodeIssues = perNode.SelectMany(kv => kv.Value).Distinct().ToList();
            var all = nodeIssues.Concat(global).Distinct().ToList();
            ValidationSummary = global.Count > 0 && nodeIssues.Count == 0
                ? string.Join(" · ", global)
                : string.Join(" · ", all);
            if (ValidationSummary.Length == 0) ValidationSummary = L.F("GraphEditorErrors", issues.Count);
        }
        else ValidationSummary = L.T("GraphEditorOk");
        OnPropertyChanged(nameof(HasErrors));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(ValidationSummary));
        ValidationChanged?.Invoke();
    }

    public void RefreshPortStates()
    {
        foreach (var node in Nodes)
        {
            foreach (var port in node.InputPorts)
                port.Connected = Edges.Any(e => e.ToNode == node.Id && string.Equals(e.ToPort, port.Name, StringComparison.OrdinalIgnoreCase));
            foreach (var port in node.OutputPorts)
                port.Connected = Edges.Any(e => e.FromNode == node.Id && string.Equals(e.FromPort, port.Name, StringComparison.OrdinalIgnoreCase));
        }
    }

    public void RefreshLocalization()
    {
        foreach (var node in Nodes) node.RefreshLocalization();
        RefreshValidation();
    }

    public GraphPortViewModel? FindPort(string nodeId, string portName, bool isInput)
    {
        var node = Nodes.FirstOrDefault(n => n.Id == nodeId);
        var list = isInput ? node?.InputPorts : node?.OutputPorts;
        return list?.FirstOrDefault(p => string.Equals(p.Name, portName, StringComparison.OrdinalIgnoreCase));
    }

    public string? ValidateForSave()
    {
        RefreshValidation();
        if (!IsValid) return ValidationSummary;
        try
        {
            ToGraph().Validate();
            return null;
        }
        catch (PresetFormatException ex)
        {
            return ex.Message;
        }
    }
}
