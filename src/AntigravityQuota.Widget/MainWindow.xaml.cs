using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AntigravityQuota.Core.Models;
using AntigravityQuota.Core.Services;
using AntigravityQuota.Widget.Helpers;
using Microsoft.Win32;
using WpfApp = System.Windows.Application;
using WpfMouseEventArgs = System.Windows.Input.MouseEventArgs;
using WpfPoint = System.Windows.Point;

namespace AntigravityQuota.Widget;

public partial class MainWindow : Window
{
    private const double MiniBarWidth = 78.0;

    private readonly SettingsStore _settingsStore = new();
    private readonly AgyCliRunner _cliRunner = new();
    private readonly DispatcherTimer _refreshTimer = new();
    private readonly DetailPopupWindow _detailPopup = new();
    private readonly HashSet<string> _alertedResetKeys = new();

    private WidgetSettings _settings;
    private QuotaSnapshot? _currentSnapshot;
    private TrayIconManager? _trayManager;
    private CancellationTokenSource? _fetchCts;
    private bool _isRefreshing;
    private bool _isMouseDown;
    private bool _didDrag;
    private WpfPoint _dragStartScreen;
    private double _dragStartLeft;
    private double _dragStartTop;

    public MainWindow()
    {
        InitializeComponent();

        _settings = _settingsStore.Load();

        SourceInitialized += (_, _) =>
        {
            Win32Interop.ConfigureWidgetWindow(this);
            RestoreOrDockPosition();
        };

        Loaded += MainWindow_Loaded;
        Closed += MainWindow_Closed;
        SystemEvents.DisplaySettingsChanged += SystemEvents_DisplaySettingsChanged;

        _detailPopup.RefreshRequested += () => _ = RefreshQuotaAsync();
        _detailPopup.SettingsRequested += OpenSettingsDialog;
        _detailPopup.DemoModeRequested += EnableDemoModeAndRefresh;

        _refreshTimer.Tick += async (_, _) => await RefreshQuotaAsync();
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        InitializeTrayIcon();
        ApplySettingsToUi();
        RestoreOrDockPosition();
        ConfigureTimer();

        await RefreshQuotaAsync();
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= SystemEvents_DisplaySettingsChanged;
        _refreshTimer.Stop();
        _fetchCts?.Cancel();
        _fetchCts?.Dispose();
        _trayManager?.Dispose();
        _detailPopup.Close();
    }

