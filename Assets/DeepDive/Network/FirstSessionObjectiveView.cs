using DeepDive.Core.Contracts;
using UnityEngine;

namespace DeepDive.Network
{
    // P4/#278: small owner-only guidance for the first playable loop.
    // It only reads already replicated host-confirmed state, never grants
    // rewards, publishes progress, or changes input/network/save authority.
    public static class FirstSessionObjectiveRules
    {
        public static bool ShouldCelebratePickup(bool previouslyCelebrated, PlayerFeedbackCue cue)
            => !previouslyCelebrated && cue == PlayerFeedbackCue.PickupAccepted;

        // The default map lives in the top-right 220 x 220 area.
        // Keep onboarding beneath the player's top-left health/O2 HUD,
        // away from the map and the store's top-right cashier overlay.
        public static Rect ObjectivePanelRect(float screenWidth)
        {
            var width = Mathf.Min(380f, screenWidth - 40f);
            // #404: the left column has money, storage and boat lines from 138 to 442, which were drawn over this panel. Beside it, below
            // the day summary, there is room on any window the map does not reach into.
            if (screenWidth >= 900f) return new Rect(270f, 204f, width, 74f);
            return new Rect(20f, screenWidth >= 640f ? 145f : 252f, width, 74f);
        }

        public static string Next(bool passive, bool selectedProduct, bool recording,
            bool swimming, bool confirmedPickup)
        {
            if (passive) return "DALIS BITTI - Ekibinle guvenli donusu tamamla.";
            if (selectedProduct) return "URUN SECILDI - Kasaya gotur ve F ile ode.";
            if (recording) return "KAYIT SURUYOR - Klibi bitir, guvenle eve don.";
            if (swimming) return "DALIS - 1: ZIPKIN  2: KAMERA  E: TOPLA";
            if (confirmedPickup) return "ILK TOPLAMA TAMAM - Satisi ve ev PC yayini kontrol et.";
            return "ILK HEDEF - Hazirlan, sahile git ve dalisa basla.";
        }
    }

    [DisallowMultipleComponent]
    public sealed class FirstSessionObjectiveView : MonoBehaviour
    {
        private const float FirstMinutesSeconds = 150f;
        private NetworkPlayer player;
        private float visibleUntil;
        private float successUntil;
        private ulong lastActionRequest;
        private bool initialized;
        private bool enabledByPlayer = true;
        private bool confirmedPickup;
        private string campaignStep = "";
        private float nextStepAt;

        // #404: the crew's next step up to the first published video, from replicated campaign state ("" = finished, null = show nothing now). Composition sets it;
        // while there is one the panel stays past the first minutes.
        public static System.Func<NetworkPlayer, string> CampaignStep;

        // Things in progress and safety first, then the crew's next step.
        public static string Choose(string current, bool busy, string campaign) =>
            busy || string.IsNullOrEmpty(campaign) ? current : campaign;

        private void Awake()
        {
            player = GetComponent<NetworkPlayer>();
            visibleUntil = Time.unscaledTime + FirstMinutesSeconds;
        }

        private void Update()
        {
            if (player == null || !player.IsSpawned || !player.IsOwner) return;
            if (Input.GetKeyDown(KeyCode.F2)) enabledByPlayer = !enabledByPlayer;
            if (Time.unscaledTime >= nextStepAt)
            {
                nextStepAt = Time.unscaledTime + 0.5f;
                campaignStep = CampaignStep != null ? CampaignStep(player) : "";
            }
            if (!initialized)
            {
                initialized = true;
                lastActionRequest = player.LastActionRequestId.Value;
                return;
            }

            var request = player.LastActionRequestId.Value;
            if (request == 0 || request == lastActionRequest) return;
            lastActionRequest = request;
            var feedback = ActionFeedbackRules.Resolve(
                (PlayerActionKind)player.LastActionKind.Value,
                (PlayerActionResult)player.LastActionResult.Value);
            // This is a first-session milestone, not a celebration for
            // every future catch. Do not resurrect onboarding after it expires.
            if (!FirstSessionObjectiveRules.ShouldCelebratePickup(confirmedPickup, feedback.Cue)) return;
            confirmedPickup = true;
            successUntil = Time.unscaledTime + 6f;
        }

        private void OnGUI()
        {
            if (player == null || !player.IsSpawned || !player.IsOwner || !enabledByPlayer || campaignStep == null ||
                (campaignStep.Length == 0 && Time.unscaledTime > visibleUntil && Time.unscaledTime > successUntil)) return;
            // #327: drawing only, no controls: skip the layout pass and every non-repaint event.
            useGUILayout = false;
            if (Event.current.type != EventType.Repaint) return;

            // Narrow windows cannot fit the map and the guidance below it.
            if (Screen.width < 640 && Screen.height < 340) return;
            var panel = FirstSessionObjectiveRules.ObjectivePanelRect(Screen.width);
            var width = panel.width;
            if (width <= 180f) return;
            var previous = GUI.color;
            GUI.color = new Color(0.07f, 0.16f, 0.20f, 0.87f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Time.unscaledTime < successUntil
                ? new Color(1f, 0.84f, 0.49f)
                : new Color(0.65f, 0.90f, 0.94f);
            GUI.Label(new Rect(panel.x + 12f, panel.y + 7f, width - 24f, 20f),
                Time.unscaledTime < successUntil ? "BASARDIN! ILK TOPLAMA" : "SIRADAKI ADIM   [F2: GIZLE]");
            GUI.color = Color.white;
            var productSelected = !string.IsNullOrEmpty(player.SelectedShopItem.Value.ToString());
            var message = Choose(FirstSessionObjectiveRules.Next(
                player.Passive.Value,
                productSelected,
                player.RecordingPresentation.Value,
                player.Swimming.Value,
                confirmedPickup), player.Passive.Value || productSelected || player.RecordingPresentation.Value, campaignStep);
            GUI.Label(new Rect(panel.x + 12f, panel.y + 36f, width - 24f, 26f), message);
            GUI.color = previous;
        }
    }
}
