using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Media;

namespace InPro.Models;

public class Category : INotifyPropertyChanged
{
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

    private string _icon = "";
    public string Icon
    {
        get => _icon;
        set { _icon = value; OnPropertyChanged(); }
    }

    private string _customIcon = "";
    public string CustomIcon
    {
        get => _customIcon;
        set
        {
            _customIcon = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCustomIcon));
        }
    }

    private int _sortOrder;
    public int SortOrder
    {
        get => _sortOrder;
        set { _sortOrder = value; OnPropertyChanged(); }
    }

    public ObservableCollection<AppItem> Items { get; set; } = new();

    [JsonIgnore]
    public bool HasCustomIcon => !string.IsNullOrEmpty(_customIcon) && File.Exists(_customIcon);

    private ImageSource? _customIconSource;
    [JsonIgnore]
    public ImageSource? CustomIconSource
    {
        get => _customIconSource;
        set { _customIconSource = value; OnPropertyChanged(); }
    }

    private bool _isSelected;
    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    private bool _isEditing;
    [JsonIgnore]
    public bool IsEditing
    {
        get => _isEditing;
        set { _isEditing = value; OnPropertyChanged(); }
    }

    private string _editName = "";
    [JsonIgnore]
    public string EditName
    {
        get => _editName;
        set { _editName = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
