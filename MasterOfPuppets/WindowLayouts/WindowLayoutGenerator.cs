using System;
using System.Collections.Generic;

namespace MasterOfPuppets.WindowLayouts;

public enum WindowLayoutPattern {
    /// <summary>Windows side by side in a grid.</summary>
    Grid,
    /// <summary>Same size windows, each one offset from the previous.</summary>
    Cascade,
    /// <summary>One main window, the others reduced to thin bars below it.</summary>
    Titlebar,
}

/// <summary>Settings of the window layout generator.</summary>
public sealed class WindowLayoutGenSpec {
    public WindowLayoutPattern Pattern { get; set; } = WindowLayoutPattern.Grid;
    /// <summary>Grid: columns, 0 = automatic (about square).</summary>
    public int Columns { get; set; }
    /// <summary>Grid: keeps every window 16:9 instead of filling its cell.</summary>
    public bool KeepAspect { get; set; }
    /// <summary>Empty border inside the work area, in pixels.</summary>
    public int Margin { get; set; }
    /// <summary>Grid: space between windows, in pixels.</summary>
    public int Gap { get; set; }
    public int CascadeWidth { get; set; } = 1280;
    public int CascadeHeight { get; set; } = 720;
    public int CascadeOffsetX { get; set; } = 30;
    public int CascadeOffsetY { get; set; } = 30;
    public int MainWidth { get; set; } = 1280;
    public int MainHeight { get; set; } = 720;
    public int BarWidth { get; set; } = 640;
    public int BarHeight { get; set; } = 8;
}

/// <summary>Window rectangles for a pattern, in a monitor's work area.</summary>
public static class WindowLayoutGenerator {
    public const int MinWidth = 100, MinHeight = 60;

    public static List<ScreenRect> Generate(WindowLayoutGenSpec spec, ScreenRect work, int count) {
        var rects = new List<ScreenRect>();
        if (count <= 0) return rects;

        var margin = Math.Max(0, spec.Margin);
        var left = work.X + margin;
        var top = work.Y + margin;
        var width = Math.Max(MinWidth, work.Width - margin * 2);
        var height = Math.Max(MinHeight, work.Height - margin * 2);

        switch (spec.Pattern) {
            case WindowLayoutPattern.Grid: {
                int cols;
                if (spec.Columns > 0) {
                    cols = Math.Clamp(spec.Columns, 1, count);
                } else {
                    cols = count == 2 ? 2 : (int)Math.Ceiling(Math.Sqrt(count));
                }
                var rows = (int)Math.Ceiling((double)count / cols);
                var gap = Math.Max(0, spec.Gap);
                var cellW = Math.Max(1, (width - gap * (cols - 1)) / cols);
                var cellH = Math.Max(1, (height - gap * (rows - 1)) / rows);
                int slotW = cellW, slotH = cellH;
                if (spec.KeepAspect) {
                    var targetH = (int)(cellW * 9f / 16f);
                    if (targetH > cellH) slotW = (int)(cellH * 16f / 9f);
                    else slotH = targetH;
                }
                for (var i = 0; i < count; i++) {
                    var col = i % cols;
                    var row = i / cols;
                    rects.Add(new ScreenRect(left + col * (slotW + gap), top + row * (slotH + gap), slotW, slotH));
                }
                break;
            }
            case WindowLayoutPattern.Cascade:
                for (var i = 0; i < count; i++)
                    rects.Add(new ScreenRect(left + i * spec.CascadeOffsetX, top + i * spec.CascadeOffsetY,
                        Math.Max(MinWidth, spec.CascadeWidth), Math.Max(MinHeight, spec.CascadeHeight)));
                break;
            case WindowLayoutPattern.Titlebar:
                rects.Add(new ScreenRect(left, top, Math.Max(MinWidth, spec.MainWidth), Math.Max(MinHeight, spec.MainHeight)));
                for (var i = 1; i < count; i++)
                    rects.Add(new ScreenRect(left, top + spec.MainHeight + (i - 1) * spec.BarHeight,
                        Math.Max(MinWidth, spec.BarWidth), Math.Max(8, spec.BarHeight)));
                break;
        }
        return rects;
    }
}
