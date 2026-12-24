using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // #359: draws the Warden over the boss's existing target. Presentation only, the same on every peer: phase and health come from
    // BossEncounterRuntime, an attack only from WardenCues. The capsule stays where it is as the harpoon and recording target; only its
    // placeholder mesh is taken off, and only once the model is really there.
    public sealed class WardenView : MonoBehaviour
    {
        public const string RootName = "P359_WardenView";
        // Past the deep fog: the town and the reef pay nothing for the animation.
        public const float DrawRange = 45f;
        public const float WakeSeconds = 3f;
        public const float WarnRange = 13f, WatchRange = 20f;
        private const float AlertTurn = 32f, PatrolTurn = 9f, StepLength = .5f, StepSeconds = .32f;

        private DeepBossHarpoonTarget target;
        private WardenRig rig;
        private AudioSource voice;
        private WardenPose pose;
        private float nearest = float.MaxValue, own, nextLook, nextCreak, nextGrowl, flinch, lastHealth = -1f, heading = 180f, wakeAt = -1f;
        private Vector3 nearestAt;
        private bool struck;
        private readonly Vector3[] planted = new Vector3[WardenRig.Legs], stepFrom = new Vector3[WardenRig.Legs];
        private readonly float[] stepAt = new float[WardenRig.Legs];

        public WardenCueState Current { get; private set; }
        public bool Visible { get; private set; }
        public WardenRig Rig => rig;
        public static WardenView Active { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name != ContinuousTownLayout.SceneName) return;
            foreach (var existing in scene.GetRootGameObjects())
                if (existing.name == RootName) return;
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<WardenView>();
        }

        // The boss used to appear only when a diver was already inside the arena, 3 m in front of it. Its body stands there from the third
        // trace on, so the way to the arena leads towards a silhouette. Nothing else changes: until the host activates it, it cannot be hit.
        public static bool Shows(BossEncounterSnapshot boss, DeepProgressionStage stage) =>
            boss.IsVisible || (boss.Phase == BossEncounterPhase.Locked && stage >= DeepProgressionStage.Trace);

        // What the body shows. The host's phase wins: a bound attack cannot animate a locked, idle or beaten boss.
        public static WardenCueState Resolve(BossEncounterSnapshot boss, float nearestDiver, bool bound, WardenCueState attack)
        {
            if (boss.Phase != BossEncounterPhase.Active)
                return new WardenCueState(nearestDiver <= WarnRange ? WardenCue.Alert : WardenCue.Patrol, 0f);
            if (boss.Health <= 0f) return new WardenCueState(WardenCue.Defeated, 0f);
            if (!bound || attack.Cue == WardenCue.Patrol || attack.Cue == WardenCue.Defeated) return new WardenCueState(WardenCue.Alert, 0f);
            return attack;
        }

        private void OnEnable() => Active = this;
        private void OnDisable() { if (Active == this) Active = null; }

        private bool Attach()
        {
            if (rig != null) return target != null;
            target = FindFirstObjectByType<DeepBossHarpoonTarget>();
            if (target == null) return false;
            var prefab = WardenRig.Load();
            var loaded = prefab != null ? prefab.GetComponent<WardenRig>() : null;
            if (loaded == null || !loaded.IsComplete)
            {
                Debug.LogError("P359_WARDEN_MODEL_MISSING the placeholder stays");
                enabled = false;
                return false;
            }
            var instance = Instantiate(prefab, transform, false);
            rig = instance.GetComponent<WardenRig>();
            var placeholder = target.GetComponent<MeshFilter>();
            if (placeholder != null) placeholder.sharedMesh = null;
            voice = rig.Head.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false; voice.spatialBlend = 1f; voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Linear; voice.minDistance = 3f; voice.maxDistance = 26f;
            foreach (WardenSounds.Id id in System.Enum.GetValues(typeof(WardenSounds.Id))) WardenSounds.Clip(id);
            rig.transform.SetPositionAndRotation(target.transform.position, Quaternion.Euler(0f, heading, 0f));
            for (var leg = 0; leg < WardenRig.Legs; leg++) { planted[leg] = FootTarget(leg); stepAt[leg] = -1f; }
            pose = WardenPose.Evaluate(WardenCue.Patrol, 0f, Time.time);
            Debug.Log("P359_WARDEN_READY");
            return true;
        }

        private Vector3 FootTarget(int leg)
        {
            var at = rig.transform.position + rig.transform.rotation * rig.FootRest[leg];
            return new Vector3(at.x, SeabedProfile.FloorHeight(at.x, at.z), at.z);
        }

        private void LateUpdate()
        {
            if (!Attach()) return;
            var boss = BossEncounterRuntime.Snapshot;
            var now = Time.time; var dt = Time.deltaTime;
            var shows = Shows(boss, BossProgression.State.Stage);
            if (shows) Look(now); else wakeAt = -1f;
            Visible = shows && own < DrawRange;
            if (rig.gameObject.activeSelf != Visible) rig.gameObject.SetActive(Visible);
            if (!Visible) { lastHealth = -1f; Current = default; return; }
            // First time in sight: it gets up out of the wreck with its lights coming on, instead of popping into the water.
            if (wakeAt < 0f) { wakeAt = now; pose = WardenPose.Evaluate(WardenCue.Defeated, 0f, now); }

            var bound = WardenCues.TryRead(out var attack);
            var next = Resolve(boss, nearest, bound, attack);
            Speak(next, boss, now);
            Current = next;

            // It turns to the nearest diver, but not during an attack: the direction it winds up in is the direction it strikes.
            rig.transform.position = target.transform.position;
            if (!next.IsAttack && next.Cue != WardenCue.Exposed && next.Cue != WardenCue.Defeated)
            {
                var watch = nearest <= WatchRange;
                var to = nearestAt - rig.transform.position;
                var wanted = watch ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : 180f + 40f * Mathf.Sin(now * .17f);
                heading = Mathf.MoveTowardsAngle(heading, wanted, (next.Cue == WardenCue.Alert ? AlertTurn : PatrolTurn) * dt);
            }
            rig.transform.rotation = Quaternion.Euler(0f, heading, 0f);

            flinch = Mathf.MoveTowards(flinch, 0f, dt * 2.2f);
            var goal = WardenPose.Evaluate(next.Cue, next.Progress, now).Flinched(next.Cue == WardenCue.Defeated ? 0f : flinch);
            var speed = next.IsAttack ? (next.Progress >= 1f ? 40f : 14f) : next.Cue == WardenCue.Defeated ? 1.6f : now - wakeAt < WakeSeconds ? 1.1f : 5f;
            pose = WardenPose.Lerp(pose, goal, 1f - Mathf.Exp(-speed * dt));
            rig.Apply(pose);
            Walk(now);
        }

        private void Look(float now)
        {
            if (now < nextLook) return;
            nextLook = now + .25f;
            nearest = float.MaxValue; own = 0f;
            foreach (var player in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
            {
                if (!player.IsSpawned) continue;
                var distance = Vector3.Distance(player.transform.position, target.transform.position);
                if (player.IsOwner) own = distance;
                if (player.Passive.Value) continue;
                if (distance < nearest) { nearest = distance; nearestAt = player.transform.position; }
            }
        }

        // Feet stay planted until the body has turned or moved a step away; neighbours never lift together.
        private void Walk(float now)
        {
            for (var leg = 0; leg < WardenRig.Legs; leg++)
            {
                var foot = FootTarget(leg);
                if (stepAt[leg] < 0f && (foot - planted[leg]).sqrMagnitude > StepLength * StepLength &&
                    stepAt[(leg + 2) % WardenRig.Legs] < 0f && stepAt[(leg + 4) % WardenRig.Legs] < 0f && stepAt[leg ^ 1] < 0f)
                { stepAt[leg] = now; stepFrom[leg] = planted[leg]; }
                if (stepAt[leg] >= 0f)
                {
                    var u = Mathf.Clamp01((now - stepAt[leg]) / StepSeconds);
                    planted[leg] = Vector3.Lerp(stepFrom[leg], foot, u) + Vector3.up * (.45f * Mathf.Sin(u * Mathf.PI));
                    if (u >= 1f) stepAt[leg] = -1f;
                }
                rig.PlaceLeg(leg, planted[leg]);
            }
        }

        private void Speak(WardenCueState next, BossEncounterSnapshot boss, float now)
        {
            if (boss.Phase == BossEncounterPhase.Active && lastHealth >= 0f && boss.Health < lastHealth - .001f)
            {
                flinch = 1f;
                if (boss.Health > 0f) voice.PlayOneShot(WardenSounds.Clip(WardenSounds.Id.Hit), .8f);
            }
            lastHealth = boss.Phase == BossEncounterPhase.Active ? boss.Health : -1f;

            var restarted = next.IsAttack && next.Cue == Current.Cue && next.Progress < Current.Progress - .3f;
            if (next.Cue != Current.Cue || restarted)
            {
                struck = false;
                switch (next.Cue)
                {
                    case WardenCue.Alert:
                        if (Current.Cue == WardenCue.Patrol && now >= nextGrowl) { nextGrowl = now + 8f; Say(WardenSounds.Id.Growl); }
                        break;
                    case WardenCue.Slam: Say(WardenSounds.Id.Slam); break;
                    case WardenCue.Sweep: Say(WardenSounds.Id.Sweep); break;
                    case WardenCue.Lantern: Say(WardenSounds.Id.Lantern); break;
                    case WardenCue.Exposed: Say(WardenSounds.Id.Exposed); break;
                    case WardenCue.Defeated: Say(WardenSounds.Id.Defeated); break;
                }
            }
            if (next.IsAttack && next.Progress >= 1f && !struck)
            { struck = true; voice.Stop(); Say(WardenSounds.Id.Strike); }
            if (next.Cue == WardenCue.Patrol && now >= nextCreak) { nextCreak = now + 9f; voice.PlayOneShot(WardenSounds.Clip(WardenSounds.Id.Creak), .45f); }
        }

        private void Say(WardenSounds.Id id) { voice.clip = WardenSounds.Clip(id); voice.volume = 1f; voice.Play(); }
    }
}
