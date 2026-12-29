using System.Globalization;
using System.Text.Json;
using AntigravityQuota.Core.Models;

namespace AntigravityQuota.Core.Services;

public static class AgyQuotaParser
{
    public static QuotaSnapshot ParseUsageJson(string rawOutput, DateTimeOffset nowUtc)
    {
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return ErrorSnapshot(nowUtc, "Không nhận được dữ liệu từ agy CLI.", "Hãy thử chạy `agy usage` trong Terminal để kiểm tra đăng nhập.");
        }

        var jsonText = ExtractJsonPayload(rawOutput);
        if (jsonText is null)
        {
            return ErrorSnapshot(
                nowUtc,
                "Đầu ra từ agy không phải JSON hợp lệ.",
                "Kiểm tra phiên bản Antigravity CLI (khuyên dùng v1.5.22 trở lên) bằng lệnh `agy --version`.",
                rawOutput);
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;

            if (root.TryGetProperty("status", out var statusEl) &&
                statusEl.ValueKind == JsonValueKind.String)
            {
                var status = statusEl.GetString();
                if (!string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
                {
                    var message = TryGetString(root, "error")
                        ?? TryGetString(root, "message")
                        ?? TryGetString(root, "response")
                        ?? $"agy trả về trạng thái: {status}";
                    return ErrorSnapshot(nowUtc, message.Trim(), "Hãy mở Terminal và chạy `agy` để đăng nhập lại tài khoản Google.", rawOutput);
                }
            }

            if (!root.TryGetProperty("command", out var commandEl) ||
                commandEl.ValueKind != JsonValueKind.Object ||
                !commandEl.TryGetProperty("data", out var dataEl) ||
                dataEl.ValueKind != JsonValueKind.Object)
            {
                return ErrorSnapshot(
                    nowUtc,
                    "Không tìm thấy dữ liệu quota trong phản hồi.",
                    "Tài khoản Gemini API key (BYOK) hoặc tài khoản doanh nghiệp không hiển thị thanh quota theo nhóm model.",
                    rawOutput);
            }

            long? remainingCredits = TryGetInt64(dataEl, "remaining_credits");

            var buckets = new List<QuotaBucket>();
            if (dataEl.TryGetProperty("groups", out var groupsEl) && groupsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var groupEl in groupsEl.EnumerateArray())
                {
                    if (groupEl.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var groupName = TryGetString(groupEl, "name") ?? "Model Quota";
                    if (!groupEl.TryGetProperty("buckets", out var bucketsEl) || bucketsEl.ValueKind != JsonValueKind.Array)
                    {
                        continue;
                    }

                    foreach (var bucketEl in bucketsEl.EnumerateArray())
                    {
                        if (bucketEl.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        bool disabled = bucketEl.TryGetProperty("disabled", out var disabledEl) &&
                                        disabledEl.ValueKind == JsonValueKind.True;
                        if (disabled)
                        {
                            continue;
                        }

                        var id = TryGetString(bucketEl, "id") ?? Guid.NewGuid().ToString("N");
                        var name = TryGetString(bucketEl, "name") ?? id;
                        var description = TryGetString(bucketEl, "description");
                        var window = TryGetString(bucketEl, "window") ?? InferWindowFromId(id, name);
                        double? remainingFraction = TryGetDouble(bucketEl, "remaining_fraction");
                        long? remainingAmount = TryGetInt64(bucketEl, "remaining_amount");
                        DateTimeOffset? resetTimeUtc = TryGetDateTimeOffset(bucketEl, "reset_time");

                        if (!remainingFraction.HasValue && !remainingAmount.HasValue)
                        {
                            continue;
                        }

                        // Skip expired buckets only if another active bucket exists? Keep expired info only when not stale?
                        // If a bucket's reset_time is already in the past, treat remaining as pending refresh if it's still returned,
                        // unless the caller filters it. Here we keep it so UI can show "Đang làm mới..." cleanly,
                        // unless it's amount-only without fraction.
                        var shortGroup = NormalizeGroupLabel(groupName, id);
                        var windowLabel = NormalizeWindowLabel(window, id, name);

                        buckets.Add(new QuotaBucket
                        {
                            Id = id,
                            GroupName = groupName,
                            ShortGroupLabel = shortGroup,
                            WindowKey = window,
                            WindowLabel = windowLabel,
                            DisplayName = name,
                            Description = description,
                            RemainingFraction = remainingFraction,
                            RemainingAmount = remainingAmount,
                            ResetTimeUtc = resetTimeUtc,
                            IsDisabled = false
                        });
                    }
                }
            }

            if (buckets.Count == 0)
            {
                return ErrorSnapshot(
                    nowUtc,
                    "Không có mục quota nào khả dụng cho tài khoản này.",
                    "Kiểm tra gói Antigravity của bạn hoặc chạy `agy usage` để xem chi tiết.",
                    rawOutput);
            }

            var ordered = buckets
                .OrderBy(GetSortPriority)
                .ThenBy(b => b.GroupName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.WindowKey, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new QuotaSnapshot
            {
                FetchedAtUtc = nowUtc,
                IsSuccess = true,
                Buckets = ordered,
                RemainingCredits = remainingCredits,
                RawOutput = rawOutput
            };
        }
        catch (JsonException ex)
        {
            return ErrorSnapshot(nowUtc, $"Lỗi đọc JSON từ agy: {ex.Message}", "Thử làm mới lại hoặc cập nhật Antigravity CLI.", rawOutput);
        }
    }

    public static long? ParseCreditsJson(string rawOutput)
    {
        var jsonText = ExtractJsonPayload(rawOutput);
        if (jsonText is null)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonText);
            var root = doc.RootElement;
            if (root.TryGetProperty("command", out var cmd) &&
                cmd.ValueKind == JsonValueKind.Object &&
                cmd.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Object)
            {
                return TryGetInt64(data, "remaining_credits");
            }
        }
        catch
        {
            // Ignore malformed credits output
        }

        return null;
    }

