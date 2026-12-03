using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Basis.Scripts.BasisSdk.MeshRegions;
using Basis.Scripts.BasisSdk;
using HVR.Basis.Comms;
using HVR.Vixxy;
using nadena.dev.modular_avatar.core;
using nadena.dev.modular_avatar.core.vertex_filters;
using nadena.dev.ndmf;
using NUnit.Framework;
using UnityEngine;

namespace HVR.Basis.NDMF.ModularAvatar.Tests
{
    /// What the converter generates from Modular Avatar components (structure, build-time changes, mesh parity with Modular Avatar).
    /// Runtime behaviour is in the play mode tests (HVR.Basis.NDMF.ModularAvatar.PlayTests).
    public class MAReactiveConversionTests
    {
        private MAFixture _f;

        [SetUp] public void SetUp() => _f = new MAFixture();
        [TearDown] public void TearDown() => _f.TearDown();

        private static MAReactiveConverter Convert(GameObject avatar)
        {
            var converter = new MAReactiveConverter(avatar);
            converter.Convert();
            return converter;
        }

        private static HVRVixxyControl[] GeneratedControlsInOrder(GameObject avatar)
        {
            var container = avatar.transform.Find(MAReactiveConverter.ContainerName);
            return Enumerable.Range(0, container.childCount)
                .Select(i => container.GetChild(i))
                .Where(t => t.name.StartsWith("MA "))
                .Select(t => t.GetComponent<HVRVixxyControl>())
                .Where(c => c != null)
                .ToArray();
        }

        // ---------- menu parameters (port of ParameterAssignerPass) ----------

        [Test]
        public void SingleAutomaticToggle_NotDefault_GetsValue1_Default0()
        {
            var avatar = _f.Avatar();
            var item = MAFixture.Child(avatar, "Hat");
            MAFixture.Toggle(item);
            MAFixture.ObjectToggle(item, MAFixture.Child(avatar, "HatMesh"), true);

            var c = Convert(avatar);

            var param = c.Parameters["__MA/AutoParam/Hat"];
            Assert.AreEqual(0f, param.DefaultValue);
            Assert.AreEqual(1f, param.Values.Values.Single());
            CollectionAssert.AreEqual(new[] { 0f, 1f }, param.ChoiceValues());
        }

        [Test]
        public void SingleAutomaticToggle_Default_GetsValue1_Default1()
        {
            var avatar = _f.Avatar();
            var item = MAFixture.Child(avatar, "Hat");
            MAFixture.Toggle(item, isDefault: true);
            MAFixture.ObjectToggle(item, MAFixture.Child(avatar, "HatMesh"), true);

            var param = Convert(avatar).Parameters["__MA/AutoParam/Hat"];
            Assert.AreEqual(1f, param.DefaultValue);
            Assert.AreEqual(1f, param.Values.Values.Single());
        }

        [Test]
        public void RadioGroup_AutomaticValues_DefaultItemGetsTheDefault_OthersCountFrom1()
        {
            var avatar = _f.Avatar();
            var items = new[] { "A", "B", "C" }.Select(n => MAFixture.Toggle(MAFixture.Child(avatar, n), "Outfit")).ToArray();
            items[1].isDefault = true;

            var param = Convert(avatar).Parameters["Outfit"];
            // No explicit default: the first unused value (0) is the default, the default item takes it, the others count from 1.
            Assert.AreEqual(0f, param.DefaultValue);
            Assert.AreEqual(1f, param.Values[items[0]]);
            Assert.AreEqual(0f, param.Values[items[1]]);
            Assert.AreEqual(2f, param.Values[items[2]]);
        }

        [Test]
        public void ExplicitValues_AreKept_AndTheDefaultComesFromTheDefaultItem()
        {
            var avatar = _f.Avatar();
            var a = MAFixture.Toggle(MAFixture.Child(avatar, "A"), "Mode", automatic: false, value: 3f);
            var b = MAFixture.Toggle(MAFixture.Child(avatar, "B"), "Mode", automatic: false, value: 5f, isDefault: true);

            var param = Convert(avatar).Parameters["Mode"];
            Assert.AreEqual(5f, param.DefaultValue);
            Assert.AreEqual(3f, param.Values[a]);
            Assert.AreEqual(5f, param.Values[b]);
            CollectionAssert.AreEqual(new[] { 0f, 3f, 5f }, param.ChoiceValues());
        }

        [Test]
        public void ToggleWithNoParameterAndNoReactiveComponent_GetsNoParameter()
        {
            var avatar = _f.Avatar();
            MAFixture.Toggle(MAFixture.Child(avatar, "Nothing"));
            Assert.AreEqual(0, Convert(avatar).Parameters.Count);
        }

