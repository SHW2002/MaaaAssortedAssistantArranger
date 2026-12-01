using CommunityToolkit.Mvvm.ComponentModel;

namespace Game_Daily_Routine_Launcher;

public partial class MainViewModel
{
    [ObservableProperty]
    private string? _selectedLocalAiModel;

    public IReadOnlyList<string> InstalledAiModels { get; } = LocalAiModelCatalog.ListModels();
    public bool IsUsingLocalAiSummary => SelectedAiSummaryProvider == AiSummaryProviderType.Local;
    public bool IsUsingRemoteAiSummary => !IsUsingLocalAiSummary;
}
