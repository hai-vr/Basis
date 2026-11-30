using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    internal class VLayoutToggleObjects
    {
        private const float CheckWidth = 18f;
        // Compared by name, so that Vixxy does not depend on the JiggleRig package.
        private const string JiggleRigTypeName = "GatorDragonGames.JigglePhysics.JiggleRig";

        private readonly HVRVixxyControl my;
        private readonly SerializedObject serializedObject;
        private readonly HVRVixxyControlEditor _editor;

        internal VLayoutToggleObjects(HVRVixxyControlEditor editor)
        {
            _editor = editor;
            my = (HVRVixxyControl)editor.target;
            serializedObject = editor.serializedObject;
        }

        private VixxyOverlap _overlap;

        internal VisualElement Build()
        {
            _overlap = new VixxyOverlap(my);
            var root = new VisualElement();
            root.Add(VUI.Space());

            // The titles of the choices, each one indented so that it lines up with its own column.
            for (var choiceIndex = 0; choiceIndex < my.NumberOfChoices; choiceIndex++)
            {
                if (string.IsNullOrWhiteSpace(my.choices[choiceIndex].title)) continue;

                var row = VUI.Row();
                for (var i = 0; i < choiceIndex; i++) row.Add(VUI.Fixed("", CheckWidth));
                row.Add(new Label($"#{choiceIndex + 1} {my.choices[choiceIndex].title}"));
                root.Add(row);
            }

            var header = VUI.Row();
            for (var choiceIndex = 0; choiceIndex < my.NumberOfChoices; choiceIndex++)
            {
                header.Add(VUI.Fixed($"#{choiceIndex + 1}", CheckWidth));
            }
            header.Add(new Label(HVRVixxyLocalizationPhrase.AffectTheseObjectsLabel));
            root.Add(header);

            DisplayActivations(root, serializedObject.FindProperty(nameof(HVRVixxyControl.activations)), false);
            root.Add(VUI.Space());

            return root;
        }

        private static PropertyField Checkbox(SerializedProperty choiceSp)
        {
            var toggle = new PropertyField(choiceSp, "");
            toggle.style.width = CheckWidth;
            toggle.style.minWidth = CheckWidth;
            return toggle;
        }

        private void DisplayActivations(VisualElement root, SerializedProperty activationsSp, bool showThoseActive)
        {
            var activationsPath = activationsSp.propertyPath;
            var count = activationsSp.arraySize;
            for (var i = 0; i < count; i++)
            {
                var index = i;
                var activationSp = activationsSp.GetArrayElementAtIndex(i);
                var choicesSp = activationSp.FindPropertyRelative(nameof(HVRVixxyActivation.choices));
                var componentSp = activationSp.FindPropertyRelative(nameof(HVRVixxyActivation.component));
                var componentPath = componentSp.propertyPath;
                var component = componentSp.objectReferenceValue as Component;

                var opacitiesSp = activationSp.FindPropertyRelative(nameof(HVRVixxyActivation.opacities));

                // When another control also toggles this object, or when it is not fully opaque, each choice is a tri-state checkbox
                // (see VUI.TriStateToggle). Otherwise it is a regular checkbox, as always.
                var toggledByAnother = _overlap.IsToggledByAnotherControl(component);
                var showOpacities = VixxyOverlap.ShowOpacities(toggledByAnother, opacitiesSp);
                if (showOpacities) VUI.EnsureOpacities(serializedObject, opacitiesSp, choicesSp.arraySize); // Only then are they written into the data
                var row = VUI.Row();
                if (toggledByAnother) VUI.CyanOutline(row); // Several controls toggle this object
                for (var choiceIndex = 0; choiceIndex < choicesSp.arraySize; choiceIndex++)
                {
                    if (showOpacities)
                    {
                        row.Add(VUI.TriStateToggle(serializedObject, choicesSp.GetArrayElementAtIndex(choiceIndex), opacitiesSp.GetArrayElementAtIndex(choiceIndex), _editor.Rebuild));
                    }
                    else
                    {
                        row.Add(Checkbox(choicesSp.GetArrayElementAtIndex(choiceIndex)));
                    }
                }

                if (component != null && component.GetType() == typeof(Transform))
                {
                    // A Transform stands for its GameObject.
                    var objectField = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true, value = component.gameObject };
                    objectField.style.flexGrow = 1;
                    objectField.RegisterValueChangedCallback(evt =>
                    {
                        var picked = evt.newValue;
                        if (picked == null || picked == component.gameObject) return;
                        var sp = serializedObject.FindProperty(componentPath);
                        sp.objectReferenceValue = picked is GameObject go ? go.transform : picked;
                        serializedObject.ApplyModifiedProperties();
                        _editor.Rebuild();
                    });
                    row.Add(objectField);
                }
                else
                {
                    row.Add(VUI.Bare(componentSp));
                }

                row.Add(VUI.Bare(activationSp.FindPropertyRelative(nameof(HVRVixxyActivation.threshold)), 70));

                if (component != null)
                {
                    row.Add(VUI.ComponentTypeDropdown(component, picked =>
                    {
                        serializedObject.FindProperty(componentPath).objectReferenceValue = picked;
                        serializedObject.ApplyModifiedProperties();
                        _editor.Rebuild();
                    }, 60));
                }
                else
                {
                    row.Add(VUI.Fixed("", 60));
                }

                row.Add(VUI.Btn(HVR_EditorHelpers.ArrowUpSymbol, () =>
                {
                    serializedObject.FindProperty(activationsPath).MoveArrayElement(index, index - 1);
                    serializedObject.ApplyModifiedProperties();
                    _editor.Rebuild();
                }, HVR_EditorHelpers.SwapElementWidth + 6, i != 0));
                row.Add(VUI.Btn(HVR_EditorHelpers.ArrowDownSymbol, () =>
                {
                    serializedObject.FindProperty(activationsPath).MoveArrayElement(index, index + 1);
                    serializedObject.ApplyModifiedProperties();
                    _editor.Rebuild();
                }, HVR_EditorHelpers.SwapElementWidth + 6, i != count - 1));
                row.Add(VUI.Btn(HVR_EditorHelpers.CrossSymbol, () =>
                {
                    var sp = serializedObject.FindProperty(activationsPath);
                    sp.GetArrayElementAtIndex(index).FindPropertyRelative(nameof(HVRVixxyActivation.component)).objectReferenceValue = null;
                    sp.DeleteArrayElementAtIndex(index);
                    serializedObject.ApplyModifiedProperties();
                    _editor.Rebuild();
                }, HVR_EditorHelpers.DeleteButtonWidth + 4));
                root.Add(row);

                if (component != null && !HVR_VixxyPermitted.IsPermitted(component.GetType().FullName))
                {
                    root.Add(VUI.Help($"The type of the component {component.GetType().Name} is not in the list of allowed types, so it cannot be toggled.", HelpBoxMessageType.Error));
                }
            }

            var addRow = VUI.Row();
            addRow.Add(VUI.Fixed(HVR_EditorHelpers.PlusSymbol, 15));
            var addField = new ObjectField { objectType = typeof(Component), allowSceneObjects = true };
            addField.style.flexGrow = 1;
            addField.RegisterValueChangedCallback(evt =>
            {
                var newComponent = evt.newValue as Component;
                if (newComponent == null) return;
                newComponent = PreferredTargetOf(newComponent);

                var sp = serializedObject.FindProperty(activationsPath);
                var newIndex = sp.arraySize;
                sp.InsertArrayElementAtIndex(newIndex);
                var newElementSp = sp.GetArrayElementAtIndex(newIndex);
                var newChoicesSp = newElementSp.FindPropertyRelative(nameof(HVRVixxyActivation.choices));
                newChoicesSp.ClearArray();
                newChoicesSp.arraySize = my.NumberOfChoices;
                newChoicesSp.GetArrayElementAtIndex(HVRVixxyPropertyBase.ActiveIndex).boolValue = showThoseActive;
                newChoicesSp.GetArrayElementAtIndex(HVRVixxyPropertyBase.InactiveIndex).boolValue = !showThoseActive;
                // The new element is a copy of the last one: its opacities start over, opaque by default.
                var newOpacitiesSp = newElementSp.FindPropertyRelative(nameof(HVRVixxyActivation.opacities));
                newOpacitiesSp.arraySize = my.NumberOfChoices;
                for (var i = 0; i < my.NumberOfChoices; i++) newOpacitiesSp.GetArrayElementAtIndex(i).floatValue = 1f;
                newElementSp.FindPropertyRelative(nameof(HVRVixxyActivation.component)).objectReferenceValue = newComponent;
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            });
            addRow.Add(addField);
            root.Add(addRow);
        }

        /// Prioritize JiggleRig toggles.
        private static Component PreferredTargetOf(Component added)
        {
            if (added is not Transform) return added;

            foreach (var component in added.GetComponents<Component>())
            {
                if (component != null && component.GetType().FullName == JiggleRigTypeName) return component;
            }
            return added;
        }
    }
}
