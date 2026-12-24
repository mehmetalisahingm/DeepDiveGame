using System.Collections.Generic;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Network;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #357/#358 explicit development walk (-p357-fish-shop): before the day's normal walk the whole crew walks with owner input from home
    // into the fish shop, waits together on the shop's own waiting floor, visits the counter one after another, leaves by the same door,
    // walks the trading street and goes in and out of the equipment store's door one at a time. Later the same day the host sells the
    // first catch and player 1 catches and sells the second (solo: the host sells both). No teleport, no speed change, no granted item.
    public sealed partial class ProductDaySmokeDriver
    {
        private const int FishShopSeller = 1;
        private bool FishShopWalk => Arg("-p357-fish-shop") == "1";
        private bool FishShopGuestSells => FishShopWalk && expected > 1;
        private int fishShopStage, fishShopSold = -1, fishShopBalance;
        private float fishShopAt, fishShopStreetAt;
        private bool fishShopPending;
        private readonly HashSet<ulong> fishShopServed = new HashSet<ulong>(), fishShopStoreServed = new HashSet<ulong>();

        private static NetworkPlayer[] Crew() => FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).Where(p => p.IsSpawned).ToArray();
        private static ServiceBuildingLayout FishShopLayout() => FindObjectsByType<ServiceBuildingLayout>(FindObjectsSortMode.None)
            .OrderBy(l => (l.CustomerPoint.position - ContinuousTownLayout.StorefrontPositions[1]).sqrMagnitude).First();
        private static float FlatDistance(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        // The whole way through the store's door, so the next customer never meets the last one on the threshold.
        private static bool InDoorway(Vector3 p)
        {
            var door = ContinuousTownLayout.EquipmentStoreDoorOutside;
            return Mathf.Abs(p.x - door.x) < 1.3f && p.z < door.z + 1.2f && p.z > ContinuousTownLayout.EquipmentStoreDoorInside.z - 0.6f;
        }

        // Turns are read off the real replicated bodies: mine comes when every lower id has been at the spot and is clear of it again.
        private bool MyTurn(HashSet<ulong> served, System.Func<Vector3, bool> at, System.Func<Vector3, bool> clear)
        {
            var crew = Crew();
            foreach (var p in crew) if (at(p.transform.position)) served.Add(p.OwnerClientId);
            return crew.Where(p => p.OwnerClientId < local.OwnerClientId)
                .All(p => served.Contains(p.OwnerClientId) && clear(p.transform.position));
        }

        private void FishShopFrame(string name)
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) CaptureView(".fish-shop-" + name + ".png");
        }

        private bool FishShopTick()
        {
            if (fishShopStage == 6) return true;
            var layout = FishShopLayout();
            var counter = layout.CustomerPoint.position;
            var storeDoor = ContinuousTownLayout.EquipmentStoreDoorOutside;
            report.fishShopCrewInside = Mathf.Max(report.fishShopCrewInside, Crew().Count(p => TownStoreRoute.InFishShop(p.transform.position)));
            var counterTurn = MyTurn(fishShopServed, p => FlatDistance(p, counter) < 0.9f, p => FlatDistance(p, counter) > 1.4f);
            var storeTurn = MyTurn(fishShopStoreServed, TownStoreRoute.InStore, p => !TownStoreRoute.InStore(p) && !InDoorway(p));
            switch (fishShopStage)
            {
                case 0:
                    if (fishShopAt == 0f) fishShopAt = Time.realtimeSinceStartup + report.slot * 1.2f;
                    if (Time.realtimeSinceStartup < fishShopAt) { Stop(); return false; }
                    var wait = layout.Waiting[report.slot].position;
                    if (route == null) SetRoute(new[] { H(-4.7f, -2f), H(-4.7f, 5f), HomeEntrance.InsideLanding, P(0f, -36f), P(wait.x, wait.z) });
                    if (!Follow()) return false;
                    route = null; fishShopAt = 0f; fishShopStage = 1; return false;
                case 1:
                    Aim(counter + Vector3.up * 1.5f);
                    if (report.fishShopCrewInside < expected) return false;
                    if (fishShopAt == 0f) { fishShopAt = Time.realtimeSinceStartup + 1.5f; return false; }
                    if (Time.realtimeSinceStartup < fishShopAt || !counterTurn) return false;
                    FishShopFrame("waiting"); fishShopBalance = sync.SharedBalance.Value; aimAt = fishShopAt = 0f; fishShopStage = 2; return false;
                case 2:
                    if (!GoToService(TownServiceCatalog.FishBuyerId)) return false;
                    // Nothing to sell yet: the counter answers and the crew's money must not move.
                    if (fishShopAt == 0f)
                    { FishShopFrame("counter"); local.SubmitServiceInteractionLocal(); fishShopAt = Time.realtimeSinceStartup + 1.2f; return false; }
                    if (Time.realtimeSinceStartup < fishShopAt) return false;
                    if (sync.SharedBalance.Value != fishShopBalance) { Fail("An empty-handed counter visit changed the balance"); return false; }
                    SetRoute(new[] { ContinuousTownLayout.FishShopDoorOutside, P(0f, -19.6f), P(-7.9f + report.slot * 1.1f, -17.8f) });
                    fishShopStage = 3; return false;
                case 3:
                    if (!Follow()) return false;
                    // Look along the trading street's fronts while waiting for the store's door.
                    Aim(P(4f, -23f) + Vector3.up * 2.6f);
                    if (fishShopStreetAt == 0f) fishShopStreetAt = Time.realtimeSinceStartup + 1f;
                    if (!storeTurn || Time.realtimeSinceStartup < fishShopStreetAt) return false;
                    FishShopFrame("street");
                    SetRoute(new[] { storeDoor, ContinuousTownLayout.EquipmentStoreDoorInside }); fishShopStage = 4; return false;
                case 4:
                    if (!Follow()) return false;
                    report.fishShopStoreVisited = TownStoreRoute.InStore(local.transform.position);
                    SetRoute(new[] { storeDoor, P(-3.4f, -19.6f) }); fishShopStage = 5; return false;
                default:
                    if (!Follow()) return false;
                    report.fishShopWalks++; fishShopStage = 6;
                    // On with the ordinary day from the street: the crew is out of the house already.
                    SetRoute(Outward().Skip(4)); stageDeadline = Time.realtimeSinceStartup + 170f;
                    return true;
            }
        }

        // The second sale of the day is player 1's own catch, at the same counter, after the host's.
        private void FishShopGuestSale()
        {
            if (substep == 0)
            {
                if (!GoToService(TownServiceCatalog.FishBuyerId)) return;
                if (sync.PendingCatches.Value > 0)
                {
                    if (!fishShopPending) { fishShopPending = true; fishShopBalance = sync.SharedBalance.Value; }
                    Act(local.SubmitServiceInteractionLocal); return;
                }
                if (!fishShopPending || sync.SharedBalance.Value <= fishShopBalance) return;
                report.fishShopGuestIncome = sync.SharedBalance.Value - fishShopBalance;
                fishShopBalance = sync.SharedBalance.Value;
                FishShopFrame("sold");
                // The same hand-over again: the catch is gone, so nothing more may be paid.
                local.SubmitServiceInteractionLocal(); fishShopAt = Time.realtimeSinceStartup + 1.5f; substep = 1; return;
            }
            if (substep == 1)
            {
                Stop();
                if (Time.realtimeSinceStartup < fishShopAt) return;
                if (sync.SharedBalance.Value != fishShopBalance) { Fail("A repeated hand-over changed the balance"); return; }
                report.fishShopRepeatRefused = true;
                SetRoute(new[] { ContinuousTownLayout.FishShopDoorOutside }); substep = 2;
            }
            localDone = Follow();
        }

        // Host, step 7: stand on the waiting floor until the seller's record exists and the seller is out of the shop.
        private bool FishShopHostWaits()
        {
            if (!FishShopGuestSells) return false;
            var sold = adapter.GetComponent<EconomyManager>().ExportSaveData("read-only", "read-only").SoldCaptureIds.Count;
            if (sold >= 2 && !Crew().Any(p => !p.IsOwner && TownStoreRoute.InFishShop(p.transform.position))) return false;
            var wait = FishShopLayout().Waiting[0].position; wait.y = ContinuousTownLayout.WalkSurfaceY;
            if (FlatDistance(wait, local.transform.position) > 0.3f) MoveToward(StoreAware(Around(wait)));
            else Aim(FishShopLayout().CustomerPoint.position + Vector3.up * 1.5f);
            return true;
        }

        // Host ledger of the two sales: money only rises together with a new sold-catch record, one record at a time.
        private void FishShopLedger()
        {
            if (!FishShopWalk || !Host || (step != 4 && step != 7)) { fishShopSold = -1; return; }
            var economy = adapter.GetComponent<EconomyManager>();
            var sold = economy.ExportSaveData("read-only", "read-only").SoldCaptureIds.Count;
            var balance = economy.SharedBalance;
            if (fishShopSold >= 0)
            {
                if (sold != fishShopSold)
                {
                    if (sold != fishShopSold + 1 || balance <= fishShopLedgerBalance) { Fail($"Sale record/income mismatch: {fishShopSold}->{sold}, {fishShopLedgerBalance}->{balance}"); return; }
                    report.fishShopIncomes.Add(balance - fishShopLedgerBalance);
                }
                else if (balance > fishShopLedgerBalance) { Fail($"Income without a sale record: {fishShopLedgerBalance}->{balance}"); return; }
            }
            fishShopSold = sold; fishShopLedgerBalance = balance;
        }
        private int fishShopLedgerBalance;

        private bool FishShopPassed() => report.fishShopWalks == 1 && report.fishShopCrewInside == expected && report.fishShopStoreVisited &&
            (!Host || report.fishShopIncomes.Count == 2) &&
            (!FishShopGuestSells || report.slot != FishShopSeller || (report.fishShopGuestIncome > 0 && report.fishShopRepeatRefused));
    }
}
