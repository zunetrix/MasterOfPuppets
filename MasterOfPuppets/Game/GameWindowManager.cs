using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

using FFXIVClientStructs.FFXIV.Client.System.Framework;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.WindowLayouts;

namespace MasterOfPuppets;

public enum AutoTileMode {
    /// <summary>Square-ish grid (cols = ceil(sqrt(n))) filling each cell.</summary>
    Grid,
    /// <summary>Square-ish grid keeping a 16:9 aspect ratio per window.</summary>
    Grid16x9,
    /// <summary>Fixed 4 columns filling the whole work area (e.g. 8 clients → 4 columns x 2 rows).</summary>
    FourColumns,
}

internal unsafe class GameWindowManager : IDisposable {
    private readonly Configuration _config;
    private readonly int _originalMinWidth; // 0x400
    private readonly int _originalMinHeight; // 0x2D0

    public GameWindowManager(Configuration config) {
        _config = config;

        var gameWindow = Framework.Instance()->GameWindow;
        if (gameWindow == null) return;

        _originalMinWidth = gameWindow->MinWidth;
        _originalMinHeight = gameWindow->MinHeight;

        if (_config.AllowFreeGameWindowResize)
            RemoveSizeRestrictions();

        DalamudApi.ClientState.Login += OnLogin;
        DalamudApi.ClientState.Logout += OnLogout;
    }
    public void Dispose() {
        DalamudApi.ClientState.Login -= OnLogin;
        DalamudApi.ClientState.Logout -= OnLogout;
    }

    private void OnLogin() {
        if (_config.ShowCharacterNameInWindowTitle)
            SetCharacterNameWindowsTitle(true);
    }

    private void OnLogout(int type, int code) {
        SetCharacterNameWindowsTitle(false);
    }

    public void SetCharacterNameWindowsTitle(bool enabled) {
        if (!DalamudApi.ClientState.IsLoggedIn || !DalamudApi.PlayerState.IsLoaded) return;

        var playerName = DalamudApi.PlayerState?.CharacterName.ToString();
        var homeWorld = DalamudApi.PlayerState?.HomeWorld.Value.Name.ToString();

        var title = (enabled && !string.IsNullOrWhiteSpace(playerName))
            ? $"{playerName}@{homeWorld}"
            : "FINAL FANTASY XIV";

        DalamudApi.Framework.RunOnTick(() => {
            WindowsApi.SetWindowText(Process.GetCurrentProcess().MainWindowHandle, title);
        });
    }

    /// <summary>
    /// Removes the XIV size restriction
    /// </summary>
    internal void RemoveSizeRestrictions() {
        var gameWindow = Framework.Instance()->GameWindow;
        if (gameWindow == null) return;

        gameWindow->MinWidth = 0;
        gameWindow->MinHeight = 0;
    }

    /// <summary>
    /// Set back to SE default restriction
    /// </summary>
    internal void RestoreSizeRestrictions() {
        var gameWindow = Framework.Instance()->GameWindow;
        if (gameWindow == null) return;

        gameWindow->MinWidth = _originalMinWidth;
        gameWindow->MinHeight = _originalMinHeight;
    }

    public void ApplyWindowLayout(string layoutName) {
        var layout = _config.WindowLayouts
            .FirstOrDefault(l => string.Equals(l.Name, layoutName, StringComparison.OrdinalIgnoreCase));
        if (layout == null) {
            DalamudApi.PluginLog.Warning($"[WindowLayout] Layout '{layoutName}' not found.");
            return;
        }

        layout = WindowLayoutTransforms.ForMonitors(layout, ScreenMonitors.Areas());
        var myCid = DalamudApi.PlayerState.ContentId;
        var slotIndex = layout.SlotIndexOf(myCid, _config.CidsGroups);
        if (slotIndex < 0) return;
        var slot = layout.Slots[slotIndex];

        MoveAndResizeWindow(slot.X, slot.Y, slot.Width, slot.Height);
        DalamudApi.PluginLog.Debug($"[WindowLayout] Applied slot visually X={slot.X} Y={slot.Y} W={slot.Width} H={slot.Height}");
    }

    /// <summary>
    /// Resolves which slot of <paramref name="layout"/> each instance takes:
    /// instances with a character go to the slot holding their CID (<see cref="WindowLayout.SlotIndexOf"/>);
    /// instances without a character (not logged in) fill, in launch order, the slots whose
    /// CIDs aren't online. Logged-in characters not assigned to any slot are left untouched.
    /// </summary>
    internal static List<WindowPlacement> ResolveLayoutPlacements(
        WindowLayout layout, IReadOnlyList<ClientInstanceInfo> instances, IReadOnlyList<CidGroup>? groups) {
        var placements = new List<WindowPlacement>();
        var slotCids = layout.Slots.Select(s => s.GetEffectiveCids(groups)).ToList();
        var onlineCids = instances.Where(i => i.ContentId != 0).Select(i => i.ContentId).ToHashSet();
        var usedSlots = new HashSet<int>();
        var withoutCharacter = new List<ClientInstanceInfo>();

        foreach (var instance in instances) {
            if (instance.ContentId == 0) {
                withoutCharacter.Add(instance);
                continue;
            }
            int slotIndex = layout.SlotIndexOf(instance.ContentId, groups);
            if (slotIndex < 0) continue;
            usedSlots.Add(slotIndex);
            placements.Add(ToPlacement(instance, layout.Slots[slotIndex]));
        }

        var freeSlots = Enumerable.Range(0, layout.Slots.Count)
            .Where(i => !usedSlots.Contains(i) && !slotCids[i].Overlaps(onlineCids));
        foreach (var (instance, slotIndex) in withoutCharacter.Zip(freeSlots))
            placements.Add(ToPlacement(instance, layout.Slots[slotIndex]));

        return placements;

        static WindowPlacement ToPlacement(ClientInstanceInfo i, WindowLayoutSlot s) =>
            new(i.InstanceId, s.X, s.Y, s.Width, s.Height);
    }

