using System;
using System.Collections.Generic;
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
    }
}
