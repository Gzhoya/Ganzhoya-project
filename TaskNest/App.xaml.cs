using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using InPro.Services;

namespace InPro;

public partial class App : Application
{
    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    private const uint WM_SETICON = 0x0080;
    private const int ICON_SMALL = 0; // taskbar icon
    private const int ICON_BIG = 1;   // alt-tab icon

    private static readonly Mutex AppMutex = new(true, "InPro_SingleInstance_Mutex");
    private static readonly EventWaitHandle ShowEvent = new(false, EventResetMode.AutoReset, "InPro_ShowSignal");
    private MainWindow? _mainWindow;
    private HotkeyService? _hotkey;
    private readonly ConfigService _cfg = ConfigService.Instance;
    private ResourceDictionary? _currentThemeDict;
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Global exception handlers — last line of defense against silent crashes
        DispatcherUnhandledException += (s, ex) =>
        {
            try
            {
                System.Windows.MessageBox.Show(
                    $"发生未处理的错误:\n{ex.Exception.Message}\n\n程序将继续运行。",
                    "InPro 错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
            catch { }
            ex.Handled = true;
        };

        AppDomain.CurrentDomain.UnhandledException += (s, ex) =>
        {
            try
            {
                if (ex.ExceptionObject is Exception exc)
                {
                    System.Windows.MessageBox.Show(
                        $"发生后台错误:\n{exc.Message}\n\n程序将继续运行。",
                        "InPro 错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                }
            }
            catch { }
        };

        TaskScheduler.UnobservedTaskException += (s, ex) =>
        {
            try { ex.SetObserved(); } catch { }
        };

        if (!AppMutex.WaitOne(TimeSpan.Zero, true))
        {
            ShowEvent.Set();
            Shutdown();
            return;
        }

        // Load theme resource dictionary
        ApplyThemeResources();

        _mainWindow = new MainWindow();

        // Apply window icon using System.Drawing.Icon (preserves multi-frame ICO)
        try
        {
            var iconPath = GetEffectiveIconPath();
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                _mainWindow.Icon = LoadWpfIcon(iconPath);
        }
        catch { }

        _mainWindow.Show();

        // Force taskbar icon via native WM_SETICON (layered windows bypass WPF Icon propagation)
        try
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(_mainWindow).Handle;
            var iconPath = GetEffectiveIconPath();
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                using var nativeIcon = new System.Drawing.Icon(iconPath);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, nativeIcon.Handle);
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, nativeIcon.Handle);
            }
        }
        catch { }

        // Initialize system tray icon
        InitializeTrayIcon();

        // Register global hotkey
        ReRegisterHotkey();

        // Watch config.json so external edits (manual file edits) take effect
        // without restarting — otherwise the running app keeps using the old value.
        _cfg.StartWatching();
        _cfg.ConfigFileChanged += OnConfigFileChanged;

