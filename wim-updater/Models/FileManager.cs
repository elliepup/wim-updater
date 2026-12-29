using System.IO;
using Microsoft.Win32;

namespace wim_updater.Models;

public static class FileManager
{
    public static string? SelectFile(string filter)
    {
        var dialog = new OpenFileDialog { Filter = filter, Title = Resources.MessageFileSelectOneFile };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public static IReadOnlyList<string> SelectFiles(string filter)
    {
        var dialog = new OpenFileDialog
        {
            Filter = filter,
            Title = Resources.MessageFileSelectManyFiles,
            Multiselect = true
        };
        return dialog.ShowDialog() == true ? dialog.FileNames : [];
    }

    /// <summary>The dialog itself asks before accepting a file that already exists.</summary>
    public static string? SelectSavePath(string filter, string currentPath)
    {
        var dialog = new SaveFileDialog
        {
            Filter = filter,
            Title = Resources.MessageFileSaveAs,
            FileName = Path.GetFileName(currentPath),
            InitialDirectory = Path.GetDirectoryName(currentPath)
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>"install.wim" becomes "install_updated.wim", numbered if that name is taken.</summary>
    public static string SuggestOutputPath(string wimPath)
    {
        var stem = Path.Combine(
            Path.GetDirectoryName(wimPath) ?? "",
            Path.GetFileNameWithoutExtension(wimPath) + "_updated");
        var candidate = stem + ".wim";
        for (var i = 2; File.Exists(candidate); i++)
        {
            candidate = $"{stem} ({i}).wim";
        }

        return candidate;
    }

    public static string BytesToString(long byteCount)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];
        if (byteCount <= 0)
        {
            return "0 B";
        }

        var place = Convert.ToInt32(Math.Floor(Math.Log(byteCount, 1024)));
        return $"{Math.Round(byteCount / Math.Pow(1024, place), 1)} {units[place]}";
    }
}
