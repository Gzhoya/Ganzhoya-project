using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace InPro.ViewModels;

/// <summary>
/// 创建隐私分类对话框：名称 + 图标 + 密码两遍确认。
/// 校验错误用对话框内联红色提示，失败时对话框保留以便重试。
/// </summary>
public partial class PrivacyCreateDialog : Window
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

    private readonly TextBox _nameBox;
    private readonly PasswordBox _pwdBox;
    private readonly PasswordBox _confirmBox;
    private readonly TextBlock _errorText;
    private string _selectedIcon;

    /// <summary>校验通过后立即捕获密码（Closed 事件会 Clear 密码框，不能延迟读取）。</summary>
    private string? _capturedPassword;

    private string CategoryName => _nameBox.Text.Trim();
    private string Password => _capturedPassword ?? _pwdBox.Password;
    public string SelectedIcon => _selectedIcon;

    private PrivacyCreateDialog()
    {
        Title = "创建隐私分类";
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Owner = Application.Current.MainWindow;

        _selectedIcon = PresetIcons[^1]; // 默认 🔒

        var sp = new StackPanel { Margin = new Thickness(16), MinWidth = 340 };

        // ── 分类名称 ──
        sp.Children.Add(new TextBlock { Text = "分类名称：", Margin = new Thickness(0, 0, 0, 6) });
        _nameBox = new TextBox { MinWidth = 320 };
        sp.Children.Add(_nameBox);

        // ── 图标 ──
        sp.Children.Add(new TextBlock
        {
            Text = "选择图标：", Margin = new Thickness(0, 12, 0, 6),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        var iconPanel = new WrapPanel { Orientation = Orientation.Horizontal };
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
                foreach (var child in iconPanel.Children)
                {
                    if (child is Border b)
                    {
                        b.Background = Brushes.Transparent;
                        b.BorderThickness = new Thickness(0);
                    }
                }
                iconBorder.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD4));
                iconBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
                iconBorder.BorderThickness = new Thickness(2);
            };

            // 默认选中 🔒
            if (icon == PresetIcons[^1])
            {
                iconBorder.Background = new SolidColorBrush(Color.FromArgb(0x33, 0x00, 0x78, 0xD4));
                iconBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));
                iconBorder.BorderThickness = new Thickness(2);
            }
            iconPanel.Children.Add(iconBorder);
        }
        sp.Children.Add(iconPanel);

        // ── 密码 ──
        sp.Children.Add(new TextBlock
        {
            Text = "设置密码（至少 4 位）：", Margin = new Thickness(0, 12, 0, 6),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        _pwdBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_pwdBox);

        sp.Children.Add(new TextBlock
        {
            Text = "再次输入密码：", Margin = new Thickness(0, 10, 0, 6),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        _confirmBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_confirmBox);

        // ── 内联错误提示 ──
        _errorText = new TextBlock
        {
            Text = "", Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x4F, 0x4F)),
            Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        sp.Children.Add(_errorText);

        // ── 按钮 ──
        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okBtn = new Button { Content = "创建", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        okBtn.Click += (_, _) => TrySubmit();
        var cancelBtn = new Button { Content = "取消", Width = 70, Height = 28 };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        btnPanel.Children.Add(okBtn);
        btnPanel.Children.Add(cancelBtn);
        sp.Children.Add(btnPanel);

        Content = sp;

        PreviewKeyDown += (_, e) =>
        {
            // IME 激活时 Enter 以 ImeProcessed 到达：ImeProcessedKey 是真实按键，
            // 但中文 IME 无候选词时 ImeProcessedKey 会返回无效值，此时用物理键状态兜底
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key != Key.Enter && key != Key.Return && key != Key.Escape
                && e.Key == Key.ImeProcessed)
            {
                if (Keyboard.IsKeyDown(Key.Return)) key = Key.Return;
                else if (Keyboard.IsKeyDown(Key.Escape)) key = Key.Escape;
            }
            if (key == Key.Enter || key == Key.Return)
            {
                // 不能在此事件处理器内同步关闭窗口：ShowDialog 模态循环不会返回
                // （窗口已销毁但 DispatcherFrame 卡住），必须延迟到事件栈外执行
                e.Handled = true;
                Dispatcher.BeginInvoke(() => TrySubmit());
            }
            else if (key == Key.Escape)
            {
                e.Handled = true;
                Dispatcher.BeginInvoke(() => { DialogResult = false; Close(); });
            }
        };

        _nameBox.Loaded += (_, _) => _nameBox.Focus();

        // 关闭时清空密码框内存内容
        Closed += (_, _) =>
        {
            _pwdBox.Clear();
            _confirmBox.Clear();
        };
    }

    private void TrySubmit()
    {
        if (string.IsNullOrWhiteSpace(CategoryName))
        {
            ShowError("请输入分类名称。");
            return;
        }
        if (string.IsNullOrEmpty(Password))
        {
            ShowError("请输入密码。");
            return;
        }
        if (Password.Length < 4)
        {
            ShowError("密码至少需要 4 位。");
            return;
        }
        if (Password != _confirmBox.Password)
        {
            ShowError("两次输入的密码不一致。");
            return;
        }
        // 在窗口关闭（Closed → 清空密码框）之前捕获密码
        _capturedPassword = _pwdBox.Password;
        DialogResult = true;
        Close();
    }

    private void ShowError(string message)
    {
        _errorText.Text = message;
        _errorText.Visibility = Visibility.Visible;
    }

    /// <summary>返回 (名称, 图标, 密码)；取消返回 null。</summary>
    public new static (string name, string icon, string password)? Show()
    {
        var dlg = new PrivacyCreateDialog();
        if (dlg.ShowDialog() != true) return null;
        return (dlg.CategoryName, dlg.SelectedIcon, dlg.Password);
    }
}
