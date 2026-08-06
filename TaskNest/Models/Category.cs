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

    // ── 隐私分类（密码） ──
    // 有 PasswordHash 即为隐私分类；其余字段负责锁定状态持久化。

    private string _passwordHash = "";
    public string PasswordHash
    {
        get => _passwordHash;
        set { _passwordHash = value; OnPropertyChanged(); }
    }

    private string _passwordSalt = "";
    public string PasswordSalt
    {
        get => _passwordSalt;
        set { _passwordSalt = value; OnPropertyChanged(); }
    }

    private int _failedAttempts;
    public int FailedAttempts
    {
        get => _failedAttempts;
        set { _failedAttempts = value; OnPropertyChanged(); }
    }

    private bool _isLocked;
    public bool IsLocked
    {
        get => _isLocked;
        set { _isLocked = value; OnPropertyChanged(); }
    }

    /// <summary>会话内解锁状态（重启/重新加载后自动回到锁定）。不持久化。</summary>
    private bool _isUnlocked;
    [JsonIgnore]
    public bool IsUnlocked
    {
        get => _isUnlocked;
        set { _isUnlocked = value; OnPropertyChanged(); }
    }

    /// <summary>是否隐私分类（设置了密码）。</summary>
    [JsonIgnore]
    public bool IsPrivacyCategory => !string.IsNullOrEmpty(_passwordHash);

    /// <summary>当前是否允许修改内容（非隐私分类恒为 true；隐私分类需解锁且未锁死）。</summary>
    [JsonIgnore]
    public bool CanModify => !IsPrivacyCategory || (_isUnlocked && !_isLocked);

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
