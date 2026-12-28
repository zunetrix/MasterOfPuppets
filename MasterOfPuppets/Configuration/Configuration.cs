using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using Dalamud.Configuration;
using Dalamud.Game.Text;
using Dalamud.Plugin;

using MasterOfPuppets.Formations;
using MasterOfPuppets.WindowLayouts;

using ZuneCommon.Ui.Anim;

namespace MasterOfPuppets;

internal class Configuration : IPluginConfiguration, IDetachedPageStore, IEditableThemeStore {
    public int Version { get; set; } = 1;
    public event Action? OnConfigurationChanged;

    private IDalamudPluginInterface PluginInterface { get; set; } = null;

    public bool SyncClients { get; set; } = true;
    /// <summary>Peer heartbeat in seconds, 0 = off (presence sent only on login, change and ping).</summary>
    public int PeerHeartbeatSeconds { get; set; } = 0;
    /// <summary>Peer Monitor: ping every N seconds while the page is open, 0 = off.</summary>
    public int PeerMonitorAutoPingSeconds { get; set; } = 0;
    // individual account Config file
    public bool SaveConfigAfterSync { get; set; } = false;

    // Macros
    public List<Macro> Macros { get; set; } = new();
    public List<Character> Characters { get; set; } = new();
    public List<CidGroup> CidsGroups { get; set; } = new();
    public List<Formation> Formations { get; set; } = new();
    /// <summary>Auto Formation page state and presets: used only by the client that executes, so not synced.</summary>
    public AutoFormationSettings AutoFormation { get; set; } = new();
    public List<WindowLayout> WindowLayouts { get; set; } = new();
    public List<GameSettingsProfile> GameSettingsProfiles { get; set; } = new();
    /// <summary>Bars of buttons (ZuneCommon bars module), the same on every client; see <see cref="MasterOfPuppets.Bars.MopBars"/>.</summary>
    public List<BarConfig> Bars { get; set; } = new();
    public HashSet<string> GameSettingsProfileKeys { get; set; } = new(StringComparer.OrdinalIgnoreCase) {
        "Refreshrate",
        "Fps",
        "FPSInActive",
        "AntiAliasing",
        "CharaLight",
        "TextureFilterQuality",
        "TextureAnisotropicQuality",
        "SSAO",
        "Glare",
        "DistortionWater",
        "DepthOfField",
        "RadialBlur",
        "Vignetting",
        "GrassQuality",
        "TranslucentQuality",
        "ShadowVisibilityType",
        "ShadowSoftShadowType",
        "ShadowTextureSizeType",
        "ShadowCascadeCountType",
        "LodType",
        "StreamingType",
        "GeneralQuality",
        "OcclusionCulling",
        "ShadowLOD",
        "PhysicsType",
        "MapResolution",
        "ShadowVisibilityTypeSelf",
        "ShadowVisibilityTypeParty",
        "ShadowVisibilityTypeOther",
        "ShadowVisibilityTypeEnemy",
        "PhysicsTypeSelf",
        "PhysicsTypeParty",
        "PhysicsTypeOther",
        "PhysicsTypeEnemy",
        "ReflectionType",
        "IsSoundDisable",
        "IsSoundAlways",
        "IsSoundBgmAlways",
        "IsSoundSeAlways",
        "IsSoundVoiceAlways",
        "IsSoundSystemAlways",
        "IsSoundEnvAlways",
        "IsSoundPerformAlways",
        "AlwaysInput",
        "PadMode",
        "EnablePsFunction",
        "WaterWet",
        "DisplayObjectLimitType",
        "WindowDispNum",
        "AntiAliasing_DX11",
        "TextureFilterQuality_DX11",
        "TextureAnisotropicQuality_DX11",
        "SSAO_DX11",
        "Glare_DX11",
        "DistortionWater_DX11",
        "DepthOfField_DX11",
        "RadialBlur_DX11",
        "Vignetting_DX11",
        "GrassQuality_DX11",
        "TranslucentQuality_DX11",
        "ShadowSoftShadowType_DX11",
        "ShadowTextureSizeType_DX11",
        "ShadowCascadeCountType_DX11",
        "LodType_DX11",
        "OcclusionCulling_DX11",
        "ShadowLOD_DX11",
        "MapResolution_DX11",
        "ShadowVisibilityTypeSelf_DX11",
        "ShadowVisibilityTypeParty_DX11",
        "ShadowVisibilityTypeOther_DX11",
        "ShadowVisibilityTypeEnemy_DX11",
        "PhysicsTypeSelf_DX11",
        "PhysicsTypeParty_DX11",
        "PhysicsTypeOther_DX11",
        "PhysicsTypeEnemy_DX11",
        "ReflectionType_DX11",
        "WaterWet_DX11",
        "ParallaxOcclusion_DX11",
        "Tessellation_DX11",
        "GlareRepresentation_DX11",
        "DynamicRezoThreshold",
        "GraphicsRezoScale",
        "GraphicsRezoUpscaleType",
        "GrassEnableDynamicInterference",
        "ShadowBgLOD",
        "TextureRezoType",
        "ShadowLightValidType",
        "DynamicRezoEnableCutScene",
        "AutoAfkSwitchingTime",
        "DisplayObjectLimitType2",
        "DisplayHouseIndoorPcLimitType",
        "FPSDownAFK",
        "IdlingCameraAFK",
        "CameraZoom",
        "Is3DAudio",
        "BattleEffect",
        "BGEffect",
        "FellowshipShowNewNotice",
        "CutsceneMovieOpening",
        "SoundMaster",
        "SoundBgm",
        "SoundSe",
        "SoundVoice",
        "SoundEnv",
        "SoundSystem",
        "SoundPerform",
        "SoundPlayer",
        "SoundParty",
        "SoundOther",
        "IsSndMaster",
        "IsSndBgm",
        "IsSndSe",
        "IsSndVoice",
        "IsSndEnv",
        "IsSndSystem",
        "IsSndPerform",
        "SoundDolby",
        "SoundMicpos",
        "SoundChocobo",
        "SoundFieldBattle",
        "SoundCfTimeCount",
        "SoundHousing",
        "SoundEqualizerType",
        "CameraProductionOfAction",
        "FPSCameraInterpolationType",
        "FPSCameraVerticalInterpolation",
        "LegacyCameraCorrectionFix",
        "LegacyCameraType",
        "EventCameraAutoControl",
        "CameraLookBlinkType",
        "EgiMirageTypeGaruda",
        "EgiMirageTypeTitan",
        "EgiMirageTypeIfrit",
        "BahamutSize",
        "PetMirageTypeCarbuncleSupport",
        "PhoenixSize",
        "GarudaSize",
        "TitanSize",
        "IfritSize",
        "SolBahamutSize",
        "PetMirageTypeFairy",
        "TimeMode",
        "Time12",
        "TimeEorzea",
        "TimeLocal",
        "TimeServer",
        // "AutoFaceTargetOnAction",
    };

