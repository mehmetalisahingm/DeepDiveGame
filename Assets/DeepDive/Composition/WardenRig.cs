using System;
using UnityEngine;

namespace DeepDive.Composition
{
    // #359: the joints of the Warden prefab (built by P359WardenBuilder). Rigid armour plates on a joint hierarchy; the six legs are
    // solved from hip to planted foot, so the body can crouch, twist and turn while the feet stay on the sand.
    // No collider, no NetworkObject: the harpoon and the camera keep judging the host's own capsule.
    public sealed class WardenRig : MonoBehaviour
    {
        public const string ResourcePath = "WardenKit/wreck-warden";
        public const int Legs = 6;
        // The root sits at the capsule's centre, this far above the bed (DeepEncounterWorld.BossLift).
        public const float RootLift = 3f;
        public const float UpperLeg = 1.45f, LowerLeg = 2.05f;

        public Transform Body, Head, ClawUpper, ClawFore, ClawJaw, AnchorUpper, AnchorFore, Mast, LanternPivot, PlateLeft, PlateRight;
        public Transform[] Hips = Array.Empty<Transform>(), Uppers = Array.Empty<Transform>(), Lowers = Array.Empty<Transform>();
        public Vector3[] FootRest = Array.Empty<Vector3>();   // local, on a flat bed
        public Vector3 BodyRest;
        public Renderer[] Eyes = Array.Empty<Renderer>(), ClawSpikes = Array.Empty<Renderer>(), AnchorSpikes = Array.Empty<Renderer>();
        public Renderer LanternGlow, CoreGlow;
        public Light LanternLight;

        public static readonly Color EyeColor = new Color(.35f, 1f, .8f), LanternColor = new Color(1f, .62f, .22f), CoreColor = new Color(1f, .2f, .04f);
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;

        public static GameObject Load() => Resources.Load<GameObject>(ResourcePath);

        public bool IsComplete => Body != null && Head != null && ClawUpper != null && ClawFore != null && ClawJaw != null && AnchorUpper != null &&
            AnchorFore != null && Mast != null && LanternPivot != null && PlateLeft != null && PlateRight != null && LanternGlow != null && CoreGlow != null &&
            LanternLight != null && Eyes.Length > 0 && ClawSpikes.Length > 0 && AnchorSpikes.Length > 0 && Hips.Length == Legs && Uppers.Length == Legs && Lowers.Length == Legs && FootRest.Length == Legs;

        public void Apply(in WardenPose p)
        {
            Body.localPosition = BodyRest + Vector3.down * p.Crouch;
            Body.localRotation = Quaternion.Euler(p.BodyPitch, p.BodyTwist, p.BodyRoll);
            Head.localRotation = Quaternion.Euler(p.HeadPitch, p.HeadYaw, 0f);
            ClawUpper.localRotation = Quaternion.Euler(p.ClawPitch, p.ClawYaw, 0f);
            ClawFore.localRotation = Quaternion.Euler(p.ClawElbowPitch, p.ClawElbowYaw, 0f);
            ClawJaw.localRotation = Quaternion.Euler(0f, -p.ClawOpen, 0f);
            AnchorUpper.localRotation = Quaternion.Euler(p.AnchorPitch, p.AnchorYaw, 0f);
            AnchorFore.localRotation = Quaternion.Euler(p.AnchorElbowPitch, p.AnchorElbowYaw, 0f);
            Mast.localRotation = Quaternion.Euler(p.MastPitch, 0f, 0f);
            LanternPivot.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);   // hangs straight whatever the mast does
            PlateLeft.localRotation = Quaternion.Euler(0f, -105f * p.Plates, 0f);
            PlateRight.localRotation = Quaternion.Euler(0f, 105f * p.Plates, 0f);
            foreach (var eye in Eyes) Glow(eye, EyeColor, p.Eyes * 1.6f);
            // Only the spike material on these limbs has emission; the armour ignores the colour.
            foreach (var part in ClawSpikes) Glow(part, EyeColor, p.ClawGlow);
            foreach (var part in AnchorSpikes) Glow(part, EyeColor, p.AnchorGlow);
            Glow(LanternGlow, LanternColor, p.Lantern * 1.8f);
            Glow(CoreGlow, CoreColor, p.Core * .8f);
            LanternLight.intensity = Mathf.Max(0f, p.Lantern) * 1.6f;
        }

        private void Glow(Renderer target, Color color, float strength)
        {
            if (target == null) return;
            block ??= new MaterialPropertyBlock();
            block.SetColor(Emission, color * Mathf.Max(0f, strength));
            target.SetPropertyBlock(block);
        }

        // Two bones from the hip to the planted foot, knee up and outward.
        public void PlaceLeg(int leg, Vector3 foot)
        {
            var hip = Hips[leg].position;
            var span = foot - hip;
            var distance = Mathf.Clamp(span.magnitude, .3f, (UpperLeg + LowerLeg) * .995f);
            var direction = span.sqrMagnitude > 1e-6f ? span.normalized : Vector3.down;
            var outward = Vector3.ProjectOnPlane(foot - transform.position, Vector3.up).normalized;
            var bend = Vector3.ProjectOnPlane(Vector3.up + outward * .5f, direction).normalized;
            var along = (UpperLeg * UpperLeg - LowerLeg * LowerLeg + distance * distance) / (2f * distance);
            var height = Mathf.Sqrt(Mathf.Max(0f, UpperLeg * UpperLeg - along * along));
            var knee = hip + direction * along + bend * height;
            Uppers[leg].SetPositionAndRotation(hip, Quaternion.LookRotation(knee - hip, bend));
            Lowers[leg].SetPositionAndRotation(knee, Quaternion.LookRotation(hip + direction * distance - knee, bend));
        }
    }
}
