using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Bindings.ImGui;

namespace MasterOfPuppets;

public static partial class ImUi {
    public static bool EnumCombo<TEnum>(
        string label,
        ref TEnum @enum,
        ImGuiComboFlags flags = ImGuiComboFlags.None,
        bool showValue = false,
        string[]? toolTips = null,
        string[]? labelsOverride = null
    ) where TEnum : struct, Enum {
        var ret = false;
        var enumValues = Enum.GetValues<TEnum>();
        var enumIndex = Array.IndexOf(enumValues, @enum);

        // preview text
        string selectedValue = labelsOverride != null && enumIndex >= 0 && enumIndex < labelsOverride.Length
            ? labelsOverride[enumIndex]
            : (showValue
                ? $"{@enum} ({Convert.ChangeType(@enum, @enum.GetTypeCode())})"
                : @enum.ToString());

        if (ImGui.BeginCombo(label, selectedValue, flags)) {
            var values = enumValues;

            for (var i = 0; i < values.Length; i++) {
                try {
                    ImGui.PushID(i);

                    // Label
                    string itemLabel = labelsOverride != null && i < labelsOverride.Length
                        ? labelsOverride[i]
                        : (showValue
                            ? $"{values[i]} ({Convert.ChangeType(values[i], values[i].GetTypeCode())})"
                            : values[i].ToString());

                    if (ImGui.Selectable(itemLabel, values[i].Equals(@enum))) {
                        ret = true;
                        @enum = values[i];
                    }

                    // Tooltip
                    if (toolTips != null && i < toolTips.Length && toolTips[i] != null && ImGui.IsItemHovered()) {
                        ToolTip(toolTips[i]);
                    }

                    ImGui.PopID();
                } catch (Exception e) {
                    DalamudApi.PluginLog.Error(e.ToString());
                }
            }

            ImGui.EndCombo();
        }

        return ret;
    }

    public static T EnumRadioButtons<T>(T currentValue, string label = "", float itemWidth = 0) where T : Enum {
        var values = Enum.GetValues(typeof(T)).Cast<T>();
        var names = Enum.GetNames(typeof(T));
        var result = currentValue;

        if (!string.IsNullOrEmpty(label)) {
            ImGui.Text(label);
            ImGui.SameLine();
        }

        for (var i = 0; i < values.Count(); i++) {
            if (i > 0)
                ImGui.SameLine();

            if (itemWidth > 0)
                ImGui.SetNextItemWidth(itemWidth);

            if (ImGui.RadioButton(names[i], EqualityComparer<T>.Default.Equals(currentValue, values.ElementAt(i))))
                result = values.ElementAt(i);
        }
        return result;
    }

    public static bool EnumCheckboxes<T>(ref List<T> selectedValues, IEnumerable<T>? excludeValues = null) where T : Enum {
        var values = Enum.GetValues(typeof(T)).Cast<T>();
        var names = Enum.GetNames(typeof(T));
        var changed = false;

        for (var i = 0; i < values.Count(); i++) {
            var currentValue = values.ElementAt(i);
            if (excludeValues?.Contains(currentValue) == true)
                continue;

            var isSelected = selectedValues.Contains(currentValue);
            if (ImGui.Checkbox(names[i], ref isSelected)) {
                changed = true;
                if (isSelected)
                    selectedValues.Add(currentValue);
                else
                    selectedValues.Remove(currentValue);
            }
        }
        return changed;
    }
}
