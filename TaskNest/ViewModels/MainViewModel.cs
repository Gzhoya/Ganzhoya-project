using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using InPro.Models;
using InPro.Services;

namespace InPro.ViewModels;

public class MainViewModel : INotifyPropertyChanged
{
    private readonly ConfigService _cfg = ConfigService.Instance;
    private AppConfig _config = null!;
    private int _iconSize = 48;

    public ObservableCollection<Category> Categories { get; } = new();
    public ObservableCollection<AppItem> FilteredItems { get; } = new();

    private Category? _selectedCategory;
    public Category? SelectedCategory
    {
        get => _selectedCategory;
        set
        {
            if (_selectedCategory == value) return;
            if (_selectedCategory != null) _selectedCategory.IsSelected = false;
            _selectedCategory = value;
            if (_selectedCategory != null) _selectedCategory.IsSelected = true;
            RefreshItems();
            OnPropertyChanged();
        }
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set { _searchText = value ?? ""; OnPropertyChanged(); RefreshItems(); }
    }

    public int IconSize
    {
        get => _iconSize;
        set { _iconSize = value; OnPropertyChanged(); OnPropertyChanged(nameof(IconSizeHalf)); }
    }
    public int IconSizeHalf => _iconSize / 2;

    private AppItem? _selectedAppItem;
    public AppItem? SelectedAppItem
    {
        get => _selectedAppItem;
        set
        {
            if (_selectedAppItem == value) return;
            if (_selectedAppItem != null) _selectedAppItem.IsSelected = false;
            _selectedAppItem = value;
            if (_selectedAppItem != null) _selectedAppItem.IsSelected = true;
            OnPropertyChanged();
        }
    }

    private string _emptyHint = "点击左侧分类查看软件";
    public string EmptyHint
    {
        get => _emptyHint;
        set { _emptyHint = value; OnPropertyChanged(); }
    }

    private bool _bottomBarExpanded = true;
    public bool BottomBarExpanded
    {
        get => _bottomBarExpanded;
        set
        {
            _bottomBarExpanded = value;
            _config.Settings.BottomBarExpanded = value;
            OnPropertyChanged();
            _cfg.SaveImmediate(_config);
        }
    }

    public ICommand SelectCategoryCmd { get; }
    public ICommand AddCategoryCmd { get; }
    public ICommand RenameCategoryCmd { get; }
    public ICommand DeleteCategoryCmd { get; }
    public ICommand LaunchItemCmd { get; }
    public ICommand EditItemCmd { get; }
    public ICommand DeleteItemCmd { get; }
    public ICommand OpenLocationCmd { get; }
    public ICommand RunAsAdminCmd { get; }

    public MainViewModel()
    {
        SelectCategoryCmd = new RelayCommand<Category>(c => SelectedCategory = c);
        AddCategoryCmd = new RelayCommand(() => { });
        RenameCategoryCmd = new RelayCommand<Category>(_ => { });
        DeleteCategoryCmd = new RelayCommand<Category>(DeleteCategory);
        LaunchItemCmd = new RelayCommand<AppItem>(LaunchItem);
        EditItemCmd = new RelayCommand<AppItem>(EditItem);
        DeleteItemCmd = new RelayCommand<AppItem>(DeleteItem);
        OpenLocationCmd = new RelayCommand<AppItem>(OpenLocation);
        RunAsAdminCmd = new RelayCommand<AppItem>(RunAsAdmin);
        SelectAppItemCmd = new RelayCommand<AppItem>(item => SelectedAppItem = item);
    }

    public ICommand SelectAppItemCmd { get; }

    private void WireItemCommands(IEnumerable<AppItem> items)
    {
        foreach (var item in items)
        {
            var captured = item;
            item.LaunchCommand = new RelayCommand<AppItem>(_ => LaunchItem(captured));
        }
    }

