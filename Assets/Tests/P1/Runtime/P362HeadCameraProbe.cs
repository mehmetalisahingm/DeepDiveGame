using System;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using DeepDive.Session;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;

namespace DeepDive.P1.Lab
{
    // #362 between two real processes, on top of the ordinary -Record run (-p362-head <folder>): the guest owns ONLY the head camera, films
    // with it and fires the harpoon at the filmed fish during the same take. The host watches the guest the way a crew mate sees it.
    // LABELLED fixture: the money for the camera is seeded by the -Record run; the purchase itself is the real one.
    public sealed class P362HeadCameraProbe : MonoBehaviour
    {
        [Serializable]
        public sealed class Report
        {
            public bool worn, lampOffBefore, lampOnWhileFilming, lampOffAfter, harpoonHeldWhileFilming, fishShotWhileFilming, noHandCamera;
            public float headGap = -1f, width = -1f, filmedSeconds;
        }

        private readonly Report report = new Report();
        private SessionNetworkAdapter adapter;
        private bool filmed, shot, farShot;
        private float started, savedAt;
        private static float nextShot;
        private static ulong lastShot;

        private static string Folder
        {
            get
            {
                var args = Environment.GetCommandLineArgs(); var i = Array.IndexOf(args, "-p362-head");
                return i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
            }
        }
        public static bool Active => Folder.Length > 0;

        // Owner side: the real harpoon request (left mouse button), from the third second of the take on, when the crosshair is on the fish.
        public static void HuntWhileFilming(NetworkPlayer local, NetworkObject fish, float seconds)
        {
            if (!Active || seconds < 3f || Time.realtimeSinceStartup < nextShot) return;
            if (lastShot != local.LastActionRequestId.Value)
            {
                lastShot = local.LastActionRequestId.Value;
                Debug.Log($"P362_SHOT request={lastShot} result={local.LastActionResult.Value} at={seconds:F1}s");
            }
            var eye = local.GetComponentInChildren<Camera>(true);
            if (eye == null || !Physics.Raycast(eye.ViewportPointToRay(new Vector3(.5f, .5f)), out var hit, 22f, ~0, QueryTriggerInteraction.Ignore) ||
                hit.collider.GetComponentInParent<NetworkObject>() != fish) return;
            nextShot = Time.realtimeSinceStartup + .8f;
            local.SubmitHarpoonLocal();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!Active) return;
            var go = new GameObject("P362HeadCameraProbe"); DontDestroyOnLoad(go); go.AddComponent<P362HeadCameraProbe>();
        }

        private void LateUpdate()
        {
            if (adapter == null) adapter = FindFirstObjectByType<SessionNetworkAdapter>();
            if (adapter == null || !adapter.IsAuthority || adapter.Session.State.Phase != SessionPhase.Dive) return;
            var guest = FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None).FirstOrDefault(p => p.IsSpawned && p.OwnerClientId != 0);
            var rig = guest != null ? guest.GetComponentInChildren<HeadCameraRig>() : null;   // active objects only
            if (rig == null || !guest.HeadCameraOwned.Value) return;

            var filming = guest.RecordingPresentation.Value && guest.RecordingHeadMounted.Value;
            var lit = rig.RecLamps.Length > 0 && rig.RecLamps.All(l => l.enabled);
            var parts = rig.GetComponentsInChildren<Renderer>(); var bounds = parts[0].bounds;
            foreach (var part in parts) bounds.Encapsulate(part.bounds);
            report.worn = true;
            report.width = Mathf.Max(report.width, bounds.size.x, bounds.size.y, bounds.size.z);
            report.headGap = Mathf.Max(report.headGap, Vector3.Distance(bounds.center, rig.transform.parent.position));
            report.noHandCamera = guest.CurrentCameraTier == CameraTier.None;
            if (filming)
            {
                if (!filmed) { filmed = true; started = Time.realtimeSinceStartup; }
                report.filmedSeconds = Time.realtimeSinceStartup - started;
                if (report.filmedSeconds > .5f)   // presentation follows the replicated state within a frame or two
                {
                    report.lampOnWhileFilming |= lit;
                    report.harpoonHeldWhileFilming |= guest.CurrentHeldEquipment == HeldEquipmentMode.Harpoon;
                }
                report.fishShotWhileFilming |= FindObjectsByType<FishActor>(FindObjectsSortMode.None).Any(f => f.IsSpawned && f.IsDead);
                if (report.filmedSeconds > 1.5f && !shot) { shot = true; Picture(rig, .75f, "crew-near.png"); }
                if (report.filmedSeconds > 2f && !farShot) { farShot = true; Picture(rig, 2.6f, "crew-far.png"); }
            }
            else if (!filmed) report.lampOffBefore |= !lit;
            else report.lampOffAfter |= !lit;

            if (Time.realtimeSinceStartup < savedAt) return;
            savedAt = Time.realtimeSinceStartup + .5f;
            Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, "head-camera.json"), JsonUtility.ToJson(report, true));
        }

        // What a crew mate beside the diver sees, with the scene's own water and light.
        private static void Picture(HeadCameraRig rig, float distance, string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var head = rig.transform.position + rig.transform.up * .12f;
            var camera = new GameObject("P362Crew").AddComponent<Camera>(); camera.enabled = false; camera.nearClipPlane = .05f; camera.fieldOfView = 45f;
            camera.transform.position = head + (rig.transform.forward * .8f + rig.transform.right * .7f + rig.transform.up * .25f).normalized * distance;
            camera.transform.LookAt(head);
            var target = new RenderTexture(1280, 720, 24); camera.targetTexture = target; camera.Render();
            RenderTexture.active = target; var picture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            picture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); picture.Apply(); RenderTexture.active = null;
            Directory.CreateDirectory(Folder); File.WriteAllBytes(Path.Combine(Folder, name), picture.EncodeToPNG());
            camera.targetTexture = null; Destroy(camera.gameObject); Destroy(picture); Destroy(target);
        }
    }
}
