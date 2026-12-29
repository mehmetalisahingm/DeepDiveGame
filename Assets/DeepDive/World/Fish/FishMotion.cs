using System.Collections.Generic;
using UnityEngine;

namespace DeepDive.World
{
    // Swim rules for one fish: wander near home, run from the nearest diver, never leave the
    // water. Pure state object like FishHealth, so the maths is tested without NGO or a scene.
    // The host is the only caller (docs/plan/CONTRACTS.md: results-bearing decisions are the
    // host's); clients just receive the replicated transform.
    // #311: what one fish knows of the others of its species nearby, gathered by the host each step. Empty for
    // styles that ignore company.
    public readonly struct FishCompany
    {
        public readonly IReadOnlyList<Vector3> Mates;
        public readonly bool Alarmed;
        public readonly Vector3 AlarmThreat;

        public FishCompany(IReadOnlyList<Vector3> mates, bool alarmed, Vector3 alarmThreat)
        {
            Mates = mates;
            Alarmed = alarmed;
            AlarmThreat = alarmThreat;
        }
    }

    public sealed class FishMotion
    {
        public const float SchoolRadius = 10f, AlarmRadius = 8f, MateSpacing = 0.9f, LurkerHideDistance = 0.4f;
        private const float ArriveDistance = 0.6f;
        private const float MinLookAhead = 0.75f;
        private const float VerticalWanderFactor = 0.5f;
        private const int WanderAttempts = 8;
        private const float Epsilon = 0.0001f;
        // #406: running along the edge of the water. How long the edge is remembered after the last touch, how long a
        // cornered fish holds its dash past the diver, and how much a new heading must beat the present one.
        private const float EdgeSeconds = 0.6f, DashSeconds = 0.8f, KeepHeading = 0.6f;
        // A fish that has just got away swims on a moment before it turns back to wandering.
        private const float SettleSeconds = 0.8f;
        private const int EdgeHeadings = 16;
        private static readonly float[] EdgePitches = { float.NaN, 0f, 0.5f };

        private readonly SwimTuning tuning;
        private readonly System.Random random;
        private readonly Vector3 home;
        private Vector3 wanderTarget;
        private float repathTimer;
        private Vector3 edgeHeading;
        private float edgeTimer, dashTimer, settleTimer;

        public FishMotion(SwimTuning tuning, Vector3 home, System.Random random)
        {
            this.tuning = tuning;
            this.home = IsFinite(home) ? home : Vector3.zero;
            this.random = random ?? new System.Random();
            wanderTarget = this.home;
        }

        public Vector3 Home => home;
        public Vector3 WanderTarget => wanderTarget;
        public bool IsFleeing { get; private set; }
        // The diver this fish is running from (its own or a schoolmate's), while IsFleeing.
        public Vector3 LastThreat { get; private set; }
        public bool Hiding { get; private set; }
        public bool SeesThreat { get; private set; }
        public SwimStyle Style => tuning.Style;

        // Seconds between wander targets: cruisers hold a heading, schools re-form often.
        public static float RepathSecondsFor(SwimStyle style) =>
            style == SwimStyle.Cruiser ? 8f : style == SwimStyle.Lurker ? 6f : style == SwimStyle.School ? 3f : 4f;

