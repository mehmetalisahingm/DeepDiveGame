using UnityEngine;

namespace DeepDive.Network
{
    public enum EnvironmentLocomotion : byte
    {
        Land = 0,
        Surface = 1,
        Underwater = 2
    }

    public enum LocomotionMode : byte
    {
        Land = 0,
        Surface = 1,
        Underwater = 2,
        Seated = 3,
        Passive = 4
    }

    public enum LandAirPhase : byte { Grounded, Rising, Falling }

    public enum HeldEquipmentMode : byte
    {
        None = 0,
        Harpoon = 1,
        Camera = 2,
        RepairPart = 3,
        RepairHammer = 4
    }

    public readonly struct PlayerPresentationState
    {
        public readonly LocomotionMode Locomotion;
        public readonly HeldEquipmentMode HeldEquipment;
        public readonly bool Recording;

        public PlayerPresentationState(LocomotionMode locomotion, HeldEquipmentMode heldEquipment, bool recording)
        {
            Locomotion = locomotion;
            HeldEquipment = heldEquipment;
            Recording = recording;
        }
    }

    public static class PlayerPresentationRules
    {
        public static LocomotionMode ResolveLocomotion(EnvironmentLocomotion environment, bool seated, bool passive)
        {
            if (passive) return LocomotionMode.Passive;
            if (seated) return LocomotionMode.Seated;
            return environment switch
            {
                EnvironmentLocomotion.Surface => LocomotionMode.Surface,
                EnvironmentLocomotion.Underwater => LocomotionMode.Underwater,
                _ => LocomotionMode.Land
            };
        }

        public static HeldEquipmentMode ResolveHeldEquipment(bool diveActive, bool passive,
            HeldEquipmentMode requested, bool recording) =>
            ResolveHeldEquipment(diveActive, passive, requested, recording, cameraOwned: true);

        public static HeldEquipmentMode ResolveHeldEquipment(bool diveActive, bool passive,
            HeldEquipmentMode requested, bool recording, bool cameraOwned, bool headMountedRecording = false)
        {
            if (!diveActive || passive) return HeldEquipmentMode.None;
            if (recording && !headMountedRecording) return cameraOwned ? HeldEquipmentMode.Camera : HeldEquipmentMode.None;
            return requested switch
            {
                HeldEquipmentMode.Camera => cameraOwned ? HeldEquipmentMode.Camera : HeldEquipmentMode.None,
                HeldEquipmentMode.Harpoon => HeldEquipmentMode.Harpoon,
                _ => HeldEquipmentMode.None
            };
        }

        public static bool CanStartRecording(bool headMounted, bool headOwned,
            bool handOwned, HeldEquipmentMode held, bool diveActive, bool passive, bool handsBusy)
        {
            if (!diveActive || passive || handsBusy) return false;
            return headMounted ? headOwned : handOwned && held == HeldEquipmentMode.Camera;
        }

        public static Vector3 FilterMoveInput(LocomotionMode locomotion, Vector3 input)
        {
            if (locomotion == LocomotionMode.Passive || locomotion == LocomotionMode.Seated)
                return Vector3.zero;

            if (locomotion == LocomotionMode.Land)
                input.y = 0f;
            else if (locomotion == LocomotionMode.Surface && input.y > 0f)
                input.y = 0f;

            return Vector3.ClampMagnitude(input, 1f);
        }

        public static string ResolveAnimatorStateName(LocomotionMode locomotion, float normalizedSpeed)
        {
            var moving = normalizedSpeed > 0.05f;
            return locomotion switch
            {
                LocomotionMode.Surface => moving ? "Water_Surface" : "Water_Tread",
                LocomotionMode.Underwater => "Water_Underwater",
                LocomotionMode.Land => moving ? "Land_Walk" : "Land_Idle",
                _ => "Land_Idle"
            };
        }

        public static LandAirPhase ResolveLandAirPhase(LocomotionMode locomotion, bool grounded, float verticalSpeed)
        {
            if (locomotion != LocomotionMode.Land || grounded ||
                float.IsNaN(verticalSpeed) || float.IsInfinity(verticalSpeed)) return LandAirPhase.Grounded;
            return verticalSpeed > .05f ? LandAirPhase.Rising : LandAirPhase.Falling;
        }

        // Only hand-held recording should drive the camera grip animator.
        public static bool UsesHandRecordingPose(PlayerPresentationState state, bool headMounted) =>
            state.Recording && !headMounted && state.HeldEquipment == HeldEquipmentMode.Camera;

        public static bool IsSwimming(LocomotionMode locomotion) =>
            locomotion == LocomotionMode.Surface || locomotion == LocomotionMode.Underwater;

        public static bool DrainsOxygen(LocomotionMode locomotion) => locomotion == LocomotionMode.Underwater;

        public static bool CanUseHarpoon(bool diveActive, bool passive, LocomotionMode locomotion,
            HeldEquipmentMode equipment) =>
            diveActive && !passive && IsSwimming(locomotion) && equipment == HeldEquipmentMode.Harpoon;
    }
}
