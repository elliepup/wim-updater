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
        private set => SetProperty(ref _wimFileName, value);
    }

    private string _wimFileName = Resources.MessageNoWimFileSelected;
    
    public MsuFile SelectedMsuFile
    {
        get => _selectedMsuFile;
        set => SetProperty(ref _selectedMsuFile, value);
    }
    private MsuFile _selectedMsuFile;
    
    public ObservableCollection<MsuFile> MsuFileCollection
    {
        get => _msuFileCollection;
        private set => SetProperty(ref _msuFileCollection, value);
    }
    private ObservableCollection<MsuFile> _msuFileCollection = [];

    public ICommand? SelectWimFileCommand
    {
        get => _selectWimFileCommand;
        set => SetProperty(ref _selectWimFileCommand, value);
    }
    private ICommand? _selectWimFileCommand;
    
    public ICommand? RemoveWimFileCommand
    {
        get => _removeWimFileCommand;
        set => SetProperty(ref _removeWimFileCommand, value);
    }
    private ICommand? _removeWimFileCommand;
    
    public ICommand? AddMsuFilesCommand
    {
        get => _addMsuFilesCommand;
        set => SetProperty(ref _addMsuFilesCommand, value);
    }
    private ICommand? _addMsuFilesCommand;
    
    public ICommand? RemoveMsuFileCommand
    {
        get => _removeMsuFileCommand;
        set => SetProperty(ref _removeMsuFileCommand, value);
    }
    private ICommand? _removeMsuFileCommand;
    
    public ICommand? UpdateWimCommand
    {
        get => _updateWimCommand;
        set => SetProperty(ref _updateWimCommand, value);
    }
    private ICommand? _updateWimCommand;
    
    
    public BodyViewModel()
    {
        SelectWimFileCommand = new RelayCommand(SelectWimFileExecute);
        RemoveWimFileCommand = new RelayCommand(RemoveWimFileExecute);
        AddMsuFilesCommand = new RelayCommand(AddMsuFilesExecute);
        RemoveMsuFileCommand = new RelayCommand(RemoveMsuFileExecute);
        UpdateWimCommand = new RelayCommand(UpdateWimExecute);
    }

    private void SelectWimFileExecute() => WimFileName = FileManager.SelectFile(Resources.FileFilterWim);
    
    private void RemoveWimFileExecute() => WimFileName = Resources.MessageNoWimFileSelected; // TODO - use resources

    private void AddMsuFilesExecute()
    {
        var newFiles = FileManager.SelectFiles(Resources.FileFilterMsu)
            .Select(file => new MsuFile 
                { FilePath = file, FileSize = FileManager.BytesToString(new FileInfo(file).Length)});
        
        MsuFileCollection = new ObservableCollection<MsuFile>(newFiles);
    }
    
    private void RemoveMsuFileExecute() => MsuFileCollection.Remove(SelectedMsuFile);
    
    private void UpdateWimExecute() => WimManager
                                        .UpdateWim(WimFileName, MsuFileCollection.Select(msu => msu.FilePath));
}