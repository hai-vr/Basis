using System.Collections.Generic;
using System.Collections.Immutable;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.vertex_filters;
using nadena.dev.ndmf.runtime.components;
using UnityEngine;
using UnityEngine.Rendering;

namespace HVR.Basis.NDMF.ModularAvatar.Tests
{
    /// Builds test avatars with Modular Avatar components.
    internal sealed class MAFixture
    {
        public readonly List<Object> ToDestroy = new();

        public GameObject Avatar(string name = "Avatar")
        {
            var root = new GameObject(name);
            root.AddComponent<NDMFAvatarRoot>();
            ToDestroy.Add(root);
            return root;
        }

        public static GameObject Child(GameObject parent, string name, bool active = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.SetActive(active);
            return go;
        }

        public static AvatarObjectReference Ref(GameObject target)
        {
            var reference = new AvatarObjectReference();
            reference.Set(target);
            return reference;
        }

        public static ModularAvatarMenuItem Toggle(GameObject go, string parameter = "", bool isDefault = false, bool automatic = true, float value = 1f,
            PortableControlType type = PortableControlType.Toggle)
        {
            var item = go.AddComponent<ModularAvatarMenuItem>();
            item.PortableControl.Type = type;
            item.PortableControl.Parameter = parameter;
            item.PortableControl.Value = value;
            item.PortableControl.SubParameters = ImmutableList<string>.Empty;
            item.PortableControl.Labels = ImmutableList<PortableLabel>.Empty;
            item.automaticValue = automatic;
            item.isDefault = isDefault;
            item.isSaved = true;
            item.isSynced = true;
            item.MenuSource = SubmenuSource.Children;
            return item;
        }

        public static ModularAvatarObjectToggle ObjectToggle(GameObject go, GameObject target, bool active, bool inverted = false)
        {
            var toggle = go.AddComponent<ModularAvatarObjectToggle>();
            toggle.Objects.Add(new ToggledObject { Object = Ref(target), Active = active });
            toggle.Inverted = inverted;
            return toggle;
        }

        public static ModularAvatarShapeChanger ShapeChanger(GameObject go, SkinnedMeshRenderer target, string shape, ShapeChangeType type, float value = 0f, float threshold = 0.01f)
        {
            var changer = go.AddComponent<ModularAvatarShapeChanger>();
            changer.Shapes.Add(new ChangedShape { Object = Ref(target.gameObject), ShapeName = shape, ChangeType = type, Value = value });
            changer.Threshold = threshold;
            return changer;
        }

        public static ModularAvatarMaterialSetter MaterialSetter(GameObject go, Renderer target, int slot, Material material)
        {
            var setter = go.AddComponent<ModularAvatarMaterialSetter>();
            setter.Objects.Add(new MaterialSwitchObject { Object = Ref(target.gameObject), MaterialIndex = slot, Material = material });
            return setter;
        }

        public static ModularAvatarMeshCutter AxisCutter(GameObject go, SkinnedMeshRenderer target, Vector3 center, Vector3 axis)
        {
            var cutter = go.AddComponent<ModularAvatarMeshCutter>();
            cutter.Object = Ref(target.gameObject);
            var filter = go.AddComponent<VertexFilterByAxisComponent>();
            filter.Center = center;
            filter.Axis = axis;
            return cutter;
        }

        /// A flat grid of quads (two triangles each) in the XY plane, centred on the origin, skinned to one bone, with blend shapes:
        /// "Left" moves the vertices with x < 0 by 0.1 in Z, "Size" moves every vertex by 0.05 in Z.
        public SkinnedMeshRenderer GridRenderer(GameObject parent, string name, int cells = 8, bool lods = false, Material[] materials = null)
        {
            var go = Child(parent, name);
            var mesh = new Mesh { name = name + " mesh", indexFormat = IndexFormat.UInt16 };
            var vertices = new List<Vector3>();
            var n = cells + 1;
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                vertices.Add(new Vector3(x / (float)cells - 0.5f, y / (float)cells - 0.5f, 0f));
            var triangles = new List<int>();
            for (var y = 0; y < cells; y++)
            for (var x = 0; x < cells; x++)
            {
                var i = y * n + x;
                triangles.AddRange(new[] { i, i + n, i + 1, i + 1, i + n, i + n + 1 });
            }
            mesh.SetVertices(vertices);
            var submeshes = materials != null && materials.Length > 1 ? materials.Length : 1;
            mesh.subMeshCount = submeshes;
            if (submeshes == 1) mesh.SetTriangles(triangles, 0);
            else
            {
                var per = triangles.Count / 3 / submeshes * 3;
                for (var s = 0; s < submeshes; s++) mesh.SetTriangles(triangles.GetRange(s * per, s == submeshes - 1 ? triangles.Count - s * per : per), s);
            }
            var weights = new BoneWeight[vertices.Count];
            for (var i = 0; i < weights.Length; i++) weights[i] = new BoneWeight { boneIndex0 = 0, weight0 = 1f };
            mesh.boneWeights = weights;
            mesh.bindposes = new[] { Matrix4x4.identity };
            var left = new Vector3[vertices.Count];
            var size = new Vector3[vertices.Count];
            for (var i = 0; i < vertices.Count; i++)
            {
                left[i] = vertices[i].x < -0.001f ? new Vector3(0, 0, 0.1f) : Vector3.zero;
                size[i] = new Vector3(0, 0, 0.05f);
            }
            mesh.AddBlendShapeFrame("Left", 100f, left, null, null);
            mesh.AddBlendShapeFrame("Size", 100f, size, null, null);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (lods) UnityEditor.MeshLodUtility.GenerateMeshLods(mesh, 4);
            ToDestroy.Add(mesh);

            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = new[] { go.transform };
            smr.rootBone = go.transform;
            if (materials != null) smr.sharedMaterials = materials;
            return smr;
        }

        public Material NewMaterial(string name)
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = name };
            ToDestroy.Add(material);
            return material;
        }

        public void TearDown()
        {
            foreach (var o in ToDestroy) if (o != null) Object.DestroyImmediate(o);
            ToDestroy.Clear();
        }
    }
}
