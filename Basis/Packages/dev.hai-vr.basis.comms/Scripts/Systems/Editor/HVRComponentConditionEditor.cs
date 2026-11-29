using HVR.Basis.Comms;
using HVR.Vixxy.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Systems.Editor
{
    [CustomEditor(typeof(HVRComponentCondition))]
    public class HVRComponentConditionEditor : UnityEditor.Editor
    {
        private const float TypeWidth = 60f;

        private VisualElement _content;

        public override VisualElement CreateInspectorGUI()
        {
            var root = new VisualElement();
            _content = new VisualElement();
            root.Add(_content);

            // Live edits in play mode are taken into account at once.
            root.TrackSerializedObjectValue(serializedObject, _ =>
            {
                if (!Application.isPlaying) return;
                var my = (HVRComponentCondition)target;
                my.BuildPriorities();
                my.ResetNotification();
            });
            root.RegisterCallback<AttachToPanelEvent>(_ => Undo.undoRedoPerformed += Rebuild);
            root.RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= Rebuild);

            Build();
            return root;
        }

        /// Builds the inspector again: after structural changes (priorities, subjects, types) and undo.
        internal void Rebuild()
        {
            if (_content == null || target == null) return;
            serializedObject.Update();
            _content.Clear();
            Build();
        }

        private void Build()
        {
            var prioritiesSp = serializedObject.FindProperty(nameof(HVRComponentCondition.priorities));
            var prioritiesPath = prioritiesSp.propertyPath;
            var count = prioritiesSp.arraySize;
            for (var i = 0; i < count; i++)
            {
                var index = i;
                var prioritySp = prioritiesSp.GetArrayElementAtIndex(i);
                var box = VUI.Box();

                var header = VUI.Row();
                header.Add(VUI.Bold("When", 50));
                header.Add(VUI.Bare(prioritySp.FindPropertyRelative(nameof(HVRComponentConditionPriority.condition))));
                header.Add(VUI.Btn(HVR_EditorHelpers.ArrowUpSymbol, () => Structural(() => Priorities().MoveArrayElement(index, index - 1)), HVR_EditorHelpers.SwapElementWidth, index > 0));
                header.Add(VUI.Btn(HVR_EditorHelpers.ArrowDownSymbol, () => Structural(() => Priorities().MoveArrayElement(index, index + 1)), HVR_EditorHelpers.SwapElementWidth, index < count - 1));
                header.Add(VUI.Btn(HVR_EditorHelpers.CrossSymbol, () => Structural(() => Priorities().DeleteArrayElementAtIndex(index)), HVR_EditorHelpers.DeleteButtonWidth, count > 1));
                box.Add(header);

                Subjects(box, prioritySp.FindPropertyRelative(nameof(HVRComponentConditionPriority.subjects)).propertyPath);

                box.Add(Effect(prioritySp.FindPropertyRelative(nameof(HVRComponentConditionPriority.effect)), prioritySp.FindPropertyRelative(nameof(HVRComponentConditionPriority.output))));
                _content.Add(box);

                SerializedProperty Priorities() => serializedObject.FindProperty(prioritiesPath);
            }

            _content.Add(VUI.Btn($"{HVR_EditorHelpers.PlusSymbol} {HVRVixxyLocalizationPhrase.AddChoiceLabel}", () => Structural(() =>
            {
                var sp = serializedObject.FindProperty(prioritiesPath);
                var previousOutput = sp.arraySize > 0 ? sp.GetArrayElementAtIndex(sp.arraySize - 1).FindPropertyRelative(nameof(HVRComponentConditionPriority.output)).floatValue : 0f;
                sp.arraySize += 1;
                var added = sp.GetArrayElementAtIndex(sp.arraySize - 1);
                added.FindPropertyRelative(nameof(HVRComponentConditionPriority.condition)).intValue = (int)HVRComponentConditionCheck.IsAnyEnabled;
                added.FindPropertyRelative(nameof(HVRComponentConditionPriority.effect)).intValue = (int)HVRComponentConditionEffect.OverrideValue;
                added.FindPropertyRelative(nameof(HVRComponentConditionPriority.subjects)).arraySize = 0;
                added.FindPropertyRelative(nameof(HVRComponentConditionPriority.output)).floatValue = sp.arraySize > 1 ? previousOutput + 1f : 1f;
            })));

            var otherwise = VUI.Box();
            otherwise.Add(VUI.Bold("Otherwise"));
            otherwise.Add(Effect(serializedObject.FindProperty(nameof(HVRComponentCondition.fallbackEffect)), serializedObject.FindProperty(nameof(HVRComponentCondition.fallbackOutput))));
            _content.Add(otherwise);
        }

        /// The effect, and the output value next to it when the effect overrides the value.
        private VisualElement Effect(SerializedProperty effectSp, SerializedProperty outputSp)
        {
            var row = VUI.Row();
            row.Add(VUI.Bare(effectSp));
            var output = VUI.Bare(outputSp, 80);
            output.style.display = effectSp.intValue == (int)HVRComponentConditionEffect.OverrideValue ? DisplayStyle.Flex : DisplayStyle.None;
            row.Add(output);
            row.TrackPropertyValue(effectSp, sp => output.style.display = sp.intValue == (int)HVRComponentConditionEffect.OverrideValue ? DisplayStyle.Flex : DisplayStyle.None);
            return row;
        }

        /// One row per subject: the object (a GameObject field for a Transform, otherwise the component), its type, and a remove button.
        /// Then an empty field to add a subject.
        private void Subjects(VisualElement box, string subjectsPath)
        {
            var subjectsSp = serializedObject.FindProperty(subjectsPath);
            for (var i = 0; i < subjectsSp.arraySize; i++)
            {
                var index = i;
                var elementPath = subjectsSp.GetArrayElementAtIndex(i).propertyPath;
                var component = subjectsSp.GetArrayElementAtIndex(i).objectReferenceValue as Component;

                var row = VUI.Row();
                ObjectField field;
                if (component == null || component is Transform)
                {
                    // A Transform stands for its GameObject.
                    field = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true, value = component != null ? component.gameObject : null };
                    field.tooltip = "Enabled when this GameObject is active in the hierarchy.";
                }
                else
                {
                    field = new ObjectField { objectType = typeof(Component), allowSceneObjects = true, value = component };
                    field.tooltip = HVRComponentCondition.HasEnabledState(component)
                        ? "Enabled when this component is enabled and its GameObject is active in the hierarchy."
                        : "This component has no enabled state: enabled when its GameObject is active in the hierarchy.";
                }
                field.style.flexGrow = 1;
                field.style.flexShrink = 1;
                field.RegisterValueChangedCallback(evt =>
                {
                    var picked = Resolve(evt.newValue, component);
                    if (picked == component) return;
                    Structural(() => serializedObject.FindProperty(elementPath).objectReferenceValue = picked);
                });
                row.Add(field);

                if (component != null)
                {
                    row.Add(VUI.ComponentTypeDropdown(component, picked => Structural(() => serializedObject.FindProperty(elementPath).objectReferenceValue = picked), TypeWidth));
                }
                else
                {
                    row.Add(VUI.Fixed("", TypeWidth));
                }

                row.Add(VUI.Btn(HVR_EditorHelpers.CrossSymbol, () => Structural(() => serializedObject.FindProperty(subjectsPath).DeleteArrayElementAtIndex(index)), HVR_EditorHelpers.DeleteButtonWidth));
                box.Add(row);
            }

            var addRow = VUI.Row();
            var add = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true, tooltip = "Drop a GameObject here: its Renderer is used if it has one, otherwise the GameObject itself. Use the type menu to choose another component." };
            add.style.flexGrow = 1;
            add.RegisterValueChangedCallback(evt =>
            {
                var picked = Resolve(evt.newValue, null);
                if (picked == null) return;
                Structural(() =>
                {
                    var sp = serializedObject.FindProperty(subjectsPath);
                    sp.arraySize += 1;
                    sp.GetArrayElementAtIndex(sp.arraySize - 1).objectReferenceValue = picked;
                });
            });
            addRow.Add(VUI.Fixed($"{HVR_EditorHelpers.PlusSymbol} Add", 50));
            addRow.Add(add);
            box.Add(addRow);
        }

        /// What a picked object becomes as a subject. A specific component is kept as it is. A GameObject (or Transform) picked anew
        /// uses its Renderer if it has one, otherwise its Transform; picking the GameObject the subject already belongs to changes nothing,
        /// so a subject downgraded to the GameObject with the type menu stays so.
        internal static Component Resolve(Object picked, Component current)
        {
            GameObject go;
            switch (picked)
            {
                case null: return null;
                case GameObject pickedGo: go = pickedGo; break;
                case Transform transform: go = transform.gameObject; break;
                case Component component: return component;
                default: return current;
            }
            if (current != null && current.gameObject == go) return current;
            var renderer = go.GetComponent<Renderer>();
            return renderer != null ? renderer : go.transform;
        }

        private void Structural(System.Action change)
        {
            serializedObject.Update();
            change();
            serializedObject.ApplyModifiedProperties();
            Rebuild();
        }
    }
}