    public void Load()
    {
        _config = _cfg.Load();
        IconSize = _config.Settings.IconSize;
        _bottomBarExpanded = _config.Settings.BottomBarExpanded;
        Categories.Clear();
        foreach (var c in _config.Categories.OrderBy(c => c.SortOrder))
        {
            var sortedItems = c.Items.OrderBy(i => i.SortOrder).ToList();
            c.Items.Clear();
            foreach (var item in sortedItems)
                c.Items.Add(item);
            WireItemCommands(c.Items);
            Categories.Add(c);
        }

        OnPropertyChanged(nameof(BottomBarExpanded));
        OnPropertyChanged(nameof(PrivacyCategory));

        if (SelectedCategory == null && Categories.Count > 0)
            SelectedCategory = Categories[0];
        else
            RefreshItems();
    }

    /// <summary>当前唯一的隐私分类（设置了密码的分类）；没有则返回 null。</summary>
    public Category? PrivacyCategory => Categories.FirstOrDefault(c => c.IsPrivacyCategory);

    /// <summary>
    /// 创建隐私分类（设置密码）。已有隐私分类时返回 false 拒绝创建。
    /// 创建后立即解锁选中。
    /// </summary>
    public bool CreatePrivacyCategory(string name, string icon, string password)
    {
        if (PrivacyCategory != null) return false;
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(password)) return false;

