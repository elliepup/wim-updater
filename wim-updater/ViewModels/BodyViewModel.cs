using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

using wim_updater.Models;
using wim_updater.Structs;

namespace wim_updater.ViewModels;

public class BodyViewModel : ViewModel
{
    public string WimFileName
    {
        get => _wimFileName;
        set => SetProperty(ref _wimFileName, value);
    }
    private string _wimFileName = "No WIM File Selected"; // Default value, we can change this later
    
    public MsuFile SelectedMsuFile
    {
        get => _selectedMsuFile;
        set => SetProperty(ref _selectedMsuFile, value);
    }
    private MsuFile _selectedMsuFile;
    
    public ObservableCollection<MsuFile> MsuFileCollection
    {
        get => _msuFileCollection;
        set => SetProperty(ref _msuFileCollection, value);
    }
    private ObservableCollection<MsuFile> _msuFileCollection = [];

    public ICommand? SelectFileCommand
    {
        get => _selectFileCommand;
        set => SetProperty(ref _selectFileCommand, value);
    }
    private ICommand? _selectFileCommand;
    
    public ICommand? AddFilesCommand
    {
        get => _addFilesCommand;
        set => SetProperty(ref _addFilesCommand, value);
    }
    private ICommand? _addFilesCommand;
    
    public ICommand? RemoveFilesCommand
    {
        get => _removeFilesCommand;
        set => SetProperty(ref _removeFilesCommand, value);
    }
    private ICommand? _removeFilesCommand;
    
    
    public BodyViewModel()
    {
        SelectFileCommand = new RelayCommand(SelectFile);
        AddFilesCommand = new RelayCommand(AddFiles);
        RemoveFilesCommand = new RelayCommand(RemoveFiles);
    }

    private void SelectFile()
    {
        WimFileName = FileManager.SelectFile("WIM Files (*.wim)|*.wim");
    }

    private void AddFiles()
    {
        var newFiles = FileManager.SelectFiles("MSU Files (*.msu)|*.msu")
            .Select(file => new MsuFile { FilePath = file, FileSize = new FileInfo(file).Length });
        MsuFileCollection = new ObservableCollection<MsuFile>(newFiles);
    }
    
    private void RemoveFiles()
    {
        MsuFileCollection.Remove(SelectedMsuFile);
    }
}