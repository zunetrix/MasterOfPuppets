using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

using MasterOfPuppets.Formations;
using MasterOfPuppets.Movement;
using MasterOfPuppets.Util;

namespace MasterOfPuppets;

internal partial class MacroHandler {
    public enum FormationGotoAnchorKind {
        Self,
        Target,
        FocusTarget,
        Named,
    }

    public sealed record FormationMoveCommandOptions(
        string FormationName,
        bool Reverse,
        int Step,
        int SequenceIndex,
        SimpleMovementMode MovementMode,
        FormationAnchorReference Anchor,
        string? InvalidArgument) {
        public FormationMoveAnchorMode AnchorMode => Anchor.Kind switch {
            FormationAnchorKind.FocusTarget => FormationMoveAnchorMode.FocusTarget,
            FormationAnchorKind.Target => FormationMoveAnchorMode.Target,
            _ => FormationMoveAnchorMode.Self,
        };
    }

    public sealed record FormationGotoCommandOptions(
        string FormationName,
        int PointIndex,
        FormationAnchorReference Anchor,
        SimpleMovementMode MovementMode,
        string? InvalidArgument,
        FormationAnchorReference? Fallback = null) {
        public FormationGotoAnchorKind AnchorKind => Anchor.Kind switch {
            FormationAnchorKind.FocusTarget => FormationGotoAnchorKind.FocusTarget,
            FormationAnchorKind.Target => FormationGotoAnchorKind.Target,
            FormationAnchorKind.Named => FormationGotoAnchorKind.Named,
            _ => FormationGotoAnchorKind.Self,
        };

        public string? AnchorName => Anchor.Name;
    }

    public static FormationMoveCommandOptions? ParseFormationMoveCommandArgs(string args) {
        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count < 1)
            return null;

