using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InPro.Models;
using InPro.Services;

namespace InPro.ViewModels;

/// <summary>旧密码验证结果。</summary>
public enum OldPasswordResult { Success, Wrong, LockedOut }

/// <summary>
/// 解锁隐私分类对话框。失败时内联提示并留在对话框内重试；
/// 每次失败立即落盘计数，连错 10 次永久锁定（锁死后正确密码也无效）。
/// </summary>
public partial class PasswordUnlockDialog : Window
{
    private readonly Category _category;
    private readonly PasswordBox _pwdBox;
    private readonly TextBlock _errorText;

    private PasswordUnlockDialog(Category category)
    {
        _category = category;
        Title = "解锁分类";
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Owner = Application.Current.MainWindow;

        var sp = new StackPanel { Margin = new Thickness(16), MinWidth = 320 };

        var hint = _category.IsLocked
            ? "该分类已锁定，只能删除后重新创建。"
            : $"输入密码解锁“{_category.Name}”（连续输错 {PrivacyService.LockThreshold} 次将永久锁定）：";
        sp.Children.Add(new TextBlock
        {
            Text = hint, Margin = new Thickness(0, 0, 0, 8),
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x80, 0x80)),
        });

        _pwdBox = new PasswordBox { MinWidth = 320 };
        sp.Children.Add(_pwdBox);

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
        var okBtn = new Button { Content = "解锁", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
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

        _pwdBox.Loaded += (_, _) => _pwdBox.Focus();
        Closed += (_, _) => _pwdBox.Clear();
    }

    private void TrySubmit()
    {
        if (_category.IsLocked)
        {
            _errorText.Text = "该分类已锁定，只能删除后重新创建。";
            _errorText.Visibility = Visibility.Visible;
            return;
        }

        var result = VerifyOldPassword(_category, _pwdBox.Password);
        switch (result)
        {
            case OldPasswordResult.Success:
                _category.FailedAttempts = 0;
                _category.IsUnlocked = true;
                ConfigService.Instance.SaveImmediate();
                DialogResult = true;
                Close();
                break;

            case OldPasswordResult.LockedOut:
                _category.IsLocked = true;
                ConfigService.Instance.SaveImmediate();
                // 显式指定 owner（对话框自身）：避免默认 owner 为透明主窗口时
                // Win32 MessageBox 可能无法正常显示的问题
                MessageBox.Show(this,
                    "密码连续错误 10 次，该分类已永久锁定。\n只能右键删除该分类后重新创建。",
                    "已锁定", MessageBoxButton.OK, MessageBoxImage.Warning);
                DialogResult = false;
                Close();
                break;

            case OldPasswordResult.Wrong:
                _errorText.Text = WrongAttemptHint(_category);
                _errorText.Visibility = Visibility.Visible;
                _pwdBox.Clear();
                _pwdBox.Focus();
                break;
        }
    }

    /// <summary>
    /// 验证旧密码（解锁 / 修改密码共用）。失败时递增计数并立即落盘；
    /// 达到锁定阈值返回 LockedOut（由调用方设置 IsLocked 并保存）。
    /// </summary>
    internal static OldPasswordResult VerifyOldPassword(Category category, string oldPassword)
    {
        if (category.IsLocked) return OldPasswordResult.LockedOut;
        if (!PrivacyService.Verify(oldPassword, category.PasswordHash, category.PasswordSalt))
        {
            category.FailedAttempts++;
            ConfigService.Instance.SaveImmediate();
            if (category.FailedAttempts >= PrivacyService.LockThreshold)
                return OldPasswordResult.LockedOut;
            return OldPasswordResult.Wrong;
        }
        return OldPasswordResult.Success;
    }

    /// <summary>连错第 3/6/9 次时给出更强警告文案。</summary>
    internal static string WrongAttemptHint(Category category)
    {
        var n = category.FailedAttempts;
        return n % PrivacyService.WarnEvery == 0
            ? $"密码错误，已连续输错 {n} 次！累计 {PrivacyService.LockThreshold} 次将永久锁定。"
            : "密码错误，请重试。";
    }

    /// <summary>解锁成功返回 true。</summary>
    public static bool Show(Category category)
    {
        var dlg = new PasswordUnlockDialog(category);
        return dlg.ShowDialog() == true;
    }
}
