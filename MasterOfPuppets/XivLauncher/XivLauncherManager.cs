using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Interface.ImGuiNotification;

namespace MasterOfPuppets;

/// <summary>Launches the configured accounts through XIVLauncher, one at a time (the queue is per plugin instance).</summary>
internal sealed class XivLauncherManager : IDisposable {
    private readonly object StateLock = new();

    private CancellationTokenSource? _queueCancellation;
    private bool _isLaunching;
    private string _status = "Idle";
    private int _currentIndex;
    private int _totalCount;

    internal bool IsLaunching {
        get {
            lock (StateLock) {
                return _isLaunching;
            }
        }
    }

    internal string Status {
        get {
            lock (StateLock) {
                return _status;
            }
        }
    }

    internal int CurrentIndex {
        get {
            lock (StateLock) {
                return _currentIndex;
            }
        }
    }

    internal int TotalCount {
        get {
            lock (StateLock) {
                return _totalCount;
            }
        }
    }

    /// <summary>
    /// Starts the supplied accounts in order. Entries are copied before the background task starts,
    /// so editing the UI while a queue is running cannot alter the active queue.
    /// </summary>
    internal bool StartQueue(Configuration config, IEnumerable<XivLaunchEntry> entries) {
        var queue = entries
            .Where(entry => entry != null)
            .Select(entry => entry.Snapshot())
            .Where(entry => !string.IsNullOrWhiteSpace(entry.UserName))
            .ToList();

        if (queue.Count == 0) {
            lock (StateLock) {
                if (!_isLaunching) {
                    _status = "No launchable character usernames are configured.";
                    _currentIndex = 0;
                    _totalCount = 0;
                }
            }
            return false;
        }

        var launcherPath = config.XivLauncherPath?.Trim() ?? string.Empty;
        var delaySeconds = Math.Clamp(config.XivLaunchDelaySeconds, 0, 300);

        if (config.MultiboxEnabled) {
            MultiboxManager.RemoveMutexes();
        }

        CancellationTokenSource cancellation;
        lock (StateLock) {
            if (_isLaunching) {
                _status = "A launch queue is already running.";
                return false;
            }

            cancellation = new CancellationTokenSource();
            _queueCancellation = cancellation;
            _isLaunching = true;
            _currentIndex = 0;
            _totalCount = queue.Count;
            _status = $"Preparing to launch {queue.Count} account{(queue.Count == 1 ? string.Empty : "s")}...";
        }

        _ = Task.Run(() => RunQueueAsync(queue, launcherPath, delaySeconds, cancellation));
        return true;
    }

    internal void Cancel() {
        CancellationTokenSource? cancellation;
        lock (StateLock) {
            cancellation = _queueCancellation;
            if (_isLaunching) {
                _status = "Cancelling launch queue...";
            }
        }

        cancellation?.Cancel();
    }

