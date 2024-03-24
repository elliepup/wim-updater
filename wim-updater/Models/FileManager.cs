using Microsoft.Win32;

namespace wim_updater.Models;

public static class FileManager
{
    public static string SelectFile(string filter)
    {
        var dialog = new OpenFileDialog
        { 
            Filter = filter,
            Title = "Select one file"
        };
        dialog.ShowDialog();
        return dialog.FileName;
    }
    
    public static IEnumerable<string> SelectFiles(string filter)
    {
        var dialog = new OpenFileDialog
        { 
            Filter = filter,
            Title = "Select multiple files",
            Multiselect = true
        };
        dialog.ShowDialog();
        return dialog.FileNames;
    }
}