        // Returns where the fish should be after deltaTime. Never returns a point outside the
        // water: when the only way forward would leave it, the fish holds position instead.
        public Vector3 Step(Vector3 position, IReadOnlyList<Vector3> threats, float deltaTime, IWaterBounds water,
            float activityMultiplier = 1f, FishCompany company = default)
        {
            if (!IsFinite(position) || !IsFinite(deltaTime) || deltaTime <= 0f) return position;

            IsFleeing = TryFindNearestThreat(position, threats, tuning.FleeRadius, out var threat);
            // Only a fish that sees the diver itself raises the alarm; one running because a mate ran does not, or two
            // schoolmates would keep each other running long after the diver left.
            SeesThreat = IsFleeing;
            // A school bolts together: a mate running from a diver is reason enough.
            if (!IsFleeing && tuning.Style == SwimStyle.School && company.Alarmed && IsFinite(company.AlarmThreat))
            {
                IsFleeing = true;
                threat = company.AlarmThreat;
            }
            if (IsFleeing) LastThreat = threat;
            Hiding = false;
            // A lurker goes back to its rock, then stays put while the diver is near.
            if (IsFleeing && tuning.Style == SwimStyle.Lurker &&
                (home - position).sqrMagnitude <= LurkerHideDistance * LurkerHideDistance)
            {
                Hiding = true;
                return position;
            }
            // Activity only changes peaceful swimming; flee speed and water bounds remain unchanged.
            var safeActivity = float.IsNaN(activityMultiplier) || float.IsInfinity(activityMultiplier)
                ? 1f : Mathf.Clamp(activityMultiplier, 1f, 1.5f);
            var speed = IsFleeing ? tuning.FleeSpeed : tuning.SwimSpeed * safeActivity;
            var direction = IsFleeing
                ? (tuning.Style == SwimStyle.Lurker ? Direction(position, home) : FleeDirection(position, threat))
                : WanderDirection(position, deltaTime, water, company);
            if (direction == Vector3.zero) return position;

            // Turn before touching the wall rather than after: probe a point ahead and steer
            // home if it is already outside. This is what keeps the fish off the boundary.
            var lookAhead = Mathf.Max(MinLookAhead, speed * deltaTime * 4f);
            if (tuning.Style != SwimStyle.Lurker)
            {
                // Just out of the diver's reach it keeps going, at its easy speed; turning straight back would only
                // bring it into reach again.
                settleTimer = IsFleeing ? SettleSeconds : settleTimer - deltaTime;
                if (settleTimer > 0f)
                    direction = AlongTheEdge(position, FleeDirection(position, LastThreat), speed * deltaTime, lookAhead, deltaTime, water);
                else edgeTimer = dashTimer = 0f;
            }
            if (water != null && !water.Contains(position + direction * lookAhead))
            {
                direction = Direction(position, home);
                if (direction == Vector3.zero) return position;
            }

            var next = position + direction * (speed * deltaTime);
            if (water != null && !water.Contains(next)) return position;
            return next;
        }

        // Nearest diver inside the radius. Ties do not matter; any nearest one is a fine escape
        // reference. Non-finite entries are skipped rather than poisoning the comparison.
        public static bool TryFindNearestThreat(Vector3 position, IReadOnlyList<Vector3> threats,
            float radius, out Vector3 nearest)
        {
            nearest = Vector3.zero;
            if (threats == null || threats.Count == 0 || !IsFinite(radius) || radius <= 0f) return false;

            var bestDistance = radius * radius;
            var found = false;
            for (var i = 0; i < threats.Count; i++)
            {
                var threat = threats[i];
                if (!IsFinite(threat)) continue;
                var distance = (threat - position).sqrMagnitude;
                if (distance > bestDistance) continue;
                bestDistance = distance;
                nearest = threat;
                found = true;
            }
            return found;
        }

        // Straight away from the diver. A diver standing exactly on the fish would give a zero
        // vector, so fall back to a fixed heading instead of dividing by zero.
        public static Vector3 FleeDirection(Vector3 position, Vector3 threat)
        {
            var away = Direction(threat, position);
            return away == Vector3.zero ? Vector3.forward : away;
        }

        // A fleeing fish that meets the edge of its water runs along it instead of turning for home: home is towards the
        // diver, so the next step fled again and the fish shook in place (#406). Of the open headings it takes the one
        // most away from the diver, favouring the one it already has. With only headings towards the diver left it is
        // cornered: it picks one and dashes past, rather than changing its mind every step.
        private Vector3 AlongTheEdge(Vector3 position, Vector3 away, float step, float lookAhead, float deltaTime, IWaterBounds water)
        {
            edgeTimer -= deltaTime;
            dashTimer -= deltaTime;
            if (!Open(position, away, step, lookAhead, water)) edgeTimer = EdgeSeconds;
            else if (edgeTimer <= 0f)
            {
                edgeHeading = away;
                return away;
            }
            if (dashTimer > 0f && Open(position, edgeHeading, step, lookAhead, water)) return edgeHeading;

            var flat = new Vector3(away.x, 0f, away.z);
            if (flat.sqrMagnitude < 0.01f) flat = new Vector3(edgeHeading.x, 0f, edgeHeading.z);
            flat = flat.sqrMagnitude < 0.01f ? Vector3.forward : flat.normalized;
            var best = Vector3.zero;
            var bestScore = float.NegativeInfinity;
            for (var i = 0; i < EdgeHeadings; i++)
            {
                var yaw = Quaternion.Euler(0f, i * (360f / EdgeHeadings), 0f) * flat;
                for (var p = 0; p < EdgePitches.Length; p++)
                {
                    var rise = float.IsNaN(EdgePitches[p]) ? Mathf.Clamp(away.y, -0.7f, 0.7f) : EdgePitches[p];
                    var heading = yaw * Mathf.Sqrt(1f - rise * rise) + Vector3.up * rise;
                    var score = Vector3.Dot(heading, away) + KeepHeading * Vector3.Dot(heading, edgeHeading);
                    if (score <= bestScore || !Open(position, heading, step, lookAhead, water)) continue;
                    best = heading;
                    bestScore = score;
                }
            }
            if (best == Vector3.zero) return away; // nothing open: Step turns for home, as before
            if (Vector3.Dot(best, away) < 0f) dashTimer = DashSeconds;
            edgeHeading = best;
            return best;
        }

