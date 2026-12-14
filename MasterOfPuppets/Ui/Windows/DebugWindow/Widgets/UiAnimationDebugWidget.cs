using System;
using System.Diagnostics;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using ZuneCommon.Ui.Anim;

namespace MasterOfPuppets.Debug;

/// <summary>Seasonal theme previewer: pick a theme, tune it, and watch its particle, vertex and time cost.</summary>
public sealed class UiAnimationDebugWidget : Widget {
    private ThemeScene _scene;
    private int _themeIndex;

    private float _intensity = 1f;
    private float _timeScale = 1f;
    private bool _paused;

    // Smoothed per-frame cost of the preview.
    private double _updateMs;
    private double _drawMs;
    private float _vertices;

    public UiAnimationDebugWidget() {
        // Open on today's theme, if any.
        var active = AnimationThemes.ActiveOn(DateOnly.FromDateTime(DateTime.Now));
        _themeIndex = active != null ? Array.IndexOf(AnimationThemes.All, active) : 0;
        _scene = new ThemeScene(AnimationThemes.All[_themeIndex]);
    }

    public override void OnHide() => _scene.Clear();

    public override void Draw() {
        DrawControls();
        ImGui.Spacing();
        DrawPreview();
    }

    private void DrawControls() {
        var theme = _scene.Theme;

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo("Theme", theme.Name)) {
            if (combo) {
                for (var i = 0; i < AnimationThemes.All.Length; i++) {
                    if (ImGui.Selectable(AnimationThemes.All[i].Name, i == _themeIndex) && i != _themeIndex) {
                        _themeIndex = i;
                        _scene = new ThemeScene(AnimationThemes.All[i]);
                    }
                }
            }
        }

        var today = DateOnly.FromDateTime(DateTime.Now);
        var (start, end) = theme.Period.ForYear(today.Year);
        ImGui.SameLine();
        ImGui.TextDisabled($"{theme.Period} ({start:dd'/'MM'/'yyyy} - {end:dd'/'MM'/'yyyy}), priority {theme.Priority}");
        ImGui.SameLine();
        ImGui.TextDisabled($"| today: {AnimationThemes.ActiveOn(today)?.Name ?? "none"}");

        ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
        ImGui.SliderFloat("Intensity", ref _intensity, 0.1f, ParticleEffectBase.MaxIntensity, "%.2f");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(150 * ImGuiHelpers.GlobalScale);
        ImGui.SliderFloat("Speed", ref _timeScale, 0f, 3f, "%.2fx");
        ImGui.SameLine();
        ImGui.Checkbox("Pause", ref _paused);

        if (ImGui.Button("Burst"))
            _scene.Burst();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Fire each effect's highlight now: a rocket, a confetti cannon, a lightning strike, a spider.");
        ImGui.SameLine();
        if (ImGui.Button("Restart"))
            _scene.Clear();

        // One checkbox per effect, wrapping to the available width.
        var avail = ImGui.GetContentRegionAvail().X;
        var x = 0f;
        foreach (var effect in _scene.Effects) {
            var label = effect.Count > 0 ? $"{effect.Name} ({effect.Count})###{effect.Name}" : $"{effect.Name}###{effect.Name}";
            var width = ImGui.CalcTextSize(label.AsSpan(0, label.IndexOf("###", StringComparison.Ordinal))).X + ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X * 3;
            if (x > 0f && x + width < avail)
                ImGui.SameLine();
            else
                x = 0f;
            x += width;

            var enabled = effect.Enabled;
            if (ImGui.Checkbox(label, ref enabled))
                effect.Enabled = enabled;
        }

        ImGui.TextDisabled($"particles {_scene.ParticleCount}   vertices {_vertices:0}   update {_updateMs:0.000} ms   draw {_drawMs:0.000} ms");
    }

    private void DrawPreview() {
        var height = Math.Max(ImGui.GetContentRegionAvail().Y, 260 * ImGuiHelpers.GlobalScale);
        using var child = ImRaii.Child("##AnimPreview", new Vector2(-1, height), true, ImGuiWindowFlags.NoScrollbar);
        if (!child)
            return;

        var origin = ImGui.GetWindowPos();
        var size = ImGui.GetWindowSize();

        _scene.Intensity = _intensity;
        _scene.TimeScale = _timeScale;
        _scene.Paused = _paused;

        var t0 = Stopwatch.GetTimestamp();
        _scene.Update(ImGui.GetIO().DeltaTime, size);
        var t1 = Stopwatch.GetTimestamp();

        // The scene goes first so the content below is drawn over it, as on a real page.
        var vtxBefore = ImGui.GetWindowDrawList().VtxBuffer.Size;
        _scene.Draw(origin, size);
        var vtxAfter = ImGui.GetWindowDrawList().VtxBuffer.Size;
        var t2 = Stopwatch.GetTimestamp();

        const double smoothing = 0.05;
        _updateMs += (Stopwatch.GetElapsedTime(t0, t1).TotalMilliseconds - _updateMs) * smoothing;
        _drawMs += (Stopwatch.GetElapsedTime(t1, t2).TotalMilliseconds - _drawMs) * smoothing;
        _vertices += (vtxAfter - vtxBefore - _vertices) * (float)smoothing;

        DrawSampleContent(size);
    }

    /// <summary>Stand-in page content, to judge readability over the animation.</summary>
    private static void DrawSampleContent(Vector2 size) {
        ImGui.SetCursorPos(new Vector2(ImGui.GetStyle().WindowPadding.X, size.Y * 0.32f));
        ImGui.TextUnformatted("Sample page content drawn over the scene.");
        ImGui.Button("Sample button");
        ImGui.SameLine();
        var check = true;
        ImGui.Checkbox("Sample option", ref check);
    }
}
