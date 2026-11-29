using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Basis.Comms;
using Basis.Scripts.LayeredControl;
using HVR.Vixxy;
using nadena.dev.modular_avatar.core;
using nadena.dev.ndmf.runtime.components;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace HVR.Basis.NDMF.ModularAvatar.PlayTests
{
    /// Converted avatars, run by Vixxy: the state after each menu change must be what Modular Avatar gives, in the same frame.
    /// The converter is editor code: it is called by reflection (play mode tests run inside the Editor).
    public class MAReactiveRuntimeTests
    {
        private readonly List<Object> _toDestroy = new();
        private GameObject _avatar;

        [SetUp]
        public void SetUp()
        {
            // Inactive while it is built and converted: in play mode, Awake would run as soon as a component is added.
            _avatar = new GameObject("Avatar");
            _avatar.SetActive(false);
            _avatar.AddComponent<NDMFAvatarRoot>();
            _toDestroy.Add(_avatar);
            var orchestrator = VixxySetup.EnsureInitialized(_avatar.transform, false);
            orchestrator.VariableStore = AcquisitionService.SceneInstance.VariableStore;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _toDestroy) if (o != null) Object.DestroyImmediate(o);
            _toDestroy.Clear();
            foreach (var orchestrator in Object.FindObjectsByType<HVRVixxyOrchestrator>(FindObjectsInactive.Include)) Object.DestroyImmediate(orchestrator.gameObject);
            foreach (var layered in Object.FindObjectsByType<BasisLayeredControl>(FindObjectsInactive.Include)) Object.DestroyImmediate(layered);
        }

        // ---------- helpers ----------

        private static GameObject Child(GameObject parent, string name, bool active = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.SetActive(active);
            return go;
        }

        private static AvatarObjectReference Ref(GameObject target)
        {
            var reference = new AvatarObjectReference();
            reference.Set(target);
            return reference;
        }

        private static ModularAvatarMenuItem Menu(GameObject go, string parameter = "", bool isDefault = false, bool automatic = true, float value = 1f)
        {
            var item = go.AddComponent<ModularAvatarMenuItem>();
            item.PortableControl.Type = PortableControlType.Toggle;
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

        private static void Toggle(GameObject go, GameObject target, bool active, bool inverted = false)
        {
            var toggle = go.AddComponent<ModularAvatarObjectToggle>();
            toggle.Objects.Add(new ToggledObject { Object = Ref(target), Active = active });
            toggle.Inverted = inverted;
        }

        private static void Shape(GameObject go, SkinnedMeshRenderer target, string shape, ShapeChangeType type, float value = 0f)
        {
            var changer = go.AddComponent<ModularAvatarShapeChanger>();
            changer.Shapes.Add(new ChangedShape { Object = Ref(target.gameObject), ShapeName = shape, ChangeType = type, Value = value });
        }

        private SkinnedMeshRenderer Grid(GameObject parent, string name, Material[] materials = null)
        {
            var go = Child(parent, name);
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            const int cells = 6;
            var vertices = new List<Vector3>();
            for (var y = 0; y <= cells; y++)
            for (var x = 0; x <= cells; x++)
                vertices.Add(new Vector3(x / (float)cells - 0.5f, y / (float)cells - 0.5f, 0f));
            var triangles = new List<int>();
            for (var y = 0; y < cells; y++)
            for (var x = 0; x < cells; x++)
            {
                var i = y * (cells + 1) + x;
                triangles.AddRange(new[] { i, i + cells + 1, i + 1, i + 1, i + cells + 1, i + cells + 2 });
            }
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = vertices.Select(_ => new BoneWeight { weight0 = 1f }).ToArray();
            mesh.bindposes = new[] { Matrix4x4.identity };
            mesh.AddBlendShapeFrame("Left", 100f, vertices.Select(v => v.x < -0.001f ? new Vector3(0, 0, 0.1f) : Vector3.zero).ToArray(), null, null);
            mesh.AddBlendShapeFrame("Size", 100f, vertices.Select(_ => new Vector3(0, 0, 0.05f)).ToArray(), null, null);
            mesh.RecalculateBounds();
            _toDestroy.Add(mesh);
            var smr = go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            smr.bones = new[] { go.transform };
            if (materials != null) smr.sharedMaterials = materials;
            return smr;
        }

        private Material NewMaterial(string name)
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = name };
            _toDestroy.Add(material);
            return material;
        }

        /// Converts the avatar (as the NDMF plugin does), then activates it. activeDuringConversion: as in Test in Editor, where NDMF runs
        /// in play mode on an active avatar, so a component added by the converter runs Awake before its fields are set.
        private void ConvertAndStart(bool activeDuringConversion = false)
        {
            if (activeDuringConversion) _avatar.SetActive(true);
            var assembly = AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "HVR.Basis.NDMF.ModularAvatar");
            var type = assembly.GetType("HVR.Basis.NDMF.ModularAvatar.MAReactiveConverter", true);
            var converter = System.Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null,
                new object[] { _avatar, null }, null);
            type.GetMethod("Convert").Invoke(converter, null);

            // No network in tests.
            var networking = _avatar.transform.Find("HVR.Networking");
            if (networking != null) Object.DestroyImmediate(networking.gameObject);
            foreach (var control in _avatar.GetComponentsInChildren<HVRVixxyControl>(true)) control.networked = false;

            _avatar.SetActive(true);
            // Outside of an avatar, a control initializes in Awake (on an avatar, HVRAvatarComms initializes them all, inactive ones included).
            // The generated controls that matter are on objects that are always active.
            Frame();
        }

        private static void Frame()
        {
            foreach (var orchestrator in Object.FindObjectsByType<HVRVixxyOrchestrator>(FindObjectsInactive.Exclude)) orchestrator.SimulateTick();
            BasisLayeredControl.SimulateAll();
            HVRCommsUpdateDriver.SimulateComponentConditions();
        }

        /// What the menu does: sets the parameter, then one frame.
        private static void Set(string parameter, float value)
        {
            AcquisitionService.SceneInstance.Submit(HVRAddress.AddressToId(parameter), value);
            Frame();
        }

        private const string AutoHat = "__MA/AutoParam/Hat";

        // ---------- tests ----------

        [Test]
        public void ShapeChangerOnAToggledCostume_ConvertedWhileActive_FollowsTheCostume()
        {
            // Salt's hoodie: the menu hides the costume; a Shape Changer on the costume shrinks the body under it while it is shown.
            var item = Child(_avatar, "Costume: Hoodie");
            Menu(item, "Hoodie");
            var body = Grid(_avatar, "Body");
            var hoodie = Grid(_avatar, "Costume_Hoodie");
            Toggle(item, hoodie.gameObject, false);
            Shape(hoodie.gameObject, body, "Size", ShapeChangeType.Set, 100f);
            ConvertAndStart(activeDuringConversion: true);
            var size = body.sharedMesh.GetBlendShapeIndex("Size");
            Assert.IsTrue(hoodie.gameObject.activeInHierarchy);
            Assert.AreEqual(100f, body.GetBlendShapeWeight(size), "shown at start: the body is shrunk");

            Set("Hoodie", 1f);
            Assert.IsFalse(hoodie.gameObject.activeInHierarchy);
            Assert.AreEqual(0f, body.GetBlendShapeWeight(size), "hidden: back to the scene value");

            Set("Hoodie", 0f);
            Assert.IsTrue(hoodie.gameObject.activeInHierarchy);
            Assert.AreEqual(100f, body.GetBlendShapeWeight(size));
        }

        [Test]
        public void MenuToggle_ShowsAndHides()
        {
            var item = Child(_avatar, "Hat");
            Menu(item);
            var hat = Child(_avatar, "HatMesh", false);
            Toggle(item, hat, true);

            ConvertAndStart();
            Assert.IsFalse(hat.activeSelf);
            Set(AutoHat, 1f);
            Assert.IsTrue(hat.activeSelf);
            Set(AutoHat, 0f);
            Assert.IsFalse(hat.activeSelf);
        }

        [Test]
        public void DefaultOnToggle_IsOnAtStart()
        {
            var item = Child(_avatar, "Hat");
            Menu(item, isDefault: true);
            var hat = Child(_avatar, "HatMesh", false);
            Toggle(item, hat, true);

            ConvertAndStart();
            Assert.IsTrue(hat.activeSelf);
            Set(AutoHat, 0f);
            Assert.IsFalse(hat.activeSelf);
        }

        [Test]
        public void InvertedToggle()
        {
            var item = Child(_avatar, "Hat");
            Menu(item);
            var hair = Child(_avatar, "Hair");
            Toggle(item, hair, false, inverted: true); // "not selected: hide the hair"

            ConvertAndStart();
            Assert.IsFalse(hair.activeSelf);
            Set(AutoHat, 1f);
            Assert.IsTrue(hair.activeSelf);
        }

        [Test]
        public void RadioGroup_ExactlyTheSelectedOutfit()
        {
            var outfits = new[] { "Casual", "Formal", "Sport" }.Select(n =>
            {
                var item = Child(_avatar, n);
                Menu(item, "Outfit", isDefault: n == "Casual");
                var mesh = Child(_avatar, n + "Mesh", false);
                Toggle(item, mesh, true);
                return mesh;
            }).ToArray();

            ConvertAndStart();
            // Casual is the default (value 0), Formal 1, Sport 2.
            CollectionAssert.AreEqual(new[] { true, false, false }, outfits.Select(o => o.activeSelf));
            Set("Outfit", 2f);
            CollectionAssert.AreEqual(new[] { false, false, true }, outfits.Select(o => o.activeSelf));
            Set("Outfit", 1f);
            CollectionAssert.AreEqual(new[] { false, true, false }, outfits.Select(o => o.activeSelf));
        }

        [Test]
        public void LastComponentInHierarchyWins_EarlierOneShowsThroughWhenItIsOff()
        {
            var target = Child(_avatar, "Target");
            var hide = Child(_avatar, "Hide");
            Menu(hide);
            Toggle(hide, target, false);
            var show = Child(_avatar, "Show");
            Menu(show);
            Toggle(show, target, true);

            ConvertAndStart();
            Assert.IsTrue(target.activeSelf, "neither: authored state");
            Set("__MA/AutoParam/Hide", 1f);
            Assert.IsFalse(target.activeSelf);
            Set("__MA/AutoParam/Show", 1f);
            Assert.IsTrue(target.activeSelf, "both: the later one wins");
            Set("__MA/AutoParam/Show", 0f);
            Assert.IsFalse(target.activeSelf, "the earlier one again");
        }

        [Test]
        public void ChainedToggle_SettlesInTheSameFrame()
        {
            var item = Child(_avatar, "Jacket");
            Menu(item);
            var jacket = Child(_avatar, "JacketMesh", false);
            Toggle(item, jacket, true);
            var shirt = Child(_avatar, "Shirt");
            Toggle(jacket, shirt, false);

            ConvertAndStart();
            Assert.IsTrue(shirt.activeSelf);
            Set("__MA/AutoParam/Jacket", 1f);
            Assert.IsTrue(jacket.activeSelf);
            Assert.IsFalse(shirt.activeSelf, "hidden in the same frame");
            Set("__MA/AutoParam/Jacket", 0f);
            Assert.IsTrue(shirt.activeSelf);
        }

        [Test]
        public void MenuInsideAToggledObject_NeedsBoth()
        {
            var a = Child(_avatar, "A");
            Menu(a);
            var holder = Child(_avatar, "Holder", false);
            Toggle(a, holder, true);
            var b = Child(holder, "B");
            Menu(b);
            var target = Child(_avatar, "Target");
            Toggle(b, target, false);

            ConvertAndStart();
            // Outside of an avatar, the controls and menu items under Holder initialize when it first becomes active, and the menu
            // item then restores B's remembered value (on an avatar this happens at load): show Holder once before using B.
            Set("__MA/AutoParam/A", 1f);
            Set("__MA/AutoParam/A", 0f);
            Assert.IsTrue(target.activeSelf);
            Set("__MA/AutoParam/B", 1f);
            Assert.IsTrue(target.activeSelf, "B alone: its holder is off");
            Set("__MA/AutoParam/A", 1f);
            Assert.IsFalse(target.activeSelf, "A and B");
            Set("__MA/AutoParam/B", 0f);
            Assert.IsTrue(target.activeSelf, "A alone");
            Set("__MA/AutoParam/B", 1f);
            Assert.IsFalse(target.activeSelf, "A and B again");
            Set("__MA/AutoParam/A", 0f);
            Assert.IsTrue(target.activeSelf, "B alone again");
        }

        [Test]
        public void ShapeChangerSet_SetsTheBlendShape()
        {
            var body = Grid(_avatar, "Body");
            var item = Child(_avatar, "Hat");
            Menu(item);
            Shape(item, body, "Size", ShapeChangeType.Set, 80f);
            var index = body.sharedMesh.GetBlendShapeIndex("Size");

            ConvertAndStart();
            Assert.AreEqual(0f, body.GetBlendShapeWeight(index), 1e-3f);
            Set(AutoHat, 1f);
            Assert.AreEqual(80f, body.GetBlendShapeWeight(index), 1e-3f);
            Set(AutoHat, 0f);
            Assert.AreEqual(0f, body.GetBlendShapeWeight(index), 1e-3f);
        }

        [Test]
        public void MaterialSetter_SwapsTheSlot()
        {
            var a = NewMaterial("A");
            var red = NewMaterial("Red");
            var body = Grid(_avatar, "Body", new[] { a });
            var item = Child(_avatar, "Hat");
            Menu(item);
            var setter = item.AddComponent<ModularAvatarMaterialSetter>();
            setter.Objects.Add(new MaterialSwitchObject { Object = Ref(body.gameObject), MaterialIndex = 0, Material = red });

            ConvertAndStart();
            // LayeredControl puts its own per-renderer instance of the material in the slot ("A (Instance)").
            StringAssert.StartsWith("A", body.sharedMaterials[0].name);
            Set(AutoHat, 1f);
            StringAssert.StartsWith("Red", body.sharedMaterials[0].name);
            Set(AutoHat, 0f);
            StringAssert.StartsWith("A", body.sharedMaterials[0].name);
        }

        [Test]
        public void ShapeDelete_HidesTheRegion_ALaterSetShowsItAgain()
        {
            var body = Grid(_avatar, "Body");
            var del = Child(_avatar, "Delete");
            Menu(del);
            Shape(del, body, "Left", ShapeChangeType.Delete);
            var set = Child(_avatar, "Set");
            Menu(set);
            Shape(set, body, "Left", ShapeChangeType.Set, 30f);

            ConvertAndStart();
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            Assert.NotNull(regions);
            var index = regions.IndexOfRegion("Delete Left");
            Assert.IsTrue(regions.regionVisible[index]);
            Set("__MA/AutoParam/Delete", 1f);
            Assert.IsFalse(regions.regionVisible[index], "deleted");
            Set("__MA/AutoParam/Set", 1f);
            Assert.IsTrue(regions.regionVisible[index], "a later Set of the same shape cancels the delete");
            Set("__MA/AutoParam/Set", 0f);
            Assert.IsFalse(regions.regionVisible[index]);
            Set("__MA/AutoParam/Delete", 0f);
            Assert.IsTrue(regions.regionVisible[index]);
        }

        [Test]
        public void MeshCutterUnderAToggledObject_FollowsIt()
        {
            var body = Grid(_avatar, "Body");
            var item = Child(_avatar, "Hat");
            Menu(item);
            var hat = Child(_avatar, "HatMesh", false);
            Toggle(item, hat, true);
            var cutterGo = Child(hat, "Cut hair");
            var cutter = cutterGo.AddComponent<ModularAvatarMeshCutter>();
            cutter.Object = Ref(body.gameObject);
            var filter = cutterGo.AddComponent<nadena.dev.modular_avatar.core.vertex_filters.VertexFilterByAxisComponent>();
            filter.Center = Vector3.zero;
            filter.Axis = Vector3.up;

            ConvertAndStart();
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            var index = regions.IndexOfRegion("Cut Cut hair");
            Assert.GreaterOrEqual(index, 0);
            Assert.IsTrue(regions.regionVisible[index]);
            Set(AutoHat, 1f);
            Assert.IsFalse(regions.regionVisible[index], "the hat is on: the cut applies");
            Set(AutoHat, 0f);
            Assert.IsTrue(regions.regionVisible[index]);
        }
    }
}
