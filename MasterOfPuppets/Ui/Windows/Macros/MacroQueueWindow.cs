using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.ImGuiNotification;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Ipc;
using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

/// <summary>
/// The macro handler's three queues side by side (Macro, Loop, Broadcast): status, elapsed time, loop pass,
/// the /mopwait countdown, what is pending and the actions of the macro running now.
/// The top buttons act on every client (IPC); each column's buttons act on this client only.
/// </summary>
internal class MacroQueueWindow : ThemedWindow {
    private readonly IpcProvider _ipcProvider;
    private readonly MacroHandler _macroHandler;

    private static readonly MacroQueueKind[] Queues = [MacroQueueKind.Macro, MacroQueueKind.Loop, MacroQueueKind.Broadcast];

    // Last action index and macro seen per queue: the actions list scrolls to the running action only
    // when it changes, so it can be scrolled by hand while a macro runs.
    private readonly int[] _lastActionIndex = [-1, -1, -1];
    private readonly string?[] _lastMacroId = new string?[3];

    public MacroQueueWindow(IpcProvider ipcProvider, MacroHandler macroHandler) : base($"{Language.MacroQueueTitle}###MopMacroQueueWindow") {
        _ipcProvider = ipcProvider;
        _macroHandler = macroHandler;

        Size = ImGuiHelpers.ScaledVector2(820, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() {
        DrawAllClientsControls();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        var height = ImGui.GetContentRegionAvail().Y;
        using var table = ImRaii.Table("##MacroQueues", Queues.Length,
            ImGuiTableFlags.Resizable | ImGuiTableFlags.BordersInnerV, new Vector2(0, height));
        if (!table) return;

        foreach (var kind in Queues)
            ImGui.TableSetupColumn($"##{kind}", ImGuiTableColumnFlags.WidthStretch);

        ImGui.TableNextRow();
        foreach (var kind in Queues) {
            ImGui.TableNextColumn();
            using var id = ImRaii.PushId((int)kind);
            DrawQueue(_macroHandler.GetQueueSnapshot(kind));
        }
    }

    private void DrawAllClientsControls() {
        if (_macroHandler.IsPaused) {
            if (ImUi.IconButton(FontAwesomeIcon.Play, "##ResumeAll", "Resume every queue on all clients"))
                _ipcProvider.ResumeMacroExecution();
        } else {
            if (ImUi.IconButton(FontAwesomeIcon.Pause, "##PauseAll", "Pause every queue on all clients"))
                _ipcProvider.PauseMacroExecution();
        }

        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Stop, ImUiTone.Danger, "##StopAll", $"{Language.StopMacroExecutionBtn} (all clients)")) {
            _ipcProvider.StopMacroExecution();
            DalamudApi.ShowNotification("Macro execution queue stopped", NotificationType.Info, 3000);
        }

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("All clients");
    }

    private void DrawQueue(in MacroQueueSnapshot q) {
        // Title + status
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(Title(q.Kind));
        ImGui.SameLine();
        if (q.IsPaused)
            ImUi.StatusBadge("Paused", ImUiTone.Warning);
        else if (q.IsRunning)
            ImUi.StatusBadge("Running", ImUiTone.Success);
        else
            ImUi.StatusBadge("Idle", ImUiTone.Default);

        // This client's controls
        if (q.IsPaused) {
            if (ImUi.IconButton(FontAwesomeIcon.Play, "##Resume", "Resume this queue (this client)"))
                _macroHandler.ResumeQueue(q.Kind);
        } else {
            if (ImUi.IconButton(FontAwesomeIcon.Pause, "##Pause", "Pause this queue (this client)"))
                _macroHandler.PauseQueue(q.Kind);
        }
        ImGui.SameLine();
        if (ImUi.IconButtonStyled(FontAwesomeIcon.Stop, ImUiTone.Danger, "##Stop", "Stop this queue and clear what is pending (this client)"))
            _macroHandler.StopQueue(q.Kind);

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        DrawRunInfo(q);

        DrawWait(q);

        ImGui.Spacing();
        DrawPending(q);
        ImGui.Spacing();
        DrawActions(q);
    }