    public double DelayBetweenActions { get; set; } = 0.5;
    public List<string> GlobalDelayExcludedCommands { get; set; } = new();
    public bool AutoSaveMacro { get; set; } = false;
    public string MacroExportPath { get; set; } = DalamudApi.PluginInterface.ConfigDirectory.FullName ?? string.Empty;
    public MacroImportMode MacroImportMode { get; set; } = MacroImportMode.AppendAll;
    public MacroImportMode FormationImportMode { get; set; } = MacroImportMode.AppendAll;
    public bool IncludeBardToolboxCharactersOnFormationImport { get; set; } = true;
    public bool BackupBeforeFormationImport { get; set; } = true;
    public float FormationMovePrecision { get; set; } = 0.1f;
    public bool IncludeCidOnExport { get; set; } = false;
    public bool IncludeCidOnImport { get; set; } = true;
    public bool BackupBeforeImport { get; set; } = true;
    /// <summary>Macro backups kept in the config folder; older ones are deleted after each backup. 0 keeps all.</summary>
    public int MacroBackupKeep { get; set; } = 20;

    public Dictionary<string, List<string>> EnabledCommandAliases { get; set; } = new();
    // commandKey → { defaultAlias → customAlias }
    public Dictionary<string, Dictionary<string, string>> CustomAliasNames { get; set; } = new();

