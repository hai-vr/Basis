using System;
using System.Collections.Generic;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Basis.Comms;
using Basis.Scripts.LayeredControl;
using HVR.Vixxy;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Tests
{
    /// Vixxy controls drive their targets through layers of BasisLayeredControl: priority between controls, default state,
    /// activations, material properties without MaterialPropertyBlock, disabling and destroying controls.
    public class VixxyLayeredControlTests
    {
        private readonly List<Object> _toDestroy = new();
        private GameObject _root;
        private GameObject _target;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Root");
            _toDestroy.Add(_root);
            _target = new GameObject("Target");
            _target.transform.SetParent(_root.transform);
            _target.transform.localScale = new Vector3(5f, 5f, 5f);

            // The orchestrator of a scene is created without a variable store (an avatar one gets its own): give it the scene's.
            var orchestrator = VixxySetup.EnsureInitialized(_root.transform, false);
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

        private static HVRVixxyPropertyVector3 Scale(Vector3 off, Vector3 on) => new HVRVixxyPropertyVector3
        {
            fullClassName = typeof(Transform).FullName,
            variant = HVRVixxyPropertyVariant.Standard,
            propertyName = "localScale",
            choices = new[] { off, on }
        };

        /// A scale property with an opacity for each of its two choices.
        private static HVRVixxyPropertyVector3 LayeredScale(Vector3 off, Vector3 on, float offOpacity, float onOpacity)
        {
            var property = Scale(off, on);
            property.opacities = new[] { offOpacity, onOpacity };
            return property;
        }

        private static HVRVixxySubject Subject(GameObject target, params HVRVixxyPropertyBase[] properties) => new HVRVixxySubject
        {
            selection = HVRVixxySelection.Normal,
            targets = new[] { target },
            childrenOf = Array.Empty<GameObject>(),
            exceptions = Array.Empty<GameObject>(),
            properties = new List<HVRVixxyPropertyBase>(properties)
        };

        /// Creates an inactive control GameObject under parent; call Activate to run its Awake.
        private HVRVixxyControl NewControl(string name, Transform parent, params HVRVixxySubject[] subjects)
        {
            var go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent);
            var control = go.AddComponent<HVRVixxyControl>();
            control.networked = false;
            control.subjects = subjects;
            return control;
        }

        private static void Activate(HVRVixxyControl control) => control.gameObject.SetActive(true);

        private static void Tick(HVRVixxyControl control)
        {
            control.orchestrator.SimulateTick();
            BasisLayeredControl.SimulateAll();
        }

        private static void SetValue(HVRVixxyControl control, float value)
        {
            AcquisitionService.SceneInstance.Submit(control.AddressId, value);
            Tick(control);
        }

        private static void AssertScale(float expected, Transform t) => Assert.That(t.localScale.x, Is.EqualTo(expected).Within(1e-4f), $"scale was {t.localScale}");

        // ---------- string properties (string.Format with {0} value, {1} value x 100, {2} position between the choices) ----------

        private Text StringControl(out HVRVixxyControl control, string off, string on, float threshold = 0f)
        {
            var text = _target.AddComponent<Text>();
            var property = new HVRVixxyPropertyString
            {
                fullClassName = typeof(Text).FullName,
                variant = HVRVixxyPropertyVariant.Standard,
                propertyName = "text",
                choices = new[] { off, on },
                threshold = threshold
            };
            control = NewControl("String", _root.transform, Subject(_target, property));
            Activate(control);
            Tick(control);
            return text;
        }

        [Test]
        public void String_FormatsTheValuePercentageAndPosition()
        {
            var text = StringControl(out var control, "off {0}", "{0:0.0} / {1:0}% / {2:0.00}");
            Assert.AreEqual("off 0", text.text);
            SetValue(control, 0.5f);
            Assert.AreEqual("0.5 / 50% / 0.50", text.text);
            SetValue(control, 1f);
            Assert.AreEqual("1.0 / 100% / 1.00", text.text);
            SetValue(control, 0f);
            Assert.AreEqual("off 0", text.text);
        }

        [Test]
        public void String_ThresholdDecidesWhichChoiceIsFormatted()
        {
            var text = StringControl(out var control, "low {0}", "high {0}", 0.75f);
            SetValue(control, 0.5f);
            Assert.AreEqual("low 0.5", text.text, "0.5 is not above the 0.75 threshold");
            SetValue(control, 0.8f);
            Assert.AreEqual("high 0.8", text.text);
            SetValue(control, 1f);
            Assert.AreEqual("high 1", text.text, "1 is always active");
        }

        [Test]
        public void String_WithoutPlaceholders_IsLeftAsIs()
        {
            var text = StringControl(out var control, "Off", "On");
            SetValue(control, 1f);
            Assert.AreEqual("On", text.text);
            SetValue(control, 0f);
            Assert.AreEqual("Off", text.text);
        }

        [Test]
        public void String_UsesTheInvariantCulture()
        {
            var previous = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
                var text = StringControl(out var control, "{0}", "{0}");
                SetValue(control, 0.5f);
                Assert.AreEqual("0.5", text.text, "a comma here would mean the current culture was used");
            }
            finally
            {
                System.Globalization.CultureInfo.CurrentCulture = previous;
            }
        }

        // ---------- tests ----------

        [Test]
        public void DefaultState_IsAppliedAtStart_AndToggleSwitchesBack()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(control);
            Tick(control);
            AssertScale(1f, _target.transform);

            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
            SetValue(control, 0f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void HalfwayValue_Interpolates()
        {
            var control = NewControl("Blend", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            Activate(control);
            Tick(control);
            SetValue(control, 0.5f);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void TwoNonLayeredControls_TheEarliestAlwaysWins_WhateverTheTouchOrder()
        {
            var late = NewControl("B", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            early.transform.SetSiblingIndex(0);
            Activate(late);
            Activate(early);
            Tick(early);
            AssertScale(1f, _target.transform);

            SetValue(late, 1f);
            AssertScale(1f, _target.transform); // a control that is not layered is always opaque, even at its default
            SetValue(early, 1f);
            AssertScale(3f, _target.transform);
            SetValue(late, 0f);
            AssertScale(3f, _target.transform);
            SetValue(early, 0f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void LayeredControl_BeatsANonLayeredOne_EvenWhenLaterInTheHierarchy()
        {
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            // Not all opacities are 1 (the on choice has 0), so this property has the layered priority.
            var late = NewControl("B", _root.transform, Subject(_target, LayeredScale(Vector3.one, Vector3.one * 2f, 1f, 0f)));
            Activate(early);
            Activate(late);
            Tick(early);

            SetValue(early, 1f);
            AssertScale(1f, _target.transform); // the off choice has opacity 1: the layered control decides at its default too
            SetValue(late, 1f);
            AssertScale(3f, _target.transform); // opacity 0: the non-layered control below shows
        }

        [Test]
        public void LayeredControl_AnItemWithAllOpacitiesAt1_HasNormalPriority()
        {
            // All opacities are 1: the property has the priority of a control that is not layered, so the hierarchy order decides.
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            var late = NewControl("B", _root.transform, Subject(_target, LayeredScale(Vector3.one, Vector3.one * 2f, 1f, 1f)));
            Activate(early);
            Activate(late);
            Tick(early);

            SetValue(early, 1f);
            SetValue(late, 1f);
            AssertScale(3f, _target.transform); // the earlier control wins
        }

        [Test]
        public void LayeredControl_PriorityIsDecidedPerItem()
        {
            var other = new GameObject("Other");
            other.transform.SetParent(_root.transform);
            other.transform.localScale = Vector3.one * 5f;
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)), Subject(other, Scale(Vector3.one, Vector3.one * 3f)));
            var late = NewControl("B", _root.transform,
                Subject(_target, LayeredScale(Vector3.one, Vector3.one * 2f, 1f, 1f)), // normal priority: loses to the earlier control
                Subject(other, LayeredScale(Vector3.one, Vector3.one * 2f, 0f, 1f))); // layered priority: beats it
            Activate(early);
            Activate(late);
            Tick(early);

            SetValue(early, 1f);
            SetValue(late, 1f);
            AssertScale(3f, _target.transform);
            AssertScale(2f, other.transform);
        }

        [Test]
        public void LayeredControl_LetsTheLayersBelowThrough_OnlyWhereItsOpacityIsZero()
        {
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            var late = NewControl("B", _root.transform, Subject(_target, LayeredScale(Vector3.one, Vector3.one * 2f, 0f, 1f)));
            Activate(early);
            Activate(late);
            Tick(early);

            SetValue(early, 1f);
            AssertScale(3f, _target.transform);
            SetValue(late, 1f);
            AssertScale(2f, _target.transform);
            SetValue(late, 0f);
            AssertScale(3f, _target.transform);
        }

        [Test]
        public void TwoLayeredControls_KeepTheHierarchyOrderBetweenThem()
        {
            var early = NewControl("A", _root.transform, Subject(_target, LayeredScale(Vector3.one, Vector3.one * 3f, 0f, 1f)));
            var late = NewControl("B", _root.transform, Subject(_target, LayeredScale(Vector3.one, Vector3.one * 2f, 0f, 1f)));
            Activate(early);
            Activate(late);
            Tick(early);

            SetValue(early, 1f);
            SetValue(late, 1f);
            AssertScale(3f, _target.transform);
        }

        [Test]
        public void Layered_AToggleWithOnlyZeroOpacities_IsNotRegistered()
        {
            var control = ToggleControl(0f, 0f);
            Assert.IsNull(control.activations[0].Layer, "no opacity: the toggle does not exist");
        }

        [Test]
        public void Layered_AToggleWithAnOpacity_IsRegistered()
        {
            var control = ToggleControl(0f, 1f);
            Assert.IsNotNull(control.activations[0].Layer);
        }

        private HVRVixxyControl PropertyControl(HVRVixxyPropertyVector3 property)
        {
            var control = NewControl("Property", _root.transform, Subject(_target, property));
            Activate(control);
            Tick(control);
            return control;
        }

        [Test]
        public void Layered_APropertyWithoutOpacity_IsNotRegistered_AndLeftAlone()
        {
            var property = LayeredScale(Vector3.one, Vector3.one * 2f, 0f, 0f);
            var control = PropertyControl(property);
            Assert.IsNull(property.Layers, "no opacity: the property does not exist");
            AssertScale(5f, _target.transform); // the scale the object was authored with
            SetValue(control, 1f);
            AssertScale(5f, _target.transform);
            SetValue(control, 0f);
            AssertScale(5f, _target.transform);
        }

        [Test]
        public void Layered_APropertyWithOpacity_IsApplied()
        {
            var property = LayeredScale(Vector3.one, Vector3.one * 2f, 0f, 1f);
            var control = PropertyControl(property);
            Assert.IsNotNull(property.Layers);
            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
            SetValue(control, 0f);
            // The off choice has no opacity, so it has no value: back to what the object was authored with.
            AssertScale(5f, _target.transform);
        }

        [Test]
        public void Layered_APropertyWithoutAnyOpacityData_IsOpaque()
        {
            // The default opacity is 1: a property without opacity data acts on every choice.
            var property = Scale(Vector3.one, Vector3.one * 2f);
            var control = PropertyControl(property);
            Assert.IsNotNull(property.Layers);
            AssertScale(1f, _target.transform);
            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void Layered_AValueWithoutOpacity_DoesNotTakePartInTheInterpolation()
        {
            // The "off" choice has a value (10) but no opacity: that value does not exist, so it must not pull the blend towards 10.
            var property = LayeredScale(Vector3.one * 10f, Vector3.one * 3f, 0f, 1f);
            var control = PropertyControl(property);
            AssertScale(5f, _target.transform); // At the default, the control does not exist: the object keeps its authored scale.

            SetValue(control, 0.5f);
            // Only the value 3 exists, at half opacity: halfway between the authored 5 and 3. (Blending with the value 10 would give 5.75.)
            AssertScale(4f, _target.transform);
            SetValue(control, 1f);
            AssertScale(3f, _target.transform);
            SetValue(control, 0f);
            AssertScale(5f, _target.transform);
        }

        [Test]
        public void Layered_AValueWithoutOpacity_AtTheOtherEnd_AlsoDoesNotTakePartInTheInterpolation()
        {
            // The "on" choice has no opacity; only the "off" one (value 3) exists.
            var property = LayeredScale(Vector3.one * 3f, Vector3.one * 10f, 1f, 0f);
            var control = PropertyControl(property);
            AssertScale(3f, _target.transform); // At the default the off choice is fully opaque.

            SetValue(control, 0.5f);
            // Only the value 3 exists, at half opacity: halfway between the authored 5 and 3. (Blending with the value 10 would not give 4.)
            AssertScale(4f, _target.transform);
            SetValue(control, 1f);
            AssertScale(5f, _target.transform); // no opacity: the object's own (authored) state
        }

        [Test]
        public void Layered_APropertyBlendsItsOpacityBetweenChoices()
        {
            var property = LayeredScale(Vector3.one, Vector3.one * 3f, 0f, 1f);
            var control = PropertyControl(property);
            SetValue(control, 0.5f);
            // Half way, the control decides half of it: halfway between what the object has (authored scale 5, since the default state
            // has no opacity and so does not exist) and the only value that exists (3).
            AssertScale(4f, _target.transform);
        }

        [Test]
        public void EarlierNonLayeredControl_AtItsDefault_StillMasksALaterOne()
        {
            var early = NewControl("A", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            var late = NewControl("B", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(early);
            Activate(late);
            Tick(early);
            SetValue(late, 1f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void EarlierControl_InTheHierarchyWindow_Wins_DepthFirst()
        {
            var group = new GameObject("Group");
            group.transform.SetParent(_root.transform);
            var deep = NewControl("Deep", group.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            var shallow = NewControl("Shallow", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 3f)));
            group.transform.SetSiblingIndex(0); // the group comes first in the hierarchy: its child wins, even though it is one level deeper
            Activate(deep);
            Activate(shallow);
            Tick(deep);
            SetValue(deep, 1f);
            SetValue(shallow, 1f);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ReturningToDefault_ThenActiveAgain_RestoresTheValues()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(control);
            Tick(control);
            for (var round = 0; round < 3; round++)
            {
                SetValue(control, 1f);
                AssertScale(2f, _target.transform);
                SetValue(control, 0.5f);
                AssertScale(1.5f, _target.transform);
                SetValue(control, 0f);
                AssertScale(1f, _target.transform);
            }
        }

        [Test]
        public void ReturningToDefault_WithADestroyedTarget_DoesNotWarn()
        {
            var other = new GameObject("Other");
            other.transform.SetParent(_root.transform);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            control.subjects[0].targets = new[] { _target, other };
            Activate(control);
            Tick(control);
            SetValue(control, 1f);
            Object.DestroyImmediate(other);
            SetValue(control, 0f); // must not log a warning for the destroyed target
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void Activation_TogglesTheGameObject()
        {
            var control = NewControl("Toggle", _root.transform);
            control.activations = new[]
            {
                new HVRVixxyActivation { component = _target.transform, threshold = ActivationThreshold.Blended, choices = new[] { false, true } }
            };
            Activate(control);
            Tick(control);
            Assert.IsFalse(_target.activeSelf, "default state: off");
            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsFalse(_target.activeSelf);
        }

        private HVRVixxyControl ToggleControl(params float[] opacities)
        {
            var control = NewControl("Toggle", _root.transform);
            control.activations = new[]
            {
                new HVRVixxyActivation { component = _target.transform, threshold = ActivationThreshold.Blended, choices = new[] { false, true }, opacities = opacities }
            };
            Activate(control);
            Tick(control);
            return control;
        }

        [Test]
        public void Layered_AnObjectWithoutOpacity_IsLeftAlone()
        {
            var control = ToggleControl(0f, 0f);
            Assert.IsTrue(_target.activeSelf, "opacity 0: the toggle does not exist, the object keeps the state it was authored with");
            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsTrue(_target.activeSelf);
        }

        [Test]
        public void Layered_AnObjectWithOpacity_IsToggled()
        {
            var control = ToggleControl(0f, 1f);
            Assert.IsTrue(_target.activeSelf, "the off choice has no opacity: at the default the object keeps its authored state");
            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsTrue(_target.activeSelf, "back to the authored state, since the off choice has no state");
        }

        [Test]
        public void Layered_AToggleWithOpacityOnTheOffChoice_IsAppliedAtTheDefaultToo()
        {
            var control = ToggleControl(1f, 1f);
            Assert.IsFalse(_target.activeSelf, "both choices exist: the default state (off) is applied");
            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsFalse(_target.activeSelf);
        }

        [Test]
        public void Layered_WithoutAnyOpacityData_IsOpaque()
        {
            // The default opacity is 1: a toggle without opacity data acts on every choice.
            var control = ToggleControl();
            Assert.IsNotNull(control.activations[0].Layer);
            Assert.IsFalse(_target.activeSelf);
            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsFalse(_target.activeSelf);
        }

        [Test]
        public void DisabledComponent_StillActs()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);
            AssertScale(2f, _target.transform);

            control.enabled = false;
            BasisLayeredControl.SimulateAll();
            AssertScale(2f, _target.transform);

            SetValue(control, 0f);
            AssertScale(1f, _target.transform);
            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void InactiveGameObject_StillActs()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(control);
            Tick(control);
            control.gameObject.SetActive(false);

            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
            SetValue(control, 0f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ControlInsideTheObjectItTurnsOff_CanTurnItBackOn()
        {
            var control = NewControl("Toggle", _target.transform);
            control.activations = new[] { new HVRVixxyActivation { component = _target.transform, threshold = ActivationThreshold.Blended, choices = new[] { false, true } } };
            _target.SetActive(true);
            Activate(control);
            Tick(control);
            Assert.IsFalse(_target.activeSelf, "default state: off");

            SetValue(control, 1f);
            Assert.IsTrue(_target.activeSelf);
            SetValue(control, 0f);
            Assert.IsFalse(_target.activeSelf);
        }

        [Test]
        public void NonZeroDefault_AcceptsZero()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            control.defaultValue = 1f;
            Activate(control);
            Tick(control);
            AssertScale(2f, _target.transform);

            SetValue(control, 0f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void DestroyingAControl_ReleasesItsLayers()
        {
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);
            AssertScale(2f, _target.transform);
            Object.DestroyImmediate(control.gameObject);
            BasisLayeredControl.SimulateAll();
            AssertScale(5f, _target.transform); // no layer left: the object's own (authored) state, Vixxy gives no base value
        }

        [Test]
        public void MaterialProperty_UsesInstances_NotAMaterialPropertyBlock()
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(shader, "URP Lit shader not found");
            var shared = new Material(shader) { name = "SharedMat" };
            _toDestroy.Add(shared);
            var rendererGo = new GameObject("Renderer");
            rendererGo.transform.SetParent(_root.transform);
            rendererGo.AddComponent<MeshFilter>();
            var renderer = rendererGo.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = shared;

            var color = new HVRVixxyPropertyColor
            {
                fullClassName = typeof(MeshRenderer).FullName,
                variant = HVRVixxyPropertyVariant.MaterialProperty,
                propertyName = "_BaseColor",
                choices = new[] { Color.white, Color.red },
                interpolation = HVRVixxyPropertyColorInterpolation.Unity
            };
            var control = NewControl("Color", _root.transform, Subject(rendererGo, color));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);

            Assert.AreEqual(Color.red, renderer.material.GetColor("_BaseColor"));
            Assert.AreEqual(Color.white, shared.GetColor("_BaseColor"), "the shared material must not change");
            Assert.IsFalse(renderer.HasPropertyBlock(), "no MaterialPropertyBlock any more");
            foreach (var m in renderer.sharedMaterials) if (m != null && m != shared) Object.DestroyImmediate(m);
        }

        // ---------- material swap ----------

        private MeshRenderer TwoSlotRenderer(out Material first, out Material second)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            Assert.IsNotNull(shader, "URP Lit shader not found");
            first = new Material(shader) { name = "First" };
            second = new Material(shader) { name = "Second" };
            _toDestroy.Add(first);
            _toDestroy.Add(second);
            var go = new GameObject("Swapped");
            go.transform.SetParent(_root.transform);
            go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { first, first };
            return renderer;
        }

        private static HVRVixxyPropertyMaterial Swap(int slot, Material off, Material on) => new HVRVixxyPropertyMaterial
        {
            fullClassName = typeof(MeshRenderer).FullName,
            variant = HVRVixxyPropertyVariant.Standard,
            propertyName = $"{HVRVixxyControl.MaterialSwapPrefix}{slot}]",
            choices = new[] { off, on }
        };

        [Test]
        public void MaterialSwap_ReplacesOnlyItsSlot_AndNeverTheSharedMaterial()
        {
            var renderer = TwoSlotRenderer(out var first, out var second);
            var control = NewControl("Swap", _root.transform, Subject(renderer.gameObject, Swap(1, first, second)));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);

            var materials = renderer.sharedMaterials;
            Assert.AreEqual(2, materials.Length);
            Assert.AreEqual(first.shader, materials[0].shader);
            Assert.AreEqual("Second", materials[1].name.Replace(" (Instance)", ""), "slot 1 shows the second material");
            Assert.AreEqual("First", materials[0].name.Replace(" (Instance)", ""), "slot 0 is left alone");
            Assert.AreNotSame(second, materials[1], "the renderer gets its own instance, the asset is never the one in the slot");

            SetValue(control, 0f);
            Assert.AreEqual("First", renderer.sharedMaterials[1].name.Replace(" (Instance)", ""));
            foreach (var m in renderer.sharedMaterials) if (m != null && m != first && m != second) Object.DestroyImmediate(m);
        }

        [Test]
        public void MaterialSwap_SlotOutOfRange_IsNotBaked()
        {
            var renderer = TwoSlotRenderer(out var first, out var second);
            var control = NewControl("Swap", _root.transform, Subject(renderer.gameObject, Swap(5, first, second)));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);

            Assert.AreEqual("First", renderer.sharedMaterials[1].name.Replace(" (Instance)", ""));
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        // ---------- mesh regions ----------

        private BasisMeshRegionSelector RegionsOn(GameObject target, params string[] names)
        {
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            data.regionNames = names;
            _toDestroy.Add(data);
            var regions = target.AddComponent<BasisMeshRegionSelector>();
            regions.data = data;
            regions.EnsureState();
            return regions;
        }

        /// A mesh region property: the choices are the visibility of the region (the second choice is the one of the control at 1).
        private static HVRVixxyPropertyBool Region(string regionName, bool atZero, bool atOne) => new HVRVixxyPropertyBool
        {
            fullClassName = typeof(BasisMeshRegionSelector).FullName,
            variant = HVRVixxyPropertyVariant.MeshRegion,
            propertyName = regionName,
            choices = new[] { atZero, atOne }
        };

        [Test]
        public void MeshRegion_ControlWritesOnlyItsOwnRegion()
        {
            var regions = RegionsOn(_target, "Thighs", "Chest");
            var control = NewControl("Hide thighs", _root.transform, Subject(_target, Region("Thighs", true, false)));
            Activate(control);
            Tick(control);
            CollectionAssert.AreEqual(new[] { true, true }, regions.regionVisible);

            SetValue(control, 1f);
            CollectionAssert.AreEqual(new[] { false, true }, regions.regionVisible);
            SetValue(control, 0f);
            CollectionAssert.AreEqual(new[] { true, true }, regions.regionVisible);
        }

        [Test]
        public void MeshRegion_TwoControlsOnDifferentRegions_AreIndependent()
        {
            var regions = RegionsOn(_target, "Thighs", "Chest");
            var thighs = NewControl("Hide thighs", _root.transform, Subject(_target, Region("Thighs", true, false)));
            var chest = NewControl("Hide chest", _root.transform, Subject(_target, Region("Chest", true, false)));
            Activate(thighs);
            Activate(chest);
            Tick(thighs);

            SetValue(chest, 1f);
            CollectionAssert.AreEqual(new[] { true, false }, regions.regionVisible);
            SetValue(thighs, 1f);
            CollectionAssert.AreEqual(new[] { false, false }, regions.regionVisible);
            SetValue(chest, 0f);
            CollectionAssert.AreEqual(new[] { false, true }, regions.regionVisible);
        }

        [Test]
        public void MeshRegion_ItsOpacityDecidesWhetherItHasASay()
        {
            var regions = RegionsOn(_target, "Thighs");
            var property = Region("Thighs", true, false);
            property.opacities = new[] { 0f, 1f }; // At zero the control has no say: the region stays as it is
            var control = NewControl("Hide thighs", _root.transform, Subject(_target, property));
            Activate(control);
            Tick(control);
            regions.regionVisible[0] = true;
            SetValue(control, 1f);
            Assert.IsFalse(regions.regionVisible[0]);
            SetValue(control, 0f);
            Assert.IsTrue(regions.regionVisible[0], "with no say, the state of the object (shown) is what is left");
        }

        [Test]
        public void MeshRegion_UnknownRegion_IsNotBaked_AndDoesNothing()
        {
            var regions = RegionsOn(_target, "Thighs");
            var control = NewControl("Hide nothing", _root.transform, Subject(_target, Region("Nothing", true, false)));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);
            CollectionAssert.AreEqual(new[] { true }, regions.regionVisible);
        }

        [Test]
        public void MeshRegion_OnAComponentThatIsNotARegionComponent_IsNotBaked()
        {
            var property = Region("Thighs", true, false);
            property.fullClassName = typeof(Transform).FullName;
            var control = NewControl("Wrong type", _root.transform, Subject(_target, property));
            Activate(control);
            Tick(control);
            SetValue(control, 1f);
            Assert.IsNull(_target.GetComponent<BasisMeshRegionSelector>());
        }

        [Test]
        public void MeshRegionComponent_HiddenMask_HasOneBitPerHiddenRegion_InAsManyWordsAsNeeded()
        {
            CollectionAssert.AreEqual(new[] { 0b1010u }, BasisMeshRegionSelector.HiddenMaskOf(new[] { true, false, true, false }));
            CollectionAssert.AreEqual(new[] { 0u }, BasisMeshRegionSelector.HiddenMaskOf(null));
            var many = new bool[70];
            for (var i = 0; i < many.Length; i++) many[i] = true;
            many[0] = false;
            many[35] = false;
            many[69] = false;
            CollectionAssert.AreEqual(new[] { 1u, 1u << 3, 1u << 5 }, BasisMeshRegionSelector.HiddenMaskOf(many), "region 35 is bit 3 of word 1, region 69 bit 5 of word 2");
        }

        [Test]
        public void MeshRegionComponent_EnsureState_KeepsWhatItHas_AndShowsTheNewRegions()
        {
            var regions = RegionsOn(_target, "A", "B");
            regions.regionVisible[1] = false;
            regions.data.regionNames = new[] { "A", "B", "C" };
            regions.EnsureState();
            CollectionAssert.AreEqual(new[] { true, false, true }, regions.regionVisible);
        }

        [Test]
        public void MeshRegionData_Validate_RefusesWhatPointsOutside()
        {
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            _toDestroy.Add(data);
            data.regionNames = new[] { "A", "B" };
            BasisMeshRegionData.Triangle Triangle(uint number, uint a, uint b, uint c, uint mask) => new BasisMeshRegionData.Triangle { number = number, index0 = a, index1 = b, index2 = c, mask = mask };

            // 4 triangles (12 indices) and 6 vertices
            data.triangles = new[] { Triangle(0, 0, 1, 2, 1), Triangle(3, 3, 4, 5, 3) };
            Assert.IsTrue(data.Validate(12, 6, out var problem), problem);

            data.triangles = new[] { Triangle(4, 0, 1, 2, 1) };
            Assert.IsFalse(data.Validate(12, 6, out _), "triangle 4 does not exist");
            data.triangles = new[] { Triangle(0, 0, 1, 6, 1) };
            Assert.IsFalse(data.Validate(12, 6, out _), "vertex 6 does not exist");
            data.triangles = new[] { Triangle(0, 0, 1, 2, 0) };
            Assert.IsFalse(data.Validate(12, 6, out _), "a triangle in no region has no reason to be listed");
            data.triangles = new[] { Triangle(0, 0, 1, 2, 4) };
            Assert.IsFalse(data.Validate(12, 6, out _), "region 2 does not exist");
            data.triangles = new[] { Triangle(uint.MaxValue, 0, 1, 2, 1) };
            Assert.IsFalse(data.Validate(12, 6, out _), "the number must not overflow");

        }

        [Test]
        public void MeshRegionData_MoreThan32Regions_UseExtraMasks()
        {
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            _toDestroy.Add(data);
            data.regionNames = new string[40];
            for (var i = 0; i < 40; i++) data.regionNames[i] = "R" + i;
            Assert.AreEqual(2, data.MaskWords);
            BasisMeshRegionData.Triangle Triangle(uint number, uint mask) => new BasisMeshRegionData.Triangle { number = number, index0 = 0, index1 = 1, index2 = 2, mask = mask };

            // Triangle 0 only in region 35 (word 1, bit 3); triangle 1 in regions 0 and 39.
            data.triangles = new[] { Triangle(0, 0), Triangle(1, 1) };
            data.extraMasks = new[] { 1u << 3, 1u << 7 };
            Assert.IsTrue(data.Validate(12, 6, out var problem), problem);
            Assert.IsTrue(data.InRegion(0, 35));
            Assert.IsFalse(data.InRegion(0, 0));
            Assert.IsTrue(data.InRegion(1, 0));
            Assert.IsTrue(data.InRegion(1, 39));
            Assert.IsFalse(data.InRegion(1, 35));

            data.extraMasks = new[] { 1u << 3 };
            Assert.IsFalse(data.Validate(12, 6, out _), "one extra word per triangle");
            data.extraMasks = null;
            Assert.IsFalse(data.Validate(12, 6, out _), "missing extra words");
            data.extraMasks = new[] { 1u << 8, 1u << 7 };
            Assert.IsFalse(data.Validate(12, 6, out _), "region 40 does not exist");
            data.extraMasks = new[] { 0u, 1u << 7 };
            Assert.IsFalse(data.Validate(12, 6, out _), "triangle 0 is in no region");

            data.regionNames = new string[64];
            data.extraMasks = new[] { 1u << 31, 1u << 7 };
            Assert.IsTrue(data.Validate(12, 6, out problem), "64 regions: every bit of the last word is a region: " + problem);
        }

        [Test]
        public void MeshRegionComponent_WithoutAMeshOrGpu_DoesNotThrowWhenARegionIsHidden()
        {
            var regions = RegionsOn(_target, "Thighs");
            regions.data.triangles = new[] { new BasisMeshRegionData.Triangle { number = 0, index0 = 0, index1 = 1, index2 = 2, mask = 1 } };
            regions.regionVisible[0] = false;
            Assert.DoesNotThrow(HVRCommsUpdateDriver.SimulateMeshRegions);
        }

        // ---------- component condition ----------

        /// A frame as the update driver runs it: Vixxy, BasisLayeredControl, then the component conditions.
        private static void Frame(HVRVixxyControl control)
        {
            control.orchestrator.SimulateTick();
            BasisLayeredControl.SimulateAll();
            HVRCommsUpdateDriver.SimulateComponentConditions();
        }

        private static void SetValueInFrame(HVRVixxyControl control, float value)
        {
            AcquisitionService.SceneInstance.Submit(control.AddressId, value);
            Frame(control);
        }

        private GameObject NewWatched(string name, bool active)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root.transform);
            go.SetActive(active);
            return go;
        }

        /// A control that turns the object on at 1 and off at 0.
        private HVRVixxyControl NewSwitch(string name, GameObject switched)
        {
            var control = NewControl(name, _root.transform);
            control.activations = new[] { new HVRVixxyActivation { component = switched.transform, threshold = ActivationThreshold.Blended, choices = new[] { false, true } } };
            return control;
        }

        private static HVRComponentCondition AddCondition(HVRVixxyControl control, GameObject watched, HVRComponentConditionCheck condition, float output) =>
            AddCondition(control, watched.transform, condition, output);

        private static HVRComponentCondition AddCondition(HVRVixxyControl control, Component watched, HVRComponentConditionCheck condition, float output)
        {
            var componentCondition = control.gameObject.AddComponent<HVRComponentCondition>();
            componentCondition.priorities = new[] { new HVRComponentConditionPriority { subjects = new Component[] { watched }, condition = condition, effect = HVRComponentConditionEffect.OverrideValue, output = output } };
            return componentCondition;
        }

        [Test]
        public void ComponentCondition_OverridesWhileVisible_ThenGoesBackToTheAddressValue()
        {
            var watched = NewWatched("Watched", false);
            var switcher = NewSwitch("Switch", watched);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, watched, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(switcher);
            Activate(control);
            Frame(control);
            AssertScale(1f, _target.transform);

            SetValueInFrame(switcher, 1f);
            Assert.IsTrue(watched.activeSelf);
            AssertScale(2f, _target.transform); // in the same frame

            SetValueInFrame(control, 0f);
            AssertScale(2f, _target.transform); // the address does not act while overridden

            SetValueInFrame(switcher, 0f);
            AssertScale(1f, _target.transform); // back to the address value
            SetValueInFrame(control, 1f);
            AssertScale(2f, _target.transform);
            SetValueInFrame(control, 0f);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ComponentCondition_WatchedObjectToggledOutsideOfVixxy_IsSeenOnTheNextFrame()
        {
            var holder = NewWatched("Holder", true);
            var watched = NewWatched("Watched", false);
            watched.transform.SetParent(holder.transform);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, watched, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(control);
            Frame(control);
            AssertScale(1f, _target.transform);

            watched.SetActive(true); // e.g. in the Hierarchy, or by another script
            Frame(control);
            AssertScale(2f, _target.transform);

            holder.SetActive(false); // a parent
            Frame(control);
            AssertScale(1f, _target.transform);
            holder.SetActive(true);
            Frame(control);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ComponentCondition_WatchedRendererDisabledOutsideOfVixxy_IsSeenOnTheNextFrame()
        {
            var watched = NewWatched("Watched", true);
            var renderer = watched.AddComponent<MeshRenderer>();
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, renderer, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(control);
            Frame(control);
            AssertScale(2f, _target.transform);

            renderer.enabled = false;
            Frame(control);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ComponentCondition_ATransformSubject_OnlyLooksAtItsGameObject_EvenWithARenderer()
        {
            var watched = NewWatched("Watched", true);
            var renderer = watched.AddComponent<MeshRenderer>();
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, watched.transform, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(control);
            renderer.enabled = false;
            Frame(control);
            AssertScale(2f, _target.transform); // the renderer is ignored
            watched.SetActive(false);
            Frame(control);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ComponentCondition_IsEnabled_NeedsTheGameObjectActiveInHierarchy_AndTheComponentEnabled()
        {
            var parent = NewWatched("Parent", true);
            var watched = NewWatched("Watched", true);
            watched.transform.SetParent(parent.transform);
            var behaviour = watched.AddComponent<Light>();
            var collider = watched.AddComponent<BoxCollider>();
            var renderer = watched.AddComponent<MeshRenderer>();
            var lodGroup = watched.AddComponent<LODGroup>();
            var filter = watched.AddComponent<MeshFilter>(); // no enabled state

            foreach (var c in new Component[] { watched.transform, behaviour, collider, renderer, lodGroup, filter })
            {
                Assert.IsTrue(HVRComponentCondition.IsEnabled(c), c.GetType().Name);
            }
            Assert.IsFalse(HVRComponentCondition.HasEnabledState(watched.transform));
            Assert.IsFalse(HVRComponentCondition.HasEnabledState(filter));
            Assert.IsTrue(HVRComponentCondition.HasEnabledState(behaviour));
            Assert.IsTrue(HVRComponentCondition.HasEnabledState(lodGroup));

            behaviour.enabled = false;
            collider.enabled = false;
            renderer.enabled = false;
            lodGroup.enabled = false;
            Assert.IsFalse(HVRComponentCondition.IsEnabled(behaviour));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(collider));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(renderer));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(lodGroup));
            Assert.IsTrue(HVRComponentCondition.IsEnabled(filter));
            Assert.IsTrue(HVRComponentCondition.IsEnabled(watched.transform));

            behaviour.enabled = true;
            parent.SetActive(false); // not active in the hierarchy, although active itself
            Assert.IsFalse(HVRComponentCondition.IsEnabled(behaviour));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(filter));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(watched.transform));
            Assert.IsFalse(HVRComponentCondition.IsEnabled(null));
        }

        [Test]
        public void ComponentCondition_AllAndAny_EnabledAndDisabled()
        {
            var a = NewWatched("A", true);
            var b = NewWatched("B", false);
            void Expect(HVRComponentConditionCheck check, bool passes)
            {
                var target = NewWatched("Target " + check, true); // one target per check: the controls do not interfere
                var control = NewControl("Toggle " + check, _root.transform, Subject(target, Scale(Vector3.one, Vector3.one * 2f)));
                var condition = control.gameObject.AddComponent<HVRComponentCondition>();
                condition.priorities = new[] { new HVRComponentConditionPriority { subjects = new Component[] { a.transform, b.transform }, condition = check, effect = HVRComponentConditionEffect.OverrideValue, output = 1f } };
                condition.fallbackEffect = HVRComponentConditionEffect.OverrideValue;
                condition.fallbackOutput = 0f;
                Activate(control);
                Frame(control);
                AssertScale(passes ? 2f : 1f, target.transform);
            }
            Expect(HVRComponentConditionCheck.IsAnyEnabled, true);
            Expect(HVRComponentConditionCheck.AreAllEnabled, false);
            Expect(HVRComponentConditionCheck.IsAnyDisabled, true);
            Expect(HVRComponentConditionCheck.AreAllDisabled, false);
        }

        [Test]
        public void ComponentCondition_AddedByCodeOnAnActiveObject_ThenFilledIn_Works()
        {
            // As in Test in Editor, where NDMF generates the avatar in play mode: the component runs Awake before its fields are set.
            var watched = NewWatched("Watched", true);
            var go = new GameObject("Toggle");
            go.transform.SetParent(_root.transform);
            var componentCondition = go.AddComponent<HVRComponentCondition>(); // active: Awake runs now, with no priorities
            go.SetActive(false);
            componentCondition.priorities = new[] { new HVRComponentConditionPriority { subjects = new Component[] { watched.transform }, condition = HVRComponentConditionCheck.AreAllEnabled, effect = HVRComponentConditionEffect.OverrideValue, output = 1f } };
            componentCondition.fallbackEffect = HVRComponentConditionEffect.OverrideValue;
            componentCondition.fallbackOutput = 0f;
            var control = go.AddComponent<HVRVixxyControl>();
            control.networked = false;
            control.subjects = new[] { Subject(_target, Scale(Vector3.one, Vector3.one * 2f)) };
            Activate(control);
            Frame(control);
            AssertScale(2f, _target.transform);
            watched.SetActive(false);
            Frame(control);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ComponentCondition_AppliesAtStart()
        {
            var watched = NewWatched("Watched", true);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, watched, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(control);
            Frame(control);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ComponentCondition_FallbackCanOverride()
        {
            var watched = NewWatched("Watched", true);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            var componentCondition = AddCondition(control, watched, HVRComponentConditionCheck.AreAllDisabled, 0f);
            componentCondition.fallbackEffect = HVRComponentConditionEffect.OverrideValue;
            componentCondition.fallbackOutput = 1f;
            Activate(control);
            Frame(control);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ComponentCondition_ChainedConditions_SettleInTheSameFrame()
        {
            var first = NewWatched("First", false);
            var second = NewWatched("Second", false);
            var switcher = NewSwitch("Switch", first);
            var middle = NewSwitch("Middle", second);
            AddCondition(middle, first, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, second, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(switcher);
            Activate(middle);
            Activate(control);
            Frame(control);
            AssertScale(1f, _target.transform);

            SetValueInFrame(switcher, 1f);
            Assert.IsTrue(second.activeSelf);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ComponentCondition_RenderersCountOnlyWhenEnabled()
        {
            var watched = NewWatched("Watched", true);
            var renderer = watched.AddComponent<MeshRenderer>();
            renderer.enabled = false;
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, renderer, HVRComponentConditionCheck.IsAnyEnabled, 1f); // the Renderer itself (a Transform would only look at the GameObject)
            Activate(control);
            Frame(control);
            AssertScale(1f, _target.transform);
        }

        [Test]
        public void ComponentCondition_DisabledCondition_StillWorks()
        {
            var watched = NewWatched("Watched", true);
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            AddCondition(control, watched, HVRComponentConditionCheck.IsAnyEnabled, 1f).enabled = false;
            Activate(control);
            Frame(control);
            AssertScale(2f, _target.transform);
        }

        [Test]
        public void ComponentCondition_SharedByTwoControls_SurvivesTheDestructionOfOne()
        {
            var watched = NewWatched("Watched", false);
            var switcher = NewSwitch("Switch", watched);
            var other = NewWatched("Other", true);
            other.transform.localScale = Vector3.one * 5f;
            var control = NewControl("Toggle", _root.transform, Subject(_target, Scale(Vector3.one, Vector3.one * 2f)));
            var second = control.gameObject.AddComponent<HVRVixxyControl>();
            second.networked = false;
            second.subjects = new[] { Subject(other, Scale(Vector3.one, Vector3.one * 3f)) };
            AddCondition(control, watched, HVRComponentConditionCheck.IsAnyEnabled, 1f);
            Activate(switcher);
            Activate(control);
            Frame(control);

            Object.DestroyImmediate(control);
            SetValueInFrame(switcher, 1f);
            AssertScale(3f, other.transform);
        }
    }
}
