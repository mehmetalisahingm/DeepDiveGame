using DeepDive.Network;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.Composition
{
    // The shared house has a single four-player entrance at the existing door anchor.
    // Opening uses already spawned player positions, with room for predicted movement
    // on the owning peer. There is no lock, save state or separate network message.
    [DisallowMultipleComponent]
    public sealed class HomeEntrance : MonoBehaviour
    {
        public const float HalfOpening = 2.30f;
        public const float HalfFacade = 6.12f;
        public const float OpeningHeight = 2.45f;
        public const float FacadeHeight = 2.98f;
        public const float Thickness = .24f;
        public const string Name = "HomeEntrance";

        private const float HoldSeconds = 1.4f;
        private const float OpenSeconds = .42f;
        private const float CloseSeconds = .65f;
        private Transform leftHinge, rightHinge;
        private BoxCollider closedPassage;
        private float hold;

        public float OpenAmount { get; private set; }
        public bool PassageOpen => closedPassage != null && !closedPassage.enabled;
        public static Vector3 InsideLanding => ContinuousTownLayout.HomeRig.Door + Vector3.back * 1.02f;
        public static Vector3 OutsideLanding => ContinuousTownLayout.HomeRig.Door + Vector3.forward * 1.02f;

        public static HomeEntrance Install(Transform rig, Transform dressing, Vector3 doorPosition)
        {
            var facade = dressing.Find("Exterior/FrontFacade");
            var left = facade != null ? facade.Find("LeftHinge") : null;
            var right = facade != null ? facade.Find("RightHinge") : null;
            if (left == null || right == null) return null;

            var root = new GameObject(Name);
            root.transform.SetParent(rig, false);
            root.transform.position = doorPosition;
            var entrance = root.AddComponent<HomeEntrance>();
            entrance.leftHinge = left;
            entrance.rightHinge = right;
            var wingWidth = HalfFacade - HalfOpening;
            foreach (var side in new[] { -1f, 1f })
                Solid(root.transform, side < 0 ? "WestFacade" : "EastFacade",
                    new Vector3(side * (HalfOpening + wingWidth * .5f), FacadeHeight * .5f, 0f),
                    new Vector3(wingWidth, FacadeHeight, Thickness));
            Solid(root.transform, "Lintel",
                new Vector3(0f, (OpeningHeight + FacadeHeight) * .5f, 0f),
                new Vector3(HalfOpening * 2f, FacadeHeight - OpeningHeight, Thickness));
            entrance.closedPassage = Solid(root.transform, "ClosedDoor",
                new Vector3(0f, OpeningHeight * .5f, .02f),
                new Vector3(HalfOpening * 2f, OpeningHeight, .08f));
            // Edit-mode geometry audits traverse the opening as a player would.
            // Play mode begins with the moving entrance closed.
            entrance.closedPassage.enabled = Application.isPlaying;
            return entrance;
        }

        public static bool IsInApproach(Vector3 offset) =>
            Mathf.Abs(offset.x) <= HalfOpening + .82f &&
            Mathf.Abs(offset.z) <= 3.35f &&
            offset.y >= -.6f && offset.y <= 2.45f;

        private void Update()
        {
            var occupancy = false;
            var manager = NetworkManager.Singleton;
            if (manager != null && manager.IsListening && manager.SpawnManager != null)
                foreach (var actor in manager.SpawnManager.SpawnedObjectsList)
                {
                    if (!IsInApproach(actor.transform.position - transform.position) ||
                        !actor.TryGetComponent<NetworkPlayer>(out _)) continue;
                    occupancy = true;
                    break;
                }
            Advance(occupancy, Time.unscaledDeltaTime);
        }

        public void Advance(bool occupied, float deltaTime)
        {
            if (closedPassage == null) return;
            hold = occupied ? HoldSeconds : Mathf.Max(0f, hold - deltaTime);
            var opening = hold > 0f;
            OpenAmount = Mathf.MoveTowards(OpenAmount, opening ? 1f : 0f, deltaTime / (opening ? OpenSeconds : CloseSeconds));
            var swing = Mathf.SmoothStep(0f, 99f, OpenAmount);
            leftHinge.localRotation = Quaternion.Euler(0f, -swing, 0f);
            rightHinge.localRotation = Quaternion.Euler(0f, swing, 0f);
            // The slab blocks a fully closed door. On approach the slab is
            // removed before a diver can touch it, and stays off until closed.
            var blocked = !opening && OpenAmount <= 0f;
            if (closedPassage.enabled != blocked) closedPassage.enabled = blocked;
        }

        private static BoxCollider Solid(Transform parent, string name, Vector3 position, Vector3 size)
        {
            var piece = new GameObject(name);
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = position;
            var collider = piece.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }
    }
}
