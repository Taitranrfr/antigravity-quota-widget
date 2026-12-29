using System.Windows;
using System.Windows.Controls;
using AntigravityQuota.Core.Models;
using AntigravityQuota.Core.Services;
using AntigravityQuota.Widget.Helpers;

namespace AntigravityQuota.Widget;

public partial class DetailPopupWindow : Window
{
    public event Action? RefreshRequested;
    public event Action? SettingsRequested;
    public event Action? DemoModeRequested;

    public DateTime LastDeactivatedUtc { get; private set; } = DateTime.MinValue;

    public DetailPopupWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => Win32Interop.ConfigureWidgetWindow(this);
    }

    public void UpdateView(QuotaSnapshot? snapshot, WidgetSettings settings, bool isRefreshing)
    {
        var theme = ThemePalette.FromMode(settings.ThemeMode);
        ApplyTheme(theme);

        IntervalText.Text = settings.ClampedRefreshSeconds >= 60
            ? $"Tự động: {settings.ClampedRefreshSeconds / 60}p"
            : $"Tự động: {settings.ClampedRefreshSeconds}s";

        if (snapshot is null)
        {
            HeaderStatusDot.Fill = theme.UnknownBrush;
            ModeBadgeText.Text = isRefreshing ? "ĐANG TẢI..." : "CHỜ DỮ LIỆU";
            ErrorCard.Visibility = Visibility.Collapsed;
            CreditsCard.Visibility = Visibility.Collapsed;
            BucketsPanel.Children.Clear();
            BucketsPanel.Children.Add(new TextBlock
            {
                Text = "Đang lấy dữ liệu quota từ Antigravity CLI...",
                Foreground = theme.SecondaryText,
                FontSize = 12,
                Margin = new Thickness(2, 8, 2, 8)
            });
            UpdatedText.Text = "Đang kết nối...";
            return;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var localTime = snapshot.FetchedAtUtc.ToLocalTime().ToString("HH:mm:ss");
        UpdatedText.Text = isRefreshing ? "Đang làm mới..." : $"Cập nhật lúc {localTime}";

        if (snapshot.IsDemoData)
        {
            ModeBadgeText.Text = "DEMO";
            HeaderStatusDot.Fill = theme.AccentBrush;
        }
        else if (snapshot.IsSuccess)
        {
            ModeBadgeText.Text = isRefreshing ? "ĐANG TẢI..." : "TRỰC TUYẾN";
            HeaderStatusDot.Fill = theme.GetSeverityBrush(snapshot.OverallSeverity);
        }
        else
        {
            ModeBadgeText.Text = "LỖI";
            HeaderStatusDot.Fill = theme.CriticalBrush;
        }

        BucketsPanel.Children.Clear();

        if (!snapshot.IsSuccess)
        {
            ErrorCard.Visibility = Visibility.Visible;
            ErrorTitleText.Text = snapshot.ErrorMessage ?? "Không thể lấy thông tin quota.";
            ErrorHintText.Text = snapshot.HintMessage ?? "Kiểm tra lại Antigravity CLI (`agy usage`).";
            CreditsCard.Visibility = Visibility.Collapsed;
            return;
        }

        ErrorCard.Visibility = Visibility.Collapsed;

        foreach (var bucket in snapshot.Buckets)
        {
            BucketsPanel.Children.Add(CreateBucketCard(bucket, theme, nowUtc));
        }

        if (snapshot.RemainingCredits.HasValue)
        {
            CreditsCard.Visibility = Visibility.Visible;
            CreditsValue.Text = QuotaFormatter.FormatCredits(snapshot.RemainingCredits);
        }
        else
        {
            CreditsCard.Visibility = Visibility.Collapsed;
        }
    }

    public void PositionAboveWidget(Window ownerWidget)
    {
        UpdateLayout();
        var workArea = SystemParameters.WorkArea;

        double targetWidth = ActualWidth > 0 ? ActualWidth : Width;
        double targetHeight = ActualHeight > 0 ? ActualHeight : 260;

        double left = ownerWidget.Left + ownerWidget.ActualWidth - targetWidth;
        double top = ownerWidget.Top - targetHeight - 6;

        if (left < workArea.Left + 4)
        {
            left = workArea.Left + 4;
        }

        if (left + targetWidth > workArea.Right - 4)
        {
            left = workArea.Right - targetWidth - 4;
        }

        // If widget is near top of screen, open below it instead
        if (top < workArea.Top + 4)
        {
            top = ownerWidget.Top + ownerWidget.ActualHeight + 6;
        }

        Left = left;
        Top = top;
    }

    private void ApplyTheme(ThemePalette theme)
    {
        RootBorder.Background = theme.SurfaceBg;
        RootBorder.BorderBrush = theme.BorderBrush;
        HeaderTitle.Foreground = theme.PrimaryText;
        ModeBadge.Background = theme.BadgeBg;
        ModeBadgeText.Foreground = theme.AccentBrush;
        RefreshIcon.Foreground = theme.PrimaryText;
        SettingsIcon.Foreground = theme.PrimaryText;

        ErrorCard.Background = theme.CardBg;
        ErrorTitleText.Foreground = theme.CriticalBrush;
        ErrorHintText.Foreground = theme.SecondaryText;

        EnableDemoButton.Background = theme.BadgeBg;
        EnableDemoButton.BorderBrush = theme.AccentBrush;
        EnableDemoButton.Foreground = theme.PrimaryText;

        RetryButton.Background = theme.CardBg;
        RetryButton.BorderBrush = theme.BorderBrush;
        RetryButton.Foreground = theme.PrimaryText;

        CreditsCard.Background = theme.CardBg;
        CreditsLabel.Foreground = theme.SecondaryText;
        CreditsValue.Foreground = theme.AccentBrush;

        FooterDivider.Background = theme.DividerBrush;
        UpdatedText.Foreground = theme.SecondaryText;
        IntervalText.Foreground = theme.SecondaryText;
    }

    private static Border CreateBucketCard(QuotaBucket bucket, ThemePalette theme, DateTimeOffset nowUtc)
    {
        var severityBrush = theme.GetSeverityBrush(bucket.Severity);

        var card = new Border
        {
            Background = theme.CardBg,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(11, 9, 11, 10),
            Margin = new Thickness(0, 0, 0, 7)
        };

        var root = new StackPanel();

        // Top row: Group/Window name + reset countdown
        var topRow = new Grid();
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = $"{bucket.ShortGroupLabel} · {bucket.WindowLabel}",
            Foreground = theme.PrimaryText,
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI Variable, Segoe UI"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(title, 0);
        topRow.Children.Add(title);

        var resetText = new TextBlock
        {
            Text = QuotaFormatter.FormatCountdown(bucket.ResetTimeUtc, nowUtc),
            ToolTip = bucket.ResetTimeUtc.HasValue
                ? $"Thời điểm reset: {QuotaFormatter.FormatLocalResetClock(bucket.ResetTimeUtc)}"
                : null,
            Foreground = theme.SecondaryText,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(resetText, 1);
        topRow.Children.Add(resetText);

        root.Children.Add(topRow);

        if (bucket.RemainingPercent.HasValue)
        {
            double remaining = bucket.RemainingPercent.Value;
            double used = bucket.UsedPercent ?? (100.0 - remaining);

            // Middle row: Used % vs Remaining %
            var statsRow = new Grid { Margin = new Thickness(0, 5, 0, 6) };
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statsRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var usedBlock = new TextBlock
            {
                Text = $"Đã dùng: {QuotaFormatter.FormatPercent(used)}",
                Foreground = theme.SecondaryText,
                FontSize = 11.5
            };
            Grid.SetColumn(usedBlock, 0);
            statsRow.Children.Add(usedBlock);

            var remainingBlock = new TextBlock
            {
                Text = $"Còn lại: {QuotaFormatter.FormatPercent(remaining)}",
                Foreground = severityBrush,
                FontSize = 12,
                FontWeight = FontWeights.Bold
            };
            Grid.SetColumn(remainingBlock, 1);
            statsRow.Children.Add(remainingBlock);

            root.Children.Add(statsRow);

            // Progress bar showing Remaining quota fill
            var barGrid = new Grid { Height = 7 };
            barGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(Math.Max(0.0001, remaining), GridUnitType.Star)
            });
            barGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(Math.Max(0.0001, 100.0 - remaining), GridUnitType.Star)
            });

            var track = new Border
            {
                Background = theme.TrackBg,
                CornerRadius = new CornerRadius(3.5)
            };
            Grid.SetColumnSpan(track, 2);
            barGrid.Children.Add(track);

            if (remaining > 0.4)
            {
                var fill = new Border
                {
                    Background = severityBrush,
                    CornerRadius = new CornerRadius(3.5)
                };
                Grid.SetColumn(fill, 0);
                barGrid.Children.Add(fill);
            }

            root.Children.Add(barGrid);
        }
        else if (bucket.RemainingAmount.HasValue)
        {
            var amountBlock = new TextBlock
            {
                Text = $"Còn lại: {bucket.RemainingAmount.Value:N0}",
                Foreground = theme.AccentBrush,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 5, 0, 0)
            };
            root.Children.Add(amountBlock);
        }

        card.Child = root;
        return card;
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        LastDeactivatedUtc = DateTime.UtcNow;
        Hide();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        RefreshRequested?.Invoke();
    }

    private void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SettingsRequested?.Invoke();
    }

    private void EnableDemoButton_Click(object sender, RoutedEventArgs e)
    {
        DemoModeRequested?.Invoke();
    }
}
