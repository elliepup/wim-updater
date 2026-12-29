using System.IO;
using wim_updater.Models;
using wim_updater.Services;
using wim_updater.ViewModels;
using Xunit;

namespace wim_updater.Tests;

public sealed class FindUpdatesTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("wim-updater-find").FullName;
    private readonly FakeCatalog _catalog = new();
    private IReadOnlyList<UpdateFile>? _finished;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private FindUpdatesViewModel Open(string version)
    {
        var finder = new FindUpdatesViewModel(_catalog, _directory, files => _finished = files);
        finder.Open(new ImageEdition(1, "Windows 11 Enterprise", version, "x64"));
        return finder;
    }

    private static IEnumerable<string> Selected(FindUpdatesViewModel finder) =>
        finder.Items.Where(item => item.IsSelected).Select(item => item.Update.Kb);

    [Fact]
    public void Suggests_the_newest_regular_update_of_each_kind()
    {
        var finder = Open("10.0.26200.1");

        Assert.Equal("25H2", finder.SelectedRelease?.Version);
        Assert.Equal(["KB5143899", "KB5137282"], Selected(finder));
        Assert.DoesNotContain(finder.Items, item => item.Update.IsPreview);
        Assert.All(finder.Items, item => Assert.Contains("x64", item.Details));

        finder.ShowPreviews = true;
        Assert.Contains(finder.Items, item => item.Update.IsPreview);
        Assert.Equal(["KB5143899", "KB5137282"], Selected(finder));
    }

    [Fact]
    public void Does_not_suggest_what_the_image_already_has()
    {
        var finder = Open("10.0.26200.300");

        Assert.Equal(["KB5137282"], Selected(finder));
        Assert.All(finder.Items.Where(i => i.Update.Kind == UpdateKind.Windows), item => Assert.True(item.IsInImage));
    }

    [Fact]
    public void Choosing_an_older_update_replaces_the_newer_one()
    {
        var finder = Open("10.0.26200.1");

        finder.Items.Single(item => item.Update.Kb == "KB5143579").IsSelected = true;

        Assert.Equal(["KB5143579", "KB5137282"], Selected(finder));
    }

    [Theory]
    [InlineData("10.0.99999.1")]
    [InlineData("10.0.22621.7584")]
    public void Asks_for_the_version_when_the_build_is_not_conclusive(string version)
    {
        var finder = Open(version);

        Assert.Null(finder.SelectedRelease);
        Assert.Empty(finder.Items);
        Assert.False(finder.DownloadCommand.CanExecute(null));
    }

    [Fact]
    public async Task Downloads_prerequisites_beside_the_update_but_lists_only_the_update()
    {
        var finder = Open("10.0.26200.1");
        finder.Items.Single(item => item.Update.Kb == "KB5137282").IsSelected = false;

        await finder.DownloadCommand.ExecuteAsync(null);

        Assert.Null(finder.Error);
        var file = Assert.Single(_finished!);
        Assert.Equal("windows11.0-kb5143899-x64.msu", file.FileName);
        Assert.Equal("Includes KB5043080", file.Note);
        Assert.Equal(2, Directory.GetFiles(Path.GetDirectoryName(file.Path)!).Length);
    }

    private sealed class FakeCatalog : IUpdateCatalog
    {
        private static CatalogUpdate Update(string kb, UpdateKind kind, int day, int? revision = null, bool preview = false) =>
            new(kb, kb, kind, preview, new DateOnly(2026, 12, day), 1, revision);

        public Task<IReadOnlyList<CatalogUpdate>> SearchAsync(WindowsRelease release, string architecture, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<CatalogUpdate>>(
            [
                Update("KB5150000", UpdateKind.Windows, 20, 299, preview: true),
                Update("KB5143899", UpdateKind.Windows, 11, 300),
                Update("KB5143579", UpdateKind.Windows, 8, 200),
                Update("KB5137282", UpdateKind.DotNet, 8)
            ]);

        public Task<IReadOnlyList<CatalogFile>> GetFilesAsync(CatalogUpdate update, CancellationToken token) =>
            Task.FromResult<IReadOnlyList<CatalogFile>>(
            [
                new(new Uri("https://x.microsoft.com/a"), "windows11.0-kb5043080-x64.msu", "h", null),
                new(new Uri("https://x.microsoft.com/b"), "windows11.0-kb5143899-x64.msu", "h", null)
            ]);

        public Task<string> DownloadAsync(CatalogFile file, string directory, Action<long, long?> progress, CancellationToken token)
        {
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, file.Name);
            File.WriteAllText(path, "x");
            progress(1, 1);
            return Task.FromResult(path);
        }
    }
}