    public static QuotaSnapshot CreateDemoSnapshot(DateTimeOffset nowUtc)
    {
        return new QuotaSnapshot
        {
            FetchedAtUtc = nowUtc,
            IsSuccess = true,
            IsDemoData = true,
            RemainingCredits = 1250,
            Buckets = new List<QuotaBucket>
            {
                new()
                {
                    Id = "gemini-5h",
                    GroupName = "Gemini Models",
                    ShortGroupLabel = "Gemini",
                    WindowKey = "5h",
                    WindowLabel = "5 giờ",
                    DisplayName = "Five Hour Limit Remaining",
                    Description = "Dữ liệu minh họa chế độ Demo",
                    RemainingFraction = 0.68,
                    ResetTimeUtc = nowUtc.AddHours(2).AddMinutes(42)
                },
                new()
                {
                    Id = "gemini-weekly",
                    GroupName = "Gemini Models",
                    ShortGroupLabel = "Gemini",
                    WindowKey = "weekly",
                    WindowLabel = "Tuần",
                    DisplayName = "Weekly Limit Remaining",
                    Description = "Dữ liệu minh họa chế độ Demo",
                    RemainingFraction = 0.84,
                    ResetTimeUtc = nowUtc.AddDays(4).AddHours(11)
                },
                new()
                {
                    Id = "3p-5h",
                    GroupName = "Claude and GPT models",
                    ShortGroupLabel = "Claude/GPT",
                    WindowKey = "5h",
                    WindowLabel = "5 giờ",
                    DisplayName = "Five Hour Limit Remaining",
                    RemainingFraction = 0.32,
                    ResetTimeUtc = nowUtc.AddHours(3).AddMinutes(15)
                },
                new()
                {
                    Id = "3p-weekly",
                    GroupName = "Claude and GPT models",
                    ShortGroupLabel = "Claude/GPT",
                    WindowKey = "weekly",
                    WindowLabel = "Tuần",
                    DisplayName = "Weekly Limit Remaining",
                    RemainingFraction = 0.71,
                    ResetTimeUtc = nowUtc.AddDays(5).AddHours(6)
                }
            }
        };
    }

