using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using InPro.Models;
using InPro.Services;

namespace InPro.ViewModels;

public partial class ItemEditDialog : Window
{
    public string ItemName { get; set; }
    public string TargetPath { get; set; }
    public string Arguments { get; set; }
    public string WorkingDir { get; set; }
    public string Description { get; set; }
    public bool RunAsAdmin { get; set; }

    private readonly AppItem _item;
    private readonly TextBox _nameBox, _pathBox, _argsBox, _workDirBox, _descBox;
    private readonly CheckBox _adminCheck;

    public ItemEditDialog(AppItem item)
    {
        Title = "编辑软件";
        WindowStyle = WindowStyle.ToolWindow;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        MinWidth = 400;

        _item = item;
        ItemName = item.Name;
        TargetPath = item.TargetPath;
        Arguments = item.Arguments;
        WorkingDir = item.WorkingDir;
        Description = item.SearchText ?? "";
        RunAsAdmin = item.RunAsAdmin;

        var grid = new Grid { Margin = new Thickness(16) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        int r = 0;
        AddRow(grid, r++, "名称:", _nameBox = new TextBox { Text = ItemName, MinWidth = 280 });
        AddRow(grid, r++, "路径:", _pathBox = new TextBox { Text = TargetPath, MinWidth = 280 });
        AddRow(grid, r++, "参数:", _argsBox = new TextBox { Text = Arguments, MinWidth = 280 });
        AddRow(grid, r++, "工作目录:", _workDirBox = new TextBox { Text = WorkingDir, MinWidth = 280 });
        AddRow(grid, r++, "备注:", _descBox = new TextBox { Text = Description, MinWidth = 280 });

        // Browse button row
        var browseBtn = new Button { Content = "浏览...", Width = 70, Height = 26, Margin = new Thickness(0, 4, 0, 0) };
        browseBtn.Click += (_, _) =>
        {
            var dlg = new OpenFileDialog
            {
                Title = "选择程序",
                Filter = "可执行文件|*.exe;*.lnk;*.bat;*.cmd|所有文件|*.*"
            };
            if (dlg.ShowDialog() == true)
            {
                _pathBox.Text = dlg.FileName;
                if (string.IsNullOrWhiteSpace(_nameBox.Text))
                    _nameBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
            }
        };
        Grid.SetRow(browseBtn, r++);
        Grid.SetColumn(browseBtn, 1);
        grid.Children.Add(browseBtn);

        _adminCheck = new CheckBox { Content = "以管理员身份运行", IsChecked = RunAsAdmin, Margin = new Thickness(0, 8, 0, 0) };
        Grid.SetRow(_adminCheck, r++);
        Grid.SetColumn(_adminCheck, 1);
        grid.Children.Add(_adminCheck);

        // Buttons
        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okBtn = new Button { Content = "确定", Width = 70, Height = 28, Margin = new Thickness(0, 0, 8, 0) };
        okBtn.Click += (_, _) => { SaveAndClose(); };
        var cancelBtn = new Button { Content = "取消", Width = 70, Height = 28, IsCancel = true };
        cancelBtn.Click += (_, _) => { DialogResult = false; Close(); };
        btnPanel.Children.Add(okBtn);
        btnPanel.Children.Add(cancelBtn);
        Grid.SetRow(btnPanel, r++);
        Grid.SetColumnSpan(btnPanel, 2);
        grid.Children.Add(btnPanel);

        Content = grid;
        _nameBox.Focus();
        _nameBox.SelectAll();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; Close(); }
        };
    }

    private void AddRow(Grid grid, int row, string label, Control control)
    {
        var lbl = new TextBlock { Text = label, Margin = new Thickness(0, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(lbl, row);
        Grid.SetColumn(lbl, 0);
        grid.Children.Add(lbl);

        control.Margin = new Thickness(0, 4, 0, 4);
        Grid.SetRow(control, row);
        Grid.SetColumn(control, 1);
        grid.Children.Add(control);
    }

    private void SaveAndClose()
    {
        ItemName = _nameBox.Text.Trim();
        TargetPath = _pathBox.Text.Trim();
        Arguments = _argsBox.Text.Trim();
        WorkingDir = _workDirBox.Text.Trim();
        Description = _descBox.Text.Trim();
        RunAsAdmin = _adminCheck.IsChecked == true;

        if (string.IsNullOrWhiteSpace(ItemName))
        {
            MessageBox.Show("名称不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (string.IsNullOrWhiteSpace(TargetPath))
        {
            MessageBox.Show("路径不能为空", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Apply changes directly to the AppItem
        _item.Name = ItemName;
        _item.TargetPath = TargetPath;
        _item.Arguments = Arguments;
        _item.WorkingDir = WorkingDir;
        _item.SearchText = Description;
        _item.RunAsAdmin = RunAsAdmin;

        // Synchronously save to disk immediately
        ConfigService.Instance.SaveImmediate(ConfigService.Instance.Current);

        DialogResult = true;
        Close();
    }
}
