using UnityEngine;

namespace DeepDive.Composition
{
    // #357: the named points of an enterable service building (the fish shop, Resources/CityKit/FishShop). Data only: no behaviour, no network
    // object, no service. The building is placed as a child of the EXISTING ServicePointAnchor, so the service id, the host's sale rules and the
    // interaction seam stay exactly as they were; this only tells the walkers, the tests and the storefront builder where the door and the counter are.
    public sealed class ServiceBuildingLayout : MonoBehaviour
    {
        [Tooltip("Ground centre of the door opening, on the street side of the wall. Walk in along +Z.")]
        public Transform Entrance;
        [Tooltip("Floor line of the doorway. The floor is flush with the street: no step.")]
        public Transform Threshold;
        [Tooltip("Where a customer stands to hand over the catch (in front of the counter, facing the clerk).")]
        public Transform CustomerPoint;
        [Tooltip("Where the clerk stands behind the counter (the service anchor sits here).")]
        public Transform ShopkeeperPoint;
        [Tooltip("Outside the door, where a leaving player ends up.")]
        public Transform ExitPoint;
        [Tooltip("Free floor where up to four players wait their turn without blocking the counter or the door.")]
        public Transform[] Waiting = new Transform[0];
        public float OpeningWidth;
        public float OpeningHeight;
    }
}