    // Chat commands
    public bool UseChatSync { get; set; } = false;
    public HashSet<XivChatType> ListenedChatTypes { get; set; } = new();
    public bool UseChatCommandSenderWhitelist { get; set; } = false;
    public List<string> ChatCommandSenderWhitelist { get; set; } = new();
    public string DefaultChatSyncPrefix { get; set; } = "/p";

    // Remote Control
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool RemoteControlEnabled { get; set; } = false;
    public int RemoteControlPort { get; set; } = 4782;
    public string RemoteControlToken { get; set; } = string.Empty;
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool TunnelEnabled { get; set; } = false;
    public string TunnelCommand { get; set; } = string.Empty;

    // Remote Control - Client mode
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool RemoteControlClientEnabled { get; set; } = false;
    public string RemoteControlClientUrl { get; set; } = string.Empty;
    public string RemoteControlClientToken { get; set; } = string.Empty;
    public RemoteControl.PublicBoardConfig PublicBoard { get; set; } = new();

    // General
    public bool MultiboxEnabled { get; set; } = false;
    public bool KeyboardBroadcastEnabled { get; set; } = true;
    public bool AutoAcceptPartyInvite { get; set; } = false;
    public bool AutoAcceptPartyInviteOnlyFromCharacters { get; set; } = false;
    public bool AutoAcceptTeleport { get; set; } = false;
    // Performance mode: give back what the game disables while playing an instrument. Only for the client being played:
    // not saved, because every
    // client loads the same config file (NoSync alone would turn it on for all of them)
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool PerformanceChatMenu { get; set; } = false;
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool PerformanceTarget { get; set; } = false;
    [NoSync]
    [Newtonsoft.Json.JsonIgnore]
    public bool PerformanceNameplates { get; set; } = false;
    public HashSet<int> KeyboardBroadcastIgnoredKeys { get; set; } = new();
    public bool ShowServerBarEntry { get; set; } = false;
    public bool ShowCharacterNameInWindowTitle { get; set; } = true;
    public bool AllowFreeGameWindowResize { get; set; } = true;
    // Login / logout macros: own definitions, not entries of Macros
    public const string OnLoginMacroName = "On Login";
    public bool RunLoginMacro { get; set; } = false;
    public Macro OnLoginMacro { get; set; } = new() { Name = OnLoginMacroName };
    /// <summary>Legacy: name of an entry of <see cref="Macros"/> run on login. Copied into <see cref="OnLoginMacro"/> by <see cref="MigrateLoginMacro"/>.</summary>
    [Obsolete("Replaced by OnLoginMacro (1.15.0.261). Kept only for MigrateLoginMacro: remove both together.")]
    public string LoginMacro { get; set; } = string.Empty;

    // Disconnect recovery: keep the client open on lobby/connection errors and optionally log back in
    public bool PreventClientCloseOnError { get; set; } = false;
    public bool AutoReloginOnDisconnect { get; set; } = false;          // lobby errors intercepted by the hook (needs PreventClientCloseOnError)
    public bool AutoReloginOnGameDisconnect { get; set; } = false;      // in-game connection loss (Logout type 2, e.g. code 90002)
    public int ReloginDelaySeconds { get; set; } = 5;
    public int ReloginRandomDelaySeconds { get; set; } = 10;
    public int ReloginMaxAttempts { get; set; } = 3;

    // What's new window: changelog version the user chose not to see again
    public string LastSeenChangelogVersion { get; set; } = string.Empty;

