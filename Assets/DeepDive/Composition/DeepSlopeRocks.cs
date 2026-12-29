using DeepDive.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // #355: the third habitat should read as a rocky deep slope, not bare sand. Shallows are sand, the reef edge has
    // its rocks and coral; the slope from the reef's deep edge (z 36) down to the basin (z 56) and the basin's edges
    // get a scatter of the shore kit's rocks, seated on the rendered bed the way the boss trail's debris is (#356).
    // Kept off the boss trail and its stops, the arena, the deep encounter traces and the deep fish homes (Clearance),
    // so the trail, the boss approach and the hunt stay as they are. Collider-free, the same on every process, built
    // when the dive area loads. No network objects, services or rewards.
    public static class DeepSlopeRocks
    {
        public const string RootName = "P355_DeepSlopeRocks";
        public const float TrailClearance = 3.5f, ArenaClearance = 5f, FishClearance = 3f, WallMargin = 1f;
        public const float MaxTilt = 35f, BuriedShare = 0.3f;

        // x, z, yaw, scale, rock (shore-rock-1..5); 2.6-3.6 so they read as boulders from a diver's distance, not pebbles. Both flanks of the slope, beside the trail, the basin's edges.
        public static readonly (float X, float Z, float Yaw, float Scale, int Rock)[] Placements =
        {
            (9f, 39f, 20f, 3.2f, 1), (12f, 42.5f, 110f, 3.6f, 3), (8.5f, 45.5f, 200f, 2.8f, 5), (11.5f, 48.5f, 300f, 3.4f, 2),
            (12.8f, 51f, 60f, 2.7f, 4),
            (-7.5f, 40.5f, 150f, 3.4f, 3), (-12.5f, 42.5f, 40f, 3.0f, 1), (-10f, 46f, 260f, 3.2f, 5), (-12.5f, 49f, 90f, 3.6f, 2),
            (-11f, 53f, 330f, 2.8f, 4),
            (4f, 41f, 70f, 2.6f, 2), (4.5f, 46.5f, 180f, 2.7f, 1),
            (12.5f, 63f, 240f, 3.2f, 3), (-12.5f, 62.5f, 120f, 3.0f, 5), (2.5f, 63f, 10f, 2.8f, 4)
        };

        // The shore kit's sand-coloured rocks read as white spots down here: dark, mossy stone instead (same meshes).
        public const string MaterialPath = "ReefKit/Materials/RK_RockDeep";

        public static string RockId(int rock) => "shore-rock-" + rock;

        public static Vector3 FootOf(int index) =>
            new Vector3(Placements[index].X, SeabedProfile.FloorHeight(Placements[index].X, Placements[index].Z), Placements[index].Z);

        // Smallest flat distance from a placement to everything it must keep off, and the name of the closest.
        public static float Clearance(int index, out string nearest)
        {
            var p = new Vector2(Placements[index].X, Placements[index].Z);
            var best = float.MaxValue; var closest = "";
            void Check(Vector3 point, float need, string name)
            {
                var d = Vector2.Distance(p, new Vector2(point.x, point.z)) - need;
                if (d < best) { best = d; closest = name; }
            }
            foreach (var stop in DeepEncounterWorld.TrailWithStops()) Check(stop, TrailClearance, "trail");
            for (var i = 0; i < BossTrailVisuals.PieceIds.Length; i++) Check(BossTrailVisuals.PositionOf(i), TrailClearance, "trail piece");
            foreach (var trace in DeepEncounterWorld.TracePositions) Check(trace, TrailClearance, "trace");
            Check(DeepEncounterWorld.ArenaPosition, ArenaClearance, "arena");
            Check(DeepEncounterWorld.BossPosition, ArenaClearance, "boss");
            for (var i = 0; i < P411FiveSpeciesRoster.Homes.Length; i++)
                Check(P411FiveSpeciesRoster.Homes[i], FishClearance, "fish home " + P411FiveSpeciesRoster.SpeciesForSlot(i));
            var wall = Mathf.Min(HabitatWaterBounds.MaxAbsX - Mathf.Abs(p.x), HabitatWaterBounds.MaxZ - p.y) - WallMargin;
            if (wall < best) { best = wall; closest = "wall"; }
            nearest = closest;
            return best;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode) => Build(scene);

        public static void Build(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || scene.name != ContinuousTownLayout.SceneName) return;
            foreach (var existing in scene.GetRootGameObjects())
                if (existing.name == RootName) return;
            var root = new GameObject(RootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            var stone = Resources.Load<Material>(MaterialPath);
            if (stone == null) Debug.LogWarning("P355_ROCK_MATERIAL_MISSING " + MaterialPath);
            for (var i = 0; i < Placements.Length; i++)
            {
                var prefab = ShoreKitPiece.Load(RockId(Placements[i].Rock));
                if (prefab == null) { Debug.LogWarning("P355_ROCK_MISSING " + RockId(Placements[i].Rock)); continue; }
                var rock = Object.Instantiate(prefab, root.transform, false);
                rock.name = "DeepRock_" + i.ToString("00") + "_" + RockId(Placements[i].Rock);
                foreach (var c in rock.GetComponentsInChildren<Collider>(true)) Discard(c);
                if (stone != null)
                    foreach (var r in rock.GetComponentsInChildren<Renderer>(true))
                    {
                        var slots = r.sharedMaterials;
                        for (var s = 0; s < slots.Length; s++) slots[s] = stone;
                        r.sharedMaterials = slots;
                    }
                rock.transform.localScale = Vector3.one * Placements[i].Scale;
                Seat(rock.transform, i);
            }
        }

        // Lean with the bed (up to MaxTilt) and sink BuriedShare of the rock's height, like the trail's debris (#356).
        public static void Seat(Transform rock, int index)
        {
            var foot = FootOf(index);
            var normal = BossTrailVisuals.BedNormal(foot.x, foot.z);
            var lean = Vector3.RotateTowards(Vector3.up, normal, MaxTilt * Mathf.Deg2Rad, 0f);
            rock.SetPositionAndRotation(foot, Quaternion.FromToRotation(Vector3.up, lean) * Quaternion.Euler(0f, Placements[index].Yaw, 0f));
            var renderers = rock.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            // The prefab's pivot may not sit on its base: put the lowest point on the bed, then sink the buried share.
            rock.position += Vector3.up * (foot.y - bounds.min.y - bounds.size.y * BuriedShare);
        }

        private static void Discard(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }
    }
}
