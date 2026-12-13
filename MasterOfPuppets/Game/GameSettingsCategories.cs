using System;
using System.Collections.Generic;
using System.Linq;

namespace MasterOfPuppets;

/// <summary>Which game config a setting lives in: System Configuration (system) or Character Configuration (ui / ui control).</summary>
public enum GameSettingsSource {
    System,
    Ui,
    UiControl,
}

/// <summary>Groups for the game settings keys, roughly following the game's own configuration tabs.</summary>
public enum GameSettingsCategory {
    Graphics,
    Shadows,
    Display,
    Performance,
    Sound,
    Input,
    Camera,
    Targeting,
    Character,
    Hotbars,
    Nameplates,
    ChatLog,
    Interface,
    Other,
}

/// <summary>Classifies game settings keys by name, and says where they are in the game's configuration windows.</summary>
public static class GameSettingsCategories {
    private static readonly HashSet<string> PerformanceKeys = new(StringComparer.OrdinalIgnoreCase) {
        "Fps", "FPSInActive", "FPSDownAFK", "AutoAfkSwitchingTime", "IdlingCameraAFK",
        "DisplayHouseIndoorPcLimitType", "DynamicAroundRangeMode",
    };

    // first match wins: keep the narrow rules first
    private static readonly (GameSettingsCategory Category, string[] Prefixes)[] Rules = [
        (GameSettingsCategory.Performance, ["DisplayObjectLimit"]),
        (GameSettingsCategory.Shadows, ["Shadow"]),
        (GameSettingsCategory.Display, [
            "ScreenMode", "FullScreen", "Refreshrate", "Gamma", "UiBaseScale", "UiHighScale", "WindowDispNum",
            "GraphicsRezo", "DynamicRezo", "TextureRezo", "ColorThemeType", "UiAssetType", "UiSystemEnlarge",
            "Accessibility", "ScreenShot",
        ]),
        (GameSettingsCategory.Sound, ["Sound", "IsSound", "IsSnd", "Is3DAudio"]),
        (GameSettingsCategory.Graphics, [
            "AntiAliasing", "CharaLight", "Texture", "SSAO", "Glare", "DistortionWater", "DepthOfField",
            "RadialBlur", "Vignetting", "Grass", "Translucent", "LodType", "Streaming", "GeneralQuality",
            "OcclusionCulling", "PhysicsType", "MapResolution", "ReflectionType", "WaterWet", "ParallaxOcclusion",
            "Tessellation",
        ]),
        (GameSettingsCategory.Hotbars, ["Hotbar", "ExHotbar"]),
        (GameSettingsCategory.Nameplates, ["NamePlate", "PlateType", "PlateDisp", "PlateDisable"]),
        (GameSettingsCategory.ChatLog, ["Log", "IsLog", "Color", "ChatType", "DirectChat"]),
        (GameSettingsCategory.Camera, [
            "Camera", "FirstPerson", "ThirdPerson", "Lockon", "AutoChangePointOfView", "AutoChangeCameraMode",
            "KeyboardCamera", "IdlingCamera", "FPSCamera", "LegacyCamera", "EventCamera", "TiltOffset",
        ]),
        (GameSettingsCategory.Targeting, [
            "Target", "GroundTarget", "Circle", "AutoTarget", "AutoLockOn", "SelfClick", "NoTargetClick",
            "RightClick", "AutoNearest", "PetTargetOff", "ObjectBordering", "LinkLine", "FocusTarget", "AutoFaceTarget",
        ]),
        (GameSettingsCategory.Input, [
            "Pad", "PAD", "Mouse", "Keyboard", "TouchPad", "AlwaysInput", "ForceFeedBack", "DeadArea",
            "EnablePsFunction", "TextPasteEnable", "ResoMouseDrag", "SystemMouse", "HardwareCursor", "RemotePlay",
            "SupportButton", "R3Button", "MoveMode", "Flying",
        ]),
        (GameSettingsCategory.Character, [
            "BattleEffect", "BGEffect", "Egi", "PetMirage", "Bahamut", "Phoenix", "Garuda", "Titan", "Ifrit",
            "SolBahamut", "Weapon", "LipMotion", "Idle", "Cutscene", "EnableMoveTilt", "TurnSpeed", "FootEffect",
            "GBarrel", "Emote", "IsEmote", "GPose", "Gpose", "GroupPose",
        ]),
    ];