        // ---------- menu controls ----------

        [Test]
        public void MenuToggle_CreatesAControlAndAMenuItem_OnTheMenuItemObject_WithAStableAddress()
        {
            var avatar = _f.Avatar();
            var item = MAFixture.Child(avatar, "Hat");
            var mami = MAFixture.Toggle(item);
            mami.isSaved = false;
            mami.isSynced = true;
            MAFixture.ObjectToggle(item, MAFixture.Child(avatar, "HatMesh"), true);

            Convert(avatar);

            var control = item.GetComponent<HVRVixxyControl>();
            var menuItem = item.GetComponent<HVRVixxyMenuItem>();
            Assert.NotNull(control);
            Assert.NotNull(menuItem);
            Assert.AreSame(control, menuItem.control);
            Assert.AreEqual("__MA/AutoParam/Hat", control.address.path);
            Assert.IsTrue(control.networked);
            Assert.AreEqual(HVRVixxyRememberScope.DoNotRemember, menuItem.remember);
            Assert.AreEqual("Hat", menuItem.title);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, control.choices.Select(ch => ch.value).ToArray());
        }

        [Test]
        public void RadioGroup_OneControlWithAChoicePerItem_OnTheFirstItem()
        {
            var avatar = _f.Avatar();
            var menu = MAFixture.Child(avatar, "Outfits");
            MAFixture.Toggle(menu, type: PortableControlType.SubMenu);
            var a = MAFixture.Child(menu, "Casual");
            var b = MAFixture.Child(menu, "Formal");
            MAFixture.Toggle(a, "Outfit");
            MAFixture.Toggle(b, "Outfit");

            Convert(avatar);

            var control = a.GetComponent<HVRVixxyControl>();
            Assert.NotNull(control);
            Assert.IsNull(b.GetComponent<HVRVixxyControl>());
            CollectionAssert.AreEqual(new[] { "OFF", "Casual", "Formal" }, control.choices.Select(ch => ch.title).ToArray());
            Assert.AreEqual("Outfits", a.GetComponent<HVRVixxyMenuItem>().title, "items of one sub-menu: the row is titled by the sub-menu");
        }

        [TestCase(SubmenuSource.Children)]
        [TestCase(SubmenuSource.MenuAsset)]
        public void SubMenu_BecomesAMenuItemWithNoControl(SubmenuSource source)
        {
            var avatar = _f.Avatar();
            var menu = MAFixture.Child(avatar, "Accessories");
            MAFixture.Toggle(menu, type: PortableControlType.SubMenu).MenuSource = source;

            Convert(avatar);

            var menuItem = menu.GetComponent<HVRVixxyMenuItem>();
            Assert.NotNull(menuItem);
            Assert.IsNull(menuItem.control);
            Assert.IsNull(menu.GetComponent<HVRVixxyControl>());
        }

        [Test]
        public void RadialPuppet_BecomesASlider_OnItsParameter()
        {
            var avatar = _f.Avatar();
            var go = MAFixture.Child(avatar, "Hue");
            var mami = MAFixture.Toggle(go, type: PortableControlType.RadialPuppet);
            mami.PortableControl.SubParameters = ImmutableList.Create("HueShift");

            Convert(avatar);

            var control = go.GetComponent<HVRVixxyControl>();
            Assert.AreEqual("HueShift", control.address.path);
            Assert.AreEqual(HVRVixxyControlPresentation.Slider, go.GetComponent<HVRVixxyMenuItem>().presentation);
        }

        [Test]
        public void Button_IsAToggle_WithNoWarning()
        {
            var avatar = _f.Avatar();
            var go = MAFixture.Child(avatar, "Wave");
            MAFixture.Toggle(go, type: PortableControlType.Button);
            MAFixture.ObjectToggle(go, MAFixture.Child(avatar, "Hand"), true);

            var c = Convert(avatar);
            Assert.NotNull(go.GetComponent<HVRVixxyMenuItem>());
            Assert.IsEmpty(c.Report.Messages.Where(m => m.Severity != MAReactiveSeverity.Information));
        }

        [Test]
        public void AxisPuppet_IsLeftOut_WithAWarning()
        {
            var avatar = _f.Avatar();
            var go = MAFixture.Child(avatar, "Pad");
            MAFixture.Toggle(go, type: PortableControlType.TwoAxisPuppet);

            var c = Convert(avatar);
            Assert.IsNull(go.GetComponent<HVRVixxyMenuItem>());
            Assert.IsTrue(c.Report.Messages.Any(m => m.Key == "axis-puppet"));
        }