    // Interface
    public List<MainMenuItemConfig> MainMenuItems { get; set; } = new();
    public bool OpenOnStartup { get; set; } = false;
    public bool OpenOnLogin { get; set; } = false;
    public bool AllowMovement { get; set; } = true;
    public bool AllowResize { get; set; } = true;
    public bool ShowSettingsButton { get; set; } = true;
    public bool AllowCloseWithEscape { get; set; } = false;
    // Seasonal animations in the main window (synced: turned off on one client, off on all)
    public SeasonalAnimationSettings SeasonalAnimations { get; set; } = new();
    public List<string> DetachedPages { get; set; } = new();
    ICollection<string> IDetachedPageStore.DetachedPages => DetachedPages;
    public bool ShowPanelMacroTags { get; set; } = true;
    // Macro editor side panels (this client's layout)
    public float MacroEditorCommandsWidth { get; set; } = 190f;
    public bool MacroEditorCommandsCollapsed { get; set; } = false;
    public float MacroEditorDetailsWidth { get; set; } = 300f;
    public bool MacroEditorDetailsCollapsed { get; set; } = false;
    // Formation editor side panels (this client's layout)
    public EditorPanelLayout FormationEditorLayout { get; set; } = new();
    // Window layout editor side panels (this client's layout)
    public EditorPanelLayout WindowLayoutEditorLayout { get; set; } = new() { ListWidth = 240f, DetailsWidth = 320f };
    public float ActionIconSize { get; set; } = 48;
    public uint PreferredMultiRiderMountId { get; set; } = 0;
    public bool ShowGearsetItemColumns { get; set; } = true;
    // collapsed sections of the Commands page (synced across clients)
    public HashSet<string> CollapsedCommandSections { get; set; } = new();

    // Aetheryte travel overlay
    public bool ShowAetheryteOverlay { get; set; } = true;
    public bool AetheryteOverlayShowAethernet { get; set; } = true;
    public bool AetheryteOverlayShowResidential { get; set; } = true;
    public bool AetheryteOverlayShowWorldVisit { get; set; } = true;
    public AetheryteOverlayDock AetheryteOverlayDock { get; set; } = AetheryteOverlayDock.Left;
    public float AetheryteOverlayOffsetY { get; set; } = 0f; // fraction of screen height from the middle (-0.5 .. 0.5)
    public bool AetheryteOverlayIconsOnly { get; set; } = true;
    public bool AetheryteOverlayNativeMapPreview { get; set; } = false; // opens TelepotTown with the Aethernet submenu, hover moves its map

    // Housing entrance overlay
    public bool ShowHousingOverlay { get; set; } = true;
    public AetheryteOverlayDock HousingOverlayDock { get; set; } = AetheryteOverlayDock.Left;
    public float HousingOverlayOffsetY { get; set; } = 0f; // fraction of screen height from the middle (-0.5 .. 0.5)
    public bool HousingOverlayIconsOnly { get; set; } = true;
    public float HousingOverlayRange { get; set; } = 5f; // max 5 from the door
    public bool HousingOverlayShowAnywhereInside { get; set; } = false;
    public bool HousingOverlayShowInnExit { get; set; } = true;

    // NPC target overlay
    public bool ShowTargetOverlay { get; set; } = true;
    public bool TargetOverlayShowObjects { get; set; } = false; // event objects too (doors, aetherytes, chests...)
    public AetheryteOverlayDock TargetOverlayDock { get; set; } = AetheryteOverlayDock.Right;
    public float TargetOverlayOffsetY { get; set; } = 0f; // fraction of screen height from the middle (-0.5 .. 0.5)
    public bool TargetOverlayIconsOnly { get; set; } = true;

    // VFX block list
    public List<string> BlockedVfxPaths { get; set; } = new();

    // Fixed weather (Settings > Optimizations): values shared by every client, each client turns it on
    public bool FixedTimeEnabled { get; set; } = true;
    public int FixedTimeSeconds { get; set; } = GameWeatherManager.DefaultTimeSeconds;
    public int FixedWeatherId { get; set; } = GameWeatherManager.ClearSkiesWeatherId; // 0 = keep the real weather

    // Theme
    public string SelectedThemeId { get; set; } = ThemeManager.DefaultThemeId;
    public List<UiTheme> CustomThemes { get; set; } = new();
    IReadOnlyList<UiTheme> IThemeStore.CustomThemes => CustomThemes;
    IList<UiTheme> IEditableThemeStore.CustomThemes => CustomThemes;

    // Client Launcher
    public string XivLauncherPath { get; set; } = XivLauncherManager.GetDefaultLauncherPath();
    public int XivLaunchDelaySeconds { get; set; } = 20;
    public List<XivLaunchEntry> XivLaunchEntries { get; set; } = new();

