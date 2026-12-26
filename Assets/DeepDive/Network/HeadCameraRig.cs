using UnityEngine;

namespace DeepDive.Network
{
    // #362: the authored head camera (Resources/HeadCamera). Modelled in metres around the diver's head bone, which itself is scaled
    // by its FBX source (x100), so the wearer has to cancel that scale. Cosmetic: no collider, no ownership or recording decision.
    [DisallowMultipleComponent]
    public sealed class HeadCameraRig : MonoBehaviour
    {
        public const string Resource = "HeadCamera/HeadCamera";
        [Tooltip("Lit only while this camera records: one on the housing, one on each side of the strap for the crew beside and above.")]
        public Renderer[] RecLamps = new Renderer[0];

        public static HeadCameraRig Wear(Transform head)
        {
            var prefab = Resources.Load<HeadCameraRig>(Resource);
            if (prefab == null || head == null) return null;
            var rig = Instantiate(prefab, head, false);
            rig.name = "HeadCameraAttachment";
            var scale = head.lossyScale;
            rig.transform.localScale = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            rig.ShowRecording(false);
            return rig;
        }

        public void ShowRecording(bool recording)
        {
            foreach (var lamp in RecLamps)
                if (lamp != null && lamp.enabled != recording) lamp.enabled = recording;
        }
    }
}
