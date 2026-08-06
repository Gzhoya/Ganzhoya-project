using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InPro.Models;
using InPro.Services;
using Microsoft.Win32;

namespace InPro.ViewModels;

public class SettingsViewModel : INotifyPropertyChanged
{
    private readonly ConfigService _cfg = ConfigService.Instance;
    private readonly AppConfig _config;
    private readonly AppSettings _snapshot = null!;

    // Appearance
    public int ThemeIndex
    {
        get => _config.Settings.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
        set
        {
            _config.Settings.Theme = value switch { 1 => "light", 2 => "dark", _ => "system" };
            OnPropertyChanged();
            Save();
            ApplyTheme();
        }
    }

    public string AccentColor
    {
        get => _config.Settings.AccentColor;
        set { _config.Settings.AccentColor = value; OnPropertyChanged(); Save(); ApplyAccent(); }
    }

    public int OpacityPercent
    {
        get => (int)Math.Round(_config.Settings.Opacity * 100);
        set
        {
            var clamped = Math.Clamp(value, 0, 100);
            _config.Settings.Opacity = clamped / 100.0;
            OnPropertyChanged();
            Save();
            ApplyOpacity();
        }
    }

    public int BlurIndex
    {
        get => _config.Settings.BlurType switch { "blur" => 1, "solid" => 2, _ => 0 };
        set { _config.Settings.BlurType = value switch { 1 => "blur", 2 => "solid", _ => "acrylic" }; OnPropertyChanged(); Save(); }
    }

    public double CornerRadius
    {
        get => _config.Settings.CornerRadius;
        set { _config.Settings.CornerRadius = (int)value; OnPropertyChanged(); Save(); }
    }

    public double CategoryWidth
    {
        get => _config.Settings.CategoryWidth;
        set { _config.Settings.CategoryWidth = (int)value; OnPropertyChanged(); Save(); }
    }

    public int IconSizeIndex
    {
        get => _config.Settings.IconSize switch { 32 => 0, 64 => 2, _ => 1 };
        set
        {
            _config.Settings.IconSize = value switch { 0 => 32, 2 => 64, _ => 48 };
            OnPropertyChanged();
            Save();
        }
    }

    // Behavior
    public bool RunOnStartup
    {
        get => _config.Settings.RunOnStartup;
        set { _config.Settings.RunOnStartup = value; AutoStartService.SetEnabled(value); OnPropertyChanged(); Save(); }
    }

    public bool AutoHide
    {
        get => _config.Settings.AutoHide;
        set { _config.Settings.AutoHide = value; OnPropertyChanged(); Save(); }
    }

    public bool WindowTopmost
    {
        get => _config.Settings.WindowTopmost;
        set { _config.Settings.WindowTopmost = value; OnPropertyChanged(); Save(); ApplyTopmost(); }
    }

    public bool RememberPosition
    {
        get => _config.Settings.RememberPosition;
        set { _config.Settings.RememberPosition = value; OnPropertyChanged(); Save(); }
    }

    public bool EnableAnimation
    {
        get => _config.Settings.EnableAnimation;
        set { _config.Settings.EnableAnimation = value; OnPropertyChanged(); Save(); }
    }

    public bool HoverPreview
    {
        get => _config.Settings.HoverPreview;
        set { _config.Settings.HoverPreview = value; OnPropertyChanged(); Save(); }
    }

    // App icon
    public string CustomAppIconPath
    {
        get => _config.Settings.CustomAppIconPath;
        set { _config.Settings.CustomAppIconPath = value; OnPropertyChanged(); Save(); }
    }

    private ImageSource? _appIconPreview;
    public ImageSource? AppIconPreview
    {
        get => _appIconPreview;
        set { _appIconPreview = value; OnPropertyChanged(); }
    }

    // Hotkey
    private string _hotkeyText;
    public string HotkeyText
    {
        get => _hotkeyText;
        set { _hotkeyText = value; OnPropertyChanged(); }
    }

