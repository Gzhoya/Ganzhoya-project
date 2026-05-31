using System.Collections.Generic;

namespace InPro.Models;

public class AppConfig
{
    public int Version { get; set; } = 2;
    public WindowPosition WindowPosition { get; set; } = new();
    public AppSettings Settings { get; set; } = new();
    public List<Category> Categories { get; set; } = new();
    public List<RecentItem> RecentItems { get; set; } = new();
    public Dictionary<string, int> LaunchCount { get; set; } = new();
}

public class AppSettings
{
    public bool RunOnStartup { get; set; }
    public bool AutoHide { get; set; }
    public bool WindowTopmost { get; set; }
    public bool RememberPosition { get; set; } = true;
    public string GlobalHotkey { get; set; } = "Ctrl+Oem3";
    public string SearchHotkey { get; set; } = "";
    public double Opacity { get; set; } = 0.9;
    public string BlurType { get; set; } = "acrylic";
    public string Theme { get; set; } = "dark";
    public string AccentColor { get; set; } = "#0078D4";
    public int CornerRadius { get; set; } = 8;
    public int CategoryWidth { get; set; } = 160;
    public int IconSize { get; set; } = 48;
    public bool EnableAnimation { get; set; } = true;
    public bool HoverPreview { get; set; } = true;
    public bool RecentPanelExpanded { get; set; } = true;
    public bool BottomBarExpanded { get; set; } = true;
    public string CustomAppIconPath { get; set; } = "";
}

public class RecentItem
{
    public string ItemId { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public string Name { get; set; } = "";
    public string TargetPath { get; set; } = "";
    public string LastLaunched { get; set; } = "";
}