    // Movement
    /// <summary>
    /// Every move goes through <see cref="Movement.MovementEngine"/>. Off = the two previous systems, to compare them
    /// in the Debug window; remove it together with them.
    /// </summary>
    public bool UseMovementEngine { get; set; } = true;
    [Newtonsoft.Json.JsonIgnore]
    public bool AlignCameraToMovement { get; set; } = true;
    [Newtonsoft.Json.JsonIgnore]
    public float AlignCameraHeight { get; set; } = -15;
    [Newtonsoft.Json.JsonIgnore]
    public float StuckTolerance { get; set; } = 0.05f;
    [Newtonsoft.Json.JsonIgnore]
    public bool StopOnStuck { get; set; } = false;
    [Newtonsoft.Json.JsonIgnore]
    public bool RetryOnStuck { get; set; } = false;
    [Newtonsoft.Json.JsonIgnore]
    public int StuckTimeoutMs { get; set; } = 500;
    [Newtonsoft.Json.JsonIgnore]
    public bool CancelMoveOnUserInput { get; set; } = false;

    public void Initialize(IDalamudPluginInterface pluginInterface) {
        PluginInterface = pluginInterface;
    }

    private readonly object _saveLock = new();
    private Task _saveChain = Task.CompletedTask;
    private bool _saveQueued;

    /// <summary>
    /// Saves on the thread pool, so a UI or IPC handler does not wait for the disk. Saves run one at a time;
    /// calls made while one is still queued are folded into it. Failures are logged.
    /// <see cref="FlushSave"/> waits for the pending save.
    /// </summary>
    public void Save() {
        OnConfigurationChanged?.Invoke();

        lock (_saveLock) {
            // the queued save has not serialized yet: it will include this change
            if (_saveQueued) return;
            _saveQueued = true;
            _saveChain = _saveChain.ContinueWith(_ => WriteQueuedSave(), TaskScheduler.Default);
        }
    }

    /// <summary>Waits for the pending background save, if any. Call before the plugin unloads.</summary>
    public void FlushSave() {
        Task pending;
        lock (_saveLock) pending = _saveChain;

        if (!pending.Wait(TimeSpan.FromSeconds(5)))
            DalamudApi.PluginLog.Warning("[Config] The pending save did not finish in time");
    }

    private void WriteQueuedSave() {
        lock (_saveLock) _saveQueued = false;

        var stopwatch = Stopwatch.StartNew();
        // serialized off the framework thread: a list the UI edits at the same time throws; the next try reads it again
        for (var attempt = 1; ; attempt++) {
            try {
                PluginInterface.SavePluginConfig(this);
                DalamudApi.PluginLog.Verbose($"[Config] Saved in {stopwatch.Elapsed.TotalMilliseconds:F1}ms");
                return;
            } catch (InvalidOperationException) when (attempt < 3) {
                Thread.Sleep(20);
            } catch (Exception ex) {
                DalamudApi.PluginLog.Warning(ex, "[Config] Failed to save");
                return;
            }
        }
    }

    public void ResetData() {
        Macros = new();
        Characters = new();
        CidsGroups = new();
        Formations = new();
        WindowLayouts = new();
        GameSettingsProfiles = new();
        Bars = new();
        ListenedChatTypes = new();
        MainMenuItems = new();
    }

