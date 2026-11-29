using System.Collections.Generic;
using System.Linq;
using Basis.Scripts.BasisSdk;
using HVR.Vixxy;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Basis.Comms.Tests.Editor
{
    /// The Vixxy inspectors are UI Toolkit: building them must not throw, and must produce content.
    public class VixxyInspectorTests
    {
        private GameObject _go;

        [TearDown]
        public void TearDown()
        {
            if (_go != null) Object.DestroyImmediate(_go);
            foreach (var other in _others) if (other != null) Object.DestroyImmediate(other);
            _others.Clear();
        }

        private readonly System.Collections.Generic.List<GameObject> _others = new();

        private static int CountOpacitySquares(VisualElement element)
        {
            var count = element.tooltip == HVR.Vixxy.Editor.HVRVixxyLocalizationPhrase.LayerOpacityTooltip ? 1 : 0;
            foreach (var child in element.Children()) count += CountOpacitySquares(child);
            return count;
        }

        private int SquaresOf(HVRVixxyControl control)
        {
            var root = Build(control, out var editor);
            var count = CountOpacitySquares(root);
            Object.DestroyImmediate(editor);
            return count;
        }

        private HVRVixxyControl NewControl(string name, GameObject target, float[] opacities, bool asProperty)
        {
            var go = new GameObject(name);
            _others.Add(go);
            var control = go.AddComponent<HVRVixxyControl>();
            if (!asProperty)
            {
                control.activations = new[] { new HVRVixxyActivation { component = target.transform, choices = new[] { false, true }, opacities = opacities } };
            }
            else
            {
                control.subjects = new[]
                {
                    new HVRVixxySubject
                    {
                        selection = HVRVixxySelection.Normal,
                        targets = new[] { target },
                        properties = new System.Collections.Generic.List<HVRVixxyPropertyBase>
                        {
                            new HVRVixxyPropertyVector3 { fullClassName = typeof(Transform).FullName, variant = HVRVixxyPropertyVariant.Standard, propertyName = "localScale", opacities = opacities }
                        }
                    }
                };
            }
            return control;
        }

        private static int CountSliders(VisualElement element)
        {
            var count = element is Slider ? 1 : 0;
            foreach (var child in element.Children()) count += CountSliders(child);
            return count;
        }

        [Test]
        public void DefaultValueSlider_OnlyForSliderMenus_AndNeverChangesAnOutOfRangeDefault()
        {
            _go = new GameObject("Control");
            var control = _go.AddComponent<HVRVixxyControl>();
            control.defaultValue = 5f; // Outside the range of the choices, 0 to 1
            Assert.AreEqual(0, CountSliders(Build(control, out var plainEditor)));
            Object.DestroyImmediate(plainEditor);

            var menu = _go.AddComponent<HVRVixxyMenuItem>();
            menu.control = control;
            menu.presentation = HVRVixxyControlPresentation.Slider;
            var root = Build(control, out var editor);
            Assert.AreEqual(1, CountSliders(root));
            Assert.AreEqual(5f, control.defaultValue, "Building the slider must not clamp the stored default value");
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void Toggle_AloneAndFullyOpaque_ShowsNoOpacitySquares()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var control = NewControl("A", target, new[] { 1f, 1f }, false);
            Assert.AreEqual(0, SquaresOf(control));
        }

        [Test]
        public void Toggle_NotFullyOpaque_ShowsOpacitySquares()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var control = NewControl("A", target, new[] { 0f, 1f }, false);
            Assert.AreEqual(2, SquaresOf(control));
        }

        [Test]
        public void Toggle_AlsoToggledByAnotherControl_ShowsOpacitySquares_EvenIfFullyOpaque()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var control = NewControl("A", target, new[] { 1f, 1f }, false);
            NewControl("B", target, new[] { 1f, 1f }, false);
            Assert.AreEqual(2, SquaresOf(control));
        }

        [Test]
        public void Toggle_AnotherControlOnADifferentObject_DoesNotCount()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var elsewhere = new GameObject("Elsewhere"); _others.Add(elsewhere);
            var control = NewControl("A", target, new[] { 1f, 1f }, false);
            NewControl("B", elsewhere, new[] { 1f, 1f }, false);
            Assert.AreEqual(0, SquaresOf(control));
        }

        [Test]
        public void Property_AlsoChangedByAnotherControl_IsDetected_AloneIsNot()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var control = NewControl("A", target, new[] { 1f, 1f }, true);
            var subject = control.subjects[0];
            Assert.IsFalse(new HVR.Vixxy.Editor.VixxyOverlap(control).IsChangedByAnotherControl(subject, subject.properties[0]));

            NewControl("B", target, new[] { 1f, 1f }, true);
            Assert.IsTrue(new HVR.Vixxy.Editor.VixxyOverlap(control).IsChangedByAnotherControl(subject, subject.properties[0]));
        }

        [Test]
        public void Property_AnotherControlChangingAnotherPropertyOrObject_DoesNotCount()
        {
            var target = new GameObject("Target"); _others.Add(target);
            var elsewhere = new GameObject("Elsewhere"); _others.Add(elsewhere);
            var control = NewControl("A", target, new[] { 1f, 1f }, true);
            var other = NewControl("B", elsewhere, new[] { 1f, 1f }, true);
            var third = NewControl("C", target, new[] { 1f, 1f }, true);
            third.subjects[0].properties[0].propertyName = "localPosition";
            var subject = control.subjects[0];
            Assert.IsFalse(new HVR.Vixxy.Editor.VixxyOverlap(control).IsChangedByAnotherControl(subject, subject.properties[0]));
        }

        private static int CountElements(VisualElement element)
        {
            var count = 1;
            foreach (var child in element.Children()) count += CountElements(child);
            return count;
        }

        private VisualElement Build<T>(T component, out UnityEditor.Editor editor) where T : Component
        {
            editor = UnityEditor.Editor.CreateEditor(component);
            var root = editor.CreateInspectorGUI();
            Assert.IsNotNull(root, "CreateInspectorGUI must be overridden");
            return root;
        }

        [Test]
        public void ComponentConditionInspector_Builds_WithEveryKindOfSubject()
        {
            _go = new GameObject("Condition");
            var withRenderer = new GameObject("With renderer");
            _others.Add(withRenderer);
            var renderer = withRenderer.AddComponent<MeshRenderer>();
            var light = withRenderer.AddComponent<Light>();
            var condition = _go.AddComponent<HVRComponentCondition>();
            condition.priorities = new[]
            {
                new HVRComponentConditionPriority { subjects = new Component[] { renderer, withRenderer.transform, light, null }, condition = HVRComponentConditionCheck.AreAllEnabled },
                new HVRComponentConditionPriority { subjects = new Component[0], condition = HVRComponentConditionCheck.IsAnyDisabled },
            };
            var root = Build(condition, out var editor);
            Assert.Greater(CountElements(root), 10);
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void ComponentConditionInspector_ADroppedGameObject_UsesItsRenderer_UnlessDowngraded()
        {
            var withRenderer = new GameObject("With renderer");
            _others.Add(withRenderer);
            var renderer = withRenderer.AddComponent<MeshRenderer>();
            var light = withRenderer.AddComponent<Light>();
            var plain = new GameObject("Plain");
            _others.Add(plain);

            Assert.AreSame(renderer, global::Systems.Editor.HVRComponentConditionEditor.Resolve(withRenderer, null), "a GameObject with a Renderer: the Renderer");
            Assert.AreSame(renderer, global::Systems.Editor.HVRComponentConditionEditor.Resolve(withRenderer.transform, null), "a Transform counts as its GameObject");
            Assert.AreSame(plain.transform, global::Systems.Editor.HVRComponentConditionEditor.Resolve(plain, null), "no Renderer: the GameObject (its Transform)");
            Assert.AreSame(light, global::Systems.Editor.HVRComponentConditionEditor.Resolve(light, null), "a specific component is kept");
            Assert.AreSame(withRenderer.transform, global::Systems.Editor.HVRComponentConditionEditor.Resolve(withRenderer, withRenderer.transform), "downgraded to the GameObject: picking the same GameObject keeps it");
            Assert.AreSame(plain.transform, global::Systems.Editor.HVRComponentConditionEditor.Resolve(plain, renderer), "another GameObject replaces the subject");
            Assert.IsNull(global::Systems.Editor.HVRComponentConditionEditor.Resolve(null, renderer), "cleared");
        }

        [Test]
        public void ControlInspector_BuildsForAnEmptyControl()
        {
            _go = new GameObject("Control");
            var control = _go.AddComponent<HVRVixxyControl>();
            var root = Build(control, out var editor);
            Assert.Greater(CountElements(root), 10);
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void ControlInspector_BuildsInLayeredMode_WithAndWithoutOpacity()
        {
            _go = new GameObject("Control");
            var target = new GameObject("Target");
            target.transform.SetParent(_go.transform);
            var control = _go.AddComponent<HVRVixxyControl>();
            control.activations = new[]
            {
                new HVRVixxyActivation { component = target.transform, choices = new[] { false, true }, opacities = new[] { 0f, 1f } },
                new HVRVixxyActivation { component = target.transform, choices = new[] { false, true } }, // no opacity data at all
            };
            var root = Build(control, out var editor);
            Assert.Greater(CountElements(root), 10);
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void ControlInspector_BuildsInLayeredMode_WithProperties()
        {
            _go = new GameObject("Control");
            var target = new GameObject("Target");
            target.transform.SetParent(_go.transform);
            var control = _go.AddComponent<HVRVixxyControl>();
            control.subjects = new[]
            {
                new HVRVixxySubject
                {
                    selection = HVRVixxySelection.Normal,
                    targets = new[] { target },
                    properties = new System.Collections.Generic.List<HVRVixxyPropertyBase>
                    {
                        new HVRVixxyPropertyVector3 { fullClassName = typeof(Transform).FullName, variant = HVRVixxyPropertyVariant.Standard, propertyName = "localScale", opacities = new[] { 0f, 1f } },
                        new HVRVixxyPropertyVector3 { fullClassName = typeof(Transform).FullName, variant = HVRVixxyPropertyVariant.Standard, propertyName = "localPosition" }, // no opacity data
                    }
                }
            };
            var root = Build(control, out var editor);
            Assert.Greater(CountElements(root), 10);
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void ControlInspector_BuildsWithSubjectsAndProperties()
        {
            _go = new GameObject("Control");
            var target = new GameObject("Target");
            target.transform.SetParent(_go.transform);
            var control = _go.AddComponent<HVRVixxyControl>();
            control.subjects = new[]
            {
                new HVRVixxySubject
                {
                    selection = HVRVixxySelection.Normal,
                    targets = new[] { target },
                    properties = new System.Collections.Generic.List<HVRVixxyPropertyBase>
                    {
                        new HVRVixxyPropertyVector3 { fullClassName = typeof(Transform).FullName, variant = HVRVixxyPropertyVariant.Standard, propertyName = "localScale" },
                    },
                },
                new HVRVixxySubject { selection = HVRVixxySelection.Everything, targets = new GameObject[0], properties = new System.Collections.Generic.List<HVRVixxyPropertyBase>() },
            };

            var root = Build(control, out var editor);
            var before = CountElements(root);
            Assert.Greater(before, 30);

            // Rebuilding after structural changes must not throw either.
            editor.serializedObject.Update();
            Object.DestroyImmediate(editor);
        }

        [Test]
        public void MenuItemInspector_Builds()
        {
            _go = new GameObject("Menu");
            _go.AddComponent<HVRVixxyControl>();
            var menu = _go.AddComponent<HVRVixxyMenuItem>();
            var root = Build(menu, out var editor);
            Assert.Greater(CountElements(root), 5);
            Object.DestroyImmediate(editor);
        }
    }
}
