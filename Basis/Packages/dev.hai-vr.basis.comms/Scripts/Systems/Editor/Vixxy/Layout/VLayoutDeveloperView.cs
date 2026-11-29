using System;
using HVR.Basis.Comms;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    public class VLayoutDeveloperView
    {
        // ReSharper disable once InconsistentNaming
        private readonly HVRVixxyControl my;
        // ReSharper disable once InconsistentNaming
        private readonly SerializedObject serializedObject;
        private readonly HVRVixxyControlEditor _editor;

        public VLayoutDeveloperView(HVRVixxyControlEditor editor)
        {
            _editor = editor;
            my = (HVRVixxyControl)editor.target;
            serializedObject = editor.serializedObject;
        }

        internal VisualElement Build()
        {
            var root = new VisualElement();
            var isPlaying = Application.isPlaying;

            var editable = new VisualElement();
            editable.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyControl.address))));
            editable.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyControl.choices))));
            editable.SetEnabled(!isPlaying);
            root.Add(editable);

            if (!isPlaying)
            {
                my.InterpolateFromChoiceApplies = false;
                my.InterpolateFromChoice = 0;
                my.InterpolateFromChoiceAmount01 = 0f;
            }

            if (isPlaying)
            {
                if (my.IsInitialized)
                {
                    root.Add(BuildPlayPreview());
                }
                root.Add(BuildRuntimeStatus());
            }

            var subjectsSp = serializedObject.FindProperty(nameof(HVRVixxyControl.subjects));
            for (var subjectIndex = 0; subjectIndex < subjectsSp.arraySize; subjectIndex++)
            {
                root.Add(BuildSubject(subjectIndex, isPlaying));
            }
            root.Add(VUI.Btn(HVRVixxyLocalizationPhrase.AddSubjectLabel, () =>
            {
                serializedObject.FindProperty(nameof(HVRVixxyControl.subjects)).arraySize += 1;
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }));

            return root;
        }

        private VisualElement BuildPlayPreview()
        {
            var box = VUI.Box(HVRVixxyControlEditor.PreviewColor);
            if (my.HasMoreThanTwoChoices)
            {
                box.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyControl.InterpolateFromChoiceApplies))));
                box.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyControl.InterpolateFromChoice))));
                box.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyControl.InterpolateFromChoiceAmount01))));
            }
            box.Add(VUI.ReadOnlyText(nameof(HVRVixxyControl.Address), my.Address));

            var objective = new Slider("Objective", my.Min(), my.Max()) { showInputField = true, value = my._objectiveValue };
            objective.RegisterValueChangedCallback(evt =>
            {
                if (!Mathf.Approximately(evt.newValue, my._objectiveValue))
                {
                    AcquisitionService.SceneInstance.Submit(my.AddressId, evt.newValue);
                }
            });
            box.Add(objective);

            Slider filtered = null;
            if (my.HasFilters())
            {
                filtered = new Slider("Filtered", my.Min(), my.Max()) { showInputField = true, value = my._actuatedValue };
                filtered.SetEnabled(false);
                box.Add(filtered);
            }

            // Runtime values change without any edit, so they are refreshed on a timer.
            VUI.Poll(box, () =>
            {
                if (my == null) return;
                if (!Mathf.Approximately(objective.value, my._objectiveValue)) objective.SetValueWithoutNotify(my._objectiveValue);
                if (filtered != null) filtered.SetValueWithoutNotify(my._actuatedValue);
            });
            return box;
        }

        private VisualElement BuildRuntimeStatus()
        {
            var box = VUI.Box(HVRVixxyControlEditor.RuntimeColorOK);
            var initialized = VUI.ReadOnlyToggle(nameof(HVRVixxyControl.IsInitialized), my.IsInitialized);
            var avatarReady = VUI.ReadOnlyToggle(nameof(HVRVixxyControl.WasAvatarReadyApplied), my.WasAvatarReadyApplied);
            var notApplied = VUI.Help(HVRVixxyLocalizationPhrase.MsgAvatarReadyNotApplied, HelpBoxMessageType.Error);
            notApplied.style.display = my.WasAvatarReadyApplied ? DisplayStyle.None : DisplayStyle.Flex;
            var wearer = VUI.ReadOnlyToggle(nameof(HVRVixxyControl.IsWearer), my.IsWearer);
            var address = VUI.ReadOnlyText(nameof(HVRVixxyControl.Address), my.Address);
            var moreThanTwo = VUI.ReadOnlyToggle(nameof(HVRVixxyControl.HasMoreThanTwoChoices), my.HasMoreThanTwoChoices);
            var actualChoices = new IntegerField(nameof(HVRVixxyControl.ActualNumberOfChoices)) { value = my.ActualNumberOfChoices };
            actualChoices.SetEnabled(false);

            box.Add(initialized);
            box.Add(avatarReady);
            box.Add(notApplied);
            box.Add(wearer);
            box.Add(address);
            box.Add(moreThanTwo);
            box.Add(actualChoices);

            VUI.Poll(box, () =>
            {
                if (my == null) return;
                initialized.SetValueWithoutNotify(my.IsInitialized);
                avatarReady.SetValueWithoutNotify(my.WasAvatarReadyApplied);
                notApplied.style.display = my.WasAvatarReadyApplied ? DisplayStyle.None : DisplayStyle.Flex;
                wearer.SetValueWithoutNotify(my.IsWearer);
                address.SetValueWithoutNotify(my.Address ?? "");
                moreThanTwo.SetValueWithoutNotify(my.HasMoreThanTwoChoices);
                actualChoices.SetValueWithoutNotify(my.ActualNumberOfChoices);
            }, 250);
            return box;
        }

        private VisualElement BuildSubject(int subjectIndex, bool isPlaying)
        {
            var subjectsPath = nameof(HVRVixxyControl.subjects);
            var subjectSp = serializedObject.FindProperty(subjectsPath).GetArrayElementAtIndex(subjectIndex);
            var box = VUI.Box();

            var header = VUI.Row();
            var title = VUI.Bold($"[{subjectIndex}] Subject");
            title.style.flexGrow = 1;
            header.Add(title);
            var delete = VUI.Btn(HVR_EditorHelpers.CrossSymbol, () =>
            {
                serializedObject.FindProperty(subjectsPath).DeleteArrayElementAtIndex(subjectIndex);
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }, HVR_EditorHelpers.DeleteButtonWidth + 4);
            VUI.TintButton(delete, Color.red);
            header.Add(delete);
            box.Add(header);

            var selectionSp = subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.selection));
            box.Add(new PropertyField(selectionSp));
            box.TrackPropertyValue(selectionSp, _ => _editor.Rebuild());
            var selection = (HVRVixxySelection)selectionSp.intValue;
            if (selection == HVRVixxySelection.Normal)
            {
                box.Add(new PropertyField(subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.targets))));
            }
            else if (selection == HVRVixxySelection.RecursiveSearch)
            {
                box.Add(new PropertyField(subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.childrenOf))));
                box.Add(new PropertyField(subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.exceptions))));
            }

            if (selection != HVRVixxySelection.Normal)
            {
                box.Add(new Label(HVRVixxyLocalizationPhrase.SampleFromLabel));
                box.Add(new PropertyField(subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.targets)))); // TODO: Only show 0th value
            }

            if (isPlaying)
            {
                var it = my.subjects[subjectIndex];
                var runtime = VUI.Box(it.IsApplicable ? HVRVixxyControlEditor.RuntimeColorOK : HVRVixxyControlEditor.RuntimeColorKO);
                runtime.Add(VUI.Bold(HVRVixxyLocalizationPhrase.RuntimeBakedDataLabel));
                runtime.Add(VUI.ReadOnlyToggle(nameof(HVRVixxySubject.IsApplicable), it.IsApplicable));
                runtime.Add(new Label(nameof(HVRVixxySubject.BakedObjects)));
                if (it.IsApplicable)
                {
                    foreach (var found in it.BakedObjects)
                    {
                        runtime.Add(VUI.ReadOnlyObject(null, found, found.GetType()));
                    }
                }
                box.Add(runtime);
            }

            var propertiesSp = subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.properties));
            box.Add(VUI.Bold($"Properties ({propertiesSp.arraySize})"));
            for (var propertyIndex = 0; propertyIndex < propertiesSp.arraySize; propertyIndex++)
            {
                var propertyBox = BuildProperty(subjectSp.propertyPath, propertyIndex, isPlaying);
                if (propertyBox != null) box.Add(propertyBox);
            }

            var path = subjectSp.propertyPath;
            AddButton(box, path, "float", () => new HVRVixxyPropertyFloat());
            AddButton(box, path, "bool", () => new HVRVixxyPropertyBool());
            AddButton(box, path, "int", () => new HVRVixxyPropertyInt());
            AddButton(box, path, nameof(Color), () => new HVRVixxyPropertyColor());
            AddButton(box, path, nameof(Vector4), () => new HVRVixxyPropertyVector4());
            AddButton(box, path, nameof(Vector3), () => new HVRVixxyPropertyVector3());
            AddButton(box, path, nameof(Quaternion), () => new HVRVixxyPropertyQuaternion());
            AddButton(box, path, nameof(Material), () => new HVRVixxyPropertyMaterial());
            AddButton(box, path, nameof(Mesh), () => new HVRVixxyPropertyMesh());
            AddButton(box, path, nameof(Texture), () => new HVRVixxyPropertyTexture());
            AddButton(box, path, "string", () => new HVRVixxyPropertyString());
            return box;
        }

        private void AddButton(VisualElement parent, string subjectPath, string name, Func<object> factoryFn)
        {
            parent.Add(VUI.Btn(string.Format(HVRVixxyLocalizationPhrase.AddPropertyOfTypeLabel, name), () =>
            {
                var propertiesSp = serializedObject.FindProperty(subjectPath).FindPropertyRelative(nameof(HVRVixxySubject.properties));
                var indexToPutData = propertiesSp.arraySize;
                propertiesSp.arraySize = indexToPutData + 1;
                propertiesSp.GetArrayElementAtIndex(indexToPutData).managedReferenceValue = factoryFn.Invoke();
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }));
        }

        private VisualElement BuildProperty(string subjectPath, int propertyIndex, bool isPlaying)
        {
            var propertiesPath = $"{subjectPath}.{nameof(HVRVixxySubject.properties)}";
            var propertiesSp = serializedObject.FindProperty(propertiesPath);
            var propertySp = propertiesSp.GetArrayElementAtIndex(propertyIndex);
            var managedReferenceValue = propertySp.managedReferenceValue;
            if (managedReferenceValue == null) return null; // SerializeReference

            var box = VUI.Box();
            var header = VUI.Row();
            box.Add(header);

            var managedReferenceValueType = managedReferenceValue.GetType();
            var inheritsFromVixxyProperty = false;
            Type genericType = null;
            {
                var currentType = managedReferenceValueType;
                while (currentType != null && currentType != typeof(object))
                {
                    if (currentType.IsGenericType && currentType.GetGenericTypeDefinition() == typeof(HVRVixxyProperty<>))
                    {
                        inheritsFromVixxyProperty = true;
                        genericType = currentType.GetGenericArguments()[0];
                        break;
                    }
                    currentType = currentType.BaseType;
                }
            }

            string headerText;
            if (inheritsFromVixxyProperty) headerText = $"[{propertyIndex}] Property of type {genericType.Name}";
            else if (managedReferenceValue is HVRVixxyPropertyBase) headerText = $"[{propertyIndex}] Specialized Property of type {managedReferenceValueType.Name}";
            else headerText = $"[{propertyIndex}] CAUTION: Not a HVRVixxyPropertyBase, type is {managedReferenceValueType.FullName}";
            var title = VUI.Bold(headerText);
            title.style.flexGrow = 1;
            header.Add(title);

            var delete = VUI.Btn(HVR_EditorHelpers.CrossSymbol, () =>
            {
                serializedObject.FindProperty(propertiesPath).DeleteArrayElementAtIndex(propertyIndex);
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }, HVR_EditorHelpers.DeleteButtonWidth + 4);
            VUI.TintButton(delete, Color.red);
            header.Add(delete);

            box.Add(new PropertyField(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.fullClassName))));
            box.Add(new PropertyField(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.variant))));
            box.Add(new PropertyField(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.propertyName))));
            if (inheritsFromVixxyProperty)
            {
                var choicesSp = propertySp.FindPropertyRelative(nameof(HVRVixxyProperty<object>.choices));
                if (my.NumberOfChoices > 2)
                {
                    var choices = my.choices;
                    if (choicesSp.arraySize < my.NumberOfChoices)
                    {
                        choicesSp.arraySize = my.NumberOfChoices;
                        serializedObject.ApplyModifiedProperties();
                    }
                    for (var choiceIndex = 0; choiceIndex < my.NumberOfChoices; choiceIndex++)
                    {
                        var descriptionTemp = choiceIndex < choices.Length ? choices[choiceIndex].title : "";
                        var description = !string.IsNullOrWhiteSpace(descriptionTemp) ? $"{descriptionTemp} (#{choiceIndex + 1})" : $"Value for #{choiceIndex + 1}";
                        box.Add(new PropertyField(choicesSp.GetArrayElementAtIndex(choiceIndex), description));
                    }
                }
                else
                {
                    box.Add(new PropertyField(choicesSp.GetArrayElementAtIndex(HVRVixxyPropertyBase.InactiveIndex), "Inactive"));
                    box.Add(new PropertyField(choicesSp.GetArrayElementAtIndex(HVRVixxyPropertyBase.ActiveIndex), "Active"));
                }
            }

            if (managedReferenceValueType == typeof(HVRVixxyPropertyColor))
            {
                box.Add(new PropertyField(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyColor.interpolation))));
            }

            if (isPlaying)
            {
                var it = (HVRVixxyPropertyBase)managedReferenceValue;
                var runtime = VUI.Box(it.IsApplicable ? HVRVixxyControlEditor.RuntimeColorOK : HVRVixxyControlEditor.RuntimeColorKO);
                runtime.Add(VUI.Bold(HVRVixxyLocalizationPhrase.RuntimeBakedDataLabel));
                runtime.Add(VUI.ReadOnlyToggle(nameof(HVRVixxyPropertyBase.IsApplicable), it.IsApplicable));
                var bakeResult = new EnumField(nameof(HVRVixxyPropertyBase.BakeResult), it.BakeResult);
                bakeResult.SetEnabled(false);
                runtime.Add(bakeResult);
                if (it.IsApplicable)
                {
                    runtime.Add(VUI.ReadOnlyText(nameof(HVRVixxyPropertyBase.FoundType), it.FoundType != null ? it.FoundType.FullName : ""));
                    var kind = new EnumField(nameof(HVRVixxyPropertyBase.KindMarker), it.KindMarker);
                    kind.SetEnabled(false);
                    runtime.Add(kind);
                    runtime.Add(new Label(nameof(HVRVixxyPropertyBase.FoundComponents)));
                    foreach (var found in it.FoundComponents)
                    {
                        runtime.Add(VUI.ReadOnlyObject(null, found, found.GetType()));
                    }
                }
                else
                {
                    runtime.Add(VUI.Help(string.Format(HVRVixxyLocalizationPhrase.MsgPropertyFailedToResolve, it.BakeResult), HelpBoxMessageType.Error));
                }
                box.Add(runtime);
            }

            return box;
        }
    }
}
