using Microsoft.Win32;

namespace wim_updater.Models;

public static class FileManager
{
    public static string SelectFile(string filter)
    {
        var dialog = new OpenFileDialog
        { 
            Filter = filter,
            Title = Resources.MessageFileSelectOneFile
        };
        dialog.ShowDialog();
        return dialog.FileName;
    }
    
    public static IEnumerable<string> SelectFiles(string filter)
    {
        var dialog = new OpenFileDialog
        { 
            Filter = filter,
            Title = Resources.MessageFileSelectManyFiles,
            Multiselect = true
        };
        dialog.ShowDialog();
        return dialog.FileNames;
    }

    public static string BytesToString(long byteCount)
    {
        string[] suf = ["B", "KB", "MB", "GB", "TB", "PB", "EB"]; //Longs run out around EB
        if (byteCount == 0)
            return "0" + suf[0];
        
        var bytes = Math.Abs(byteCount);
        var place = Convert.ToInt32(Math.Floor(Math.Log(bytes, 1024)));
        var num = Math.Round(bytes / Math.Pow(1024, place), 1);
        return Math.Sign(byteCount) * num + suf[place];
    }
}