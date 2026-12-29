using AntigravityQuota.Core.Models;
using AntigravityQuota.Core.Services;
using Xunit;

namespace AntigravityQuota.Tests;

public sealed class AgyQuotaParserTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    private const string SampleRealAgyJson = """
        {
          "conversation_id": "",
          "status": "SUCCESS",
          "response": "Gemini Models\tWeekly Limit Remaining\t99%\t2027-01-04T20:00:00Z\n",
          "command": {
            "name": "usage",
            "data": {
              "groups": [
                {
                  "name": "Gemini Models",
                  "buckets": [
                    {
                      "id": "gemini-weekly",
                      "name": "Weekly Limit Remaining",
                      "window": "weekly",
                      "remaining_fraction": 0.60,
                      "reset_time": "2027-01-03T10:00:00Z"
                    },
                    {
                      "id": "gemini-5h",
                      "name": "Five Hour Limit Remaining",
                      "window": "5h",
                      "remaining_fraction": 0.25,
                      "reset_time": "2026-12-29T13:30:00Z"
                    }
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "buckets": [
                    {
                      "id": "3p-weekly",
                      "name": "Weekly Limit Remaining",
                      "window": "weekly",
                      "remaining_fraction": 0.10,
                      "reset_time": "2027-01-04T10:00:00Z"
                    },
                    {
                      "id": "3p-5h",
                      "name": "Five Hour Limit Remaining",
                      "window": "5h",
                      "remaining_fraction": 1.0,
                      "reset_time": "2026-12-29T14:00:00Z"
                    },
                    {
                      "id": "disabled-bucket",
                      "name": "Disabled",
                      "remaining_fraction": 0.5,
                      "disabled": true
                    }
                  ]
                }
              ]
            }
          }
        }
        """;

    [Fact]
    public void ParseUsageJson_ParsesAllActiveBucketsAndOrdersCorrectly()
    {
        var snapshot = AgyQuotaParser.ParseUsageJson(SampleRealAgyJson, FixedNow);

        Assert.True(snapshot.IsSuccess);
        Assert.Equal(4, snapshot.Buckets.Count);

        // Ordered: gemini-5h, gemini-weekly, 3p-5h, 3p-weekly
        Assert.Equal("gemini-5h", snapshot.Buckets[0].Id);
        Assert.Equal(25.0, snapshot.Buckets[0].RemainingPercent!.Value, 2);
        Assert.Equal(75.0, snapshot.Buckets[0].UsedPercent!.Value, 2);
        Assert.Equal(QuotaSeverity.Warning, snapshot.Buckets[0].Severity);

        Assert.Equal("gemini-weekly", snapshot.Buckets[1].Id);
        Assert.Equal(60.0, snapshot.Buckets[1].RemainingPercent!.Value, 2);
        Assert.Equal(40.0, snapshot.Buckets[1].UsedPercent!.Value, 2);
        Assert.Equal(QuotaSeverity.Normal, snapshot.Buckets[1].Severity);

        Assert.Equal("3p-5h", snapshot.Buckets[2].Id);
        Assert.Equal(100.0, snapshot.Buckets[2].RemainingPercent!.Value, 2);
        Assert.Equal(0.0, snapshot.Buckets[2].UsedPercent!.Value, 2);

        Assert.Equal("3p-weekly", snapshot.Buckets[3].Id);
        Assert.Equal(10.0, snapshot.Buckets[3].RemainingPercent!.Value, 2);
        Assert.Equal(90.0, snapshot.Buckets[3].UsedPercent!.Value, 2);
        Assert.Equal(QuotaSeverity.Critical, snapshot.Buckets[3].Severity);

        Assert.Equal("gemini-5h", snapshot.PrimaryShortWindow?.Id);
        Assert.Equal("gemini-weekly", snapshot.PrimaryWeeklyWindow?.Id);
        Assert.Equal(QuotaSeverity.Critical, snapshot.OverallSeverity);
    }

    [Fact]
    public void ParseUsageJson_HandlesLeadingLogLinesBeforeJson()
    {
        var wrapped = "Warning: checking updates...\n" + SampleRealAgyJson.Replace("\n", " ");
        var snapshot = AgyQuotaParser.ParseUsageJson(wrapped, FixedNow);

        Assert.True(snapshot.IsSuccess);
        Assert.Equal(4, snapshot.Buckets.Count);
    }

    [Fact]
    public void ParseUsageJson_ReturnsFriendlyErrorWhenStatusFailed()
    {
        const string errorJson = """{"status":"ERROR","error":"Authentication required"}""";
        var snapshot = AgyQuotaParser.ParseUsageJson(errorJson, FixedNow);

        Assert.False(snapshot.IsSuccess);
        Assert.Contains("Authentication required", snapshot.ErrorMessage);
    }

    [Fact]
    public void ParseCreditsJson_ExtractsRemainingCredits()
    {
        const string creditsJson = """
            {"status":"SUCCESS","command":{"name":"credits","data":{"remaining_credits":420,"upgrade_uri":"https://antigravity.google/g1-upgrade"}}}
            """;
        Assert.Equal(420, AgyQuotaParser.ParseCreditsJson(creditsJson));
    }

    [Fact]
    public void QuotaFormatter_FormatsCountdownsAndPercentages()
    {
        Assert.Equal("75%", QuotaFormatter.FormatPercent(74.8));
        Assert.Equal("Đã dùng 32% · Còn 68%", QuotaFormatter.FormatUsedAndRemaining(32, 68));
        Assert.Equal("Reset sau 3g 30p", QuotaFormatter.FormatCountdown(FixedNow.AddHours(3).AddMinutes(30), FixedNow));
        Assert.Equal("Reset sau 5n 2g", QuotaFormatter.FormatCountdown(FixedNow.AddDays(5).AddHours(2), FixedNow));
        Assert.Equal("Đang làm mới...", QuotaFormatter.FormatCountdown(FixedNow.AddMinutes(-1), FixedNow));
    }

    [Fact]
    public void SettingsStore_RoundTripsSettingsToDisk()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"agy_widget_test_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStore(tempFile);
            var original = new WidgetSettings
            {
                RefreshIntervalSeconds = 300,
                ThemeMode = "Light",
                EmphasizeUsedPercent = true,
                Opacity = 0.85,
                DemoMode = true
            };

            store.Save(original);
            var loaded = store.Load();

            Assert.Equal(300, loaded.RefreshIntervalSeconds);
            Assert.Equal("Light", loaded.ThemeMode);
            Assert.True(loaded.EmphasizeUsedPercent);
            Assert.Equal(0.85, loaded.Opacity, 3);
            Assert.True(loaded.DemoMode);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }

    [Fact]
    public async Task AgyCliRunner_FallsBackWhenPrimaryUsageSubcommandFails()
    {
        var fakeRunner = new FakeProcessRunner(SampleRealAgyJson);
        var tempExe = Path.Combine(Path.GetTempPath(), $"agy_fake_{Guid.NewGuid():N}.exe");
        File.WriteAllText(tempExe, "");

        try
        {
            var cli = new AgyCliRunner(fakeRunner);
            var snapshot = await cli.FetchQuotaAsync(customAgyPath: tempExe, fetchCredits: false);

            Assert.True(snapshot.IsSuccess);
            Assert.Equal(2, fakeRunner.Calls.Count);
            Assert.Equal("usage --json", fakeRunner.Calls[0]);
            Assert.Contains("/usage", fakeRunner.Calls[1]);
        }
        finally
        {
            File.Delete(tempExe);
        }
    }

    private sealed class FakeProcessRunner(string fallbackJson) : IProcessRunner
    {
        public List<string> Calls { get; } = [];

        public Task<ProcessRunResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
        {
            Calls.Add(arguments);
            if (arguments == "usage --json")
            {
                return Task.FromResult(new ProcessRunResult(1, "", "unknown subcommand", false));
            }

            return Task.FromResult(new ProcessRunResult(0, fallbackJson, "", false));
        }
    }
}
