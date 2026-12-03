using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

public enum ImUiCardStyle {
    /// <summary>Tinted background with a subtle border.</summary>
    Filled,
    /// <summary>Transparent background with a stronger border.</summary>
    Outlined
}

/// <summary>
/// Cards are child windows sized to their content (measured each frame, applied on the next one): the content
/// gets the card's inner width (width -1, wrapping and tables stop at the card padding) and cards nest freely.
/// Note: a child window starts a new ID scope, so open popups and draw them (BeginPopup) on the same side of the card.
/// </summary>
public static partial class ImUi {
    // TODO(ImGui 1.90+): Dalamud ships ImGui 1.88 (no ImGuiChildFlags). Once updated, begin the card with
    //   ImGuiChildFlags.Borders | ImGuiChildFlags.AutoResizeY | ImGuiChildFlags.AlwaysUseWindowPadding
    // (AlwaysUseWindowPadding moves from ImGuiWindowFlags to ImGuiChildFlags) and remove CardHeights / the height
    // measuring in EndCardChild. The public API (Card, CollapsibleCard) stays the same.
    // NoScrollWithMouse forwards the wheel to the window that holds the card
    private const ImGuiWindowFlags CardWindowFlags =
        ImGuiWindowFlags.AlwaysUseWindowPadding | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    private static float CardPaddingY => CardPadding * 0.8f;

    // content height of each card measured on the previous frame, keyed by ImGui id
    private static readonly Dictionary<uint, float> CardHeights = [];

    /// <summary>
    /// Rounded card. A visible title draws the header (tone-colored icon, title, muted trailing text on the right);
    /// "##id" alone draws a card without header.
    /// Usage: using (ImUi.Card("Title", FontAwesomeIcon.Cog)) { ... }
    /// </summary>
    public static CardScope Card(
        string title,
        FontAwesomeIcon icon = FontAwesomeIcon.None,
        ImUiTone tone = ImUiTone.Primary,
        string? trailing = null,
        ImUiCardStyle style = ImUiCardStyle.Filled) {
        var key = BeginCardChild(title, style, out var visible);

        var label = VisibleLabel(title);
        if (label.Length > 0) {
            if (icon != FontAwesomeIcon.None) {
                TextIcon(icon, ToneColor(tone));
                ImGui.SameLine(0, IconGap);
            }
            ImGui.TextUnformatted(label);

            if (trailing != null) {
                var width = ImGui.CalcTextSize(trailing).X;
                ImGui.SameLine(MathF.Max(ImGui.GetCursorPosX(), ImGui.GetContentRegionMax().X - width));
                TextMuted(trailing);
            }
            ImGui.Dummy(new Vector2(0, 2f * Scale));
        }

        return new CardScope(key, visible);
    }

    /// <summary>
    /// Card with a clickable header that folds its content; the open state is kept per id.
    /// Usage: using (var card = ImUi.CollapsibleCard("Title", FontAwesomeIcon.List)) { if (card.Open) { ... } }
    /// </summary>
    public static CollapsibleCardScope CollapsibleCard(
        string title,
        FontAwesomeIcon icon = FontAwesomeIcon.None,
        ImUiTone tone = ImUiTone.Primary,
        string? trailing = null,
        string? badge = null,
        ImUiTone badgeTone = ImUiTone.Default,
        bool defaultOpen = true,
        ImUiCardStyle style = ImUiCardStyle.Filled) {
        var stateId = ImGui.GetID(title);
        var open = GetOpenState(stateId, defaultOpen);
        var scope = CollapsibleCard(title, ref open, icon, tone, trailing, badge, badgeTone, style);
        SetOpenState(stateId, open);
        return scope;
    }

