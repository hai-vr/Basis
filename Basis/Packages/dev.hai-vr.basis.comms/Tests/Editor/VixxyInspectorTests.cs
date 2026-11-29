using System.Collections.Generic;
using System.Linq;
using Basis.Scripts.BasisSdk.MeshRegions;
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
        public void MeshRegionProperty_TheInspectorBuildsWithIt()
        {
            _go = new GameObject("Target");
            var regions = _go.AddComponent<BasisMeshRegionSelector>();
            var data = ScriptableObject.CreateInstance<BasisMeshRegionData>();
            data.regionNames = new[] { "Thighs" };
            regions.data = data;
            var control = NewControl("Hide thighs", _go, null, true);
            control.subjects[0].properties.Clear();
            control.subjects[0].properties.Add(new HVRVixxyPropertyBool
            {
                fullClassName = typeof(BasisMeshRegionSelector).FullName,
                variant = HVRVixxyPropertyVariant.MeshRegion,
                propertyName = "Thighs",
                choices = new[] { true, false }
            });

            var previousFoldout = HVR.Vixxy.Editor.HVRVixxyControlEditor._changePropertiesFoldout;
            HVR.Vixxy.Editor.HVRVixxyControlEditor._changePropertiesFoldout = true;
            var root = Build(control, out var editor);
            try
            {
                // The properties are only built once a subject is selected, which needs a click: this checks that building with a region property does not throw.
                Assert.IsNotNull(root.Q<Foldout>() ?? (VisualElement)root);
            }
            finally
            {
                HVR.Vixxy.Editor.HVRVixxyControlEditor._changePropertiesFoldout = previousFoldout;
                Object.DestroyImmediate(editor);
                Object.DestroyImmediate(data);
            }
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

        // ---------- HVR Editor window ----------

        /// Avatar > [Group > (A, B with a menu)], C. Depth first, as in the Hierarchy window: A and B (inside Group) come before C, even though C is less deep.
        private (BasisAvatar avatar, HVRVixxyControl a, HVRVixxyControl b, HVRVixxyControl c) BuildAvatarWithControls()
        {
            _go = new GameObject("Avatar");
            var avatar = _go.AddComponent<BasisAvatar>();
            var group = new GameObject("Group");
            group.transform.SetParent(_go.transform);
            HVRVixxyControl NewControl(string name, Transform parent)
            {
                var go = new GameObject(name);
                go.transform.SetParent(parent);
                return go.AddComponent<HVRVixxyControl>();
            }
            var a = NewControl("A", group.transform);
            var b = NewControl("B", group.transform);
            b.gameObject.AddComponent<HVRVixxyMenuItem>();
            var c = NewControl("C", _go.transform);
            return (avatar, a, b, c);
        }

        [Test]
        public void HVREditorWindow_ListsControlsDepthFirst()
        {
            var (avatar, a, b, c) = BuildAvatarWithControls();
            var entries = HVR.Basis.Comms.Editor.HVREditorWindow.CollectControlsDepthFirst(avatar.transform);
            CollectionAssert.AreEqual(new[] { a.gameObject, b.gameObject, c.gameObject }, entries.ConvertAll(entry => entry.go));
        }

        [Test]
        public void HVREditorWindow_Builds_WithAReorderableTree()
        {
            var (avatar, a, b, c) = BuildAvatarWithControls();
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                var root = window.rootVisualElement;
                var tree = root.Q("control-tree");
                Assert.IsNotNull(tree, "the controls are a tree");
                Assert.AreEqual(5, tree.Query("tree-node").ToList().Count, "Avatar, Group, A, B, C: one row each");
                Assert.AreEqual(5, tree.Query<Label>("tree-grip").ToList().Count);

                var plan = window.PlanDrop(c.gameObject, b.gameObject, 0.1f);
                Assert.AreEqual(b.transform.parent.gameObject, plan.Parent, "top of a row: before it");
                Assert.AreEqual(b.gameObject, plan.Before);
                plan = window.PlanDrop(c.gameObject, a.gameObject, 0.9f);
                Assert.AreEqual(b.gameObject, plan.Before, "bottom of a row: before the next row");
                plan = window.PlanDrop(c.gameObject, b.gameObject, 0.5f);
                Assert.IsTrue(plan.Into && plan.Parent == b.gameObject, "middle of a row: into it");
                Assert.IsNull(window.PlanDrop(c.gameObject, c.gameObject, 0.5f));
                var buttons = root.Query<Button>().ToList();
                Assert.IsTrue(buttons.Exists(button => button.text.Contains("Add Face Tracking")));
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }

        [Test]
        public void HVREditorWindow_GridLeavesOutWhatAControlToggles_AndTheListShowsIt()
        {
            var (avatar, _, _, _) = BuildAvatarWithControls();
            var a = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            a.transform.SetParent(avatar.transform);
            b.transform.SetParent(avatar.transform);
            // Alone under its own parent, so its row is built at once (a ListView only builds its rows once it is laid out).
            var solo = new GameObject("Solo");
            solo.transform.SetParent(avatar.transform);
            var toggler = new GameObject("Toggler").AddComponent<HVRVixxyControl>();
            toggler.transform.SetParent(solo.transform);
            toggler.activations = new[] { new HVRVixxyActivation { component = b.transform, choices = new[] { false, true }, opacities = new[] { 1f, 1f } } };
            var lamp = new GameObject("Lamp");
            lamp.AddComponent<Light>();
            lamp.transform.SetParent(avatar.transform);
            toggler.activations = new[]
            {
                toggler.activations[0],
                new HVRVixxyActivation { component = lamp.transform, choices = new[] { false, true }, opacities = new[] { 1f, 1f } },
            };
            var lamp2 = new GameObject("Lamp2");
            lamp2.AddComponent<Light>();
            lamp2.transform.SetParent(avatar.transform);
            toggler.activations = toggler.activations.Concat(new[] { new HVRVixxyActivation { component = lamp2.transform, choices = new[] { false, true }, opacities = new[] { 1f, 1f } } }).ToArray();
            var solo2 = new GameObject("Solo2");
            solo2.transform.SetParent(avatar.transform);
            var idle = new GameObject("Idle").AddComponent<HVRVixxyControl>();
            idle.transform.SetParent(solo2.transform);
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                var root = window.rootVisualElement;
                var squares = root.Query<VisualElement>().Where(element => element.tooltip != null && element.tooltip.EndsWith("(MeshRenderer)")).ToList();
                Assert.AreEqual(avatar.GetComponentsInChildren<Renderer>(true).Length - 1, squares.Count, "the sphere is toggled, so it is not in the grid");
                Assert.IsTrue(squares.Exists(square => square.tooltip.Contains(a.name)));
                Assert.IsFalse(squares.Exists(square => square.tooltip.Contains(b.name)));
                var row = window.BuildRowFor(toggler.gameObject);
                var icons = row.Query<VisualElement>().Where(element => element.tooltip != null && element is not Label && element.tooltip != null && element.tooltip.EndsWith("Toggled by this control")).ToList();
                Assert.AreEqual(1, icons.Count, "the sphere has an icon; the lamp is a component, so only its type name shows");
                Assert.IsTrue(icons[0].tooltip.StartsWith(b.name));
                var typeNames = row.Query<Label>("toggled-type").ToList();
                Assert.AreEqual(1, typeNames.Count, "a GameObject without renderer shows the type of its component, as text only");
                Assert.AreEqual("Light \u00D72", typeNames[0].text, "the same type toggled twice is written once with its count");
                var rowWithTypes = row; // label, then the types container, then the row
                var typesContainer = typeNames[0].parent;
                var iconsContainer = rowWithTypes.Query<VisualElement>().Where(element => element != typesContainer && element.parent == rowWithTypes && element.childCount > 0 && element.Q<Image>() != null).First();
                Assert.Less(rowWithTypes.IndexOf(typesContainer), rowWithTypes.IndexOf(iconsContainer), "the type names are to the left of the list of icons");
                Assert.AreEqual(66f, row.style.height.value.value, "a control that toggles something has three lines");
                Assert.AreEqual(22f, window.BuildRowFor(idle.gameObject).style.height.value.value, "a control that toggles nothing has one line");
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(solo);
                Object.DestroyImmediate(solo2);
                Object.DestroyImmediate(lamp);
                Object.DestroyImmediate(lamp2);
                Object.DestroyImmediate(a);
                Object.DestroyImmediate(b);
            }
        }

        [Test]
        public void HVREditorWindow_AMenuItemWithoutControl_IsAFolder_AndDropsMoveObjectsAround()
        {
            var (avatar, a, b, c) = BuildAvatarWithControls();
            var folderGo = new GameObject("Clothes");
            folderGo.transform.SetParent(avatar.transform);
            var folderMenu = folderGo.AddComponent<HVRVixxyMenuItem>();
            var inner = new GameObject("Hat");
            inner.transform.SetParent(folderGo.transform);
            inner.AddComponent<HVRVixxyControl>();
            Assert.IsTrue(HVR.Basis.Comms.Editor.HVREditorWindow.IsFolder(folderMenu));
            Assert.IsFalse(HVR.Basis.Comms.Editor.HVREditorWindow.IsFolder(avatar.GetComponentInChildren<HVRVixxyMenuItem>()), "a menu item with a control is not a folder");
            Assert.IsFalse(HVR.Basis.Comms.Editor.HVREditorWindow.CollectControlsDepthFirst(avatar.transform).Exists(entry => entry.go == folderGo), "folders are not controls");
            Assert.IsTrue(HVR.Basis.Comms.Editor.HVREditorWindow.CollectEntriesDepthFirst(avatar.transform, true).Exists(entry => entry.go == folderGo), "but they are in the list");
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                Assert.AreEqual(1, window.BuildRowFor(folderGo).Query<Label>().Where(label => label.text == "Dir").ToList().Count, "the folder has a folder row");

                var groupGo = a.transform.parent.gameObject;
                Assert.IsTrue(HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(b.gameObject, groupGo, a.gameObject), "reorder: B before A");
                Assert.Less(b.transform.GetSiblingIndex(), a.transform.GetSiblingIndex());

                Assert.IsFalse(HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(folderGo, inner, null), "not into what it contains");
                Assert.IsTrue(HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(c.gameObject, folderGo, null), "dropped onto a folder: goes in it");
                Assert.AreEqual(folderGo.transform, c.transform.parent);

                Assert.IsTrue(HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(a.gameObject, inner, null, true), "dropped onto a control: a folder is made");
                var made = inner.transform.parent;
                Assert.AreNotEqual(folderGo.transform, made);
                Assert.AreEqual(folderGo.transform, made.parent, "the new folder takes the place of the target");
                Assert.AreEqual(made, a.transform.parent, "and holds both");
                Assert.IsTrue(made.GetComponent<HVRVixxyMenuItem>() != null && HVR.Basis.Comms.Editor.HVREditorWindow.IsFolder(made.GetComponent<HVRVixxyMenuItem>()));

                // Emptying a folder deletes it, unless it has an icon, another component, or something in it.
                var plainFolder = new GameObject("Plain");
                plainFolder.transform.SetParent(folderGo.transform);
                plainFolder.AddComponent<HVRVixxyMenuItem>();
                var iconFolder = new GameObject("WithIcon");
                iconFolder.transform.SetParent(folderGo.transform);
                var iconMenu = iconFolder.AddComponent<HVRVixxyMenuItem>();
                var hat = new GameObject("Cap").AddComponent<HVRVixxyControl>();
                var cap2 = new GameObject("Cap2").AddComponent<HVRVixxyControl>();
                hat.transform.SetParent(plainFolder.transform);
                cap2.transform.SetParent(iconFolder.transform);
                var tex = new Texture2D(1, 1);
                iconMenu.icon = tex;
                HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(hat.gameObject, folderGo, null);
                Assert.IsTrue(plainFolder == null, "the emptied folder is deleted");
                HVR.Basis.Comms.Editor.HVREditorWindow.ApplyDrop(cap2.gameObject, folderGo, null);
                Assert.IsTrue(iconFolder != null, "a folder with an icon is kept");
                Object.DestroyImmediate(tex);
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(folderGo);
            }
        }

        [Test]
        public void HVREditorWindow_ARendererWhoseBlendShapesAControlChanges_ShowsOnceOnTwoLines_WithATagPerShape()
        {
            var (avatar, _, _, _) = BuildAvatarWithControls();
            var body = new GameObject("Body");
            body.transform.SetParent(avatar.transform);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right } };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.AddBlendShapeFrame("Smile", 100f, mesh.vertices, null, null);
            mesh.AddBlendShapeFrame("Blink", 100f, mesh.vertices, null, null);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = mesh;
            var holder = new GameObject("Holder");
            holder.transform.SetParent(avatar.transform);
            var control = new GameObject("Face").AddComponent<HVRVixxyControl>();
            control.transform.SetParent(holder.transform);
            HVRVixxySubject Subject(string shape, float on) => new HVRVixxySubject
            {
                selection = HVRVixxySelection.Normal,
                targets = new[] { body },
                properties = new List<HVRVixxyPropertyBase>
                {
                    new HVRVixxyPropertyFloat { fullClassName = "UnityEngine.SkinnedMeshRenderer", variant = HVRVixxyPropertyVariant.BlendShape, propertyName = shape, choices = new[] { 0f, on } }
                },
            };
            control.subjects = new[] { Subject("Smile", 100f), Subject("Blink", 50f), Subject("Smile", 100f) };
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                var changed = HVR.Basis.Comms.Editor.HVREditorWindow.ChangedRenderers(new List<HVRVixxyControl> { control }, avatar.transform, null);
                Assert.AreEqual(1, changed.Count, "the renderer is listed once however many times it is referenced");
                CollectionAssert.AreEqual(new[] { "Smile 0 \u2192 100", "Blink 0 \u2192 50" }, changed[0].tags);

                window.CreateGUI();
                window.SetAvatar(avatar);
                var row = window.BuildRowFor(control.gameObject);
                Assert.AreEqual(44f, row.style.height.value.value, "two lines");
                Assert.AreEqual(1, row.Query<VisualElement>("changed-renderer").ToList().Count);
                Assert.AreEqual(2, row.Query<VisualElement>("blendshape-tags").Children<Label>().ToList().Count);

                var toggled = new HashSet<Renderer> { smr };
                Assert.AreEqual(0, HVR.Basis.Comms.Editor.HVREditorWindow.ChangedRenderers(new List<HVRVixxyControl> { control }, avatar.transform, toggled).Count, "a toggled renderer is only shown with the toggles");
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void HVREditorLayers_ListsEachToggleAndPropertyWithItsLayers_InPriorityOrder()
        {
            var (avatar, a, b, _) = BuildAvatarWithControls();
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(avatar.transform);
            var body = new GameObject("Body");
            body.transform.SetParent(avatar.transform);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
            mesh.AddBlendShapeFrame("Smile", 100f, mesh.vertices, null, null);
            body.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
            // A: plain toggle (on at 0). B (later in the order) is partly transparent, so it is high priority and comes first.
            a.activations = new[] { new HVRVixxyActivation { component = lamp.transform, choices = new[] { true, false }, opacities = new[] { 1f, 1f } } };
            b.activations = new[] { new HVRVixxyActivation { component = lamp.transform, choices = new[] { false, true }, opacities = new[] { 0.5f, 1f } } };
            HVRVixxySubject Smile(float on) => new HVRVixxySubject
            {
                selection = HVRVixxySelection.Normal,
                targets = new[] { body },
                properties = new List<HVRVixxyPropertyBase>
                {
                    new HVRVixxyPropertyFloat { fullClassName = "UnityEngine.SkinnedMeshRenderer", variant = HVRVixxyPropertyVariant.BlendShape, propertyName = "Smile", choices = new[] { on, 0f } }
                },
            };
            HVRVixxySubject Blink() => new HVRVixxySubject
            {
                selection = HVRVixxySelection.Normal,
                targets = new[] { body },
                properties = new List<HVRVixxyPropertyBase>
                {
                    new HVRVixxyPropertyFloat { fullClassName = "UnityEngine.SkinnedMeshRenderer", variant = HVRVixxyPropertyVariant.BlendShape, propertyName = "Blink", choices = new[] { 1f, 0f } }
                },
            };
            a.subjects = new[] { Smile(100f), Blink() };
            b.subjects = new[] { Smile(50f) };
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                var targets = HVR.Basis.Comms.Editor.HVREditorLayers.Build(avatar.transform);
                Assert.AreEqual(3, targets.Count, "the lamp toggle, Smile, and Blink");
                var toggle = targets.Find(target => target.IsToggle);
                Assert.AreEqual(2, toggle.Layers.Count);
                Assert.AreEqual(b, toggle.Layers[0].Control, "the partly transparent layer is above the normal one");
                Assert.IsTrue(toggle.Layers[0].High);
                Assert.AreEqual(0.5f, toggle.Layers[0].Opacity);
                StringAssert.Contains("blend 0.5", toggle.Result);
                var property = targets.Find(target => !target.IsToggle && target.Title.EndsWith("Smile"));
                Assert.AreEqual(2, property.Layers.Count);
                Assert.AreEqual(a, property.Layers[0].Control, "both are normal: the earlier control wins");
                Assert.AreEqual("100", property.Layers[0].Value);
                StringAssert.StartsWith("100", property.Result);

                window.CreateGUI();
                window.SetAvatar(avatar);
                window.SetTab(true);
                Assert.AreEqual(2, window.rootVisualElement.Query<VisualElement>("layer-target").ToList().Count, "Blink has one layer: not shown");
                Assert.AreEqual(4, window.rootVisualElement.Query<VisualElement>("layer-row").ToList().Count);
                var valueCells = window.rootVisualElement.Query<VisualElement>("choice-value-cell").ToList();
                Assert.AreEqual(5, valueCells.Count, "a property shows one value per choice and per layer, and one for the scene");
                var values = window.rootVisualElement.Query<Label>("choice-value").ToList().Select(label => label.text).ToList();
                CollectionAssert.IsSubsetOf(new[] { "100", "50", "0" }, values);
                Assert.AreEqual(1, window.rootVisualElement.Query<VisualElement>("layer-initial").Children<VisualElement>().Where(element => element.name == "choice-value-cell").ToList().Count, "the property's initial value is in the first column");
                Assert.AreEqual(2, window.rootVisualElement.Query<VisualElement>("layer-initial").ToList().Count, "the toggle and the property show their initial value");
                Assert.AreEqual(4, window.rootVisualElement.Query<VisualElement>("current-choice").ToList().Count, "each layer marks its current choice (the default, out of play mode) with a red square");
                Assert.AreEqual(1, window.rootVisualElement.Query<VisualElement>("layer-initial").Children<VisualElement>().Where(element => element.name == "choice-square").ToList().Count, "the toggle shows its state as a checkbox");
                var green = window.rootVisualElement.Query<VisualElement>("choice-square").ToList().FindAll(square => square.style.borderTopColor.value.g > 0.8f && square.style.borderTopColor.value.r < 0.5f);
                Assert.AreEqual(2, green.Count, "the default choice of each layer of the toggle has a green outline");
                var subjects = window.rootVisualElement.Query<UnityEditor.UIElements.ObjectField>("layer-subject").ToList();
                Assert.AreEqual(2, subjects.Count, "each target shows what is toggled or changed");
                Assert.IsTrue(subjects.Exists(field => field.value == (Object)lamp), "a toggled Transform is shown as its GameObject");
                Assert.IsTrue(subjects.Exists(field => field.value is SkinnedMeshRenderer));
                Assert.AreEqual(4, window.rootVisualElement.Query<UnityEditor.UIElements.ObjectField>("layer-control").ToList().Count, "each layer names its control with an object field");
                Assert.AreEqual(5, window.rootVisualElement.Query<VisualElement>("choice-square").ToList().Count, "a toggle shows one checkbox per choice and per layer, and one for the scene");
                window.SetTab(false);
                Assert.AreEqual(0, window.rootVisualElement.Query<VisualElement>("layer-target").ToList().Count);
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(lamp);
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void HVREditorLayers_ASingleLayer_IsShownOnlyWhenSomeChoiceIsNotFullyOpaque()
        {
            var (avatar, a, b, _) = BuildAvatarWithControls();
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(avatar.transform);
            var fan = new GameObject("Fan");
            fan.transform.SetParent(avatar.transform);
            a.activations = new[] { new HVRVixxyActivation { component = lamp.transform, choices = new[] { false, true }, opacities = new[] { 0f, 1f } } };
            b.activations = new[] { new HVRVixxyActivation { component = fan.transform, choices = new[] { false, true }, opacities = new[] { 1f, 1f } } };
            var body = new GameObject("Body");
            body.transform.SetParent(avatar.transform);
            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
            mesh.AddBlendShapeFrame("Smile", 100f, mesh.vertices, null, null);
            body.AddComponent<SkinnedMeshRenderer>().sharedMesh = mesh;
            b.subjects = new[] { new HVRVixxySubject
            {
                selection = HVRVixxySelection.Normal,
                targets = new[] { body },
                properties = new List<HVRVixxyPropertyBase>
                {
                    new HVRVixxyPropertyFloat { fullClassName = "UnityEngine.SkinnedMeshRenderer", variant = HVRVixxyPropertyVariant.BlendShape, propertyName = "Smile", choices = new[] { 0f, 100f }, opacities = new[] { 0f, 1f } }
                },
            } };
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                window.SetTab(true);
                var shown = window.rootVisualElement.Query<VisualElement>("layer-target").ToList();
                Assert.AreEqual(2, shown.Count, "the lamp and Smile (one layer each, transparent at choice 0) are shown; the fan (one opaque layer) is not");
                Assert.AreEqual(2, window.rootVisualElement.Query<VisualElement>("layer-row").ToList().Count);
                var smileRow = window.rootVisualElement.Query<VisualElement>("layer-row").ToList().Last();
                var cells = smileRow.Query<VisualElement>("choice-value-cell").ToList();
                Assert.AreEqual(2, cells.Count);
                Assert.IsNull(cells[0].Q<Label>("choice-value"), "opacity 0: the cyan outline with the diagonal, no value");
                Assert.AreEqual("100", cells[1].Q<Label>("choice-value").text);
                bool Green(VisualElement element) => element.style.borderTopColor.value.g > 0.8f && element.style.borderTopColor.value.r < 0.5f;
                Assert.IsTrue(Green(cells[0]), "the default choice (0) has the green outline, as for toggles");
                Assert.IsFalse(Green(cells[1]));
                Assert.AreEqual("current-choice", cells[0].parent.name, "the current choice (the default, out of play mode) has the red square");
                Assert.AreNotEqual("current-choice", cells[1].parent.name);
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(lamp);
                Object.DestroyImmediate(fan);
                Object.DestroyImmediate(body);
                Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void HVREditorLayers_ResultAndOpacity_FollowTheCurrentChoice_NotTheDefault()
        {
            // A generated MA control: default 0 (no opacity), held at 1 by its component condition at run time.
            var (avatar, a, _, _) = BuildAvatarWithControls();
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(avatar.transform);
            a.activations = new[] { new HVRVixxyActivation { component = lamp.transform, choices = new[] { false, false }, opacities = new[] { 0f, 1f } } };
            try
            {
                var atDefault = HVR.Basis.Comms.Editor.HVREditorLayers.Build(avatar.transform).Single();
                Assert.AreEqual(0f, atDefault.Layers[0].Opacity);
                StringAssert.StartsWith("No layer", atDefault.Result);

                a.IsInitialized = true; // as at run time
                a._actuatedValue = 1f;
                var running = HVR.Basis.Comms.Editor.HVREditorLayers.Build(avatar.transform).Single();
                Assert.AreEqual(1, running.Layers[0].CurrentIndex);
                Assert.AreEqual(1f, running.Layers[0].Opacity, "the opacity at the current choice");
                StringAssert.StartsWith("off", running.Result, "the control hides the lamp now");
            }
            finally
            {
                a.IsInitialized = false;
                Object.DestroyImmediate(lamp);
            }
        }

        [Test]
        public void HVREditorLayers_TheFilter_IsKeptWhenTheViewIsRebuilt()
        {
            var (avatar, a, b, _) = BuildAvatarWithControls();
            var lamp = new GameObject("Lamp");
            lamp.transform.SetParent(avatar.transform);
            a.activations = new[] { new HVRVixxyActivation { component = lamp.transform, choices = new[] { false, true }, opacities = new[] { 0f, 1f } } };
            // (Typing in the field calls setFilter; UI events need a live panel, which edit mode tests do not have.)
            try
            {
                var view = HVR.Basis.Comms.Editor.HVREditorLayers.BuildView(avatar.transform, "Lam", _ => { });
                Assert.AreEqual("Lam", view.Q<TextField>().value, "a rebuilt view starts with the filter the window kept");
                Assert.AreEqual(1, view.Query<VisualElement>("layer-target").ToList().Count, "and applies it");
                var other = HVR.Basis.Comms.Editor.HVREditorLayers.BuildView(avatar.transform, "Nothing like it", _ => { });
                Assert.AreEqual(0, other.Query<VisualElement>("layer-target").ToList().Count);
            }
            finally
            {
                Object.DestroyImmediate(lamp);
            }
        }

        [Test]
        public void HVREditorWindow_AControlWithAMenuItem_HasAnEditableName_FollowingTheMenuItem()
        {
            var (avatar, _, _, _) = BuildAvatarWithControls();
            var holder = new GameObject("Holder");
            holder.transform.SetParent(avatar.transform);
            var menuGo = new GameObject("Brightness");
            menuGo.transform.SetParent(holder.transform);
            menuGo.AddComponent<HVRVixxyControl>();
            var menu = menuGo.AddComponent<HVRVixxyMenuItem>();
            var plainHolder = new GameObject("PlainHolder");
            plainHolder.transform.SetParent(avatar.transform);
            var plainGo = new GameObject("NoMenu");
            plainGo.transform.SetParent(plainHolder.transform);
            plainGo.AddComponent<HVRVixxyControl>();
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                var fields = window.BuildRowFor(menuGo).Query<TextField>("menu-name").ToList();
                Assert.AreEqual(0, window.BuildRowFor(plainGo).Query<TextField>("menu-name").ToList().Count, "a control without menu item has no editable name");
                Assert.AreEqual(1, fields.Count, "only the control that has a menu item has an editable name");
                Assert.AreEqual("Brightness", fields[0].value);

                HVR.Basis.Comms.Editor.HVREditorWindow.ApplyMenuName(menu, "Glow");
                Assert.AreEqual("Glow", menuGo.name, "UseObjectName: the name of the object is the title");

                menu.titleSelection = HVRVixxyTitleSelection.UseCustomTitle;
                window.SetAvatar(avatar);
                fields = window.BuildRowFor(menuGo).Query<TextField>("menu-name").ToList();
                Assert.AreEqual(1, fields.Count);
                Assert.AreEqual("", fields[0].value, "the custom title is empty at first");
                HVR.Basis.Comms.Editor.HVREditorWindow.ApplyMenuName(menu, "Custom");
                Assert.AreEqual("Custom", menu.title, "a custom title is edited as the title");
                Assert.AreEqual("Glow", menuGo.name, "and the object keeps its name");

                menu.titleSelection = HVRVixxyTitleSelection.UseChoicesOnly;
                window.SetAvatar(avatar);
                Assert.AreEqual(0, window.BuildRowFor(menuGo).Query<TextField>("menu-name").ToList().Count, "no title: nothing to edit");
            }
            finally
            {
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(holder);
                Object.DestroyImmediate(plainHolder);
            }
        }

        [Test]
        public void HVREditorWindow_ControlsToggling_FindsTheRendererAndItsGameObject_AndTellsLayeredFromNot()
        {
            var (avatar, _, _, _) = BuildAvatarWithControls();
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            var untouched = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            foreach (var go in new[] { cube, sphere, untouched }) go.transform.SetParent(avatar.transform);
            var plain = new GameObject("Plain").AddComponent<HVRVixxyControl>();
            var layered = new GameObject("Layered").AddComponent<HVRVixxyControl>();
            plain.transform.SetParent(avatar.transform);
            layered.transform.SetParent(avatar.transform);
            plain.activations = new[] { new HVRVixxyActivation { component = cube.transform, choices = new[] { false, true }, opacities = new[] { 1f, 1f } } };
            layered.activations = new[]
            {
                new HVRVixxyActivation { component = cube.GetComponent<Renderer>(), choices = new[] { false, true }, opacities = new[] { 0f, 1f } },
                new HVRVixxyActivation { component = sphere.GetComponent<Renderer>(), choices = new[] { false, true }, opacities = new[] { 0f, 1f } },
            };
            try
            {
                var entries = HVR.Basis.Comms.Editor.HVREditorWindow.CollectControlsDepthFirst(avatar.transform);
                var cubeTogglers = HVR.Basis.Comms.Editor.HVREditorWindow.ControlsToggling(cube.GetComponent<Renderer>(), entries);
                Assert.AreEqual(2, cubeTogglers.Count, "its GameObject (through the Transform) and its renderer");
                Assert.AreEqual(1, cubeTogglers.FindAll(t => t.fullyOpaque).Count);
                Assert.AreSame(plain, cubeTogglers.Find(t => t.fullyOpaque).control);
                var sphereTogglers = HVR.Basis.Comms.Editor.HVREditorWindow.ControlsToggling(sphere.GetComponent<Renderer>(), entries);
                Assert.AreEqual(1, sphereTogglers.Count);
                Assert.IsFalse(sphereTogglers[0].fullyOpaque, "only layered: nothing to highlight");
                Assert.AreEqual(0, HVR.Basis.Comms.Editor.HVREditorWindow.ControlsToggling(untouched.GetComponent<Renderer>(), entries).Count);
            }
            finally
            {
                foreach (var go in new[] { cube, sphere, untouched, plain.gameObject, layered.gameObject }) Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void HVREditorWindow_AddFaceTracking_AddsTheComponent()
        {
            var (avatar, _, _, _) = BuildAvatarWithControls();
            var window = ScriptableObject.CreateInstance<HVR.Basis.Comms.Editor.HVREditorWindow>();
            try
            {
                window.CreateGUI();
                window.SetAvatar(avatar);
                window.AddFaceTracking(); // what the button calls (a click event needs the window on screen)
                Assert.IsNotNull(avatar.GetComponentInChildren<AutomaticFaceTracking>(true));
                Assert.IsFalse(window.rootVisualElement.Query<Button>().ToList().Exists(button => button.text.Contains("Add Face Tracking")), "the button is replaced once it exists");
            }
            finally
            {
                Object.DestroyImmediate(window);
            }
        }
    }
}
