using System;
using System.Collections.Generic;
using DeepDive.Core.Contracts;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace DeepDive.World
{
    // One live fish. Health, the death decision and the resulting CaptureResult are owned here
    // (docs/plan/CONTRACTS.md: "Canlilar ve dunya | Utku | ... AI, vurulma/olum, av nesnesi").
    //
    // P2-A finds this component by raycasting from the diver on the host and calls
    // TryApplyHarpoonHit directly (NetworkPlayer.FindTarget<IHarpoonTarget>), which is why no
    // target id travels in HarpoonHit: the resolved component is the target.
    //
    // Death hands the fish over to the CatchObject on the same NetworkObject, which builds the
    // capture with its own id and takes over as the pickup target.
    //
    // Swimming runs on the host only and moves the transform; NetworkTransform replicates the
    // result, so a client never runs the AI and never decides where a fish is.
    [RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(CatchObject))]
    public sealed class FishActor : NetworkBehaviour, IHarpoonTarget, IFishSpecimen
    {
        [SerializeField] private SpeciesDefinition species;
        [Tooltip("Which colliders may count as a diver. Divers are recognised by their CharacterController.")]
        [SerializeField] private LayerMask threatLayers = ~0;

        // Replicated for client-side hit feedback later; the host is the only writer.
        private readonly NetworkVariable<float> health = new NetworkVariable<float>();
        // Night behavior is decided only by the shared host clock; guests observe the
        // replicated state and the host-moved transform. No client-side fish AI.
        private readonly NetworkVariable<bool> nightActive = new NetworkVariable<bool>();
        // #310: how big this specimen looks, from the weight the host rolled (FishSize). Written by the host only,
        // read by every view, applied to the whole fish so the model and its collider agree.
        private readonly NetworkVariable<float> sizeScale = new NetworkVariable<float>(1f);
        private Vector3 baseScale;
        private bool baseScaleKnown;
        private Light nightGlow;

        private readonly List<Vector3> threats = new List<Vector3>();
        // #311: the host's live fish, so a schooling fish can find its mates without a scene search every step.
        private static readonly List<FishActor> Live = new List<FishActor>();
        private readonly List<Vector3> mates = new List<Vector3>();

        private FishHealth state;
        private FishMotion motion;
        private IWaterBounds habitat;
        private SwimTuning tuning;
        private int weightGrams;
        private string specimenId = "";
        private Renderer[] visuals;
        private Collider[] colliders;
        private bool[] visualEnabled, colliderEnabled;
        private Animation[] swimClips;
        private Animator[] swimAnimators;
        private bool[] clipEnabled, animatorEnabled;
        private bool? swimPresentation;
        private Vector3 lastVisualPosition;
        private float lastVisualSample;
        private float visualPlaybackRate = 1f;
        private bool hasVisualSample;
        private bool[] cosmeticClips;
        private float[] authoredClipSpeeds;

        // Cosmetic only: every peer reads replicated health, not its local host-only
        // FishHealth instance. Preserve authored disabled components over scene reuse.
        public void SetSwimPresentation(bool alive)
        {
            if (swimClips == null)
            {
                swimClips = GetComponentsInChildren<Animation>(true);
                swimAnimators = GetComponentsInChildren<Animator>(true);
                clipEnabled = Array.ConvertAll(swimClips, a => a.enabled);
                animatorEnabled = Array.ConvertAll(swimAnimators, a => a.enabled);
                cosmeticClips = new bool[swimClips.Length];
                authoredClipSpeeds = new float[swimClips.Length];
                for (var i = 0; i < swimClips.Length; i++)
                {
                    var clip = swimClips[i];
                    // Never cull or retime an animation on the authoritative root,
                    // a collider hierarchy or a nested network object.
                    cosmeticClips[i] = clip.transform != transform &&
                        clip.GetComponentInChildren<Collider>(true) == null &&
                        clip.GetComponentInChildren<NetworkObject>(true) == null &&
                        clip.GetComponentInChildren<Renderer>(true) != null;
                    var state = clip.clip != null ? clip[clip.clip.name] : null;
                    authoredClipSpeeds[i] = state != null ? state.speed : 1f;
                    if (cosmeticClips[i]) clip.cullingType = AnimationCullingType.BasedOnRenderers;
                }
            }
            if (swimPresentation == alive) return;
            swimPresentation = alive;
            hasVisualSample = false;
            visualPlaybackRate = 1f;
            for (var i = 0; i < swimClips.Length; i++)
            {
                var clip = swimClips[i];
                if (clip == null) continue;
                if (!alive) clip.Stop();
                clip.enabled = alive && clipEnabled[i];
                if (clip.enabled && clip.playAutomatically && clip.clip != null)
                {
                    var playback = clip[clip.clip.name];
                    if (cosmeticClips[i] && playback != null) playback.speed = authoredClipSpeeds[i];
                    clip.Play();
                }
            }
            for (var i = 0; i < swimAnimators.Length; i++)
                if (swimAnimators[i] != null) swimAnimators[i].enabled = alive && animatorEnabled[i];
        }

        private void SetPresent(bool present)
        {
            if (visuals == null)
            {
                visuals = GetComponentsInChildren<Renderer>(true);
                colliders = GetComponentsInChildren<Collider>(true);
                visualEnabled = Array.ConvertAll(visuals, r => r.enabled);
                colliderEnabled = Array.ConvertAll(colliders, c => c.enabled);
            }
            for (var i = 0; i < visuals.Length; i++) if (visuals[i] != null) visuals[i].enabled = present && visualEnabled[i];
            for (var i = 0; i < colliders.Length; i++) if (colliders[i] != null) colliders[i].enabled = present && colliderEnabled[i];
        }

        // Host-side notification. Raised once, only when a valid capture could be produced.
        public event Action<FishActor, CaptureResult> Died;

        public SpeciesDefinition Species => species;
        public float Health => health.Value;
        public int WeightGrams => weightGrams;
        public string SpecimenId => specimenId;
        public bool IsDead => state != null && state.IsDead;
        public bool NightActive => nightActive.Value;
        public bool NightGlowVisible => nightGlow != null && nightGlow.enabled;
        public bool IsFleeing => motion != null && motion.IsFleeing;
        public bool IsHiding => motion != null && motion.Hiding;
        public Vector3 Home => motion != null ? motion.Home : transform.position;
        public SwimStyle Style => species != null ? species.Swim.Style : SwimStyle.Wanderer;
        public float LastSwimSpeed { get; private set; }
        public float SizeScale => sizeScale.Value;

        // The authored scale, read before NGO can sync the host's (already sized) transform onto this copy; taking it
        // later would size a guest's fish twice.
        private void Awake()
        {
            baseScale = transform.localScale * ModelLengthFactor();
            baseScaleKnown = true;
            FitColliderToBody();
        }

        // #310 (Mehmet, 21 Nov): the harpoon's ray hits this capsule, which was authored 1.1 m long round a 0.25 m model
        // and grew with it to ~4.4x the drawn fish. It now wraps the drawn body (its length along the longest side, its
        // radius the mean half of the other two) with this much headroom, in the fish's own space, so it still grows
        // with the reference length and the specimen's size.
        public const float BodyColliderTolerance = 1.2f;

        public void FitColliderToBody()
        {
            if (!TryGetComponent<CapsuleCollider>(out var capsule)) return;
            if (!FittedCapsule(transform, GetComponentsInChildren<Renderer>(true), BodyColliderTolerance,
                    out var center, out var radius, out var height, out var direction)) return;
            capsule.direction = direction;
            capsule.center = center;
            capsule.radius = radius;
            capsule.height = height;
        }

        // The drawn body's box in `root`'s space, from each mesh's own bounds, then the capsule round it.
        public static bool FittedCapsule(Transform root, IEnumerable<Renderer> renderers, float tolerance,
            out Vector3 center, out float radius, out float height, out int direction)
        {
            center = Vector3.zero; radius = height = 0f; direction = 2;
            var any = false;
            var box = new Bounds();
            var toRoot = root.worldToLocalMatrix;
            foreach (var r in renderers)
            {
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer skinned) mesh = skinned.sharedMesh;
                else if (r is MeshRenderer && r.TryGetComponent<MeshFilter>(out var filter)) mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                var toRootFromMesh = toRoot * r.transform.localToWorldMatrix;
                for (var i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = toRootFromMesh.MultiplyPoint3x4(corner);
                    if (!any) { box = new Bounds(p, Vector3.zero); any = true; }
                    else box.Encapsulate(p);
                }
            }
            if (!any) return false;
            var size = box.size;
            direction = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            var across = (size[(direction + 1) % 3] + size[(direction + 2) % 3]) / 4f;
            radius = across * tolerance;
            height = Mathf.Max(size[direction] * tolerance, radius * 2f);
            center = box.center;
            return radius > 0.001f;
        }

        // #310: how much the authored fish must grow for a mid-weight specimen to be the species' reference length.
        public float ModelLengthFactor()
        {
            var reference = species != null ? species.ReferenceLengthMetres : 0f;
            var model = DrawnLength();
            return reference > 0f && model > 0.01f ? reference / model : 1f;
        }

        // The longest side of the model as authored, in metres, whichever way it faces.
        public float DrawnLength()
        {
            var length = 0f;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                var size = r.localBounds.size;
                var scale = r.transform.lossyScale;
                length = Mathf.Max(length, Mathf.Max(size.x * Mathf.Abs(scale.x), size.y * Mathf.Abs(scale.y), size.z * Mathf.Abs(scale.z)));
            }
            return length;
        }

        private void ApplySize(float previous, float scale) => ApplySize(scale);

        private void ApplySize(float scale)
        {
            if (!baseScaleKnown) { baseScale = transform.localScale; baseScaleKnown = true; }
            transform.localScale = baseScale * (scale > 0f ? scale : 1f);
        }

        public override void OnNetworkSpawn()
        {
            SetPresent(true);
            // A retained object may still hold its previous dead health until the host initializes it.
            SetSwimPresentation(false);
            sizeScale.OnValueChanged -= ApplySize;
            sizeScale.OnValueChanged += ApplySize;
            ApplySize(sizeScale.Value);
            if (species != null && species.SpeciesId == P45WorldRules.NightActiveSpeciesId)
            {
                if (nightGlow == null) nightGlow = gameObject.AddComponent<Light>();
                nightGlow.type = LightType.Point;
                nightGlow.color = new Color(0.25f, 0.80f, 0.88f);
                nightGlow.range = 2f;
                nightGlow.intensity = 0.6f;
                nightGlow.enabled = false;
            }
            if (!IsServer) return;
            if (species == null)
            {
                Debug.LogError($"P2_FISH_INVALID object={name} reason=species is not assigned", this);
                return;
            }
            if (!species.IsValid(out var error))
            {
                Debug.LogError($"P2_FISH_INVALID object={name} reason={error}", this);
                return;
            }
            var random = new System.Random();
            state = new FishHealth(species.MaxHealth);
            // Rolled once at spawn so the weight does not depend on when the fish dies.
            weightGrams = species.RollWeightGrams(random);
            sizeScale.Value = FishSize.ScaleFor(weightGrams, species.Weight);
            ApplySize(sizeScale.Value);
            specimenId = Guid.NewGuid().ToString("N");
            tuning = species.Swim;
            // Where the fish was placed is the home it wanders around.
            motion = new FishMotion(tuning, transform.position, random);
            habitat = new HabitatWaterBounds(SwimVolumeBounds.Instance, transform.position);
            if (!Live.Contains(this)) Live.Add(this);
            health.Value = state.Health;
            SetSwimPresentation(true);
        }

        // Host-only. A dead fish is a catch lying on the ground, so it stops swimming the
        // moment it dies and simply stays where it fell.
        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || motion == null || state == null || state.IsDead) return;

            var activity = 1f;
            if (species != null && species.SpeciesId == P45WorldRules.NightActiveSpeciesId &&
                DayLock.StateProvider != null)
            {
                var day = DayLock.StateProvider();
                activity = P45WorldRules.SpeciesActivity(species.SpeciesId, day.ClockMinute, day.Phase);
            }
            nightActive.Value = activity > 1f;
            GatherThreats();
            var position = transform.position;
            var next = motion.Step(position, threats, Time.fixedDeltaTime, habitat, activity, GatherCompany(position));
            LastSwimSpeed = Vector3.Distance(position, next) / Time.fixedDeltaTime;
            if (next == position) return;

            var heading = next - position;
            transform.position = next;
            // Only yaw/pitch toward travel when there is a horizontal component; a straight
            // vertical heading has no usable look rotation against world up.
            var flat = new Vector3(heading.x, 0f, heading.z);
            if (flat.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(heading.normalized, Vector3.up);
        }

        // Presentation only: estimate speed from the replicated transform so
        // the same visual rule works for host and guest, with no new network field.
        public static float VisualSwimPlaybackRate(float speed, float cruiseSpeed)
        {
            if (float.IsNaN(speed) || float.IsInfinity(speed) || speed < 0f ||
                float.IsNaN(cruiseSpeed) || float.IsInfinity(cruiseSpeed) || cruiseSpeed <= 0f) return 1f;
            return Mathf.Clamp(.55f + .45f * speed / cruiseSpeed, .55f, 1.8f);
        }

        private void UpdateVisualSwimRate()
        {
            if (species == null || swimClips == null || swimClips.Length == 0) return;
            var now = Time.unscaledTime;
            if (!hasVisualSample)
            {
                lastVisualPosition = transform.position;
                lastVisualSample = now;
                hasVisualSample = true;
                return;
            }
            var elapsed = now - lastVisualSample;
            if (elapsed < .15f) return;
            var distance = Vector3.Distance(transform.position, lastVisualPosition);
            lastVisualPosition = transform.position;
            lastVisualSample = now;
            var swim = species.Swim;
            // A long frame or placement correction must not cause a tail burst.
            var target = elapsed > .6f || distance > Mathf.Max(2f, swim.FleeSpeed * elapsed * 2f)
                ? 1f : VisualSwimPlaybackRate(distance / elapsed, swim.SwimSpeed);
            visualPlaybackRate = Mathf.MoveTowards(visualPlaybackRate, target, elapsed * 2f);
            for (var i = 0; i < swimClips.Length; i++)
            {
                var clip = swimClips[i];
                if (!cosmeticClips[i] || clip == null || !clip.enabled || clip.clip == null) continue;
                var playback = clip[clip.clip.name];
                if (playback != null) playback.speed = authoredClipSpeeds[i] * visualPlaybackRate;
            }
        }

        private void LateUpdate()
        {
            var alive = IsSpawned && health.Value > 0f;
            SetSwimPresentation(alive);
            if (alive) UpdateVisualSwimRate();
            if (nightGlow != null) nightGlow.enabled = alive && nightActive.Value;
        }

        public override void OnNetworkDespawn()
        {
            SetPresent(false);
            SetSwimPresentation(false);
            Live.Remove(this);
            sizeScale.OnValueChanged -= ApplySize;
            // A living scene fish can despawn and respawn in the same frame at next dive.
            // Destroy is deferred; adding another Light then fails (only one is allowed).
            // Retain its component just like the renderer/collider, but never leave it lit.
            if (nightGlow != null) nightGlow.enabled = false;
            base.OnNetworkDespawn();
        }

        // The living fish of this species within school reach, and whether one of them is running from a diver close
        // enough for this fish to notice. Only schooling species ask.
        private FishCompany GatherCompany(Vector3 position)
        {
            if (motion.Style != SwimStyle.School) return default;
            mates.Clear();
            var alarmed = false;
            var alarmThreat = Vector3.zero;
            var nearestAlarm = float.MaxValue;
            for (var i = 0; i < Live.Count; i++)
            {
                var other = Live[i];
                if (other == this || other == null || other.motion == null || other.state == null || other.state.IsDead) continue;
                if (other.species != species) continue;
                var at = other.transform.position;
                var distance = (at - position).sqrMagnitude;
                if (distance > FishMotion.SchoolRadius * FishMotion.SchoolRadius) continue;
                mates.Add(at);
                if (other.motion.SeesThreat && distance < FishMotion.AlarmRadius * FishMotion.AlarmRadius && distance < nearestAlarm)
                {
                    alarmed = true;
                    alarmThreat = other.motion.LastThreat;
                    nearestAlarm = distance;
                }
            }
            return new FishCompany(mates, alarmed, alarmThreat);
        }

        // Divers are found by their CharacterController rather than by Mehmet's NetworkPlayer
        // type, so World does not reach into another module's gameplay classes to see them.
        // #327: every fish swept every collider within its flee radius each physics step (sea bed, rocks, reef) and walked
        // up each one's parents looking for a diver: the costliest game script on the main thread in the world profile.
        // The divers are the scene's few CharacterControllers, gathered once a frame for all fish; a diver counts when the
        // nearest point of its capsule is inside the radius, as with the overlap query. The 16-slot overlap buffer could
        // also fill with scenery in the reef and miss a diver altogether; this list cannot.
        private static CharacterController[] divers = new CharacterController[0];
        private static int diversFrame = -1;

        private static CharacterController[] Divers()
        {
            if (diversFrame != Time.frameCount)
            {
                diversFrame = Time.frameCount;
                divers = FindObjectsByType<CharacterController>(FindObjectsSortMode.None);
            }
            return divers;
        }

        private void GatherThreats()
        {
            threats.Clear();
            if (tuning.FleeRadius <= 0f) return;
            var position = transform.position;
            var radiusSq = tuning.FleeRadius * tuning.FleeRadius;
            foreach (var diver in Divers())
            {
                if (diver == null || !diver.enabled || !diver.gameObject.activeInHierarchy) continue;
                if ((threatLayers.value & (1 << diver.gameObject.layer)) == 0) continue;
                if ((diver.ClosestPoint(position) - position).sqrMagnitude > radiusSq) continue;
                threats.Add(diver.transform.position);
            }
        }

        public PlayerActionResult TryApplyHarpoonHit(HarpoonHit hit)
        {
            // IsSpawned is checked first: reading IsServer off an unspawned behaviour depends on
            // a live NetworkManager. Health is host-authoritative, so a client never applies one.
            if (!IsSpawned || !IsServer) return PlayerActionResult.Rejected;
            if (state == null) return PlayerActionResult.InvalidTarget;

            switch (state.ApplyDamage(hit.PlayerId, hit.RequestId, hit.Damage))
            {
                case FishHitOutcome.Duplicate:
                    return PlayerActionResult.DuplicateRequest;
                case FishHitOutcome.AlreadyDead:
                    return PlayerActionResult.InvalidTarget;
                case FishHitOutcome.Ignored:
                    return PlayerActionResult.Rejected;
                case FishHitOutcome.Applied:
                    health.Value = state.Health;
                    return PlayerActionResult.Accepted;
                case FishHitOutcome.Killed:
                    health.Value = state.Health;
                    Die(hit.PlayerId);
                    return PlayerActionResult.Accepted;
                default:
                    return PlayerActionResult.Rejected;
            }
        }

        private void Die(PlayerId killer)
        {
            // The same NetworkObject becomes a catch on death. Clear the replicated night
            // indicator immediately so clients never render a glowing dead fish.
            nightActive.Value = false;
            SetSwimPresentation(false);
            var catchObject = GetComponent<CatchObject>();
            if (catchObject == null)
            {
                Debug.LogError($"P2_FISH_DEAD_NO_CATCH object={name} reason=CatchObject is missing", this);
                return;
            }

            // The capture is built by the catch object so CatchObjectId is the id of the thing a
            // diver can actually pick up. Fails when no dive is live: nothing Mert's bag could
            // accept, so no capture is invented. The fish is still dead, it just leaves nothing.
            if (!catchObject.TryBecomeCatch(species.SpeciesId, weightGrams, out var capture, specimenId))
            {
                Debug.LogWarning($"P2_FISH_DEAD_NO_DIVE object={name} species={species.SpeciesId} killer={killer}", this);
                return;
            }

            Debug.Log($"P2_FISH_DEAD capture={capture.CaptureId} dive={capture.DiveId} " +
                      $"species={capture.SpeciesId} grams={capture.WeightGrams} " +
                      $"catchObject={capture.CatchObjectId} killer={killer}");
            Died?.Invoke(this, capture);
        }
    }
}
