using CommunityToolkit.Mvvm.ComponentModel;
using wim_updater.Services;

namespace wim_updater.ViewModels;

public partial class StepViewModel(string title) : ObservableObject
{
    public string Title { get; } = title;

    [ObservableProperty] private StepState _state;
    [ObservableProperty] private string? _detail;
}
