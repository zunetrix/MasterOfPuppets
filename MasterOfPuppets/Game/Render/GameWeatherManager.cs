using System;
using System.Collections.Generic;
using System.Linq;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Memory;

using Lumina.Excel.Sheets;

using MasterOfPuppets.Util;

namespace MasterOfPuppets;

/// <summary>
/// Fixes the time of day and the weather drawn on this client, chosen in Settings > Optimizations
/// (<see cref="Configuration.FixedTimeEnabled"/>, <see cref="Configuration.FixedTimeSeconds"/>, <see cref="Configuration.FixedWeatherId"/>).
/// </summary>
internal sealed class GameWeatherManager : IDisposable
{
    // based on: Weatherman (NightmareXIV/Weatherman)
    private const string TimeFunctionSig = "48 89 5C 24 ?? 57 48 83 EC 30 4C 8B 15";
    private const string WeatherFunctionSig = "48 89 5C 24 ?? 57 48 83 EC 30 80 B9 ?? ?? ?? ?? ?? 49 8B F8 0F 29 74 24 ?? 48 8B D9 0F 28 F1";

    public const int SecondsInDay = 24 * 60 * 60;
    public const int DefaultTimeSeconds = 6 * 60 * 60;
    public const byte ClearSkiesWeatherId = 1;

    /// <summary>TerritoryIntendedUse rows where Weatherman changes time and weather (plus zones that allow mounts, outside PvP).</summary>
    private static readonly HashSet<uint> AllowedIntendedUses = [
        0,  // city area
        1,  // open world
        2,  // inn
        7, 12, 15, 54, // quest areas
        9, 29, // quest battles
        13, // residential area
        14, // housing instances
        26, 38, 47, // diadem
        41, // eureka
        48, // bozja
        49, // island sanctuary
    ];

    private readonly Configuration _config;
    private readonly nint? _timeAddress;
    private readonly nint? _weatherAddress;
    private readonly MemoryReplacement? _dayPatch;
    private readonly HashSet<uint> _allowedTerritories;
    /// <summary>Weathers each zone can roll (its WeatherRate): the scene has no setup for the others.</summary>
    private readonly Dictionary<uint, HashSet<byte>> _zoneWeathers;

    // rebuilt when the chosen value changes: MemoryReplacement writes the bytes it was created with
    private MemoryReplacement? _timePatch;
    private MemoryReplacement? _weatherPatch;
    private uint _timePatchValue;
    private byte _weatherPatchValue;
    private bool _enabled;

    public bool Available => _timeAddress != null || _weatherAddress != null;

    public bool Enabled => _enabled;

    /// <summary>Weathers that occur in at least one zone, for the settings combo.</summary>
    public IReadOnlyList<(byte Id, string Name)> Weathers { get; }

    public GameWeatherManager(Configuration config)
    {
        _config = config;

        var territories = DalamudApi.DataManager.GetExcelSheet<TerritoryType>();
        _allowedTerritories = territories
            .Where(t => AllowedIntendedUses.Contains(t.TerritoryIntendedUse.RowId) || (t.Mount && !t.IsPvpZone))
            .Select(t => t.RowId)
            .ToHashSet();
        _zoneWeathers = territories
            .Where(t => t.WeatherRate.IsValid)
            .ToDictionary(
                t => t.RowId,
                t => t.WeatherRate.Value.Weather.Where(w => w.RowId is > 0 and < 255).Select(w => (byte)w.RowId).ToHashSet());

        var weatherSheet = DalamudApi.DataManager.GetExcelSheet<Weather>();
        Weathers = _zoneWeathers.Values
            .SelectMany(w => w)
            .Distinct()
            .Order()
            .Select(id => (id, weatherSheet.GetRowOrDefault(id)?.Name.ExtractText() ?? string.Empty))
            .Where(w => w.Item2.Length > 0)
            .ToList();

        try
        {
            // mov r9, [r10+1778h] -> mov r9, imm32 (see TimePatch)
            _timeAddress = FindInstruction("time", TimeFunctionSig, 0x19, [0x4D, 0x8B, 0x8A, 0x78, 0x17, 0x00, 0x00]);
            // mov rcx, [r10+1778h] -> mov rcx, 0 (day 1 of the moon cycle)
            if (FindInstruction("day", TimeFunctionSig, 0x12C, [0x49, 0x8B, 0x8A, 0x78, 0x17, 0x00, 0x00]) is { } dayAddress)
                _dayPatch = new MemoryReplacement(dayAddress, [0x48, 0xC7, 0xC1, 0x00, 0x00, 0x00, 0x00]);
            // movzx edx, byte [rax+26h] -> mov dl, imm8; nop; nop (see WeatherPatch)
            _weatherAddress = FindInstruction("weather", WeatherFunctionSig, 0x55, [0x0F, 0xB6, 0x50, 0x26]);
        }
        catch (Exception ex)
        {
            DalamudApi.PluginLog.Error(ex, "[FixedWeather] failed to find the game code");
        }
    }

    /// <summary>True when <paramref name="weatherId"/> can occur in the current zone (the only zones where it is applied).</summary>
    public bool IsWeatherInCurrentZone(byte weatherId) =>
        _zoneWeathers.TryGetValue(DalamudApi.ClientState.TerritoryType, out var weathers) && weathers.Contains(weatherId);

