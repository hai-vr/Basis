using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Basis.Comms;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace HVR.Vixxy.Editor
{
    internal class VLayoutChangeProperties
    {
        private const int MaxSearchQueryLength = 100;
        private const string ObjectGroupIndicator = "◆";
        private static readonly Regex HasAnyNonLetterNonSpace = new Regex(@"[^A-Za-z\s]", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly HVRVixxyControl my;
        private readonly SerializedObject serializedObject;
        private readonly HVRVixxyControlEditor _editor;

        private int _selectedSubject = -1;
        private readonly Dictionary<Type, int> _typeToWhichOpened = new();
        private int _numberOfMaterialSlots; // Of the renderer of the first target
        private string[] _regionNames; // Of the BasisMeshRegionSelector of the first target, if it has one
        private string _search;

        internal VLayoutChangeProperties(HVRVixxyControlEditor editor)
        {
            _editor = editor;
            my = (HVRVixxyControl)editor.target;
            serializedObject = editor.serializedObject;
        }

        private SerializedProperty SubjectsSp => serializedObject.FindProperty(nameof(HVRVixxyControl.subjects));

        private VisualElement _detail;

        public VisualElement Build()
        {
            var root = new VisualElement();
            root.Add(VUI.Space());

            var subjectsSp = SubjectsSp;
            var subjectsPath = subjectsSp.propertyPath;
            if (_selectedSubject >= subjectsSp.arraySize) _selectedSubject = -1;

            // The list of object groups
            var list = VUI.ReorderableList(serializedObject, subjectsPath, HVRVixxyLocalizationPhrase.ObjectGroupsLabel,
                index => index < my.subjects.Length ? ComputeLabel(index, my.subjects[index]) : "",
                _selectedSubject,
                index =>
                {
                    _selectedSubject = index;
                    FillDetail();
                },
                AddSubject,
                index =>
                {
                    if (index < 0) return;
                    serializedObject.Update();
                    SubjectsSp.DeleteArrayElementAtIndex(index);
                    serializedObject.ApplyModifiedProperties();
                    _selectedSubject = -1;
                    _editor.Rebuild();
                },
                (from, to) =>
                {
                    _selectedSubject = to;
                    FillDetail();
                });
            root.Add(list);
            root.TrackSerializedObjectValue(serializedObject, _ => list.Refresh());

            _detail = new VisualElement();
            root.Add(_detail);
            FillDetail();
            root.Add(VUI.Space());
            return root;
        }

        private VixxyOverlap _overlap;

        private void FillDetail()
        {
            _overlap = new VixxyOverlap(my);
            _detail.Clear();
            if (_selectedSubject == -1 || _selectedSubject >= SubjectsSp.arraySize) return;

            _detail.Add(BuildSelectedSubject(_selectedSubject));
            _detail.Bind(serializedObject);
        }

        private void AddSubject()
        {
            var sp = SubjectsSp;
            ++sp.arraySize;
            var newIndex = sp.arraySize - 1;
            var element = sp.GetArrayElementAtIndex(newIndex);
            element.FindPropertyRelative(nameof(HVRVixxySubject.selection)).intValue = (int)HVRVixxySelection.Normal;
            element.FindPropertyRelative(nameof(HVRVixxySubject.targets)).arraySize = 0;
            element.FindPropertyRelative(nameof(HVRVixxySubject.childrenOf)).arraySize = 0;
            element.FindPropertyRelative(nameof(HVRVixxySubject.exceptions)).arraySize = 0;
            element.FindPropertyRelative(nameof(HVRVixxySubject.properties)).arraySize = 0;
            serializedObject.ApplyModifiedProperties();
            _selectedSubject = newIndex;
            _editor.Rebuild();
        }

        private VisualElement BuildSelectedSubject(int selectedIndex)
        {
            var box = VUI.Box();
            var subjectSp = SubjectsSp.GetArrayElementAtIndex(selectedIndex);
            var subject = my.subjects[selectedIndex];
            var subjectPath = subjectSp.propertyPath;

            box.Add(VUI.Bold($"{HVRVixxyLocalizationPhrase.ObjectGroupLabel} {ObjectGroupIndicator}{selectedIndex + 1}"));

            var selectionSp = subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.selection));
            var selectionField = new PropertyField(selectionSp);
            selectionField.RegisterValueChangeCallback(_ => { });
            box.Add(selectionField);
            box.TrackPropertyValue(selectionSp, _ => _editor.Rebuild());

            if (subject.selection == HVRVixxySelection.Normal)
            {
                box.Add(new Label(HVRVixxyLocalizationPhrase.ChangeTheseObjectsLabel));
                box.Add(ObjectArray(subjectPath, nameof(HVRVixxySubject.targets), typeof(GameObject), false));
            }
            else if (subject.selection == HVRVixxySelection.RecursiveSearch)
            {
                box.Add(new Label(HVRVixxyLocalizationPhrase.ChangeTheseObjectsAndTheirChildrenLabel));
                box.Add(ObjectArray(subjectPath, nameof(HVRVixxySubject.childrenOf), typeof(GameObject), false));
                box.Add(new Label(HVRVixxyLocalizationPhrase.DoNotChangeTheseObjectsLabel));
                box.Add(ObjectArray(subjectPath, nameof(HVRVixxySubject.exceptions), typeof(GameObject), false));
            }
            else if (subject.selection == HVRVixxySelection.Everything)
            {
                box.Add(VUI.Help(HVRVixxyLocalizationPhrase.MsgEverthingInContext, HelpBoxMessageType.Info));
                box.Add(new Label(HVRVixxyLocalizationPhrase.DoNotChangeTheseObjectsLabel));
                box.Add(ObjectArray(subjectPath, nameof(HVRVixxySubject.exceptions), typeof(GameObject), false));
            }

            box.Add(VUI.Space());

            var validTargets = subject.targets.Where(o => o != null).Distinct().ToArray();

            box.Add(VUI.Bold(HVRVixxyLocalizationPhrase.PropertiesLabel));
            if (subject.selection != HVRVixxySelection.Normal || subject.targets.Length > 1)
            {
                box.Add(new Label(HVRVixxyLocalizationPhrase.SampleFromLabel));
                var sample = ObjectArray(subjectPath, nameof(HVRVixxySubject.targets), typeof(GameObject), true);
                sample.SetEnabled(subject.selection != HVRVixxySelection.Normal);
                box.Add(sample);
            }

            if (validTargets.Length > 0)
            {
                var targetObject = validTargets.First();
                var (types, nonTypes) = targetObject.GetComponents<Component>()
                    .Where(component => component != null)
                    .Select(component => component.GetType())
                    .Distinct()
                    .Partition(type => HVR_VixxyPermitted.IsPermitted(type.FullName));
                types.Remove(typeof(Transform));
                types.Add(typeof(Transform));

                List<string> blendshapes = null;
                if (targetObject.TryGetComponent<SkinnedMeshRenderer>(out var smr))
                {
                    blendshapes = HVR_EditorHelpers.ListAllBlendshapes(smr);
                }
                Dictionary<MaterialPropertyType, List<string>> materialProperties = null;
                if (targetObject.TryGetComponent<Renderer>(out var renderer))
                {
                    materialProperties = HVR_EditorHelpers.ListMostMaterialProperties(renderer);
                    _numberOfMaterialSlots = renderer.sharedMaterials.Length;
                }
                else
                {
                    _numberOfMaterialSlots = 0;
                }

                _regionNames = targetObject.TryGetComponent<BasisMeshRegionSelector>(out var meshRegions) && meshRegions.data != null ? meshRegions.data.regionNames : null;

                var propertiesSp = subjectSp.FindPropertyRelative(nameof(HVRVixxySubject.properties));
                foreach (var type in types)
                {
                    if (!_typeToWhichOpened.ContainsKey(type)) _typeToWhichOpened[type] = -1;

                    var typeBox = VUI.Box();
                    typeBox.Add(BuildComponentBox(type, targetObject, subjectPath, blendshapes, materialProperties));

                    for (var propertyIndex = 0; propertyIndex < propertiesSp.arraySize; propertyIndex++)
                    {
                        var propertySp = propertiesSp.GetArrayElementAtIndex(propertyIndex);
                        if (propertySp == null) continue; // SerializeReference
                        var fullClassNameSp = propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.fullClassName));
                        if (fullClassNameSp == null) continue; // SerializeReference
                        if (fullClassNameSp.stringValue != type.FullName) continue;

                        typeBox.Add(BuildProperty(targetObject, subjectPath, propertyIndex));
                    }
                    box.Add(typeBox);
                }

                if (nonTypes.Count > 0)
                {
                    box.Add(VUI.Help("The types of the following components are not in the list of allowed types, so they cannot be modified nor toggled.", HelpBoxMessageType.Info));
                    foreach (var nonType in nonTypes)
                    {
                        box.Add(ComponentObjectField(targetObject, nonType, true));
                    }
                }
            }

            return box;
        }

        private VisualElement BuildProperty(GameObject targetObject, string subjectPath, int propertyIndex)
        {
            var propertiesSp = serializedObject.FindProperty(subjectPath).FindPropertyRelative(nameof(HVRVixxySubject.properties));
            var propertiesPath = propertiesSp.propertyPath;
            var propertySp = propertiesSp.GetArrayElementAtIndex(propertyIndex);
            var propertyPath = propertySp.propertyPath;

            var box = VUI.Box();
            var row = VUI.Row();
            box.Add(row);

            var managedReferenceValue = propertySp.managedReferenceValue;
            if (managedReferenceValue == null) return box;

            // Several controls change this property: the whole property is outlined.
            var subjects = my.subjects;
            var otherControl = _selectedSubject >= 0 && _selectedSubject < subjects.Length && propertyIndex < subjects[_selectedSubject].properties.Count
                               && _overlap.IsChangedByAnotherControl(subjects[_selectedSubject], subjects[_selectedSubject].properties[propertyIndex]);
            if (otherControl) VUI.CyanOutline(box);
            var managedReferenceValueType = managedReferenceValue.GetType();

            var inheritsFromVixxyProperty = false;
            {
                var currentType = managedReferenceValueType;
                while (currentType != null && currentType != typeof(object))
                {
                    if (currentType.IsGenericType && currentType.GetGenericTypeDefinition() == typeof(HVRVixxyProperty<>))
                    {
                        inheritsFromVixxyProperty = true;
                        break;
                    }
                    currentType = currentType.BaseType;
                }
            }

            var variantSp = propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.variant));
            var isBlendShape = variantSp.intValue == (int)HVRVixxyPropertyVariant.BlendShape;
            var isMeshRegion = variantSp.intValue == (int)HVRVixxyPropertyVariant.MeshRegion;
            if (inheritsFromVixxyProperty)
            {
                if (isBlendShape)
                {
                    row.Add(VUI.Bold("Blendshape", 100));
                }
                else if (isMeshRegion)
                {
                    row.Add(VUI.Bold("Mesh region", 100));
                }
                else
                {
                    var genericTypeName = managedReferenceValueType.Name;
                    if (genericTypeName.StartsWith("HVRVixxyProperty")) genericTypeName = genericTypeName.Substring("HVRVixxyProperty".Length);
                    row.Add(VUI.Bold(genericTypeName, 100));
                }
            }
            else if (managedReferenceValue is HVRVixxyPropertyBase)
            {
                row.Add(VUI.Bold($"Specialized Property of type {managedReferenceValueType.Name}"));
            }
            else
            {
                row.Add(VUI.Bold($"CAUTION: Not a HVRVixxyPropertyBase, type is {managedReferenceValueType.FullName}"));
            }

            if (!isBlendShape && !isMeshRegion)
            {
                var variantField = VUI.Bare(variantSp);
                variantField.SetEnabled(false);
                row.Add(variantField);
            }

            var nameField = VUI.Bare(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.propertyName)));
            nameField.SetEnabled(!(managedReferenceValue is HVRVixxyPropertyBase { variant: HVRVixxyPropertyVariant.Standard }));
            row.Add(nameField);

            // Neighbours of the same component type, to know where this property can move.
            var currentFullClassName = propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.fullClassName)).stringValue;
            var previousPropertyIndex = -1;
            var nextPropertyIndex = -1;
            for (var i = 0; i < propertiesSp.arraySize; i++)
            {
                if (i == propertyIndex) continue;
                var otherFullClassNameSp = propertiesSp.GetArrayElementAtIndex(i)?.FindPropertyRelative(nameof(HVRVixxyPropertyBase.fullClassName));
                if (otherFullClassNameSp == null || otherFullClassNameSp.stringValue != currentFullClassName) continue;

                if (i < propertyIndex) previousPropertyIndex = i;
                else if (nextPropertyIndex == -1) nextPropertyIndex = i;
            }

            row.Add(VUI.Btn(HVR_EditorHelpers.ArrowUpSymbol, () =>
            {
                serializedObject.FindProperty(propertiesPath).MoveArrayElement(propertyIndex, previousPropertyIndex);
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }, HVR_EditorHelpers.SwapElementWidth + 6, previousPropertyIndex != -1));
            row.Add(VUI.Btn(HVR_EditorHelpers.ArrowDownSymbol, () =>
            {
                serializedObject.FindProperty(propertiesPath).MoveArrayElement(propertyIndex, nextPropertyIndex);
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }, HVR_EditorHelpers.SwapElementWidth + 6, nextPropertyIndex != -1));
            row.Add(VUI.Btn(HVR_EditorHelpers.CrossSymbol, () =>
            {
                serializedObject.FindProperty(propertiesPath).DeleteArrayElementAtIndex(propertyIndex);
                serializedObject.ApplyModifiedProperties();
                _editor.Rebuild();
            }, HVR_EditorHelpers.DeleteButtonWidth + 4));

            if (managedReferenceValue is HVRVixxyPropertyColor color && color.propertyName.ToLowerInvariant().Contains("hdr"))
            {
                box.Add(VUI.Help("If you need HDR colors, then delete this property and add it again, but click on HDR when adding the property.", HelpBoxMessageType.Warning));
            }

            if (inheritsFromVixxyProperty)
            {
                var choicesSp = propertySp.FindPropertyRelative(nameof(HVRVixxyProperty<object>.choices));
                if (choicesSp.arraySize < my.NumberOfChoices)
                {
                    choicesSp.arraySize = my.NumberOfChoices;
                    serializedObject.ApplyModifiedProperties();
                }

                var opacitiesSp = propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyBase.opacities));

                var showOpacities = VixxyOverlap.ShowOpacities(otherControl, opacitiesSp);
                if (showOpacities) VUI.EnsureOpacities(serializedObject, opacitiesSp, my.NumberOfChoices); // Only then are they written into the data

                for (var choiceIndex = 0; choiceIndex < my.NumberOfChoices; choiceIndex++)
                {
                    var choicePath = choicesSp.GetArrayElementAtIndex(choiceIndex).propertyPath;
                    var choiceElementSp = serializedObject.FindProperty(choicePath);
                    var description = HVRVixxyControlEditor.EditorChoiceDescription(choiceIndex, my.choices);

                    // When the opacities show, each choice has an opacity square and its description on a first line. The value is on a second line,
                    // only when the square is on.
                    var showValue = true;
                    if (showOpacities)
                    {
                        var opacitySp = opacitiesSp.GetArrayElementAtIndex(choiceIndex);
                        showValue = opacitySp.floatValue >= 0.5f;
                        var head = VUI.Row();
                        head.Add(VUI.OpacitySquare(serializedObject, opacitySp, _editor.Rebuild));
                        head.Add(new Label(description));
                        box.Add(head);
                        if (!showValue) continue;
                        description = "";
                    }

                    var choiceRow = VUI.Row();
                    if (showOpacities) choiceRow.Add(VUI.Fixed("", VUI.OpacitySlotWidth));
                    if (managedReferenceValueType == typeof(HVRVixxyPropertyColorHDR))
                    {
                        var colorField = new ColorField(description) { showAlpha = true, hdr = true, value = choiceElementSp.colorValue };
                        colorField.style.flexGrow = 1;
                        colorField.RegisterValueChangedCallback(evt =>
                        {
                            var sp = serializedObject.FindProperty(choicePath);
                            sp.colorValue = evt.newValue;
                            serializedObject.ApplyModifiedProperties();
                        });
                        choiceRow.Add(colorField);
                    }
                    else
                    {
                        var field = new PropertyField(choiceElementSp, description);
                        field.style.flexGrow = 1;
                        choiceRow.Add(field);
                    }

                    var sampleButton = VUI.Btn("", () =>
                    {
                        var currentProperty = serializedObject.FindProperty(propertyPath);
                        if (HVR_EditorHelpers.TryCaptureProperty(targetObject, currentProperty.managedReferenceValue, currentProperty, out var capturedValue))
                        {
                            TryApplyProperty(capturedValue, serializedObject.FindProperty(choicePath));
                            serializedObject.ApplyModifiedProperties();
                            _editor.Rebuild();
                        }
                    }, 25, true, HVRVixxyLocalizationPhrase.SampleValueFromSceneLabel);
                    // An icon-only button: without text it would shrink to its padding, so the icon is a real element with a size,
                    // and the button has the height of a regular IMGUI button.
                    sampleButton.style.height = 20;
                    sampleButton.style.alignItems = Align.Center;
                    sampleButton.style.justifyContent = Justify.Center;
                    var icon = VUI.FindIcon("Import", "Refresh");
                    if (icon != null)
                    {
                        var image = new Image { image = icon, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                        image.style.width = 16;
                        image.style.height = 16;
                        sampleButton.Add(image);
                    }
                    else
                    {
                        sampleButton.text = "\u2193"; // No icon found in this version of the editor
                    }
                    choiceRow.Add(sampleButton);
                    box.Add(choiceRow);
                }
            }

            if (managedReferenceValueType == typeof(HVRVixxyPropertyColor) || managedReferenceValueType == typeof(HVRVixxyPropertyColorHDR))
            {
                box.Add(new PropertyField(propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyColor.interpolation))));
            }
            if (managedReferenceValueType == typeof(HVRVixxyPropertyQuaternion))
            {
                var interpolationSp = propertySp.FindPropertyRelative(nameof(HVRVixxyPropertyColor.interpolation));
                box.Add(new PropertyField(interpolationSp));
                if (interpolationSp.intValue == (int)HVRVixxyPropertyQuaternionInterpolation.Euler)
                {
                    // https://docs.unity3d.com/6000.4/Documentation/Manual/AnimationRotate.html#:~:text=if%20the%20rotation%20is%20greater%20than%20360%20degrees%2C%20the%20GameObject%20rotates%20fully
                    box.Add(VUI.Help("Euler interpolation allows rotations greater than 180 degrees (for example, 720 degrees).", HelpBoxMessageType.Info));
                }
            }

            return box;
        }

        private static void TryApplyProperty(object capturedValue, SerializedProperty choiceElementSp)
        {
            if (capturedValue is Color colorValue) { choiceElementSp.colorValue = colorValue; }
            else if (capturedValue is float floatValue) { choiceElementSp.floatValue = floatValue; }
            else if (capturedValue is int intValue) { choiceElementSp.intValue = intValue; }
            else if (capturedValue is Quaternion quaternionValue) { choiceElementSp.vector3Value = quaternionValue.eulerAngles; } // !!!
            else if (capturedValue is Vector4 vector4Value) { choiceElementSp.vector4Value = vector4Value; }
            else if (capturedValue is Vector3 vector3Value) { choiceElementSp.vector3Value = vector3Value; }
            else if (capturedValue is Vector2 vector2Value) { choiceElementSp.vector2Value = vector2Value; }
            else if (capturedValue is Object objectValue) { choiceElementSp.objectReferenceValue = objectValue; }
        }

        /// A list of object references with reorder / delete buttons and an "add" field.
        private VisualElement ObjectArray(string ownerPath, string arrayName, Type arrayType, bool limitToOne)
        {
            var root = new VisualElement();
            var arrayPath = $"{ownerPath}.{arrayName}";
            var arraySp = serializedObject.FindProperty(arrayPath);
            var count = arraySp.arraySize;
            var shown = limitToOne ? Math.Min(1, count) : count;

            for (var i = 0; i < shown; i++)
            {
                var index = i;
                var row = VUI.Row();
                row.Add(VUI.Bare(arraySp.GetArrayElementAtIndex(i)));
                row.Add(VUI.Btn(HVR_EditorHelpers.ArrowUpSymbol, () => MoveElement(arrayPath, index, index - 1), HVR_EditorHelpers.SwapElementWidth + 6, i != 0));
                row.Add(VUI.Btn(HVR_EditorHelpers.ArrowDownSymbol, () => MoveElement(arrayPath, index, index + 1), HVR_EditorHelpers.SwapElementWidth + 6, i != count - 1));
                row.Add(VUI.Btn(HVR_EditorHelpers.CrossSymbol, () =>
                {
                    var sp = serializedObject.FindProperty(arrayPath);
                    sp.GetArrayElementAtIndex(index).objectReferenceValue = null;
                    sp.DeleteArrayElementAtIndex(index);
                    serializedObject.ApplyModifiedProperties();
                    _editor.Rebuild();
                }, HVR_EditorHelpers.DeleteButtonWidth + 4));
                root.Add(row);
            }

            if (!limitToOne || count == 0)
            {
                var addRow = VUI.Row();
                addRow.Add(VUI.Fixed(HVR_EditorHelpers.PlusSymbol, 15));
                var addField = new ObjectField { objectType = arrayType, allowSceneObjects = true };
                addField.style.flexGrow = 1;
                addField.RegisterValueChangedCallback(evt =>
                {
                    if (evt.newValue == null) return;
                    var sp = serializedObject.FindProperty(arrayPath);
                    var newIndex = sp.arraySize;
                    sp.InsertArrayElementAtIndex(newIndex);
                    sp.GetArrayElementAtIndex(newIndex).objectReferenceValue = evt.newValue;
                    serializedObject.ApplyModifiedProperties();
                    _editor.Rebuild();
                });
                addRow.Add(addField);
                addRow.Add(VUI.Fixed("", 25));
                root.Add(addRow);
            }
            return root;
        }

        private void MoveElement(string arrayPath, int from, int to)
        {
            serializedObject.FindProperty(arrayPath).MoveArrayElement(from, to);
            serializedObject.ApplyModifiedProperties();
            _editor.Rebuild();
        }

        private VisualElement BuildComponentBox(Type targetedType, GameObject targetObject, string subjectPath,
            List<string> blendshapes, Dictionary<MaterialPropertyType, List<string>> materialProperties)
        {
            var root = new VisualElement();
            root.Add(ComponentObjectField(targetObject, targetedType, true));

            var isRenderer = typeof(Renderer).IsAssignableFrom(targetedType);
            var isSkinnedMeshRenderer = targetedType == typeof(SkinnedMeshRenderer);

            // Tabs: -1 = closed, 0 = properties, 1 = material, 2 = blendshapes (those that apply, in order)
            var tabs = new List<(string label, int id)> { (HVRVixxyLocalizationPhrase.JustPropertiesLabel, 0) };
            if (isRenderer) tabs.Add((HVRVixxyLocalizationPhrase.MaterialLabel, 1));
            if (isSkinnedMeshRenderer) tabs.Add((HVRVixxyLocalizationPhrase.BlendshapesLabel, 2));
            if (targetedType == typeof(BasisMeshRegionSelector)) tabs.Add((HVRVixxyLocalizationPhrase.MeshRegionsLabel, 3));

            var content = new VisualElement();
            var tabRow = VUI.Row();
            var labels = new List<string>();
            foreach (var tab in tabs) labels.Add(tab.label);
            ToggleButtonGroup group = null;
            int IndexOfOpened()
            {
                for (var i = 0; i < tabs.Count; i++)
                {
                    if (_typeToWhichOpened[targetedType] == tabs[i].id) return i;
                }
                return -1;
            }
            void Fill()
            {
                content.Clear();
                VUI.SetToolbar(group, tabs.Count, IndexOfOpened());
                if (_typeToWhichOpened[targetedType] != -1)
                {
                    FillTabContent(content, targetedType, subjectPath, blendshapes, materialProperties, Fill);
                }
            }
            group = VUI.Toolbar(labels, IndexOfOpened(), index =>
            {
                _typeToWhichOpened[targetedType] = tabs[index].id;
                Fill();
            });
            group.style.flexGrow = 1;
            tabRow.Add(group);
            tabRow.Add(VUI.Btn("_", () =>
            {
                _typeToWhichOpened[targetedType] = -1;
                Fill();
            }, 25));
            root.Add(tabRow);
            root.Add(content);
            Fill();
            return root;
        }

        private void FillTabContent(VisualElement content, Type targetedType, string subjectPath,
            List<string> blendshapes, Dictionary<MaterialPropertyType, List<string>> materialProperties, Action refreshSelf)
        {
            var which = _typeToWhichOpened[targetedType];
            var isRenderer = typeof(Renderer).IsAssignableFrom(targetedType);
            var isSkinnedMeshRenderer = targetedType == typeof(SkinnedMeshRenderer);

            // The search only filters the result list, so typing does not rebuild the field that has focus.
            var results = new VisualElement();
            var searchField = new TextField(HVRVixxyLocalizationPhrase.SearchLabel) { value = _search ?? "" };
            searchField.RegisterValueChangedCallback(evt =>
            {
                _search = evt.newValue;
                results.Clear();
                FillResults(results, which, targetedType, subjectPath, blendshapes, materialProperties, isRenderer, isSkinnedMeshRenderer);
            });
            content.Add(searchField);
            content.Add(results);
            FillResults(results, which, targetedType, subjectPath, blendshapes, materialProperties, isRenderer, isSkinnedMeshRenderer);
        }

        private void AddProperty(string subjectPath, object managedReferenceValue)
        {
            var propertiesSp = serializedObject.FindProperty(subjectPath).FindPropertyRelative(nameof(HVRVixxySubject.properties));
            var indexToPutData = propertiesSp.arraySize;
            propertiesSp.arraySize = indexToPutData + 1;
            propertiesSp.GetArrayElementAtIndex(indexToPutData).managedReferenceValue = managedReferenceValue;
            serializedObject.ApplyModifiedProperties();
            _editor.Rebuild();
        }

        private void FillResults(VisualElement results, int which, Type targetedType, string subjectPath,
            List<string> blendshapes, Dictionary<MaterialPropertyType, List<string>> materialProperties, bool isRenderer, bool isSkinnedMeshRenderer)
        {
            var hasSearch = !string.IsNullOrEmpty(_search) && _search.Length < MaxSearchQueryLength && (_search.Length >= 3 || (_search.Length == 2 && HasAnyNonLetterNonSpace.IsMatch(_search)) || _search.StartsWith(" "));

            if (which == 0)
            {
                var props = targetedType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.NonPublic)
                    .Where(prop => prop.CanWrite)
                    .Select(prop => new VProp
                    {
                        name = prop.Name,
                        type = prop.PropertyType,
                        isPermitted = HVR_VixxyPermitted.AllowArbitraryPropertyAccess || HVR_VixxyPermitted.IsStandardAccessPermitted(targetedType.FullName, prop.Name),
                        isStoredTypeSupported = IsStoredTypeSupported(prop.PropertyType)
                    })
                    .Distinct()
                    .OrderBy(prop => !prop.isPermitted)
                    .ThenBy(prop => !prop.isStoredTypeSupported)
                    .ThenBy(prop => prop.type.FullName)
                    .ThenBy(tuple => tuple.name)
                    .ToList();

                foreach (var prop in props)
                {
                    if (!prop.isPermitted && !HVRVixxyControlEditor._developerViewFoldout) continue;

                    var row = VUI.Row();
                    var nameField = new TextField { value = prop.name, isReadOnly = true };
                    nameField.style.flexGrow = 1;
                    row.Add(nameField);
                    var typeText = prop.type.IsEnum ? $"enum {prop.type.Name}" : prop.isStoredTypeSupported ? prop.type.Name : $"{prop.type.Name} (not supported)";
                    var typeField = new TextField { value = typeText, isReadOnly = true };
                    typeField.style.flexGrow = 1;
                    row.Add(typeField);
                    var capturedProp = prop;
                    row.Add(VUI.Btn(HVR_EditorHelpers.PlusSymbol, () =>
                    {
                        var value = ToPropertyOrNull(targetedType, capturedProp);
                        if (value != null) AddProperty(subjectPath, value);
                    }, HVR_EditorHelpers.PlusButtonWidth + 6));
                    row.SetEnabled(prop.isPermitted);
                    results.Add(row);
                }
            }

            if (which == 2 && isSkinnedMeshRenderer && blendshapes != null)
            {
                object NewBlendshape(string blendshape) => new HVRVixxyPropertyFloat
                {
                    fullClassName = targetedType.FullName,
                    variant = HVRVixxyPropertyVariant.BlendShape,
                    propertyName = blendshape,
                };
                results.Add(VUI.Btn($"+ {HVRVixxyLocalizationPhrase.AddArbitraryBlendshapeLabel}", () => AddProperty(subjectPath, NewBlendshape(""))));
                foreach (var blendshape in blendshapes)
                {
                    if (hasSearch && !IsSearchMatch(blendshape)) continue;

                    var row = VUI.Row();
                    var nameField = new TextField { value = blendshape, isReadOnly = true };
                    nameField.style.flexGrow = 1;
                    row.Add(nameField);
                    var name = blendshape;
                    row.Add(VUI.Btn(HVRVixxyLocalizationPhrase.AddLabel, () => AddProperty(subjectPath, NewBlendshape(name)), 60));
                    results.Add(row);
                }
            }

            if (which == 3 && targetedType == typeof(BasisMeshRegionSelector))
            {
                HVRVixxyPropertyBool NewRegion(string regionName) => new HVRVixxyPropertyBool
                {
                    fullClassName = targetedType.FullName,
                    variant = HVRVixxyPropertyVariant.MeshRegion,
                    propertyName = regionName,
                };
                // The name can be typed in afterwards (the name field of the property stays editable), even when no data is assigned yet.
                results.Add(VUI.Btn($"+ {HVRVixxyLocalizationPhrase.AddArbitraryRegionLabel}", () => AddProperty(subjectPath, NewRegion(""))));
                foreach (var regionName in _regionNames ?? System.Array.Empty<string>())
                {
                    if (hasSearch && !IsSearchMatch(regionName)) continue;

                    var name = regionName;
                    var row = VUI.Row();
                    var nameField = new TextField { value = name, isReadOnly = true };
                    nameField.style.flexGrow = 1;
                    row.Add(nameField);
                    row.Add(VUI.Btn(HVRVixxyLocalizationPhrase.AddLabel, () => AddProperty(subjectPath, NewRegion(name)), 60));
                    results.Add(row);
                }
            }

            if (which == 1 && isRenderer && _numberOfMaterialSlots > 0)
            {
                results.Add(VUI.Bold(HVRVixxyLocalizationPhrase.MaterialSlotsLabel));
                for (var slot = 0; slot < _numberOfMaterialSlots; slot++)
                {
                    var slotNumber = slot;
                    var row = VUI.Row();
                    var nameField = new TextField { value = $"Material #{slotNumber}", isReadOnly = true };
                    nameField.style.flexGrow = 1;
                    row.Add(nameField);
                    row.Add(VUI.Btn(HVRVixxyLocalizationPhrase.AddLabel, () => AddProperty(subjectPath, new HVRVixxyPropertyMaterial
                    {
                        fullClassName = targetedType.FullName,
                        variant = HVRVixxyPropertyVariant.Standard,
                        propertyName = $"{HVRVixxyControl.MaterialSwapPrefix}{slotNumber}]",
                    }), 60));
                    results.Add(row);
                }
            }

            if (which == 1 && isRenderer && materialProperties != null)
            {
                foreach (var mptypeToProperties in materialProperties)
                {
                    if (mptypeToProperties.Value.Count <= 0) continue;

                    results.Add(VUI.Bold(mptypeToProperties.Key.ToString()));
                    var mptype = mptypeToProperties.Key;
                    foreach (var materialProperty in mptypeToProperties.Value)
                    {
                        if (hasSearch && !IsSearchMatch(materialProperty)) continue;

                        var propertyName = materialProperty;
                        var row = VUI.Row();
                        var nameField = new TextField { value = propertyName, isReadOnly = true };
                        nameField.style.flexGrow = 1;
                        row.Add(nameField);
                        row.Add(VUI.Btn(mptype == MaterialPropertyType.Vector ? "Vector4" : HVRVixxyLocalizationPhrase.AddLabel,
                            () => AddProperty(subjectPath, GenerateProperty(mptype, targetedType, propertyName)), 55));
                        if (mptype == MaterialPropertyType.Vector)
                        {
                            row.Add(VUI.Btn("HDR", () => AddProperty(subjectPath, new HVRVixxyPropertyColorHDR
                            {
                                fullClassName = targetedType.FullName,
                                variant = HVRVixxyPropertyVariant.MaterialProperty,
                                propertyName = propertyName,
                            }), 55));
                            row.Add(VUI.Btn("Color", () => AddProperty(subjectPath, new HVRVixxyPropertyColor
                            {
                                fullClassName = targetedType.FullName,
                                variant = HVRVixxyPropertyVariant.MaterialProperty,
                                propertyName = propertyName,
                            }), 55));
                        }
                        results.Add(row);
                    }
                }
            }
        }

        private static VisualElement ComponentObjectField(GameObject targetObject, Type targetedType, bool disabled)
        {
            VisualElement field;
            if (typeof(Component).IsAssignableFrom(targetedType))
            {
                targetObject.TryGetComponent(targetedType, out var foundComp);
                field = new ObjectField { objectType = targetedType, allowSceneObjects = true, value = foundComp };
            }
            else if (targetedType == typeof(GameObject))
            {
                field = new ObjectField { objectType = typeof(GameObject), allowSceneObjects = true, value = targetObject };
            }
            else
            {
                field = new TextField { value = targetedType.Name };
            }
            field.SetEnabled(!disabled);
            return field;
        }

        private static object ToPropertyOrNull(Type targetedType, VProp prop)
        {
            var memberInfo = prop.type;
            if (memberInfo == typeof(string))
            {
                return new HVRVixxyPropertyString
                {
                    fullClassName = targetedType.FullName,
                    variant = HVRVixxyPropertyVariant.Standard,
                    propertyName = prop.name,
                };
            }
            if (memberInfo == typeof(Quaternion))
            {
                return new HVRVixxyPropertyQuaternion
                {
                    fullClassName = targetedType.FullName,
                    variant = HVRVixxyPropertyVariant.Standard,
                    propertyName = prop.name,
                };
            }
            if (memberInfo == typeof(Vector3))
            {
                return new HVRVixxyPropertyVector3
                {
                    fullClassName = targetedType.FullName,
                    variant = HVRVixxyPropertyVariant.Standard,
                    propertyName = prop.name,
                };
            }
            return null;
        }

        private static bool IsStoredTypeSupported(Type type)
        {
            return type == typeof(float)
                   || type == typeof(bool)
                   || type == typeof(int)
                   || type == typeof(short)
                   || type == typeof(string)
                   || type == typeof(Material)
                   || type == typeof(Mesh)
                   || type == typeof(Vector2)
                   || type == typeof(Vector3)
                   || type == typeof(Vector4)
                   || type == typeof(Vector2Int)
                   || type == typeof(Vector3Int)
                   || type == typeof(Color)
                   || type == typeof(Color32)
                   || type == typeof(Quaternion)
                   || type.IsEnum
                   || type == typeof(Material[]);
        }

        private static HVRVixxyPropertyBase GenerateProperty(MaterialPropertyType mptype, Type targetedType, string materialProperty)
        {
            switch (mptype)
            {
                case MaterialPropertyType.Float:
                    return new HVRVixxyPropertyFloat
                    {
                        fullClassName = targetedType.FullName,
                        variant = HVRVixxyPropertyVariant.MaterialProperty,
                        propertyName = materialProperty,
                    };
                case MaterialPropertyType.Int:
                    return new HVRVixxyPropertyInt
                    {
                        fullClassName = targetedType.FullName,
                        variant = HVRVixxyPropertyVariant.MaterialProperty,
                        propertyName = materialProperty,
                    };
                case MaterialPropertyType.Vector:
                    return new HVRVixxyPropertyVector4
                    {
                        fullClassName = targetedType.FullName,
                        variant = HVRVixxyPropertyVariant.MaterialProperty,
                        propertyName = materialProperty,
                    };
                case MaterialPropertyType.Texture:
                    return new HVRVixxyPropertyTexture
                    {
                        fullClassName = targetedType.FullName,
                        variant = HVRVixxyPropertyVariant.MaterialProperty,
                        propertyName = materialProperty,
                    };
                case MaterialPropertyType.Matrix:
                case MaterialPropertyType.ConstantBuffer:
                case MaterialPropertyType.ComputeBuffer:
                default:
                    throw new ArgumentOutOfRangeException(nameof(mptype), mptype, null);
            }
        }

        private bool IsSearchMatch(string isPropertyNameMatch)
        {
            var propertyName = isPropertyNameMatch.ToLowerInvariant();
            return (_search ?? "").ToLowerInvariant().Split(' ').All(needle => propertyName.Contains(needle));
        }

        private static string ComputeLabel(int index, HVRVixxySubject subject)
        {
            // FIXME: This is an expensive way to avoid showing ghost classes
            var mainTargetFullClassNames = subject.targets != null && subject.targets.Length > 0 && subject.targets[0] != null ? subject.targets[0].GetComponents<Component>()
                // GetComponents may contain null values for unloadable MonoBehaviours
                .Where(component => component != null)
                .Select(component => component.GetType().FullName)
                .Distinct()
                .ToArray() : Array.Empty<string>();

            var classNames = subject.properties
                .Where(property => property != null) // SerializeReference
                .Select(property => property.fullClassName)
                .Distinct()
                .Where(fullClassName => mainTargetFullClassNames.Any(existingFullClassNamesInTarget => fullClassName == existingFullClassNamesInTarget))
                .Select(s => s.LastIndexOf('.') != -1 ? s.Substring(s.LastIndexOf('.') + 1) : s)
                .ToArray();

            if (subject.selection == HVRVixxySelection.Normal)
            {
                var targetNames = subject.targets.Where(o => o != null).Select(o => o.name).ToArray();
                return
                    ObjectGroupIndicator + $"{index + 1} {(targetNames.Length > 1 ? $"[{targetNames.Length} objects] " : "")}{string.Join(", ", targetNames)} ({string.Join(", ", classNames)})";
            }
            else
            {
                var label = subject.selection == HVRVixxySelection.RecursiveSearch ? HVRVixxyLocalizationPhrase.RecursiveSearchLabel : HVRVixxyLocalizationPhrase.EverythingLabel;
                return ObjectGroupIndicator + $"{index + 1} {label}: {(classNames.Length > 1 ? $"[{classNames.Length} types] " : "")}{string.Join(", ", classNames)}";
            }
        }
    }

    internal class VProp
    {
        public string name;
        public Type type;
        public bool isPermitted;
        public bool isStoredTypeSupported;
    }
}