    /// <summary>
    /// Tiles the given instances (already in launch order) across the primary work area.
    /// </summary>
    internal static List<WindowPlacement> ComputeAutoTiledPlacements(IReadOnlyList<ClientInstanceInfo> instances, AutoTileMode mode) {
        var placements = new List<WindowPlacement>();
        int count = instances.Count;
        if (count == 0) return placements;

        if (!WindowsApi.SystemParametersInfo(WindowsApi.SPI_GETWORKAREA, 0, out var workArea, 0)) {
            workArea.Left = 0;
            workArea.Top = 0;
            workArea.Right = WindowsApi.GetSystemMetrics(WindowsApi.SM_CXSCREEN);
            workArea.Bottom = WindowsApi.GetSystemMetrics(WindowsApi.SM_CYSCREEN);
        }

        int workLeft = workArea.Left;
        int workTop = workArea.Top;
        int screenW = workArea.Width;
        int screenH = workArea.Height;
        if (screenW <= 0) screenW = 1920;
        if (screenH <= 0) screenH = 1080;

        int cols, rows;
        if (mode == AutoTileMode.FourColumns) {
            // fixed 4 columns filling the whole area; rows grow as needed (8 clients → 4x2)
            cols = Math.Min(4, count);
            rows = (int)Math.Ceiling((double)count / cols);
        } else {
            cols = (int)Math.Ceiling(Math.Sqrt(count));
            rows = (int)Math.Ceiling((double)count / cols);
            if (count == 2) {
                cols = 2;
                rows = 1;
            }
        }

        int cellW = screenW / cols;
        int cellH = screenH / rows;

        int slotW = cellW;
        int slotH = cellH;

        if (mode == AutoTileMode.Grid16x9) {
            int targetH = (int)(cellW * (9f / 16f));
            if (targetH > cellH) {
                targetH = cellH;
                slotW = (int)(targetH * (16f / 9f));
            } else {
                slotH = targetH;
            }
        }

        for (int index = 0; index < count; index++) {
            int col = index % cols;
            int row = index / cols;
            placements.Add(new WindowPlacement(instances[index].InstanceId,
                workLeft + col * slotW, workTop + row * slotH, slotW, slotH));
        }

        return placements;
    }

    /// <summary>
    /// Moves and resizes the main game window, adjusting for DWM invisible drop-shadow borders.
    /// This ensures the visual placement matches the requested coordinates perfectly.
    /// </summary>
    internal void MoveAndResizeWindow(int x, int y, int width, int height) {
        var hwnd = Process.GetCurrentProcess().MainWindowHandle;

        // restore windows from maximize status before move resize / operations
        if (WindowsApi.IsZoomed(hwnd)) {
            WindowsApi.ShowWindow(hwnd, WindowsApi.ShowWindowCommand.SW_RESTORE);
        }

        if (WindowsApi.GetWindowRect(hwnd, out var windowRect) &&
            WindowsApi.DwmGetWindowAttribute(hwnd, WindowsApi.DWMWA_EXTENDED_FRAME_BOUNDS, out var frameRect, Marshal.SizeOf<WindowsApi.RECT>()) == 0) {

            var leftMargin = windowRect.Left - frameRect.Left;
            var topMargin = windowRect.Top - frameRect.Top;
            var rightMargin = windowRect.Right - frameRect.Right;
            var bottomMargin = windowRect.Bottom - frameRect.Bottom;

            x += leftMargin;
            y += topMargin;
            width += rightMargin - leftMargin;
            height += bottomMargin - topMargin;
        }

        WindowsApi.MoveWindow(hwnd, x, y, width, height, true);
    }

    /// <summary>
    /// Gets the visual bounds of the main game window, excluding DWM invisible drop-shadow borders.
    /// </summary>
    internal bool GetWindowVisualBounds(out WindowsApi.RECT rect) {
        var hwnd = Process.GetCurrentProcess().MainWindowHandle;

        if (!WindowsApi.GetWindowRect(hwnd, out rect)) {
            return false;
        }

        if (WindowsApi.DwmGetWindowAttribute(hwnd, WindowsApi.DWMWA_EXTENDED_FRAME_BOUNDS, out var frameRect, Marshal.SizeOf<WindowsApi.RECT>()) == 0) {
            rect = frameRect;
        }

        return true;
    }
}
