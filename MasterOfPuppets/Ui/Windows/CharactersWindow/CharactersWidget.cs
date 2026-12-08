using System.Collections.Generic;

using Dalamud.Interface.Utility.Raii;

using MasterOfPuppets.Resources;

namespace MasterOfPuppets;

internal partial class CharactersWidget : Widget {
    private readonly AutoLoginManager _autoLoginManager;
    private readonly Configuration _config;
    private readonly ConfigSync _configSync;
    private readonly MacroManager _macroManager;

    // Characters tab state
    private string _charSearchFilter = string.Empty;
    private string _addCharSelected = string.Empty;
    public HashSet<ulong> _copiedCids = new();

    // Groups tab state
    private string _editGroupName = string.Empty;
    private int _editGroupNameLastIndex = -1;
    private int _selectedCidGroupIndex { get; set; } = 0;
    private string _groupSearchFilter = string.Empty;
    private string _groupMembersFilter = string.Empty;
    private bool _groupMembersFirst;
    private string _newGroupName = string.Empty;
    private int _groupRenamingIdx = -1;
    private string _groupRenameBuffer = string.Empty;
    private bool _groupRenamingFocusPending;
    private float _groupLeftPanelWidth;

    public CharactersWidget(AutoLoginManager autoLoginManager, Configuration config, ConfigSync configSync, MacroManager macroManager) {
        _autoLoginManager = autoLoginManager;
        _config = config;
        _configSync = configSync;
        _macroManager = macroManager;
    }

    private bool IsValidGroup() {
        return _config.CidsGroups.IndexExists(_selectedCidGroupIndex) && _config.CidsGroups.Count > 0;
    }

    public override void Draw() {
        using var tabBar = ImRaii.TabBar($"{Language.SettingsGeneralTab}###CharactersManagerTabs");
        if (!tabBar) return;

        DrawCharactersTab();
        DrawCidsGroupsTab();
    }
}
