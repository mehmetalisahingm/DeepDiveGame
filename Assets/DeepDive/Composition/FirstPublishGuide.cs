using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Inventory;
using DeepDive.Media;
using DeepDive.Network;
using UnityEngine;

namespace DeepDive.Composition
{
    // #404 (Demo D06): the crew's next step from the first catch to the first published video, read from what the host already replicates.
    // It gives no reward and remembers nothing, so it is right after a reload or a rejoin too. "" = the crew has had its first result.
    public static class FirstPublishGuide
    {
        public static string Next(bool hasMirror, MediaSaveData media, bool swimming, bool cameraOwned, int bagItems, int pendingCatches, int balance)
        {
            if (!hasMirror || media == null) return "";
            var publications = media.Publications;
            for (var i = 0; i < publications.Count; i++)
                if (!string.IsNullOrEmpty(publications[i].SettledId)) return "";
            if (publications.Count > 0) return "YAYIN SIRADA - Yataga girin, sonuc sabah gelir.";
            for (var i = 0; i < media.Clips.Count; i++)
                if (media.Clips[i].Quality > 0) return "KLIP HAZIR - Evdeki PC'ye git, sec ve YAYINLA.";
            if (swimming)
                return cameraOwned ? "KAYIT - C: kamera, hedefi ortala, R: baslat / durdur" : "ILK AV - 1: ZIPKIN  E: TOPLA, sonra sahile don.";
            if (bagItems > 0) return "AV CANTADA - Balikciya gotur, F ile teslim et.";
            if (pendingCatches > 0) return "AV TESLIM EDILDI - Balikciyla F ile satisi tamamla.";
            if (cameraOwned) return "KAMERA HAZIR - Dal ve bir baligi C ile filme al.";
            if (balance >= SuccessFeedbackRules.CameraBasicPrice) return "PARA YETER - Ekipman dukkanindan kamera al (150).";
            return "ILK HEDEF - Sahile git, dal ve ilk avini topla.";
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap() => FirstSessionObjectiveView.CampaignStep = For;

        private static string For(NetworkPlayer player)
        {
            var sync = player.GetComponent<EconomyPlayerSync>();
            var bag = player.GetComponent<InventoryPlayerSync>();
            if (sync == null || bag == null) return "";
            // The result screen, the PC and the shop panels say what to do themselves.
            if ((DayPhase)sync.DayPhaseValue.Value == DayPhase.Finished || HomePcView.PanelOpen || sync.ShopOpen || sync.VendorOpen) return null;
            return Next(MediaNetworkBinding.HasMirror, MediaNetworkBinding.Mirrored, player.Swimming.Value,
                player.CurrentCameraTier != CameraTier.None || player.HeadCameraOwned.Value,
                bag.BagItemCount.Value, sync.PendingCatches.Value, sync.SharedBalance.Value);
        }
    }
}
