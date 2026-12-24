using System.Collections.Generic;
using DeepDive.Core.Contracts;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.Economy
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class EconomyPlayerSync : NetworkBehaviour
    {
        // Notification after the service transaction/save has returned its actual outcome.
        public static event System.Action<EconomyPlayerSync, TownServiceOutcome> ServiceOutcomeForPresentation;
        // Composition may render the physical shelf/cashier panel. False retains
        // the legacy panel in scenes where no physical shelves were constructed.
        public static System.Func<EconomyPlayerSync, bool> DrawPhysicalShop;
        public readonly NetworkVariable<int> SharedBalance = new NetworkVariable<int>();
        public readonly NetworkVariable<ulong> LastRequestId = new NetworkVariable<ulong>();
        public readonly NetworkVariable<bool> LastAccepted = new NetworkVariable<bool>();
        public readonly NetworkVariable<FixedString32Bytes> LastReasonCode = new NetworkVariable<FixedString32Bytes>();

        // P3.2 town state, host-written and only informational for the client UI.
        public readonly NetworkVariable<int> PendingCatches = new NetworkVariable<int>();
        public readonly NetworkVariable<int> PendingRecordings = new NetworkVariable<int>();
        public readonly NetworkVariable<int> BoatPartsDone = new NetworkVariable<int>();
        public readonly NetworkVariable<int> BoatPartsMask = new NetworkVariable<int>();
        public readonly NetworkVariable<int> BoatMaterialsMask = new NetworkVariable<int>();
        public readonly NetworkVariable<FixedString32Bytes> ActiveServiceId = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<ulong> LastServiceRequestId = new NetworkVariable<ulong>();
        public readonly NetworkVariable<byte> LastServiceType = new NetworkVariable<byte>();
        public readonly NetworkVariable<bool> LastServiceAccepted = new NetworkVariable<bool>();
        public readonly NetworkVariable<FixedString32Bytes> LastServiceReason = new NetworkVariable<FixedString32Bytes>();
        public readonly NetworkVariable<int> LastServiceAmount = new NetworkVariable<int>();
        public readonly NetworkVariable<int> LastServiceItems = new NetworkVariable<int>();

        // P4.1 shared day, host-written, mirrored to every player like the balance. Clients only display it.
        public readonly NetworkVariable<int> DayNumber = new NetworkVariable<int>(1);
        public readonly NetworkVariable<int> DayClockMinute = new NetworkVariable<int>(DayIds.DayStartMinute);
        public readonly NetworkVariable<byte> DayPhaseValue = new NetworkVariable<byte>();
        // #405: which DayProfile the host runs, so every machine shows the same closing hour and warnings.
        public readonly NetworkVariable<byte> DayProfileCode = new NetworkVariable<byte>();
        // #407: the finished demo's subscribers, -1 until the last close is on disk. In the same object as the day, so a guest never sees the
        // finished morning with an older number.
        public readonly NetworkVariable<int> DemoResultFollowers = new NetworkVariable<int>(-1);
        public readonly NetworkVariable<int> DaySleepingCount = new NetworkVariable<int>();
        public readonly NetworkVariable<int> DayActiveCount = new NetworkVariable<int>();
        public readonly NetworkVariable<int> DayWeatherSeed = new NetworkVariable<int>();
        // The last closed day's summary (a new number appears in SummaryDayNumber exactly once per close).
        public readonly NetworkVariable<int> SummaryDayNumber = new NetworkVariable<int>();
        public readonly NetworkVariable<byte> SummaryReason = new NetworkVariable<byte>();
        public readonly NetworkVariable<int> SummaryFishSold = new NetworkVariable<int>();
        public readonly NetworkVariable<int> SummaryIncome = new NetworkVariable<int>();
        public readonly NetworkVariable<int> SummaryExpenses = new NetworkVariable<int>();
        public readonly NetworkVariable<int> SummaryDiscoveries = new NetworkVariable<int>();
        public readonly NetworkVariable<int> SummaryLostDivers = new NetworkVariable<int>();

        // P4.3-C fleet mirror (host-written): which of VehicleIds.All are owned (bit i) and which one is active.
        public readonly NetworkVariable<int> FleetOwnedMask = new NetworkVariable<int>();
        public readonly NetworkVariable<FixedString32Bytes> ActiveVehicleId = new NetworkVariable<FixedString32Bytes>();
        private System.Func<string> _clientActiveProvider;

        // P4.4-C deep progression mirror (host-written): the stage and the trace count only - never a position - so the encyclopedia
        // can show where the chain stands. Guests bind BossProgression to it for read-only use.
        public readonly NetworkVariable<byte> DeepStage = new NetworkVariable<byte>();
        public readonly NetworkVariable<int> DeepTraces = new NetworkVariable<int>();
        public readonly NetworkVariable<bool> DeepBossCompleted = new NetworkVariable<bool>();
        private System.Func<DeepProgressionState> _clientProgressionProvider;

        public readonly NetworkVariable<int> StoredCatches = new NetworkVariable<int>();
        // Host-written, read by the owner's storage panel: what I can put in / what is in there.
        public readonly NetworkList<FixedString64Bytes> CarriedCatchIds = new NetworkList<FixedString64Bytes>();
        public readonly NetworkList<FixedString64Bytes> StoredCatchIdList = new NetworkList<FixedString64Bytes>();
        private ulong _storageRequestId;

        private float _summaryShownUntil;
        private int _observedSummaryDay;

        private EconomyManager _economy;
        private ulong _observedRequestId;
        private ulong _observedServiceRequestId;
        private ulong _localRequestId;
        private string _statusMessage = "";
        private float _statusUntil;
        private int _observedBalance;

        public bool ShopOpen => ActiveServiceId.Value.ToString() == TownServiceCatalog.EquipmentShopId;
        public bool VendorOpen => ActiveServiceId.Value.ToString() == TownServiceCatalog.VehicleVendorId;

        public override void OnNetworkSpawn()
        {
            EnsureEconomy();
            // A guest has no economy: its map/UI read the active boat from its own mirror. The host binds the economy itself.
            if (IsOwner && !IsServer)
            {
                _clientActiveProvider = () => ActiveVehicleId.Value.ToString();
                ActiveVehicle.Bind(_clientActiveProvider);
                _clientProgressionProvider = () => new DeepProgressionState((DeepProgressionStage)DeepStage.Value, DeepTraces.Value, DeepProgressionIds.RequiredTraceCount,
                    DeepBossCompleted.Value ? new[] { DeepProgressionIds.BossId } : null, 0);
                BossProgression.Bind(_clientProgressionProvider);
            }
            // A player who (re)spawns starts at today's day, not at the variable defaults.
            if (IsServer && DayLock.StateProvider != null)
            {
                PublishDay(DayLock.StateProvider());
                PublishSummary(DayLock.SummaryProvider != null ? DayLock.SummaryProvider() : null);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (_clientActiveProvider != null) { ActiveVehicle.Unbind(_clientActiveProvider); _clientActiveProvider = null; }
            if (_clientProgressionProvider != null) { BossProgression.Unbind(_clientProgressionProvider); _clientProgressionProvider = null; }
            if (_economy != null) _economy.OnBalanceChanged -= Refresh;
            _economy = null;
        }

        private void EnsureEconomy()
        {
            if (!IsServer || _economy != null) return;
            _economy = FindFirstObjectByType<EconomyManager>();
            if (_economy == null) return;
            _economy.OnBalanceChanged += Refresh;
            Refresh();
        }

        private void Refresh()
        {
            if (IsServer && _economy != null) SharedBalance.Value = _economy.SharedBalance;
        }

        public void PublishPurchaseResult(TransactionResult result)
        {
            if (!IsServer || result.RequestId < LastRequestId.Value) return;
            LastReasonCode.Value = new FixedString32Bytes(result.ReasonCode);
            LastAccepted.Value = result.Accepted;
            LastRequestId.Value = result.RequestId;
        }

        public void PublishServiceOutcome(TownServiceOutcome outcome)
        {
            if (!IsServer) return;
            if ((outcome.ServiceType == ServicePointType.EquipmentShop || outcome.ServiceType == ServicePointType.VehicleVendor) && outcome.ReasonCode == "ShopOpen")
            {
                SetActiveService(outcome.ServiceId);
                return;
            }
            LastServiceType.Value = (byte)outcome.ServiceType;
            LastServiceAccepted.Value = outcome.Accepted;
            LastServiceReason.Value = new FixedString32Bytes(outcome.ReasonCode);
            LastServiceAmount.Value = outcome.Amount;
            LastServiceItems.Value = outcome.ItemCount;
            // Written last so the owner sees a consistent outcome when it observes the id change.
            LastServiceRequestId.Value = outcome.RequestId;
            ServiceOutcomeForPresentation?.Invoke(this, outcome);
        }

        public void SetActiveService(string serviceId)
        {
            if (!IsServer) return;
            var value = new FixedString32Bytes(serviceId ?? "");
            if (!ActiveServiceId.Value.Equals(value)) ActiveServiceId.Value = value;
        }

        public void PublishTownProgress(int pendingCatches, int pendingRecordings, int boatPartsDone, int boatPartsMask = 0)
        {
            if (!IsServer) return;
            if (PendingCatches.Value != pendingCatches) PendingCatches.Value = pendingCatches;
            if (PendingRecordings.Value != pendingRecordings) PendingRecordings.Value = pendingRecordings;
            if (BoatPartsDone.Value != boatPartsDone) BoatPartsDone.Value = boatPartsDone;
            if (BoatPartsMask.Value != boatPartsMask) BoatPartsMask.Value = boatPartsMask;
        }

        public void PublishProgression(DeepProgressionState state)
        {
            if (!IsServer) return;
            if (DeepStage.Value != (byte)state.Stage) DeepStage.Value = (byte)state.Stage;
            if (DeepTraces.Value != state.TracesFound) DeepTraces.Value = state.TracesFound;
            var completed = state.IsCompleted(DeepProgressionIds.BossId);
            if (DeepBossCompleted.Value != completed) DeepBossCompleted.Value = completed;
        }

        public void PublishFleet(int ownedMask, string activeBoatId)
        {
            if (!IsServer) return;
            if (FleetOwnedMask.Value != ownedMask) FleetOwnedMask.Value = ownedMask;
            var active = new FixedString32Bytes(activeBoatId ?? string.Empty);
            if (!ActiveVehicleId.Value.Equals(active)) ActiveVehicleId.Value = active;
        }

        public void PublishDay(CampaignDayState state)
        {
            if (!IsServer) return;
            if (DayProfileCode.Value != state.Profile.Code) DayProfileCode.Value = state.Profile.Code;
            if (DayNumber.Value != state.DayNumber) DayNumber.Value = state.DayNumber;
            if (DayClockMinute.Value != state.ClockMinute) DayClockMinute.Value = state.ClockMinute;
            if (DayPhaseValue.Value != (byte)state.Phase) DayPhaseValue.Value = (byte)state.Phase;
            if (DaySleepingCount.Value != state.SleepingPlayers.Count) DaySleepingCount.Value = state.SleepingPlayers.Count;
            if (DayActiveCount.Value != state.ActivePlayers.Count) DayActiveCount.Value = state.ActivePlayers.Count;
            if (DayWeatherSeed.Value != state.WeatherSeed) DayWeatherSeed.Value = state.WeatherSeed;
        }

        public void PublishDemoResult(int followers)
        {
            if (IsServer && DemoResultFollowers.Value != followers) DemoResultFollowers.Value = followers;
        }

        public void PublishStorage(int storedCount)
        {
            if (IsServer && StoredCatches.Value != storedCount) StoredCatches.Value = storedCount;
        }

        // Rewritten only when the set actually changed, so a steady state costs no network traffic.
        public void PublishStorageLists(IReadOnlyList<string> carried, IReadOnlyList<string> stored)
        {
            if (!IsServer) return;
            Sync(CarriedCatchIds, carried);
            Sync(StoredCatchIdList, stored);
        }

        private static void Sync(NetworkList<FixedString64Bytes> list, IReadOnlyList<string> ids)
        {
            var same = list.Count == ids.Count;
            for (var i = 0; same && i < ids.Count; i++)
                if (list[i].ToString() != ids[i]) same = false;
            if (same) return;
            list.Clear();
            for (var i = 0; i < ids.Count; i++) list.Add(new FixedString64Bytes(ids[i]));
        }

        public void RequestStoreItem(string itemId)
        {
            if (!IsSpawned || !IsOwner || string.IsNullOrWhiteSpace(itemId)) return;
            RequestStoreServerRpc(new FixedString64Bytes(itemId), ++_storageRequestId);
        }

        public void RequestRetrieveItem(string itemId)
        {
            if (!IsSpawned || !IsOwner || string.IsNullOrWhiteSpace(itemId)) return;
            RequestRetrieveServerRpc(new FixedString64Bytes(itemId), ++_storageRequestId);
        }

        // The seam refuses unless Mehmet's/the composition layer verified the player is at the storage.
        [ServerRpc(RequireOwnership = true)]
        private void RequestStoreServerRpc(FixedString64Bytes itemId, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            PublishPurchaseResult(HomeStorageItems.TryStore(new PlayerId(OwnerClientId), itemId.ToString(), requestId));
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestRetrieveServerRpc(FixedString64Bytes itemId, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            PublishPurchaseResult(HomeStorageItems.TryRetrieve(new PlayerId(OwnerClientId), itemId.ToString(), requestId));
        }

        public void PublishSummary(DaySummary summary)
        {
            if (!IsServer || summary == null || summary.DayNumber <= SummaryDayNumber.Value) return;
            SummaryReason.Value = (byte)summary.Reason;
            SummaryFishSold.Value = summary.FishSold;
            SummaryIncome.Value = summary.Income;
            SummaryExpenses.Value = summary.Expenses;
            SummaryDiscoveries.Value = summary.DiscoveredSpeciesIds.Count;
            SummaryLostDivers.Value = summary.LostDivers;
            // Written last, so an observer that sees the day number sees the whole summary.
            SummaryDayNumber.Value = summary.DayNumber;
        }

        public void RequestPurchase(string itemId)
        {
            if (!IsSpawned || !IsOwner || string.IsNullOrWhiteSpace(itemId)) return;
            var id = ++_localRequestId;
            RequestPurchaseServerRpc(new FixedString32Bytes(itemId), id);
        }

        public void RequestSelectVehicle(string boatId)
        {
            if (!IsSpawned || !IsOwner || string.IsNullOrWhiteSpace(boatId)) return;
            RequestSelectVehicleServerRpc(new FixedString32Bytes(boatId), ++_localRequestId);
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestSelectVehicleServerRpc(FixedString32Bytes boatId, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            PublishPurchaseResult(VehicleSelectionAuthority.TrySelect(new PlayerId(OwnerClientId), boatId.ToString(), requestId));
        }

        [ServerRpc(RequireOwnership = true)]
        private void RequestPurchaseServerRpc(FixedString32Bytes equipmentId, ulong requestId, ServerRpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || requestId == 0) return;
            var result = EconomyPurchaseAuthority.TryPurchase(new PlayerId(OwnerClientId), equipmentId.ToString(), requestId);
            PublishPurchaseResult(result);
        }

        private void Update()
        {
            EnsureEconomy();
            if (!IsSpawned || !IsOwner) return;

            if (SharedBalance.Value > _observedBalance)
            {
                _statusMessage = $"KAZANC: +{SharedBalance.Value - _observedBalance} KREDI";
                _statusUntil = Time.unscaledTime + 3f;
            }
            _observedBalance = SharedBalance.Value;

            ObserveServiceOutcome();
            if (SummaryDayNumber.Value != _observedSummaryDay)
            {
                _observedSummaryDay = SummaryDayNumber.Value;
                _summaryShownUntil = Time.unscaledTime + 12f;
            }

            if (LastRequestId.Value == 0 || LastRequestId.Value == _observedRequestId) return;
            _observedRequestId = LastRequestId.Value;
            _statusMessage = LastAccepted.Value ? "TAMAM" : FriendlyReason(LastReasonCode.Value.ToString());
            _statusUntil = Time.unscaledTime + 2f;
        }

        private void ObserveServiceOutcome()
        {
            if (LastServiceRequestId.Value == 0 || LastServiceRequestId.Value == _observedServiceRequestId) return;
            _observedServiceRequestId = LastServiceRequestId.Value;

            if (!LastServiceAccepted.Value)
                _statusMessage = FriendlyReason(LastServiceReason.Value.ToString());
            else if ((ServicePointType)LastServiceType.Value == ServicePointType.FishBuyer)
                _statusMessage = $"AV SATILDI: +{LastServiceAmount.Value} KREDI ({LastServiceItems.Value} AV)";
            else if ((ServicePointType)LastServiceType.Value == ServicePointType.RecordingBuyer)
                _statusMessage = $"KAYIT TESLIM: +{LastServiceAmount.Value} KREDI ({LastServiceItems.Value} KAYIT)";
            else return;
            _statusUntil = Time.unscaledTime + 3f;
        }

        private static string FriendlyReason(string reason) => reason switch
        {
            "InsufficientFunds" => "YETERSIZ PARA",
            "AlreadyProcessed" => "ZATEN SAHIPSIN",
            "WrongPhase" => "DALISTA ALISVERIS YOK",
            "PlayerInactive" => "OYUNCU AKTIF DEGIL",
            "InvalidState" => "DUKKAN HAZIR DEGIL",
            "InvalidTarget" => "GECERSIZ URUN",
            "SaveFailed" => "KAYIT HATASI",
            "NotAtShop" => "DUKKANA YAKIN DEGILSIN",
            "NotAtStorage" => "DEPODAN UZAKSIN",
            "StorageFull" => "DEPO DOLU",
            "InventoryFull" => "CANTA DOLU",
            "DayClosing" => "GUN KAPANIYOR",
            "NothingToTurnIn" => "TESLIM EDILECEK URUN YOK",
            "RequirementMissing" => "GEREKSINIM EKSIK (onceki kademe/gelisim)",
            "NotOwned" => "BU ARAC SENIN DEGIL",
            "TripActive" => "TEKNE SEFERDE",
            "SeatsOccupied" => "TEKNEDE OYUNCU VAR",
            _ => string.IsNullOrWhiteSpace(reason) ? "ISLEM REDDEDILDI" : reason
        };

        // #327: the always-on HUD lines and the day box have no controls, but IMGUI called this for layout, repaint and every
        // input event and the lines were formatted on each (2.1 KB of garbage a frame in the world profile, the largest
        // single view). They are now drawn on repaint only and formatted only when a value they show changes. The shop and
        // harbour vendor panels have buttons, so they keep every event. Same boxes, same text.
        private string balanceLine, pendingLine, repairLine, storeLine, dayLine, dayWarning = "";
        private int balanceShown = int.MinValue, repairShown = int.MinValue, storeShown = int.MinValue;
        private (int Catches, int Recordings) pendingShown = (int.MinValue, 0);
        private (int Day, int Minute, byte Phase, int Sleeping, int Active) dayShown = (int.MinValue, 0, 0, 0, 0);

        private void OnGUI()
        {
            if (!IsSpawned || !IsOwner) return;
            if (Event.current.type == EventType.Repaint)
            {
                if (balanceLine == null || balanceShown != SharedBalance.Value)
                { balanceShown = SharedBalance.Value; balanceLine = $"PARA: {SharedBalance.Value}"; }
                if (pendingLine == null || pendingShown != (PendingCatches.Value, PendingRecordings.Value))
                {
                    pendingShown = (PendingCatches.Value, PendingRecordings.Value);
                    pendingLine = $"BEKLEYEN: {PendingCatches.Value} AV / {PendingRecordings.Value} KAYIT";
                }
                if (repairLine == null || repairShown != BoatPartsDone.Value)
                { repairShown = BoatPartsDone.Value; repairLine = $"SANDAL ONARIM: {BoatPartsDone.Value}/{BoatRepairParts.All.Count}"; }
                if (storeLine == null || storeShown != StoredCatches.Value)
                { storeShown = StoredCatches.Value; storeLine = $"DEPO: {StoredCatches.Value} AV"; }
                GUI.Box(new Rect(20, 166, 230, 24), balanceLine);
                GUI.Box(new Rect(20, 194, 230, 24), pendingLine);
                GUI.Box(new Rect(20, 222, 230, 24), repairLine);
                GUI.Box(new Rect(20, 250, 230, 24), "F: NPC ILE ETKILESIM");
                GUI.Box(new Rect(20, 138, 230, 24), storeLine);
                DrawDay();

                if (Time.unscaledTime < _statusUntil && !string.IsNullOrEmpty(_statusMessage))
                    GUI.Box(new Rect(20, 278, 260, 24), _statusMessage);
            }

            if (VendorOpen) { DrawVendor(); return; }
            if (!ShopOpen) return;
            if (DrawPhysicalShop != null && DrawPhysicalShop(this)) return;
            GUI.Box(new Rect(270, 20, 590, 296), "EKIPMAN DUKKANI");
            ShopRow(50, "Tup I  | +30 sn | 100", "TUP I AL", "tube-1");
            ShopRow(88, "Tup II | +60 sn | 250", "TUP II AL", "tube-2");
            ShopRow(126, "Temel kamera | 150", "KAMERA AL", EconomyManager.CameraBasicId);
            ShopRow(164, "Gelismis kamera | 400", "KAMERA II AL", EconomyManager.CameraAdvancedId);
            ShopRow(202, "Profesyonel kamera | 900", "KAMERA III AL", EconomyManager.CameraProId);
            ShopRow(240, "Tup III | +90 sn | 500 (dukkan gelisimi)", "TUP III AL", DevelopmentCatalog.ShopUnlockedEquipmentId);
            ShopRow(50, "Palet I | 220", "PALET AL", EconomyManager.FinsId, 574);
            ShopRow(88, "Canta I | 260", "CANTA AL", EconomyManager.BagId, 574);
            ShopRow(126, "Zipkin I | 300", "ZIPKIN AL", EconomyManager.HarpoonId, 574);
            ShopRow(164, "Govde tahtasi | 120", "GOVDE AL", BoatRepairParts.Hull, 574);
            ShopRow(202, "Oturak destegi | 120", "DESTEK AL", BoatRepairParts.Engine, 574);
            ShopRow(240, "Kurek baglantisi | 120", "BAGLANTI AL", BoatRepairParts.FuelTank, 574);
        }

        // Harbor vendor: one row per vehicle. Buy (host checks money / chain / day), select (host checks owned, docked, empty).
        private void DrawVendor()
        {
            GUI.Box(new Rect(270, 20, 330, 216), "LIMAN SATICISI");
            var active = ActiveVehicleId.Value.ToString();
            var y = 50f;
            for (var i = 0; i < VehicleCatalog.All.Count; i++, y += 56f)
            {
                var definition = VehicleCatalog.All[i];
                var owned = (FleetOwnedMask.Value & (1 << i)) != 0;
                var state = owned ? (definition.BoatId == active ? "AKTIF" : "SAHIPSIN") : definition.IsForSale ? definition.Price.ToString() : "ONARILINCA SENIN";
                GUI.Label(new Rect(284, y, 300, 18), $"{definition.DisplayName} | {state}");
                if (owned)
                {
                    if (definition.BoatId != active && GUI.Button(new Rect(284, y + 18, 300, 18), "AKTIF YAP")) RequestSelectVehicle(definition.BoatId);
                }
                else if (definition.IsForSale && GUI.Button(new Rect(284, y + 18, 300, 18), "SATIN AL")) RequestPurchase(definition.BoatId);
            }
        }

        private void DrawDay()
        {
            var minute = DayClockMinute.Value;
            var phase = (DayPhase)DayPhaseValue.Value;
            var now = (DayNumber.Value, minute, DayPhaseValue.Value, DaySleepingCount.Value, DayActiveCount.Value);
            if (dayLine == null || dayShown != now)
            {
                dayShown = now;
                dayLine = phase == DayPhase.Running
                    ? $"GUN {DayNumber.Value}  {minute / 60 % 24:00}:{minute % 60:00}   UYKU {DaySleepingCount.Value}/{DayActiveCount.Value}"
                    : $"GUN {DayNumber.Value}  {DayPhaseLabel(phase)}";
                dayWarning = phase == DayPhase.Running ? DayWarning(DayProfile.FromCode(DayProfileCode.Value), minute) : "";
            }
            var wide = 320f;
            GUI.Box(new Rect((Screen.width - wide) * 0.5f, 8, wide, 24), dayLine);
            if (dayWarning.Length > 0) GUI.Box(new Rect((Screen.width - wide) * 0.5f, 36, wide, 24), dayWarning);

            if (Time.unscaledTime >= _summaryShownUntil || SummaryDayNumber.Value <= 0) return;
            var box = new Rect((Screen.width - 360f) * 0.5f, 70, 360, 128);
            GUI.Box(box, $"GUN {SummaryDayNumber.Value} OZETI" + ((DayCloseReason)SummaryReason.Value == DayCloseReason.Midnight ? $" ({ClockText(DayProfile.FromCode(DayProfileCode.Value).EndMinute)})" : " (UYKU)"));
            GUI.Label(new Rect(box.x + 12, box.y + 26, 340, 20), $"Satilan av: {SummaryFishSold.Value}");
            GUI.Label(new Rect(box.x + 12, box.y + 46, 340, 20), $"Gelir {SummaryIncome.Value} / Gider {SummaryExpenses.Value} / Net {SummaryIncome.Value - SummaryExpenses.Value}");
            GUI.Label(new Rect(box.x + 12, box.y + 66, 340, 20), $"Yeni tur: {SummaryDiscoveries.Value}");
            GUI.Label(new Rect(box.x + 12, box.y + 86, 340, 20), $"Geri donemeyen dalgic: {SummaryLostDivers.Value}");
        }

        public static string ClockText(int minute) => $"{minute / 60 % 24:00}:{minute % 60:00}";

        // The return warning of the running profile ("" = none yet).
        public static string DayWarning(DayProfile profile, int minute)
        {
            if (minute < profile.FirstWarningMinute) return "";
            var last = minute >= profile.SecondWarningMinute;
            if (profile.EndMinute == DayIds.DayEndMinute) return last ? "GECE YARISINA 1 SAAT: DON!" : "GECE YARISINA 2 SAAT KALDI";
            return $"{ClockText(profile.EndMinute)} KAPANISINA " + (last ? "1 SAAT: DON!" : "2 SAAT KALDI");
        }

        private static string DayPhaseLabel(DayPhase phase) => phase switch
        {
            DayPhase.Closing => "GUN KAPANIYOR",
            DayPhase.Summary => "GUN OZETI",
            DayPhase.Morning => "SABAH",
            DayPhase.Finished => "SABAH - DEMO BITTI",
            _ => ""
        };

        private void ShopRow(float y, string label, string button, string itemId, float x = 284f)
        {
            GUI.Label(new Rect(x, y, 260, 18), label);
            if (GUI.Button(new Rect(x, y + 18, 260, 18), button)) RequestPurchase(itemId);
        }
    }
}
