using System;
using System.Numerics;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility.Raii;

namespace MasterOfPuppets;

public static partial class ImUi {
    /// <summary>Button of a <see cref="Dialog"/>. The dialog closes before <paramref name="OnClick"/> runs.</summary>
    public readonly record struct DialogButton(string Label, Action? OnClick = null, ImUiTone Tone = ImUiTone.Default);

    /// <summary>
    /// Modal message box: tone icon, wrapped message, buttons on the right.
    /// Keep one instance per window, call <see cref="Draw"/> every frame and <see cref="Show(string, string, DialogButton[])"/>
    /// from anywhere (inside cards too: the popup is opened from <see cref="Draw"/>, so both sit in the same ID scope).
    /// Enter presses the first button (unless it is <see cref="ImUiTone.Danger"/>), Escape and the close button the last one.
    /// </summary>
    public sealed class Dialog {
        private static readonly DialogButton[] OkButton = [new("OK")];

        private readonly string _id;
        private readonly float _minWidth;
        private string _title = string.Empty;
        private string _message = string.Empty;
        private ImUiTone _tone;
        private DialogButton[] _buttons = OkButton;
        private bool _openRequested;

        /// <param name="id">Unique id of the dialog in its window ("##name").</param>
        /// <param name="minWidth">Minimum width, unscaled.</param>
        public Dialog(string id, float minWidth = 320f) {
            _id = id;
            _minWidth = minWidth;
        }

        /// <summary>Whether the dialog is shown (or about to be).</summary>
        public bool IsOpen { get; private set; }

        /// <summary>Shows the dialog; without buttons a single "OK" closes it.</summary>
        public void Show(string title, string message, params DialogButton[] buttons) =>
            Show(title, message, ImUiTone.Default, buttons);

        /// <inheritdoc cref="Show(string, string, DialogButton[])"/>
        /// <param name="tone">Icon next to the message (none for <see cref="ImUiTone.Default"/>).</param>
        public void Show(string title, string message, ImUiTone tone, params DialogButton[] buttons) {
            _title = title;
            _message = message;
            _tone = tone;
            _buttons = buttons.Length > 0 ? buttons : OkButton;
            _openRequested = true;
            IsOpen = true;
        }

        /// <summary>Confirmation: <paramref name="confirmLabel"/> (in the tone color) runs <paramref name="onConfirm"/>, "Cancel" closes.</summary>
        public void Confirm(string title, string message, string confirmLabel, Action onConfirm, ImUiTone tone = ImUiTone.Warning) =>
            Show(title, message, tone, new DialogButton(confirmLabel, onConfirm, tone), new DialogButton("Cancel"));

        public void Draw() {
            var popupId = $"{_title}##{_id}";
            if (_openRequested) {
                ImGui.OpenPopup(popupId);
                _openRequested = false;
            }
            if (!IsOpen) return;

            ImGui.SetNextWindowPos(ImGui.GetMainViewport().GetCenter(), ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
            ImGui.SetNextWindowSizeConstraints(new Vector2(_minWidth * Scale, 0), new Vector2(float.MaxValue, float.MaxValue));

            var keepOpen = true;
            bool visible;
            using (ImRaii.PushColor(ImGuiCol.Border, TextColor(BorderStrongAlpha)))
            using (ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, new Vector2(CardPadding * 1.4f, CardPadding * 1.2f))
                       .Push(ImGuiStyleVar.PopupRounding, Rounding)
                       .Push(ImGuiStyleVar.PopupBorderSize, 1f)) {
                visible = ImGui.BeginPopupModal(popupId, ref keepOpen, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings);
            }
            if (!visible) {
                IsOpen = false;
                return;
            }

            DialogButton? pressed = null;
            try {
                DrawMessage();
                ImGui.Dummy(new Vector2(0, 4f * Scale));
                pressed = DrawButtons();

                // keys are ignored on the first frame: the key that opened the dialog must not answer it
                if (pressed == null && !ImGui.IsWindowAppearing()) {
                    var cancel = _buttons[^1];
                    if (!keepOpen || ImGui.IsKeyPressed(ImGuiKey.Escape))
                        pressed = cancel;
                    else if (_buttons[0].Tone != ImUiTone.Danger
                             && (ImGui.IsKeyPressed(ImGuiKey.Enter) || ImGui.IsKeyPressed(ImGuiKey.KeypadEnter)))
                        pressed = _buttons[0];
                }

                if (pressed != null) ImGui.CloseCurrentPopup();
            } finally {
                ImGui.EndPopup();
            }

            if (pressed is { } button) {
                IsOpen = false;
                button.OnClick?.Invoke();
            }
        }

        private void DrawMessage() {
            var icon = _tone switch {
                ImUiTone.Success => FontAwesomeIcon.CheckCircle,
                ImUiTone.Danger => FontAwesomeIcon.TimesCircle,
                ImUiTone.Warning => FontAwesomeIcon.ExclamationTriangle,
                ImUiTone.Info => FontAwesomeIcon.InfoCircle,
                ImUiTone.Primary => FontAwesomeIcon.QuestionCircle,
                _ => FontAwesomeIcon.None,
            };
            if (icon != FontAwesomeIcon.None) {
                TextIcon(icon, ToneColor(_tone));
                ImGui.SameLine(0, IconGap * 1.5f);
            }

            // explicit wrap width: an auto-resizing window has no width of its own to wrap at
            using (ImRaii.TextWrapPos(ImGui.GetCursorPosX() + 380f * Scale))
                ImGui.TextUnformatted(_message);
        }

        private DialogButton? DrawButtons() {
            var style = ImGui.GetStyle();
            var minButtonWidth = 80f * Scale;
            var total = 0f;
            foreach (var button in _buttons)
                total += MathF.Max(minButtonWidth, ImGui.CalcTextSize(VisibleLabel(button.Label)).X + style.FramePadding.X * 4);
            total += style.ItemSpacing.X * (_buttons.Length - 1);

            // right-aligned
            var right = ImGui.GetWindowContentRegionMax().X;
            ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), right - total));

            DialogButton? pressed = null;
            for (var i = 0; i < _buttons.Length; i++) {
                var button = _buttons[i];
                var width = MathF.Max(minButtonWidth, ImGui.CalcTextSize(VisibleLabel(button.Label)).X + style.FramePadding.X * 4);
                if (i > 0) ImGui.SameLine();
                if (ButtonStyled($"{button.Label}##dialogButton{i}", button.Tone, new Vector2(width, 0)))
                    pressed = button;
            }
            return pressed;
        }
    }
}