        var salt = PrivacyService.NewSaltHex();
        var cat = new Category
        {
            Name = name.Trim(),
            Icon = icon,
            SortOrder = Categories.Count,
            PasswordSalt = salt,
            PasswordHash = PrivacyService.Hash(password, salt),
            IsUnlocked = true,
        };
        Categories.Add(cat);
        _config.Categories.Add(cat);
        _cfg.SaveImmediate(_config);
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [CreatePrivacyCategory] name={cat.Name}\n");
        OnPropertyChanged(nameof(PrivacyCategory));
        SelectedCategory = cat;
        return true;
    }

    /// <summary>
    /// Loads icons for all items synchronously (expects disk cache hits).
    /// Used for ShowWindow / settings-close where icons should already be cached.
    /// </summary>
    public void RefreshIcons()
    {
        foreach (var cat in Categories)
        {
            foreach (var item in cat.Items)
            {
                if (item.IconSource != null) continue;
                var cached = IconExtractor.ExtractAndCache(item.TargetPath);
                if (cached != null)
                {
                    item.IconPath = cached;
                    item.IconSource = IconExtractor.LoadFromCache(cached);
                }
            }
            LoadCategoryCustomIcon(cat);
        }
    }

    /// <summary>
    /// Loads icons one-at-a-time after window is shown, to avoid overwhelming
    /// the Windows shell icon cache (which causes desktop icons to flash).
    /// </summary>
    public void LoadIconsDeferred()
    {
        var pending = new Queue<(AppItem item, Category cat)>();
        foreach (var cat in Categories)
        {
            foreach (var item in cat.Items)
            {
                if (item.IconSource == null)
                    pending.Enqueue((item, cat));
            }
        }

        if (pending.Count == 0) return;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) =>
        {
            if (pending.Count == 0) { timer.Stop(); return; }
            var (item, cat) = pending.Dequeue();
            try
            {
                var cached = IconExtractor.ExtractAndCache(item.TargetPath);
                if (cached != null)
                {
                    item.IconPath = cached;
                    item.IconSource = IconExtractor.LoadFromCache(cached);
                }
                LoadCategoryCustomIcon(cat);
            }
            catch { }
        };
        timer.Start();
    }

    private void LoadIconsForItems(IEnumerable<AppItem> items)
    {
        foreach (var item in items)
        {
            if (item.IconSource != null) continue;
            var cached = IconExtractor.ExtractAndCache(item.TargetPath);
            if (cached != null)
            {
                item.IconPath = cached;
                item.IconSource = IconExtractor.LoadFromCache(cached);
            }
        }
    }

    public static void LoadCategoryCustomIcon(Category cat)
    {
        if (string.IsNullOrEmpty(cat.CustomIcon) || !System.IO.File.Exists(cat.CustomIcon))
        {
            cat.CustomIconSource = null;
            if (!string.IsNullOrEmpty(cat.CustomIcon))
                cat.CustomIcon = ""; // File deleted, clear
            return;
        }

        try
        {
            var bmp = new System.Windows.Media.Imaging.BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(cat.CustomIcon);
            bmp.EndInit();
            bmp.Freeze();
            cat.CustomIconSource = bmp;
        }
        catch
        {
            cat.CustomIconSource = null;
            cat.CustomIcon = "";
        }
    }

    public void RefreshItems()
    {
        SelectedAppItem = null;
        FilteredItems.Clear();

        if (_selectedCategory == null)
        {
            EmptyHint = "点击左侧分类查看软件";
            OnPropertyChanged(nameof(FilteredItems));
            return;
        }

        // 隐私分类：未解锁/锁死时不显示任何内容
        if (_selectedCategory.IsPrivacyCategory && !_selectedCategory.CanModify)
        {
            EmptyHint = _selectedCategory.IsLocked
                ? "该分类已锁定，只能右键删除后重新创建。"
                : "该分类已加密，点击 🔒 隐私分类 输入密码解锁";
            OnPropertyChanged(nameof(FilteredItems));
            return;
        }

        var query = _selectedCategory.Items.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var lower = _searchText.ToLower();
            query = query.Where(i =>
                i.Name.ToLower().Contains(lower) ||
                i.TargetPath.ToLower().Contains(lower) ||
                (i.SearchText?.ToLower().Contains(lower) ?? false));
        }

        foreach (var item in query)
            FilteredItems.Add(item);

        EmptyHint = _selectedCategory.Items.Count == 0
            ? "拖拽 .exe / .lnk 到此处添加"
            : "未找到匹配的软件";

        OnPropertyChanged(nameof(FilteredItems));
    }

    /// <summary>
    /// Handles drag-drop. Never throws — all exceptions caught and reported.
    /// </summary>
    public void AddFromFilePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (_selectedCategory != null && !_selectedCategory.CanModify)
        {
            MessageBox.Show(
                _selectedCategory.IsLocked
                    ? "该分类已锁定，无法添加软件。"
                    : "该分类已加密，请先解锁再添加软件。",
                "无法添加", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        try
        {
            var ext = Path.GetExtension(path).ToLower();

            // Filter unsupported types
            if (ext != ".exe" && ext != ".lnk" && ext != ".bat" && ext != ".cmd" && ext != ".url")
            {
                MessageBox.Show($"不支持的文件类型 ({ext})\n请拖拽 .exe、.lnk、.bat、.cmd 文件",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var targetPath = path;
            var args = "";
            var workDir = "";
            var iconSourcePath = path;

            // Resolve .lnk separately with its own try-catch
            if (ext == ".lnk")
            {
                try
                {
                    var resolved = ShortcutParser.Resolve(path);
                    if (!string.IsNullOrWhiteSpace(resolved.target))
                    {
                        targetPath = resolved.target!;
                        iconSourcePath = targetPath;
                        args = resolved.args ?? "";
                        workDir = resolved.workingDir ?? "";
                    }
                }
                catch
                {
                    // LNK resolution failed — use original path
                }
            }

            // Ensure target is usable
            if (string.IsNullOrWhiteSpace(targetPath))
                targetPath = path;

            var name = Path.GetFileNameWithoutExtension(
                ext == ".lnk" ? targetPath : path);

            // Icon extraction with its own try-catch
            string? cachedIcon = null;
            try
            {
                cachedIcon = IconExtractor.ExtractAndCache(iconSourcePath);
            }
            catch
            {
                // Icon extraction failed — will show default
            }

            // Auto-select category if none selected
            if (_selectedCategory == null)
            {
                if (Categories.Count > 0)
                    SelectedCategory = Categories[0];
                else
                    CreateCategory("新分类");
            }
            if (_selectedCategory == null) return;

            // Check for duplicate across all categories
            var normalizedTarget = targetPath.ToLower();
            foreach (var cat in Categories)
            {
                var dup = cat.Items.FirstOrDefault(i =>
                    string.Equals(i.TargetPath, targetPath, StringComparison.OrdinalIgnoreCase));
                if (dup != null)
                {
                    var msg = cat == _selectedCategory
                        ? $"当前分类已存在 \"{dup.Name}\""
                        : $"其他分类 \"{cat.Name}\" 已存在 \"{dup.Name}\"\n\n确定继续添加？";
                    var title = cat == _selectedCategory ? "重复添加" : "跨分类重复";
                    var result = MessageBox.Show(msg, title,
                        MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (result != MessageBoxResult.Yes) return;
                    break;
                }
            }

            var item = new AppItem
            {
                Name = name,
                TargetPath = targetPath,
                Arguments = args,
                WorkingDir = string.IsNullOrWhiteSpace(workDir)
                    ? Path.GetDirectoryName(targetPath) ?? ""
                    : workDir,
                IconPath = cachedIcon ?? "",
                SortOrder = _selectedCategory.Items.Count,
            };
            item.LaunchCommand = new RelayCommand<AppItem>(_ => LaunchItem(item));
            if (!string.IsNullOrWhiteSpace(cachedIcon))
                item.IconSource = IconExtractor.LoadFromCache(cachedIcon);

            _selectedCategory.Items.Add(item);
            _cfg.SaveImmediate(_config);
            File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
                $"{DateTime.Now:HH:mm:ss.fff} [AddFromFilePath] name={item.Name} cats={_config.Categories.Count}\n");
            RefreshItems();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"添加失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void BatchImportFromStartMenu()
    {
        var startMenu = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
        if (!Directory.Exists(startMenu))
        {
            MessageBox.Show("未找到开始菜单目录", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            "将扫描开始菜单中的所有 .lnk 快捷方式\n按文件夹结构自动创建分类并导入\n\n继续？",
            "批量导入", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (result != MessageBoxResult.Yes) return;

        try
        {
            var count = 0;
            // Top-level .lnk files go to a "开始菜单" category
            var topCat = new Category { Name = "开始菜单", Icon = "\U0001f4c2", SortOrder = Categories.Count };
            Categories.Add(topCat);
            _config.Categories.Add(topCat);

            foreach (var file in Directory.GetFiles(startMenu, "*.lnk"))
            {
                try
                {
                    var resolved = ShortcutParser.Resolve(file);
                    var target = resolved.target ?? file;
                    var name = Path.GetFileNameWithoutExtension(file);
                    var cached = IconExtractor.ExtractAndCache(target);

                    topCat.Items.Add(new AppItem
                    {
                        Name = name, TargetPath = target,
                        IconPath = cached ?? "",
                        IconSource = cached != null ? IconExtractor.LoadFromCache(cached) : null,
                        SortOrder = topCat.Items.Count,
                    });
                    count++;
                }
                catch { }
            }

            // Subdirectories → categories
            foreach (var dir in Directory.GetDirectories(startMenu))
            {
                try
                {
                    var dirName = Path.GetFileName(dir);
                    var cat = new Category { Name = dirName, Icon = "\U0001f4c1", SortOrder = Categories.Count };
                    Categories.Add(cat);
                    _config.Categories.Add(cat);

                    foreach (var file in Directory.GetFiles(dir, "*.lnk", SearchOption.AllDirectories))
                    {
                        try
                        {
                            var resolved = ShortcutParser.Resolve(file);
                            var target = resolved.target ?? file;
                            var name = Path.GetFileNameWithoutExtension(file);
                            var cached = IconExtractor.ExtractAndCache(target);

                            cat.Items.Add(new AppItem
                            {
                                Name = name, TargetPath = target,
                                IconPath = cached ?? "",
                                IconSource = cached != null ? IconExtractor.LoadFromCache(cached) : null,
                                SortOrder = cat.Items.Count,
                            });
                            count++;
                        }
                        catch { }
                    }
                }
                catch { }
            }

            _cfg.SaveImmediate(_config);
            Load();
            MessageBox.Show($"导入完成，共添加 {count} 个快捷方式", "导入成功",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public void CreateCategory(string name, string icon = "\U0001f4c1")
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var log = $"{DateTime.Now:HH:mm:ss.fff} [CreateCategory] name={name}\n";
        var cat = new Category { Name = name, Icon = icon, SortOrder = Categories.Count };
        Categories.Add(cat);
        _config.Categories.Add(cat);
        _cfg.SaveImmediate(_config);
        log += $"{DateTime.Now:HH:mm:ss.fff} [CreateCategory] SaveImmediate called, cats={_config.Categories.Count}\n";
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"), log);
        SelectedCategory = cat;
    }

    public void RenameCategory(Category cat, string name)
    {
        if (cat == null || !cat.CanModify || string.IsNullOrWhiteSpace(name) || name == cat.Name) return;
        cat.Name = name;
        _cfg.SaveImmediate(_config);
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [RenameCategory] {cat.Name}\n");
    }

    private void DeleteCategory(Category? cat)
    {
        if (cat == null) return;
        var result = MessageBox.Show(
            $"确定删除分类 \"{cat.Name}\" 及其所有软件？",
            "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        Categories.Remove(cat);
        _config.Categories.RemoveAll(c => c.Id == cat.Id);
        if (_selectedCategory == cat) SelectedCategory = Categories.FirstOrDefault();
        _cfg.SaveImmediate(_config);
        OnPropertyChanged(nameof(PrivacyCategory));
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [DeleteCategory] {cat.Name}\n");
    }

    public void EditItem(AppItem? item)
    {
        if (item == null) return;
        if (_selectedCategory != null && !_selectedCategory.CanModify) return;
        var dlg = new ItemEditDialog(item);
        dlg.Owner = Application.Current.MainWindow;
        if (dlg.ShowDialog() != true) return;

        // Update from dialog
        item.Name = dlg.ItemName;
        item.TargetPath = dlg.TargetPath;
        item.Arguments = dlg.Arguments;
        item.WorkingDir = dlg.WorkingDir;
        item.RunAsAdmin = dlg.RunAsAdmin;
        item.SearchText = dlg.Description;

        // Refresh icon if path changed
        var cached = IconExtractor.ExtractAndCache(item.TargetPath);
        if (cached != null)
        {
            item.IconPath = cached;
            item.IconSource = IconExtractor.LoadFromCache(cached);
        }

        _cfg.SaveImmediate(_config);
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [EditItem] name={item.Name}\n");
        RefreshItems();
    }

    private void DeleteItem(AppItem? item)
    {
        if (item == null || _selectedCategory == null) return;
        if (!_selectedCategory.CanModify) return;
        _selectedCategory.Items.Remove(item);
        _cfg.SaveImmediate(_config);
        File.AppendAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [DeleteItem] name={item.Name}\n");
        RefreshItems();
    }

    public void LaunchItem(AppItem? item)
    {
        if (item == null) return;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = item.TargetPath,
                Arguments = item.Arguments,
                WorkingDirectory = string.IsNullOrWhiteSpace(item.WorkingDir)
                    ? Path.GetDirectoryName(item.TargetPath) ?? ""
                    : item.WorkingDir,
                UseShellExecute = true,
            };
            if (item.RunAsAdmin) psi.Verb = "runas";
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"启动失败:\n{item.TargetPath}\n\n{ex.Message}",
                "启动错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenLocation(AppItem? item)
    {
        if (item == null || string.IsNullOrWhiteSpace(item.TargetPath)) return;
        try
        {
            var path = item.TargetPath;
            if (File.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"");
            else if (Directory.Exists(path))
                Process.Start("explorer.exe", path);
        }
        catch { }
    }

    private void RunAsAdmin(AppItem? item)
    {
        if (item == null) return;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = item.TargetPath,
                Arguments = item.Arguments,
                UseShellExecute = true,
                Verb = "runas",
            };
            Process.Start(psi);
        }
        catch { }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
