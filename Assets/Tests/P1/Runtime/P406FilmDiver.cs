using System.Collections.Generic;
using System.Linq;
using DeepDive.Core.Contracts;
using DeepDive.World;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #406: three ways to film a fish.
    // Below: stay outside its flee radius and as far under it as the water allows. The fish looks at the diver's feet, the camera is 1.55 m higher.
    // Chase: swim straight at it.
    // Shot:  kill it first, then film the body.
    public enum FilmTactic { Below, Chase, Shot }

    // The diver of both #406 measurements (the real-game trial and the editor table), so that they answer the same question. It swims with a
    // full stick; its hand is either perfect (0, 0) or late and unsteady. It decides nothing about the shot: the game's own rules judge that.
    public sealed class FilmDiver
    {
        public const float EyeAboveFeet = 1.55f;     // NetworkDiver.prefab camera, under water
        public const float FilmDistance = 2.2f;      // comfortably inside the 3.17 m where a perfectly centred fish reaches the top tier
        public const float FleeMargin = 0.35f;
        private const float SteepestDown = 0.985f;   // 80 degrees; the look clamps at 85
        private const float ShakeSeconds = 0.6f;

        private readonly float fleeRadius, lateSeconds, shakeDegrees, filmDistance;
        private readonly System.Random random;
        private readonly Queue<KeyValuePair<float, Vector3>> seen = new Queue<KeyValuePair<float, Vector3>>();
        private float clock, shakeYaw, shakePitch;
        private Vector3 believed;

        public FilmTactic Tactic { get; }

        public FilmDiver(FilmTactic tactic, float fleeRadius, float lateSeconds, float shakeDegrees, int seed, float filmDistance = FilmDistance)
        {
            Tactic = tactic;
            this.fleeRadius = fleeRadius;
            this.lateSeconds = lateSeconds;
            this.shakeDegrees = shakeDegrees;
            this.filmDistance = filmDistance;
            random = new System.Random(seed);
        }

        // swim: world direction, length 0..1 of the diver's swim speed.
        public void Step(Vector3 feet, Vector3 eye, Vector3 fish, bool fishDead, float floor, float deltaTime,
            out Vector3 swim, out float yaw, out float pitch)
        {
            clock += deltaTime;
            seen.Enqueue(new KeyValuePair<float, Vector3>(clock, fish));
            if (seen.Count == 1) believed = fish;
            while (seen.Count > 0 && seen.Peek().Key <= clock - lateSeconds) believed = seen.Dequeue().Value;

            var pull = Mathf.Clamp01(deltaTime / ShakeSeconds);
            var kick = shakeDegrees * Mathf.Sqrt(2f * pull);
            shakeYaw += -shakeYaw * pull + Gauss() * kick;
            shakePitch += -shakePitch * pull + Gauss() * kick;

            var look = believed - eye;
            var flat = new Vector2(look.x, look.z).magnitude;
            yaw = Mathf.Atan2(look.x, look.z) * Mathf.Rad2Deg + shakeYaw / Mathf.Max(0.2f, look.magnitude <= 0f ? 1f : flat / look.magnitude);
            pitch = Mathf.Clamp(-Mathf.Atan2(look.y, flat) * Mathf.Rad2Deg + shakePitch, -85f, 85f);
            swim = Tactic == FilmTactic.Below && !fishDead ? HoldBelow(feet, floor) : Approach(look);
        }

        private Vector3 Approach(Vector3 look) =>
            look.magnitude <= filmDistance ? Vector3.zero : look.normalized;

        private Vector3 HoldBelow(Vector3 feet, float floor)
        {
            var reach = fleeRadius + FleeMargin;
            var from = feet - believed;
            // Too near: straight away from the fish before anything else.
            if (from.magnitude < reach - 0.1f) return from.sqrMagnitude < 0.0001f ? Vector3.down : from.normalized;
            var down = Mathf.Clamp(believed.y - floor - 0.25f, 0f, reach * SteepestDown);
            var bearing = new Vector3(from.x, 0f, from.z);
            bearing = bearing.sqrMagnitude < 0.0001f ? Vector3.forward : bearing.normalized;
            var stand = believed + Vector3.down * down + bearing * Mathf.Sqrt(Mathf.Max(0f, reach * reach - down * down));
            return Vector3.ClampMagnitude((stand - feet) * 3f, 1f);
        }

        private float Gauss()
        {
            var u = 1.0 - random.NextDouble();
            return (float)(System.Math.Sqrt(-2.0 * System.Math.Log(u)) * System.Math.Sin(2.0 * System.Math.PI * random.NextDouble()));
        }
    }

    // One simulated take with the game's own fish, water, light and quality rules. No walls in the diver's way, no school, no second diver.
    public static class FilmTable
    {
        public const float Dt = 0.02f, SwimSpeed = 3f, TakeSeconds = 14.4f;
        private const float GiveUpSeconds = 25f, FieldOfView = 60f;

        // Seconds late and degrees of shake. The last two are assumptions about players, not measurements.
        public static readonly (string Name, float Late, float Shake)[] Hands = { ("perfect", 0f, 0f), ("typical", 0.2f, 4f), ("clumsy", 0.35f, 8f) };

        public sealed class BoxWater : IWaterBounds
        {
            private readonly Bounds[] boxes;
            public BoxWater(IEnumerable<Bounds> boxes) => this.boxes = boxes.ToArray();
            public bool Contains(Vector3 point)
            {
                for (var i = 0; i < boxes.Length; i++) if (boxes[i].Contains(point)) return true;
                return false;
            }
        }

        public struct Outcome
        {
            public bool Started;
            public int Quality, BestStop;   // at the end of the take, and had the diver stopped at its best moment
            public float Valid, Score, Distance, TurnsPerSecond, Travelled;   // sharp turns of the fish and how far it got while filmed
        }

        public static Outcome Film(SwimTuning swim, Vector3 home, float radius, float depth, IWaterBounds water, RecordingQualityTable table,
            FilmTactic tactic, CameraTier tier, float late, float shake, int seed, float filmDistance = FilmDiver.FilmDistance)
        {
            var random = new System.Random(seed * 7919 + 13);
            var motion = new FishMotion(swim, home, random);
            var habitat = new HabitatWaterBounds(water, home);
            var threats = new List<Vector3>();
            var fish = home;
            for (var i = random.Next(100, 900); i > 0; i--) fish = motion.Step(fish, threats, Dt, habitat);
            var outcome = new Outcome();
            if (!TryStand(fish, water, random, out var feet)) return outcome;
            var diver = new FilmDiver(tactic, swim.FleeRadius, late, shake, seed, filmDistance);
            var noon = DaylightModel.Evaluate(12 * 60, DayPhase.Running, 17);
            float filming = -1f, weighted = 0f, distances = 0f;
            int steps = 0, turns = 0;
            Vector3 heading = Vector3.zero, first = fish;
            threats.Add(feet);
            for (var time = 0f; time < GiveUpSeconds + TakeSeconds && filming < TakeSeconds; time += Dt)
            {
                threats[0] = feet;
                var was = fish;
                fish = motion.Step(fish, threats, Dt, habitat);
                var eye = feet + Vector3.up * FilmDiver.EyeAboveFeet;
                diver.Step(feet, eye, fish, false, SeabedProfile.FloorHeight(feet.x, feet.z), Dt, out var move, out var yaw, out var pitch);
                var next = feet + move * (SwimSpeed * Dt);
                next.y = Mathf.Max(next.y, SeabedProfile.FloorHeight(next.x, next.z) + 0.05f);
                if (water.Contains(next) && water.Contains(next + Vector3.up * 1.8f)) feet = next;

                var forward = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
                var distance = Vector3.Distance(eye, fish);
                if (filming < 0f)
                {
                    if (time > GiveUpSeconds) return outcome;
                    var ready = tactic == FilmTactic.Chase ? distance < filmDistance + 1.8f || time > 6f
                        : Vector3.Distance(feet, fish) < swim.FleeRadius + 0.8f || time > 8f;
                    if (!ready || Vector3.Angle(forward, fish - eye) > 4f) continue;
                    filming = 0f;
                    first = fish;
                    outcome.Started = true;
                }
                filming += Dt;
                // The fish keeps to within a few metres of its home's depth; its light is taken at its own.
                var sample = RecordingCameraRules.Sample(eye, forward, FieldOfView, fish, radius, false, table.Framing, tier,
                    RecordingCameraRules.Light01(noon, depth + home.y - fish.y));
                if (sample.IsValid) { outcome.Valid += Dt; weighted += sample.Score01 * Dt; }
                distances += distance; steps++;
                if (Vector3.Dot(fish - was, heading) < 0f) turns++;
                if (fish != was) heading = fish - was;
                outcome.Score = outcome.Valid > 0f ? weighted / outcome.Valid : 0f;
                outcome.Quality = table.Evaluate(outcome.Score, outcome.Valid);
                outcome.BestStop = Mathf.Max(outcome.BestStop, outcome.Quality);
            }
            outcome.Distance = distances / Mathf.Max(1, steps);
            outcome.TurnsPerSecond = turns / Mathf.Max(Dt, filming);
            outcome.Travelled = Vector3.Distance(first, fish);
            return outcome;
        }

        private static bool TryStand(Vector3 fish, IWaterBounds water, System.Random random, out Vector3 feet)
        {
            var turn = random.Next(16);
            foreach (var down in new[] { .7f, .45f, .2f, 0f })
                for (var i = 0; i < 16; i++)
                {
                    var flat = Quaternion.Euler(0f, (turn + i) * 22.5f, 0f) * Vector3.forward * Mathf.Sqrt(1f - down * down);
                    feet = fish + (flat + Vector3.down * down) * 8f;
                    if (water.Contains(feet) && water.Contains(feet + Vector3.up * 1.8f) && feet.y > SeabedProfile.FloorHeight(feet.x, feet.z) + 0.3f) return true;
                }
            feet = default;
            return false;
        }
    }
}
