using System;

namespace DeepDive.Core.Contracts
{
    // #359: what the Warden of the Wreck is doing, for its body and sound only. Values cross no save and no wire yet;
    // append, never reorder.
    public enum WardenCue : byte
    {
        Patrol = 0,
        Alert = 1,
        Slam = 2,       // great claw, straight down
        Sweep = 3,      // anchor arm, across the front
        Lantern = 4,    // crouch, then the lantern bursts
        Exposed = 5,    // breastplates open, the core shows
        Defeated = 6
    }

    // Progress runs 0..1 over the wind-up and reaches 1 at the moment the host resolves the damage; the strike is drawn after 1.
    public readonly struct WardenCueState
    {
        public readonly WardenCue Cue;
        public readonly float Progress;
        public WardenCueState(WardenCue cue, float progress) { Cue = cue; Progress = progress; }
        public bool IsAttack => Cue == WardenCue.Slam || Cue == WardenCue.Sweep || Cue == WardenCue.Lantern;
    }

    // The seam for the host's attack state. No product code binds it today: the encounter has health and phases but no attacks,
    // so the view falls back to patrol / alert / defeated. The binder supplies the same replicated state on every peer.
    public static class WardenCues
    {
        private static object owner;
        private static Func<WardenCueState> source;

        public static bool IsBound => source != null;

        public static void Bind(object nextOwner, Func<WardenCueState> provider)
        {
            if (nextOwner == null || provider == null) return;
            owner = nextOwner; source = provider;
        }

        public static void Unbind(object priorOwner)
        {
            if (!ReferenceEquals(owner, priorOwner)) return;
            owner = null; source = null;
        }

        public static bool TryRead(out WardenCueState state)
        {
            state = source != null ? source() : default;
            return source != null;
        }
    }
}
