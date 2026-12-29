using System.Diagnostics;
using System.Text;
using AntigravityQuota.Core.Models;

namespace AntigravityQuota.Core.Services;

public sealed record ProcessRunResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut);

public interface IProcessRunner
{
    Task<ProcessRunResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct);
}

public sealed class SystemProcessRunner : IProcessRunner
{
    public async Task<ProcessRunResult> RunAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
    {
        var isBatchScript = fileName.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) ||
                            fileName.EndsWith(".bat", StringComparison.OrdinalIgnoreCase);

        var startInfo = new ProcessStartInfo
        {
            FileName = isBatchScript ? "cmd.exe" : fileName,
            Arguments = isBatchScript ? $"/c \"\"{fileName}\" {arguments}\"" : arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            return new ProcessRunResult(process.ExitCode, stdout, stderr, TimedOut: false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
                // Ignore kill race
            }

            return new ProcessRunResult(-1, string.Empty, "Quá thời gian phản hồi từ agy CLI.", TimedOut: true);
        }
    }
}

public sealed class AgyCliRunner
{
    private readonly IProcessRunner _processRunner;

    public AgyCliRunner(IProcessRunner? processRunner = null)
    {
        _processRunner = processRunner ?? new SystemProcessRunner();
    }

    public static string? FindAgyExecutable(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return customPath;
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var pathDirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        string[] candidateNames = OperatingSystem.IsWindows()
            ? ["agy.exe", "agy.cmd", "agy.bat", "agy"]
            : ["agy"];

        foreach (var dir in pathDirs)
        {
            foreach (var name in candidateNames)
            {
                try
                {
                    var fullPath = Path.Combine(dir.Trim(), name);
                    if (File.Exists(fullPath))
                    {
                        return fullPath;
                    }
                }
                catch
                {
                    // Ignore invalid path entries
                }
            }
        }

        if (OperatingSystem.IsWindows())
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            string[] commonPaths =
            [
                Path.Combine(localAppData, "Programs", "antigravity", "agy.exe"),
                Path.Combine(localAppData, "Programs", "antigravity", "bin", "agy.exe"),
                Path.Combine(localAppData, "antigravity", "agy.exe"),
                Path.Combine(localAppData, "antigravity", "bin", "agy.exe"),
                Path.Combine(userProfile, ".local", "bin", "agy.exe"),
                Path.Combine(userProfile, ".antigravity", "bin", "agy.exe"),
                Path.Combine(appData, "npm", "agy.cmd"),
                Path.Combine(programFiles, "Antigravity", "agy.exe")
            ];

            foreach (var candidate in commonPaths)
            {
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    public async Task<QuotaSnapshot> FetchQuotaAsync(
        string? customAgyPath = null,
        bool fetchCredits = false,
        TimeSpan? timeout = null,
        CancellationToken ct = default)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(25);
        var executable = FindAgyExecutable(customAgyPath);

        if (executable is null)
        {
            return new QuotaSnapshot
            {
                FetchedAtUtc = nowUtc,
                IsSuccess = false,
                ErrorMessage = "Không tìm thấy Antigravity CLI (agy).",
                HintMessage = "Hãy cài đặt Antigravity CLI (antigravity.google) rồi chạy `agy` để đăng nhập, hoặc chỉ định đường dẫn agy.exe trong Cài đặt."
            };
        }

        ProcessRunResult result;
        try
        {
            result = await _processRunner.RunAsync(executable, "usage --json", effectiveTimeout, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return new QuotaSnapshot
            {
                FetchedAtUtc = nowUtc,
                IsSuccess = false,
                ErrorMessage = $"Không thể chạy agy CLI: {ex.Message}",
                HintMessage = "Kiểm tra lại đường dẫn agy.exe trong phần Cài đặt."
            };
        }

        if (result.TimedOut)
        {
            return new QuotaSnapshot
            {
                FetchedAtUtc = nowUtc,
                IsSuccess = false,
                ErrorMessage = "agy usage phản hồi quá lâu (timeout).",
                HintMessage = "Thử bấm Làm mới lại. Lần chạy đầu tiên sau khi mở máy có thể mất 10-15 giây."
            };
        }

        // Fallback for slightly older CLI versions where only `agy -p "/usage" --output-format json` works
        if (result.ExitCode != 0 && string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            var fallback = await _processRunner.RunAsync(executable, "-p \"/usage\" --output-format json", effectiveTimeout, ct).ConfigureAwait(false);
            if (!fallback.TimedOut && !string.IsNullOrWhiteSpace(fallback.StandardOutput))
            {
                result = fallback;
            }
        }

        if (string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            var errText = string.IsNullOrWhiteSpace(result.StandardError)
                ? $"agy thoát với mã lỗi {result.ExitCode}."
                : result.StandardError.Trim();

            return new QuotaSnapshot
            {
                FetchedAtUtc = nowUtc,
                IsSuccess = false,
                ErrorMessage = errText,
                HintMessage = "Mở Terminal và chạy `agy` để kiểm tra trạng thái đăng nhập Google."
            };
        }

        var snapshot = AgyQuotaParser.ParseUsageJson(result.StandardOutput, nowUtc);

        if (snapshot.IsSuccess && fetchCredits && !snapshot.RemainingCredits.HasValue)
        {
            try
            {
                var creditsRes = await _processRunner.RunAsync(executable, "-p \"/credits\" --output-format json", effectiveTimeout, ct).ConfigureAwait(false);
                if (!creditsRes.TimedOut && !string.IsNullOrWhiteSpace(creditsRes.StandardOutput))
                {
                    var credits = AgyQuotaParser.ParseCreditsJson(creditsRes.StandardOutput);
                    if (credits.HasValue)
                    {
                        snapshot = snapshot with { RemainingCredits = credits.Value };
                    }
                }
            }
            catch
            {
                // Credits are optional; keep primary quota snapshot intact
            }
        }

        return snapshot;
    }
}
