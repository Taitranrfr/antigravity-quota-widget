using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AntigravityQuota.Core.Models;
using AntigravityQuota.Core.Services;
using Forms = System.Windows.Forms;

namespace AntigravityQuota.Widget.Helpers;

internal sealed class TrayIconManager : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private readonly Forms.NotifyIcon _notifyIcon;
    private Icon? _currentIcon;
    private bool _disposed;

    public TrayIconManager(
        Action onToggleWidget,
        Action onOpenDetails,
        Action onRefresh,
        Action onDockRight,
        Action onOpenSettings,
        Action onExit)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Hiện / Ẩn thanh mini", null, (_, _) => onToggleWidget());
        menu.Items.Add("Xem chi tiết quota", null, (_, _) => onOpenDetails());
        menu.Items.Add("Làm mới ngay", null, (_, _) => onRefresh());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Ghim góc phải Taskbar", null, (_, _) => onDockRight());
        menu.Items.Add("Cài đặt...", null, (_, _) => onOpenSettings());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Thoát", null, (_, _) => onExit());

        _currentIcon = CreateBadgeIcon("--", QuotaSeverity.Unknown);
        _notifyIcon = new Forms.NotifyIcon
        {
            Icon = _currentIcon,
            Text = "Antigravity Quota Widget",
            Visible = true,
            ContextMenuStrip = menu
        };

        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                onToggleWidget();
            }
        };
    }

    public void UpdateState(QuotaSnapshot? snapshot, WidgetSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        string badgeText = "--";
        QuotaSeverity severity = QuotaSeverity.Unknown;
        string tooltip = "Antigravity Quota Widget";

        if (snapshot is not null && snapshot.IsSuccess)
        {
            var primary = snapshot.PrimaryShortWindow;
            var weekly = snapshot.PrimaryWeeklyWindow;
            severity = snapshot.OverallSeverity;

            if (primary?.RemainingPercent is double rem)
            {
                double displayValue = settings.EmphasizeUsedPercent ? (100.0 - rem) : rem;
                int rounded = (int)Math.Round(Math.Clamp(displayValue, 0, 100));
                badgeText = rounded >= 100 ? "99" : rounded.ToString();
            }

            var pText = primary?.RemainingPercent is double pRem
                ? $"5h:{QuotaFormatter.FormatPercent(pRem)}"
                : "";
            var wText = weekly?.RemainingPercent is double wRem
                ? $"Tuần:{QuotaFormatter.FormatPercent(wRem)}"
                : "";
            var prefix = snapshot.IsDemoData ? "AGY[Demo]" : "AGY";
            tooltip = $"{prefix} {pText} {wText}".Trim();
        }
        else if (snapshot is not null && !snapshot.IsSuccess)
        {
            badgeText = "!";
            severity = QuotaSeverity.Critical;
            tooltip = "Antigravity Quota - Chưa kết nối agy";
        }

        if (tooltip.Length > 63)
        {
            tooltip = tooltip[..63];
        }

        var nextIcon = CreateBadgeIcon(badgeText, severity);
        var oldIcon = _currentIcon;
        _currentIcon = nextIcon;

        _notifyIcon.Icon = nextIcon;
        _notifyIcon.Text = tooltip;
        oldIcon?.Dispose();
    }

    public void ShowBalloon(string title, string message)
    {
        if (_disposed)
        {
            return;
        }

        _notifyIcon.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Warning);
    }

    private static Icon CreateBadgeIcon(string text, QuotaSeverity severity)
    {
        using var bitmap = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        var bgColor = severity switch
        {
            QuotaSeverity.Normal => Color.FromArgb(255, 22, 163, 74),
            QuotaSeverity.Warning => Color.FromArgb(255, 217, 119, 6),
            QuotaSeverity.Critical => Color.FromArgb(255, 220, 38, 38),
            _ => Color.FromArgb(255, 71, 85, 105)
        };

        using var bgBrush = new SolidBrush(bgColor);
        using var path = CreateRoundedRect(new Rectangle(1, 1, 30, 30), 8);
        g.FillPath(bgBrush, path);

        float fontSize = text.Length >= 2 ? 12.5f : 15f;
        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        using var format = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        g.DrawString(text, font, textBrush, new RectangleF(0, 1, 32, 31), format);

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _currentIcon?.Dispose();
    }
}