        // Second-instance signal listener
        var signalThread = new Thread(() =>
        {
            while (true)
            {
                try
                {
                    ShowEvent.WaitOne();
                    _mainWindow.Dispatcher.Invoke(() => _mainWindow.ToggleFromTray());
                }
                catch { }
            }
        })
        { IsBackground = true };
        signalThread.Start();
    }

    /// <summary>
    /// (Re)registers the global hotkey from the current config. Called at startup
    /// and whenever the hotkey changes in settings or config.json is edited
    /// externally — without re-registering, a changed hotkey would only take
    /// effect after restart.
    /// </summary>
    public void ReRegisterHotkey()
    {
        try
        {
            // Use the in-memory instance: Load() would replace _config and orphan
            // the references held by MainWindow/SettingsViewModel.
            var config = _cfg.Current;
            var hotkey = config.Settings.GlobalHotkey;

            if (string.IsNullOrWhiteSpace(hotkey))
            {
                _hotkey?.Unregister();
                return;
            }

            if (_hotkey == null)
            {
                _hotkey = new HotkeyService(_mainWindow!);
                _hotkey.Pressed += () =>
                {
                    try
                    {
                        _mainWindow?.Dispatcher.Invoke(() => _mainWindow.ToggleWindow());
                    }
                    catch { }
                };
            }

            if (!_hotkey.Register(hotkey))
            {
                MessageBox.Show(
                    $"全局热键 {hotkey} 注册失败，可能已被其他程序占用。\n请换一个组合键。",
                    "InPro 热键", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
        catch (Exception ex)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} [ReRegisterHotkey] error: {ex.Message}\n");
            }
            catch { }
        }
    }

    /// <summary>
    /// config.json changed on disk (external edit). Syncs the hotkey field into
    /// the in-memory config and re-registers — other settings are not touched,
    /// so view-model references stay consistent.
    /// </summary>
    private void OnConfigFileChanged()
    {
        try
        {
            var hotkey = _cfg.ReadGlobalHotkeyFromDisk();
            if (string.IsNullOrEmpty(hotkey)) return;
            if (hotkey == _cfg.Current.Settings.GlobalHotkey) return;

            _cfg.Current.Settings.GlobalHotkey = hotkey;
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
                $"{DateTime.Now:HH:mm:ss.fff} [OnConfigFileChanged] hotkey -> {hotkey}\n");
            ReRegisterHotkey();
        }
        catch (Exception ex)
        {
            try
            {
                System.IO.File.AppendAllText(
                    System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
                    $"{DateTime.Now:HH:mm:ss.fff} [OnConfigFileChanged] error: {ex.Message}\n");
            }
            catch { }
        }
    }

    private void ApplyThemeResources()
    {
        try
        {
            var config = _cfg.Load();
            var theme = config.Settings.Theme;
            if (theme == "system")
                theme = IsSystemDarkMode() ? "dark" : "light";

            var dict = LoadThemeDictionary(theme);
            if (dict != null)
            {
                _currentThemeDict = dict;
                Resources.MergedDictionaries.Add(dict);
            }
        }
        catch { }
    }

    public void SwapTheme(string theme)
    {
        Dispatcher.Invoke(() =>
        {
            if (_currentThemeDict != null)
                Resources.MergedDictionaries.Remove(_currentThemeDict);

            if (theme == "system")
                theme = IsSystemDarkMode() ? "dark" : "light";

            var dict = LoadThemeDictionary(theme);
            if (dict != null)
            {
                _currentThemeDict = dict;
                Resources.MergedDictionaries.Add(dict);
            }
        });
    }

    private static ResourceDictionary? LoadThemeDictionary(string theme)
    {
        try
        {
            var exeDir = AppDomain.CurrentDomain.BaseDirectory;
            var themePath = Path.Combine(exeDir, "Themes", theme == "light" ? "LightTheme.xaml" : "DarkTheme.xaml");
            if (File.Exists(themePath))
                return new ResourceDictionary { Source = new Uri(themePath, UriKind.Absolute) };
        }
        catch { }
        return null;
    }

    private static bool IsSystemDarkMode()
    {
        try
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            var value = Microsoft.Win32.Registry.GetValue(key, "AppsUseLightTheme", 1);
            return value is 0;
        }
        catch { return true; }
    }

    private System.Drawing.Icon LoadAppIcon()
    {
        try
        {
            var path = GetEffectiveIconPath();
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                return new System.Drawing.Icon(path);
        }
        catch { }
        return System.Drawing.SystemIcons.Application;
    }

    /// <summary>Loads a WPF ImageSource from an ICO file, using System.Drawing.Icon
    /// which preserves multi-frame ICO data rather than discarding it like BitmapImage.</summary>
    private static ImageSource LoadWpfIcon(string icoPath)
    {
        using var icon = new System.Drawing.Icon(icoPath);
        return System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
            icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
    }

    public void ReloadAppIcon()
    {
        try
        {
            var icon = LoadAppIcon();
            if (_trayIcon != null)
            {
                var oldIcon = _trayIcon.Icon;
                _trayIcon.Icon = icon;
                oldIcon?.Dispose();
            }

            if (_mainWindow != null)
            {
                var iconPath = GetEffectiveIconPath();
                if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
                {
                    _mainWindow.Icon = LoadWpfIcon(iconPath);

                    // Also force via native WM_SETICON
                    try
                    {
                        var hwnd = new System.Windows.Interop.WindowInteropHelper(_mainWindow).Handle;
                        using var nativeIcon = new System.Drawing.Icon(iconPath);
                        SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, nativeIcon.Handle);
                        SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, nativeIcon.Handle);
                    }
                    catch { }
                }
            }

        }
        catch { }
    }

    private static string GetEffectiveIconPath()
    {
        var customPath = IconConverterService.DefaultIcoPath;
        if (File.Exists(customPath)) return customPath;
        var defaultPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
        if (File.Exists(defaultPath)) return defaultPath;
        return "";
    }

    private void InitializeTrayIcon()
    {
        try
        {
            var icon = LoadAppIcon();

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = icon,
                Text = "InPro",
                Visible = true
            };

            var menu = new System.Windows.Forms.ContextMenuStrip();
            menu.Items.Add("显示窗口", null, (_, _) =>
            {
                _mainWindow?.Dispatcher.Invoke(() => _mainWindow.ToggleFromTray());
            });
            menu.Items.Add("设置", null, (_, _) =>
            {
                _mainWindow?.Dispatcher.Invoke(() => _mainWindow.OpenSettings());
            });
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (_, _) =>
            {
                _trayIcon!.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
                _mainWindow?.ShutdownApp();
            });

            _trayIcon.ContextMenuStrip = menu;

            _trayIcon.MouseClick += (_, e) =>
            {
                if (e.Button == System.Windows.Forms.MouseButtons.Left)
                    _mainWindow?.Dispatcher.Invoke(() => _mainWindow.ToggleFromTray());
            };
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _hotkey?.Dispose();
        base.OnExit(e);
    }
}
