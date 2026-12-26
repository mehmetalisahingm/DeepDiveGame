using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using DeepDive.Network;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace DeepDive.EditorTools
{
    // #362: the head camera, built from code like the other local kits (no downloaded model or texture): a waterproof housing on the
    // forehead, an elastic strap around the coastal diver's hair and a small battery at the back. Metres, origin = the head bone.
    // It reuses the hand camera's materials so both read as one product line. Output: Assets/DeepDive/Art/Resources/HeadCamera/.
    public static class P362HeadCameraBuilder
    {
        public const string Root = "Assets/DeepDive/Art/Resources/HeadCamera";
        private const string Shared = "Assets/DeepDive/Player/Character/CoastalMaterials/";
        // The strap's ellipse, measured on CoastalDiver's head and hair in the rest pose.
        private const float StrapY = .16f, StrapZ = .001f, StrapX = .117f, StrapDepth = .137f;

        [MenuItem("DeepDive/P4.11/Generate the head camera")]
        public static void Generate()
        {
            Folder(Root); Folder(Root + "/Meshes");
            Material dark = Load("Hair"), orange = Load("Tank"), glass = Load("Screen"), rim = Load("Eye"), lamp = Lamp();
            var root = new GameObject("HeadCamera"); var rig = root.AddComponent<HeadCameraRig>();

            var strap = new Build();
            strap.Band(StrapY, .013f, 0f, .004f, 40, dark);
            strap.Band(StrapY, .003f, .004f, .0012f, 40, orange);            // the coloured line along the elastic
            foreach (var side in new[] { -1f, 1f }) strap.Box(OnStrap(side * 78f, .006f), side * 78f, new Vector3(.03f, .034f, .008f), .004f, orange);   // buckles
            strap.Box(OnStrap(180f, .011f), 180f, new Vector3(.07f, .04f, .018f), .006f, dark);        // battery, flat enough for the tank behind
            strap.Part(root.transform, "Strap");

            const float faceZ = StrapZ + StrapDepth;                       // forehead side of the housing
            var body = new Build();
            body.Box(new Vector3(0, StrapY + .006f, faceZ + .010f), 0f, new Vector3(.060f, .034f, .014f), .004f, orange);     // mounting plate
            body.Box(new Vector3(0, StrapY + .018f, faceZ + .038f), 0f, new Vector3(.086f, .056f, .046f), .009f, dark);       // housing
            body.Box(new Vector3(0, StrapY + .048f, faceZ + .038f), 0f, new Vector3(.030f, .007f, .020f), .002f, orange);     // shutter bar
            var lens = new Vector3(-.014f, StrapY + .018f, faceZ + .060f);
            body.Tube(lens, new[] { 0f, .012f, .012f }, new[] { .0225f, .0225f, .0165f }, 24, rim);
            body.Tube(lens, new[] { .004f, .009f }, new[] { .0165f, .0165f }, 24, glass);
            body.Part(root.transform, "Housing");

            var front = new Build(); front.Ball(new Vector3(.027f, StrapY + .030f, faceZ + .061f), .007f, lamp);
            // On the buckles, not at the back: a swimming diver's tank covers the back of the head.
            var sides = new Build(); foreach (var side in new[] { -78f, 78f }) sides.Ball(OnStrap(side, .013f), .009f, lamp);
            rig.RecLamps = new[] { front.Part(root.transform, "RecFront"), sides.Part(root.transform, "RecSides") };

            var filters = root.GetComponentsInChildren<MeshFilter>();
            var summary = $"P362_HEAD_CAMERA_DONE tris={filters.Sum(f => f.sharedMesh.triangles.Length / 3)} renderers={filters.Length} draws={filters.Sum(f => f.sharedMesh.subMeshCount)}";
            PrefabUtility.SaveAsPrefabAsset(root, Root + "/HeadCamera.prefab"); Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
            Debug.Log(summary);
        }

        // -executeMethod DeepDive.EditorTools.P362HeadCameraBuilder.Batch   (needs a graphics device)
        public static void Batch() { Generate(); Preview("Logs/p362-preview.png"); }

        // Degrees from straight ahead, clockwise seen from above.
        private static Vector3 OnStrap(float degrees, float off)
        {
            var a = degrees * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(a) * (StrapX + off), StrapY, StrapZ + Mathf.Cos(a) * (StrapDepth + off));
        }

        private sealed class Build
        {
            private readonly List<Vector3> v = new List<Vector3>();
            private readonly List<Material> materials = new List<Material>();
            private readonly List<List<int>> triangles = new List<List<int>>();

            // Every face keeps its own vertices, so edges stay crisp like the diver's own flat-shaded mesh.
            private void Tri(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 away)
            {
                var n = Vector3.Cross(b - a, c - a); if (n.sqrMagnitude < 1e-18f) return;
                if (Vector3.Dot(n, away) < 0f) (b, c) = (c, b);
                var i = materials.IndexOf(m); if (i < 0) { i = materials.Count; materials.Add(m); triangles.Add(new List<int>()); }
                var k = v.Count; v.Add(a); v.Add(b); v.Add(c); triangles[i].AddRange(new[] { k, k + 1, k + 2 });
            }
            private void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 away) { Tri(m, a, b, c, away); Tri(m, a, c, d, away); }

            public void Band(float y, float halfHeight, float off, float thickness, int steps, Material m)
            {
                for (var s = 0; s < steps; s++)
                {
                    float d0 = 360f * s / steps, d1 = 360f * (s + 1) / steps; Vector3 up = Vector3.up * halfHeight;
                    Vector3 i0 = OnStrap(d0, off), i1 = OnStrap(d1, off), o0 = OnStrap(d0, off + thickness), o1 = OnStrap(d1, off + thickness), away = o0 - i0;
                    Quad(m, o0 - up, o1 - up, o1 + up, o0 + up, away); Quad(m, i0 - up, i1 - up, i1 + up, i0 + up, -away);
                    Quad(m, i0 + up, i1 + up, o1 + up, o0 + up, Vector3.up); Quad(m, i0 - up, i1 - up, o1 - up, o0 - up, Vector3.down);
                }
            }

            // A box with chamfered edges, turned around the vertical axis: the hull of its 24 inset corners.
            public void Box(Vector3 at, float yaw, Vector3 size, float bevel, Material m)
            {
                var turn = Quaternion.Euler(0, yaw, 0); var h = size * .5f; var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
                // Corner (sx,sy,sz) pushed fully out along one axis and pulled in by the bevel along the other two.
                Vector3 C(int axis, Vector3 s) { var p = Vector3.Scale(s, h - Vector3.one * bevel); p[axis] = s[axis] * h[axis]; return at + turn * p; }
                Vector3 S(int a, float sa, int b, float sb, int c, float sc) { var s = Vector3.zero; s[a] = sa; s[b] = sb; s[c] = sc; return s; }
                foreach (var one in new[] { -1f, 1f })
                    for (var a = 0; a < 3; a++)
                    {
                        int b = (a + 1) % 3, c = (a + 2) % 3;
                        Quad(m, C(a, S(a, one, b, -1, c, -1)), C(a, S(a, one, b, 1, c, -1)), C(a, S(a, one, b, 1, c, 1)), C(a, S(a, one, b, -1, c, 1)), turn * axes[a] * one);
                        foreach (var two in new[] { -1f, 1f })
                            Quad(m, C(a, S(a, one, b, two, c, -1)), C(a, S(a, one, b, two, c, 1)), C(b, S(a, one, b, two, c, 1)), C(b, S(a, one, b, two, c, -1)), turn * (axes[a] * one + axes[b] * two));
                    }
                for (var k = 0; k < 8; k++)
                {
                    var s = new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1);
                    Tri(m, C(0, s), C(1, s), C(2, s), turn * s);
                }
            }

            // Rings along +Z, the last one closed: a lens barrel or its glass.
            public void Tube(Vector3 at, float[] z, float[] radius, int sides, Material m)
            {
                Vector3 P(int ring, int s) { var a = 2f * Mathf.PI * s / sides; return at + new Vector3(Mathf.Cos(a) * radius[ring], Mathf.Sin(a) * radius[ring], z[ring]); }
                for (var s = 0; s < sides; s++)
                {
                    for (var r = 0; r + 1 < z.Length; r++)
                    {
                        var flat = Mathf.Approximately(z[r], z[r + 1]);
                        Quad(m, P(r, s), P(r, s + 1), P(r + 1, s + 1), P(r + 1, s), flat ? Vector3.forward : P(r, s) - (at + Vector3.forward * z[r]));
                    }
                    if (z.Length == 2) Tri(m, at + Vector3.forward * z[1], P(1, s), P(1, s + 1), Vector3.forward);
                }
            }

            public void Ball(Vector3 at, float radius, Material m)
            {
                Vector3 P(int i, int j) { var a = Mathf.PI * i / 6f; var b = 2f * Mathf.PI * j / 10f; return at + radius * new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b)); }
                for (var i = 0; i < 6; i++) for (var j = 0; j < 10; j++) Quad(m, P(i, j), P(i, j + 1), P(i + 1, j + 1), P(i + 1, j), (P(i, j) + P(i + 1, j + 1)) * .5f - at);
            }

            public Renderer Part(Transform parent, string name)
            {
                var mesh = new Mesh { name = "HC_" + name }; mesh.SetVertices(v); mesh.subMeshCount = triangles.Count;
                for (var i = 0; i < triangles.Count; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var path = Root + "/Meshes/HC_" + name + ".asset"; var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
                else { EditorUtility.CopySerialized(mesh, saved); EditorUtility.SetDirty(saved); Object.DestroyImmediate(mesh); }
                var part = new GameObject(name); part.transform.SetParent(parent, false); part.AddComponent<MeshFilter>().sharedMesh = saved;
                var r = part.AddComponent<MeshRenderer>(); r.sharedMaterials = materials.ToArray(); r.shadowCastingMode = ShadowCastingMode.Off;
                return r;
            }
        }

        private static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>(Shared + name + ".mat") ?? throw new FileNotFoundException(Shared + name);
        private static Material Lamp()
        {
            var path = Root + "/HC_RecLamp.mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            var red = new Color(1f, .05f, .02f); m.SetColor("_BaseColor", red); m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", red * 1.4f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive; EditorUtility.SetDirty(m); return m;
        }
        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent); AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // Review sheet on the real diver: front, side, back on land; swimming from the side and from behind; ten metres away.
        private static void Preview(string output)
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.DefaultGameObjects);
            ShaderUtil.allowAsyncCompilation = false;   // no placeholder colours in the sheet
            const int w = 640, h = 520;
            var catalog = Resources.Load<DiverPresentationCatalog>(DiverPresentationCatalog.ResourceName);
            var sheet = new Texture2D(w * 3, h * 2, TextureFormat.RGB24, false); var rt = new RenderTexture(w, h, 24); rt.Create();
            var shots = new[] { (false, new Vector3(.45f, .2f, .85f)), (false, new Vector3(1f, .1f, .1f)), (false, new Vector3(-.35f, .3f, -.9f)),
                (true, new Vector3(1.4f, .5f, .4f)), (true, new Vector3(-.7f, 1f, -1.2f)), (false, new Vector3(4f, 1f, 9f)) };
            for (var i = 0; i < shots.Length; i++)
            {
                var (swim, from) = shots[i]; var diver = Object.Instantiate(catalog.ThirdPersonRigPrefab);
                var state = new PlayerPresentationState(swim ? LocomotionMode.Underwater : LocomotionMode.Land, HeldEquipmentMode.Harpoon, false);
                var animator = diver.GetComponentInChildren<Animator>(); animator.Rebind(); animator.Update(.2f);
                var pose = diver.GetComponent<CoastalDiverPose>(); pose.SendMessage("Awake"); pose.Present(state, .8f); pose.SendMessage("LateUpdate");
                var head = diver.GetComponentsInChildren<Transform>().First(t => t.name == "Head"); HeadCameraRig.Wear(head).ShowRecording(true);
                var look = head.position + Vector3.up * .1f; var cam = new GameObject("cam").AddComponent<Camera>();
                cam.transform.position = look + from; cam.transform.LookAt(look); cam.fieldOfView = 40; cam.nearClipPlane = .03f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(.35f, .55f, .6f);
                for (var pass = 0; pass < (i == 0 ? 3 : 1); pass++) RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = rt });
                RenderTexture.active = rt;
                sheet.ReadPixels(new Rect(0, 0, w, h), i % 3 * w, (1 - i / 3) * h); RenderTexture.active = null;
                Object.DestroyImmediate(cam.gameObject); Object.DestroyImmediate(diver);
            }
            // The sample beside the till, from where a customer stands.
            var shop = new GameObject("shop").AddComponent<ServicePointAnchor>(); shop.Configure(TownServiceCatalog.EquipmentShopId, ServicePointType.EquipmentShop, "equipment-shop", 2.5f, "equipment");
            var store = Object.Instantiate(Resources.Load<GameObject>("CityKit/EquipmentStore"), shop.transform).GetComponent<EquipmentStoreLayout>(); EquipmentStoreShopBinding.Bind(shop, store);
            var eye = new GameObject("eye").AddComponent<Camera>(); eye.transform.position = store.CustomerPoint.position + new Vector3(-.2f, 1.6f, -.3f); eye.transform.LookAt(store.Register.position + new Vector3(-.4f, .1f, 0f)); eye.fieldOfView = 55; eye.nearClipPlane = .05f;
            var large = new RenderTexture(1280, 720, 24); large.Create(); for (var pass = 0; pass < 3; pass++) RenderPipeline.SubmitRenderRequest(eye, new RenderPipeline.StandardRequest { destination = large });
            RenderTexture.active = large; var counter = new Texture2D(1280, 720, TextureFormat.RGB24, false); counter.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); counter.Apply(); RenderTexture.active = null;
            File.WriteAllBytes(output.Replace(".png", "-store.png"), counter.EncodeToPNG());
            sheet.Apply(); File.WriteAllBytes(output, sheet.EncodeToPNG()); Debug.Log("P362_PREVIEW_DONE");
        }
    }
}
