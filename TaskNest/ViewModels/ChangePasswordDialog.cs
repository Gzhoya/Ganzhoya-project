using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InPro.Models;
using InPro.Services;

namespace InPro.ViewModels;

/// <summary>
/// 修改隐私分类密码对话框：先验证旧密码（与解锁共用错误计数逻辑），
/// 再输入新密码两遍确认。成功后换新盐重哈希。
/// </summary>
public partial class ChangePasswordDialog : Window
{
    private readonly Category _category;
    private readonly PasswordBox _oldBox;
    private readonly PasswordBox _newBox;
    private readonly PasswordBox _confirmBox;
    private readonly TextBlock _errorText;

    private ChangePasswordDialog(Category category)
    {
        _category = category;
        Title = "修改密码";
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Owner = Application.Current.MainWindow;

        var sp = new StackPanel { Margin = new Thickness(16), MinWidth = 320 };

        sp.Children.Add(new TextBlock
        {
            Text = $"修改“{_category.Name}”的密码（连续输错 {PrivacyService.LockThreshold} 次将永久锁定）：",
            Margin = new Thickness(0, 0, 0, 8), TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)),
        });

        sp.Children.Add(new TextBlock
        {
            Text = "旧密码：", Margin = new Thickness(0, 6, 0, 4),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        _oldBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_oldBox);

        sp.Children.Add(new TextBlock
        {
            Text = "新密码（至少 4 位）：", Margin = new Thickness(0, 10, 0, 4),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        _newBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_newBox);

        sp.Children.Add(new TextBlock
        {
            Text = "再次输入新密码：", Margin = new Thickness(0, 10, 0, 4),
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80))
        });
        _confirmBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_confirmBox);

        _errorText = new TextBlock
        {
            Text = "", Foreground = new SolidColorBrush(Color.FromRgb(0xD9, 0x4F, 0x4F)),
            Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
            Visibility = Visibility.Collapsed,
        };
        sp.Children.Add(_errorText);

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okBtn = new Button { Content = "确定", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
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

        _oldBox.Loaded += (_, _) => _oldBox.Focus();
        Closed += (_, _) =>
        {
            _oldBox.Clear();
            _newBox.Clear();
            _confirmBox.Clear();
        };
    }

    private void TrySubmit()
    {
        if (_category.IsLocked)
        {
            _errorText.Text = "该分类已锁定，不能修改密码。";
            _errorText.Visibility = Visibility.Visible;
            return;
        }

        var oldResult = PasswordUnlockDialog.VerifyOldPassword(_category, _oldBox.Password);
        if (oldResult == OldPasswordResult.LockedOut)
        {
            _category.IsLocked = true;
            ConfigService.Instance.SaveImmediate();
            // 显式 owner 为对话框自身，避免透明主窗口作为 owner 时显示异常
            MessageBox.Show(this,
                "密码连续错误 10 次，该分类已永久锁定。\n只能右键删除该分类后重新创建。",
                "已锁定", MessageBoxButton.OK, MessageBoxImage.Warning);
            DialogResult = false;
            Close();
            return;
        }
        if (oldResult == OldPasswordResult.Wrong)
        {
            _errorText.Text = PasswordUnlockDialog.WrongAttemptHint(_category);
            _errorText.Visibility = Visibility.Visible;
            _oldBox.Clear();
            _oldBox.Focus();
            return;
        }

        // 旧密码正确
        if (string.IsNullOrEmpty(_newBox.Password))
        {
            _errorText.Text = "请输入新密码。";
            _errorText.Visibility = Visibility.Visible;
            return;
        }
        if (_newBox.Password.Length < 4)
        {
            _errorText.Text = "新密码至少需要 4 位。";
            _errorText.Visibility = Visibility.Visible;
            return;
        }
        if (_newBox.Password != _confirmBox.Password)
        {
            _errorText.Text = "两次输入的新密码不一致。";
            _errorText.Visibility = Visibility.Visible;
            return;
        }

        // 验证成功：计数清零，换新盐重哈希
        _category.FailedAttempts = 0;
        _category.PasswordSalt = PrivacyService.NewSaltHex();
        _category.PasswordHash = PrivacyService.Hash(_newBox.Password, _category.PasswordSalt);
        ConfigService.Instance.SaveImmediate();
        DialogResult = true;
        Close();
    }

    /// <summary>修改成功返回 true。</summary>
    public static bool Show(Category category)
    {
        var dlg = new ChangePasswordDialog(category);
        return dlg.ShowDialog() == true;
    }
}
