using System.ComponentModel;
using Stemline.Core;

namespace Stemline.App.ViewModels;

/// <summary>XAML bağlamaları için geçerli dile göre metin döndürür.</summary>
public sealed class UiStrings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public string AppTitle => L.T("AppTitle");
    public string AppSubtitle => L.T("AppSubtitle");
    public string Minimize => L.T("Minimize");
    public string Maximize => L.T("Maximize");
    public string Close => L.T("Close");
    public string SecretChipTip => L.T("SecretChipTip");
    public string ServerLabel => L.T("ServerLabel");
    public string ServerTip => L.T("ServerTip");
    public string SettingsButton => L.T("SettingsButton");
    public string SettingsTip => L.T("SettingsTip");
    public string PipelineSection => L.T("PipelineSection");
    public string PipelineCaption => L.T("PipelineCaption");
    public string LegendRunning => L.T("LegendRunning");
    public string LegendDone => L.T("LegendDone");
    public string LegendError => L.T("LegendError");
    public string SongsTitle => L.T("SongsTitle");
    public string AddSongs => L.T("AddSongs");
    public string AddSongsTip => L.T("AddSongsTip");
    public string MoreActionsTip => L.T("MoreActionsTip");
    public string MenuPastePath => L.T("MenuPastePath");
    public string MenuChangeOutput => L.T("MenuChangeOutput");
    public string MenuOpenOutput => L.T("MenuOpenOutput");
    public string MenuClearList => L.T("MenuClearList");
    public string RemoveSongTip => L.T("RemoveSongTip");
    public string EmptyTitle => L.T("EmptyTitle");
    public string EmptyHint => L.T("EmptyHint");
    public string DropHere => L.T("DropHere");
    public string DropSub => L.T("DropSub");
    public string OutputLabel => L.T("OutputLabel");
    public string LogTitle => L.T("LogTitle");
    public string LogSub => L.T("LogSub");
    public string Copy => L.T("Copy");
    public string CopyLogTip => L.T("CopyLogTip");
    public string Clear => L.T("Clear");
    public string ClearLogTip => L.T("ClearLogTip");
    public string SettingsTitle => L.T("SettingsTitle");
    public string SettingsSubtitle => L.T("SettingsSubtitle");
    public string ApiKeyLabel => L.T("ApiKeyLabel");
    public string GetApiKey => L.T("GetApiKey");
    public string GetApiKeyTip => L.T("GetApiKeyTip");
    public string Show => L.T("Show");
    public string ShowTip => L.T("ShowTip");
    public string TimeoutLabel => L.T("TimeoutLabel");
    public string TimeoutHint => L.T("TimeoutHint");
    public string OutputFolderLabel => L.T("OutputFolderLabel");
    public string OutputFolderWatermark => L.T("OutputFolderWatermark");
    public string Browse => L.T("Browse");
    public string LanguageLabel => L.T("LanguageLabel");
    public string LanguageHint => L.T("LanguageHint");
    public string TestTitle => L.T("TestTitle");
    public string TestSubtitle => L.T("TestSubtitle");
    public string TestHint => L.T("TestHint");
    public string CancelButtonDialog => L.T("CancelButtonDialog");
    public string SaveButton => L.T("SaveButton");
    public string PathTitle => L.T("PathTitle");
    public string PathSubtitle => L.T("PathSubtitle");
    public string PathWatermark => L.T("PathWatermark");
    public string PathHint => L.T("PathHint");
    public string AddToList => L.T("AddToList");

    // v1.2.0 / v1.3.0: presetler, modeller, grafikler, çıktı düzeni
    public string PresetsButton => L.T("PresetsButton");
    public string PresetsTip => L.T("PresetsTip");
    public string PresetBarLabel => L.T("PresetBarLabel");
    public string SlotsLabel => L.T("SlotsLabel");
    public string PresetManagerTitle => L.T("PresetManagerTitle");
    public string PresetManagerSubtitle => L.T("PresetManagerSubtitle");
    public string PresetListTitle => L.T("PresetListTitle");
    public string PresetEditorTitle => L.T("PresetEditorTitle");
    public string PresetNameLabel => L.T("PresetNameLabel");
    public string PresetNameWatermark => L.T("PresetNameWatermark");
    public string PresetStepsTitle => L.T("PresetStepsTitle");
    public string PresetStepsHint => L.T("PresetStepsHint");
    public string PresetNoSteps => L.T("PresetNoSteps");
    public string PresetAddStepTitle => L.T("PresetAddStepTitle");
    public string PresetGroupLabel => L.T("PresetGroupLabel");
    public string PresetModelLabel => L.T("PresetModelLabel");
    public string PresetOutputFormatLabel => L.T("PresetOutputFormatLabel");
    public string PresetAddStep => L.T("PresetAddStep");
    public string PresetRemoveStep => L.T("PresetRemoveStep");
    public string PresetMoveUp => L.T("PresetMoveUp");
    public string PresetMoveDown => L.T("PresetMoveDown");
    public string PresetSaveNew => L.T("PresetSaveNew");
    public string PresetSaveChanges => L.T("PresetSaveChanges");
    public string PresetNewDraft => L.T("PresetNewDraft");
    public string PresetCopy => L.T("PresetCopy");
    public string PresetDelete => L.T("PresetDelete");
    public string PresetMoveUpBtn => L.T("PresetMoveUpBtn");
    public string PresetMoveDownBtn => L.T("PresetMoveDownBtn");
    public string PresetExport => L.T("PresetExport");
    public string PresetImport => L.T("PresetImport");
    public string PresetAssignSlot => L.T("PresetAssignSlot");
    public string PresetMvsepImportHelp => L.T("PresetMvsepImportHelp");
    public string PresetGraphHint => L.T("PresetGraphHint");
    public string CleanTempsLabel => L.T("CleanTempsLabel");
    public string CleanTempsHint => L.T("CleanTempsHint");
}
