using DeepDive.Core.Contracts;
using UnityEngine;

namespace DeepDive.Composition
{
    // #359: the Warden's body as numbers. Pure: the same cue, progress and time give the same pose on every peer.
    // Angles are degrees; a negative pitch lifts. Each attack is told by its own limb, not by a colour.
    public struct WardenPose
    {
        public float Crouch, BodyPitch, BodyTwist, BodyRoll, HeadPitch, HeadYaw;
        public float ClawPitch, ClawYaw, ClawElbowPitch, ClawElbowYaw, ClawOpen;
        public float AnchorPitch, AnchorYaw, AnchorElbowPitch, AnchorElbowYaw;
        public float MastPitch, Plates, Eyes, Lantern, Core;
        // The spikes of the limb that is about to strike light up, so the wind-up reads in the dark too.
        public float ClawGlow, AnchorGlow;

        // The strike follows the wind-up within this share of the wind-up's own length.
        public const float StrikeShare = 0.12f;

        public static WardenPose Evaluate(WardenCue cue, float progress, float time)
        {
            var breath = Mathf.Sin(time * 1.1f);
            var p = new WardenPose
            {
                Crouch = .05f + .05f * breath, HeadYaw = 14f * Mathf.Sin(time * .4f), HeadPitch = 4f,
                ClawPitch = 38f, ClawYaw = 48f, ClawElbowPitch = -30f, ClawElbowYaw = -58f, ClawOpen = 10f + 4f * breath,
                AnchorPitch = 42f, AnchorYaw = -50f, AnchorElbowPitch = -18f, AnchorElbowYaw = 48f,
                MastPitch = 2f * breath, Eyes = .45f, Lantern = .5f + .08f * Mathf.Sin(time * 2.3f)
            };
            if (cue == WardenCue.Patrol) return p;

            // Every other state starts from the raised, awake body.
            p.Crouch = -.18f + .03f * breath; p.BodyPitch = -5f; p.HeadYaw *= .3f; p.HeadPitch = 10f;
            p.ClawPitch = 20f; p.ClawOpen = 30f + 6f * breath; p.AnchorPitch = 24f;
            p.Eyes = 1f; p.Lantern = .85f; p.Plates = .12f; p.Core = .3f;

            var windup = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
            var strike = Mathf.Clamp01((progress - 1f) / StrikeShare);
            switch (cue)
            {
                case WardenCue.Slam:
                    p.ClawPitch = Mathf.Lerp(Mathf.Lerp(20f, -58f, windup), 34f, strike);
                    p.ClawYaw = Mathf.Lerp(Mathf.Lerp(48f, 64f, windup), 14f, strike);
                    p.ClawElbowPitch = Mathf.Lerp(Mathf.Lerp(-30f, -22f, windup), 6f, strike);
                    p.ClawElbowYaw = Mathf.Lerp(Mathf.Lerp(-58f, -6f, windup), -20f, strike);
                    p.ClawOpen = Mathf.Lerp(Mathf.Lerp(30f, 52f, windup), 2f, strike);
                    p.BodyPitch = Mathf.Lerp(Mathf.Lerp(-5f, -15f, windup), 18f, strike);
                    p.BodyRoll = Mathf.Lerp(6f * windup, -4f, strike);
                    p.ClawGlow = windup * 1.5f;
                    p.AnchorPitch = Mathf.Lerp(24f, 52f, windup);   // the other arm drops, so only one limb speaks
                    break;
                case WardenCue.Sweep:
                    p.AnchorGlow = windup * 1.5f;
                    p.AnchorPitch = Mathf.Lerp(Mathf.Lerp(24f, -26f, windup), 12f, strike);
                    p.AnchorYaw = Mathf.Lerp(Mathf.Lerp(-50f, -84f, windup), 48f, strike);
                    p.AnchorElbowYaw = Mathf.Lerp(48f, 4f, windup);
                    p.AnchorElbowPitch = Mathf.Lerp(-18f, 0f, windup);
                    p.BodyTwist = Mathf.Lerp(-42f * windup, 36f, strike);
                    p.ClawPitch = Mathf.Lerp(20f, 56f, windup); p.ClawOpen = Mathf.Lerp(30f, 6f, windup);
                    p.Crouch = Mathf.Lerp(-.18f, .22f, windup);
                    break;
                case WardenCue.Lantern:
                    p.Crouch = Mathf.Lerp(Mathf.Lerp(-.18f, .55f, windup), -.25f, strike);
                    p.BodyPitch = Mathf.Lerp(Mathf.Lerp(-5f, 14f, windup), -8f, strike);
                    p.MastPitch = Mathf.Lerp(-24f * windup + 2.5f * windup * Mathf.Sin(time * 38f), 26f, strike);
                    p.ClawPitch = Mathf.Lerp(20f, 30f, windup); p.ClawYaw = Mathf.Lerp(48f, 34f, windup); p.ClawElbowYaw = Mathf.Lerp(-58f, -95f, windup);
                    p.AnchorPitch = Mathf.Lerp(24f, 34f, windup); p.AnchorYaw = Mathf.Lerp(-50f, -34f, windup); p.AnchorElbowYaw = Mathf.Lerp(48f, 95f, windup);
                    p.ClawOpen = Mathf.Lerp(30f, 4f, windup);
                    p.Lantern = Mathf.Lerp(Mathf.Lerp(.85f, 2.6f, windup) * (1f - .35f * windup * (.5f + .5f * Mathf.Sin(time * 22f))), 5f, strike);
                    break;
                case WardenCue.Exposed:
                    p.Crouch = .3f; p.BodyPitch = -13f + 2f * breath; p.HeadPitch = 26f;
                    p.ClawPitch = 58f; p.ClawYaw = 66f; p.ClawElbowYaw = -20f; p.ClawOpen = 6f;
                    p.AnchorPitch = 60f; p.AnchorYaw = -66f; p.AnchorElbowYaw = 16f;
                    p.Plates = 1f; p.Core = 1.5f + .6f * Mathf.Sin(time * 6f); p.Eyes = .2f; p.Lantern = .3f;
                    break;
                case WardenCue.Defeated:
                    p.Crouch = 1.05f; p.BodyPitch = 20f; p.BodyRoll = 13f; p.HeadPitch = 34f; p.HeadYaw = 0f;
                    p.ClawPitch = 8f; p.ClawYaw = 62f; p.ClawElbowPitch = 0f; p.ClawElbowYaw = -30f; p.ClawOpen = 3f;
                    p.AnchorPitch = 2f; p.AnchorYaw = -64f; p.AnchorElbowPitch = 0f; p.AnchorElbowYaw = 26f;
                    p.MastPitch = 14f; p.Plates = .5f; p.Core = .06f; p.Eyes = 0f; p.Lantern = .05f;
                    break;
            }
            return p;
        }

