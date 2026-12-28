using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace MasterOfPuppets;

internal enum WorldClickResult {
    None,
    Picked,
    Cancelled,
}

/// <summary>
/// "Click in the world": a transparent full-screen window takes the click, so the game does not get it (it would
/// change the target). Draw it every frame while picking.
/// </summary>
internal static class WorldClickPicker {
    /// <param name="windowId">ImGui window id, unique across plugins ("##Mop...").</param>
    /// <param name="position">The ground under the mouse; null when there is none.</param>
    public static WorldClickResult Draw(string windowId, string hint, out Vector3? position) {
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;

        position = null;
        var result = WorldClickResult.None;
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(viewport.Pos);
        ImGui.SetNextWindowSize(viewport.Size);
        ImGui.SetNextWindowBgAlpha(0f);
        if (ImGui.Begin(windowId, flags)) {
            var mouse = ImGui.GetMousePos();
            var dl = ImGui.GetForegroundDrawList(viewport);
            var textPos = mouse + new Vector2(18f, 18f) * ImGuiHelpers.GlobalScale;
            dl.AddRectFilled(textPos - new Vector2(4, 2), textPos + ImGui.CalcTextSize(hint) + new Vector2(4, 2), 0xC0000000, 4f);
            dl.AddText(textPos, 0xFFFFFFFF, hint);

            var hovered = ImGui.IsWindowHovered();
            if (hovered && WorldPositionPicker.TryScreenToWorld(mouse, out var ground))
                position = ground;

            if (ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsKeyPressed(ImGuiKey.Escape))
                result = WorldClickResult.Cancelled;
            else if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                result = position.HasValue ? WorldClickResult.Picked : WorldClickResult.Cancelled;
        }
        ImGui.End();
        return result;
    }
}
