using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace InPro.ViewModels;

public partial class InputDialog : Window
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
    };

    private readonly TextBox _resultBox;
    private string _selectedIcon;
    private string Result => _resultBox.Text;
    public string SelectedIcon => _selectedIcon;

    private InputDialog(string title, string label, string defaultValue, bool showIcons)
    {
        Title = title;
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Owner = Application.Current.MainWindow;

        _selectedIcon = PresetIcons[0]; // default 📁

        var sp = new StackPanel { Margin = new Thickness(16) };
        sp.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) });

        var tb = new TextBox { Text = defaultValue, MinWidth = 320 };
        tb.SelectAll();
        tb.Loaded += (_, _) => tb.Focus();
        sp.Children.Add(tb);

        if (showIcons)
        {
            var iconLabel = new TextBlock
            {
                Text = "选择图标：", Margin = new Thickness(0, 12, 0, 6),
                FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
            };
            sp.Children.Add(iconLabel);

            var iconPanel = new WrapPanel { Orientation = Orientation.Horizontal };
            Border? selectedBorder = null;

            foreach (var icon in PresetIcons)
            {
                var iconBorder = new Border
                {
                    Width = 36, Height = 36,
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 6, 6),
                    Cursor = Cursors.Hand,
                    Tag = icon,
                    Child = new TextBlock
                    {
                        Text = icon, FontSize = 18,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center,
                    }
                };

                iconBorder.MouseLeftButtonDown += (_, _) =>
                {
                    _selectedIcon = icon;

                    // Reset all borders
                    foreach (var child in iconPanel.Children)
                    {
                        if (child is Border b)
                        {
                            b.Background = Brushes.Transparent;
                            b.BorderThickness = new Thickness(0);
                        }
                    }

                    // Highlight selected
                    iconBorder.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD4));
                    iconBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
                    iconBorder.BorderThickness = new Thickness(2);
                    selectedBorder = iconBorder;
                };

                // Select default (📁)
                if (icon == PresetIcons[0])
                {
                    iconBorder.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD4));
                    iconBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
                    iconBorder.BorderThickness = new Thickness(2);
                    selectedBorder = iconBorder;
                }

                iconPanel.Children.Add(iconBorder);
            }
            sp.Children.Add(iconPanel);
        }

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okBtn = new Button
        {
            Content = "确定", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0)
        };
        okBtn.Click += (_, _) => { DialogResult = true; Close(); };
        var cancelBtn = new Button { Content = "取消", Width = 70, Height = 28 };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        btnPanel.Children.Add(okBtn);
        btnPanel.Children.Add(cancelBtn);
        sp.Children.Add(btnPanel);

        Content = sp;
        tb.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { DialogResult = true; Close(); }
            if (e.Key == Key.Escape) { DialogResult = false; Close(); }
        };
        _resultBox = tb;
    }

    /// <summary>Simple text input (backward compatible).</summary>
    public static string? Show(string title, string label, string defaultValue)
    {
        var dlg = new InputDialog(title, label, defaultValue, showIcons: false);
        return dlg.ShowDialog() == true ? dlg.Result : null;
    }

    /// <summary>Text input with icon selection. Returns (name, icon) or null.</summary>
    public static (string name, string icon)? ShowWithIcon(string title, string label, string defaultValue)
    {
        var dlg = new InputDialog(title, label, defaultValue, showIcons: true);
        return dlg.ShowDialog() == true ? (dlg.Result, dlg.SelectedIcon) : null;
    }
}
