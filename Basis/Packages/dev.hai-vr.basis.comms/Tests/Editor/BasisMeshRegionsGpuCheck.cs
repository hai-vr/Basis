using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Basis.Comms;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Tests
{
    /// Checks BasisMeshRegionSelector on a real GPU. It cannot be a normal test: it needs graphics (do NOT run it with -nographics).
    /// Run with: Unity -batchmode -projectPath P -executeMethod HVR.Basis.Comms.Tests.BasisMeshRegionsGpuCheck.Run
    /// Writes basis-mesh-regions-gpu-check.txt next to Assets.
    public static class BasisMeshRegionsGpuCheck
    {
        private static StringBuilder _report;
        private static int _failures;

        public static void Run()
        {
            _report = new StringBuilder();
            _failures = 0;
            try
            {
                _report.AppendLine($"api={SystemInfo.graphicsDeviceType} gpu={SystemInfo.graphicsDeviceName} compute={SystemInfo.supportsComputeShaders} unity={Application.unityVersion}");
                Scenario(rings: 24, withLods: true);   // 16-bit indices
                Scenario(rings: 200, withLods: true);  // 32-bit indices
                InvalidData();
                ManyRegions(rings: 24);   // 16-bit indices
                ManyRegions(rings: 200);  // 32-bit indices
            }
            catch (Exception e)
            {
                Fail("exception: " + e);
            }
            _report.AppendLine(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILURE(S)");
            File.WriteAllText(Path.Combine(Application.dataPath, "..", "basis-mesh-regions-gpu-check.txt"), _report.ToString());
            EditorApplication.Exit(_failures == 0 ? 0 : 1);
        }

        private static void Pass(string what) => _report.AppendLine("  PASS " + what);

        private static void Fail(string what)
        {
            _failures++;
            _report.AppendLine("  FAIL " + what);
        }

        private static void Check(bool condition, string what)
        {
            if (condition) Pass(what); else Fail(what);
        }

        // ---------- test data ----------

        private static Mesh Sphere(int rings, bool withLods)
        {
            var slices = rings * 2;
            var vertices = new List<Vector3>();
            for (var r = 0; r <= rings; r++)
            {
                var theta = Mathf.PI * r / rings;
                for (var s = 0; s <= slices; s++)
                {
                    var phi = 2f * Mathf.PI * s / slices;
                    vertices.Add(0.5f * new Vector3(Mathf.Sin(theta) * Mathf.Cos(phi), Mathf.Cos(theta), Mathf.Sin(theta) * Mathf.Sin(phi)));
                }
            }
            var triangles = new List<int>();
            for (var r = 0; r < rings; r++)
            {
                for (var s = 0; s < slices; s++)
                {
                    var a = r * (slices + 1) + s;
                    var b = a + slices + 1;
                    triangles.AddRange(new[] { a, a + 1, b, a + 1, b + 1, b });
                }
            }
            var mesh = new Mesh { name = $"Sphere {rings}", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            var weights = new BoneWeight[vertices.Count];
            for (var i = 0; i < weights.Length; i++) weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
            mesh.boneWeights = weights;
            mesh.bindposes = new[] { Matrix4x4.identity };
            if (withLods) MeshLodUtility.GenerateMeshLods(mesh);
            mesh.hideFlags = HideFlags.HideAndDontSave;
            return mesh;
        }

        /// The whole index buffer of the mesh (every LOD), as indices.
        private static uint[] ReadIndices(Mesh mesh)
        {
            using var buffer = mesh.GetIndexBuffer();
            var bytes = buffer.count * buffer.stride;
            var words = new uint[(bytes + 3) / 4];
            buffer.GetData(words);
            var is16Bit = mesh.indexFormat == IndexFormat.UInt16;
            var count = bytes / (is16Bit ? 2 : 4);
            var indices = new uint[count];
            for (var i = 0; i < count; i++) indices[i] = is16Bit ? (words[i >> 1] >> ((i & 1) * 16)) & 0xFFFF : words[i];
            return indices;
        }

        /// Two regions: 0 is the octant where x, y and z are positive, 1 is where x and y are positive (so they overlap).
        private static BasisMeshRegionData Bake(Mesh mesh, uint[] original)
        {
            var positions = mesh.vertices;
            var triangles = new List<BasisMeshRegionData.Triangle>();
            for (var t = 0; t < original.Length / 3; t++)
            {
                var a = original[t * 3];
                var b = original[t * 3 + 1];
                var c = original[t * 3 + 2];
                var centre = (positions[a] + positions[b] + positions[c]) / 3f;
                uint mask = 0;
                if (centre.x > 0 && centre.y > 0 && centre.z > 0) mask |= 1;
                if (centre.x > 0 && centre.y > 0) mask |= 2;
                if (mask != 0) triangles.Add(new BasisMeshRegionData.Triangle { number = (uint)t, index0 = a, index1 = b, index2 = c, mask = mask });
            }
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            data.hideFlags = HideFlags.HideAndDontSave;
            data.regionNames = new[] { "Octant", "Quarter" };
            data.triangles = triangles.ToArray();
            return data;
        }

        private static uint[] Expected(uint[] original, BasisMeshRegionData data, uint hiddenMask)
        {
            var expected = (uint[])original.Clone();
            foreach (var triangle in data.triangles)
            {
                if ((triangle.mask & hiddenMask) == 0) continue;
                expected[triangle.number * 3] = 0;
                expected[triangle.number * 3 + 1] = 0;
                expected[triangle.number * 3 + 2] = 0;
            }
            return expected;
        }

        private static bool Same(uint[] a, uint[] b)
        {
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// Edit mode does not call the lifecycle messages, so they are called here as Unity would in play mode.
        private static void Call(BasisMeshRegionSelector regions, string message)
        {
            typeof(BasisMeshRegionSelector).GetMethod(message, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(regions, null);
        }

        private static void Leave(GameObject wearer)
        {
            Call(wearer.GetComponent<BasisMeshRegionSelector>(), "OnDisable");
            Object.DestroyImmediate(wearer);
        }

        private static (GameObject, SkinnedMeshRenderer, BasisMeshRegionSelector) Wearer(string name, Mesh shared, BasisMeshRegionData data)
        {
            var go = new GameObject(name);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = shared;
            smr.bones = new[] { go.transform };
            smr.rootBone = go.transform;
            var regions = go.AddComponent<BasisMeshRegionSelector>(); // enabled: it is now a user of the mesh
            regions.data = data;
            Call(regions, "Awake");
            Call(regions, "OnEnable");
            return (go, smr, regions);
        }

        private static void Set(BasisMeshRegionSelector regions, bool octantVisible, bool quarterVisible)
        {
            regions.regionVisible[0] = octantVisible;
            regions.regionVisible[1] = quarterVisible;
        }

        private static void Sync()
        {
            using var tiny = new GraphicsBuffer(GraphicsBuffer.Target.Raw, 1, 4);
            AsyncGPUReadback.Request(tiny).WaitForCompletion();
        }

        // ---------- scenarios ----------

        private static void Scenario(int rings, bool withLods)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shared = Sphere(rings, withLods);
            shared.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            var original = ReadIndices(shared);
            var data = Bake(shared, original);
            _report.AppendLine($"--- {rings} rings, {shared.lodCount} LODs, {original.Length / 3} triangles in the index buffer, {data.triangles.Length} in regions, indices {shared.indexFormat}");

            // One wearer alone: the shared mesh is changed in place, with no copy.
            var driver0 = Profiler.GetAllocatedMemoryForGraphicsDriver();
            var (go1, smr1, regions1) = Wearer("Wearer 1", shared, data);
            Set(regions1, false, true);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(smr1.sharedMesh == shared, "alone: the mesh is changed in place (no copy)");
            Check(Same(ReadIndices(shared), Expected(original, data, 0b01)), "alone: hiding region 0 changes exactly its triangles, in every LOD");
            Set(regions1, true, false);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), Expected(original, data, 0b10)), "alone: region 1 only (overlapping region 0 triangles stay hidden by region 1)");
            Set(regions1, false, false);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), Expected(original, data, 0b11)), "alone: both regions hidden");
            Set(regions1, false, true);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), Expected(original, data, 0b01)), "alone: showing region 1 again keeps the triangles of region 0 hidden");
            var driver1 = Profiler.GetAllocatedMemoryForGraphicsDriver();
            _report.AppendLine($"  info: GPU driver memory while one wearer changes the mesh in place: {(driver1 - driver0) / 1024} KB (list: {data.triangles.Length * 20 / 1024} KB)");

            // A second wearer of the same mesh: the first one moves to its own copy, the shared mesh is put back.
            var (go2, smr2, regions2) = Wearer("Wearer 2", shared, data);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), original), "second wearer: the shared mesh is back as it was");
            Check(smr1.sharedMesh != shared && smr1.sharedMesh != null, "second wearer: the first wearer works on its own copy");
            Check(Same(ReadIndices(smr1.sharedMesh), Expected(original, data, 0b01)), "second wearer: the copy of the first wearer still has region 0 hidden");
            Check(smr2.sharedMesh == shared, "second wearer: hides nothing, so it shows the shared mesh");

            Set(regions2, true, false);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(smr2.sharedMesh != shared && smr2.sharedMesh != smr1.sharedMesh, "second wearer: gets its own copy when it hides something");
            Check(Same(ReadIndices(smr2.sharedMesh), Expected(original, data, 0b10)), "second wearer: its copy has region 1 hidden");
            Check(Same(ReadIndices(smr1.sharedMesh), Expected(original, data, 0b01)), "second wearer: the first wearer is not affected");
            Check(Same(ReadIndices(shared), original), "second wearer: the shared mesh is not affected");

            // The first wearer leaves: its copy goes away and the shared mesh is untouched.
            var copy1 = smr1.sharedMesh;
            Leave(go1);
            Check(copy1 == null, "first wearer leaves: its copy is destroyed");
            Check(Same(ReadIndices(shared), original), "first wearer leaves: the shared mesh is still as it was");

            // Disabling and enabling the second wearer.
            Call(regions2, "OnDisable");
            Check(smr2.sharedMesh == shared, "disabled: the renderer is back on the shared mesh");
            Call(regions2, "OnEnable");
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(smr2.sharedMesh), Expected(original, data, 0b10)), "enabled again: the hidden region is applied again");

            Leave(go2);
            Check(Same(ReadIndices(shared), original), "all wearers left: the shared mesh is as it was");
            Object.DestroyImmediate(data);
            Object.DestroyImmediate(shared);
        }

        private static void InvalidData()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shared = Sphere(8, false);
            shared.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            var original = ReadIndices(shared);
            var data = Bake(shared, original);
            _report.AppendLine("--- data that points outside of the mesh");
            data.triangles[0].number = (uint)(original.Length / 3 + 10);
            var (go, smr, regions) = Wearer("Wearer", shared, data);
            Set(regions, false, true);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), original), "invalid data: nothing is written");
            Leave(go);
            Object.DestroyImmediate(data);
            Object.DestroyImmediate(shared);
        }

        /// 70 regions (3 mask words), one per band of the sphere along x. Region r holds the triangles whose centre is in band r; each
        /// triangle with a centre at y > 0 is also in region 69, so that a triangle can be in a region of word 0 and one of word 2.
        private static BasisMeshRegionData BakeMany(Mesh mesh, uint[] original, int regionCount)
        {
            var positions = mesh.vertices;
            var words = BasisMeshRegionData.WordsFor(regionCount);
            var triangles = new List<BasisMeshRegionData.Triangle>();
            var extra = new List<uint>();
            for (var t = 0; t < original.Length / 3; t++)
            {
                var a = original[t * 3];
                var b = original[t * 3 + 1];
                var c = original[t * 3 + 2];
                var centre = (positions[a] + positions[b] + positions[c]) / 3f;
                var mask = new uint[words];
                var band = Mathf.Clamp(Mathf.FloorToInt((centre.x + 0.5f) * (regionCount - 1)), 0, regionCount - 2);
                mask[band >> 5] |= 1u << (band & 31);
                if (centre.y > 0) mask[(regionCount - 1) >> 5] |= 1u << ((regionCount - 1) & 31);
                triangles.Add(new BasisMeshRegionData.Triangle { number = (uint)t, index0 = a, index1 = b, index2 = c, mask = mask[0] });
                for (var w = 1; w < words; w++) extra.Add(mask[w]);
            }
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            data.hideFlags = HideFlags.HideAndDontSave;
            data.regionNames = new string[regionCount];
            for (var i = 0; i < regionCount; i++) data.regionNames[i] = "Band " + i;
            data.triangles = triangles.ToArray();
            data.extraMasks = extra.ToArray();
            return data;
        }

        private static uint[] ExpectedMany(uint[] original, BasisMeshRegionData data, bool[] visible)
        {
            var expected = (uint[])original.Clone();
            for (var t = 0; t < data.triangles.Length; t++)
            {
                var hidden = false;
                for (var r = 0; r < visible.Length && !hidden; r++) hidden = !visible[r] && data.InRegion(t, r);
                if (!hidden) continue;
                var number = data.triangles[t].number;
                expected[number * 3] = 0;
                expected[number * 3 + 1] = 0;
                expected[number * 3 + 2] = 0;
            }
            return expected;
        }

        private static void ManyRegions(int rings)
        {
            const int count = 70;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var shared = Sphere(rings, true);
            shared.indexBufferTarget |= GraphicsBuffer.Target.Raw;
            var original = ReadIndices(shared);
            var data = BakeMany(shared, original, count);
            _report.AppendLine($"--- {count} regions ({data.MaskWords} mask words), {rings} rings, {data.triangles.Length} triangles in regions, indices {shared.indexFormat}");
            Check(data.Validate(original.Length, shared.vertexCount, out var problem), "many regions: the data is valid " + problem);

            var (go1, smr1, regions1) = Wearer("Wearer 1", shared, data);
            Check(regions1.regionVisible.Length == count, "many regions: one visibility per region");

            void Expect(string what, params int[] hidden)
            {
                for (var r = 0; r < count; r++) regions1.regionVisible[r] = System.Array.IndexOf(hidden, r) < 0;
                HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
                Check(Same(ReadIndices(smr1.sharedMesh), ExpectedMany(original, data, regions1.regionVisible)), what);
            }

            Expect("many regions: region 3 (word 0) only", 3);
            Expect("many regions: region 40 (word 1) only", 40);
            Expect("many regions: region 69 (word 2) only: the upper half", 69);
            Expect("many regions: regions 3, 40 and 69 together", 3, 40, 69);
            Expect("many regions: showing region 69 again keeps 3 and 40 hidden", 3, 40);
            Expect("many regions: everything shown");
            Check(Same(ReadIndices(shared), original), "many regions: everything shown restores the mesh exactly");

            // Eviction with a mask past word 0: the first wearer moves to its copy with region 40 still hidden, the shared mesh is put back.
            Expect("many regions: region 40 hidden before a second wearer", 40);
            var (go2, smr2, regions2) = Wearer("Wearer 2", shared, data);
            HVRCommsUpdateDriver.SimulateMeshRegions(); Sync();
            Check(Same(ReadIndices(shared), original), "many regions, second wearer: the shared mesh is back as it was");
            Check(smr1.sharedMesh != shared && Same(ReadIndices(smr1.sharedMesh), ExpectedMany(original, data, regions1.regionVisible)), "many regions, second wearer: the copy keeps region 40 hidden");

            Leave(go2);
            Leave(go1);
            Check(Same(ReadIndices(shared), original), "many regions: after both leave, the shared mesh is as it was");
            Object.DestroyImmediate(data);
            Object.DestroyImmediate(shared);
        }
    }
}
