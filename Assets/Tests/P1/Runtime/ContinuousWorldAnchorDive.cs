using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Network;
using DeepDive.Trip;
using DeepDive.World;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #361 explicit development run (-p361-anchor-dive, with the production manual helm): the whole crew boards at the
    // berth, slot 0 takes the helm and sails to a chosen spot, stops and drops the anchor there (the host's own clearance
    // decides whether the spot is valid: depth access, berth distance, hull room, weather). Everyone steps off the deck
    // into the water, dives about 2.5 m, swims back and boards the same boat again. While the last diver is still out the
    // helm asks to weigh anchor and the host must refuse (DiversOutside). With everyone aboard the anchor comes up, the
    // boat sails to a second spot and the crew dives again, then it returns and docks and everyone steps ashore.
    // At the berth boarding goes in slot order (slot k boards once k divers are seated); whoever holds the helm drives,
    // and after a dive the first diver back aboard takes the free helm. Every
    // process records the anchored boat's position while it waits, so a moving or disagreeing anchor shows as drift.
    // Owner input only: helm through BoatTripPlayerSync, swimming through NetworkPlayer.SubmitLocalInput. No teleport.
    public sealed partial class ContinuousWorldSmokeDriver
    {
        private bool anchorDive;
        // Spots in the berth's frame (forward along the boat at the berth, right across it), metres.
        // Each site lists candidates; when the host refuses a spot (UnsafeBoatPose: depth access, berth distance, hull room
        // or weather) the helm sails on to the next one and the refusal is logged as evidence of the host's own check.
        private static readonly Vector2[][] AnchorSites =
        {
            new[] { new Vector2(11f, 3f), new Vector2(13f, 5f) },
            // The manual boat's water ends near z 16.9 (measured: the helm made no headway past it) and the spot west of the
            // reef edge, (5.5, 16.6), was refused; these stay inside, at least 4 m from site 0.
            new[] { new Vector2(15f, -1f), new Vector2(14.5f, 2f), new Vector2(6.5f, 4f), new Vector2(15f, 3.5f) }
        };
        private int adCandidate, adRefusals;
        private float adProgressAt, adBestDistance;
        private int adHomeLeg;
        private const float AnchorDriftLimit = 0.1f, AnchorDiveDepth = 2.5f, AnchorSwimOut = 4f;
        private int adSite, adStage;   // stage: 0 sail, 1 anchored/dive, 2 aboard again, 3 sailing home
        private bool adOut, adHeldDeep, adRejectTried, adSawEmpty, adHelmTried;
        private int adBoardTries;
        private float adNext, adDeepSince, adLateUntil;
        private Vector3 adAnchorPose;
        private bool adAnchorPoseSet;

        private void AnchorDiveTick()
        {
            var trip = local.GetComponent<BoatTripPlayerSync>();
            if (trip == null || !trip.BoatVisible.Value) return;
            if (!trip.ManualMode.Value) { Fail("The campaign did not enable the manual helm"); return; }
            report.manualBoat = true;
            var phase = (BoatTripPhase)trip.Phase.Value;
            var pose = trip.BoatWorldPosition.Value;
            var atRest = trip.BoatPlanarVelocity.Value.magnitude < .04f;

            // Everyone aboard at the berth first, in slot order.
            if (!report.helmAboard)
            {
                if (!trip.IsSeated) { if (trip.SeatedCount.Value >= slot) BoardOrWait(trip); else Stop(); return; }
                if (trip.SeatedCount.Value != expected) return;
                report.helmAboard = true;
                report.helmBerth = pose;
                helmBerthYaw = trip.BoatYaw.Value;
                Log($"aboard berth={pose:F2} yaw={helmBerthYaw:F1}");
            }
            var forward = Quaternion.Euler(0f, helmBerthYaw, 0f) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);

            if (phase == BoatTripPhase.Anchored) { AnchoredTick(trip, pose); return; }
            adAnchorPoseSet = false;
            // The host weighs anchor only with the whole party seated (DiversOutside otherwise): a diver whose own seat
            // mirror lagged behind that moment is aboard all the same.
            if (adStage == 1 && adHeldDeep && trip.IsSeated)
            { report.anchorReboards++; adStage = 2; Log($"aboard again site {adSite} (seen after the anchor came up)"); }
            // Anchor up: every process moves on to the next site together.
            if (adStage == 2) { adSite++; adStage = 0; adCandidate = 0; adRefusals = 0; adProgressAt = 0f; adHomeLeg = 0; }

            // Home and ashore.
            if (phase == BoatTripPhase.Docked && adSite >= AnchorSites.Length)
            {
                if (trip.IsSeated) { if (Time.realtimeSinceStartup >= adNext) { trip.RequestDisembarkLocal(); adNext = Time.realtimeSinceStartup + .5f; } return; }
                report.anchorLanded = !local.Swimming.Value && local.transform.position.y > 8.25f;
                if (!report.anchorLanded) return;
                // The dive ends once the whole crew is ashore: the host closes it (Dive -> Return) like the product day,
                // which turns the safely returned catch into a pending item the fish buyer can pay for.
                if (adapter.Session.State.Phase == DeepDive.Session.SessionPhase.Dive)
                {
                    // Into the dive exit at the pier root (the safe-return zone, 3.5 m square round (9, -9)), a spot each.
                    var safeSpot = P(8.3f + (slot % 2) * 1.4f, -8.3f - (slot / 2) * 1.4f);
                    if (route == null || adSafeRoute == false) { SetRoute(new[] { P(9f, -6.5f), safeSpot }); adSafeRoute = true; }
                    if (!Follow()) return;
                    Stop();
                    if (adapter.IsAuthority && FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Where(p => p.IsSpawned)
                            .All(p => !p.Seated.Value && !p.Swimming.Value && p.GetComponent<InventoryPlayerSync>().SafelyReturned.Value))
                    {
                        var inventory = adapter.GetComponent<InventoryManager>();
                        var economy = adapter.GetComponent<EconomyManager>();
                        void Summary(DiveSummary summary) =>
                            Log($"dive summary safe={string.Join(",", summary.SafelyReturned.Select(x => x.Value))} " +
                                $"preserved={string.Join(",", summary.PreservedCaptureIds)} lost={string.Join(",", summary.LostCaptureIds)}");
                        inventory.OnDiveSummaryReady += Summary;
                        try { adapter.AdvancePhase(); }
                        finally { inventory.OnDiveSummaryReady -= Summary; }
                        Log($"everyone safely back, dive closed: {adapter.Session.State.Phase} pending(hunter)=" +
                            economy.PendingCountFor(new PlayerId((ulong)AnchorHunter), TurnInKind.Catch));
                    }
                    return;
                }
                if (adSafeRoute) { adSafeRoute = false; route = null; }
                if (slot == AnchorHunter && report.anchorCaught && !SellAtFishBuyer()) return;
                Log("ashore"); SetStep(9);
                return;
            }
            if (!trip.IsAtHelm) return;   // passengers ride; only the helm drives
            if (Time.realtimeSinceStartup < adNext) return;
            if (phase == BoatTripPhase.Docked) { trip.RequestManualPhaseLocal(BoatTripPhase.Outbound); adNext = Time.realtimeSinceStartup + .5f; return; }

            if (adSite < AnchorSites.Length)
            {
                var candidates = AnchorSites[adSite];
                if (adCandidate >= candidates.Length) { Fail($"No valid anchor spot for site {adSite}"); return; }
                var site = candidates[adCandidate];
                var target = report.helmBerth + forward * site.x + right * site.y;
                // No headway toward this spot for 12 s (shore, shallows or the host's hull clearance): the next candidate.
                var distance = Vector3.Distance(new Vector3(pose.x, 0f, pose.z), new Vector3(target.x, 0f, target.z));
                if (adProgressAt <= 0f || distance < adBestDistance - .5f) { adBestDistance = distance; adProgressAt = Time.realtimeSinceStartup; }
                if (distance > .6f && Time.realtimeSinceStartup - adProgressAt > 12f)
                {
                    Log($"site {adSite} candidate {adCandidate} unreachable: stuck at {pose:F2}, {distance:F1} m short");
                    adCandidate++; adRefusals = 0; adProgressAt = 0f;
                    return;
                }
                if (!PilotToward(trip, pose, target, false, .6f) || !atRest) return;
                // A refusal of the previous request at this spot: move on to the next candidate.
                if (adRefusals > 0 && !trip.LastAccepted.Value && trip.LastReasonCode.Value.ToString() == "UnsafeBoatPose")
                {
                    Log($"site {adSite} candidate {adCandidate} refused by the host (UnsafeBoatPose) at {pose:F2}");
                    adCandidate++; adRefusals = 0; adProgressAt = 0f;
                    return;
                }
                Log($"site {adSite} candidate {adCandidate} stopped at {pose:F2} (target {target:F2}), dropping anchor");
                trip.RequestManualPhaseLocal(BoatTripPhase.Anchored);
                adRefusals++;
                adNext = Time.realtimeSinceStartup + 1f;
                return;
            }
            // Home the way the helm check docks: stern first through two legs into the berth, bow on the berth heading.
            var legs = new[] { report.helmBerth + forward * 9f + right * 2f, report.helmBerth + forward * 4f, report.helmBerth };
            if (adHomeLeg < legs.Length - 1) { if (PilotToward(trip, pose, legs[adHomeLeg], true, .4f)) adHomeLeg++; return; }
            if (!PilotToward(trip, pose, legs[legs.Length - 1], true, .15f) || !atRest) return;
            trip.RequestManualPhaseLocal(BoatTripPhase.Docked);
            adNext = Time.realtimeSinceStartup + .5f;
        }

        private void AnchoredTick(BoatTripPlayerSync trip, Vector3 pose)
        {
            // The anchored boat must hold still and read the same on every process.
            if (!adAnchorPoseSet)
            {
                adAnchorPose = pose; adAnchorPoseSet = true;
                if (adStage == 0) { AnchorShot($"anchored-site{adSite}"); report.anchorSites++; adStage = 1; adOut = adHeldDeep = adRejectTried = adSawEmpty = adHelmTried = false; adBoardTries = 0; Log($"anchored site {adSite} at {pose:F2} rope={trip.ManualAnchorDeployed.Value}"); }
            }
            report.anchorMaxDrift = Mathf.Max(report.anchorMaxDrift, Vector3.Distance(pose, adAnchorPose));
            if (trip.SeatedCount.Value == 0) adSawEmpty = true;

            if (adStage == 1)
            {
                // Off the deck and down.
                if (!adOut)
                {
                    if (trip.IsSeated) { if (Time.realtimeSinceStartup >= adNext) { trip.RequestDisembarkLocal(); adNext = Time.realtimeSinceStartup + .5f; } Stop(); return; }
                    adOut = true; adDeepSince = 0f;
                    adLateUntil = expected > 1 && slot == expected - 1 ? 8f : 0f;
                }
                var angle = (slot * 90f + 45f) * Mathf.Deg2Rad;
                var spot = pose + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * AnchorSwimOut + Vector3.down * AnchorDiveDepth;
                spot.y = Mathf.Max(spot.y, SeabedProfile.FloorHeight(spot.x, spot.z) + 1f);   // never into a shallow bed
                if (!adHeldDeep && adSite == 0 && slot == AnchorHunter && !adHuntDone)
                {
                    // The hunter dives for a real fish near the anchored boat instead of a plain dive.
                    if (!HuntNearAnchor(pose)) return;
                    AnchorShot("catch");
                    adHuntDone = true; adHeldDeep = true; report.anchorDives++;
                    Log($"dived and hunted site {adSite}: caught={report.anchorCaught} bag={local.GetComponent<InventoryPlayerSync>().BagItemCount.Value}");
                }
                if (!adHeldDeep)
                {
                    if (!SwimToward(spot, .6f)) return;
                    if (adDeepSince <= 0f) adDeepSince = Time.realtimeSinceStartup;
                    report.anchorDeepest = Mathf.Max(report.anchorDeepest, pose.y - local.transform.position.y);
                    if (Time.realtimeSinceStartup - adDeepSince < 2f + adLateUntil) { Aim(pose + Vector3.up * .3f); return; }
                    AnchorShot($"under-site{adSite}");
                    adHeldDeep = true; report.anchorDives++;
                    Log($"dived site {adSite} at {local.transform.position:F2} depth={pose.y - local.transform.position.y:F2}");
                }
                // Back up beside the boat and aboard the same boat, in slot order.
                // A swimmer floats with its feet ~1.6 m under the deck; arrival is judged across the water, not by height.
                var side = pose + new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 1.6f + Vector3.down * 1.6f;
                if (!trip.IsSeated)
                {
                    SwimToward(side, .5f);
                    var across = new Vector2(local.transform.position.x - side.x, local.transform.position.z - side.z).magnitude;
                    if (across < 1.0f && Time.realtimeSinceStartup >= adNext)
                    {
                        if (adBoardTries++ % 6 == 0)
                            Log($"board try site {adSite} at {local.transform.position:F2} boat={pose:F2} d={Vector3.Distance(local.transform.position, pose):F2} " +
                                $"seated={trip.SeatedCount.Value} last={trip.LastReasonCode.Value} ok={trip.LastAccepted.Value}");
                        BoardOrWait(trip);
                    }
                    return;
                }
                report.anchorReboards++; adStage = 2;
                AnchorShot($"aboard-site{adSite}");
                Log($"aboard again site {adSite} seat={trip.MySeatId.Value}");
                return;
            }
            // Whoever is back first takes the free helm (the driver left it to dive); the host refuses the others.
            if (!adHelmTried) { adHelmTried = true; trip.RequestHelmSeatLocal(); adNext = Time.realtimeSinceStartup + .5f; return; }

            // Aboard again: the helm tries to weigh anchor while the last diver is still out (must be refused), then for
            // real once everyone is aboard.
            if (!trip.IsAtHelm || Time.realtimeSinceStartup < adNext) return;
            if (expected > 1 && !adRejectTried && trip.SeatedCount.Value < expected)
            {
                trip.RequestManualPhaseLocal(BoatTripPhase.Inbound);
                adRejectTried = true; adNext = Time.realtimeSinceStartup + 1f;
                return;
            }
            if (adRejectTried && !report.anchorRejectSeen && !trip.LastAccepted.Value &&
                trip.LastReasonCode.Value.ToString() == "DiversOutside")
            { report.anchorRejectSeen = true; Log("weigh anchor refused: DiversOutside"); }
            if (trip.SeatedCount.Value < expected) return;
            trip.RequestManualPhaseLocal(BoatTripPhase.Inbound);
            adNext = Time.realtimeSinceStartup + 1f;
            Log($"weigh anchor after site {adSite}");
        }

        // ---- #361: a real catch at anchor, sold ashore, paid once ------------------------------------------------------
        private int AnchorHunter => expected > 1 ? 1 : 0;   // a guest: the catch belongs to whoever caught it
        private bool adHuntDone, adSold;
        private float adHuntUntil, adShot, adSellAt;
        private int adBalanceBefore = -1, adPaid;
        private Vector3 adBuyer;
        private bool adSafeRoute;
        private ulong adSaleRequest;
        private float adResendAt;

        // Harpoon the nearest fish with a clear line within 20 m of the anchored boat and pick it up. True when done
        // (caught, or given up after 70 s so the crew still returns; the run then fails on anchorCaught).
        private bool HuntNearAnchor(Vector3 boat)
        {
            if (adHuntUntil <= 0f) adHuntUntil = Time.realtimeSinceStartup + 70f;
            var bag = local.GetComponent<InventoryPlayerSync>().BagItemCount.Value;
            if (bag > 0) { report.anchorCaught = true; report.anchorCatchItems = bag; return true; }
            if (Time.realtimeSinceStartup > adHuntUntil) { Log("hunt gave up after 70 s"); return true; }
            var eye = local.RecordingEyePosition;
            var fish = FindObjectsByType<FishActor>(FindObjectsSortMode.None)
                .Where(f => f.IsSpawned && (!f.IsDead || f.GetComponent<CatchObject>().IsAvailable))
                .Where(f => new Vector2(f.transform.position.x - boat.x, f.transform.position.z - boat.z).magnitude < 20f)
                .Where(f => ClearLine(eye, f))
                .OrderByDescending(f => f.GetComponent<CatchObject>().IsAvailable)
                .ThenBy(f => (f.transform.position - eye).sqrMagnitude).FirstOrDefault();
            if (fish == null) { SwimToward(boat + Vector3.down * 3f + Vector3.forward * 4f, .8f); return false; }
            local.SetHeldEquipmentLocal(HeldEquipmentMode.Harpoon);
            var available = fish.GetComponent<CatchObject>().IsAvailable;
            var target = fish.GetComponent<Collider>().bounds.center;
            if (available && Vector3.Distance(target, eye) > 2.2f)
            {
                var stand = target - (eye - local.transform.position);
                stand.y = Mathf.Max(SeabedProfile.FloorHeight(stand.x, stand.z) + .3f, stand.y);
                SwimToward(stand, .3f); return false;
            }
            Aim(target);
            if (Time.realtimeSinceStartup < adShot) return false;
            adShot = Time.realtimeSinceStartup + .9f;
            if (available) local.SubmitPickupLocal(); else local.SubmitHarpoonLocal();
            if (report.anchorHuntLog.Count < 12)
                report.anchorHuntLog.Add($"t={Time.realtimeSinceStartup:0.0} {(available ? "pickup" : "harpoon")} {fish.name} at {target:F1} d={Vector3.Distance(target, eye):F1}");
            return false;
        }

        private bool ClearLine(Vector3 eye, FishActor fish)
        {
            var target = fish.GetComponent<Collider>().bounds.center;
            var line = target - eye;
            return !EyeRay.Raycast(eye, line.normalized, line.magnitude, QueryTriggerInteraction.Ignore,
                local.GetComponent<CharacterController>(), out var blocker) || blocker.collider.GetComponentInParent<FishActor>() == fish;
        }

        // Ashore with the catch: up the pier, across the beach to the fish buyer, sell. The shared balance must rise by
        // the sale exactly once; a second interaction with an empty bag pays nothing.
        private bool SellAtFishBuyer()
        {
            var economy = local.GetComponent<EconomyPlayerSync>();
            if (adSold) return true;
            if (route == null || adSellAt <= 0f)
            {
                adSellAt = Time.realtimeSinceStartup;
                // Through the dive exit (the safe-return zone at the pier root), then the service's own customer point.
                var buyer = FindObjectsByType<ServicePointAnchor>(FindObjectsSortMode.None).Single(a => a.Definition.ServiceId == TownServiceCatalog.FishBuyerId);
                adBuyer = buyer.WorldPosition;
                var stand = buyer.WorldPosition + buyer.transform.forward * 1.6f;
                SetRoute(new[] { P(9f, -9f), P(8.6f, -12.6f), P(7.8f, -15.9f), P(0.3f, -16.5f), P(0f, -24.5f), P(-2.6f, -26.6f), stand });
                Log($"to the fish buyer with bag={local.GetComponent<InventoryPlayerSync>().BagItemCount.Value} safe={local.GetComponent<InventoryPlayerSync>().SafelyReturned.Value}");
            }
            if (!Follow()) return false;
            Aim(adBuyer + Vector3.up);
            if (Time.realtimeSinceStartup < adShot) return false;
            adShot = Time.realtimeSinceStartup + 1f;
            var inventory = local.GetComponent<InventoryPlayerSync>();
            if (report.anchorHuntLog.Count < 24)
                report.anchorHuntLog.Add($"t={Time.realtimeSinceStartup:0.0} sell at {local.transform.position:F1} bag={inventory.BagItemCount.Value} " +
                    $"safe={inventory.SafelyReturned.Value} pending={economy.PendingCatches.Value} service={economy.ActiveServiceId.Value} " +
                    $"last={economy.LastServiceAccepted.Value}/{economy.LastServiceReason.Value}/{economy.LastServiceAmount.Value} balance={economy.SharedBalance.Value}");
            if (adBalanceBefore < 0) { adBalanceBefore = economy.SharedBalance.Value; adSaleRequest = economy.LastServiceRequestId.Value; local.SubmitServiceInteractionLocal(); return false; }
            // The buyer's own answer decides (the client's bag counter is not cleared by a sale).
            // No answer yet (the first press can go out before the aim settles): press again every 2 s.
            if (adPaid == 0 && economy.LastServiceRequestId.Value == adSaleRequest)
            {
                if (Time.realtimeSinceStartup >= adResendAt) { adResendAt = Time.realtimeSinceStartup + 2f; local.SubmitServiceInteractionLocal(); }
                return false;
            }
            if (adPaid == 0 && !(economy.LastServiceAccepted.Value && economy.LastServiceAmount.Value > 0))
            {
                if (economy.PendingCatches.Value > 0) { adSaleRequest = economy.LastServiceRequestId.Value; local.SubmitServiceInteractionLocal(); }
                return false;
            }
            if (adPaid == 0)
            {
                adPaid = economy.SharedBalance.Value - adBalanceBefore;
                adSaleRequest = economy.LastServiceRequestId.Value;
                report.anchorSaleAmount = adPaid;
                report.anchorSaleReason = economy.LastServiceReason.Value.ToString();
                local.SubmitServiceInteractionLocal();   // again, with nothing left to sell
                adShot = Time.realtimeSinceStartup + 2f;
                return false;
            }
            if (economy.LastServiceRequestId.Value == adSaleRequest) return false;   // the second answer has not arrived yet
            report.anchorPaidOnce = adPaid > 0 &&
                economy.SharedBalance.Value - adBalanceBefore == adPaid && !economy.LastServiceAccepted.Value;
            AnchorShot("sold");
            Log($"sold: +{adPaid} once={report.anchorPaidOnce} balance={economy.SharedBalance.Value} last={economy.LastServiceReason.Value}");
            adSold = true;
            return true;
        }

        // A frame from this player's own camera (rendered runs only, -Render): <report>.anchor-<name>.png.
        private void AnchorShot(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var camera = local.GetComponentInChildren<Camera>(true);
            if (camera == null) return;
            var previous = camera.targetTexture; var active = RenderTexture.active;
            var target = new RenderTexture(1280, 720, 24); var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            try
            {
                target.Create(); camera.targetTexture = target;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(camera, new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); pixels.Apply();
                File.WriteAllBytes(output + ".anchor-" + name + ".png", pixels.EncodeToPNG());
            }
            finally { camera.targetTexture = previous; RenderTexture.active = active; target.Release(); Destroy(target); Destroy(pixels); }
        }

        private void RecordAnchorEconomy()
        {
            var economy = adapter != null ? adapter.GetComponent<EconomyManager>() : null;
            if (economy == null) return;
            report.anchorSoldIds = economy.ExportSaveData("read-only", "read-only").SoldCaptureIds.OrderBy(x => x).ToList();
            report.anchorBalance = economy.SharedBalance;
        }

        private void BoardOrWait(BoatTripPlayerSync trip)
        {
            if (Time.realtimeSinceStartup < adNext) return;
            trip.RequestBoardNearestLocal();
            adNext = Time.realtimeSinceStartup + .5f;
        }

        // Swim (or step off the deck) toward a point in the water; true once within tolerance.
        private bool SwimToward(Vector3 target, float tolerance)
        {
            var heading = target - local.transform.position;
            if (heading.magnitude <= tolerance) return true;
            var flat = new Vector3(heading.x, 0f, heading.z);
            var yaw = flat.sqrMagnitude > 1e-4f ? Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg : local.transform.eulerAngles.y;
            var move = new Vector3(0f, local.Swimming.Value ? Mathf.Clamp(heading.y, -1f, 1f) : 0f, flat.magnitude > .15f ? 1f : 0f);
            local.SubmitLocalInput(move.normalized * Mathf.Clamp01(heading.magnitude), yaw, 0f);
            return false;
        }

        private void Log(string line)
        {
            report.anchorLog.Add($"t={Time.realtimeSinceStartup:0.0} {line}");
            Debug.Log("P361_ANCHOR " + line);
        }
    }
}
