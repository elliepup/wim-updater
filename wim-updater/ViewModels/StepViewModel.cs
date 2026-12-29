using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using wim_updater.Services;

namespace wim_updater.ViewModels;

public partial class StepViewModel(string title) : ObservableObject
{
    private readonly Stopwatch _elapsed = new();

    public string Title { get; } = title;

    [ObservableProperty] private StepState _state;
    [ObservableProperty] private string? _detail;

    /// <summary>The percentage while the step runs, then how long it took.</summary>
    [ObservableProperty] private string? _timing;

    partial void OnStateChanged(StepState value)
    {
        if (value == StepState.Active)
        {
            _elapsed.Restart();
        }
        else if (_elapsed.IsRunning)
        {
            _elapsed.Stop();
            Timing = Format(_elapsed.Elapsed);
        }
    }

    public static string Format(TimeSpan time) => time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss" : @"m\:ss");
}
