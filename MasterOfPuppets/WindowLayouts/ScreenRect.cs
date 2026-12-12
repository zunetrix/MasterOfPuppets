using System;
using System.Text.Json.Serialization;

namespace MasterOfPuppets.WindowLayouts;

/// <summary>A rectangle in screen pixels (a monitor, a work area, a window).</summary>
public sealed class ScreenRect {
    [JsonPropertyName("x")]
    public int X { get; set; }

    [JsonPropertyName("y")]
    public int Y { get; set; }

    [JsonPropertyName("width")]
    public int Width { get; set; }

    [JsonPropertyName("height")]
    public int Height { get; set; }

    public ScreenRect() { }

    public ScreenRect(int x, int y, int width, int height) {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    [JsonIgnore] public int Right => X + Width;
    [JsonIgnore] public int Bottom => Y + Height;

    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// <summary>Area shared with <paramref name="other"/>, 0 when they do not overlap.</summary>
    public long OverlapArea(ScreenRect other) {
        long w = Math.Min(Right, other.Right) - Math.Max(X, other.X);
        long h = Math.Min(Bottom, other.Bottom) - Math.Max(Y, other.Y);
        return w > 0 && h > 0 ? w * h : 0;
    }

    public bool SameAs(ScreenRect other) => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

    public ScreenRect Clone() => new(X, Y, Width, Height);

    public static ScreenRect Of(WindowLayoutSlot slot) => new(slot.X, slot.Y, slot.Width, slot.Height);

    public override string ToString() => $"{Width}x{Height} at {X},{Y}";
}

/// <summary>A monitor: its full area, the work area (without the taskbar) and whether it is the primary one.</summary>
public sealed record ScreenMonitor(ScreenRect Area, ScreenRect Work, bool Primary);
