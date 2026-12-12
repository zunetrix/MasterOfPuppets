using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets.WindowLayouts;

/// <summary>The monitors of this machine, primary first (all clients run on it, so the caller's view is everyone's).</summary>
internal static class ScreenMonitors {
    public static List<ScreenMonitor> Current() {
        var monitors = WindowsApi.EnumerateMonitors()
            .Select(m => new ScreenMonitor(ToRect(m.rcMonitor), ToRect(m.rcWork), (m.dwFlags & WindowsApi.MONITORINFOF_PRIMARY) != 0))
            .ToList();
        if (monitors.Count > 0)
            return monitors;

        // fallback: the primary work area
        if (!WindowsApi.SystemParametersInfo(WindowsApi.SPI_GETWORKAREA, 0, out var work, 0)) {
            work.Left = 0;
            work.Top = 0;
            work.Right = WindowsApi.GetSystemMetrics(WindowsApi.SM_CXSCREEN);
            work.Bottom = WindowsApi.GetSystemMetrics(WindowsApi.SM_CYSCREEN);
        }
        var rect = ToRect(work);
        if (rect.Width <= 0 || rect.Height <= 0)
            rect = new ScreenRect(0, 0, 1920, 1080);
        return [new ScreenMonitor(rect, rect.Clone(), true)];
    }

    public static List<ScreenRect> Areas() => Current().Select(m => m.Area).ToList();

    private static ScreenRect ToRect(WindowsApi.RECT r) => new(r.Left, r.Top, r.Width, r.Height);
}