        // The next step as well as the point ahead: a thin rock can lie between the two.
        private static bool Open(Vector3 position, Vector3 heading, float step, float lookAhead, IWaterBounds water) =>
            water == null || (water.Contains(position + heading * lookAhead) && water.Contains(position + heading * step));

        private Vector3 WanderDirection(Vector3 position, float deltaTime, IWaterBounds water, FishCompany company)
        {
            repathTimer -= deltaTime;
            if (repathTimer <= 0f || (wanderTarget - position).sqrMagnitude <= ArriveDistance * ArriveDistance)
                PickWanderTarget(water, company);
            var direction = Direction(position, wanderTarget);
            if (tuning.Style != SwimStyle.School || company.Mates == null) return direction;
            // Keep a body length from the nearest mates so the school does not collapse into one fish.
            var push = Vector3.zero;
            for (var i = 0; i < company.Mates.Count; i++)
            {
                var away = position - company.Mates[i];
                var d = away.magnitude;
                if (d > Epsilon && d < MateSpacing) push += away / d * (1f - d / MateSpacing);
            }
            return push == Vector3.zero ? direction : (direction + push * 2f).normalized;
        }

        // Where the school is: the mean of the mates within reach of this fish's home, or null when alone.
        public static Vector3? SchoolCentre(Vector3 home, IReadOnlyList<Vector3> mates)
        {
            if (mates == null || mates.Count == 0) return null;
            var sum = Vector3.zero;
            var n = 0;
            for (var i = 0; i < mates.Count; i++)
            {
                if (!IsFinite(mates[i]) || (mates[i] - home).sqrMagnitude > SchoolRadius * SchoolRadius) continue;
                sum += mates[i];
                n++;
            }
            return n == 0 ? (Vector3?)null : sum / n;
        }

        // Keeps wandering inside both the home radius and the water. Falls back to home, which
        // is where the fish was placed, so a bad roll never parks the target on dry land.
        private void PickWanderTarget(IWaterBounds water, FishCompany company = default)
        {
            repathTimer = RepathSecondsFor(tuning.Style);
            var centre = home;
            var radius = tuning.WanderRadius;
            if (tuning.Style == SwimStyle.School && SchoolCentre(home, company.Mates) is Vector3 school)
            {
                // Most of the way to the school, in a tighter ring, so the group drifts together round its homes.
                centre = Vector3.Lerp(home, school, 0.6f);
                radius *= 0.5f;
            }
            for (var attempt = 0; attempt < WanderAttempts; attempt++)
            {
                var offset = RandomOffset();
                // A cruiser picks far points so it covers its range in long straight legs. Only the horizontal reach
                // grows; the height keeps the usual flattened spread, so it never dives deeper than a wanderer.
                var flat = new Vector2(offset.x, offset.z);
                if (tuning.Style == SwimStyle.Cruiser && flat.sqrMagnitude > Epsilon * Epsilon)
                {
                    flat = flat.normalized * Mathf.Lerp(0.7f, 1f, (float)random.NextDouble()) * Mathf.Sqrt(Mathf.Max(0f, 1f - offset.y * offset.y));
                    offset = new Vector3(flat.x, offset.y, flat.y);
                }
                var candidate = centre + offset * radius;
                if (water == null || water.Contains(candidate))
                {
                    wanderTarget = candidate;
                    return;
                }
            }
            wanderTarget = home;
        }

        private Vector3 RandomOffset()
        {
            // Rejection sampling for an even spread inside the sphere; flattened vertically so
            // fish drift sideways instead of bobbing up and down.
            for (var attempt = 0; attempt < WanderAttempts; attempt++)
            {
                var offset = new Vector3(NextUnit(), NextUnit() * VerticalWanderFactor, NextUnit());
                if (offset.sqrMagnitude <= 1f) return offset;
            }
            return new Vector3(NextUnit(), 0f, NextUnit()).normalized * 0.5f;
        }

        private float NextUnit() => (float)(random.NextDouble() * 2d - 1d);

        private static Vector3 Direction(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            return delta.sqrMagnitude <= Epsilon * Epsilon ? Vector3.zero : delta.normalized;
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static bool IsFinite(Vector3 value) => IsFinite(value.x) && IsFinite(value.y) && IsFinite(value.z);
    }
}