    private void SystemEvents_DisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.Invoke(() =>
        {
            if (_settings.DockToTaskbarRight)
            {
                DockToTaskbarRight();
            }
            else
            {
                ClampWindowIntoWorkArea();
            }
        });
    }

    private void InitializeTrayIcon()
    {
        _trayManager = new TrayIconManager(
            onToggleWidget: ToggleWidgetVisibility,
            onOpenDetails: ToggleDetailPopup,
            onRefresh: () => _ = RefreshQuotaAsync(),
            onDockRight: DockToTaskbarRight,
            onOpenSettings: OpenSettingsDialog,
            onExit: ExitApplication);
    }

    private void ConfigureTimer()
    {
        _refreshTimer.Stop();
        _refreshTimer.Interval = TimeSpan.FromSeconds(_settings.ClampedRefreshSeconds);
        _refreshTimer.Start();
    }

    private void ApplySettingsToUi()
    {
        var theme = ThemePalette.FromMode(_settings.ThemeMode);

        Topmost = _settings.AlwaysOnTop;
        Opacity = _settings.ClampedOpacity;

        PillBorder.Background = theme.SurfaceBg;
        PillBorder.BorderBrush = theme.BorderBrush;
        BrandLabel.Foreground = theme.AccentBrush;
        CompactStatusText.Foreground = theme.SecondaryText;

        Bucket1Label.Foreground = theme.SecondaryText;
        Bucket2Label.Foreground = theme.SecondaryText;
        Bucket1Track.Background = theme.TrackBg;
        Bucket2Track.Background = theme.TrackBg;
        BucketDivider.Background = theme.DividerBrush;

        MiniRefreshIcon.Foreground = theme.SecondaryText;
        ExpandIcon.Foreground = theme.SecondaryText;

        // Sync context menu check states
        MenuEmphasizeUsed.IsChecked = _settings.EmphasizeUsedPercent;
        MenuAlwaysOnTop.IsChecked = _settings.AlwaysOnTop;
        MenuLockPosition.IsChecked = _settings.LockPosition;
        MenuDemoMode.IsChecked = _settings.DemoMode;
        MenuStartWithWindows.IsChecked = StartupManager.IsEnabled();

        RenderSnapshot();
    }

    private async Task RefreshQuotaAsync()
    {
        if (_isRefreshing)
        {
            return;
        }

        _isRefreshing = true;
        _fetchCts?.Cancel();
        _fetchCts?.Dispose();
        _fetchCts = new CancellationTokenSource();
        var token = _fetchCts.Token;

        UpdateLoadingUi(isLoading: true);

        try
        {
            QuotaSnapshot snapshot;
            if (_settings.DemoMode)
            {
                snapshot = AgyQuotaParser.CreateDemoSnapshot(DateTimeOffset.UtcNow);
            }
            else
            {
                snapshot = await _cliRunner.FetchQuotaAsync(
                    customAgyPath: _settings.CustomAgyPath,
                    fetchCredits: _settings.FetchAiCredits,
                    timeout: TimeSpan.FromSeconds(25),
                    ct: token);
            }

            if (token.IsCancellationRequested)
            {
                return;
            }

            _currentSnapshot = snapshot;
            RenderSnapshot();
            CheckLowQuotaAlerts(snapshot);
        }
        finally
        {
            _isRefreshing = false;
            UpdateLoadingUi(isLoading: false);
        }
    }

    private void UpdateLoadingUi(bool isLoading)
    {
        BrandLabel.Text = _settings.DemoMode ? "DEMO" : "AGY";

        if (_currentSnapshot is null && isLoading)
        {
            CompactStatusText.Text = "Đang tải...";
            CompactStatusText.Visibility = Visibility.Visible;
            Bucket1Panel.Visibility = Visibility.Collapsed;
            BucketDivider.Visibility = Visibility.Collapsed;
            Bucket2Panel.Visibility = Visibility.Collapsed;
        }

        if (_detailPopup.IsVisible)
        {
            _detailPopup.UpdateView(_currentSnapshot, _settings, isLoading);
        }
    }

    private void RenderSnapshot()
    {
        var theme = ThemePalette.FromMode(_settings.ThemeMode);
        BrandLabel.Text = _settings.DemoMode ? "DEMO" : "AGY";

        if (_currentSnapshot is null)
        {
            StatusDot.Fill = theme.UnknownBrush;
            ToolTip = "Đang kết nối Antigravity CLI...";
            _trayManager?.UpdateState(null, _settings);
            return;
        }

        if (!_currentSnapshot.IsSuccess)
        {
            StatusDot.Fill = theme.CriticalBrush;
            CompactStatusText.Text = "Chưa kết nối agy";
            CompactStatusText.Visibility = Visibility.Visible;
            Bucket1Panel.Visibility = Visibility.Collapsed;
            BucketDivider.Visibility = Visibility.Collapsed;
            Bucket2Panel.Visibility = Visibility.Collapsed;
            ToolTip = $"{_currentSnapshot.ErrorMessage}\nClick để xem hướng dẫn hoặc bật chế độ Demo.";

            _trayManager?.UpdateState(_currentSnapshot, _settings);
            if (_detailPopup.IsVisible)
            {
                _detailPopup.UpdateView(_currentSnapshot, _settings, _isRefreshing);
            }

            EnsureDockedWidth();
            return;
        }

        CompactStatusText.Visibility = Visibility.Collapsed;
        StatusDot.Fill = theme.GetSeverityBrush(_currentSnapshot.OverallSeverity);

        var primary = _currentSnapshot.PrimaryShortWindow;
        var secondary = _currentSnapshot.PrimaryWeeklyWindow;

        if (primary is not null && primary.RemainingPercent.HasValue)
        {
            Bucket1Panel.Visibility = Visibility.Visible;
            RenderMiniBucket(primary, Bucket1Label, Bucket1Value, Bucket1Fill, theme);
        }
        else
        {
            Bucket1Panel.Visibility = Visibility.Collapsed;
        }

        if (secondary is not null && secondary.RemainingPercent.HasValue)
        {
            Bucket2Panel.Visibility = Visibility.Visible;
            BucketDivider.Visibility = Bucket1Panel.Visibility == Visibility.Visible
                ? Visibility.Visible
                : Visibility.Collapsed;
            RenderMiniBucket(secondary, Bucket2Label, Bucket2Value, Bucket2Fill, theme);
        }
        else
        {
            Bucket2Panel.Visibility = Visibility.Collapsed;
            BucketDivider.Visibility = Visibility.Collapsed;
        }

        ToolTip = BuildTooltip(_currentSnapshot);
        _trayManager?.UpdateState(_currentSnapshot, _settings);

        if (_detailPopup.IsVisible)
        {
            _detailPopup.UpdateView(_currentSnapshot, _settings, _isRefreshing);
            _detailPopup.PositionAboveWidget(this);
        }

        EnsureDockedWidth();
    }

    private void RenderMiniBucket(
        QuotaBucket bucket,
        System.Windows.Controls.TextBlock labelBlock,
        System.Windows.Controls.TextBlock valueBlock,
        System.Windows.Controls.Border fillBar,
        ThemePalette theme)
    {
        double remaining = bucket.RemainingPercent ?? 0;
        double used = bucket.UsedPercent ?? (100 - remaining);

        string shortWindow = bucket.WindowKey.Equals("5h", StringComparison.OrdinalIgnoreCase)
            ? "5h"
            : bucket.WindowKey.Equals("weekly", StringComparison.OrdinalIgnoreCase)
                ? "Tuần"
                : bucket.WindowLabel;

        labelBlock.Text = _settings.EmphasizeUsedPercent ? $"{shortWindow} dùng" : shortWindow;
        valueBlock.Text = _settings.EmphasizeUsedPercent
            ? QuotaFormatter.FormatPercent(used)
            : QuotaFormatter.FormatPercent(remaining);

        var severityBrush = theme.GetSeverityBrush(bucket.Severity);
        valueBlock.Foreground = severityBrush;
        fillBar.Background = severityBrush;

        double ratio = _settings.EmphasizeUsedPercent ? used / 100.0 : remaining / 100.0;
        fillBar.Width = Math.Clamp(ratio, 0.0, 1.0) * MiniBarWidth;
    }

    private string BuildTooltip(QuotaSnapshot snapshot)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var sb = new StringBuilder();
        sb.AppendLine(snapshot.IsDemoData ? "Antigravity Quota (Chế độ Demo)" : "Antigravity Quota");

        foreach (var bucket in snapshot.Buckets)
        {
            if (bucket.RemainingPercent.HasValue)
            {
                var countdown = QuotaFormatter.FormatCompactCountdown(bucket.ResetTimeUtc, nowUtc);
                var resetSuffix = string.IsNullOrEmpty(countdown) ? "" : $" ({countdown})";
                sb.AppendLine($"• {bucket.ShortGroupLabel} {bucket.WindowLabel}: Đã dùng {QuotaFormatter.FormatPercent(bucket.UsedPercent)} | Còn {QuotaFormatter.FormatPercent(bucket.RemainingPercent)}{resetSuffix}");
            }
        }

        if (snapshot.RemainingCredits.HasValue)
        {
            sb.AppendLine($"• AI Credits: {QuotaFormatter.FormatCredits(snapshot.RemainingCredits)}");
        }

        sb.Append("Click để mở chi tiết · Kéo để di chuyển · Chuột phải để cài đặt");
        return sb.ToString();
    }

    private void CheckLowQuotaAlerts(QuotaSnapshot snapshot)
    {
        if (!snapshot.IsSuccess || snapshot.IsDemoData || !_settings.EnableLowQuotaAlerts)
        {
            return;
        }

        int threshold = Math.Clamp(_settings.LowQuotaAlertThresholdPercent, 1, 90);
        foreach (var bucket in snapshot.Buckets)
        {
            if (!bucket.RemainingPercent.HasValue || bucket.RemainingPercent.Value > threshold)
            {
                continue;
            }

            var resetKey = $"{bucket.Id}:{bucket.ResetTimeUtc?.ToUnixTimeSeconds() ?? 0}";
            if (_alertedResetKeys.Add(resetKey))
            {
                var countdown = QuotaFormatter.FormatCountdown(bucket.ResetTimeUtc, DateTimeOffset.UtcNow);
                _trayManager?.ShowBalloon(
                    "Antigravity Quota sắp hết",
                    $"{bucket.ShortGroupLabel} ({bucket.WindowLabel}) chỉ còn {QuotaFormatter.FormatPercent(bucket.RemainingPercent)}. {countdown}.");
            }
        }
    }

    private void RestoreOrDockPosition()
    {
        UpdateLayout();
        if (_settings.DockToTaskbarRight || !_settings.WindowLeft.HasValue || !_settings.WindowTop.HasValue)
        {
            DockToTaskbarRight();
        }
        else
        {
            Left = _settings.WindowLeft.Value;
            Top = _settings.WindowTop.Value;
            ClampWindowIntoWorkArea();
        }
    }

    private void EnsureDockedWidth()
    {
        if (!_settings.DockToTaskbarRight)
        {
            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, DockToTaskbarRight);
    }

    private void DockToTaskbarRight()
    {
        UpdateLayout();
        var workArea = SystemParameters.WorkArea;
        double width = ActualWidth > 0 ? ActualWidth : 265;
        double height = ActualHeight > 0 ? ActualHeight : Height;

        Left = Math.Max(workArea.Left + 6, workArea.Right - width - 10);
        Top = Math.Max(workArea.Top + 6, workArea.Bottom - height - 6);

        _settings.DockToTaskbarRight = true;
        _settings.WindowLeft = Left;
        _settings.WindowTop = Top;
        _settingsStore.Save(_settings);
    }

    private void ClampWindowIntoWorkArea()
    {
        var workArea = SystemParameters.WorkArea;
        double width = ActualWidth > 0 ? ActualWidth : 265;
        double height = ActualHeight > 0 ? ActualHeight : Height;

        Left = Math.Clamp(Left, workArea.Left + 2, Math.Max(workArea.Left + 2, workArea.Right - width - 2));
        Top = Math.Clamp(Top, workArea.Top + 2, Math.Max(workArea.Top + 2, workArea.Bottom - height - 2));
    }

    private void ToggleWidgetVisibility()
    {
        if (IsVisible)
        {
            _detailPopup.Hide();
            Hide();
        }
        else
        {
            Show();
            Activate();
        }
    }

    private void ToggleDetailPopup()
    {
        if (_detailPopup.IsVisible)
        {
            _detailPopup.Hide();
            return;
        }

        // Prevent immediate reopen when click on Expand button caused Deactivated just milliseconds ago
        if ((DateTime.UtcNow - _detailPopup.LastDeactivatedUtc).TotalMilliseconds < 220)
        {
            return;
        }

        if (!IsVisible)
        {
            Show();
        }

        _detailPopup.UpdateView(_currentSnapshot, _settings, _isRefreshing);
        _detailPopup.PositionAboveWidget(this);
        _detailPopup.Show();
        _detailPopup.Activate();
    }

    private void OpenSettingsDialog()
    {
        var dialog = new SettingsWindow(_settings, StartupManager.IsEnabled());
        if (dialog.ShowDialog() == true)
        {
            _settings = dialog.UpdatedSettings;
            _settingsStore.Save(_settings);
            StartupManager.SetEnabled(dialog.StartWithWindows);

            ApplySettingsToUi();
            ConfigureTimer();

            if (_settings.DockToTaskbarRight)
            {
                DockToTaskbarRight();
            }

            _ = RefreshQuotaAsync();
        }
    }

    private void EnableDemoModeAndRefresh()
    {
        _settings.DemoMode = true;
        _settingsStore.Save(_settings);
        ApplySettingsToUi();
        _ = RefreshQuotaAsync();
    }

    private void ExitApplication()
    {
        _trayManager?.Dispose();
        WpfApp.Current.Shutdown();
    }

    // Drag & click handling on the floating pill
    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && IsInsideButton(dep))
        {
            return;
        }

        _isMouseDown = true;
        _didDrag = false;
        _dragStartScreen = PointToScreen(e.GetPosition(this));
        _dragStartLeft = Left;
        _dragStartTop = Top;
        CaptureMouse();
    }

    private void Window_MouseMove(object sender, WpfMouseEventArgs e)
    {
        if (!_isMouseDown || _settings.LockPosition)
        {
            return;
        }

        var currentScreen = PointToScreen(e.GetPosition(this));
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        double dx = (currentScreen.X - _dragStartScreen.X) / dpi.DpiScaleX;
        double dy = (currentScreen.Y - _dragStartScreen.Y) / dpi.DpiScaleY;

        if (!_didDrag && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
        {
            _didDrag = true;
            _detailPopup.Hide();
        }

        if (_didDrag)
        {
            Left = _dragStartLeft + dx;
            Top = _dragStartTop + dy;
            ClampWindowIntoWorkArea();
        }
    }

    private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isMouseDown)
        {
            return;
        }

        _isMouseDown = false;
        ReleaseMouseCapture();

        if (_didDrag)
        {
            _settings.DockToTaskbarRight = false;
            _settings.WindowLeft = Left;
            _settings.WindowTop = Top;
            _settingsStore.Save(_settings);
        }
        else
        {
            ToggleDetailPopup();
        }
    }

    private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && IsInsideButton(dep))
        {
            return;
        }

        DockToTaskbarRight();
    }

    private static bool IsInsideButton(DependencyObject source)
    {
        DependencyObject? current = source;
        while (current is not null)
        {
            if (current is System.Windows.Controls.Primitives.ButtonBase)
            {
                return true;
            }

            current = System.Windows.Media.VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void MiniRefreshButton_Click(object sender, RoutedEventArgs e) => _ = RefreshQuotaAsync();
    private void ExpandButton_Click(object sender, RoutedEventArgs e) => ToggleDetailPopup();
    private void MenuRefresh_Click(object sender, RoutedEventArgs e) => _ = RefreshQuotaAsync();
    private void MenuDetails_Click(object sender, RoutedEventArgs e) => ToggleDetailPopup();
    private void MenuDockRight_Click(object sender, RoutedEventArgs e) => DockToTaskbarRight();
    private void MenuSettings_Click(object sender, RoutedEventArgs e) => OpenSettingsDialog();
    private void MenuHideWidget_Click(object sender, RoutedEventArgs e) => ToggleWidgetVisibility();
    private void MenuExit_Click(object sender, RoutedEventArgs e) => ExitApplication();

    private void MenuEmphasizeUsed_Click(object sender, RoutedEventArgs e)
    {
        _settings.EmphasizeUsedPercent = MenuEmphasizeUsed.IsChecked;
        _settingsStore.Save(_settings);
        RenderSnapshot();
    }

    private void MenuToggleTheme_Click(object sender, RoutedEventArgs e)
    {
        _settings.ThemeMode = string.Equals(_settings.ThemeMode, "Light", StringComparison.OrdinalIgnoreCase)
            ? "Dark"
            : "Light";
        _settingsStore.Save(_settings);
        ApplySettingsToUi();
    }

    private void MenuAlwaysOnTop_Click(object sender, RoutedEventArgs e)
    {
        _settings.AlwaysOnTop = MenuAlwaysOnTop.IsChecked;
        _settingsStore.Save(_settings);
        ApplySettingsToUi();
    }

    private void MenuLockPosition_Click(object sender, RoutedEventArgs e)
    {
        _settings.LockPosition = MenuLockPosition.IsChecked;
        _settingsStore.Save(_settings);
        ApplySettingsToUi();
    }

    private void MenuDemoMode_Click(object sender, RoutedEventArgs e)
    {
        _settings.DemoMode = MenuDemoMode.IsChecked;
        _settingsStore.Save(_settings);
        ApplySettingsToUi();
        _ = RefreshQuotaAsync();
    }

    private void MenuStartWithWindows_Click(object sender, RoutedEventArgs e)
    {
        StartupManager.SetEnabled(MenuStartWithWindows.IsChecked);
    }
}
