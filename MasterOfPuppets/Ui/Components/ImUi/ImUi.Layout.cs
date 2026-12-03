using System;
using System.Collections.Generic;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

public static partial class ImUi {
    // ------------------------
    // REGION HELPERS
    // ------------------------
    // TODO(ImGui 1.90+): GetContentRegionMax / GetWindowContentRegionMin/Max are obsolete; rewrite these helpers
    // (and the GroupPanel) with GetContentRegionAvail + GetCursorScreenPos.
    public static float GetWindowContentRegionWidth() => ImGui.GetWindowContentRegionMax().X - ImGui.GetWindowContentRegionMin().X;

    public static float GetWindowContentRegionHeight() => ImGui.GetWindowContentRegionMax().Y - ImGui.GetWindowContentRegionMin().Y;

    public static Vector2 GetWindowContentRegion() => ImGui.GetWindowContentRegionMax() - ImGui.GetWindowContentRegionMin();

    /// <summary>
    /// Returns the screen position of the text at `textPos` in `text` assuming it was drawn in
    /// an InputTextMultiline
    /// </summary>
    // TODO(ImGui 1.92): new font system, io.FontGlobalScale becomes style.FontScaleMain; review GetCharAdvance scaling.
    public static Vector2 InputTextCalcText2dPos(string text, int textPos) {
        var font = ImGui.GetFont();
        var fontScale = ImGui.GetIO().FontGlobalScale;
        float lineHeight = ImGui.GetFontSize();

        Vector2 textSize = new Vector2(0, 0);
        float lineWidth = 0.0f;

        int sIndex = 0;
        while (sIndex < textPos && sIndex < text.Length) {
            char c = text[sIndex];
            sIndex += 1;
            if (c == '\n') {
                textSize.X = 0;
                textSize.Y += lineHeight;
                lineWidth = 0.0f;
                continue;
            }
            if (c == '\r')
                continue;

            // ImGui.NET doesn't allow us to pass 32-bit wchar like the native implementation does, so instead
            // we need to account for surrogate pairs ourselves or the width gets misaligned
            // 0xE0F0 0x00BB   0xE0F00BB
            float charWidth = font.GetCharAdvance((ushort)c) * fontScale;
            lineWidth += charWidth;
        }

        if (textSize.X < lineWidth)
            textSize.X = lineWidth;

        return textSize;
    }

    // ------------------------
    // GROUP PANEL
    // https://github.com/ocornut/imgui/issues/1496#issuecomment-655048353
    // Bordered frame with the label set into its top edge. For new screens prefer Card.
    // ------------------------
    private static readonly Stack<(Vector2 Min, Vector2 Max)> GroupPanelLabelStack = new();

    /// <summary>
    /// Width left for items inside a group panel. GetContentRegionAvail and width -1 ignore the panel's right margin,
    /// so items sized with them push the panel past the window edge.
    /// </summary>
    public static float GroupPanelAvailableWidth => ImGui.GetContentRegionAvail().X - ImGui.GetFontSize() * 0.5f;

    /// <summary>Usage: using (ImUi.GroupPanel("My Panel")) { ... }</summary>
    public static GroupPanelScope GroupPanel(string name) {
        BeginGroupPanel(name, -Vector2.One);
        return new GroupPanelScope();
    }

    /// <summary>Usage: using (ImUi.GroupPanel("My Panel", new Vector2(100, 50))) { ... }</summary>
    public static GroupPanelScope GroupPanel(string name, Vector2 size) {
        BeginGroupPanel(name, size);
        return new GroupPanelScope();
    }

    private static void BeginGroupPanel(string name, Vector2 size) {
        ImGui.BeginGroup();
        var itemSpacing = ImGui.GetStyle().ItemSpacing;

        using var style = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero).Push(ImGuiStyleVar.ItemSpacing, Vector2.Zero);
        var frameHeight = ImGui.GetFrameHeight();
        ImGui.BeginGroup();

        var effectiveWidth = size.X < 0.0f ? GetWindowContentRegionWidth() : size.X;
        ImGui.Dummy(new Vector2(effectiveWidth, 0.0f));

        ImGui.Dummy(new Vector2(frameHeight * 0.5f, 0.0f));
        ImGui.SameLine(0.0f, 0.0f);
        ImGui.BeginGroup();
        ImGui.Dummy(new Vector2(frameHeight * 0.5f, 0.0f));
        ImGui.SameLine(0.0f, 0.0f);
        ImGui.Text(name);
        var labelMin = ImGui.GetItemRectMin();
        var labelMax = ImGui.GetItemRectMax();
        ImGui.SameLine(0.0f, 0.0f);
        ImGui.Dummy(new Vector2(0.0f, frameHeight + itemSpacing.Y));
        ImGui.BeginGroup();

        var itemWidth = ImGui.CalcItemWidth();
        ImGui.PushItemWidth(Math.Max(0.0f, itemWidth - frameHeight));

        GroupPanelLabelStack.Push((labelMin, labelMax));

        ImGui.PushTextWrapPos(ImGui.GetContentRegionMax().X);
    }

    private static void EndGroupPanel() {
        ImGui.PopTextWrapPos();
        ImGui.PopItemWidth();

        var itemSpacing = ImGui.GetStyle().ItemSpacing;

        using var style = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, Vector2.Zero).Push(ImGuiStyleVar.ItemSpacing, Vector2.Zero);

        var frameHeight = ImGui.GetFrameHeight();

        ImGui.EndGroup();
        ImGui.EndGroup();

        ImGui.SameLine(0.0f, 0.0f);
        ImGui.Dummy(new Vector2(frameHeight * 0.5f, 0.0f));
        ImGui.Dummy(new Vector2(0.0f, frameHeight - frameHeight * 0.5f - itemSpacing.Y));

        ImGui.EndGroup();

        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();

        var (labelMin, labelMax) = GroupPanelLabelStack.Pop();

        var halfFrame = new Vector2(frameHeight * 0.25f, frameHeight) * 0.5f;
        var frameMin = itemMin + halfFrame;
        var frameMax = itemMax - new Vector2(halfFrame.X, 0.0f);
        labelMin.X -= itemSpacing.X;
        labelMax.X += itemSpacing.X;
        const float FLT_MAX = float.MaxValue;
        for (int i = 0; i < 4; ++i) {
            switch (i) {
                // left half-plane
                case 0: ImGui.PushClipRect(new Vector2(-FLT_MAX, -FLT_MAX), new Vector2(labelMin.X, FLT_MAX), true); break;
                // right half-plane
                case 1: ImGui.PushClipRect(new Vector2(labelMax.X, -FLT_MAX), new Vector2(FLT_MAX, FLT_MAX), true); break;
                // top
                case 2: ImGui.PushClipRect(new Vector2(labelMin.X, -FLT_MAX), new Vector2(labelMax.X, labelMin.Y), true); break;
                // bottom
                case 3: ImGui.PushClipRect(new Vector2(labelMin.X, labelMax.Y), new Vector2(labelMax.X, FLT_MAX), true); break;
            }

            ImGui.GetWindowDrawList().AddRect(frameMin, frameMax, ImGui.GetColorU32(ImGuiCol.Border), halfFrame.X);

            ImGui.PopClipRect();
        }

        ImGui.Dummy(Vector2.Zero);

        ImGui.EndGroup();
    }

    public readonly struct GroupPanelScope : IDisposable {
        public void Dispose() => EndGroupPanel();
    }
}