    private void UpdateFrom(Configuration other) {
        var type = typeof(Configuration);

        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance)) {
            if (!prop.CanRead || !prop.CanWrite)
                continue;

            if (Attribute.IsDefined(prop, typeof(NoSyncAttribute)))
                continue;

            if (Attribute.IsDefined(prop, typeof(Newtonsoft.Json.JsonIgnoreAttribute)))
                continue;

            var oldValue = prop.GetValue(this);
            var newValue = prop.GetValue(other);

#if DEBUG
            if (!AreEqual(oldValue, newValue)) {
                LogChange(prop.Name, oldValue, newValue);
            }
#endif
            prop.SetValue(this, newValue);
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.Instance)) {
            if (Attribute.IsDefined(field, typeof(NoSyncAttribute)))
                continue;

            if (Attribute.IsDefined(field, typeof(Newtonsoft.Json.JsonIgnoreAttribute)))
                continue;

            var oldValue = field.GetValue(this);
            var newValue = field.GetValue(other);

#if DEBUG
            if (!AreEqual(oldValue, newValue)) {
                LogChange(field.Name, oldValue, newValue);
            }
#endif
            field.SetValue(this, newValue);
        }
    }

    public void UpdateFromJson(string configurationJson) {
        if (string.IsNullOrWhiteSpace(configurationJson))
            return;

        var incoming = configurationJson.JsonDeserialize<Configuration>();
        if (incoming == null)
            return;

        UpdateFrom(incoming);
        OnConfigurationChanged?.Invoke();
    }

    static bool AreEqual(object? a, object? b) {
        if (ReferenceEquals(a, b))
            return true;

        if (a == null || b == null)
            return false;

        if (a is IList listA && b is IList listB)
            return listA.Count == listB.Count;

        return a.Equals(b);
    }

    static void LogChange(string name, object? oldVal, object? newVal) {
        static string Format(object? v) {
            if (v == null) return "null";
            if (v is IList list) return $"List(count={list.Count})";
            return v.ToString() ?? "?";
        }

        DalamudApi.PluginLog.Debug($"[ConfigSync] {name}: {Format(oldVal)} → {Format(newVal)}");
    }

    public void AddCharacter(Character character) {
        if (!Characters.Any(c => c.Cid == character.Cid)) {
            Characters.Add(new Character { Cid = character.Cid, Name = character.Name });
        }

        this.Save();
    }

    public void RemoveCharacter(ulong cid) {
        var isEmptyList = Characters == null || Characters.Count == 0;

        if (isEmptyList)
            return;

        var existingIndex = Characters.FindIndex(character => character.Cid == cid);
        if (existingIndex != -1) {
            Characters.RemoveAt(existingIndex);
        }

        this.Save();
    }

    public void MoveCharacterToIndex(int itemIndex, int targetIndex) {
        Characters.MoveItemToIndex(itemIndex, targetIndex);
        this.Save();
    }

    public void Migrate() {
        MigrateMainMenuItems();
#pragma warning disable CS0618 // legacy login macro migration
        MigrateLoginMacro();
#pragma warning restore CS0618
    }

    // the login macro used to be a reference to a macro of the list; it is now its own definition
    [Obsolete("Migration from LoginMacro (1.15.0.261). Remove with LoginMacro once users had time to update.")]
    private void MigrateLoginMacro() {
        OnLoginMacro ??= new Macro { Name = OnLoginMacroName };

        if (string.IsNullOrWhiteSpace(LoginMacro))
            return;

        if (OnLoginMacro.Commands.Count == 0) {
            var legacy = Macros.FirstOrDefault(m => string.Equals(m.Name, LoginMacro, StringComparison.OrdinalIgnoreCase));
            if (legacy != null) {
                OnLoginMacro = legacy.Clone();
                OnLoginMacro.Name = OnLoginMacroName;
            }
        }

        LoginMacro = string.Empty;
        this.Save();
    }

    private void MigrateMainMenuItems() {
        if (MainMenuItems == null || MainMenuItems.Count == 0) {
            MainMenuItems = MainMenuRegistry.CreateDefaultConfigList();
            this.Save();
            return;
        }

        bool modified = false;

        // 1. Remove obsolete items that no longer exist in the registry
        int removed = MainMenuItems.RemoveAll(i => !MainMenuRegistry.TryGetDef(i.Id, out _));
        if (removed > 0) modified = true;

        // 2. Add newly introduced items to the end
        var existingIds = new HashSet<string>(MainMenuItems.Select(i => i.Id), StringComparer.OrdinalIgnoreCase);
        foreach (var def in MainMenuRegistry.AllItems) {
            if (!existingIds.Contains(def.Id)) {
                MainMenuItems.Add(new MainMenuItemConfig { Id = def.Id, Enabled = true });
                modified = true;
            }
        }

        if (modified) {
            this.Save();
        }
    }

    public List<MainMenuItemConfig> GetOrCreateMainMenuItems() => MainMenuItems;

    public void MoveMainMenuItemToIndex(int itemIndex, int targetIndex) {
        MainMenuItems.MoveItemToIndex(itemIndex, targetIndex);
        this.Save();
    }

    public void ResetMainMenuItems() {
        MainMenuItems = MainMenuRegistry.CreateDefaultConfigList();
        this.Save();
    }
}

public class MainMenuItemConfig {
    public string Id { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
}

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NoSyncAttribute : Attribute { }
