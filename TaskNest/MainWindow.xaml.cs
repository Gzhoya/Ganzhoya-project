using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using InPro.Models;
using InPro.Services;
using InPro.ViewModels;

namespace InPro;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly ConfigService _cfg = ConfigService.Instance;
    private AppConfig _config = null!;
    private SettingsWindow? _settingsWindow;
    private bool _suppressDeactivated;
    private bool _isDragging;
    private bool _isDialogOpen;
    private bool _isShuttingDown;
    private double _savedOpacity;
    private int _deactivatedGen;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private const int WM_GETMINMAXINFO = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            var monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(monitor, ref mi))
                {
                    int workW = mi.rcWork.Right - mi.rcWork.Left;
                    int workH = mi.rcWork.Bottom - mi.rcWork.Top;
                    mmi.ptMaxPosition.X = mi.rcWork.Left;
                    mmi.ptMaxPosition.Y = mi.rcWork.Top;
                    mmi.ptMaxSize.X = workW;
                    mmi.ptMaxSize.Y = workH;
                    mmi.ptMaxTrackSize.X = workW;
                    mmi.ptMaxTrackSize.Y = workH;
                    Marshal.StructureToPtr(mmi, lParam, false);
                    handled = true;
                }
            }
        }
        return IntPtr.Zero;
    }

    public MainWindow()
    {
        InitializeComponent();

        // Set up WindowChrome for proper dragging
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            GlassFrameThickness = new Thickness(0),
            ResizeBorderThickness = new Thickness(4),
            UseAeroCaptionButtons = false,
        });

        _vm = new MainViewModel();
        DataContext = _vm;

        // Drag-reorder tracking (Window-level)
        PreviewMouseMove += Window_PreviewMouseMove;
        PreviewMouseLeftButtonUp += Window_PreviewMouseLeftButtonUp;
        MouseLeave += Window_MouseLeave;

        SourceInitialized += (_, _) =>
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            var source = System.Windows.Interop.HwndSource.FromHwnd(hwnd);
            source?.AddHook(WndProc);
        };
    }

    public MainViewModel GetViewModel() => _vm;

    public void RefreshFromSettings()
    {
        _config = _cfg.Load();
        ApplyAllSettings();
        _vm.Load();
        _vm.RefreshIcons();
        ApplyPanelStates();
        UpdateEmptyState();
    }

    public void ApplyOpacity(double opacity)
    {
        SetOpacity(opacity);
    }

    public void ApplyAllSettings()
    {
        SetOpacity(_config.Settings.Opacity);
        ApplyTheme(_config.Settings.Theme);
        MainBorder.CornerRadius = new CornerRadius(_config.Settings.CornerRadius);
        LeftColumn.Width = new GridLength(_config.Settings.CategoryWidth);
        Topmost = _config.Settings.WindowTopmost;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _config = _cfg.Load();

        // Restore window position
        var wp = _config.WindowPosition;
        Left = wp.X;
        Top = wp.Y;
        Width = wp.Width;
        Height = wp.Height;

        // Clamp to screen
        EnsureOnScreen();

        // Apply all settings (theme, opacity, corner radius, etc.)
        ApplyAllSettings();
        _savedOpacity = _config.Settings.Opacity;

        // Load data (icons deferred to avoid desktop icon flash)
        _vm.Load();
        ApplyPanelStates();
        UpdateEmptyState();
        _vm.LoadIconsDeferred();

        // Listen for VM state changes
        _vm.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(MainViewModel.FilteredItems))
                UpdateEmptyState();
            if (args.PropertyName == nameof(MainViewModel.BottomBarExpanded))
                AnimateBottomBar(_vm.BottomBarExpanded);
        };
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        // Always cancel WPF close. Exit goes through DoExit() → Environment.Exit().
        System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [Window_Closing] cancel=true, will invoke CloseButton\n");
        e.Cancel = true;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_isShuttingDown || !IsLoaded) return;
            CloseButton_Click(sender, new RoutedEventArgs());
        }));
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        if (!IsLoaded || _isShuttingDown || _suppressDeactivated) return;
        if (_isDragging) return;
        if (_isDialogOpen) return;
        if (_searchExpanded) return;
        if (_config == null || !_config.Settings.AutoHide) return;

        int myGen = ++_deactivatedGen;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (myGen != _deactivatedGen) return;
            if (_isShuttingDown || !IsLoaded) return;
            if (!IsActive && !_suppressDeactivated && !_isDragging && !_isDialogOpen && !_searchExpanded)
                Hide();
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Ctrl+F: open search
        if (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            ExpandSearch();
            e.Handled = true;
            return;
        }

        // Esc: collapse search first, then hide window
        if (e.Key == Key.Escape)
        {
            if (_searchExpanded)
            {
                CollapseSearch();
                e.Handled = true;
                return;
            }
            if (!_vm.Categories.Any(c => c.IsEditing))
            {
                if (_isShuttingDown) return;
                _suppressDeactivated = true;
                ShowInTaskbar = false;
                Hide();
                _suppressDeactivated = false;
            }
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) return;
        if (e.ClickCount > 1) return;

        DragMove();
        e.Handled = true;
    }

    private void EnsureOnScreen()
    {
        var wa = SystemParameters.WorkArea;
        if (Left < wa.Left - 100) Left = wa.Left;
        if (Top < wa.Top - 100) Top = wa.Top;
        if (Left + 200 > wa.Right) Left = wa.Right - 200;
        if (Top + 100 > wa.Bottom) Top = wa.Bottom - 100;
    }

    public void ApplyTheme(string theme)
    {
        // Swap resource dictionaries at App level
        if (Application.Current is App app)
            app.SwapTheme(theme);

        bool isDark = theme switch
        {
            "light" => false,
            "dark" => true,
            _ => IsSystemDarkMode()
        };

        if (isDark)
        {
            MainBorder.Background = MakeBrush(_savedOpacity, 0x1E, 0x1E, 0x1E);
            MainBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0x3F, 0x3F, 0x3F));
        }
        else
        {
            MainBorder.Background = MakeBrush(_savedOpacity, 0xF5, 0xF5, 0xF5);
            MainBorder.BorderBrush = new SolidColorBrush(Color.FromRgb(0xD0, 0xD0, 0xD0));
        }
    }

    private void SetOpacity(double opacity)
    {
        _savedOpacity = Math.Clamp(opacity, 0.0, 1.0);
        ApplyTheme(_config.Settings.Theme);
    }

    private static Brush MakeBrush(double opacity, byte r, byte g, byte b)
    {
        var a = (byte)(opacity * 255);
        return new SolidColorBrush(Color.FromArgb(a, r, g, b));
    }

    private static bool IsSystemDarkMode()
    {
        try
        {
            const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
            var value = Microsoft.Win32.Registry.GetValue(key, "AppsUseLightTheme", 1);
            return value is 0;
        }
        catch { return true; }
    }

    public void ShowWindow()
    {
        if (_isShuttingDown || !IsLoaded) return;
        EnsureOnScreen();
        _vm.Load();
        _vm.RefreshIcons();
        UpdateEmptyState();
        ShowInTaskbar = true;
        Show();
        Activate();
        SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
    }

    public void ToggleWindow()
    {
        if (_isShuttingDown || !IsLoaded) return;
        if (IsVisible)
        {
            _suppressDeactivated = true;
            Hide();
            ShowInTaskbar = false;
            _suppressDeactivated = false;
        }
        else
        {
            ShowWindow();
        }
    }

    public void ToggleFromTray()
    {
        if (_isShuttingDown || !IsLoaded) return;
        if (!IsVisible || WindowState == WindowState.Minimized)
        {
            ShowInTaskbar = true;
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Focus();
            SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        }
        else
        {
            _suppressDeactivated = true;
            Hide();
            ShowInTaskbar = false;
            _suppressDeactivated = false;
        }
    }

    private void UpdateEmptyState()
    {
        var hasCats = _vm.Categories.Count > 0;
        var hasSel = _vm.SelectedCategory != null;
        var hasItems = _vm.FilteredItems.Count > 0;
        var sel = _vm.SelectedCategory;

        // 解锁按钮默认隐藏，仅隐私分类锁定态显示
        UnlockPrivacyBtn.Visibility = Visibility.Collapsed;

        if (!hasCats)
            EmptyHint.Text = "点击 ＋ 新建分类";
        else if (!hasSel)
            EmptyHint.Text = "点击左侧分类查看软件";
        else if (!hasItems && sel!.IsPrivacyCategory && !sel.CanModify)
        {
            // 隐私分类未解锁/锁死：不泄露内容，只保留解锁入口，不显示提示文字
            EmptyHint.Text = "";
            if (!sel.IsLocked)
                UnlockPrivacyBtn.Visibility = Visibility.Visible;
        }
        else if (!hasItems)
            EmptyHint.Text = sel!.Items.Count == 0
                ? "该分类为空，拖拽 .exe / .lnk 到此处添加"
                : "未找到匹配的软件";

        EmptyState.Visibility = hasItems ? Visibility.Collapsed : Visibility.Visible;
        ItemsScroller.Visibility = hasItems ? Visibility.Visible : Visibility.Collapsed;
    }

    #region Category drag reorder

    private bool _catDragActive;
    private Category? _catDragCategory;
    private Point _catDragOrigin;
    private int _catDragSourceIndex = -1;

    private void Cat_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Find the category from the clicked element's DataContext
        DependencyObject? current = e.OriginalSource as DependencyObject;
        while (current != null)
        {
            if (current is FrameworkElement fe && fe.DataContext is Category cat)
            {
                // 隐私分类未解锁/锁死时不可拖动（但可正常选中）
                if (!cat.CanModify) return;
                _catDragCategory = cat;
                _catDragSourceIndex = _vm.Categories.IndexOf(cat);
                _catDragActive = false;
                _catDragOrigin = e.GetPosition(CategoryList);
                return;
            }
            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }
    }

    private void Cat_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (_catDragCategory == null) return;

        if (!_catDragActive)
        {
            var delta = e.GetPosition(CategoryList) - _catDragOrigin;
            if (Math.Abs(delta.Y) < 8) return;

            var container = CategoryList.ItemContainerGenerator.ContainerFromItem(_catDragCategory) as ListBoxItem;
            if (container != null)
            {
                container.Opacity = 0.4;
                _catDragActive = true;
                Mouse.Capture(CategoryList, CaptureMode.Element);
            }
        }
    }

    private void Cat_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_catDragCategory == null) return;

        var srcContainer = CategoryList.ItemContainerGenerator.ContainerFromItem(_catDragCategory) as ListBoxItem;
        if (srcContainer != null)
            srcContainer.Opacity = 1.0;

        Mouse.Capture(null);

        if (_catDragActive)
        {
            var pos = e.GetPosition(CategoryList);
            for (int i = 0; i < _vm.Categories.Count; i++)
            {
                var cat = _vm.Categories[i];
                if (cat == _catDragCategory) continue;
                // 隐私分类未解锁/锁死时不允许被其他分类撞动排序
                if (!cat.CanModify) continue;
                var targetContainer = CategoryList.ItemContainerGenerator.ContainerFromItem(cat) as ListBoxItem;
                if (targetContainer == null) continue;

                var bounds = new Rect(
                    targetContainer.TranslatePoint(new Point(0, 0), CategoryList),
                    new Size(targetContainer.ActualWidth, targetContainer.ActualHeight));

                if (bounds.Contains(pos))
                {
                    _vm.Categories.Move(_catDragSourceIndex, i);
                    for (int j = 0; j < _vm.Categories.Count; j++)
                        _vm.Categories[j].SortOrder = j;
                    // Sync SortOrder in config (Categories in VM is the same reference as _config.Categories)
                    _cfg.SaveImmediate(_cfg.Current);
                    break;
                }
            }
        }

        _catDragCategory = null;
        _catDragActive = false;
        _catDragSourceIndex = -1;
    }

    #endregion

    #region Item drag reorder

    private enum DragState { None, Waiting, Ready, Active }
    private DragState _dragState;
    private AppItem? _dragItem;
    private FrameworkElement? _dragElement;
    private Point _dragOrigin;
    private int _dragSourceIndex = -1;
    private int _dragTargetIndex = -1;
    private AppItem? _hoverTargetItem;
    private Border? _insertLine;
    private Border? _highlightRect;

    private void Item_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Always select the clicked item (single-click = select)
        if (sender is FrameworkElement fe0 && fe0.DataContext is AppItem item0)
            _vm.SelectedAppItem = item0;

        if (!string.IsNullOrEmpty(_vm.SearchText)) return;
        if (_vm.SelectedCategory == null || _vm.SelectedCategory.Items.Count <= 1) return;
        // 隐私分类未解锁/锁死时禁止排序拖拽
        if (!_vm.SelectedCategory.CanModify) return;
        if (sender is not FrameworkElement fe || fe.DataContext is not AppItem item) return;

        _dragItem = item;
        _dragElement = fe;
        _dragSourceIndex = _vm.FilteredItems.IndexOf(item);
        _dragTargetIndex = -1;
        _hoverTargetItem = null;
        _dragOrigin = e.GetPosition(ReorderOverlay);
    }

    private void Item_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is AppItem item)
            _vm.LaunchItem(item);
    }

    private void ActivateDrag()
    {
        if (_dragItem == null || _dragElement == null) { CleanupDrag(); return; }

        _dragState = DragState.Ready;
        _dragElement.Opacity = 0.4;

        DragPopupIcon.Source = _dragItem.IconSource;
        DragPopupText.Text = _dragItem.Name;
        DragPopup.PlacementTarget = this;
        DragPopup.IsOpen = true;

        Mouse.Capture(this, CaptureMode.Element);
    }

    private void Window_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        // Not in drag mode, but mouse-down recorded → check for movement
        if (_dragState == DragState.None)
        {
            if (_dragItem == null) return;
            var delta = e.GetPosition(ReorderOverlay) - _dragOrigin;
            if (Math.Abs(delta.X) < 5 && Math.Abs(delta.Y) < 5) return;
            ActivateDrag();
            return;
        }

        if (_dragState == DragState.Active || _dragState == DragState.Ready)
        {
            if (_dragItem == null || _dragElement == null) { CleanupDrag(); return; }

            var winPos = e.GetPosition(this);
            DragPopup.HorizontalOffset = winPos.X + 15;
            DragPopup.VerticalOffset = winPos.Y + 15;

            var overlayPos = e.GetPosition(ReorderOverlay);

            if (_dragState == DragState.Ready)
            {
                var delta = overlayPos - _dragOrigin;
                if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4) return;
                _dragState = DragState.Active;
            }

            UpdateInsertIndicator(overlayPos);
            UpdateTargetHighlight(overlayPos);
        }
    }

    private void Window_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Drag never activated — reset fields without touching mouse capture
        // (Mouse.Capture(null) would break the Button's internal click detection)
        if (_dragState == DragState.None)
        {
            _dragItem = null;
            _dragElement = null;
            _dragSourceIndex = -1;
            return;
        }

        e.Handled = true; // Suppress Button.Click when drag was active

        // Only modify collection on DROP — never during drag
        if (_dragItem != null && _vm.SelectedCategory != null)
        {
            var items = _vm.SelectedCategory.Items;
            var oldIdx = items.IndexOf(_dragItem);
            if (oldIdx < 0) { CleanupDrag(); return; }

            if (_hoverTargetItem != null)
            {
                // Swap: move dragged item to hovered item's position
                var hoverIdx = items.IndexOf(_hoverTargetItem);
                if (hoverIdx >= 0 && hoverIdx != oldIdx)
                    items.Move(oldIdx, hoverIdx);
            }
            else if (_dragTargetIndex >= 0 && _dragTargetIndex != oldIdx && _dragTargetIndex <= items.Count)
            {
                // Insert at gap position
                var newIdx = _dragTargetIndex > oldIdx ? _dragTargetIndex - 1 : _dragTargetIndex;
                if (newIdx >= 0 && newIdx < items.Count && newIdx != oldIdx)
                    items.Move(oldIdx, newIdx);
            }

            // Recalculate SortOrder and persist
            for (int i = 0; i < items.Count; i++)
                items[i].SortOrder = i;
            _vm.RefreshItems();
            _cfg.SaveImmediate(_cfg.Current);
        }

        CleanupDrag();
    }

    private void Window_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_dragState == DragState.Ready || _dragState == DragState.Active)
            CancelDrag();
    }

    private void CancelDrag()
    {
        CleanupDrag();
    }

    private void CleanupDrag()
    {
        // Restore source element
        if (_dragElement != null)
        {
            _dragElement.Opacity = 1.0;
        }

        // Close Popup
        DragPopup.IsOpen = false;

        // Remove overlay elements
        HideInsertIndicator();
        HideHighlight();

        Mouse.Capture(null);

        _dragState = DragState.None;
        _dragItem = null;
        _dragElement = null;
        _dragSourceIndex = -1;
        _dragTargetIndex = -1;
        _hoverTargetItem = null;
    }

    #region Insert indicator

    private void CreateInsertLine()
    {
        _insertLine = new Border
        {
            Width = 2,
            Background = (Brush)FindResource("AccentBrush"),
            CornerRadius = new CornerRadius(1),
            Opacity = 0,
            IsHitTestVisible = false,
        };
        Panel.SetZIndex(_insertLine, 999);
        ReorderOverlay.Children.Add(_insertLine);
    }

    private void UpdateInsertIndicator(Point mousePos)
    {
        if (_dragElement == null) return;

        var wp = GetWrapPanel();
        if (wp == null || wp.Children.Count <= 1) { HideInsertIndicator(); return; }

        // Ensure insert line exists
        if (_insertLine == null) CreateInsertLine();
        if (_insertLine == null) return;

        _insertLine.Height = _dragElement.ActualHeight;
        _dragTargetIndex = -1;

        FrameworkElement? bestChild = null;

        foreach (var child in wp.Children)
        {
            if (child is not FrameworkElement fe || fe.Visibility != Visibility.Visible) continue;
            if (fe.DataContext == _dragItem) continue;

            try
            {
                var bounds = fe.TransformToVisual(ReorderOverlay).TransformBounds(
                    new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));

                // Check if mouse is on the same row as this child
                if (mousePos.Y >= bounds.Top - 4 && mousePos.Y <= bounds.Bottom + 4)
                {
                    if (mousePos.X < bounds.Left + bounds.Width / 2)
                    {
                        // Insert before this child
                        _dragTargetIndex = _vm.FilteredItems.IndexOf((AppItem)fe.DataContext);
                        Canvas.SetLeft(_insertLine, bounds.Left - 1);
                        Canvas.SetTop(_insertLine, bounds.Top);
                        bestChild = fe;
                        break;
                    }
                    else
                    {
                        // Candidate: insert after this child (may be overridden by next child)
                        var idx = _vm.FilteredItems.IndexOf((AppItem)fe.DataContext);
                        _dragTargetIndex = idx + 1;
                        Canvas.SetLeft(_insertLine, bounds.Right + 1);
                        Canvas.SetTop(_insertLine, bounds.Top);
                        bestChild = fe;
                    }
                }
            }
            catch { }
        }

        if (bestChild == null)
        {
            HideInsertIndicator();
            return;
        }

        // Fade in
        if (_insertLine.Opacity < 1)
        {
            var fade = new System.Windows.Media.Animation.DoubleAnimation(
                1, TimeSpan.FromMilliseconds(100));
            _insertLine.BeginAnimation(UIElement.OpacityProperty, fade);
        }
    }

    private void HideInsertIndicator()
    {
        if (_insertLine != null)
        {
            ReorderOverlay.Children.Remove(_insertLine);
            _insertLine = null;
        }
        _dragTargetIndex = -1;
    }

    #endregion

    #region Target highlight

    private void UpdateTargetHighlight(Point mousePos)
    {
        var wp = GetWrapPanel();
        if (wp == null) { HideHighlight(); return; }

        foreach (var child in wp.Children)
        {
            if (child is not FrameworkElement fe || fe.Visibility != Visibility.Visible) continue;
            if (fe.DataContext is not AppItem item || item == _dragItem) continue;

            try
            {
                var bounds = fe.TransformToVisual(ReorderOverlay).TransformBounds(
                    new Rect(0, 0, fe.ActualWidth, fe.ActualHeight));

                if (bounds.Contains(mousePos))
                {
                    // Mouse is directly over this item — highlight for swap
                    _hoverTargetItem = item;

                    if (_highlightRect == null)
                    {
                        var accent = (Color)FindResource("AccentColor");
                        _highlightRect = new Border
                        {
                            Background = new SolidColorBrush(Color.FromArgb(0x33, accent.R, accent.G, accent.B)),
                            CornerRadius = new CornerRadius(6),
                            IsHitTestVisible = false,
                        };
                        Panel.SetZIndex(_highlightRect, 998);
                        ReorderOverlay.Children.Add(_highlightRect);
                    }

                    _highlightRect.Width = fe.ActualWidth;
                    _highlightRect.Height = fe.ActualHeight;
                    _highlightRect.Visibility = Visibility.Visible;
                    Canvas.SetLeft(_highlightRect, bounds.Left);
                    Canvas.SetTop(_highlightRect, bounds.Top);
                    return;
                }
            }
            catch { }
        }

        _hoverTargetItem = null;
        HideHighlight();
    }

    private void HideHighlight()
    {
        if (_highlightRect != null)
            _highlightRect.Visibility = Visibility.Collapsed;
        _hoverTargetItem = null;
    }

    #endregion

    #region Helpers

    private Panel? GetWrapPanel()
    {
        ItemsPresenter? presenter = null;
        FindChildOfType(ItemsGrid, ref presenter);
        if (presenter != null && VisualTreeHelper.GetChildrenCount(presenter) > 0)
            return VisualTreeHelper.GetChild(presenter, 0) as Panel;
        return null;
    }

    private static void FindChildOfType<T>(DependencyObject parent, ref T? result) where T : DependencyObject
    {
        if (result != null) return;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T t) { result = t; return; }
            FindChildOfType(child, ref result);
        }
    }

    #endregion

    #endregion

    #region Panel animations

    private void BottomBarToggle_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        _vm.BottomBarExpanded = !_vm.BottomBarExpanded;
        AnimateBottomBar(_vm.BottomBarExpanded);
    }

    private void AnimateBottomBar(bool expanded)
    {
        if (expanded)
        {
            BottomBarCollapsed.Visibility = Visibility.Collapsed;
            BottomBarExpanded.Visibility = Visibility.Visible;
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0, 1,
                TimeSpan.FromMilliseconds(200))
            { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            BottomBarScale.BeginAnimation(
                System.Windows.Media.ScaleTransform.ScaleYProperty, anim);
        }
        else
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation(1, 0,
                TimeSpan.FromMilliseconds(200))
            { EasingFunction = new System.Windows.Media.Animation.QuadraticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
            anim.Completed += (_, _) =>
            {
                BottomBarExpanded.Visibility = Visibility.Collapsed;
                BottomBarCollapsed.Visibility = Visibility.Visible;
            };
            BottomBarScale.BeginAnimation(
                System.Windows.Media.ScaleTransform.ScaleYProperty, anim);
        }
    }

    private void ApplyPanelStates()
    {
        // Bottom bar
        var bExpanded = _vm.BottomBarExpanded;
        if (bExpanded)
        {
            BottomBarCollapsed.Visibility = Visibility.Collapsed;
            BottomBarExpanded.Visibility = Visibility.Visible;
            BottomBarScale.ScaleY = 1;
        }
        else
        {
            BottomBarExpanded.Visibility = Visibility.Collapsed;
            BottomBarCollapsed.Visibility = Visibility.Visible;
            BottomBarScale.ScaleY = 0;
        }
    }

    #endregion

    #region Search

    private bool _searchExpanded;
    private DispatcherTimer? _searchDebounceTimer;

    private void SearchIconBtn_Click(object sender, RoutedEventArgs e)
    {
        ExpandSearch();
    }

    private void ExpandSearch()
    {
        if (_searchExpanded) return;
        _searchExpanded = true;

        SearchIconBtn.Visibility = Visibility.Collapsed;
        SearchInputWrapper.Visibility = Visibility.Visible;

        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    private void CollapseSearch()
    {
        if (!_searchExpanded) return;
        _searchExpanded = false;

        _searchDebounceTimer?.Stop();
        SearchBox.Text = "";

        SearchInputWrapper.Visibility = Visibility.Collapsed;
        SearchIconBtn.Visibility = Visibility.Visible;
    }

    private void CollapseSearch_Click(object sender, RoutedEventArgs e)
    {
        CollapseSearch();
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        // Debounce: wait 300ms after last keystroke before filtering
        _searchDebounceTimer?.Stop();
        _searchDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _searchDebounceTimer.Tick += (_, _) =>
        {
            try
            {
                _searchDebounceTimer?.Stop();
                if (!_searchExpanded) return;
                _vm.SearchText = SearchBox.Text;
                UpdateEmptyState();
            }
            catch { }
        };
        _searchDebounceTimer.Start();
    }

    private void SearchBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape)
        {
            CollapseSearch();
            e.Handled = true;
        }
    }

    private void SearchBox_LostFocus(object sender, RoutedEventArgs e)
    {
        // Auto-collapse if empty and search is still expanded
        if (_searchExpanded && string.IsNullOrEmpty(SearchBox.Text))
            CollapseSearch();
    }

    #endregion

    #region Item context menu handlers

    private void CtxEditItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is AppItem item)
            _vm.EditItem(item);
    }

    private void CtxRunAsAdmin_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is AppItem item)
            _vm.RunAsAdminCmd.Execute(item);
    }

    private void CtxOpenLocation_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is AppItem item)
            _vm.OpenLocationCmd.Execute(item);
    }

    private void CtxDeleteItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is AppItem item)
        {
            _vm.DeleteItemCmd.Execute(item);
            UpdateEmptyState();
        }
    }

    private void BrowseAddItem_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedCategory == null)
        {
            MessageBox.Show("请先在左侧选择一个分类。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!_vm.SelectedCategory.CanModify)
        {
            MessageBox.Show(_vm.SelectedCategory.IsLocked
                    ? "该分类已锁定，无法添加软件。"
                    : "该分类已加密，请先解锁再添加软件。",
                "无法添加", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _isDialogOpen = true;

        try
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择程序",
                Filter = "可执行文件|*.exe;*.lnk;*.bat;*.cmd|所有文件|*.*",
                Multiselect = true
            };
            if (dlg.ShowDialog() == true)
            {
                foreach (var file in dlg.FileNames)
                    _vm.AddFromFilePath(file);
                UpdateEmptyState();
            }
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    #endregion

    #region Category operations

    private void AddCategoryBtn_Click(object sender, RoutedEventArgs e)
    {
        _isDialogOpen = true;
        try
        {
            var result = InputDialog.ShowWithIcon("新建分类", "请输入分类名称：", "新分类");
            if (result != null && !string.IsNullOrWhiteSpace(result.Value.name))
                _vm.CreateCategory(result.Value.name, result.Value.icon);
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
        UpdateEmptyState();
    }

    private void CtxAddCategory_Click(object sender, RoutedEventArgs e)
    {
        _isDialogOpen = true;
        try
        {
            var result = InputDialog.ShowWithIcon("新建分类", "请输入分类名称：", "新分类");
            if (result != null && !string.IsNullOrWhiteSpace(result.Value.name))
                _vm.CreateCategory(result.Value.name, result.Value.icon);
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
        UpdateEmptyState();
    }

    private void CtxRenameCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || mi.Tag is not Category cat) return;
        if (!cat.CanModify) return; // 隐私分类未解锁/锁死时兜底拒绝

        _isDialogOpen = true;
        try
        {
            var name = InputDialog.Show("重命名分类", "请输入新名称：", cat.Name);
            if (!string.IsNullOrWhiteSpace(name) && name != cat.Name)
                _vm.RenameCategory(cat, name);
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    private void CtxChangeIcon_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || mi.Tag is not Category cat) return;
        if (!cat.CanModify) return; // 隐私分类未解锁/锁死时兜底拒绝

        _isDialogOpen = true;
        try
        {
            var result = IconPickerDialog.Show(cat.Icon, cat.CustomIcon);
            if (result != null)
            {
                cat.Icon = result.Value.emoji;
                cat.CustomIcon = result.Value.customPath ?? "";
                MainViewModel.LoadCategoryCustomIcon(cat);
                _cfg.SaveImmediate(_cfg.Current);
            }
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    private void CtxDeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi && mi.Tag is Category cat)
        {
            _vm.DeleteCategoryCmd.Execute(cat);
            UpdateEmptyState();
        }
    }

    /// <summary>新建分类右侧的 ▲/▼ 箭头：展开/收起收纳的隐私分类入口。</summary>
    private void PrivacyToggleBtn_Click(object sender, RoutedEventArgs e)
    {
        bool expand = PrivacyEntryBtn.Visibility != Visibility.Visible;
        PrivacyEntryBtn.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
        PrivacyToggleBtn.Content = expand ? "▼" : "▲";
        PrivacyToggleBtn.ToolTip = expand ? "收起隐私分类入口" : "展开隐私分类入口";
    }

    /// <summary>
    /// 左侧"🔒 隐私分类"入口状态机：
    /// 无隐私分类 → 创建对话框；已锁死 → 提示只能删除重建；
    /// 未解锁 → 输密码解锁后选中；已解锁 → 直接选中。
    /// </summary>
    private void PrivacyEntryBtn_Click(object sender, RoutedEventArgs e)
    {
        _isDialogOpen = true;
        try
        {
            var privacyCat = _vm.PrivacyCategory;

            // 尚无隐私分类 → 创建
            if (privacyCat == null)
            {
                var result = PrivacyCreateDialog.Show();
                if (result != null
                    && !_vm.CreatePrivacyCategory(result.Value.name, result.Value.icon, result.Value.password))
                {
                    MessageBox.Show("创建失败：名称或密码无效。", "创建隐私分类",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            if (privacyCat.IsLocked)
            {
                MessageBox.Show("该分类已锁定，只能右键删除后重新创建。", "已锁定",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!privacyCat.IsUnlocked)
            {
                if (PasswordUnlockDialog.Show(privacyCat))
                {
                    _vm.RefreshItems();
                    _vm.SelectedCategory = privacyCat;
                }
                return;
            }

            _vm.SelectedCategory = privacyCat;
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    /// <summary>空态解锁按钮：仅隐私分类锁定态显示。</summary>
    private void UnlockPrivacyBtn_Click(object sender, RoutedEventArgs e)
    {
        var sel = _vm.SelectedCategory;
        if (sel == null || !sel.IsPrivacyCategory || sel.IsLocked) return;

        _isDialogOpen = true;
        try
        {
            if (PasswordUnlockDialog.Show(sel))
                _vm.RefreshItems(); // 选中已是该分类，直接刷新显示内容
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    /// <summary>右键菜单"修改密码"：仅隐私分类显示，未解锁/锁死时禁用。</summary>
    private void CtxChangePassword_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem mi || mi.Tag is not Category cat) return;
        if (!cat.IsPrivacyCategory || !cat.CanModify) return;

        _isDialogOpen = true;
        try
        {
            if (ChangePasswordDialog.Show(cat))
                MessageBox.Show("密码修改成功。", "修改密码",
                    MessageBoxButton.OK, MessageBoxImage.Information);
        }
        finally
        {
            _isDialogOpen = false;
            Activate();
            Focus();
        }
    }

    private void CatItem_RightClick(object sender, MouseButtonEventArgs e)
    {
        // Select the category on right-click
        if (sender is FrameworkElement fe && fe.DataContext is Category cat)
            _vm.SelectedCategory = cat;
    }

    /// <summary>
    /// 右键菜单打开前按分类状态设置菜单项：
    /// 隐私分类显示"修改密码"；未解锁/锁死时禁用重命名/更改图标/修改密码，
    /// 删除始终可用（锁死后唯一出路是删除重建）。
    /// </summary>
    private void CatMenu_Opening(object sender, ContextMenuEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not Category cat) return;
        if (fe.ContextMenu == null) return;

        var canModify = cat.CanModify;
        foreach (var obj in fe.ContextMenu.Items)
        {
            if (obj is not MenuItem mi) continue;
            var header = mi.Header?.ToString();
            if (header is "重命名" or "更改图标" or "修改密码")
                mi.IsEnabled = canModify;
            if (header == "修改密码")
                mi.Visibility = cat.IsPrivacyCategory ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    #endregion

    #region Drag & Drop

    private bool CanDropHere => _vm.SelectedCategory != null && _vm.SelectedCategory.CanModify;

    private void ItemsPanel_DragEnter(object sender, DragEventArgs e)
    {
        _isDragging = true;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && CanDropHere)
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void ItemsPanel_DragOver(object sender, DragEventArgs e)
    {
        _isDragging = true;
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && CanDropHere)
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void ItemsPanel_DragLeave(object sender, DragEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _isDragging = false;
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void ItemsPanel_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        _isDragging = false;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (!CanDropHere) return; // 隐私分类未解锁/锁死时拒绝文件拖入
        var files = (string[])e.Data.GetData(DataFormats.FileDrop);
        foreach (var f in files)
            _vm.AddFromFilePath(f);
        UpdateEmptyState();
    }

    private void BottomDrop_DragEnter(object sender, DragEventArgs e)
    {
        _isDragging = true;
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void BottomDrop_DragOver(object sender, DragEventArgs e)
    {
        _isDragging = true;
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
            e.Effects = DragDropEffects.Copy;
        else
            e.Effects = DragDropEffects.None;
        e.Handled = true;
    }

    private void BottomDrop_DragLeave(object sender, DragEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            _isDragging = false;
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    #endregion

    #region Settings

    private void SettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        OpenSettings();
    }

    public void OpenSettings()
    {
        if (_settingsWindow != null && _settingsWindow.IsVisible)
        {
            _settingsWindow.Activate();
            return;
        }

        _suppressDeactivated = true;
        _settingsWindow = new SettingsWindow { Owner = this };
        _settingsWindow.Closed += (_, _) =>
        {
            _settingsWindow = null;
            if (_isShuttingDown) return;
            _suppressDeactivated = false;
            _config = _cfg.Load();
            SetOpacity(_config.Settings.Opacity);
            _vm.Load();
            _vm.RefreshIcons();
            UpdateEmptyState();
        };
        _settingsWindow.Show();
    }

    #endregion

    #region Window controls

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isShuttingDown) return;
        ShowInTaskbar = false;
        Hide();
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isShuttingDown) return;
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    private void Window_StateChanged(object sender, EventArgs e)
    {
        var btn = MaximizeButton;
        if (btn == null) return;
        if (WindowState == WindowState.Maximized)
        {
            btn.Content = "";
            btn.ToolTip = "还原";
        }
        else
        {
            btn.Content = "";
            btn.ToolTip = "最大化";
        }
    }

    private void DoExit()
    {
        System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [DoExit] saving config\n");
        // Save configuration synchronously before force-exiting.
        // We bypass WPF's Close/Shutdown machinery entirely because
        // layered windows (AllowsTransparency=True) trigger visibility
        // errors during WPF's async teardown that cannot be guarded against.
        try
        {
            var config = _cfg.Current;
            config.WindowPosition.X = Left;
            config.WindowPosition.Y = Top;
            config.WindowPosition.Width = Width;
            config.WindowPosition.Height = Height;
            _cfg.SaveImmediate(config);
        }
        catch { }
        Environment.Exit(0);
        // Fallback: force-kill self if Environment.Exit didn't work
        System.Diagnostics.Process.GetCurrentProcess().Kill();
    }

    /// <summary>Unconditionally exits the application. Called from tray menu.</summary>
    public void ShutdownApp()
    {
        _isShuttingDown = true;
        DoExit();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isShuttingDown) return;
        _isShuttingDown = true;
        System.IO.File.AppendAllText(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InPro", "debug.log"),
            $"{DateTime.Now:HH:mm:ss.fff} [CloseButton] calling DoExit\n");
        DoExit();
    }

    #endregion
}