        var reverse = parts.Count >= 2
            && (parts[1].Equals("backward", System.StringComparison.OrdinalIgnoreCase)
                || parts[1].Equals("reverse", System.StringComparison.OrdinalIgnoreCase));
        var step = 1;
        if (parts.Count >= 3 && !int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out step))
            step = 1;

        var sequenceIndex = 0;
        if (parts.Count >= 4 && !int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out sequenceIndex))
            sequenceIndex = 0;

        var anchorParse = FormationAnchorArgumentParser.ParseAnchorAndArrival(
            parts.Skip(4),
            FormationAnchorReference.Default);

        return new FormationMoveCommandOptions(
            parts[0],
            reverse,
            step,
            sequenceIndex,
            anchorParse.MovementMode,
            anchorParse.Anchor,
            anchorParse.InvalidArgument);
    }

    public static FormationGotoCommandOptions? ParseFormationGotoCommandArgs(string args) {
        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count < 2)
            return null;

        if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var pointNumber) || pointNumber < 1) {
            return new FormationGotoCommandOptions(
                parts[0],
                -1,
                FormationAnchorReference.Default,
                SimpleMovementMode.Precise,
                parts[1]);
        }

        var anchorParse = FormationAnchorArgumentParser.ParseAnchorAndArrival(
            parts.Skip(2),
            FormationAnchorReference.Default);

        return new FormationGotoCommandOptions(
            parts[0],
            pointNumber - 1,
            anchorParse.Anchor,
            anchorParse.MovementMode,
            anchorParse.InvalidArgument,
            anchorParse.Fallback);
    }

    /// <summary>
    /// /mopmove X Y Z [angle]
    /// Moves to an offset from the player's current position, along the map axes (the player's facing is not used).
    /// X = east(+) / west(-), Y = up(+) / down(-) [inactive], Z = south(+) / north(-).
    /// Optional 4th argument: face this direction in degrees after arriving, in the game's own rotation
    /// (0 = south, 90 = east, 180 = north, -90 = west), unlike /mopfaceabs. Saved macros depend on it.
    /// </summary>
    private async Task HandleMopMove(string macroId, string args, CancellationToken token) {
        if (string.IsNullOrWhiteSpace(args)) return;

        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count < 3) return;

        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
        || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
        || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) {
            DalamudApi.PluginLog.Warning($"[mopmove] invalid arguments: \"{args}\"");
            return;
        }

        Angle? facing = null;
        if (parts.Count >= 4 && float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float angleDeg))
            facing = angleDeg.Degrees();

        await DalamudApi.Framework.RunOnFrameworkThread(() => {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            _movementManager.MoveTo(new Vector3(x, y, z), player.Position, facing);
            DalamudApi.PluginLog.Debug($"[mopmove] offset=({x}, {y}, {z}) facing={facing?.Deg:F0}°");
        });
    }

    /// <summary>
    /// /mopmoverelativeto X Y Z "Character Name" [angle]
    /// Moves to an offset relative to the specified character's position.
    /// Optional 5th argument: face this direction in degrees after arriving.
    /// </summary>
    private Task HandleMopMoveRelativeTo(string macroId, string args, CancellationToken token) {
        var parts = ArgumentParser.ParseMacroArgs(args);
        if (parts.Count < 4) return Task.CompletedTask;

        if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
        || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
        || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) {
            DalamudApi.PluginLog.Warning($"[mopmoverelativeto] invalid arguments: \"{args}\"");
            return Task.CompletedTask;
        }

        string relativeCharacterName = parts[3];

        if (IsLocalCharacter(relativeCharacterName)) {
            DalamudApi.PluginLog.Debug(
                $"[mopmoverelativeto] local character is the relative anchor \"{relativeCharacterName}\"; remaining stationary");
            return Task.CompletedTask;
        }

        Angle? facing = null;
        if (parts.Count >= 5 && float.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float angleDeg))
            facing = angleDeg.Degrees();

        _movementManager.MoveTo(new Vector3(x, y, z), relativeCharacterName, facing);
        DalamudApi.PluginLog.Debug($"[mopmoverelativeto] offset=({x}, {y}, {z}) origin=\"{relativeCharacterName}\" facing={facing?.Deg:F0}°");
        return Task.CompletedTask;
    }

    private static bool IsLocalCharacter(string name) {
        var localPlayerName = FormationCharacterName.FormatPlayerNameWorld(
            DalamudApi.PlayerState.CharacterName,
            DalamudApi.PlayerState.HomeWorld.Value.Name.ToString());
        return FormationCharacterName.MatchScore(name, localPlayerName) >= int.MaxValue - 1;
    }

    /// <summary>
    /// /moppath "Character Name" [speed=N] [loop] [face] "X Z [angle]" "X Z [angle]" ...
    /// Follows a whole path around the character at a constant speed. The macro goes on when the path ends; with loop
    /// it never does, and stopping the macro stops the character.
    /// </summary>
    private async Task HandleMopPath(string macroId, string args, CancellationToken token) {
        if (!MovementPath.TryParse(args, out var origin, out var path, out var error)) {
            DalamudApi.PluginLog.Warning($"[moppath] {error}");
            return;
        }

        if (IsLocalCharacter(origin)) {
            DalamudApi.PluginLog.Debug($"[moppath] local character is the origin \"{origin}\"; remaining stationary");
            return;
        }

        DalamudApi.PluginLog.Debug($"[moppath] origin=\"{origin}\" points={path!.Points.Count} length={path.Length:F1} speed={path.Speed} loop={path.Loop}");
        await _movementManager.FollowPathAsync(origin, path, token);
    }

    /// <summary>
    /// /mopformationmove "Formation Name" [forward|backward] [stride] [sequenceIndex] [precise|natural] [self|target]
    /// Broadcasts one saved-formation movement step from the selected anchor.
    /// </summary>
    private async Task HandleMopFormationMove(string macroId, string args, CancellationToken token) {
        var options = ParseFormationMoveCommandArgs(args);
        if (options == null) {
            DalamudApi.PluginLog.Warning("[mopformationmove] missing formation name");
            return;
        }

        if (options.InvalidArgument != null)
            DalamudApi.PluginLog.Warning($"[mopformationmove] invalid argument: \"{options.InvalidArgument}\"");
        SimpleInputMovement.WarnIfObsolete("mopformationmove", options.MovementMode);

        await _ipcProvider.ExecuteFormationMove(
            options.FormationName,
            options.Reverse,
            options.Step,
            options.SequenceIndex,
            options.MovementMode,
            options.Anchor);

        DalamudApi.PluginLog.Debug($"[mopformationmove] formation=\"{options.FormationName}\" reverse={options.Reverse} stride={options.Step} sequenceIndex={options.SequenceIndex} movementMode={options.MovementMode} anchor={options.Anchor}");
    }

    /// <summary>
    /// /mopformationgoto "Formation Name" pointNumber [anchor=self|target|"Character Name@World"] [precise|natural]
    /// Moves the local client to one saved formation point using point 1 as the live anchor.
    /// </summary>
    private async Task HandleMopFormationGoto(string macroId, string args, CancellationToken token) {
        var options = ParseFormationGotoCommandArgs(args);
        if (options == null) {
            DalamudApi.PluginLog.Warning("[mopformationgoto] missing formation name or point number");
            return;
        }

        if (options.InvalidArgument != null)
            DalamudApi.PluginLog.Warning($"[mopformationgoto] invalid argument: \"{options.InvalidArgument}\"");
        SimpleInputMovement.WarnIfObsolete("mopformationgoto", options.MovementMode);

        if (options.PointIndex < 0) {
            DalamudApi.PluginLog.Warning($"[mopformationgoto] invalid point number: \"{options.InvalidArgument}\"");
            return;
        }

        var fallbackAnchor = options.Fallback;
        if (fallbackAnchor == null) {
            var currentPlan = _macroState.CurrentPlan ?? _loopState.CurrentPlan;
            if (currentPlan != null && currentPlan.TryGetVariable("mop_origin", out var origin) && !string.IsNullOrWhiteSpace(origin)) {
                fallbackAnchor = FormationAnchorReference.Named(origin);
            }
        }

        await DalamudApi.Framework.RunOnFrameworkThread(() =>
            _formationExecutor.ExecuteFormationGoto(
                options.FormationName,
                options.PointIndex,
                options.Anchor,
                options.MovementMode,
                logPrefix: "mopformationgoto",
                fallbackAnchor: fallbackAnchor));
    }

    private static string FormatFormationGotoAnchor(FormationGotoCommandOptions options) =>
        options.Anchor.ToString();

    /// <summary>/mopmovetotarget [range] - moves to the current target's position, or into interaction range of it.</summary>
    private Task HandleMopMoveToTarget(string macroId, string args, CancellationToken token) {
        var stopInRange = InteractionRange.IsRangeOption(args);
        if (!stopInRange && !string.IsNullOrWhiteSpace(args))
            DalamudApi.PluginLog.Warning($"[mopmovetotarget] invalid argument: \"{args}\"");
        _movementManager.MoveToTarget(stopInRange);
        DalamudApi.PluginLog.Debug($"[mopmovetotarget] range={stopInRange}");
        return Task.CompletedTask;
    }

    /// <summary>/mopmovetocharacter "Name" - moves to the position of the named character or object.</summary>
    private Task HandleMopMoveToCharacter(string macroId, string args, CancellationToken token) {
        if (string.IsNullOrWhiteSpace(args)) {
            DalamudApi.PluginLog.Warning("[mopmovetocharacter] missing character name");
            return Task.CompletedTask;
        }

        _movementManager.MoveTo(args.Replace("\"", ""));
        DalamudApi.PluginLog.Debug($"[mopmovetocharacter] \"{args}\"");
        return Task.CompletedTask;
    }

    /// <summary>/mopstopmove - immediately stops all movement and clears pending waypoints.</summary>
    private Task HandleMopStopMove(string macroId, string args, CancellationToken token) {
        _movementControl.StopAllLocal();
        DalamudApi.PluginLog.Debug("[mopstopmove]");
        return Task.CompletedTask;
    }

    /// <summary>
    /// /mopface angle - rotates the character by the given offset in degrees relative to their current facing.
    /// Positive values turn clockwise, negative values counter-clockwise.
    /// Examples: 90 turns right 90°, -90 turns left 90°, 180 turns around.
    /// </summary>
    private async Task HandleMopFace(string macroId, string args, CancellationToken token) {
        if (!float.TryParse(args.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float faceAngle)) {
            DalamudApi.PluginLog.Warning($"[mopface] invalid angle: \"{args}\"");
            return;
        }

        await DalamudApi.Framework.RunOnFrameworkThread(() => {
            var player = DalamudApi.ObjectTable.LocalPlayer;
            if (player == null) return;
            // Subtract because the Angle struct increases CCW while user-facing degrees are CW.
            var target = (player.Rotation.Radians() - faceAngle.Degrees()).Normalized();
            // Plugin.MovementManager.FaceDirection(target);
            GameFunctions.FaceDirectionDeferred(target);
            DalamudApi.PluginLog.Debug($"[mopface] +{faceAngle}° from {player.Rotation.Radians().Deg:F1}° → {faceAngle:F1}°");
        });
    }

    /// <summary>
    /// /mopfaceabs angle - rotates the character to face an absolute compass direction.
    /// 0 = north, 90 = east, 180 = south, 270 = west (increases clockwise).
    /// </summary>
    private Task HandleMopFaceAbs(string macroId, string args, CancellationToken token) {
        if (!float.TryParse(args.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out float angleDeg)) {
            DalamudApi.PluginLog.Warning($"[mopfaceabs] invalid angle: \"{args}\"");
            return Task.CompletedTask;
        }

        // Convert compass CW (0=north) to Angle struct convention (0=south, increases CCW).
        var target = (180f - angleDeg).Degrees().Normalized();
        // Plugin.MovementManager.FaceDirection(target);
        GameFunctions.FaceDirectionDeferred(target);
        DalamudApi.PluginLog.Debug($"[mopfaceabs] {angleDeg}° → {target.Deg:F1}°");
        return Task.CompletedTask;
    }

    /// <summary>/mopwalkon - enables walk mode.</summary>
    private Task HandleMopEnableWalk(string macroId, string args, CancellationToken token) {
        MovementManager.SetWalking(true);
        DalamudApi.PluginLog.Debug("[mopwalkon]");
        return Task.CompletedTask;
    }

    /// <summary>/mopwalkoff - disables walk mode (back to running).</summary>
    private Task HandleMopDisableWalk(string macroId, string args, CancellationToken token) {
        MovementManager.SetWalking(false);
        DalamudApi.PluginLog.Debug("[mopwalkoff]");
        return Task.CompletedTask;
    }

    /// <summary>/mopwalktoggle - toggles between walk and run.</summary>
    private Task HandleMopToggleWalk(string macroId, string args, CancellationToken token) {
        MovementManager.ToggleWalking();
        DalamudApi.PluginLog.Debug("[mopwalktoggle]");
        return Task.CompletedTask;
    }
}