    private bool _isRecording;
    public bool IsRecording
    {
        get => _isRecording;
        set { _isRecording = value; OnPropertyChanged(); }
    }

    private string _hintText = "";
    public string HintText
    {
        get => _hintText;
        set { _hintText = value; OnPropertyChanged(); }
    }

    public SettingsViewModel()
    {
        _config = _cfg.Current;
        _hotkeyText = _config.Settings.GlobalHotkey;
        _snapshot = new AppSettings
        {
            Theme = _config.Settings.Theme,
            AccentColor = _config.Settings.AccentColor,
            Opacity = _config.Settings.Opacity,
            BlurType = _config.Settings.BlurType,
            CornerRadius = _config.Settings.CornerRadius,
            CategoryWidth = _config.Settings.CategoryWidth,
            IconSize = _config.Settings.IconSize,
            RunOnStartup = _config.Settings.RunOnStartup,
            AutoHide = _config.Settings.AutoHide,
            WindowTopmost = _config.Settings.WindowTopmost,
            RememberPosition = _config.Settings.RememberPosition,
            EnableAnimation = _config.Settings.EnableAnimation,
            HoverPreview = _config.Settings.HoverPreview,
            BottomBarExpanded = _config.Settings.BottomBarExpanded,
            GlobalHotkey = _config.Settings.GlobalHotkey,
            SearchHotkey = _config.Settings.SearchHotkey,
            CustomAppIconPath = _config.Settings.CustomAppIconPath,
        };

        LoadIconPreview();
    }

    public void SaveHotkey(string hotkey)
    {
        _config.Settings.GlobalHotkey = hotkey;
        HotkeyText = hotkey;
        Save();
    }

