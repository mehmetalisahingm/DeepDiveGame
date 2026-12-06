using System;
using UnityEditor;
using UnityEngine;

namespace DeepDive.EditorTools
{
    // Geometry is baked once into the art prefabs. It carries no interaction or physics.
    internal static class P410VillageMeshes
    {
        private const string Folder = P410EquipmentStoreBuilder.Folder + "/VillageMeshes";

        internal static GameObject Place(Transform parent, string name, Vector3 position, Mesh mesh, Material material)
        {
            var instance = P410EquipmentStoreBuilder.Empty(parent, name, position).gameObject;
            instance.AddComponent<MeshFilter>().sharedMesh = mesh;
            instance.AddComponent<MeshRenderer>().sharedMaterial = material;
            return instance;
        }

        internal static Mesh RoundedBox(string name, Vector3 size, float radius)
        {
            const int steps = 7;
            var half = size * 0.5f;
            var inset = half - Vector3.one * radius;
            var vertices = new Vector3[6 * steps * steps];
            var normals = new Vector3[vertices.Length];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[6 * (steps - 1) * (steps - 1) * 6];
            var faces = new[]
            {
                (Vector3.right, Vector3.up, Vector3.forward),
                (Vector3.left, Vector3.up, Vector3.back),
                (Vector3.up, Vector3.right, Vector3.back),
                (Vector3.down, Vector3.right, Vector3.forward),
                (Vector3.forward, Vector3.right, Vector3.up),
                (Vector3.back, Vector3.left, Vector3.up)
            };

            var vertex = 0;
            var triangle = 0;
            foreach (var (forward, across, up) in faces)
            {
                var faceCenter = Vector3.Scale(forward, half);
                var width = Vector3.Dot(Abs(across), half);
                var height = Vector3.Dot(Abs(up), half);
                for (var y = 0; y < steps; y++)
                    for (var x = 0; x < steps; x++, vertex++)
                    {
                        var point = faceCenter + across * EdgePosition(x, width, radius) + up * EdgePosition(y, height, radius);
                        var core = new Vector3(
                            Mathf.Clamp(point.x, -inset.x, inset.x),
                            Mathf.Clamp(point.y, -inset.y, inset.y),
                            Mathf.Clamp(point.z, -inset.z, inset.z));
                        var normal = (point - core).normalized;
                        vertices[vertex] = core + radius * normal;
                        normals[vertex] = normal;
                        uv[vertex] = new Vector2(.5f + EdgePosition(x, width, radius) / (2f * width),
                            .5f + EdgePosition(y, height, radius) / (2f * height));
                        if (x < steps - 1 && y < steps - 1)
                            WriteQuad(triangles, ref triangle, vertex, steps);
                    }
            }

            var mesh = new Mesh { name = name, vertices = vertices, normals = normals, uv = uv, triangles = triangles };
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return Save(mesh);
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        private static float EdgePosition(int i, float half, float radius)
        {
            switch (i)
            {
                case 0: return -half;
                case 1: return -half + radius * .35f;
                case 2: return -half + radius;
                case 3: return 0f;
                case 4: return half - radius;
                case 5: return half - radius * .35f;
                default: return half;
            }
        }

        internal static Mesh Surface(string name, int across, int along, Func<float, float, Vector3> evaluate)
        {
            var vertices = new Vector3[(across + 1) * (along + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[across * along * 6];
            var triangle = 0;
            for (var y = 0; y <= along; y++)
                for (var x = 0; x <= across; x++)
                {
                    var index = y * (across + 1) + x;
                    uv[index] = new Vector2(x / (float)across, y / (float)along);
                    vertices[index] = evaluate(uv[index].x, uv[index].y);
                    if (x < across && y < along)
                        WriteQuad(triangles, ref triangle, index, across + 1);
                }
            var mesh = new Mesh { name = name, vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return Save(mesh);
        }

        // The profile runs from the outside base up around the rim and back down inside.
        internal static Mesh Vessel(string name, params Vector2[] profile)
        {
            return Surface(name, 20, profile.Length - 1, (u, v) =>
            {
                var ring = profile[Mathf.RoundToInt(v * (profile.Length - 1))];
                var angle = u * 2f * Mathf.PI;
                return new Vector3(Mathf.Sin(angle) * ring.x, ring.y, Mathf.Cos(angle) * ring.x);
            });
        }

        internal static Mesh DeckSlats(string name, float width, float length)
        {
            var count = Mathf.CeilToInt(length / .25f);
            var spacing = length / count;
            var vertices = new Vector3[count * 4];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[count * 6];
            var triangle = 0;
            for (var i = 0; i < count; i++)
            {
                var near = -length * .5f + i * spacing + .008f;
                var far = near + spacing - .016f;
                var vertex = i * 4;
                vertices[vertex] = new Vector3(-width * .5f, 0f, far);
                vertices[vertex + 1] = new Vector3(width * .5f, 0f, far);
                vertices[vertex + 2] = new Vector3(-width * .5f, 0f, near);
                vertices[vertex + 3] = new Vector3(width * .5f, 0f, near);
                var section = ((i * 7) % 11) / 11f;
                uv[vertex] = new Vector2(0f, section);
                uv[vertex + 1] = new Vector2(1f, section);
                uv[vertex + 2] = new Vector2(0f, section + .07f);
                uv[vertex + 3] = new Vector2(1f, section + .07f);
                WriteQuad(triangles, ref triangle, vertex, 2);
            }
            var mesh = new Mesh { name = name, vertices = vertices, uv = uv, triangles = triangles };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            return Save(mesh);
        }

        private static void WriteQuad(int[] indices, ref int next, int index, int stride)
        {
            indices[next++] = index;
            indices[next++] = index + 1;
            indices[next++] = index + stride;
            indices[next++] = index + 1;
            indices[next++] = index + stride + 1;
            indices[next++] = index + stride;
        }

        private static Mesh Save(Mesh mesh)
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder(P410EquipmentStoreBuilder.Folder, "VillageMeshes");
            var path = Folder + "/" + mesh.name + ".asset";
            var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (asset == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }

            EditorUtility.CopySerialized(mesh, asset);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(asset);
            return asset;
        }
    }
}
