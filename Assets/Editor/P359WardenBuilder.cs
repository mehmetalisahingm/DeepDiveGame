using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DeepDive.Composition;
using DeepDive.Core.Contracts;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DeepDive.EditorTools
{
    // #359: the Warden of the Wreck, built from code like the reef kit (fixed seeds, no downloaded model or texture). An upright armoured
    // crustacean wearing the broken stern of a boat, with a great claw on one side, an anchor on the other and the boat's lantern
    // hanging in front of its face. It fills the harpoon capsule (1.7 x 4.8 m) and stands on six legs. Flat-shaded, collider-free.
    // Output: Assets/DeepDive/Art/Resources/WardenKit/.
    public static class P359WardenBuilder
    {
        public const string Root = "Assets/DeepDive/Art/Resources/WardenKit";
        private static Material carapace, pale, spike, wood, rust, eye, lantern, core;

        [MenuItem("DeepDive/P4.11/Generate the Warden of the Wreck")]
        public static void Generate()
        {
            Folder(Root); Folder(Root + "/Meshes"); Folder(Root + "/Materials");
            carapace = Mat("WK_Carapace", new Color(.17f, .27f, .31f), .32f); pale = Mat("WK_Barnacle", new Color(.66f, .64f, .52f), .08f);
            wood = Mat("WK_WreckWood", new Color(.33f, .23f, .15f), .06f); rust = Mat("WK_Rust", new Color(.46f, .24f, .14f), .18f);
            spike = Glowing("WK_Spike", new Color(.66f, .64f, .52f)); spike.SetColor("_EmissionColor", Color.black); eye = Glowing("WK_Eye", new Color(.1f, .3f, .26f)); lantern = Glowing("WK_Lantern", new Color(.5f, .3f, .1f)); core = Glowing("WK_Core", new Color(.42f, .1f, .06f));

            var root = new GameObject("wreck-warden"); var rig = root.AddComponent<WardenRig>();
            rig.BodyRest = new Vector3(0f, -1.1f, 0f);
            rig.Body = Joint(root.transform, "Body", rig.BodyRest);
            Part(rig.Body, "Torso", Torso()); Part(rig.Body, "Hull", Hull());
            rig.CoreGlow = Part(rig.Body, "Core", Core()); Part(rig.Body, "Ribs", Ribs());
            rig.PlateLeft = Joint(rig.Body, "PlateLeft", new Vector3(-.56f, .62f, .6f)); Part(rig.PlateLeft, "PlateLeftMesh", Plate(1f));
            rig.PlateRight = Joint(rig.Body, "PlateRight", new Vector3(.56f, .62f, .6f)); Part(rig.PlateRight, "PlateRightMesh", Plate(-1f));

            rig.Head = Joint(rig.Body, "Head", new Vector3(0f, 1.42f, .5f)); Part(rig.Head, "HeadMesh", Head());
            rig.Eyes = new[] { new Vector3(-.2f, .16f, .4f), new Vector3(.2f, .16f, .4f), new Vector3(-.33f, .05f, .2f), new Vector3(.33f, .05f, .2f) }
                .Select((at, i) => { var j = Joint(rig.Head, "Eye" + i, at); return Part(j, "EyeMesh" + (i / 2), Ball(i < 2 ? .1f : .065f, eye)); }).ToArray();

            rig.ClawUpper = Joint(rig.Body, "ClawUpper", new Vector3(.8f, .95f, .25f)); var claw = new List<Renderer>(); var anchor = new List<Renderer>();
            claw.Add(Part(rig.ClawUpper, "ClawUpperMesh", Limb(1.05f, .27f, .24f, 61)));
            rig.ClawFore = Joint(rig.ClawUpper, "ClawFore", new Vector3(0f, 0f, 1.05f)); claw.Add(Part(rig.ClawFore, "ClawForeMesh", ClawFore()));
            rig.ClawJaw = Joint(rig.ClawFore, "ClawJaw", new Vector3(-.2f, 0f, .95f)); claw.Add(Part(rig.ClawJaw, "ClawJawMesh", Pincer(-1f, .95f, 71)));
            rig.AnchorUpper = Joint(rig.Body, "AnchorUpper", new Vector3(-.8f, .95f, .25f)); anchor.Add(Part(rig.AnchorUpper, "AnchorUpperMesh", Limb(1f, .2f, .16f, 62)));
            rig.AnchorFore = Joint(rig.AnchorUpper, "AnchorFore", new Vector3(0f, 0f, 1f)); anchor.Add(Part(rig.AnchorFore, "AnchorForeMesh", AnchorFore()));
            rig.ClawSpikes = claw.ToArray(); rig.AnchorSpikes = anchor.ToArray();

            rig.Mast = Joint(rig.Body, "Mast", new Vector3(0f, 2.2f, -.3f)); Part(rig.Mast, "MastMesh", Mast());
            rig.LanternPivot = Joint(rig.Mast, "Lantern", new Vector3(.1f, .95f, 1.62f)); Part(rig.LanternPivot, "LanternFrame", LanternFrame());
            rig.LanternGlow = Part(rig.LanternPivot, "LanternGlow", LanternGlass());
            var light = Joint(rig.LanternPivot, "LanternLight", new Vector3(0f, -.42f, 0f)).gameObject.AddComponent<Light>();
            light.type = LightType.Point; light.range = 6.5f; light.color = WardenRig.LanternColor; light.shadows = LightShadows.None; light.intensity = 1f;
            rig.LanternLight = light;

            // 0/1 front, 2/3 middle, 4/5 rear; even = left.
            var hips = new List<Transform>(); var uppers = new List<Transform>(); var lowers = new List<Transform>(); var feet = new List<Vector3>();
            var upperMesh = LegUpper(); var lowerMesh = LegLower();
            for (var i = 0; i < WardenRig.Legs; i++)
            {
                var side = i % 2 == 0 ? -1f : 1f; var row = i / 2;
                hips.Add(Joint(rig.Body, "Hip" + i, new Vector3(side * .68f, -.2f, .5f - .5f * row)));
                var upper = Joint(root.transform, "LegUpper" + i, Vector3.zero); Part(upper, "LegUpperMesh", upperMesh); uppers.Add(upper);
                var lower = Joint(root.transform, "LegLower" + i, Vector3.zero); Part(lower, "LegLowerMesh", lowerMesh); lowers.Add(lower);
                feet.Add(new Vector3(side * new[] { 1.75f, 2.35f, 1.8f }[row], -WardenRig.RootLift, new[] { 1.25f, -.15f, -1.55f }[row]));
            }
            rig.Hips = hips.ToArray(); rig.Uppers = uppers.ToArray(); rig.Lowers = lowers.ToArray(); rig.FootRest = feet.ToArray();

            rig.Apply(WardenPose.Evaluate(WardenCue.Patrol, 0f, 0f));
            for (var i = 0; i < WardenRig.Legs; i++) rig.PlaceLeg(i, rig.FootRest[i]);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(null);
            var filters = root.GetComponentsInChildren<MeshFilter>();
            Debug.Log($"P359_WARDEN_DONE tris={filters.Sum(f => Enumerable.Range(0, f.sharedMesh.subMeshCount).Sum(s => (int)f.sharedMesh.GetIndexCount(s) / 3))} renderers={filters.Length} draws={filters.Sum(f => f.sharedMesh.subMeshCount)}");
            PrefabUtility.SaveAsPrefabAsset(root, Root + "/wreck-warden.prefab"); Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
        }

        // --- parts (metres; limbs run along +Z from their joint) -----------------------------------------------

        private static MB Torso()
        {
            var m = new MB();
            m.Loft(new[] { V(0, -.62f, -.1f), V(0, -.42f, -.05f), V(0, -.05f, 0), V(0, .3f, .02f) }, new[] { R(.35f, .4f), R(.95f, .85f), R(1.02f, .9f), R(.8f, .62f) }, Vector3.forward, 12, carapace, 11, .05f);
            m.Loft(new[] { V(0, .2f, .05f), V(0, .6f, .08f), V(0, 1.05f, .16f), V(0, 1.4f, .3f) }, new[] { R(.78f, .56f), R(.72f, .54f), R(.6f, .46f), R(.3f, .28f) }, Vector3.forward, 10, carapace, 12, .04f);
            for (var side = -1; side <= 1; side += 2)   // shoulder guards
                m.Loft(new[] { V(side * .5f, 1.1f, .2f), V(side * .8f, 1.12f, .22f), V(side * 1.08f, .98f, .25f) }, new[] { R(.3f, .3f), R(.4f, .36f), R(.12f, .12f) }, Vector3.up, 8, carapace, 13 + side, .06f);
            for (var i = 0; i < 9; i++)   // barnacles along the lower rim
            {
                var a = Mathf.Lerp(-2.3f, 2.3f, i / 8f); var d = V(Mathf.Sin(a), .1f, Mathf.Cos(a));
                m.Cone(V(d.x * .98f, -.2f + .1f * (i % 3), d.z * .86f), d, .09f + .02f * (i % 2), .13f, 5, pale);
            }
            return m;
        }

        // The boat's stern stood on end: planks run up the creature's back and close over it in a point; some are broken off.
        private const float HullHeight = 3.25f;
        private static MB Hull()
        {
            var m = new MB(); var rng = new System.Random(3590); const int strakes = 15, steps = 7;
            for (var j = 0; j < strakes; j++)
            {
                var mid = Mathf.Lerp(-108f, 108f, j / (strakes - 1f)); var top = j == 7 ? 1f : .5f + .5f * (float)rng.NextDouble();
                if (j == 3 || j == 12) top = .36f;   // the two holes the ribs show through
                for (var s = 0; s < steps; s++)
                {
                    float h0 = top * s / steps, h1 = top * (s + 1f) / steps, half = 6.6f;
                    Vector3 o0 = OnHull(mid - half, h0, .05f), o1 = OnHull(mid + half, h0, .05f), o2 = OnHull(mid + half, h1, .05f), o3 = OnHull(mid - half, h1, .05f);
                    Vector3 i0 = OnHull(mid - half, h0, -.03f), i1 = OnHull(mid + half, h0, -.03f), i2 = OnHull(mid + half, h1, -.03f), i3 = OnHull(mid - half, h1, -.03f);
                    var outward = OnHull(mid, h0, 1f) - OnHull(mid, h0, 0f);
                    m.Quad(wood, o0, o1, o2, o3, outward); m.Quad(wood, i0, i1, i2, i3, -outward);
                    m.Quad(wood, o0, o3, i3, i0, o0 - o1); m.Quad(wood, o1, o2, i2, i1, o1 - o0);
                    if (s == steps - 1) m.Quad(wood, o3, o2, i2, i3, Vector3.up);
                }
            }
            foreach (var h in new[] { .1f, .34f, .57f, .76f })
            {
                var path = Enumerable.Range(0, 11).Select(k => OnHull(Mathf.Lerp(-112f, 112f, k / 10f), h, -.09f)).ToArray();
                m.Loft(path, path.Select(_ => R(.06f, .06f)).ToArray(), Vector3.up, 5, wood, 21, 0f);
            }
            var keel = Enumerable.Range(0, 9).Select(k => OnHull(0f, k / 8f, .1f)).Append(V(0f, HullHeight + .22f, -.12f)).ToArray();
            m.Loft(keel, keel.Select((_, k) => R(.1f, .13f * (1f - .06f * k))).ToArray(), Vector3.right, 6, wood, 22, .02f);
            foreach (var (a, h) in new[] { (-70f, .3f), (-40f, .55f), (35f, .25f), (62f, .48f), (85f, .2f), (-95f, .18f) })
                m.Cone(OnHull(a, h, .03f), OnHull(a, h, 1f) - OnHull(a, h, 0f), .12f, .16f, 6, pale);
            return m;
        }

        private static Vector3 OnHull(float degrees, float height01, float off)
        {
            var a = degrees * Mathf.Deg2Rad; var w = Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(height01 * .985f, 2.2f)), .62f);
            return new Vector3((1.04f * w + off) * Mathf.Sin(a), -.15f + height01 * HullHeight, -.12f - (.92f * w + off) * Mathf.Cos(a));
        }

        private static MB Core() { var m = new MB(); m.Loft(new[] { V(0, .3f, .56f), V(0, .42f, .58f), V(0, .64f, .6f), V(0, .84f, .58f), V(0, .96f, .54f) }, new[] { R(.05f, .05f), R(.2f, .2f), R(.27f, .27f), R(.19f, .2f), R(.04f, .04f) }, Vector3.forward, 9, core, 34, .09f); return m; }

        // Three ribs over the core: without them the open chest is one flat bright disc.
        private static MB Ribs()
        {
            var m = new MB();
            for (var i = 0; i < 3; i++)
            {
                var y = .44f + .19f * i;
                m.Loft(new[] { V(-.42f, y + .06f, .5f), V(-.24f, y, .84f), V(0, y - .03f, .93f), V(.24f, y, .84f), V(.42f, y + .06f, .5f) }, new[] { R(.05f, .05f), R(.04f, .045f), R(.03f, .035f), R(.04f, .045f), R(.05f, .05f) }, Vector3.up, 5, carapace, 35, 0f);
            }
            return m;
        }

        // Half of the breastplate, from its hinge at the side to the middle; `inward` is the way to the middle.
        private static MB Plate(float inward)
        {
            var m = new MB(); const int cols = 4, rows = 4;
            Vector3 P(int c, int r, float off)
            {
                float u = c / (float)cols, v = r / (float)rows * 2f - 1f;
                return new Vector3(inward * u * .58f, v * .44f * (1f - .25f * u * Mathf.Abs(v)), Mathf.Sin(u * 1.5f) * .36f + off * (1f - .3f * v * v));
            }
            for (var c = 0; c < cols; c++)
                for (var r = 0; r < rows; r++)
                {
                    m.Quad(c == cols - 1 ? pale : carapace, P(c, r, .05f), P(c + 1, r, .05f), P(c + 1, r + 1, .05f), P(c, r + 1, .05f), Vector3.forward);
                    m.Quad(carapace, P(c, r, 0f), P(c + 1, r, 0f), P(c + 1, r + 1, 0f), P(c, r + 1, 0f), Vector3.back);
                }
            return m;
        }

        private static MB Head()
        {
            var m = new MB();
            m.Loft(new[] { V(0, -.05f, -.32f), V(0, .04f, -.1f), V(0, .04f, .22f), V(0, -.04f, .5f), V(0, -.12f, .66f) }, new[] { R(.2f, .2f), R(.4f, .3f), R(.38f, .26f), R(.24f, .17f), R(.08f, .06f) }, Vector3.up, 9, carapace, 31, .05f);
            for (var side = -1; side <= 1; side += 2)
            {
                m.Loft(new[] { V(side * .2f, -.14f, .42f), V(side * .27f, -.26f, .62f), V(side * .1f, -.34f, .8f) }, new[] { R(.08f, .08f), R(.07f, .07f), R(.01f, .01f) }, Vector3.up, 5, pale, 32, 0f);
                m.Loft(new[] { V(side * .24f, .24f, .1f), V(side * .5f, .62f, -.1f), V(side * .86f, .82f, -.6f), V(side * 1.12f, .74f, -1.2f) }, new[] { R(.05f, .05f), R(.036f, .036f), R(.024f, .024f), R(.005f, .005f) }, Vector3.up, 4, pale, 33, 0f);
                m.Cone(V(side * .16f, .26f, .05f), V(side * .25f, 1f, -.35f), .09f, .3f, 5, carapace);
            }
            m.Cone(V(0, .3f, -.05f), V(0, 1f, -.5f), .1f, .36f, 5, pale);
            return m;
        }

        private static MB Limb(float length, float r0, float r1, int seed)
        {
            var m = new MB();
            m.Loft(new[] { V(0, 0, -.1f), V(0, 0, length * .15f), V(0, .03f, length * .55f), V(0, 0, length * .9f), V(0, 0, length + .06f) }, new[] { R(r0 * .6f, r0 * .6f), R(r0, r0 * 1.05f), R(r0 * .86f, r0 * .95f), R(r1, r1), R(r1 * .7f, r1 * .7f) }, Vector3.up, 8, carapace, seed, .07f);
            for (var i = 0; i < 3; i++) m.Cone(V(0, r0 * .8f, length * (.25f + .24f * i)), V(0, 1f, -.3f), r0 * .3f, r0 * .75f, 5, spike);
            return m;
        }

        private static MB ClawFore()
        {
            var m = Limb(.7f, .26f, .3f, 63);
            m.Loft(new[] { V(0, 0, .55f), V(0, .02f, .85f), V(.06f, .02f, 1.15f), V(.12f, 0, 1.35f) }, new[] { R(.24f, .24f), R(.42f, .36f), R(.36f, .32f), R(.2f, .22f) }, Vector3.up, 9, carapace, 64, .06f);
            m.Append(Pincer(1f, 1.1f, 72), V(.2f, 0f, .95f));
            return m;
        }

        // One finger of the claw, curving in at the tip, toothed on the inner side; side +1 = fixed finger, -1 = the jaw.
        private static MB Pincer(float side, float length, int seed)
        {
            var m = new MB();
            m.Loft(new[] { V(0, 0, -.05f), V(side * .16f, 0, length * .35f), V(side * .14f, 0, length * .7f), V(-side * .06f, 0, length) }, new[] { R(.2f, .2f), R(.19f, .22f), R(.12f, .15f), R(.012f, .012f) }, Vector3.up, 7, carapace, seed, .05f);
            for (var i = 0; i < 4; i++) m.Cone(V(side * (.0f + .01f * i), 0, length * (.3f + .15f * i)), V(-side, 0, .15f), .065f, .15f, 4, spike);
            return m;
        }

        private static MB AnchorFore()
        {
            var m = Limb(.75f, .17f, .16f, 65);
            for (var i = 0; i < 3; i++) m.Ring(V(0, 0, .5f + .12f * i), Vector3.forward, .2f, .035f, 8, rust);    // the chain wound round the wrist
            m.Loft(new[] { V(0, 0, .7f), V(0, 0, 1.75f) }, new[] { R(.07f, .07f), R(.085f, .085f) }, Vector3.up, 6, rust, 66, 0f);
            m.Loft(new[] { V(0, -.4f, .95f), V(0, .4f, .95f) }, new[] { R(.05f, .05f), R(.05f, .05f) }, Vector3.forward, 6, rust, 67, 0f);
            for (var side = -1; side <= 1; side += 2)
            {
                m.Loft(new[] { V(0, 0, 1.78f), V(side * .3f, 0, 1.7f), V(side * .52f, 0, 1.45f), V(side * .6f, 0, 1.18f) }, new[] { R(.1f, .1f), R(.09f, .09f), R(.075f, .075f), R(.02f, .02f) }, Vector3.up, 6, rust, 68, .02f);
                for (var i = 0; i < 3; i++) m.Cone(V(side * (.16f + .17f * i), .05f, 1.74f - .11f * i * i), V(side * .2f, .7f, .6f), .05f, .13f, 5, spike);   // barnacles on the arms
                m.Cone(V(side * .5f, 0, 1.38f), V(side * .35f, 0, -1f), .17f, .34f, 4, rust);
            }
            return m;
        }

        private static MB Mast()
        {
            var m = new MB();
            var path = new[] { V(0, -.5f, -.15f), V(0, .45f, -.02f), V(.05f, .98f, .45f), V(.09f, 1.12f, 1.05f), V(.1f, .98f, 1.62f) };
            m.Loft(path, new[] { R(.12f, .12f), R(.11f, .11f), R(.09f, .09f), R(.07f, .07f), R(.045f, .045f) }, Vector3.right, 6, wood, 41, .03f);
            m.Loft(new[] { V(-.62f, .38f, -.02f), V(.5f, .56f, -.02f) }, new[] { R(.05f, .05f), R(.06f, .06f) }, Vector3.up, 5, wood, 42, 0f);   // the broken yard
            for (var i = 1; i < 4; i++) m.Ring(path[i], (path[i + 1] - path[i - 1]).normalized, .13f, .025f, 7, rust);
            return m;
        }

        private static MB LanternFrame()
        {
            var m = new MB();
            m.Loft(new[] { V(0, .02f, 0), V(0, -.2f, 0) }, new[] { R(.02f, .02f), R(.02f, .02f) }, Vector3.forward, 4, rust, 43, 0f);
            m.Cone(V(0, -.27f, 0), Vector3.up, .2f, .14f, 8, rust); m.Loft(new[] { V(0, -.27f, 0), V(0, -.24f, 0) }, new[] { R(.2f, .2f), R(.2f, .2f) }, Vector3.forward, 8, rust, 44, 0f);
            m.Loft(new[] { V(0, -.62f, 0), V(0, -.57f, 0) }, new[] { R(.17f, .17f), R(.18f, .18f) }, Vector3.forward, 8, rust, 45, 0f, true);
            for (var i = 0; i < 4; i++)
            {
                var a = (i * 90f + 45f) * Mathf.Deg2Rad; var d = V(Mathf.Cos(a) * .165f, 0, Mathf.Sin(a) * .165f);
                m.Loft(new[] { d + V(0, -.58f, 0), d + V(0, -.26f, 0) }, new[] { R(.016f, .016f), R(.016f, .016f) }, Vector3.forward, 4, rust, 46, 0f);
            }
            return m;
        }

        private static MB LanternGlass()
        {
            var m = new MB();
            m.Loft(new[] { V(0, -.57f, 0), V(0, -.42f, 0), V(0, -.27f, 0) }, new[] { R(.12f, .12f), R(.15f, .15f), R(.12f, .12f) }, Vector3.forward, 8, lantern, 47, 0f, true);
            return m;
        }

        private static MB Ball(float radius, Material material) { var m = new MB(); m.Ball(Vector3.zero, radius, material, 2); return m; }

        private static MB LegUpper()
        {
            var m = new MB(); var l = WardenRig.UpperLeg;
            m.Loft(new[] { V(0, 0, -.08f), V(0, 0, l * .2f), V(0, .02f, l * .7f), V(0, 0, l + .05f) }, new[] { R(.12f, .12f), R(.17f, .21f), R(.13f, .16f), R(.1f, .1f) }, Vector3.up, 7, carapace, 51, .05f);
            for (var i = 0; i < 3; i++) m.Cone(V(0, .15f, l * (.35f + .22f * i)), V(0, 1f, .3f), .05f, .16f, 4, pale);
            return m;
        }

        private static MB LegLower()
        {
            var m = new MB(); var l = WardenRig.LowerLeg;
            m.Loft(new[] { V(0, 0, -.05f), V(0, .02f, l * .15f), V(0, 0, l * .6f), V(0, 0, l + .06f) }, new[] { R(.09f, .09f), R(.12f, .15f), R(.07f, .09f), R(.012f, .012f) }, Vector3.up, 6, carapace, 52, .04f);
            m.Ring(V(0, 0, l * .3f), Vector3.forward, .125f, .03f, 6, pale);
            return m;
        }

        private static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
        private static Vector2 R(float x, float y) => new Vector2(x, y);

        // --- flat-shaded mesh builder, one submesh per material ------------------------------------------------

        private sealed class MB
        {
            private readonly List<Vector3> v = new List<Vector3>();
            private readonly List<Material> materials = new List<Material>();
            private readonly List<List<int>> triangles = new List<List<int>>();
            public Material[] Materials => materials.ToArray();

            private List<int> Of(Material material)
            {
                var i = materials.IndexOf(material);
                if (i >= 0) return triangles[i];
                materials.Add(material); triangles.Add(new List<int>());
                return triangles[triangles.Count - 1];
            }

            private void Tri(Material material, Vector3 a, Vector3 b, Vector3 c, Vector3 away)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(n, away) < 0f) { var s = b; b = c; c = s; }
                var k = v.Count; v.Add(a); v.Add(b); v.Add(c); Of(material).AddRange(new[] { k, k + 1, k + 2 });
            }
            public void Quad(Material m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 away) { Tri(m, a, b, c, away); Tri(m, a, c, d, away); }

            // Rings of radii (across, along `up`) swept along a path, with a little seeded roughness; both ends closed.
            public void Loft(Vector3[] path, Vector2[] radii, Vector3 up, int sides, Material material, int seed, float rough, bool smoothCaps = false)
            {
                var rng = new System.Random(seed); var rings = new Vector3[path.Length][];
                for (var i = 0; i < path.Length; i++)
                {
                    var t = (path[Mathf.Min(i + 1, path.Length - 1)] - path[Mathf.Max(i - 1, 0)]).normalized;
                    var x = Vector3.Cross(up, t); x = x.sqrMagnitude < 1e-6f ? Vector3.Cross(Vector3.right, t).normalized : x.normalized; var y = Vector3.Cross(t, x);
                    rings[i] = Enumerable.Range(0, sides).Select(s =>
                    {
                        var a = 2f * Mathf.PI * (s + .5f * (i % 2) * (rough > 0f ? 1f : 0f)) / sides; var k = 1f + rough * 2f * ((float)rng.NextDouble() - .5f);
                        return path[i] + x * (Mathf.Cos(a) * radii[i].x * k) + y * (Mathf.Sin(a) * radii[i].y * k);
                    }).ToArray();
                }
                for (var i = 0; i + 1 < path.Length; i++)
                    for (var s = 0; s < sides; s++)
                    {
                        var n = (s + 1) % sides; var middle = (path[i] + path[i + 1]) * .5f;
                        Vector3 a = rings[i][s], b = rings[i][n], c = rings[i + 1][n], d = rings[i + 1][s];
                        Tri(material, a, b, d, (a + b + d) / 3f - middle); Tri(material, b, c, d, (b + c + d) / 3f - middle);
                    }
                for (var s = 0; s < sides; s++)
                {
                    var n = (s + 1) % sides; var last = path.Length - 1;
                    Tri(material, path[0], rings[0][s], rings[0][n], path[0] - path[1]); Tri(material, path[last], rings[last][s], rings[last][n], path[last] - path[last - 1]);
                }
            }

            public void Cone(Vector3 at, Vector3 axis, float radius, float length, int sides, Material material)
            {
                axis = axis.normalized; at -= axis * radius * .3f;
                Loft(new[] { at, at + axis * length }, new[] { new Vector2(radius, radius), new Vector2(radius * .06f, radius * .06f) }, Mathf.Abs(axis.y) > .8f ? Vector3.forward : Vector3.up, sides, material, 1, 0f);
            }

            public void Ring(Vector3 at, Vector3 axis, float radius, float thickness, int sides, Material material) =>
                Loft(new[] { at - axis * thickness, at, at + axis * thickness }, new[] { new Vector2(radius * .9f, radius * .9f), new Vector2(radius, radius), new Vector2(radius * .9f, radius * .9f) }, Mathf.Abs(axis.y) > .8f ? Vector3.forward : Vector3.up, sides, material, 1, 0f);

            public void Ball(Vector3 at, float radius, Material material, int half)
            {
                var n = half * 2 + 1;
                var path = Enumerable.Range(0, n + 1).Select(i => at + Vector3.up * (-Mathf.Cos(Mathf.PI * i / n) * radius)).ToArray();
                Loft(path, path.Select((_, i) => Vector2.one * Mathf.Max(.002f, Mathf.Sin(Mathf.PI * i / n) * radius)).ToArray(), Vector3.forward, 4 + half * 2, material, 1, 0f);
            }

            public void Append(MB other, Vector3 at)
            {
                for (var m = 0; m < other.materials.Count; m++)
                {
                    var list = Of(other.materials[m]); var k = v.Count;
                    foreach (var i in other.triangles[m]) { list.Add(k++); v.Add(other.v[i] + at); }
                }
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(v); mesh.subMeshCount = triangles.Count;
                for (var i = 0; i < triangles.Count; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                var path = Root + "/Meshes/" + name + ".asset"; var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing == null) { AssetDatabase.CreateAsset(mesh, path); return mesh; }
                EditorUtility.CopySerialized(mesh, existing); EditorUtility.SetDirty(existing); Object.DestroyImmediate(mesh);
                return existing;
            }
        }

        private static Transform Joint(Transform parent, string name, Vector3 at)
        {
            var joint = new GameObject(name).transform; joint.SetParent(parent, false); joint.localPosition = at;
            return joint;
        }

        private static Renderer Part(Transform joint, string name, MB build)
        {
            var part = Joint(joint, name, Vector3.zero).gameObject;
            part.AddComponent<MeshFilter>().sharedMesh = build.ToMesh("WK_" + name);
            var r = part.AddComponent<MeshRenderer>(); r.sharedMaterials = build.Materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        private static Material Mat(string name, Color color, float smooth)
        {
            var path = Root + "/Materials/" + name + ".mat"; var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.SetColor("_BaseColor", color); m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", smooth); EditorUtility.SetDirty(m);
            return m;
        }

        private static Material Glowing(string name, Color color)
        {
            var m = Mat(name, color, .4f);
            m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", color); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            return m;
        }

        private static void Folder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/'); Folder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // --- review sheet: every cue in the deep sea's fog ----------------------------------------------------------

        // -executeMethod DeepDive.EditorTools.P359WardenBuilder.Batch -previewOut <png>   (needs a graphics device)
        public static void Batch()
        {
            Generate();
            var args = Environment.GetCommandLineArgs(); var i = Array.IndexOf(args, "-previewOut");
            if (i >= 0) Preview(args[i + 1]);
        }

        private static void Preview(string output)
        {
            const int w = 640, h = 560;
            var shots = new[]
            {
                (WardenCue.Patrol, 0f, false, 0f), (WardenCue.Alert, 0f, false, 0f), (WardenCue.Slam, 1f, false, 0f), (WardenCue.Sweep, 1f, false, 0f),
                (WardenCue.Lantern, 1f, false, 0f), (WardenCue.Slam, 1.12f, false, 0f), (WardenCue.Sweep, 1.12f, false, 0f), (WardenCue.Defeated, 0f, false, 0f),
                (WardenCue.Alert, 0f, true, 0f), (WardenCue.Slam, 1f, true, 0f), (WardenCue.Sweep, 1f, true, 0f), (WardenCue.Exposed, 0f, true, 0f)
            };
            var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/wreck-warden.prefab"));
            root.transform.position = Vector3.up * WardenRig.RootLift; var rig = root.GetComponent<WardenRig>();
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.transform.localScale = new Vector3(120, .1f, 120); floor.transform.position = Vector3.down * .05f;
            floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.5f, .5f, .4f) };
            var diver = GameObject.CreatePrimitive(PrimitiveType.Capsule); diver.transform.localScale = new Vector3(.5f, .85f, .5f); diver.transform.position = new Vector3(2.6f, 1.2f, 2.4f);
            diver.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(.9f, .3f, .25f) };
            var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(55, 150, 0); sun.color = new Color(.61f, .85f, .9f);
            var cam = new GameObject("cam").AddComponent<Camera>(); var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt; cam.clearFlags = CameraClearFlags.SolidColor; cam.fieldOfView = 50f;
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = .045f; RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            var sheet = new Texture2D(w * 4, h * 3, TextureFormat.RGB24, false);
            for (var k = 0; k < shots.Length; k++)
            {
                var (cue, progress, night, yaw) = shots[k]; var dim = night ? .2f : 1f;
                RenderSettings.fogColor = cam.backgroundColor = new Color(.03f, .2f, .25f) * dim; RenderSettings.ambientLight = new Color(.2f, .36f, .4f) * (night ? .25f : 1f); sun.intensity = night ? .08f : .8f;
                root.transform.rotation = Quaternion.Euler(0, yaw, 0);
                rig.Apply(WardenPose.Evaluate(cue, progress, 1.4f));
                for (var leg = 0; leg < WardenRig.Legs; leg++) { var foot = root.transform.TransformPoint(rig.FootRest[leg]); foot.y = 0f; rig.PlaceLeg(leg, foot); }
                cam.transform.position = new Vector3(-1.6f, 1.9f, 8.2f); cam.transform.LookAt(new Vector3(0f, 2.7f, 0f));
                cam.Render(); if (k == 0) cam.Render();
                RenderTexture.active = rt; var t = new Texture2D(w, h, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply(); RenderTexture.active = null;
                sheet.SetPixels(k % 4 * w, (2 - k / 4) * h, w, h, t.GetPixels()); Object.DestroyImmediate(t);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))); File.WriteAllBytes(output, sheet.EncodeToPNG());
            Debug.Log("P359_PREVIEW_DONE " + output);
        }
    }
}