    private static void DrawRunInfo(in MacroQueueSnapshot q) {
        if (!q.IsRunning) {
            ImGui.TextDisabled("-");
            return;
        }

        var elapsed = q.StartedAtUtc is { } start ? DateTime.UtcNow - start : TimeSpan.Zero;
        var text = $"{(int)elapsed.TotalMinutes:00}:{elapsed.Seconds:00}";
        if (q.PassTotal is { } total)
            text += $"  ·  pass {q.Pass}/{total}";
        else if (q.Pass > 1)
            text += $"  ·  pass {q.Pass}";
        ImGui.TextDisabled(text);
    }

    private static void DrawWait(in MacroQueueSnapshot q) {
        if (q.WaitEndsAtUtc is not { } endsAt || q.WaitDuration <= TimeSpan.Zero) return;

        var remaining = endsAt - DateTime.UtcNow;
        if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
        var fraction = 1f - (float)(remaining.TotalSeconds / q.WaitDuration.TotalSeconds);
        ImUi.ProgressBarLabeled(fraction, $"waiting {remaining.TotalSeconds:0.0}s / {q.WaitDuration.TotalSeconds:0.##}s",
            Style.Colors.Green, height: 16f);
    }

    private static void DrawPending(in MacroQueueSnapshot q) {
        ImGui.TextDisabled($"Pending ({q.Pending.Length})");
        // Room for up to 4 entries, so the actions list keeps most of the height.
        var lines = Math.Clamp(q.Pending.Length, 1, 4);
        var listHeight = lines * ImGui.GetTextLineHeightWithSpacing() + ImGui.GetStyle().FramePadding.Y * 2;
        if (!ImGui.BeginListBox("##Pending", new Vector2(-1, listHeight))) return;

        if (q.Pending.Length == 0)
            ImGui.TextDisabled("-");
        for (var i = 0; i < q.Pending.Length; i++)
            ImGui.Selectable($"{DisplayName(q.Pending[i])}##p{i}");
        ImGui.EndListBox();
    }

    private void DrawActions(in MacroQueueSnapshot q) {
        var k = (int)q.Kind;
        ImGui.TextDisabled(q.IsRunning
            ? $"{DisplayName(q.CurrentMacroId!)}  [{Math.Max(q.ActionIndex + 1, 0)}/{q.Actions.Length}]"
            : "No macro running");

        if (!ImGui.BeginListBox("##Actions", new Vector2(-1, -1))) return;

        bool scrollToCurrent = q.ActionIndex != _lastActionIndex[k] || q.CurrentMacroId != _lastMacroId[k];
        _lastActionIndex[k] = q.ActionIndex;
        _lastMacroId[k] = q.CurrentMacroId;

        if (q.Actions.Length == 0)
            ImGui.TextDisabled("-");
        for (var i = 0; i < q.Actions.Length; i++) {
            bool isActive = i == q.ActionIndex;
            using (ImRaii.PushColor(ImGuiCol.Text, Style.Colors.Green, isActive))
                ImGui.Selectable($"{i + 1,3}  {q.Actions[i]}##a{i}", isActive);
            if (isActive && scrollToCurrent)
                ImGui.SetScrollHereY(0.5f);
        }
        ImGui.EndListBox();
    }

    private static string Title(MacroQueueKind kind) => kind switch {
        MacroQueueKind.Loop => "Loop Queue",
        MacroQueueKind.Broadcast => "Broadcast Queue",
        _ => "Macro Queue",
    };

    /// <summary>Readable names for the internal ids of commands that did not come from a saved macro.</summary>
    private static string DisplayName(string id) => id switch {
        "#mop-inline-macro" => "Broadcast (/mopbr)",
        "#mop-inline-macro-char" => "Broadcast to character (/mopbrc)",
        "#mop-inline-macro-group" => "Broadcast to group (/mopbrg)",
        "#mopbr-inline-macro" or "#mopbrn-inline-macro" or "#mopbrc-inline-macro" => "Chat sync",
        "#mop-help-try" => "Try it (Macro Commands)",
        _ when id.StartsWith('#') => id[1..],
        _ => id,
    };
}
