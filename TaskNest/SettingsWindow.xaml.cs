using System.Windows;
using System.Windows.Input;
using InPro.ViewModels;

namespace InPro;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _vm;
    private bool _isModified;

    public SettingsWindow()
    {
        InitializeComponent();
        _vm = new SettingsViewModel();
        DataContext = _vm;
        Owner = Application.Current.MainWindow;
        _vm.PropertyChanged += (_, _) => _isModified = true;
        _vm.PropertyChanged += (_, args) =>
        {
            // 热键录入/取消还原后立即重注册，无需重启
            if (args.PropertyName == nameof(SettingsViewModel.HotkeyText))
                (Application.Current as App)?.ReRegisterHotkey();
        };
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _vm.SaveAll();
    }

    private void AccentColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string color)
            _vm.AccentColor = color;
    }

    private void RecordHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.IsRecording)
        {
            _vm.IsRecording = false;
            RecordHint.Visibility = Visibility.Collapsed;
            return;
        }
        _vm.IsRecording = true;
        _vm.HintText = "按下组合键（Ctrl / Alt / Shift / Win + 一个键）...";
        RecordHint.Visibility = Visibility.Visible;
        // 用 PreviewKeyDown：普通 KeyDown 在中文输入法激活时可能不触发
        PreviewKeyDown += OnRecordKeyDown;
    }

    private void OnRecordKeyDown(object sender, KeyEventArgs e)
    {
        _vm.RecordKeyDown(e);
        if (!_vm.IsRecording)
        {
            RecordHint.Visibility = Visibility.Collapsed;
            PreviewKeyDown -= OnRecordKeyDown;
        }
    }

    private void BatchImport_Click(object sender, RoutedEventArgs e)
    {
        if (Owner is MainWindow mw)
            mw.GetViewModel().BatchImportFromStartMenu();
    }

    private void OpenConfigDir_Click(object sender, RoutedEventArgs e)
    {
        var dir = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData), "InPro");
        if (System.IO.Directory.Exists(dir))
            System.Diagnostics.Process.Start("explorer.exe", dir);
        else
            MessageBox.Show("配置目录尚不存在", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ResetAll_Click(object sender, RoutedEventArgs e)
    {
        var result = MessageBox.Show("确定要删除所有配置和数据吗？\n此操作不可恢复！",
            "确认重置", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        _vm.ResetAll();
        if (Owner is MainWindow mw)
            mw.RefreshFromSettings();
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.SaveAll();
        if (Owner is MainWindow mw)
            mw.ApplyAllSettings();
        _isModified = false;
        Close();
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        _vm.SaveAll();
        if (Owner is MainWindow mw)
            mw.ApplyAllSettings();
        _isModified = false;
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isModified)
        {
            var result = MessageBox.Show("有未保存的更改，确定要取消吗？", "确认",
                MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (result != MessageBoxResult.No)
            {
                _vm.CancelChanges();
                Close();
            }
        }
        else
        {
            Close();
        }
    }

    private void BrowseAppIcon_Click(object sender, RoutedEventArgs e)
    {
        _vm.BrowseAndConvertAppIcon();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !_vm.IsRecording) Close();
    }
}
