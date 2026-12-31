namespace MasterOfPuppets.Ipc;

public enum IpcMessageType {
    Hello = 1,
    Bye,
    Acknowledge,
    RunMacro,
    StopMacroExecution,
    StopAllExecution,
    PauseMacroExecution,
    ResumeMacroExecution,
    StopMovement,
    SyncConfiguration,
    RefreshCommands,
    ExecuteTextCommand,
    ExecuteActionCommand,
    ExecuteGeneralActionCommand,
    ExecuteItemCommand,
    ExecuteTargetMyTarget,
    ExecuteInteractWithMyTarget,
    ExecuteInteractWithTarget,
    ExecuteMoveToMyTarget,
    ExecuteStackOnMe,
    ExecuteToggleWalking,
    ExecuteTargetClear,
    ExecuteAbandonDuty,

    // broadcast
    EnqueueMacroActions,
    EnqueueCharacterMacroActions,
    EnqueueGroupMacroActions,

    // gearset
    ChangeGearset,
    RenameGearset,
    ReorderGearset,
    MoveGearsetToArmoury,
    MoveGearsetToInventory,

    // formation
    ExecuteFormation,
    ExecuteFormationMove,

    // peer data request (RequestEmoteList/EmoteList unused, kept so the values after them do not change)
    RequestEmoteList,
    EmoteList,
    RequestUnlockedState,
    UnlockedState,
    // unused since the presence moved to ZuneCommon.Peers; kept so the values after them do not change
    RequestCharacterData,
    CharacterData,

    // house
    EnterHouse,
    ExitHouse,
    MoveToFrontDoor,

    // key broadcast
    KeyboardBroadcastToggle,
    KeyboardInput,

    // party
    InviteToParty,
    DisbandParty,
    RequestPartyLeader,
    RequestInviteAllToParty,

    // teleport
    TeleportToWard,
    TravelToWorld,
    TeleportToEstate,

    //camera
    EnableCamHack,
    DisableCamHack,

    // render
    EnableRenderHack,
    DisableRenderHack,

    // game exit
    ExecuteLogout,
    ExecuteShutdown,

    //follow
    StartFollow,
    StopFollow,

    // window layouts
    ApplyWindowPlacements,
    RequestWindowInfo,
    WindowInfo,
    SetWindowTitle,
    SetWindowResize,

    // game settings
    SetGameSettingsObjectQuantity,
    SetGameSettingsAlwaysInput,
    ApplyGameSettingsProfile,
    SetFlagMapMarker,

    RidePillion,
    ExecuteUnequipGlasses,
    UpdateMacroVariables,

    // teleport
    TeleportToAethernet,

    // dalamud plugins / collections
    ExecutePluginCommandStaggered,

    // peers (PeerDisconnected unused since ZuneCommon.Peers; kept so the values after it do not change)
    PeerDisconnected,
    RequestInstanceInfo,
    InstanceInfo,

    // vfx
    EnableVfx,
    DisableVfx,

    // inn
    ExitInn,

    // formation generated on the fly (Auto Formation page)
    ExecuteAutoFormation,

    // window layout editor: big label over every client's window
    IdentifyWindows,

    // "don't show the changelog again", sent with or without Sync Clients (the config file is shared)
    ChangelogSeen,

    // fixed time and weather (Settings > Optimizations)
    EnableFixedWeather,
    DisableFixedWeather,

    // shop mirror: purchases made at an NPC by the client that has it on
    NpcPurchase,
    NpcShopClose,

    // one client leaves its party (Peer Monitor)
    LeaveParty,
}
