using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.MapUI;
using DeepDive.Network;
using DeepDive.Trip;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DeepDive.Composition
{
    // The local player's map screen (#66). It owns no trip, position or transform rules: the trip
    // phase and the boat's approved pose come from Mehmet's BoatTripPlayerSync mirror, the party's
    // approved positions are the host-authoritative NetworkPlayer transforms every client already
    // replicates, the world<->map arithmetic is Utku's DiveRegionField, and which icons exist is
    // BoatMapPresenter's. This class only gathers those inputs and draws the result.
    //
    // Nothing here is a second source of truth: a position that cannot be converted (outside the
    // region) or a boat pose the host has not published is left off the map, never guessed.
    [DisallowMultipleComponent]
    public sealed class BoatMapView : MonoBehaviour
    {
        public const KeyCode ToggleKey = KeyCode.M;
        private const float RefreshInterval = 0.1f;
        private const float MapSize = 220f;
        private const string TeamPingIconPrefix = "team-ping-";

        // What the map currently shows, for the on-screen draw and for smoke evidence. Rebuilt on a
        // timer rather than per frame: icons move at most at boat speed and the presenter allocates.
        public static IReadOnlyList<MapIcon> LastIcons { get; private set; } = new List<MapIcon>();
        public static BoatTripPhase LastPhase { get; private set; }
        public static bool LastHadRegion { get; private set; }

        // #90 exploration layer: the fog tiles and encyclopedia this process is showing, rebuilt from
        // ExplorationMirror (host: the live read model; clients: the host's mirrored snapshot).
        public const KeyCode EncyclopediaKey = KeyCode.J;
        public static IReadOnlyList<FogTile> LastFog { get; private set; } = new List<FogTile>();
        public static IReadOnlyList<EncyclopediaEntry> LastEncyclopedia { get; private set; } = new List<EncyclopediaEntry>();
        private int fogRevision = -1;
        private bool encyclopediaVisible;

        private bool visible = true;
        private float nextRefresh;
        // #327: the map is shown by default and IMGUI calls OnGUI for layout, repaint and every input event; it drew the
        // fog tiles and built its label strings on each (0.31 ms main thread and 1.3 KB garbage a frame in the world
        // profile). It has no controls, so it now skips the layout pass, draws on repaint only and rebuilds a label only
        // when what it says changes.
        private string headerText, fogText, selfIconId;
        private BoatTripPhase headerPhase = (BoatTripPhase)255;
        private int fogTextRevision = -2;
        private ulong selfIconFor = ulong.MaxValue;
        private readonly Dictionary<string, string> playerLabels = new Dictionary<string, string>();

        private void Awake() => useGUILayout = false;
        private BoatTripPlayerSync localSync;
        private ulong localId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }

        private static void SceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<BoatMapView>() != null) return;
            var session = FindFirstObjectByType<SessionNetworkAdapter>();
            if (session != null) session.gameObject.AddComponent<BoatMapView>();
        }

        private void Update()
        {
            if (Input.GetKeyDown(ToggleKey)) visible = !visible;
            if (Input.GetKeyDown(EncyclopediaKey)) encyclopediaVisible = !encyclopediaVisible;
            RebuildExploration();
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + RefreshInterval;
            Rebuild();
        }

        private void Rebuild()
        {
            var manager = NetworkManager.Singleton;
            if (manager == null || !manager.IsListening || !ResolveLocalSync(manager) ||
                !DiveRegionField.TryFind(out var region))
            {
                LastIcons = new List<MapIcon>();
                LastHadRegion = false;
                return;
            }

            LastHadRegion = true;
            var anchors = FindObjectsByType<RouteAnchor>(FindObjectsSortMode.None);
            if (!TryAnchor(DiveRouteAnchors.Dock, region, anchors, out var dock)) return;
            // Read the selected route from the host-replicated trip, not the default
            // near-water anchorage. Motorboat/Research trips have DIFFERENT world anchors.
            var activeRouteId = localSync.RouteId.Value.ToString();
            var activeAnchorId = ResolveAnchorForRoute(activeRouteId);
            var hasAnchor = TryAnchor(activeAnchorId, region, anchors, out var anchor);

            (float X, float Z)? live = null;
            if (localSync.BoatVisible.Value && region.TryWorldToMap(localSync.BoatWorldPosition.Value, out var boatMap))
                live = (boatMap.x, boatMap.y);

            var party = new List<(PlayerId Player, float X, float Z)>();
            var players = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None);
            for (var i = 0; i < players.Length; i++)
            {
                if (!players[i].IsSpawned) continue;
                // Refused out-of-region positions drop the icon; they are not clamped to an edge.
                if (region.TryWorldToMap(players[i].transform.position, out var map))
                    party.Add((new PlayerId(players[i].OwnerClientId), map.x, map.y));
            }

            LastPhase = (BoatTripPhase)localSync.Phase.Value;
            var icons = new List<MapIcon>(BoatMapPresenter.BuildIcons(
                LastPhase, ActiveVehicle.BoatId, dock,
                hasAnchor ? anchor : ((float, float)?)null,
                live, party, localSync.IsSeated, localSync.ManualMode.Value));

            if (localSync.ManualMode.Value)
                foreach (var anchorId in DiveRouteAnchors.AnchorPoints)
                    if (TryAnchor(anchorId, region, anchors, out var site))
                        icons.Add(new MapIcon(anchorId, site.X, site.Z));

            var pings = P4MapPositionFeed.SnapshotTeamPings();
            for (var i = 0; i < pings.Count; i++)
            {
                if (!region.TryWorldToMap(pings[i].WorldPosition, out var pingMap)) continue;
                icons.Add(new MapIcon(TeamPingIconPrefix + (byte)pings[i].Kind + "-" + pings[i].Player.Value,
                    pingMap.x, pingMap.y));
            }
            LastIcons = icons;
        }

        private void RebuildExploration()
        {
            if (!ExplorationMirror.HasData)
            {
                if (LastFog.Count > 0) { LastFog = new List<FogTile>(); LastEncyclopedia = new List<EncyclopediaEntry>(); }
                fogRevision = -1;
                return;
            }
            var snapshot = ExplorationMirror.Current;
            if (snapshot.Revision == fogRevision) return;
            fogRevision = snapshot.Revision;
            LastFog = ExplorationMapPresenter.BuildFog(snapshot);
            LastEncyclopedia = EncyclopediaPresenter.Build(snapshot);
        }

        private bool ResolveLocalSync(NetworkManager manager)
        {
            if (localSync != null && localSync.IsSpawned && localSync.IsOwner) return true;
            localSync = null;
            var syncs = FindObjectsByType<BoatTripPlayerSync>(FindObjectsSortMode.None);
            for (var i = 0; i < syncs.Length; i++)
            {
                if (!syncs[i].IsSpawned || !syncs[i].IsOwner) continue;
                localSync = syncs[i];
                localId = manager.LocalClientId;
                return true;
            }
            return false;
        }

        // The map does not own route progression. Use the authored World route definition
        // that the authoritative trip already selected. Unknown routes display no guessed
        // destination; empty route before the first trip preserves the P3 near-route map.
        public static string ResolveAnchorForRoute(string routeId)
        {
            if (string.IsNullOrEmpty(routeId)) return DiveRouteAnchors.AnchorPoint;
            return DiveRoutePath.TryGetDefinition(routeId, out var definition)
                ? definition.AnchorPointAnchor : string.Empty;
        }

        private static bool TryAnchor(string anchorId, DiveRegionField region, RouteAnchor[] anchors,
            out (float X, float Z) map)
        {
            map = default;
            for (var i = 0; i < anchors.Length; i++)
            {
                if (anchors[i].AnchorId != anchorId) continue;
                if (!region.TryWorldToMap(anchors[i].WorldPosition, out var m)) return false;
                map = (m.x, m.y);
                return true;
            }
            return false;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (encyclopediaVisible) DrawEncyclopedia();
            if (!visible || LastIcons.Count == 0) return;

            var rect = new Rect(Screen.width - MapSize - 20f, 20f, MapSize, MapSize);
            var previous = GUI.color;
            GUI.color = new Color(0.05f, 0.18f, 0.28f, 0.85f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = previous;
            DrawFog(rect);
            if (headerText == null || headerPhase != LastPhase)
            { headerPhase = LastPhase; headerText = $"HARITA [{ToggleKey}]  sandal: {LastPhase}"; }
            GUI.Label(new Rect(rect.x + 4f, rect.y + 2f, MapSize, 20f), headerText);
            if (LastFog.Count > 0)
            {
                if (fogText == null || fogTextRevision != fogRevision)
                {
                    fogTextRevision = fogRevision;
                    fogText = $"kesif {ExplorationMapPresenter.DiscoveredCount(LastFog)}/{LastFog.Count}   ansiklopedi [{EncyclopediaKey}]";
                }
                GUI.Label(new Rect(rect.x + 4f, rect.y + MapSize - 20f, MapSize, 20f), fogText);
            }

            for (var i = 0; i < LastIcons.Count; i++) DrawIcon(rect, LastIcons[i]);
        }

        // Undiscovered cells are covered; discovered ones show their depth band. Tiles and icons share the
        // region's 0..1 square (ExplorationMapProjection: exact for the -15..15 arena on the 5 m lines).
        private static void DrawFog(Rect map)
        {
            var previous = GUI.color;
            for (var i = 0; i < LastFog.Count; i++)
            {
                var t = LastFog[i];
                GUI.color = !t.Discovered ? new Color(0.02f, 0.03f, 0.05f, 0.9f)
                    : t.DepthBandId == DepthBandIds.Shallow ? new Color(0.25f, 0.6f, 0.75f, 0.35f)
                    : new Color(0.3f, 0.5f, 0.55f, 0.2f);
                var x = map.x + (t.CenterU - t.Width * 0.5f) * map.width;
                var y = map.y + (1f - t.CenterV - t.Height * 0.5f) * map.height;
                GUI.DrawTexture(new Rect(x, y, t.Width * map.width, t.Height * map.height), Texture2D.whiteTexture);
            }
            GUI.color = previous;
        }

        private static void DrawEncyclopedia()
        {
            var rows = Mathf.Max(1, LastEncyclopedia.Count);
            var box = new Rect(20f, Screen.height - 88f - rows * 44f, 380f, 64f + rows * 44f);
            GUI.Box(box, $"ANSIKLOPEDI [{EncyclopediaKey}]  ({LastEncyclopedia.Count} tur)");
            if (LastEncyclopedia.Count == 0)
            {
                GUI.Label(new Rect(box.x + 10f, box.y + 26f, 360f, 20f), "Henuz dogrulanmis bir karsilasma yok.");
                DrawDeepProgression(box, 0);
                return;
            }
            for (var i = 0; i < LastEncyclopedia.Count; i++)
            {
                var e = LastEncyclopedia[i];
                var y = box.y + 26f + i * 44f;
                GUI.Label(new Rect(box.x + 10f, y, 360f, 20f),
                    $"{e.DisplayName}  -  {e.Category}   [{e.ProgressSteps}/{EncyclopediaEntry.MaxProgressSteps}]");
                var habitat = e.HabitatKnown ? string.Join(", ", System.Linq.Enumerable.Select(e.HabitatBandIds, EncyclopediaPresenter.BandLabel)) : "kayit gerekir";
                GUI.Label(new Rect(box.x + 22f, y + 18f, 350f, 20f),
                    $"siluet {(e.Silhouette ? "acik" : "-")}  |  av verisi {(e.CatchData ? "acik" : "av gerekir")}  |  habitat: {habitat}");
            }
            DrawDeepProgression(box, LastEncyclopedia.Count);
        }

        // P4.4-C: where the deep chain stands (stage and trace count only, no place), read from the host-mirrored state.
        private static void DrawDeepProgression(Rect box, int entryRows)
        {
            var state = BossProgression.State;
            GUI.Label(new Rect(box.x + 10f, box.y + 26f + Mathf.Max(1, entryRows) * 44f, 360f, 20f), DeepProgressionPresenter.Line(state));
        }

        private void DrawIcon(Rect map, MapIcon icon)
        {
            // Map Z grows "up" the screen, so the screen Y is inverted.
            var center = new Vector2(map.x + icon.MapX * map.width, map.y + (1f - icon.MapZ) * map.height);
            Color color;
            string label;
            float size;

            if (icon.IconId == BoatMapPresenter.DockIconId)
            { color = new Color(0.95f, 0.8f, 0.3f); label = "iskele"; size = 10f; }
            else if (icon.IconId == BoatMapPresenter.ReturnMarkerIconId)
            { color = new Color(0.4f, 1f, 0.5f, 0.45f); label = "DON"; size = 18f; }
            else if (icon.IconId == DiveRouteAnchors.AnchorPoint ||
                     icon.IconId == DiveRouteAnchors.ReefAnchorPoint ||
                     icon.IconId == DiveRouteAnchors.DeepAnchorPoint)
            {
                color = new Color(.32f, .83f, .89f);
                label = icon.IconId == DiveRouteAnchors.AnchorPoint ? "sığlık" :
                    icon.IconId == DiveRouteAnchors.ReefAnchorPoint ? "resif" : "derin";
                size = 6f;
            }
            else if (icon.IconId.StartsWith(BoatMapPresenter.PlayerIconPrefix, System.StringComparison.Ordinal))
            {
                if (selfIconId == null || selfIconFor != localId)
                { selfIconFor = localId; selfIconId = BoatMapPresenter.PlayerIconPrefix + localId; }
                var isSelf = icon.IconId == selfIconId;
                color = isSelf ? Color.white : new Color(0.75f, 0.85f, 1f);
                if (isSelf) label = "sen";
                else if (!playerLabels.TryGetValue(icon.IconId, out label))
                    playerLabels[icon.IconId] = label = "P" + icon.IconId.Substring(BoatMapPresenter.PlayerIconPrefix.Length);
                size = 7f;
            }
            else if (icon.IconId.StartsWith(TeamPingIconPrefix, System.StringComparison.Ordinal))
            {
                var kind = icon.IconId.Length > TeamPingIconPrefix.Length
                    ? icon.IconId[TeamPingIconPrefix.Length] - '0' : 0;
                color = kind == (int)CrewPingKind.Danger ? new Color(1f, 0.35f, 0.25f)
                    : kind == (int)CrewPingKind.Return ? new Color(0.45f, 1f, 0.55f)
                    : new Color(1f, 0.9f, 0.3f);
                label = kind == (int)CrewPingKind.Danger ? "TEHLIKE"
                    : kind == (int)CrewPingKind.Return ? "DON" : "PING";
                size = 11f;
            }
            else
            { color = new Color(1f, 0.55f, 0.2f); label = "sandal"; size = 12f; }

            var previous = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), Texture2D.whiteTexture);
            GUI.color = previous;
            GUI.Label(new Rect(center.x + size * 0.5f + 1f, center.y - 9f, 60f, 18f), label);
        }
    }
}