    public void RecordKeyDown(KeyEventArgs e)
    {
        if (!_isRecording) return;
        e.Handled = true;

        if (e.Key == Key.Escape) { IsRecording = false; return; }

        // Alt 按下时 WPF 把 e.Key 报为 Key.System，真实按键在 e.SystemKey；
        // 中文输入法激活时可能报 Key.ImeProcessed，真实按键在 e.ImeProcessedKey。
        var key = e.Key == Key.System ? e.SystemKey
                : e.Key == Key.ImeProcessed ? e.ImeProcessedKey
                : e.Key;

        var mod = "";
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) mod += "Ctrl+";
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) mod += "Alt+";
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) mod += "Shift+";
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) mod += "Win+";

        // 纯修饰键：继续等待主键
        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LWin || key == Key.RWin)
        {
            HintText = mod.Length > 0
                ? "继续按下主键（字母 / 数字 / F键）..."
                : "请同时按下 Ctrl / Alt / Shift / Win 组合键";
            return;
        }

        if (key == Key.None) return;

        // 全局热键必须带至少一个修饰键，否则会全局吞掉该按键
        if (mod.Length == 0)
        {
            HintText = "需要至少一个修饰键（Ctrl / Alt / Shift / Win）";
            return;
        }

        SaveHotkey(mod + key.ToString());
        IsRecording = false;
    }

    public void SaveAll() => _cfg.SaveImmediate(_config);

    public void CancelChanges()
    {
        _config.Settings.Theme = _snapshot.Theme;
        _config.Settings.AccentColor = _snapshot.AccentColor;
        _config.Settings.Opacity = _snapshot.Opacity;
        _config.Settings.BlurType = _snapshot.BlurType;
        _config.Settings.CornerRadius = _snapshot.CornerRadius;
        _config.Settings.CategoryWidth = _snapshot.CategoryWidth;
        _config.Settings.IconSize = _snapshot.IconSize;
        _config.Settings.RunOnStartup = _snapshot.RunOnStartup;
        _config.Settings.AutoHide = _snapshot.AutoHide;
        _config.Settings.WindowTopmost = _snapshot.WindowTopmost;
        _config.Settings.RememberPosition = _snapshot.RememberPosition;
        _config.Settings.EnableAnimation = _snapshot.EnableAnimation;
        _config.Settings.HoverPreview = _snapshot.HoverPreview;
        _config.Settings.BottomBarExpanded = _snapshot.BottomBarExpanded;
        _config.Settings.GlobalHotkey = _snapshot.GlobalHotkey;
        _config.Settings.SearchHotkey = _snapshot.SearchHotkey;
        _config.Settings.CustomAppIconPath = _snapshot.CustomAppIconPath;
        _hotkeyText = _snapshot.GlobalHotkey;

        OnPropertyChanged(nameof(ThemeIndex));
        OnPropertyChanged(nameof(AccentColor));
        OnPropertyChanged(nameof(OpacityPercent));
        OnPropertyChanged(nameof(BlurIndex));
        OnPropertyChanged(nameof(CornerRadius));
        OnPropertyChanged(nameof(CategoryWidth));
        OnPropertyChanged(nameof(IconSizeIndex));
        OnPropertyChanged(nameof(RunOnStartup));
        OnPropertyChanged(nameof(AutoHide));
        OnPropertyChanged(nameof(WindowTopmost));
        OnPropertyChanged(nameof(RememberPosition));
        OnPropertyChanged(nameof(EnableAnimation));
        OnPropertyChanged(nameof(HoverPreview));
        OnPropertyChanged(nameof(HotkeyText));
        OnPropertyChanged(nameof(CustomAppIconPath));
        LoadIconPreview();

        if (Application.Current.MainWindow is MainWindow mw)
            mw.ApplyAllSettings();
    }

    public void ResetAll()
    {
        var configDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro");
        if (Directory.Exists(configDir))
        {
            try { Directory.Delete(configDir, true); }
            catch { }
        }
        Application.Current.Shutdown();
    }

    private void Save() { _cfg.SaveDebounced(); }

    private void ApplyTheme()
    {
        if (Application.Current.MainWindow is MainWindow mw)
            mw.ApplyTheme(_config.Settings.Theme);
    }

    private void ApplyAccent()
    {
        try
        {
            var color = (Color)ColorConverter.ConvertFromString(AccentColor);
            if (Application.Current.Resources.Contains("AccentColor"))
                Application.Current.Resources["AccentColor"] = color;
        }
        catch { }
    }

    private void ApplyOpacity()
    {
        if (Application.Current.MainWindow is MainWindow mw)
            mw.ApplyOpacity(_config.Settings.Opacity);
    }

    private void ApplyTopmost()
    {
        if (Application.Current.MainWindow != null)
            Application.Current.MainWindow.Topmost = WindowTopmost;
    }

    public void LoadIconPreview()
    {
        try
        {
            var icoPath = GetEffectiveIconPath();
            if (File.Exists(icoPath))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(icoPath);
                bmp.DecodePixelWidth = 64;
                bmp.EndInit();
                bmp.Freeze();
                AppIconPreview = bmp;
            }
        }
        catch { AppIconPreview = null; }
    }

    private static string GetEffectiveIconPath()
    {
        var customIcoPath = IconConverterService.DefaultIcoPath;
        if (File.Exists(customIcoPath))
            return customIcoPath;

        var defaultIcoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
        if (File.Exists(defaultIcoPath))
            return defaultIcoPath;

        return "";
    }

    public void BrowseAndConvertAppIcon()
    {
        var dlg = new OpenFileDialog
        {
            Title = "选择程序图标",
            Filter = "PNG 图片|*.png|所有文件|*.*",
        };

        if (dlg.ShowDialog() != true) return;

        try
        {
            Directory.CreateDirectory(IconConverterService.DefaultIcoDir);

            var icoPath = IconConverterService.DefaultIcoPath;
            IconConverterService.ConvertPngToIco(dlg.FileName, icoPath);

            CustomAppIconPath = dlg.FileName;
            LoadIconPreview();

            // Immediately apply to tray and window
            (Application.Current as App)?.ReloadAppIcon();

            MessageBox.Show(
                "图标已更新，重启程序后任务栏和桌面快捷方式将完全生效。",
                "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"图标转换失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    public void OnPropertyChanged([CallerMemberName] string? n = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