        // A hit rocks the body back; strength runs from 1 to 0.
        public WardenPose Flinched(float strength)
        {
            var p = this;
            p.BodyPitch -= 11f * strength; p.HeadPitch -= 18f * strength; p.Crouch += .14f * strength;
            p.ClawYaw += 14f * strength; p.AnchorYaw -= 14f * strength; p.Core += 1.1f * strength;
            return p;
        }

        public static WardenPose Lerp(in WardenPose a, in WardenPose b, float t) => new WardenPose
        {
            Crouch = Mathf.Lerp(a.Crouch, b.Crouch, t), BodyPitch = Mathf.Lerp(a.BodyPitch, b.BodyPitch, t),
            BodyTwist = Mathf.Lerp(a.BodyTwist, b.BodyTwist, t), BodyRoll = Mathf.Lerp(a.BodyRoll, b.BodyRoll, t),
            HeadPitch = Mathf.Lerp(a.HeadPitch, b.HeadPitch, t), HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, t),
            ClawPitch = Mathf.Lerp(a.ClawPitch, b.ClawPitch, t), ClawYaw = Mathf.Lerp(a.ClawYaw, b.ClawYaw, t),
            ClawElbowPitch = Mathf.Lerp(a.ClawElbowPitch, b.ClawElbowPitch, t), ClawElbowYaw = Mathf.Lerp(a.ClawElbowYaw, b.ClawElbowYaw, t),
            ClawOpen = Mathf.Lerp(a.ClawOpen, b.ClawOpen, t),
            AnchorPitch = Mathf.Lerp(a.AnchorPitch, b.AnchorPitch, t), AnchorYaw = Mathf.Lerp(a.AnchorYaw, b.AnchorYaw, t),
            AnchorElbowPitch = Mathf.Lerp(a.AnchorElbowPitch, b.AnchorElbowPitch, t), AnchorElbowYaw = Mathf.Lerp(a.AnchorElbowYaw, b.AnchorElbowYaw, t),
            MastPitch = Mathf.Lerp(a.MastPitch, b.MastPitch, t), Plates = Mathf.Lerp(a.Plates, b.Plates, t),
            Eyes = Mathf.Lerp(a.Eyes, b.Eyes, t), Lantern = Mathf.Lerp(a.Lantern, b.Lantern, t), Core = Mathf.Lerp(a.Core, b.Core, t),
            ClawGlow = Mathf.Lerp(a.ClawGlow, b.ClawGlow, t), AnchorGlow = Mathf.Lerp(a.AnchorGlow, b.AnchorGlow, t)
        };
    }
}
