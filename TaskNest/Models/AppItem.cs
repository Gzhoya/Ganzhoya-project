using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;
using System.Windows.Media;

namespace InPro.Models;

public class AppItem : INotifyPropertyChanged
{
    private ICommand? _launchCommand;
    [JsonIgnore]
    public ICommand? LaunchCommand
    {
        get => _launchCommand;
        set { _launchCommand = value; OnPropertyChanged(); }
    }
    private string _id = Guid.NewGuid().ToString("N")[..8];
    public string Id
    {
        get => _id;
        set { _id = value; OnPropertyChanged(); }
    }

    private string _name = "";
    public string Name
    {
        get => _name;
        set { _name = value; OnPropertyChanged(); }
    }

    private int _sortOrder;
    public int SortOrder
    {
        get => _sortOrder;
        set { _sortOrder = value; OnPropertyChanged(); }
    }

    private string _targetPath = "";
    public string TargetPath
    {
        get => _targetPath;
        set { _targetPath = value; OnPropertyChanged(); }
    }

    private string _arguments = "";
    public string Arguments
    {
        get => _arguments;
        set { _arguments = value; OnPropertyChanged(); }
    }

    private string _workingDir = "";
    public string WorkingDir
    {
        get => _workingDir;
        set { _workingDir = value; OnPropertyChanged(); }
    }

    private string _iconPath = "";
    public string IconPath
    {
        get => _iconPath;
        set { _iconPath = value; OnPropertyChanged(); }
    }

    private bool _runAsAdmin;
    public bool RunAsAdmin
    {
        get => _runAsAdmin;
        set { _runAsAdmin = value; OnPropertyChanged(); }
    }

    private string _searchText = "";
    [JsonIgnore]
    public string SearchText
    {
        get => _searchText;
        set { _searchText = value; OnPropertyChanged(); }
    }

    private ImageSource? _iconSource;
    [JsonIgnore]
    public ImageSource? IconSource
    {
        get => _iconSource;
        set { _iconSource = value; OnPropertyChanged(); }
    }

    private bool _isSelected;
    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