    /// <summary>Applies the time and weather in the configuration (call after changing or syncing them).</summary>
    public void RefreshSettings()
    {
        if (_enabled)
            Apply();
    }

    /// <summary>Turns the fixed time and weather on or off on this client.</summary>
    public void SetFixed(bool enabled)
    {
        if (enabled == _enabled) return;
        if (enabled && !Available)
        {
            DalamudApi.ChatGui.PrintError("MOP: Fixed Weather unavailable (game code not found)");
            return;
        }

        _enabled = enabled;
        if (enabled)
        {
            Subscribe();
            Apply();
        }
        else
        {
            Unsubscribe();
            DisablePatches();
        }

        if (enabled) DalamudApi.ChatGui.Print("", "MOP: Fixed Weather ON", Style.Colors.SeGreen);
        else DalamudApi.ChatGui.Print("", "MOP: Fixed Weather OFF", Style.Colors.SeRed);
    }

    private void Subscribe()
    {
        DalamudApi.ClientState.TerritoryChanged += OnTerritoryChanged;
        DalamudApi.ClientState.Login += Apply;
        DalamudApi.ClientState.Logout += OnLogout;
        DalamudApi.Condition.ConditionChange += OnConditionChange;
    }

    private void Unsubscribe()
    {
        DalamudApi.ClientState.TerritoryChanged -= OnTerritoryChanged;
        DalamudApi.ClientState.Login -= Apply;
        DalamudApi.ClientState.Logout -= OnLogout;
        DalamudApi.Condition.ConditionChange -= OnConditionChange;
    }

    private void OnTerritoryChanged(uint territory) => Apply();

    private void OnLogout(int type, int code) => DisablePatches();

    private void OnConditionChange(ConditionFlag flag, bool value)
    {
        if (flag is ConditionFlag.OccupiedInCutSceneEvent or ConditionFlag.WatchingCutscene78)
            Apply();
    }

    /// <summary>Turns each patch on or off for the current zone and cutscene state.</summary>
    private void Apply()
    {
        var territory = DalamudApi.ClientState.TerritoryType;
        var active = DalamudApi.ClientState.IsLoggedIn
                     && _allowedTerritories.Contains(territory)
                     && !DalamudApi.Condition[ConditionFlag.OccupiedInCutSceneEvent]
                     && !DalamudApi.Condition[ConditionFlag.WatchingCutscene78];

        var weatherId = (byte)Math.Clamp(_config.FixedWeatherId, 0, 254);
        var time = (uint)Math.Clamp(_config.FixedTimeSeconds, 0, SecondsInDay - 1);
        var timeOn = active && _config.FixedTimeEnabled;
        var weatherOn = active && weatherId != 0 && IsWeatherInCurrentZone(weatherId);

        SetPatch(TimePatch(time), timeOn);
        SetPatch(_dayPatch, timeOn);
        SetPatch(WeatherPatch(weatherId), weatherOn);
    }

    /// <summary>mov r9, time: the seconds since midnight the scene is drawn at.</summary>
    private MemoryReplacement? TimePatch(uint time)
    {
        if (_timeAddress == null) return null;
        if (_timePatch == null || _timePatchValue != time)
        {
            _timePatch?.Disable();
            _timePatch = new MemoryReplacement(_timeAddress.Value, [0x49, 0xC7, 0xC1, .. BitConverter.GetBytes(time)]);
            _timePatchValue = time;
        }
        return _timePatch;
    }

    /// <summary>mov dl, weather; nop; nop: the weather the scene is drawn with.</summary>
    private MemoryReplacement? WeatherPatch(byte weatherId)
    {
        if (_weatherAddress == null) return null;
        if (_weatherPatch == null || _weatherPatchValue != weatherId)
        {
            _weatherPatch?.Disable();
            _weatherPatch = new MemoryReplacement(_weatherAddress.Value, [0xB2, weatherId, 0x90, 0x90]);
            _weatherPatchValue = weatherId;
        }
        return _weatherPatch;
    }

    // Enable/Disable keep the original bytes and do nothing when already in that state
    private static void SetPatch(MemoryReplacement? patch, bool on)
    {
        if (patch == null) return;
        if (on) patch.Enable();
        else patch.Disable();
    }

    private void DisablePatches()
    {
        _timePatch?.Disable();
        _dayPatch?.Disable();
        _weatherPatch?.Disable();
    }

    /// <summary>Finds the instruction and checks its bytes before patching (null when the game code changed).</summary>
    private static nint? FindInstruction(string name, string signature, int offset, byte[] expected)
    {
        if (!DalamudApi.SigScanner.TryScanText(signature, out var function))
        {
            DalamudApi.PluginLog.Warning($"[FixedWeather] {name}: signature not found");
            return null;
        }

        var address = function + offset;
        var current = MemoryHelper.ReadRaw(address, expected.Length);
        if (!current.AsSpan().SequenceEqual(expected))
        {
            DalamudApi.PluginLog.Warning($"[FixedWeather] {name}: unexpected bytes at {address:X} ({Convert.ToHexString(current)}, expected {Convert.ToHexString(expected)})");
            return null;
        }

        return address;
    }

    public void Dispose()
    {
        Unsubscribe();
        DisablePatches();
    }
}
