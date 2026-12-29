using System.Globalization;

namespace AntigravityQuota.Core.Services;

public static class QuotaFormatter
{
    public static string FormatPercent(double? percent)
    {
        if (!percent.HasValue)
        {
            return "--";
        }

        var clamped = Math.Clamp(percent.Value, 0.0, 100.0);
        return $"{Math.Round(clamped):0}%";
    }

    public static string FormatUsedAndRemaining(double? usedPercent, double? remainingPercent)
    {
        if (!usedPercent.HasValue || !remainingPercent.HasValue)
        {
            return "Không có dữ liệu";
        }

        return $"Đã dùng {FormatPercent(usedPercent)} · Còn {FormatPercent(remainingPercent)}";
    }

    public static string FormatCountdown(DateTimeOffset? resetTimeUtc, DateTimeOffset nowUtc)
    {
        if (!resetTimeUtc.HasValue)
        {
            return "Chưa có lịch reset";
        }

        var remaining = resetTimeUtc.Value - nowUtc;
        if (remaining <= TimeSpan.Zero)
        {
            return "Đang làm mới...";
        }

        if (remaining.TotalDays >= 1.0)
        {
            int days = (int)Math.Floor(remaining.TotalDays);
            int hours = remaining.Hours;
            return hours > 0 ? $"Reset sau {days}n {hours}g" : $"Reset sau {days} ngày";
        }

        if (remaining.TotalHours >= 1.0)
        {
            int hours = (int)Math.Floor(remaining.TotalHours);
            int minutes = remaining.Minutes;
            return minutes > 0 ? $"Reset sau {hours}g {minutes}p" : $"Reset sau {hours} giờ";
        }

        int mins = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        return $"Reset sau {mins}p";
    }

    public static string FormatCompactCountdown(DateTimeOffset? resetTimeUtc, DateTimeOffset nowUtc)
    {
        if (!resetTimeUtc.HasValue)
        {
            return "";
        }

        var remaining = resetTimeUtc.Value - nowUtc;
        if (remaining <= TimeSpan.Zero)
        {
            return "reset";
        }

        if (remaining.TotalDays >= 1.0)
        {
            return $"{(int)Math.Floor(remaining.TotalDays)}n{remaining.Hours}g";
        }

        if (remaining.TotalHours >= 1.0)
        {
            return $"{(int)Math.Floor(remaining.TotalHours)}g{remaining.Minutes:00}p";
        }

        return $"{Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes))}p";
    }

    public static string FormatLocalResetClock(DateTimeOffset? resetTimeUtc)
    {
        if (!resetTimeUtc.HasValue)
        {
            return "--";
        }

        var local = resetTimeUtc.Value.ToLocalTime();
        return local.ToString("HH:mm dd/MM", CultureInfo.InvariantCulture);
    }

    public static string FormatCredits(long? credits)
    {
        if (!credits.HasValue)
        {
            return "--";
        }

        return credits.Value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