    internal static string GetDefaultLauncherDirectory() {
        if (Dalamud.Utility.Util.IsWine()) return string.Empty;

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData)) return string.Empty;
        return Path.Combine(localAppData, "XIVLauncher");
    }

    internal static string GetDefaultLauncherPath() {
        if (Dalamud.Utility.Util.IsWine()) return string.Empty;

        var localAppData = GetDefaultLauncherDirectory();
        if (string.IsNullOrWhiteSpace(localAppData)) return string.Empty;

        return Path.Combine(localAppData, "XIVLauncher.exe");
    }

    private async Task RunQueueAsync(
        IReadOnlyList<XivLaunchEntry> queue,
        string launcherPath,
        int delaySeconds,
        CancellationTokenSource cancellation) {
        try {
            for (var index = 0; index < queue.Count; index++) {
                cancellation.Token.ThrowIfCancellationRequested();

                var entry = queue[index];

                var displayName = string.IsNullOrWhiteSpace(entry.Name) ? entry.UserName : entry.Name;
                SetProgress(index + 1, queue.Count, $"Launching {displayName} ({index + 1}/{queue.Count})...");

                LaunchAccount(launcherPath, entry);
                DalamudApi.PluginLog.Information($"[XivLauncher] Asked Windows to start XIVLauncher for '{displayName}'");

                if (index < queue.Count - 1 && delaySeconds > 0) {
                    var remainingTime = delaySeconds;
                    while (remainingTime > 0) {
                        cancellation.Token.ThrowIfCancellationRequested();
                        SetProgress(
                            index + 1,
                            queue.Count,
                            $"Launched {displayName}. Waiting {remainingTime}s for next launch...");
                        await Task.Delay(TimeSpan.FromSeconds(1), cancellation.Token).ConfigureAwait(false);
                        remainingTime--;
                    }
                }
            }

            SetIdleStatus($"Launch queue completed. Started {queue.Count} account{(queue.Count == 1 ? string.Empty : "s")}.");
        } catch (OperationCanceledException) {
            SetIdleStatus("Launch queue cancelled.");
        } catch (Exception ex) {
            DalamudApi.PluginLog.Error(ex, "[XivLauncher] Launch queue failed.");
            SetIdleStatus($"Launch failed: {ex.Message}");
        } finally {
            lock (StateLock) {
                if (ReferenceEquals(_queueCancellation, cancellation)) {
                    _queueCancellation = null;
                    _isLaunching = false;
                }
            }

            cancellation.Dispose();
        }
    }

    private static void ValidateLauncherPath(string launcherPath) {
        if (string.IsNullOrWhiteSpace(launcherPath)) {
            throw new InvalidOperationException("Set the path to XIVLauncher.exe first.");
        }

        if (!File.Exists(launcherPath)) {
            throw new FileNotFoundException("XIVLauncher.exe was not found at the configured path.", launcherPath);
        }
    }

    /// <summary>
    /// Returns null when the entry can be launched, otherwise a short reason.
    /// Used by the UI to flag the command preview.
    /// </summary>
    internal static string? GetLaunchProblem(string globalLauncherPath, XivLaunchEntry entry) {
        if (string.IsNullOrWhiteSpace(entry.UserName)) return "Username is empty.";

        var launcherPath = ResolveLauncherPath(globalLauncherPath, entry);
        if (string.IsNullOrWhiteSpace(launcherPath)) return "XIVLauncher path is not set.";
        if (!File.Exists(launcherPath)) return "XIVLauncher.exe was not found at the configured path.";

        return null;
    }

    internal static string ResolveLauncherPath(string globalLauncherPath, XivLaunchEntry entry) {
        var overridePath = entry.XivLauncherPath?.Trim();
        return !string.IsNullOrWhiteSpace(overridePath) ? overridePath : globalLauncherPath?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// Builds the XIVLauncher argument string. Single source of truth for both
    /// the actual launch and the command preview shown in the UI.
    /// </summary>
    internal static string BuildArguments(XivLaunchEntry entry) {
        var args = new StringBuilder();
        args.Append($"--account={entry.UserName?.Trim()}-{entry.UseOtp}-{entry.UseSteamServiceAccount}");

        if (entry.AutoLogin)
            args.Append(" --autologin");

        var roamingPath = entry.RoamingPath?.Trim().TrimEnd('\\', '/');
        if (!string.IsNullOrWhiteSpace(roamingPath))
            args.Append($" --roamingPath={QuoteArgument(roamingPath)}");

        var extra = entry.ExtraArguments?.Trim();
        if (!string.IsNullOrWhiteSpace(extra))
            args.Append(' ').Append(extra);

        return args.ToString();
    }

    /// <summary>
    /// Full command line (quoted executable + arguments), ready to paste into cmd or a shortcut.
    /// </summary>
    internal static string GenerateLaunchCommand(string globalLauncherPath, XivLaunchEntry entry) {
        var launcherPath = ResolveLauncherPath(globalLauncherPath, entry);
        return $"{QuoteArgument(launcherPath)} {BuildArguments(entry)}";
    }

    private static string QuoteArgument(string value) =>
        value.IndexOfAny([' ', '\t']) >= 0 ? $"\"{value}\"" : value;

    /// <summary>
    /// Starts XIVLauncher through the Windows shell.
    /// </summary>
    private static void LaunchAccount(string launcherPath, XivLaunchEntry entry) {
        var effectiveLauncherPath = ResolveLauncherPath(launcherPath, entry);
        ValidateLauncherPath(effectiveLauncherPath);

        var workingDirectory = Path.GetDirectoryName(effectiveLauncherPath);

        var startInfo = new ProcessStartInfo {
            FileName = effectiveLauncherPath,
            WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory)
                ? Environment.CurrentDirectory
                : workingDirectory,
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Normal,
            Arguments = BuildArguments(entry),
        };

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Windows could not start XIVLauncher.");

        process.Dispose();
    }

    private void SetProgress(int currentIndex, int totalCount, string status) {
        lock (StateLock) {
            _currentIndex = currentIndex;
            _totalCount = totalCount;
            _status = status;
        }
    }

    private void SetIdleStatus(string status) {
        lock (StateLock) {
            _status = status;
            _currentIndex = 0;
            _totalCount = 0;
            _isLaunching = false;
        }
    }

    public static async Task<int> KillXivLauncherAsync(int gracefulTimeoutMs = 5000) {
        const string processName = "XIVLauncher";
        int killed = 0;

        var processes = Process.GetProcessesByName(processName);

        if (processes.Length == 0) {
            DalamudApi.PluginLog.Debug("No XIVLauncher found");
            return 0;
        }

        DalamudApi.PluginLog.Debug($"Found {processes.Length} XIVLauncher processes");

        foreach (var process in processes) {
            try {
                if (!process.HasExited && process.MainWindowHandle != IntPtr.Zero) {
                    WindowsApi.SendMessage(process.MainWindowHandle, WindowsApi.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    DalamudApi.PluginLog.Debug($"WM_CLOSE sent to PID {process.Id}.");
                }
            } catch (Exception ex) {
                DalamudApi.PluginLog.Warning($"WM_CLOSE error on PID {process.Id}: {ex.Message}");
            }
        }

        var waitTasks = processes.Select(p => Task.Run(() => {
            try { p.WaitForExit(gracefulTimeoutMs); } catch { }
        }));
        await Task.WhenAll(waitTasks);

        // force Kill() if process still running
        foreach (var process in processes) {
            try {
                if (!process.HasExited) {
                    DalamudApi.PluginLog.Warning($"Force kill PID {process.Id}...");
                    process.Kill();
                    killed++;
                } else {
                    killed++;
                    DalamudApi.PluginLog.Debug($"PID {process.Id} killed");
                }
            } catch (Exception ex) {
                DalamudApi.PluginLog.Warning($"Erro while killing PID {process.Id}: {ex.Message}");
            } finally {
                process.Dispose();
            }
        }

        DalamudApi.PluginLog.Debug($"Closed: {killed} XIVLauncher processes");
        DalamudApi.ShowNotification($"Closed: {killed} XIVLauncher processes", NotificationType.Success, 5000);
        return killed;
    }

    public static void KillXivLauncher(int gracefulTimeoutMs = 5000) =>
        Task.Run(() => KillXivLauncherAsync(gracefulTimeoutMs));

    public void Dispose() => Cancel();
}
