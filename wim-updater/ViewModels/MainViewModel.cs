using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Shell;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using wim_updater.Models;
using wim_updater.Services;

namespace wim_updater.ViewModels;

public enum Screen { Setup, Finding, Running, Finished }

public partial class MainViewModel : ObservableObject
{
    private readonly IImageServicing _servicing;
    private readonly UpdateRunner _runner;
    private readonly string _logDirectory;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _elapsed = new();
    private CancellationTokenSource? _cancellation;
    private string? _confirmedOverwrite;

    public MainViewModel(IImageServicing servicing, IUpdateCatalog catalog, string dataDirectory)
    {
        _servicing = servicing;
        _runner = new UpdateRunner(servicing, Path.Combine(dataDirectory, "work"));
        _logDirectory = Path.Combine(dataDirectory, "logs");
        Finder = new FindUpdatesViewModel(catalog, Path.Combine(dataDirectory, "downloads"), FinishFinding);
        _clock.Tick += (_, _) => OnPropertyChanged(nameof(Elapsed));
        Updates.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasUpdates));
            OnPropertyChanged(nameof(CanReorder));
            MoveUpCommand.NotifyCanExecuteChanged();
            MoveDownCommand.NotifyCanExecuteChanged();
            RefreshReadiness();
        };
        HasLeftovers = _runner.FindLeftovers().Count > 0;
    }

    public FindUpdatesViewModel Finder { get; }
    public ObservableCollection<UpdateFile> Updates { get; } = [];
    public ObservableCollection<ImageEdition> Editions { get; } = [];
    public ObservableCollection<StepViewModel> Steps { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImage), nameof(WimFileName), nameof(WimFolder))]
    private string? _wimPath;

    [ObservableProperty] private ImageEdition? _selectedEdition;
    [ObservableProperty] private bool _isReadingImage;
    [ObservableProperty] private string? _imageError;
    [ObservableProperty] private string? _outputPath;
    [ObservableProperty] private bool _cleanUp = true;

    [ObservableProperty] private bool _hasLeftovers;
    [ObservableProperty] private bool _isCleaningLeftovers;
    [ObservableProperty] private string? _leftoverError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunScreen), nameof(TaskbarState), nameof(OverallProgress))]
    private Screen _screen;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverallProgress))]
    private double _stepProgress;
    [ObservableProperty] private string _runTitle = "";
    [ObservableProperty] private string _runMessage = "";
    [ObservableProperty] private bool _canCancel;
    [ObservableProperty] private bool _isCancelling;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TaskbarState), nameof(OverallProgress))]
    private UpdateStatus? _outcome;

    public bool IsRunScreen => Screen is Screen.Running or Screen.Finished;
    /// <summary>Counts every step equally, which is rough but always moves forward.</summary>
    public double OverallProgress => Screen == Screen.Finished ? 1
        : Steps.Count == 0 ? 0
        : (Steps.Count(step => step.State is StepState.Done or StepState.Warning) + StepProgress) / Steps.Count;

    public TaskbarItemProgressState TaskbarState => (Screen, Outcome) switch
    {
        (Screen.Running, _) or (Screen.Finished, UpdateStatus.Succeeded) => TaskbarItemProgressState.Normal,
        (Screen.Finished, UpdateStatus.Failed) => TaskbarItemProgressState.Error,
        _ => TaskbarItemProgressState.None
    };

    public bool HasImage => WimPath is not null;
    public bool HasUpdates => Updates.Count > 0;
    public string WimFileName => Path.GetFileName(WimPath) ?? "";
    public string WimFolder => Path.GetDirectoryName(WimPath) ?? "";
    public string Elapsed => StepViewModel.Format(_elapsed.Elapsed);
    public bool CanReorder => Updates.Count > 1;

    /// <summary>Says what's missing, so a disabled Start button is never a mystery.</summary>
    public string StartHint =>
        WimPath is null ? "Choose a WIM file to begin."
        : IsReadingImage ? "Reading the image…"
        : ImageError is not null ? "Choose a different WIM file."
        : SelectedEdition is null ? "Choose an edition."
        : Updates.Count == 0 ? "Add at least one update."
        : "This can take an hour or more. Your original WIM won't change.";

    private bool CanStart =>
        Screen == Screen.Setup && !IsReadingImage && !IsCleaningLeftovers &&
        SelectedEdition is not null && Updates.Count > 0 && OutputPath is not null;

    partial void OnSelectedEditionChanged(ImageEdition? value) => RefreshReadiness();
    partial void OnIsReadingImageChanged(bool value) => RefreshReadiness();
    partial void OnIsCleaningLeftoversChanged(bool value) => RefreshReadiness();
    partial void OnScreenChanged(Screen value) => RefreshReadiness();
    partial void OnCanCancelChanged(bool value) => CancelCommand.NotifyCanExecuteChanged();
    partial void OnIsCancellingChanged(bool value) => CancelCommand.NotifyCanExecuteChanged();

    private void RefreshReadiness()
    {
        OnPropertyChanged(nameof(StartHint));
        StartCommand.NotifyCanExecuteChanged();
        FindUpdatesCommand.NotifyCanExecuteChanged();
        ChooseWimCommand.NotifyCanExecuteChanged();
        RemoveLeftoversCommand.NotifyCanExecuteChanged();
    }

    private bool IsIdle => !IsReadingImage && !IsCleaningLeftovers;

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task ChooseWim()
    {
        if (FileManager.SelectFile(Resources.FileFilterWim) is { } path)
        {
            await LoadImageAsync(path);
        }
    }

    public async Task LoadImageAsync(string path)
    {
        Editions.Clear();
        SelectedEdition = null;
        ImageError = null;
        WimPath = path;
        OutputPath = FileManager.SuggestOutputPath(path);
        _confirmedOverwrite = null;
        IsReadingImage = true;
        try
        {
            foreach (var edition in await Task.Run(() => _servicing.GetEditions(path)))
            {
                Editions.Add(edition);
            }

            // With several editions the choice matters, so leave it to the user.
            SelectedEdition = Editions.Count == 1 ? Editions[0] : null;
        }
        catch (Exception e)
        {
            ImageError = $"Couldn't read this WIM. {DismError.Describe(e)}";
        }
        finally
        {
            IsReadingImage = false;
        }
    }

    private bool CanFindUpdates => IsIdle && SelectedEdition is not null;

    [RelayCommand(CanExecute = nameof(CanFindUpdates))]
    private void FindUpdates()
    {
        Screen = Screen.Finding;
        Finder.Open(SelectedEdition!);
    }

    private void FinishFinding(IReadOnlyList<UpdateFile> files)
    {
        AddUpdates(files);
        Screen = Screen.Setup;
    }

    [RelayCommand]
    private void ChooseUpdates() => AddUpdates(FileManager.SelectFiles(Resources.FileFilterMsu));

    public void AddUpdates(IEnumerable<string> paths) => AddUpdates(paths.Select(UpdateFile.FromPath).ToList());

    private void AddUpdates(IReadOnlyList<UpdateFile> files)
    {
        var added = files
            .Where(file => !Updates.Any(u => string.Equals(u.Path, file.Path, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(file => UpdateFile.KbNumber(file.Path) ?? int.MaxValue);
        foreach (var file in added.ToList())
        {
            Updates.Add(file);
        }
    }

    [RelayCommand]
    private void RemoveUpdate(UpdateFile update) => Updates.Remove(update);

    private bool CanMoveUp(UpdateFile? update) => update is not null && Updates.IndexOf(update) > 0;

    private bool CanMoveDown(UpdateFile? update) => update is not null && Updates.IndexOf(update) is >= 0 and var i && i < Updates.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp(UpdateFile update) => Move(update, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown(UpdateFile update) => Move(update, 1);

    private void Move(UpdateFile update, int offset)
    {
        var from = Updates.IndexOf(update);
        Updates.Move(from, from + offset);
    }

    [RelayCommand]
    private void ChooseOutput()
    {
        if (OutputPath is not null && FileManager.SelectSavePath(Resources.FileFilterWim, OutputPath) is { } path)
        {
            OutputPath = path;
            _confirmedOverwrite = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task Start()
    {
        var request = new UpdateRequest(
            WimPath!, SelectedEdition!, Updates.Select(u => u.Path).ToList(), OutputPath!,
            OverwriteOutput: OutputPath == _confirmedOverwrite, CleanUp);

        Steps.Clear();
        foreach (var title in UpdateRunner.PlanSteps(request))
        {
            Steps.Add(new StepViewModel(title));
        }

        using var cancellation = _cancellation = new CancellationTokenSource();
        Outcome = null;
        StepProgress = 0;
        IsCancelling = false;
        RunTitle = "Updating image";
        RunMessage = $"{WimFileName} · {request.Edition.Name}";
        Screen = Screen.Running;
        _elapsed.Restart();
        _clock.Start();

        UpdateOutcome outcome;
        try
        {
            Directory.CreateDirectory(_logDirectory);
            _servicing.LogPath = Path.Combine(_logDirectory, $"{DateTime.Now:yyyy-MM-dd_HHmmss}.log");
            var reporter = new Reporter(this, Dispatcher.CurrentDispatcher);
            outcome = await Task.Run(() => _runner.Run(request, reporter, cancellation.Token));
        }
        catch (Exception e)
        {
            outcome = new UpdateOutcome(UpdateStatus.Failed, DismError.Describe(e));
        }

        _elapsed.Stop();
        _clock.Stop();
        _cancellation = null;
        CanCancel = false;
        IsCancelling = false;
        OnPropertyChanged(nameof(Elapsed));
        RunTitle = outcome.Status switch
        {
            UpdateStatus.Succeeded => "Image ready",
            UpdateStatus.Cancelled => "Update cancelled",
            _ => "Update failed"
        };
        RunMessage = outcome.Message;
        Outcome = outcome.Status;
        Screen = Screen.Finished;
    }

    private bool CanCancelNow => CanCancel && !IsCancelling;

    [RelayCommand(CanExecute = nameof(CanCancelNow))]
    private void Cancel()
    {
        IsCancelling = true;
        RunTitle = "Cancelling";
        _cancellation?.Cancel();
    }

    [RelayCommand]
    private void BackToSetup()
    {
        // The suggested name is taken now, so suggest the next one.
        if (Outcome == UpdateStatus.Succeeded && WimPath is not null)
        {
            OutputPath = FileManager.SuggestOutputPath(WimPath);
            _confirmedOverwrite = null;
        }

        HasLeftovers = _runner.FindLeftovers().Count > 0;
        Screen = Screen.Setup;
    }

    [RelayCommand]
    private void ShowOutput() => Process.Start("explorer.exe", $"/select,\"{OutputPath}\"");

    [RelayCommand]
    private void ShowLogs() => Process.Start("explorer.exe", $"\"{_logDirectory}\"");

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private async Task RemoveLeftovers()
    {
        IsCleaningLeftovers = true;
        LeftoverError = null;
        try
        {
            await Task.Run(_runner.RemoveLeftovers);
        }
        catch (Exception e)
        {
            LeftoverError = DismError.Describe(e);
        }
        finally
        {
            HasLeftovers = _runner.FindLeftovers().Count > 0;
            IsCleaningLeftovers = false;
        }
    }

    private sealed class Reporter(MainViewModel owner, Dispatcher dispatcher) : IUpdateReporter
    {
        private int _lastPercent = -1;

        public void StepChanged(int step, StepState state, string? detail)
        {
            _lastPercent = -1;
            dispatcher.BeginInvoke(() =>
            {
                owner.Steps[step].State = state;
                owner.Steps[step].Detail = detail;
                owner.StepProgress = 0;
            });
        }

        public void Progress(int step, double fraction)
        {
            var percent = (int)(fraction * 100);
            if (percent != _lastPercent)
            {
                _lastPercent = percent;
                dispatcher.BeginInvoke(() =>
                {
                    owner.StepProgress = fraction;
                    owner.Steps[step].Timing = $"{percent}%";
                });
            }
        }

        public void CancellableChanged(bool cancellable) =>
            dispatcher.BeginInvoke(() => owner.CanCancel = cancellable);
    }
}
