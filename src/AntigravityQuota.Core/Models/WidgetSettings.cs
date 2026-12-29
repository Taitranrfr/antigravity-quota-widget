using System.Text.Json;
using System.Text.Json.Serialization;

namespace AntigravityQuota.Core.Models;

public sealed class WidgetSettings
{
    public int RefreshIntervalSeconds { get; set; } = 120;
    public bool AlwaysOnTop { get; set; } = true;
    public bool LockPosition { get; set; } = false;
    public bool DockToTaskbarRight { get; set; } = true;
    public double? WindowLeft { get; set; }
    public double? WindowTop { get; set; }
    public double Opacity { get; set; } = 0.94;
    public string ThemeMode { get; set; } = "Dark";
    public string? CustomAgyPath { get; set; }
    public bool FetchAiCredits { get; set; } = false;
    public bool DemoMode { get; set; } = false;
    public int LowQuotaAlertThresholdPercent { get; set; } = 15;
    public bool EnableLowQuotaAlerts { get; set; } = true;
    public bool EmphasizeUsedPercent { get; set; } = false;

    [JsonIgnore]
    public int ClampedRefreshSeconds => Math.Clamp(RefreshIntervalSeconds, 30, 3600);

    [JsonIgnore]
    public double ClampedOpacity => Math.Clamp(Opacity, 0.55, 1.0);
}

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string SettingsFilePath { get; }

    public SettingsStore(string? customSettingsPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customSettingsPath))
        {
            SettingsFilePath = customSettingsPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var folder = Path.Combine(appData, "AntigravityQuotaWidget");
            SettingsFilePath = Path.Combine(folder, "settings.json");
        }
    }

    public WidgetSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                return new WidgetSettings();
            }

            var json = File.ReadAllText(SettingsFilePath);
            return JsonSerializer.Deserialize<WidgetSettings>(json, JsonOptions) ?? new WidgetSettings();
        }
        catch
        {
            return new WidgetSettings();
        }
    }

    public void Save(WidgetSettings settings)
    {
        var directory = Path.GetDirectoryName(SettingsFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsFilePath, json);
    }
}