    internal static string? ExtractJsonPayload(string rawOutput)
    {
        var trimmed = rawOutput.Trim();
        if (trimmed.StartsWith('{') && trimmed.EndsWith('}'))
        {
            return trimmed;
        }

        // Check line-by-line from bottom (handles stream-json or leading warning lines)
        var lines = rawOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('{') && line.EndsWith('}') && line.Contains("\"command\"", StringComparison.Ordinal))
            {
                return line;
            }
        }

        for (int i = lines.Length - 1; i >= 0; i--)
        {
            var line = lines[i].Trim();
            if (line.StartsWith('{') && line.EndsWith('}'))
            {
                return line;
            }
        }

        int firstBrace = trimmed.IndexOf('{');
        int lastBrace = trimmed.LastIndexOf('}');
        if (firstBrace >= 0 && lastBrace > firstBrace)
        {
            return trimmed[firstBrace..(lastBrace + 1)];
        }

        return null;
    }

    private static QuotaSnapshot ErrorSnapshot(DateTimeOffset nowUtc, string error, string hint, string? raw = null) =>
        new()
        {
            FetchedAtUtc = nowUtc,
            IsSuccess = false,
            ErrorMessage = error,
            HintMessage = hint,
            RawOutput = raw
        };

    private static string InferWindowFromId(string id, string name)
    {
        if (id.Contains("5h", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("five hour", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("5-hour", StringComparison.OrdinalIgnoreCase))
        {
            return "5h";
        }

        if (id.Contains("week", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("week", StringComparison.OrdinalIgnoreCase))
        {
            return "weekly";
        }

        return "other";
    }

    private static string NormalizeGroupLabel(string groupName, string bucketId)
    {
        if (bucketId.StartsWith("gemini", StringComparison.OrdinalIgnoreCase) ||
            groupName.Contains("gemini", StringComparison.OrdinalIgnoreCase))
        {
            return "Gemini";
        }

        if (bucketId.StartsWith("3p", StringComparison.OrdinalIgnoreCase) ||
            groupName.Contains("claude", StringComparison.OrdinalIgnoreCase) ||
            groupName.Contains("gpt", StringComparison.OrdinalIgnoreCase))
        {
            return "Claude/GPT";
        }

        if (bucketId.StartsWith("argon", StringComparison.OrdinalIgnoreCase) ||
            groupName.Contains("argon", StringComparison.OrdinalIgnoreCase))
        {
            return "Argon";
        }

        return groupName.Replace(" Models", "", StringComparison.OrdinalIgnoreCase)
                        .Replace(" models", "", StringComparison.OrdinalIgnoreCase)
                        .Trim();
    }

    private static string NormalizeWindowLabel(string window, string id, string name)
    {
        return window.ToLowerInvariant() switch
        {
            "5h" => "5 giờ",
            "weekly" => "Tuần",
            _ when id.Contains("5h", StringComparison.OrdinalIgnoreCase) => "5 giờ",
            _ when id.Contains("weekly", StringComparison.OrdinalIgnoreCase) => "Tuần",
            _ => name
        };
    }

    private static int GetSortPriority(QuotaBucket bucket)
    {
        return bucket.Id.ToLowerInvariant() switch
        {
            "gemini-5h" => 0,
            "gemini-weekly" => 1,
            "3p-5h" => 2,
            "3p-weekly" => 3,
            "argon-5h" => 4,
            "argon-weekly" => 5,
            _ => 10
        };
    }

    private static string? TryGetString(JsonElement obj, string prop)
    {
        return obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;
    }

    private static double? TryGetDouble(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el))
        {
            return null;
        }

        if (el.ValueKind == JsonValueKind.Number && el.TryGetDouble(out var value))
        {
            return value;
        }

        if (el.ValueKind == JsonValueKind.String &&
            double.TryParse(el.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static long? TryGetInt64(JsonElement obj, string prop)
    {
        if (!obj.TryGetProperty(prop, out var el))
        {
            return null;
        }

        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt64(out var value))
        {
            return value;
        }

        if (el.ValueKind == JsonValueKind.String &&
            long.TryParse(el.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return null;
    }

    private static DateTimeOffset? TryGetDateTimeOffset(JsonElement obj, string prop)
    {
        var text = TryGetString(obj, prop);
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed)
            ? parsed
            : null;
    }
}
