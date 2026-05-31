using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using InPro.Models;

namespace InPro.Services;

public class ConfigService
{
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

    public void SaveImmediate()
    {
        if (_config == null) return;
        try
        {
            Directory.CreateDirectory(ConfigDir);
            var json = JsonSerializer.Serialize(_config, JsonOpts);
            File.WriteAllText(ConfigFile, json);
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
