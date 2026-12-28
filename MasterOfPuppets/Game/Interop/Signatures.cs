namespace MasterOfPuppets;

/// <summary>
/// Every byte pattern the plugin looks for in the game's code: the place to check after a game update. Only for what
/// ClientStructs does not have.
/// Use them with <c>[Signature(Signatures.X)]</c>, which fails the service when the pattern is gone, or with
/// <c>SigScanner.TryScanText</c> where the plugin has to go on without that function.
/// </summary>
internal static class Signatures {
    // Movement: OverrideMovement and OverrideCamera (vnavmesh)

    /// <summary>Reads the movement input while on the ground.</summary>
    public const string RmiWalk = "E8 ?? ?? ?? ?? 80 7B 3E 00 48 8D 3D";

    /// <summary>Reads the movement input while flying or diving.</summary>
    public const string RmiFly = "E8 ?? ?? ?? ?? 0F B6 0D ?? ?? ?? ?? B8";

    /// <summary>Whether any movement input is active; without it the game drops the direction written in RmiWalk.</summary>
    public const string MoveControlIsInputActive = "E8 ?? ?? ?? ?? 84 C0 74 09 84 DB 74 1A";

    // the two checks the game makes before it accepts movement input
    public const string RmiWalkIsInputEnabled1 = "E8 ?? ?? ?? ?? 84 C0 75 10 38 43 3C";
    public const string RmiWalkIsInputEnabled2 = "E8 ?? ?? ?? ?? 84 C0 75 03 88 47 3F";

    /// <summary>Reads the camera input.</summary>
    public const string RmiCamera = "48 8B C4 53 48 81 EC ?? ?? ?? ?? 44 0F 29 50 ??";

    // Movement: NativeStop

    /// <summary>Static address of the local player's move controller.</summary>
    public const string MoveControllerInstance = "74 0C 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 48 8D 0D ?? ?? ?? ??";
    public const string MoveStop = "40 53 48 83 EC ?? 48 8B 41 20 48 8B D9 80 B8 02 02 00 00 ??";


    /// <summary>Static address of the automatic move asked of the game (Follow) (<see cref="MasterOfPuppets.AutoMoveRequest"/>), used to follow.</summary>
    public const string AutoMoveRequest = "48 8D 15 ?? ?? ?? ?? 48 8D 0D ?? ?? ?? ?? E8 ?? ?? ?? ?? 0F B6 47 3E";

    // PerformanceUiManager. Never called: they only confirm the field offsets in their bytes, which are kept on
    // purpose. If a patch moves a field the pattern no longer matches, and the option is disabled.

    /// <summary>UIInputModule: ((Flags &amp; 0xA4) == 0xA4) &amp;&amp; !(Block &amp; 1), at 0x14 and 0x16.</summary>
    public const string CanUseChatMenus = "F6 41 16 01 74 ?? 32 C0 C3 0F B6 41 14 24 A4 3C A4 0F 94 C0 C3";

    /// <summary>TargetSystem: Flags |= 0x20, at 0x135, and forgets the hovered object.</summary>
    public const string LockTarget = "80 89 35 01 00 00 20 33 C0 48 89 81 ?? ?? ?? ?? 48 89 81 ?? ?? ?? ?? C3";

    // GameWeatherManager (Weatherman). Instructions inside these functions are patched, at fixed offsets.
    public const string RenderTime = "48 89 5C 24 ?? 57 48 83 EC 30 4C 8B 15";
    public const string RenderWeather = "48 89 5C 24 ?? 57 48 83 EC 30 80 B9 ?? ?? ?? ?? ?? 49 8B F8 0F 29 74 24 ?? 48 8B D9 0F 28 F1";

    // DisconnectRecoveryManager (nokill)

    /// <summary>LobbyErrorHandler(a1, a2, errorInfo): errorInfo+0 flags, errorInfo+8 error code.</summary>
    public const string LobbyErrorHandler = "40 53 48 83 EC 30 48 8B D9 49 8B C8 E8 ?? ?? ?? ?? 8B D0";
}