    /// <summary>
    /// <see cref="CollapsibleCard(string, FontAwesomeIcon, ImUiTone, string?, string?, ImUiTone, bool, ImUiCardStyle)"/>
    /// with the open state owned by the caller (e.g. saved in the configuration).
    /// </summary>
    public static CollapsibleCardScope CollapsibleCard(
        string title,
        ref bool open,
        FontAwesomeIcon icon = FontAwesomeIcon.None,
        ImUiTone tone = ImUiTone.Primary,
        string? trailing = null,
        string? badge = null,
        ImUiTone badgeTone = ImUiTone.Default,
        ImUiCardStyle style = ImUiCardStyle.Filled) {
        var key = BeginCardChild(title, style, out var visible);

        var drawList = ImGui.GetWindowDrawList();
        var windowPos = ImGui.GetWindowPos();
        var windowWidth = ImGui.GetWindowWidth();
        var padding = ImGui.GetStyle().WindowPadding;
        var min = ImGui.GetCursorScreenPos();
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var height = ImGui.GetFrameHeight();

        if (ImGui.InvisibleButton("##cardHeader", new Vector2(width, height))) open = !open;
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();

        // hover covers the whole header strip, padding included
        if (hovered || held) {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            var hoverMax = new Vector2(windowPos.X + windowWidth, min.Y + height + padding.Y * (open ? 0.5f : 1f));
            drawList.AddRectFilled(windowPos, hoverMax, U32(TextColor(held ? SurfaceHoverAlpha * 1.5f : SurfaceHoverAlpha)),
                Rounding, open ? ImDrawFlags.RoundCornersTop : ImDrawFlags.RoundCornersAll);
        }

        var textY = min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f;
        var x = min.X;

        var chevron = open ? FontAwesomeIcon.ChevronDown : FontAwesomeIcon.ChevronRight;
        var chevronWidth = CalcIconSize(FontAwesomeIcon.ChevronDown).X;
        DrawIcon(drawList, chevron, new Vector2(x, textY), U32(MutedTextColor));
        x += chevronWidth + IconGap;

        if (icon != FontAwesomeIcon.None) {
            DrawIcon(drawList, icon, new Vector2(x, textY), U32(ToneColor(tone)));
            x += CalcIconSize(icon).X + IconGap;
        }

        var label = VisibleLabel(title);
        drawList.AddText(new Vector2(x, textY), ImGui.GetColorU32(ImGuiCol.Text), label);
        x += ImGui.CalcTextSize(label).X + IconGap;

        if (badge != null) {
            var badgeSize = CalcBadgeSize(badge);
            DrawBadge(drawList, new Vector2(x, min.Y + (height - badgeSize.Y) * 0.5f), badge, ToneColor(badgeTone));
        }

        if (trailing != null) {
            var trailingWidth = ImGui.CalcTextSize(trailing).X;
            drawList.AddText(new Vector2(min.X + width - trailingWidth, textY), U32(MutedTextColor), trailing);
        }

        if (open) {
            var lineY = ImGui.GetCursorScreenPos().Y + 1f * Scale;
            drawList.AddLine(new Vector2(min.X, lineY), new Vector2(min.X + width, lineY), U32(TextColor(BorderAlpha)), 1f * Scale);
            ImGui.Dummy(new Vector2(0, 3f * Scale));
        }

        return new CollapsibleCardScope(key, visible, open);
    }

    private static uint BeginCardChild(string id, ImUiCardStyle style, out bool visible) {
        var key = ImGui.GetID(id);
        var padding = new Vector2(CardPadding, CardPaddingY);
        // first frame: header height, the measured height takes over on the next one
        var height = CardHeights.TryGetValue(key, out var measured) ? measured : ImGui.GetFrameHeight() + padding.Y * 2;
        var outlined = style == ImUiCardStyle.Outlined;
        // style is read when the child begins; popped right away so the content keeps the normal style
        using (ImRaii.PushColor(ImGuiCol.ChildBg, outlined ? Vector4.Zero : TextColor(SurfaceAlpha))
                   .Push(ImGuiCol.Border, TextColor(outlined ? BorderStrongAlpha : BorderAlpha)))
        using (ImRaii.PushStyle(ImGuiStyleVar.ChildRounding, Rounding)
                   .Push(ImGuiStyleVar.ChildBorderSize, 1f)
                   .Push(ImGuiStyleVar.WindowPadding, padding)) {
            visible = ImGui.BeginChild(id, new Vector2(0, MathF.Ceiling(height)), true, CardWindowFlags);
        }
        return key;
    }

    private static void EndCardChild(uint key, bool visible) {
        // cursor sits one item spacing below the last item
        var height = ImGui.GetCursorPosY() - ImGui.GetStyle().ItemSpacing.Y + CardPaddingY;
        ImGui.EndChild();
        if (!visible) return; // clipped: items were skipped, keep the last height
        if (CardHeights.Count > 1024) CardHeights.Clear();
        CardHeights[key] = MathF.Max(height, ImGui.GetFrameHeight());
    }

    private static string VisibleLabel(string label) {
        var index = label.IndexOf("##", StringComparison.Ordinal);
        return index < 0 ? label : label[..index];
    }

    public readonly struct CardScope(uint key, bool visible) : IDisposable {
        /// <summary>False when the card is clipped; drawing can be skipped.</summary>
        public bool Visible => visible;

        public void Dispose() => EndCardChild(key, visible);
    }

    public readonly struct CollapsibleCardScope(uint key, bool visible, bool open) : IDisposable {
        public bool Visible => visible;

        /// <summary>Whether the content should be drawn.</summary>
        public bool Open => open;

        public void Dispose() => EndCardChild(key, visible);
    }
}
