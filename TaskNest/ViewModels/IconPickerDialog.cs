using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace InPro.ViewModels;

public partial class IconPickerDialog : Window
{
    private static readonly string[] PresetIcons =
    {
        "\U0001f4c1", // 📁 folder
        "⚙️", // ⚙️ gear
        "\U0001f3ae", // 🎮 game
        "\U0001f4bb", // 💻 dev
        "\U0001f3b5", // 🎵 music
        "\U0001f916", // 🤖 AI
        "\U0001f4ac", // 💬 chat
        "\U0001f3a8", // 🎨 design
        "\U0001f310", // 🌐 web
        "\U0001f512", // 🔒 security
        "\U0001f4ca", // 📊 chart
        "\U0001f4dd", // 📝 memo
    };

    private static readonly string CustomIconDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "Icons", "Categories");

    private string _selectedEmoji;
    private string? _selectedCustomPath;
    private string? _previewCustomPath; // Path of the currently browsed file (before copy)
    private readonly Border? _customPreviewBorder;
    private readonly TextBlock? _customPreviewEmoji;
    private readonly Image? _customPreviewImage;
    private Border? _selectedPresetBorder;

    private IconPickerDialog(string currentEmoji, string? currentCustomPath)
    {
        Title = "更改图标";
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Owner = Application.Current.MainWindow;

        _selectedEmoji = currentEmoji;
        _selectedCustomPath = currentCustomPath;

        if (string.IsNullOrEmpty(_selectedEmoji))
            _selectedEmoji = PresetIcons[0];

        var mainPanel = new StackPanel { Margin = new Thickness(16), Width = 340 };

        // ── Preset icons ──
        mainPanel.Children.Add(new TextBlock
        {
            Text = "预设图标",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        var presetGrid = new UniformGrid
        {
            Rows = 2, Columns = 6,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        foreach (var emoji in PresetIcons)
        {
            var border = new Border
            {
                Width = 42, Height = 42,
                CornerRadius = new CornerRadius(4),
                Cursor = Cursors.Hand,
                Tag = emoji,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Child = new TextBlock
                {
                    Text = emoji,
                    FontSize = 20,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                }
            };

            border.MouseLeftButtonDown += (_, _) => SelectPreset(emoji, border);

            // Highlight current
            if (emoji == _selectedEmoji && string.IsNullOrEmpty(currentCustomPath))
            {
                ApplyPresetHighlight(border);
                _selectedPresetBorder = border;
            }

            presetGrid.Children.Add(border);
        }
        mainPanel.Children.Add(presetGrid);

        // ── Separator ──
        mainPanel.Children.Add(new Border
        {
            Height = 1,
            Background = new SolidColorBrush(Color.FromRgb(0x40, 0x40, 0x40)),
            Margin = new Thickness(0, 14, 0, 10)
        });

        // ── Custom icon ──
        mainPanel.Children.Add(new TextBlock
        {
            Text = "自定义图标",
            FontSize = 12,
            Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            Margin = new Thickness(0, 0, 0, 8)
        });

        var customRow = new StackPanel { Orientation = Orientation.Horizontal };

        // Preview
        var previewBorder = new Border
        {
            Width = 42, Height = 42,
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x2D)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50)),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 10, 0),
        };
        _customPreviewBorder = previewBorder;

        var previewGrid = new Grid();
        _customPreviewEmoji = new TextBlock
        {
            Text = "",
            FontSize = 20,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _customPreviewImage = new Image
        {
            Width = 32, Height = 32,
            Stretch = System.Windows.Media.Stretch.Uniform,
            Visibility = Visibility.Collapsed,
        };
        previewGrid.Children.Add(_customPreviewEmoji);
        previewGrid.Children.Add(_customPreviewImage);
        previewBorder.Child = previewGrid;
        customRow.Children.Add(previewBorder);

        // Browse button
        var browseBtn = new Button
        {
            Content = "浏览...",
            Width = 72, Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Background = new SolidColorBrush(Color.FromRgb(0x3D, 0x3D, 0x3D)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
        };
        browseBtn.Click += BrowseCustomIcon;
        customRow.Children.Add(browseBtn);

        // Clear custom icon button
        var clearBtn = new Button
        {
            Content = "✕",
            Width = 28, Height = 28,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
            Background = Brushes.Transparent,
            Foreground = new SolidColorBrush(Color.FromRgb(0x99, 0x99, 0x99)),
            BorderThickness = new Thickness(0),
            Cursor = Cursors.Hand,
            ToolTip = "清除自定义图标",
        };
        clearBtn.Click += (_, _) => ClearCustom();
        customRow.Children.Add(clearBtn);

        mainPanel.Children.Add(customRow);

        // Show current custom icon if set
        if (!string.IsNullOrEmpty(currentCustomPath) && File.Exists(currentCustomPath))
        {
            ShowCustomPreview(currentCustomPath);
            _previewCustomPath = currentCustomPath;
        }

        // ── Buttons ──
        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var okBtn = new Button
        {
            Content = "确定", Width = 70, Height = 28,
            Margin = new Thickness(0, 0, 8, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4)),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
        };
        okBtn.Click += (_, _) => { DialogResult = true; Close(); };
        var cancelBtn = new Button
        {
            Content = "取消", Width = 70, Height = 28,
            Background = new SolidColorBrush(Color.FromRgb(0x3D, 0x3D, 0x3D)),
            Foreground = new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
        };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        btnPanel.Children.Add(okBtn);
        btnPanel.Children.Add(cancelBtn);
        mainPanel.Children.Add(btnPanel);

        Content = mainPanel;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; Close(); }
        };
    }

    private void SelectPreset(string emoji, Border border)
    {
        // Clear custom
        _previewCustomPath = null;
        ShowEmojiPreview("");
        if (_customPreviewBorder != null)
        {
            _customPreviewBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
        }

        // Clear previous preset highlight
        if (_selectedPresetBorder != null)
        {
            _selectedPresetBorder.Background = Brushes.Transparent;
            _selectedPresetBorder.BorderThickness = new Thickness(0);
            _selectedPresetBorder.BorderBrush = null;
        }

        // Highlight new preset
        ApplyPresetHighlight(border);
        _selectedPresetBorder = border;
        _selectedEmoji = emoji;
    }

    private static void ApplyPresetHighlight(Border border)
    {
        border.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD4));
        border.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
        border.BorderThickness = new Thickness(2);
    }

    private void BrowseCustomIcon(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "选择图标文件",
            Filter = "PNG 图片|*.png|所有图片|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*",
        };
        if (dlg.ShowDialog() != true) return;

        _previewCustomPath = dlg.FileName;
        ShowCustomPreview(dlg.FileName);

        // Clear preset highlight
        if (_selectedPresetBorder != null)
        {
            _selectedPresetBorder.Background = Brushes.Transparent;
            _selectedPresetBorder.BorderThickness = new Thickness(0);
            _selectedPresetBorder.BorderBrush = null;
            _selectedPresetBorder = null;
        }

        // Highlight custom preview
        if (_customPreviewBorder != null)
        {
            _customPreviewBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
        }
    }

    private void ShowCustomPreview(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();

            if (_customPreviewImage != null && _customPreviewEmoji != null)
            {
                _customPreviewImage.Source = bmp;
                _customPreviewImage.Visibility = Visibility.Visible;
                _customPreviewEmoji.Visibility = Visibility.Collapsed;
            }
        }
        catch
        {
            ShowEmojiPreview("❓"); // ❓
        }
    }

    private void ShowEmojiPreview(string emoji)
    {
        if (_customPreviewEmoji != null && _customPreviewImage != null)
        {
            _customPreviewEmoji.Text = emoji;
            _customPreviewEmoji.Visibility = string.IsNullOrEmpty(emoji) ? Visibility.Collapsed : Visibility.Visible;
            _customPreviewImage.Visibility = Visibility.Collapsed;
        }
    }

    private void ClearCustom()
    {
        _previewCustomPath = null;
        ShowEmojiPreview("");
        if (_customPreviewBorder != null)
        {
            _customPreviewBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x50, 0x50, 0x50));
        }
    }

    /// <summary>Returns (emoji, customIconPath) or null if cancelled.</summary>
    public static (string emoji, string? customPath)? Show(string currentEmoji, string? currentCustomPath)
    {
        var dlg = new IconPickerDialog(currentEmoji, currentCustomPath ?? "");
        if (dlg.ShowDialog() != true) return null;

        string? finalCustomPath = null;
        if (!string.IsNullOrEmpty(dlg._previewCustomPath))
        {
            // Copy to Categories cache directory
            try
            {
                Directory.CreateDirectory(CustomIconDir);
                var hash = Convert.ToHexString(
                    MD5.HashData(Encoding.UTF8.GetBytes(dlg._previewCustomPath))).ToLower()[..8];
                var dest = Path.Combine(CustomIconDir, $"cat_{hash}.png");
                File.Copy(dlg._previewCustomPath, dest, overwrite: true);
                finalCustomPath = dest;
            }
            catch { }
        }

        return (dlg._selectedEmoji, finalCustomPath);
    }
}
