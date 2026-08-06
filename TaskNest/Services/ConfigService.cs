using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using InPro.Models;

namespace InPro.Services;

public class ConfigService
{
    public static readonly ConfigService Instance = new();

    private static readonly string PortableConfigFile = Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath)!, "config.json");
    private static readonly string AppDataConfigDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro");
    private static readonly string AppDataConfigFile = Path.Combine(AppDataConfigDir, "config.json");

    private static readonly string PortableMarker = Path.Combine(
        Path.GetDirectoryName(Environment.ProcessPath)!, ".portable");
    private static bool IsPortable => File.Exists(PortableMarker);

    private static string ConfigDir => IsPortable
        ? Path.GetDirectoryName(Environment.ProcessPath)!
        : AppDataConfigDir;
    private static string ConfigFile => IsPortable
        ? PortableConfigFile
        : AppDataConfigFile;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new Models.ObservableCollectionConverterFactory() }
    };

    private AppConfig? _config;
    private DispatcherTimer? _saveTimer;
    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _watchDebounceTimer;

    /// <summary>Fired (debounced, UI thread) when config.json changes on disk —
    /// including edits made outside the app. Listeners should re-read and re-apply.</summary>
    public event Action? ConfigFileChanged;

    /// <summary>
    /// Watches config.json so external edits (e.g. manually editing the file)
    /// take effect without restarting the app.
    /// </summary>
    public void StartWatching()
    {
        try
        {
            _watcher?.Dispose();
            _watcher = new FileSystemWatcher(ConfigDir, "config.json")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true,
            };
            _watcher.Changed += OnFileChanged;
            _watcher.Created += OnFileChanged;
            _watcher.Deleted += OnFileChanged;
        }
        catch { }
    }

    private void OnFileChanged(object sender, FileSystemEventArgs e)
    {
        try
        {
            // Debounce: the app writes this file itself on every setting change,
            // so coalesce bursts and only fire once on the UI thread.
            _watchDebounceTimer?.Stop();
            _watchDebounceTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(600),
                DispatcherPriority.Background,
                (_, _) =>
                {
                    try
                    {
                        _watchDebounceTimer?.Stop();
                        ConfigFileChanged?.Invoke();
                    }
                    catch { }
                },
                Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
            _watchDebounceTimer.Start();
        }
        catch { }
    }

    /// <summary>Reads only the globalHotkey field from disk without touching the
    /// in-memory config instance (so existing view-model references stay valid).</summary>
    public string? ReadGlobalHotkeyFromDisk()
    {
        try
        {
            var json = File.ReadAllText(ConfigFile);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("settings", out var s) &&
                s.TryGetProperty("globalHotkey", out var h))
                return h.GetString();
        }
        catch { }
        return null;
    }

    /// <summary>Returns the current in-memory config without reloading.</summary>
    public AppConfig Current => _config ?? Load();

    public AppConfig Load()
    {
        Directory.CreateDirectory(ConfigDir);
        if (!File.Exists(ConfigFile))
        {
            _config = CreateDefault();
            SaveImmediate();
            return _config;
        }

        try
        {
            var json = File.ReadAllText(ConfigFile);
            _config = JsonSerializer.Deserialize<AppConfig>(json, JsonOpts) ?? CreateDefault();

            // Validate: ensure every category's Items is non-null
            foreach (var cat in _config.Categories)
            {
                cat.Items ??= new System.Collections.ObjectModel.ObservableCollection<Models.AppItem>();
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"配置读取失败，将使用默认配置:\n{ex.Message}",
                "配置错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            _config = CreateDefault();
        }
        return _config;
    }

    public void SaveDebounced()
    {
        if (_saveTimer == null)
        {
            _saveTimer = new DispatcherTimer(
                TimeSpan.FromMilliseconds(500),
                DispatcherPriority.Background,
                (_, _) =>
                {
                    try
                    {
                        _saveTimer?.Stop();
                        SaveImmediate();
                    }
                    catch { }
                },
                Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
        }
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void SaveImmediate(AppConfig? config = null)
    {
        var cfg = config ?? _config;
        if (cfg == null) return;
        // Keep _config in sync when caller passes a specific config object
        if (config != null) _config = config;
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var json = JsonSerializer.Serialize(cfg, JsonOpts);
            File.WriteAllText(ConfigFile, json);
            File.AppendAllText(Path.Combine(ConfigDir, "debug.log"),
                $"{DateTime.Now:HH:mm:ss.fff} [SaveImmediate] cats={cfg.Categories.Count} items={cfg.Categories.Sum(c=>c.Items.Count)} file={ConfigFile} bytes={json.Length}\n");
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"保存配置失败:\n{ex.Message}\n\n请检查目录权限: {ConfigDir}",
                "保存错误", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
        }
    }

    private static AppConfig CreateDefault()
    {
        return new AppConfig
        {
            Categories =
            {
                new Category { Id = "tools", Name = "工具", Icon = "⚙️", SortOrder = 0 },
                new Category { Id = "games", Name = "游戏", Icon = "\U0001f3ae", SortOrder = 1 },
                new Category { Id = "dev", Name = "开发", Icon = "\U0001f4bb", SortOrder = 2 },
            }
        };
    }
}
