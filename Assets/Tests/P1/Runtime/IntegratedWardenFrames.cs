using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.World;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #359 in the real boss acceptance run (-p4-boss-acceptance): both processes note what the Warden's body showed.
    // -p359-warden-frames 1 (host, with a graphics device) also takes its pictures and frame times. LABELLED fixture for those only: no
    // attack exists on the host yet, so the driver itself binds WardenCues, tops up the tanks and sets the clock to night meanwhile.
    public sealed partial class IntegratedSmokeDriver
    {
        private bool WardenFrames => Arg("-p359-warden-frames") == "1";
        private static readonly (WardenCue Cue, string Name)[] WardenShots =
        {
            (WardenCue.Alert, "alert"), (WardenCue.Slam, "slam"), (WardenCue.Sweep, "sweep"), (WardenCue.Lantern, "lantern"), (WardenCue.Exposed, "exposed")
        };
        private const float WardenWindup = 1.2f;
        private int wardenStage, wardenShot, wardenVideo, wardenBlock, wardenFrame, wardenMinute = -1;
        private float wardenAt, wardenNextVideo, wardenTime, wardenNextAir;
        private bool wardenTaken, wardenFar;
        private WardenCueState wardenCue;
        private WardenView wardenView;   // kept: switching the view off for the measurement also clears WardenView.Active
        private readonly List<float>[] wardenMs = { new List<float>(), new List<float>() };

        private void ObserveWarden()
        {
            var view = WardenView.Active;
            if (view == null || view.Rig == null) return;
            result.wardenReady = true;
            var target = FindFirstObjectByType<DeepBossHarpoonTarget>();
            result.wardenPlaceholderGone = target != null && target.GetComponent<MeshFilter>().sharedMesh == null && target.GetComponent<Collider>() != null;
            if (!view.Visible) return;
            var name = view.Current.Cue + "@" + BossEncounterRuntime.Snapshot.Phase;
            if (!result.wardenCues.Contains(name)) result.wardenCues.Add(name);
        }

        private bool WardenProof => result.wardenReady && result.wardenPlaceholderGone &&
            result.wardenCues.Contains("Alert@Active") && result.wardenCues.Contains("Defeated@Active");

        // Owns the host's input while it returns true.
        private bool WardenHold(NetworkPlayer local, BossEncounterSnapshot boss)
        {
            if (!WardenFrames || !adapter.IsAuthority || wardenStage == 9) return false;
            var now = Time.realtimeSinceStartup;
            if (wardenStage == 0)
            {
                // The guest stays in the arena and keeps the encounter active.
                var guest = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Any(p => p.IsSpawned && p != local &&
                    Vector3.Distance(p.transform.position, BossFiringPosition(p)) < 1.4f);
                if (!guest || boss.Phase != BossEncounterPhase.Active) return false;
                wardenStage = 1; wardenAt = now; wardenView = WardenView.Active;
                WardenCues.Bind(this, () => wardenCue);
            }
            if (now >= wardenNextAir)
            {
                wardenNextAir = now + 20f;
                foreach (var player in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None)) player.ResetForDiveServer();
            }

            var at = DeepEncounterWorld.BossPosition;
            var spot = at + new Vector3(-1.2f, 0f, -6.6f);
            spot.y = Mathf.Max(at.y - .8f, SeabedProfile.FloorHeight(spot.x, spot.z) + 1.3f);
            if (wardenStage == 1)
            {
                SwimAcceptance(local, spot, .5f);
                if (Vector3.Distance(local.transform.position, spot) > .7f && now - wardenAt < 15f) return true;
                wardenStage = 2; wardenAt = now + 1.2f;
            }

            // Night from afar with the product's own behaviour: from here on nothing is bound.
            if (wardenStage == 5)
            {
                WardenCues.Unbind(this);
                var far = at + new Vector3(-2.2f, 0f, -11.7f);
                far.y = Mathf.Max(at.y - .8f, SeabedProfile.FloorHeight(far.x, far.z) + 1.6f);
                SwimAcceptance(local, far, .5f);
                if (Vector3.Distance(local.transform.position, far) > .7f && now - wardenAt < 15f) return true;
                wardenStage = 6; wardenAt = now + 1.2f; wardenTaken = false;
            }

            var delta = at + Vector3.up * .1f - local.RecordingEyePosition;
            local.SubmitLocalInput(Vector3.zero, Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg, -Mathf.Atan2(delta.y, new Vector2(delta.x, delta.z).magnitude) * Mathf.Rad2Deg);
            if (now < wardenAt) return true;

            if (wardenStage == 2 || wardenStage == 4)
            {
                var night = wardenStage == 4; var t = now - wardenAt; var shot = WardenShots[wardenShot];
                var attack = shot.Cue == WardenCue.Slam || shot.Cue == WardenCue.Sweep || shot.Cue == WardenCue.Lantern;
                // Half a second of the alert body, the wind-up held at its end until the still is taken, then the blow.
                var progress = Mathf.Max(0f, t - .5f) / WardenWindup;
                if (!wardenTaken) progress = Mathf.Min(progress, .999f);
                wardenCue = t < .5f ? new WardenCueState(WardenCue.Alert, 0f) : new WardenCueState(shot.Cue, attack ? progress : 0f);
                if (!wardenTaken && t > .5f + WardenWindup * 1.15f) { wardenTaken = true; wardenAt += t - .5f - WardenWindup; CaptureRoom("-" + shot.Name + (night ? "-night" : "-day")); }
                else if (night && now >= wardenNextVideo) { wardenNextVideo = now + .1f; CaptureRoom("-video-" + (wardenVideo++).ToString("D3")); }
                if (wardenTaken && progress > 1.5f)
                {
                    wardenTaken = false; wardenAt = now;
                    if (++wardenShot == WardenShots.Length) { wardenShot = 0; wardenStage++; wardenCue = new WardenCueState(WardenCue.Alert, 0f); wardenTime = 0f; }
                }
                return true;
            }
            if (wardenStage == 3) return !MeasureWarden(now);
            if (wardenStage == 6 && !wardenTaken)
            {
                wardenTaken = true; wardenAt = now + .6f;
                Debug.Log("P359_WARDEN_NIGHT_APPROACH distance=" + Vector3.Distance(local.transform.position, at).ToString("F1") + " cue=" + wardenView.Current.Cue);
                CaptureRoom("-approach-night");
                return true;
            }

            WardenClock(false);
            WardenCues.Unbind(this);
            wardenStage = 9;
            return false;
        }

        // The same view with the model drawn and not drawn, in turn; then night falls for the second set.
        private bool MeasureWarden(float now)
        {
            if (wardenFrame == 0)
            {
                QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1;
                wardenView.enabled = wardenBlock % 2 == 0;
                wardenView.Rig.gameObject.SetActive(wardenBlock % 2 == 0);
            }
            if (++wardenFrame > 20) wardenMs[wardenBlock % 2].Add(Time.unscaledDeltaTime * 1000f);
            if (wardenFrame < 170) return false;
            wardenFrame = 0;
            if (++wardenBlock < 8) return false;
            wardenView.enabled = true; wardenView.Rig.gameObject.SetActive(true);
            string Line(string name, List<float> ms) { ms.Sort(); return FormattableString.Invariant($"{name},{ms.Count},{ms.Average():F3},{ms[ms.Count / 2]:F3},{ms[(int)(ms.Count * .95f)]:F3}\n"); }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Arg("-p1-screenshot")), "warden-frame-times.csv"),
                "model,frames,mean_ms,median_ms,p95_ms\n" + Line("drawn", wardenMs[0]) + Line("hidden", wardenMs[1]) + "# " + SystemInfo.graphicsDeviceName + " " + Screen.width + "x" + Screen.height + "\n");
            WardenClock(true);
            wardenStage = 4; wardenAt = now + 2.5f;
            return false;
        }

        private void WardenClock(bool night)
        {
            var engine = adapter.GetComponent<DayNetworkBinding>()?.Engine;
            if (engine == null) return;
            var saved = engine.ExportDay();
            if (night && wardenMinute < 0) { wardenMinute = saved.ClockMinute; saved.ClockMinute = 22 * 60; engine.RestoreDay(saved); }
            else if (!night && wardenMinute >= 0) { saved.ClockMinute = wardenMinute; wardenMinute = -1; engine.RestoreDay(saved); }
        }

        // The way to the arena as the diver sees it: one frame far off, one closer.
        private void WardenApproachFrames(NetworkPlayer local)
        {
            if (!WardenFrames || !adapter.IsAuthority || WardenView.Active == null || !WardenView.Active.Visible) return;
            var distance = Vector3.Distance(local.transform.position, DeepEncounterWorld.BossPosition);
            if (!wardenFar && distance < 12.5f) { wardenFar = true; CaptureRoom("-approach-12m"); }
            else if (wardenFar && wardenVideo == 0 && distance < 7f) { wardenVideo = 1; CaptureRoom("-approach-7m"); }
        }
    }
}
