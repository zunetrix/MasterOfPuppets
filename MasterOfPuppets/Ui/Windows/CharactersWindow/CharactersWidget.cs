using System.Collections.Generic;

using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Extensions;
using MasterOfPuppets.Resources;
using MasterOfPuppets.Util.ImGuiExt;

namespace MasterOfPuppets;

public partial class CharactersWidget : Widget {
    private Plugin Plugin { get; }

    // Characters tab state
    private string _charSearchFilter = string.Empty;
    private string _addCharSelected = string.Empty;
    private readonly ImGuiComboSearch _addCharCombo = new();
    public HashSet<ulong> _copiedCids = new();

    // Groups tab state
    private string _editGroupName = string.Empty;
    private int _editGroupNameLastIndex = -1;
    private int _selectedCidGroupIndex { get; set; } = 0;
    private string _groupSearchFilter = string.Empty;
    private string _newGroupName = string.Empty;
    private int _groupRenamingIdx = -1;
    private string _groupRenameBuffer = string.Empty;
    private bool _groupRenamingFocusPending;
    private float _groupLeftPanelWidth;

    internal CharactersWidget(Plugin plugin) {
        Plugin = plugin;
    }

    private bool IsValidGroup() {
        return Plugin.Config.CidsGroups.IndexExists(_selectedCidGroupIndex) && Plugin.Config.CidsGroups.Count > 0;
    }

    public override void Draw() {
        using var tabBar = ImRaii.TabBar($"{Language.SettingsGeneralTab}###CharactersManagerTabs");
        if (!tabBar) return;

        DrawCharactersTab();
        DrawCidsGroupsTab();
    }
}
