using System.Numerics;

using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;

using MasterOfPuppets.Movement;

namespace MasterOfPuppets;

/// <summary>
/// World positions from the screen, the map flag and the ground collision.
/// </summary>
internal static unsafe class WorldPositionPicker {
    private const float GroundRayLift = 3f;
    private const float GroundRayDistance = 60f;

    /// <summary>The ground under <paramref name="position"/> (a ray cast downwards from a little above it).</summary>
    public static bool TryGetGround(Vector3 position, out Vector3 ground, float lift = GroundRayLift, float maxDistance = GroundRayDistance) {
        var origin = position with { Y = position.Y + lift };
        if (BGCollisionModule.RaycastMaterialFilter(origin, -Vector3.UnitY, out var hit, maxDistance)) {
            ground = hit.Point;
            return true;
        }

        ground = position;
        return false;
    }

    /// <summary>The ground under the screen point (collision ray from the camera).</summary>
    public static bool TryScreenToWorld(Vector2 screenPosition, out Vector3 world) {
        if (!DalamudApi.GameGui.ScreenToWorld(screenPosition, out world))
            return false;

        if (TryGetGround(world, out var ground, lift: 0.5f, maxDistance: 5f))
            world = ground;
        return true;
    }

    /// <summary>Camera azimuth (<see cref="CameraEx.DirH"/>); the camera looks towards <c>DirH + π</c> in game rotation.</summary>
    public static float GetCameraDirH() {
        var manager = CameraManager.Instance();
        if (manager == null)
            return 0f;

        var camera = (CameraEx*)manager->GetActiveCamera();
        return camera == null ? 0f : camera->DirH;
    }
}