    /// <summary>Display order of the categories.</summary>
    public static IReadOnlyList<GameSettingsCategory> All { get; } = Enum.GetValues<GameSettingsCategory>();

    /// <param name="source">Where the key lives, when known: unknown keys of Character Configuration go to Interface, the others to Other.</param>
    public static GameSettingsCategory Classify(string key, GameSettingsSource? source = null) {
        if (PerformanceKeys.Contains(key)) return GameSettingsCategory.Performance;
        foreach (var (category, prefixes) in Rules) {
            if (prefixes.Any(p => key.StartsWith(p, StringComparison.Ordinal)))
                return category;
        }
        return source is GameSettingsSource.Ui or GameSettingsSource.UiControl
            ? GameSettingsCategory.Interface
            : GameSettingsCategory.Other;
    }

    public static string Label(GameSettingsCategory category) => category switch {
        GameSettingsCategory.Graphics => "Graphics",
        GameSettingsCategory.Shadows => "Shadows",
        GameSettingsCategory.Display => "Display and resolution",
        GameSettingsCategory.Performance => "Performance (FPS, object limit, AFK)",
        GameSettingsCategory.Sound => "Sound",
        GameSettingsCategory.Input => "Input (mouse, gamepad, keyboard)",
        GameSettingsCategory.Camera => "Camera",
        GameSettingsCategory.Targeting => "Targeting",
        GameSettingsCategory.Character => "Character, effects and pets",
        GameSettingsCategory.Hotbars => "Hotbars",
        GameSettingsCategory.Nameplates => "Nameplates",
        GameSettingsCategory.ChatLog => "Chat log",
        GameSettingsCategory.Interface => "Interface",
        _ => "Other",
    };

    /// <summary>Which game window has the setting: System Configuration for system keys, Character Configuration for the rest.</summary>
    public static GameSettingsSource Window(GameSettingsCategory category, GameSettingsSource? source) {
        if (source != null) return source.Value == GameSettingsSource.System ? GameSettingsSource.System : GameSettingsSource.UiControl;
        return category switch {
            GameSettingsCategory.Graphics or GameSettingsCategory.Shadows or GameSettingsCategory.Display or
                GameSettingsCategory.Performance or GameSettingsCategory.Sound or GameSettingsCategory.Input or
                GameSettingsCategory.Other => GameSettingsSource.System,
            _ => GameSettingsSource.UiControl,
        };
    }

    public static string WindowName(GameSettingsSource window) =>
        window == GameSettingsSource.System ? "System Configuration" : "Character Configuration";

    /// <summary>Where the setting usually is in the game: "System Configuration > Graphics Settings".</summary>
    public static string Location(GameSettingsCategory category, GameSettingsSource? source) {
        var window = Window(category, source);
        var tab = window == GameSettingsSource.System
            ? category switch {
                GameSettingsCategory.Graphics or GameSettingsCategory.Shadows => "Graphics Settings",
                GameSettingsCategory.Display => "Display Settings",
                GameSettingsCategory.Performance => "Display Settings / Other Settings",
                GameSettingsCategory.Sound => "Sound Settings",
                GameSettingsCategory.Input => "Input Settings",
                _ => "Other Settings",
            }
            : category switch {
                GameSettingsCategory.Hotbars => "Hotbar Settings",
                GameSettingsCategory.Nameplates => "Nameplate Settings",
                GameSettingsCategory.ChatLog => "Log Window Settings",
                GameSettingsCategory.Interface or GameSettingsCategory.Other => "UI Settings",
                _ => "Control Settings",
            };
        return $"{WindowName(window)} > {tab}";
    }
}
