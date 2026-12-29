using System.Windows;
using AntigravityQuota.Core.Models;
using AntigravityQuota.Core.Services;
using Win32OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace AntigravityQuota.Widget;

public partial class SettingsWindow : Window
{
    public WidgetSettings UpdatedSettings { get; private set; }
    public bool StartWithWindows { get; private set; }

    public SettingsWindow(WidgetSettings current, bool startWithWindows)
    {
        InitializeComponent();

        UpdatedSettings = new WidgetSettings
        {
            RefreshIntervalSeconds = current.RefreshIntervalSeconds,
            AlwaysOnTop = current.AlwaysOnTop,
            LockPosition = current.LockPosition,
            DockToTaskbarRight = current.DockToTaskbarRight,
            WindowLeft = current.WindowLeft,
            WindowTop = current.WindowTop,
            Opacity = current.Opacity,
            ThemeMode = current.ThemeMode,
            CustomAgyPath = current.CustomAgyPath,
            FetchAiCredits = current.FetchAiCredits,
            DemoMode = current.DemoMode,
            LowQuotaAlertThresholdPercent = current.LowQuotaAlertThresholdPercent,
            EnableLowQuotaAlerts = current.EnableLowQuotaAlerts,
            EmphasizeUsedPercent = current.EmphasizeUsedPercent
        };
        StartWithWindows = startWithWindows;

        SelectComboByTag(RefreshIntervalCombo, current.ClampedRefreshSeconds.ToString(), fallbackIndex: 2);
        SelectComboByTag(ThemeCombo, current.ThemeMode, fallbackIndex: 0);
        SelectComboByTag(AlertThresholdCombo, current.LowQuotaAlertThresholdPercent.ToString(), fallbackIndex: 1);

        OpacitySlider.Value = current.ClampedOpacity;
        UpdateOpacityLabel(current.ClampedOpacity);

        LowQuotaAlertCheck.IsChecked = current.EnableLowQuotaAlerts;
        EmphasizeUsedCheck.IsChecked = current.EmphasizeUsedPercent;
        AlwaysOnTopCheck.IsChecked = current.AlwaysOnTop;
        DockRightCheck.IsChecked = current.DockToTaskbarRight;
        LockPositionCheck.IsChecked = current.LockPosition;
        FetchCreditsCheck.IsChecked = current.FetchAiCredits;
        StartWithWindowsCheck.IsChecked = startWithWindows;
        DemoModeCheck.IsChecked = current.DemoMode;
        CustomAgyPathBox.Text = current.CustomAgyPath ?? string.Empty;

        UpdateDetectedAgyStatus();
    }

    private void UpdateDetectedAgyStatus()
    {
        var path = AgyCliRunner.FindAgyExecutable(CustomAgyPathBox.Text);
        DetectedAgyText.Text = path is not null
            ? $"Đã tìm thấy agy: {path}"
            : "Chưa tìm thấy agy.exe trên máy. Bạn cần cài Antigravity CLI hoặc bật chế độ Demo.";
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateOpacityLabel(e.NewValue);
    }

    private void UpdateOpacityLabel(double value)
    {
        if (OpacityLabel is not null)
        {
            OpacityLabel.Text = $"Độ đậm thanh mini: {Math.Round(value * 100):0}%";
        }
    }

    private void BrowseAgy_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Win32OpenFileDialog
        {
            Title = "Chọn file thực thi Antigravity CLI (agy.exe)",
            Filter = "Executable (*.exe;*.cmd;*.bat)|*.exe;*.cmd;*.bat|All files (*.*)|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            CustomAgyPathBox.Text = dialog.FileName;
            UpdateDetectedAgyStatus();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (RefreshIntervalCombo.SelectedValue is string secText && int.TryParse(secText, out int secs))
        {
            UpdatedSettings.RefreshIntervalSeconds = secs;
        }

        if (ThemeCombo.SelectedValue is string theme)
        {
            UpdatedSettings.ThemeMode = theme;
        }

        if (AlertThresholdCombo.SelectedValue is string thresholdText && int.TryParse(thresholdText, out int threshold))
        {
            UpdatedSettings.LowQuotaAlertThresholdPercent = threshold;
        }

        UpdatedSettings.Opacity = OpacitySlider.Value;
        UpdatedSettings.EnableLowQuotaAlerts = LowQuotaAlertCheck.IsChecked == true;
        UpdatedSettings.EmphasizeUsedPercent = EmphasizeUsedCheck.IsChecked == true;
        UpdatedSettings.AlwaysOnTop = AlwaysOnTopCheck.IsChecked == true;
        UpdatedSettings.DockToTaskbarRight = DockRightCheck.IsChecked == true;
        UpdatedSettings.LockPosition = LockPositionCheck.IsChecked == true;
        UpdatedSettings.FetchAiCredits = FetchCreditsCheck.IsChecked == true;
        UpdatedSettings.DemoMode = DemoModeCheck.IsChecked == true;
        UpdatedSettings.CustomAgyPath = string.IsNullOrWhiteSpace(CustomAgyPathBox.Text)
            ? null
            : CustomAgyPathBox.Text.Trim();

        StartWithWindows = StartWithWindowsCheck.IsChecked == true;

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static void SelectComboByTag(System.Windows.Controls.ComboBox combo, string tag, int fallbackIndex)
    {
        foreach (var item in combo.Items)
        {
            if (item is System.Windows.Controls.ComboBoxItem cbi &&
                string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }

        if (combo.Items.Count > fallbackIndex)
        {
            combo.SelectedIndex = fallbackIndex;
        }
    }
}
