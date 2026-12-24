using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.World;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #406, measurement only: how good a clip of each species the real game gives a diver who stays below the fish, chases it, or kills it and
    // films the body. Real host, real fish, real owner input, real harpoon, real recording RPC path and quality rules.
    // LABELLED fixtures: money for the cameras (each is really bought), and the diver is placed 8 m from the chosen fish before each take.
    // -p406-film <species> -p1-report <report.json> -p411-dev-lobby [-p406-late <s>] [-p406-shake <deg>] [-p406-tactics below,chase,shot,blackout] [-p406-shot <path prefix>]
    public sealed class P406FilmTrialProbe : MonoBehaviour
    {
        [Serializable]
        public sealed class Take
        {
            public string species, tactic, fish, lastReason;
            public int quality, claimQuality;
            public float seconds, validSeconds, score, meanDistance, fleeingShare, shotsSeconds, turnsPerSecond, fishTravelled;
            public bool started, fishDead;
        }

        // One failed dive: out of air on the sea bed with a finished clip, then the host ends the dive and starts the next one.
        [Serializable]
        public sealed class FailedDive
        {
            public bool happened, stillOutInTown, awakeNextDive;
            public int balanceBefore, balanceAfter, clipsHeldBefore, clipsPendingAfter;
            public string gearBefore = "", gearAfter = "";
            public float airSeconds, nextDiveOxygen, secondsToNextDive;
        }

        [Serializable]
        public sealed class Report
        {
            public bool done;
            public FailedDive failed = new FailedDive();
            public string species, error = "", cameraTier;
            public float late, shake, clockMinute;
            public List<Take> takes = new List<Take>();
        }

        private const float TakeSeconds = 14.4f, BodySeconds = 9.5f;   // the first camera stops itself at 15 s; the top tier wants 8 good ones

        private readonly Report report = new Report();
        private SessionNetworkAdapter adapter;
        private NetworkPlayer diver;
        private ulong request = 40600;

        private static string Arg(string key, string fallback = "")
        {
            var args = Environment.GetCommandLineArgs();
            var index = Array.IndexOf(args, key);
            return index >= 0 && index + 1 < args.Length ? args[index + 1] : fallback;
        }

        private static float Number(string key) =>
            float.TryParse(Arg(key, "0"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            // Never without a report path: that argument is what gives the run its own campaign file.
            if (Arg("-p406-film").Length == 0 || Arg("-p1-report").Length == 0) return;
            var go = new GameObject("P406FilmTrialProbe");
            DontDestroyOnLoad(go);
            go.AddComponent<P406FilmTrialProbe>();
        }

        private IEnumerator Start()
        {
            AudioListener.volume = 0f;
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60;
            report.species = Arg("-p406-film"); report.late = Number("-p406-late"); report.shake = Number("-p406-shake");
            yield return null; yield return null;
            adapter = FindFirstObjectByType<SessionNetworkAdapter>();
            if (adapter == null || !adapter.CreateRoom(ushort.Parse(Arg("-p406-port", "18960")))) { Finish("no room"); yield break; }
            var run = Trial();
            var limit = Time.realtimeSinceStartup + 170f;
            while (true)
            {
                if (Time.realtimeSinceStartup > limit) { Finish("time"); yield break; }
                bool more;
                try { more = run.MoveNext(); }
                catch (Exception e) { Finish(e.ToString()); yield break; }
                if (!more) break;
                yield return run.Current;
            }
            Finish(report.error);
        }

        private bool Steady => adapter.Connection.Status == ConnectionStatus.Connected && !adapter.Connection.IsSceneLoading;

        private IEnumerator Trial()
        {
            while (!Steady || adapter.Session.Roster.Count != 1) yield return null;
            adapter.ToggleReady();
            while (!adapter.Session.AllReady) yield return null;
            adapter.AdvancePhase();
            while (adapter.Session.State.Phase != SessionPhase.Prep || !Steady) yield return null;
            if (!BuyCamera()) { report.error = "camera"; yield break; }
            adapter.AdvancePhase();
            while (adapter.Session.State.Phase != SessionPhase.Dive || !Steady) yield return null;
            for (var t = 0f; t < 3f; t += Time.unscaledDeltaTime) yield return null;
            diver = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).First(p => p.IsOwner && p.IsSpawned);
            diver.ReadKeyboard = false;
            report.cameraTier = diver.CurrentCameraTier.ToString();
            report.clockMinute = DayLock.StateProvider?.Invoke().ClockMinute ?? -1;

            var next = 0;
            foreach (var name in Arg("-p406-tactics", "below,chase,shot").Split(','))
            {
                if (name == "blackout")
                {
                    var fail = Blackout();
                    while (fail.MoveNext()) yield return fail.Current;
                    continue;
                }
                var tactic = (FilmTactic)Enum.Parse(typeof(FilmTactic), name, true);
                var shoal = FindObjectsByType<FishActor>(FindObjectsSortMode.None)
                    .Where(f => f.IsSpawned && !f.IsDead && f.Species != null && f.Species.SpeciesId == report.species)
                    .OrderBy(f => f.name, StringComparer.Ordinal).ToArray();
                if (shoal.Length == 0) { report.error = "no living " + report.species; yield break; }
                var take = Film(shoal[next++ % shoal.Length], tactic);
                while (take.MoveNext()) yield return take.Current;
                if (diver.Passive.Value) { report.error = "out of air"; yield break; }
            }
        }

        // The money is a fixture, the purchases are the shop's own. Three cameras in a row, because the deep fish needs the third.
        private bool BuyCamera()
        {
            var economy = adapter.GetComponent<EconomyManager>();
            P4EquipmentCatalog.Apply(economy);
            var wanted = report.species == "lanternfish"
                ? new[] { EconomyManager.CameraBasicId, P4EquipmentCatalog.CameraAdvancedId, P4EquipmentCatalog.CameraProfessionalId }
                : new[] { EconomyManager.CameraBasicId };
            var seed = economy.ExportSaveData("p406", "p406");
            seed.SharedBalance = 1450;
            if (!economy.TryRestore(seed)) return false;
            P4EquipmentCatalog.Apply(economy);
            return wanted.All(id => economy.TryPurchase(new PlayerId(0), id, ++request).Accepted);
        }

        private IEnumerator Film(FishActor fish, FilmTactic tactic)
        {
            var take = new Take { species = report.species, tactic = tactic.ToString(), fish = fish.name };
            report.takes.Add(take);
            if (!TryStand(fish.transform.position, tactic == FilmTactic.Shot ? 5f : 8f, out var stand)) { take.lastReason = "no place"; yield break; }
            diver.Teleport(new Pose(stand, Quaternion.identity));
            diver.SetHeldEquipmentLocal(tactic == FilmTactic.Shot ? HeldEquipmentMode.Harpoon : HeldEquipmentMode.Camera);
            var hand = new FilmDiver(tactic, fish.Species.Swim.FleeRadius, report.late, report.shake, fish.name.GetHashCode());
            var subject = fish.GetComponent<RecordingSubject>();
            var bridge = adapter.GetComponent<RecordingNetworkBridge>();
            var me = new PlayerId(diver.OwnerClientId);
            float began = Time.time, filming = -1f, nextShot = began + .4f, distances = 0f, fled = 0f;
            int samples = 0, turns = 0;
            Vector3 was = fish.transform.position, heading = Vector3.zero, first = was;
            while (true)
            {
                var eye = diver.RecordingEyePosition;
                var feet = diver.transform.position;
                var at = fish.transform.position;
                var distance = Vector3.Distance(eye, at);
                hand.Step(feet, eye, at, fish.IsDead, SeabedProfile.FloorHeight(feet.x, feet.z), Time.deltaTime, out var swim, out var yaw, out var pitch);
                diver.SubmitLocalInput(Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * swim, yaw, pitch);
                var elapsed = Time.time - began;
                if (tactic == FilmTactic.Shot && !fish.IsDead)
                {
                    if (Time.time >= nextShot) { nextShot = Time.time + .7f; diver.SubmitHarpoonLocal(); }
                    if (elapsed > 25f) { take.lastReason = "never killed"; yield break; }
                }
                else if (filming < 0f)
                {
                    if (take.shotsSeconds == 0f) take.shotsSeconds = elapsed;
                    var ready = tactic == FilmTactic.Shot ? distance < FilmDiver.FilmDistance + .3f
                        : tactic == FilmTactic.Chase ? distance < 4f || elapsed > 6f
                        : Vector3.Distance(feet, at) < fish.Species.Swim.FleeRadius + .8f || elapsed > 8f;
                    if (ready && !bridge.IsRecordingLocal && Time.time >= nextShot && AimedAt(fish))
                    { nextShot = Time.time + .5f; bridge.ToggleRecordingLocal(); }
                    if (subject.IsRecording(me)) { filming = Time.time; first = at; }
                    else if (elapsed > 25f) { take.lastReason = "never aimed"; yield break; }
                }
                else
                {
                    if (!subject.IsRecording(me)) break;   // the camera's own limit
                    take.started = true;
                    take.validSeconds = subject.ValidSecondsFor(me);
                    take.score = subject.Score01For(me);
                    take.seconds = Time.time - filming;
                    distances += distance; samples++;
                    if (fish.IsFleeing) fled++;
                    if (Vector3.Dot(at - was, heading) < 0f) turns++;   // the fish swims one way in this frame and back in the next
                    if (at != was) heading = at - was;
                    if (take.seconds > 4f) Picture(take.tactic, tactic == FilmTactic.Chase ? 6 : 1);
                    if (take.seconds >= (tactic == FilmTactic.Shot ? BodySeconds : TakeSeconds)) break;
                }
                was = at;
                yield return null;
            }
            take.turnsPerSecond = turns / Mathf.Max(.1f, take.seconds);
            take.fishTravelled = Vector3.Distance(first, fish.transform.position);
            if (bridge.IsRecordingLocal) bridge.ToggleRecordingLocal();
            for (var t = 0f; t < .6f; t += Time.unscaledDeltaTime)
            {
                diver.SubmitLocalInput(Vector3.zero, diver.transform.eulerAngles.y, 0f);
                yield return null;
            }
            take.fishDead = fish.IsDead;
            take.meanDistance = samples > 0 ? distances / samples : 0f;
            take.fleeingShare = samples > 0 ? fled / samples : 0f;
            subject.LastTakeFor(me, out take.quality, out var reason);
            take.lastReason = reason.ToString();
            // What the dive will be paid and published with, from the director itself.
            if (adapter.GetComponent<RecordingWorldBinding>().Binding.Director.TryGetBestClaim(me, subject.SubjectId, out var claim)) take.claimQuality = claim.Quality;
            Debug.Log("P406_TAKE " + JsonUtility.ToJson(take));
        }

        private IEnumerator Blackout()
        {
            var economy = adapter.GetComponent<EconomyManager>();
            var me = new PlayerId(diver.OwnerClientId);
            var f = report.failed;
            f.balanceBefore = economy.SharedBalance;
            f.gearBefore = string.Join("+", economy.LoadoutFor(me));
            f.clipsHeldBefore = adapter.GetComponent<RecordingWorldBinding>().Binding.Director.ClaimCount;
            var full = diver.OxygenCapacity.Value;
            f.airSeconds = full;
            // LABELLED fixture: game time runs faster while the diver only waits; the drain is per game second.
            Time.timeScale = 8f;
            while (!diver.Passive.Value) { diver.SubmitLocalInput(Vector3.zero, 0f, 0f); yield return null; }
            Time.timeScale = 1f;
            f.happened = true;
            var from = Time.realtimeSinceStartup;
            foreach (var phase in new[] { SessionPhase.Return, SessionPhase.Lobby, SessionPhase.Prep, SessionPhase.Dive })
            {
                if (phase == SessionPhase.Prep)
                {
                    f.stillOutInTown = diver.Passive.Value;
                    f.clipsPendingAfter = economy.PendingTurnIns().Count(p => p.Kind == TurnInKind.Recording);
                    adapter.ToggleReady();
                    while (!adapter.Session.AllReady) yield return null;
                }
                adapter.AdvancePhase();
                while (adapter.Session.State.Phase != phase || !Steady) yield return null;
                for (var t = 0f; t < .5f; t += Time.unscaledDeltaTime) yield return null;
            }
            f.secondsToNextDive = Time.realtimeSinceStartup - from;
            f.awakeNextDive = !diver.Passive.Value;
            f.nextDiveOxygen = diver.Oxygen.Value;
            f.balanceAfter = economy.SharedBalance;
            f.gearAfter = string.Join("+", economy.LoadoutFor(me));
            Debug.Log("P406_FAILED_DIVE " + JsonUtility.ToJson(f));
        }

        private bool AimedAt(FishActor fish)
        {
            var camera = diver.GetComponentInChildren<Camera>(true);
            return camera != null && Physics.Raycast(camera.ViewportPointToRay(new Vector3(.5f, .5f, 0f)), out var hit, 35f, ~0, QueryTriggerInteraction.Ignore) &&
                hit.collider.GetComponentInParent<FishActor>() == fish;
        }

        // Open water with a clear view of the fish; from below first, level next.
        private static bool TryStand(Vector3 fish, float distance, out Vector3 feet)
        {
            foreach (var down in new[] { .7f, .45f, .2f, 0f })
                for (var i = 0; i < 16; i++)
                {
                    var flat = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward * Mathf.Sqrt(1f - down * down);
                    feet = fish + (flat + Vector3.down * down) * distance;
                    var head = feet + Vector3.up * 1.8f;
                    if (!SwimVolume.Contains(feet) || !SwimVolume.Contains(head) || feet.y < SeabedProfile.FloorHeight(feet.x, feet.z) + .3f) continue;
                    if (Physics.CheckCapsule(feet + Vector3.up * .35f, head - Vector3.up * .35f, .4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.Linecast(feet + Vector3.up * FilmDiver.EyeAboveFeet, fish, out var hit, ~0, QueryTriggerInteraction.Ignore) &&
                        hit.collider.GetComponentInParent<FishActor>() == null) continue;
                    return true;
                }
            feet = default;
            return false;
        }

        // What the diver's own camera sees. A strip is taken one physics step apart, so a fish that turns every step shows it.
        private readonly Dictionary<string, int> pictured = new Dictionary<string, int>();
        private void Picture(string way, int count)
        {
            if (Arg("-p406-shot").Length == 0 || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            pictured.TryGetValue(way, out var index);
            if (index > count) return;
            pictured[way] = index + 1;
            Time.captureDeltaTime = index < count ? Time.fixedDeltaTime : 0f;
            if (index == count) return;
            var cam = diver.GetComponentInChildren<Camera>(true);
            var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var before = cam.targetTexture;
            cam.targetTexture = target; cam.Render(); cam.targetTexture = before;
            RenderTexture.active = target;
            var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); picture.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(Arg("-p406-shot") + "-" + way + "-" + index + ".png", picture.EncodeToPNG());
            Destroy(picture); Destroy(target);
        }

        private void Finish(string error)
        {
            report.error = error ?? "";
            report.done = report.error.Length == 0;
            File.WriteAllText(Arg("-p1-report"), JsonUtility.ToJson(report, true));
            Debug.Log("P406_DONE error=" + report.error);
            Application.Quit(report.done ? 0 : 1);
            enabled = false;
        }
    }
}
