using System.Collections.ObjectModel;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using wim_updater.Models;
using wim_updater.Services;

namespace wim_updater.ViewModels;

public partial class CatalogItemViewModel(CatalogUpdate update, string architecture, bool isInImage, bool isFirstOfKind) : ObservableObject
{
    public CatalogUpdate Update { get; } = update;
    public bool IsInImage { get; } = isInImage;

    /// <summary>Set on the first update of each kind, which carries the group's heading.</summary>
    public string? Heading { get; } = !isFirstOfKind ? null
        : update.Kind == UpdateKind.DotNet ? ".NET Framework" : "Windows cumulative update";

    public string Title => Update.Kb;
    public string Details => $"{Update.Released:MMMM d, yyyy} · {architecture}";
    public string Size => FileManager.BytesToString(Update.Bytes);
    public string? Tag => IsInImage ? "Already in this image" : Update.IsPreview ? "Preview" : null;
    public string AccessibleName => $"{Title}, {Details}, {Size}, {Tag}";

    [ObservableProperty] private bool _isSelected;
}

public partial class FindUpdatesViewModel(
    IUpdateCatalog catalog, string downloadDirectory, Action<IReadOnlyList<UpdateFile>> finish) : ObservableObject
{
    private IReadOnlyList<CatalogUpdate> _found = [];
    private CancellationTokenSource? _work;
    private string _architecture = "";
    private Version? _imageVersion;

    public IReadOnlyList<WindowsRelease> Releases => WindowsRelease.All;
    public ObservableCollection<CatalogItemViewModel> Items { get; } = [];

    [ObservableProperty] private WindowsRelease? _selectedRelease;
    [ObservableProperty] private bool _showPreviews;
    [ObservableProperty] private bool _isSearching;
    [ObservableProperty] private bool _isDownloading;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string? _error;

    public bool IsBusy => IsSearching || IsDownloading;
    private bool CanDownload => !IsBusy && Items.Any(item => item.IsSelected);

    partial void OnIsSearchingChanged(bool value) => Refresh();
    partial void OnIsDownloadingChanged(bool value) => Refresh();
    partial void OnShowPreviewsChanged(bool value) => ShowResults();

    partial void OnSelectedReleaseChanged(WindowsRelease? value)
    {
        if (value is not null)
        {
            SearchCommand.Execute(null);
        }
    }

    /// <summary>Starts a search for the given image.</summary>
    public void Open(ImageEdition edition)
    {
        _architecture = edition.Architecture;
        _imageVersion = Version.TryParse(edition.Version, out var version) ? version : null;
        _found = [];
        Items.Clear();
        Error = null;
        Status = "";

        SelectedRelease = null;
        SelectedRelease = WindowsRelease.ForBuild(_imageVersion?.Build ?? 0);
        if (SelectedRelease is null)
        {
            Status = _imageVersion?.Build == 22621
                ? "This image could be 22H2 or 23H2. Choose its Windows version."
                : "Choose the image's Windows version.";
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task Search()
    {
        if (SelectedRelease is not { } release)
        {
            return;
        }

        using var work = Begin();
        IsSearching = true;
        _found = [];
        Items.Clear();
        Status = "Searching the Microsoft Update Catalog…";
        try
        {
            var found = await catalog.SearchAsync(release, _architecture, work.Token);
            if (_work == work)
            {
                _found = found;
                ShowResults();
            }
        }
        catch (Exception e) when (_work == work)
        {
            Status = "";
            Error = Describe(e);
        }
        catch (OperationCanceledException)
        {
            // A newer search replaced this one.
        }
        catch (Exception) when (_work != work)
        {
            // Likewise.
        }
        finally
        {
            if (_work == work)
            {
                _work = null;
                IsSearching = false;
            }
        }
    }

    [RelayCommand(CanExecute = nameof(CanDownload))]
    private async Task Download()
    {
        var chosen = Items.Where(item => item.IsSelected).Select(item => item.Update).ToList();
        using var work = Begin();
        IsDownloading = true;
        try
        {
            var files = new List<UpdateFile>();
            foreach (var update in chosen)
            {
                files.Add(await DownloadUpdateAsync(update, work.Token));
            }

            Status = "";
            finish(files);
        }
        catch (Exception e)
        {
            Status = "";
            Error = work.IsCancellationRequested ? null : Describe(e);
        }
        finally
        {
            _work = null;
            IsDownloading = false;
        }
    }

    /// <summary>Cancels a download, or goes back if there isn't one.</summary>
    [RelayCommand]
    private void Leave()
    {
        var wasDownloading = IsDownloading;
        _work?.Cancel();
        if (!wasDownloading)
        {
            _work = null;
            IsSearching = false;
            finish([]);
        }
    }

    private async Task<UpdateFile> DownloadUpdateAsync(CatalogUpdate update, CancellationToken token)
    {
        Status = $"Getting {update.Kb}…";
        DownloadProgress = 0;
        var files = await catalog.GetFilesAsync(update, token);
        var kb = UpdateFile.KbNumber(update.Kb);
        var main = files.FirstOrDefault(file => UpdateFile.KbNumber(file.Name) == kb)
                   ?? throw new CatalogException($"The catalog didn't list a file for {update.Kb}.");

        // DISM looks for prerequisites beside the main file and installs whichever ones the image needs.
        var directory = Path.Combine(downloadDirectory, $"{update.Kb}-{_architecture}");
        var ui = SynchronizationContext.Current;
        foreach (var file in files)
        {
            var name = UpdateFile.TitleFor(file.Name);
            var label = file == main ? name : $"{name}, needed by {update.Kb}";
            Status = $"Checking {label}…";
            DownloadProgress = 0;

            var lastPercent = -1;
            await Task.Run(() => catalog.DownloadAsync(file, directory, (received, total) =>
            {
                var percent = total > 0 ? (int)(received * 100 / total.Value) : 0;
                if (percent == lastPercent)
                {
                    return;
                }

                lastPercent = percent;
                ui?.Post(_ =>
                {
                    if (IsDownloading)
                    {
                        DownloadProgress = percent / 100d;
                        Status = percent == 100
                            ? $"Checking {label}…"
                            : $"Downloading {label}: {FileManager.BytesToString(received)} of {FileManager.BytesToString(total ?? received)}";
                    }
                }, null);
            }, token), token);
        }

        var prerequisites = files.Where(file => file != main).Select(file => UpdateFile.TitleFor(file.Name)).ToList();
        return UpdateFile.FromPath(Path.Combine(directory, main.Name)) with
        {
            Note = prerequisites.Count > 0 ? $"Includes {string.Join(", ", prerequisites)}" : null
        };
    }

    private CancellationTokenSource Begin()
    {
        _work?.Cancel();
        Error = null;
        return _work = new CancellationTokenSource();
    }

    private void ShowResults()
    {
        Items.Clear();
        foreach (var kind in Enum.GetValues<UpdateKind>())
        {
            var items = _found
                .Where(update => update.Kind == kind && (ShowPreviews || !update.IsPreview))
                .Take(4)
                .Select((update, i) => new CatalogItemViewModel(update, _architecture, IsInImage(update), i == 0))
                .ToList();

            // Cumulative updates replace each other, so the newest regular one is all most images need.
            if (items.FirstOrDefault(item => !item.Update.IsPreview) is { IsInImage: false } newest)
            {
                newest.IsSelected = true;
            }

            foreach (var item in items)
            {
                item.PropertyChanged += (_, _) => KeepOneOfEachKind(item);
                Items.Add(item);
            }
        }

        Status = Items.Count == 0 && SelectedRelease is not null && !IsDownloading
            ? $"No updates found for {SelectedRelease.Name} {_architecture}."
            : "";
        Refresh();
    }

    private void KeepOneOfEachKind(CatalogItemViewModel changed)
    {
        if (changed.IsSelected)
        {
            foreach (var other in Items.Where(item => item != changed && item.Update.Kind == changed.Update.Kind))
            {
                other.IsSelected = false;
            }
        }

        Refresh();
    }

    private bool IsInImage(CatalogUpdate update) =>
        update.Revision is { } revision &&
        _imageVersion is { } version &&
        version.Build == SelectedRelease?.Build &&
        revision <= version.Revision;

    private void Refresh()
    {
        OnPropertyChanged(nameof(IsBusy));
        DownloadCommand.NotifyCanExecuteChanged();
    }

    private static string Describe(Exception e) => e is HttpRequestException
        ? $"Couldn't reach the Microsoft Update Catalog. Check your connection or proxy. ({e.Message})"
        : e.Message;
}