        // ---------- object toggles ----------

        [Test]
        public void AlwaysActiveObjectToggle_IsAppliedAtBuild_WithNoControl_AndTheComponentIsRemoved()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Underwear");
            var toggle = MAFixture.ObjectToggle(MAFixture.Child(avatar, "Outfit"), target, false);

            var c = Convert(avatar);

            Assert.IsFalse(target.activeSelf);
            Assert.IsEmpty(c.GeneratedControls);
            Assert.IsTrue(toggle == null, "the Modular Avatar component is removed");
        }

        [Test]
        public void ObjectToggleUnderAnInactiveObject_NeverApplies()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Underwear");
            var holder = MAFixture.Child(avatar, "Outfit", false);
            MAFixture.ObjectToggle(holder, target, false);

            var c = Convert(avatar);
            Assert.IsTrue(target.activeSelf);
            Assert.IsEmpty(c.GeneratedControls);
        }

        [Test]
        public void InvertedObjectToggleUnderAnInactiveObject_AlwaysApplies()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Underwear");
            var holder = MAFixture.Child(avatar, "Outfit", false);
            MAFixture.ObjectToggle(holder, target, false, inverted: true);

            Convert(avatar);
            Assert.IsFalse(target.activeSelf);
        }

        [Test]
        public void MenuObjectToggle_ListensToTheMenuAddress_OffChoiceIsTransparent()
        {
            var avatar = _f.Avatar();
            var item = MAFixture.Child(avatar, "Hat");
            MAFixture.Toggle(item);
            var target = MAFixture.Child(avatar, "HatMesh", false);
            MAFixture.ObjectToggle(item, target, true);

            var c = Convert(avatar);

            var control = c.GeneratedControls.Single();
            Assert.AreEqual(MAReactiveConverter.ContainerName, control.transform.parent.name, "generated controls are in the container");
            Assert.AreSame(avatar.transform, control.transform.parent.parent);
            Assert.AreEqual(0, control.transform.parent.GetSiblingIndex(), "the container is the first child of the avatar root");
            Assert.AreEqual(0, control.transform.GetSiblingIndex(), "and the controls are its first children");
            Assert.AreEqual("__MA/AutoParam/Hat", control.address.path);
            Assert.IsFalse(control.networked);
            Assert.AreEqual(HVRVixxyTransitionMode.None, control.transition);
            var activation = control.activations.Single();
            Assert.AreSame(target.transform, activation.component);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, activation.opacities);
            CollectionAssert.AreEqual(new[] { true, true }, activation.choices);
            Assert.IsNull(control.GetComponent<HVRComponentCondition>());
        }

        [Test]
        public void InvertedMenuObjectToggle_HasItsOpacitiesSwapped()
        {
            var avatar = _f.Avatar();
            var item = MAFixture.Child(avatar, "Hat");
            MAFixture.Toggle(item);
            MAFixture.ObjectToggle(item, MAFixture.Child(avatar, "HatMesh"), false, inverted: true);

            var activation = Convert(avatar).GeneratedControls.Single().activations.Single();
            CollectionAssert.AreEqual(new[] { 1f, 0f }, activation.opacities);
        }

        [Test]
        public void LaterComponentInHierarchy_IsTheEarlierGeneratedControl()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Target");
            var first = MAFixture.Child(avatar, "First");
            var second = MAFixture.Child(avatar, "Second");
            MAFixture.Toggle(first);
            MAFixture.Toggle(second);
            var a = MAFixture.ObjectToggle(first, target, false);
            var b = MAFixture.ObjectToggle(second, target, true);

            var c = Convert(avatar);
            var ordered = GeneratedControlsInOrder(avatar);
            Assert.AreEqual(2, ordered.Length);
            Assert.AreEqual("MA Second (Object Toggle)", ordered[0].name);
            Assert.AreEqual("MA First (Object Toggle)", ordered[1].name);
        }

        [Test]
        public void LaterAlwaysActiveRule_MasksEarlierDynamicOnes()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Target");
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ObjectToggle(menu, target, false);                          // dynamic, earlier
            MAFixture.ObjectToggle(MAFixture.Child(avatar, "Always"), target, false); // always active, later

            var c = Convert(avatar);
            Assert.IsEmpty(c.GeneratedControls);
            Assert.IsFalse(target.activeSelf);
        }

        [Test]
        public void EarlierAlwaysActiveRule_IsTheBuildState_AndLaterDynamicRulesStay()
        {
            var avatar = _f.Avatar();
            var target = MAFixture.Child(avatar, "Target");
            MAFixture.ObjectToggle(MAFixture.Child(avatar, "Always"), target, false);
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ObjectToggle(menu, target, true);

            var c = Convert(avatar);
            Assert.IsFalse(target.activeSelf, "the always-active rule is applied at build time");
            Assert.AreEqual(1, c.GeneratedControls.Count);
        }

        [Test]
        public void ChainedToggle_DependsOnItsObject_ThroughAComponentCondition()
        {
            var avatar = _f.Avatar();
            var menu = MAFixture.Child(avatar, "Jacket");
            MAFixture.Toggle(menu);
            var jacket = MAFixture.Child(avatar, "JacketMesh", false);
            MAFixture.ObjectToggle(menu, jacket, true);
            var shirt = MAFixture.Child(avatar, "Shirt");
            MAFixture.ObjectToggle(jacket, shirt, false); // the jacket hides the shirt

            var c = Convert(avatar);

            Assert.IsTrue(c.DynamicObjects.Contains(jacket));
            var shirtControl = c.GeneratedControls.Single(g => g.activations.Any(a => a.component == shirt.transform));
            var visibility = shirtControl.GetComponent<HVRComponentCondition>();
            Assert.NotNull(visibility);
            var priority = visibility.priorities.Single();
            CollectionAssert.AreEqual(new Component[] { jacket.transform }, priority.subjects, "a Transform: only whether the GameObject is active counts");
            Assert.AreEqual(HVRComponentConditionCheck.AreAllEnabled, priority.condition);
            Assert.AreEqual(1f, priority.output);
            Assert.AreEqual(HVRComponentConditionEffect.OverrideValue, visibility.fallbackEffect);
            Assert.AreEqual(0f, visibility.fallbackOutput);
        }

        [Test]
        public void MenuAndObjectCondition_UsesAProxyForTheMenu()
        {
            var avatar = _f.Avatar();
            var menuA = MAFixture.Child(avatar, "A");
            MAFixture.Toggle(menuA);
            var holder = MAFixture.Child(avatar, "Holder", false);
            MAFixture.ObjectToggle(menuA, holder, true);
            var menuB = MAFixture.Child(holder, "B");
            MAFixture.Toggle(menuB);
            var target = MAFixture.Child(avatar, "Target");
            MAFixture.ObjectToggle(menuB, target, false);

            var c = Convert(avatar);

            var control = c.GeneratedControls.Single(g => g.activations.Any(a => a.component == target.transform));
            var subjects = control.GetComponent<HVRComponentCondition>().priorities.Single().subjects;
            Assert.AreEqual(2, subjects.Length);
            Assert.AreSame(menuB.transform, subjects[0]);
            var proxy = subjects[1].gameObject;
            Assert.IsFalse(proxy.activeSelf, "the menu B is off by default");
            var proxyControl = proxy.transform.parent.Find(proxy.name + " (driver)").GetComponent<HVRVixxyControl>();
            Assert.AreSame(proxy.transform, proxyControl.activations.Single().component);
            Assert.AreEqual("__MA/AutoParam/B", proxyControl.address.path);
            CollectionAssert.AreEqual(new[] { false, true }, proxyControl.activations.Single().choices);
            var proxyHolder = proxy.transform.parent;
            Assert.AreEqual(MAReactiveConverter.ContainerName, proxyHolder.parent.name, "the menu condition proxies are in the container too");
            Assert.AreEqual(proxyHolder.parent.childCount - 1, proxyHolder.GetSiblingIndex(), "after the generated controls");
        }

        [Test]
        public void ToggleLoop_IsReported()
        {
            var avatar = _f.Avatar();
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            var a = MAFixture.Child(avatar, "A");
            var b = MAFixture.Child(avatar, "B");
            MAFixture.ObjectToggle(menu, a, true);
            MAFixture.ObjectToggle(a, b, false);
            MAFixture.ObjectToggle(b, a, false);

            var c = Convert(avatar);
            Assert.IsTrue(c.Report.Messages.Any(m => m.Key == "cycle"));
        }

        [Test]
        public void ObjectToggledByAnExistingVixxyControl_IsDynamic()
        {
            var avatar = _f.Avatar();
            var holder = MAFixture.Child(avatar, "Holder");
            var vixxy = MAFixture.Child(avatar, "Hand authored").AddComponent<HVRVixxyControl>();
            vixxy.activations = new[] { new HVRVixxyActivation { component = holder.transform, choices = new[] { false, true } } };
            var target = MAFixture.Child(avatar, "Target");
            MAFixture.ObjectToggle(holder, target, false);

            var c = Convert(avatar);
            Assert.IsTrue(c.DynamicObjects.Contains(holder));
            Assert.AreEqual(1, c.GeneratedControls.Count);
            Assert.IsTrue(target.activeSelf, "not applied at build time");
        }

        // ---------- shape changers, blendshape sync, materials ----------

        [Test]
        public void ShapeChangerSet_Dynamic_IsABlendShapeProperty_AlwaysActive_IsBaked()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ShapeChanger(menu, body, "Left", ShapeChangeType.Set, 40f);
            MAFixture.ShapeChanger(MAFixture.Child(avatar, "Always"), body, "Size", ShapeChangeType.Set, 70f);

            var c = Convert(avatar);

            Assert.AreEqual(70f, body.GetBlendShapeWeight(body.sharedMesh.GetBlendShapeIndex("Size")));
            var property = (HVRVixxyPropertyFloat)c.GeneratedControls.Single().subjects.Single().properties.Single();
            Assert.AreEqual(HVRVixxyPropertyVariant.BlendShape, property.variant);
            Assert.AreEqual("Left", property.propertyName);
            Assert.AreEqual(typeof(SkinnedMeshRenderer).FullName, property.fullClassName);
            CollectionAssert.AreEqual(new[] { 40f, 40f }, property.choices);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, property.opacities);
        }

        [Test]
        public void BlendshapeSync_PropagatesSetValues()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            var shirt = _f.GridRenderer(avatar, "Shirt");
            var sync = shirt.gameObject.AddComponent<ModularAvatarBlendshapeSync>();
            sync.Bindings.Add(new BlendshapeBinding { ReferenceMesh = MAFixture.Ref(body.gameObject), Blendshape = "Size", LocalBlendshape = "" });
            MAFixture.ShapeChanger(MAFixture.Child(avatar, "Always"), body, "Size", ShapeChangeType.Set, 60f);

            Convert(avatar);
            Assert.AreEqual(60f, shirt.GetBlendShapeWeight(shirt.sharedMesh.GetBlendShapeIndex("Size")));
        }

        [Test]
        public void MaterialSetter_Dynamic_IsAMaterialSlotProperty_AlwaysActive_IsBaked()
        {
            var avatar = _f.Avatar();
            var a = _f.NewMaterial("A");
            var b = _f.NewMaterial("B");
            var red = _f.NewMaterial("Red");
            var blue = _f.NewMaterial("Blue");
            var body = _f.GridRenderer(avatar, "Body", materials: new[] { a, b });
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.MaterialSetter(menu, body, 1, red);
            MAFixture.MaterialSetter(MAFixture.Child(avatar, "Always"), body, 0, blue);

            var c = Convert(avatar);

            Assert.AreSame(blue, body.sharedMaterials[0]);
            var property = (HVRVixxyPropertyMaterial)c.GeneratedControls.Single().subjects.Single().properties.Single();
            Assert.AreEqual("m_Materials.Array.data[1]", property.propertyName);
            Assert.AreSame(red, property.choices[1]);
        }

        [Test]
        public void MaterialSwap_ResolvesToEverySlotHoldingTheMaterial_UnderItsRoot()
        {
            var avatar = _f.Avatar();
            var a = _f.NewMaterial("A");
            var b = _f.NewMaterial("B");
            var c1 = _f.NewMaterial("Swapped");
            var outfit = MAFixture.Child(avatar, "Outfit");
            var first = _f.GridRenderer(outfit, "First", materials: new[] { a, b });
            var second = _f.GridRenderer(outfit, "Second", materials: new[] { b, a });
            var outside = _f.GridRenderer(avatar, "Outside", materials: new[] { a });
            var swap = MAFixture.Child(avatar, "Swap").AddComponent<ModularAvatarMaterialSwap>();
            swap.Root = MAFixture.Ref(outfit);
            swap.Swaps.Add(new MatSwap { From = a, To = c1 });

            Convert(avatar);
            Assert.AreSame(c1, first.sharedMaterials[0]);
            Assert.AreSame(b, first.sharedMaterials[1]);
            Assert.AreSame(c1, second.sharedMaterials[1]);
            Assert.AreSame(a, outside.sharedMaterials[0], "outside of the swap root");
        }

        // ---------- meshes: parity with Modular Avatar ----------

        [Test]
        public void AlwaysActiveShapeDelete_RemovesTheSameMeshPartsAsModularAvatar()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            var expected = MAInternals.RemoveVertices(body, body.sharedMesh, MAInternals.ShapeSelector("Left", 0.01f));
            _f.ToDestroy.Add(expected);
            MAFixture.ShapeChanger(MAFixture.Child(avatar, "Always"), body, "Left", ShapeChangeType.Delete);

            var c = Convert(avatar);

            Assert.IsNull(body.GetComponent<BasisMeshRegionSelector>());
            Assert.AreEqual(expected.vertexCount, body.sharedMesh.vertexCount);
            CollectionAssert.AreEquivalent(MAInternals.Triangles(expected), MAInternals.Triangles(body.sharedMesh));
            Assert.Less(body.sharedMesh.vertexCount, 81);
            Assert.IsEmpty(c.GeneratedControls);
        }

        [Test]
        public void DynamicShapeDelete_RegionHoldsExactlyTheTrianglesModularAvatarWouldRemove()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            var mesh = body.sharedMesh;
            var all = MAInternals.Triangles(mesh);
            var filtered = MAInternals.FilterPrimitivesOnly(body, mesh, MAInternals.ShapeSelector("Left", 0.01f));
            _f.ToDestroy.Add(filtered);
            var retained = MAInternals.Triangles(filtered);
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ShapeChanger(menu, body, "Left", ShapeChangeType.Delete);

            var c = Convert(avatar);

            Assert.AreSame(mesh, body.sharedMesh, "a mesh with only dynamic regions is not rebuilt");
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            Assert.NotNull(regions);
            CollectionAssert.AreEqual(new[] { "Delete Left" }, regions.data.regionNames);
            CollectionAssert.AreEqual(new[] { true }, regions.regionVisible);
            var inRegion = new HashSet<(int, int, int)>(regions.data.triangles.Select(t => MAInternals.Sorted((int)t.index0, (int)t.index1, (int)t.index2)));
            CollectionAssert.AreEquivalent(all.Except(retained), inRegion);
            Assert.Greater(inRegion.Count, 0);

            var property = (HVRVixxyPropertyBool)c.GeneratedControls.Single().subjects.Single().properties.Single();
            Assert.AreEqual(HVRVixxyPropertyVariant.MeshRegion, property.variant);
            Assert.AreEqual("Delete Left", property.propertyName);
            CollectionAssert.AreEqual(new[] { false, false }, property.choices);
            CollectionAssert.AreEqual(new[] { 0f, 1f }, property.opacities);
        }

        [Test]
        public void DynamicMeshCutter_RegionMatchesModularAvatar()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body", 10);
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            var cutterGo = MAFixture.Child(menu, "Cut");
            MAFixture.AxisCutter(cutterGo, body, new Vector3(0.1f, 0, 0), Vector3.right);
            var mesh = body.sharedMesh;
            var all = MAInternals.Triangles(mesh);
            var filtered = MAInternals.FilterPrimitivesOnly(body, mesh, MAInternals.SelectorFor(cutterGo.GetComponent<VertexFilterByAxisComponent>()));
            _f.ToDestroy.Add(filtered);
            var expected = all.Except(MAInternals.Triangles(filtered)).ToList();

            Convert(avatar);

            var regions = body.GetComponent<BasisMeshRegionSelector>();
            CollectionAssert.AreEqual(new[] { "Cut Cut" }, regions.data.regionNames);
            var inRegion = regions.data.triangles.Select(t => MAInternals.Sorted((int)t.index0, (int)t.index1, (int)t.index2)).ToList();
            CollectionAssert.AreEquivalent(expected, inRegion);
            Assert.Greater(expected.Count, 0);
            Assert.Less(expected.Count, all.Count);
        }

        [Test]
        public void MoreThan32DynamicRegions_OnOneMesh_AreAllKept_AndMatchModularAvatar()
        {
            const int count = 40;
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body", 40);
            var cutters = new List<GameObject>();
            for (var i = 0; i < count; i++)
            {
                var menu = MAFixture.Child(avatar, $"Menu {i}");
                MAFixture.Toggle(menu);
                var cutterGo = MAFixture.Child(menu, $"Cut {i}");
                MAFixture.AxisCutter(cutterGo, body, new Vector3(-0.5f + (i + 0.5f) / 40f, 0, 0), Vector3.right);
                cutters.Add(cutterGo);
            }
            var mesh = body.sharedMesh;
            var all = MAInternals.Triangles(mesh);

            var c = Convert(avatar);

            Assert.IsFalse(c.Report.Messages.Any(m => m.Severity == MAReactiveSeverity.Error), "no error");
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            Assert.NotNull(regions);
            var data = regions.data;
            Assert.AreEqual(count, data.regionNames.Length);
            Assert.AreEqual(count, regions.regionVisible.Length);
            Assert.AreEqual(2, data.MaskWords);
            Assert.AreEqual(data.triangles.Length, data.extraMasks.Length, "one extra word per triangle for regions 32 to 39");
            Assert.IsTrue(data.Validate(mesh.triangles.Length, mesh.vertexCount, out var problem), problem);

            foreach (var i in new[] { 0, 31, 32, 39 })
            {
                var filtered = MAInternals.FilterPrimitivesOnly(body, mesh, MAInternals.SelectorFor(cutters[i].GetComponent<VertexFilterByAxisComponent>()));
                _f.ToDestroy.Add(filtered);
                var expected = all.Except(MAInternals.Triangles(filtered)).ToList();
                var region = data.IndexOfRegion($"Cut Cut {i}");
                Assert.GreaterOrEqual(region, 0, $"region of cutter {i}");
                var inRegion = Enumerable.Range(0, data.triangles.Length).Where(t => data.InRegion(t, region))
                    .Select(t => MAInternals.Sorted((int)data.triangles[t].index0, (int)data.triangles[t].index1, (int)data.triangles[t].index2)).ToList();
                Assert.Greater(expected.Count, 0, $"cutter {i} cuts something");
                CollectionAssert.AreEquivalent(expected, inRegion, $"cutter {i} (region {region})");
            }
        }

        [Test]
        public void AlwaysActiveMeshCutter_RemovesLikeModularAvatar()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body", 10);
            var cutterGo = MAFixture.Child(avatar, "Cut");
            MAFixture.AxisCutter(cutterGo, body, Vector3.zero, Vector3.right);
            var expected = MAInternals.RemoveVertices(body, body.sharedMesh, MAInternals.SelectorFor(cutterGo.GetComponent<VertexFilterByAxisComponent>()));
            _f.ToDestroy.Add(expected);

            Convert(avatar);
            Assert.IsNull(body.GetComponent<BasisMeshRegionSelector>());
            Assert.AreEqual(expected.vertexCount, body.sharedMesh.vertexCount);
            CollectionAssert.AreEquivalent(MAInternals.Triangles(expected), MAInternals.Triangles(body.sharedMesh));
        }

        [Test]
        public void StaticCutAndDynamicRegion_OnTheSameMesh_RegionIsComputedAfterTheCut()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body", 10);
            MAFixture.AxisCutter(MAFixture.Child(avatar, "Always cut"), body, new Vector3(0.3f, 0, 0), Vector3.right); // removes the triangles touching x > 0.3
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ShapeChanger(menu, body, "Left", ShapeChangeType.Delete);
            var original = body.sharedMesh;

            Convert(avatar);

            Assert.AreNotSame(original, body.sharedMesh);
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            Assert.NotNull(regions);
            Assert.IsTrue(regions.data.Validate(body.sharedMesh.triangles.Length, body.sharedMesh.vertexCount, out var problem), problem);
            Assert.Greater(regions.data.triangles.Length, 0);
            foreach (var t in regions.data.triangles)
            {
                // Every region vertex is on the left (the blend shape "Left" moves them).
                var v = body.sharedMesh.vertices;
                Assert.Less(Mathf.Min(v[t.index0].x, Mathf.Min(v[t.index1].x, v[t.index2].x)), 0f);
            }
        }

        [Test]
        public void ShapeDeleteThenLaterShapeSet_TheSetRetainsTheRegion()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            var del = MAFixture.Child(avatar, "Delete");
            MAFixture.Toggle(del);
            MAFixture.ShapeChanger(del, body, "Left", ShapeChangeType.Delete);
            var set = MAFixture.Child(avatar, "Set");
            MAFixture.Toggle(set);
            MAFixture.ShapeChanger(set, body, "Left", ShapeChangeType.Set, 20f);

            var c = Convert(avatar);

            var setControl = c.GeneratedControls.Single(g => g.name.StartsWith("MA Set"));
            var regionProperty = setControl.subjects.Single().properties.OfType<HVRVixxyPropertyBool>().Single();
            CollectionAssert.AreEqual(new[] { true, true }, regionProperty.choices, "an active Set shows the region again");
            Assert.AreEqual(0, setControl.transform.GetSiblingIndex(), "the later component is the earlier control");
        }

        [Test]
        public void ShapeDeleteAlwaysActive_ThenDynamicSet_IsARegionHiddenAtStart()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body");
            MAFixture.ShapeChanger(MAFixture.Child(avatar, "Always delete"), body, "Left", ShapeChangeType.Delete);
            var set = MAFixture.Child(avatar, "Set");
            MAFixture.Toggle(set);
            MAFixture.ShapeChanger(set, body, "Left", ShapeChangeType.Set, 20f);
            var vertexCount = body.sharedMesh.vertexCount;

            Convert(avatar);

            Assert.AreEqual(vertexCount, body.sharedMesh.vertexCount, "not removed: a later rule can show it again");
            var regions = body.GetComponent<BasisMeshRegionSelector>();
            CollectionAssert.AreEqual(new[] { false }, regions.regionVisible);
        }

        [Test]
        public void MeshWithLods_RegionCoversEveryLodLevel()
        {
            var avatar = _f.Avatar();
            var body = _f.GridRenderer(avatar, "Body", 16, lods: true);
            var menu = MAFixture.Child(avatar, "Menu");
            MAFixture.Toggle(menu);
            MAFixture.ShapeChanger(menu, body, "Left", ShapeChangeType.Delete);
            var mesh = body.sharedMesh;
            Assert.Greater(mesh.lodCount, 1, "the fixture has Mesh LODs");

            Convert(avatar);

            var data = body.GetComponent<BasisMeshRegionSelector>().data;
            var indexCount = mesh.triangles.Length; // LOD 0 only
            var totalIndexCount = 0;
            using (var array = Mesh.AcquireReadOnlyMeshData(mesh)) totalIndexCount = array[0].GetIndexData<ushort>().Length;
            Assert.IsTrue(data.Validate(totalIndexCount, mesh.vertexCount, out var problem), problem);
            for (var lod = 1; lod < mesh.lodCount; lod++)
            {
                var range = mesh.GetLod(0, lod);
                var start = (int)(range.indexStart + mesh.GetSubMesh(0).indexStart) / 3;
                var end = start + (int)range.indexCount / 3;
                Assert.IsTrue(data.triangles.Any(t => t.number >= start && t.number < end), $"LOD {lod} has region triangles");
            }
        }

        // ---------- NDMF ----------

        [Test]
        public void ContentPolice_ApprovesBasisMeshRegionSelectorOnAvatars()
        {
            // An SDK component: approved in the SDK's own avatar selector.
            var selector = UnityEditor.AssetDatabase.LoadAssetAtPath<ContentPoliceSelector>("Packages/com.basis.sdk/Settings/AvatarContentPoliceSelector.asset");
            Assert.IsNotNull(selector);
            CollectionAssert.Contains(selector.selectedTypes, typeof(BasisMeshRegionSelector).FullName);
        }


        [Test]
        public void ThroughNDMF_OnTheBasisPlatform_ComponentsAreConverted()
        {
            var avatar = new GameObject("NDMF Avatar");
            _f.ToDestroy.Add(avatar);
            avatar.AddComponent<BasisAvatar>();
            var item = MAFixture.Child(avatar, "Hat");
            MAFixture.Toggle(item);
            var target = MAFixture.Child(avatar, "HatMesh", false);
            MAFixture.ObjectToggle(item, target, true);
            var hidden = MAFixture.Child(avatar, "Hidden");
            hidden.AddComponent<MeshRenderer>(); // Modular Avatar's GC removes empty GameObjects that nothing references
            MAFixture.ObjectToggle(MAFixture.Child(avatar, "Always"), hidden, false);

            var copy = Object.Instantiate(avatar);
            _f.ToDestroy.Add(copy);
            AvatarProcessor.ProcessAvatar(copy, BasisFrameworkPlatform.Instance);

            Assert.IsEmpty(copy.GetComponentsInChildren<ReactiveComponent>(true));
            Assert.IsEmpty(copy.GetComponentsInChildren<ModularAvatarMenuItem>(true), "Modular Avatar removes its own tag components at the end");
            var generated = copy.GetComponentsInChildren<HVRVixxyControl>(true).Where(c => c.name.StartsWith("MA ")).ToList();
            Assert.AreEqual(1, generated.Count);
            var names = string.Join(", ", copy.GetComponentsInChildren<Transform>(true).Select(t => t.name + (t.gameObject.activeSelf ? "" : " (off)")));
            Assert.NotNull(copy.transform.Find("Hidden"), names);
            Assert.IsFalse(copy.transform.Find("Hidden").gameObject.activeSelf);
            Assert.NotNull(copy.transform.Find("Hat").GetComponent<HVRVixxyMenuItem>());
        }
    }
}
