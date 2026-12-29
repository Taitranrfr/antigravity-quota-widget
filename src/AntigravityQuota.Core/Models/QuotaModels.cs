namespace AntigravityQuota.Core.Models;

public enum QuotaSeverity
{
    Unknown,
    Normal,
    Warning,
    Critical
}

public sealed record QuotaBucket
{
    public required string Id { get; init; }
    public required string GroupName { get; init; }
    public required string ShortGroupLabel { get; init; }
    public required string WindowKey { get; init; }
    public required string WindowLabel { get; init; }
    public required string DisplayName { get; init; }
    public string? Description { get; init; }
    public double? RemainingFraction { get; init; }
    public long? RemainingAmount { get; init; }
    public DateTimeOffset? ResetTimeUtc { get; init; }
    public bool IsDisabled { get; init; }

    public double? RemainingPercent => RemainingFraction.HasValue
        ? Math.Clamp(RemainingFraction.Value * 100.0, 0.0, 100.0)
        : null;

    public double? UsedPercent => RemainingPercent.HasValue
        ? Math.Clamp(100.0 - RemainingPercent.Value, 0.0, 100.0)
        : null;

    public bool IsExpired(DateTimeOffset nowUtc) =>
        ResetTimeUtc.HasValue && ResetTimeUtc.Value <= nowUtc;

    public QuotaSeverity Severity
    {
        get
        {
            if (!RemainingPercent.HasValue)
            {
                return QuotaSeverity.Unknown;
            }

            return RemainingPercent.Value switch
            {
                < 15.0 => QuotaSeverity.Critical,
                < 40.0 => QuotaSeverity.Warning,
                _ => QuotaSeverity.Normal
            };
        }
    }
}

public sealed record QuotaSnapshot
{
    public required DateTimeOffset FetchedAtUtc { get; init; }
    public required bool IsSuccess { get; init; }
    public bool IsDemoData { get; init; }
    public string? ErrorMessage { get; init; }
    public string? HintMessage { get; init; }
    public IReadOnlyList<QuotaBucket> Buckets { get; init; } = Array.Empty<QuotaBucket>();
    public long? RemainingCredits { get; init; }
    public string? RawOutput { get; init; }

    public QuotaBucket? PrimaryShortWindow =>
        Buckets.FirstOrDefault(b => b.Id.Equals("gemini-5h", StringComparison.OrdinalIgnoreCase) && b.RemainingPercent.HasValue)
        ?? Buckets.FirstOrDefault(b => b.WindowKey.Equals("5h", StringComparison.OrdinalIgnoreCase) && b.RemainingPercent.HasValue)
        ?? Buckets.FirstOrDefault(b => b.RemainingPercent.HasValue);

    public QuotaBucket? PrimaryWeeklyWindow =>
        Buckets.FirstOrDefault(b => b.Id.Equals("gemini-weekly", StringComparison.OrdinalIgnoreCase) && b.RemainingPercent.HasValue)
        ?? Buckets.FirstOrDefault(b => b.WindowKey.Equals("weekly", StringComparison.OrdinalIgnoreCase) && b.RemainingPercent.HasValue)
        ?? Buckets.Where(b => b.RemainingPercent.HasValue && b != PrimaryShortWindow).FirstOrDefault();

    public QuotaSeverity OverallSeverity
    {
        get
        {
            var percentages = Buckets
                .Where(b => b.RemainingPercent.HasValue)
                .Select(b => b.RemainingPercent!.Value)
                .ToList();

            if (percentages.Count == 0)
            {
                return QuotaSeverity.Unknown;
            }

            double minRemaining = percentages.Min();
            return minRemaining switch
            {
                < 15.0 => QuotaSeverity.Critical,
                < 40.0 => QuotaSeverity.Warning,
                _ => QuotaSeverity.Normal
            };
        }
    }
}
