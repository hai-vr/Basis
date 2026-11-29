using Unity.Scripting.LifecycleManagement;
using System.Linq;
using HVR.Basis.Comms;
using HVR.Basis.Comms.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    [CustomEditor(typeof(HVRVixxyControl))]
    [NoAutoStaticsCleanup]
    public class HVRVixxyControlEditor : UnityEditor.Editor
    {
        internal static readonly Color PreviewColor = new Color(0.65f, 1f, 0.56f);
        internal static readonly Color RuntimeColorOK = Color.cyan;
        internal static readonly Color RuntimeColorKO = new Color(1f, 0.72f, 0f);
        internal static readonly Color FilledColor = new Color(0.76f, 0.97f, 0.74f);

        public static bool _advancedSettingsFoldout;
        public static bool _toggleObjectsFoldout;
        public static bool _changePropertiesFoldout;
        public static bool _filtersFoldout;
        public static bool _developerViewFoldout;

        private VLayoutSettings _settings;
        private VLayoutChangeProperties _changeProperties;
        private VLayoutToggleObjects _toggleObjects;
        private VLayoutFilters _filters;
        private VLayoutDeveloperView _developerView;

        private VisualElement _content;

        private void OnEnable()
        {
            _settings = new VLayoutSettings(this);
            _changeProperties = new VLayoutChangeProperties(this);
            _toggleObjects = new VLayoutToggleObjects(this);
            _filters = new VLayoutFilters(this);
            _developerView = new VLayoutDeveloperView(this);
        }

        public override VisualElement CreateInspectorGUI()
        {
            var my = (HVRVixxyControl)target;
            HVRAvatarCommsEditor.EnsureAvatarHasPrefab(my.transform);

            var root = new VisualElement();
            _content = new VisualElement();
            root.Add(_content);

            // These change what is shown, so the inspector is built again when they change.
            foreach (var path in new[]
                     {
                         nameof(HVRVixxyControl.transition),
                         nameof(HVRVixxyControl.networked),
                         nameof(HVRVixxyControl.advancedNetworking),
                         $"{nameof(HVRVixxyControl.address)}.{nameof(HVRAddressSelector.path)}",
                         $"{nameof(HVRVixxyControl.address)}.{nameof(HVRAddressSelector.asset)}",
                     })
            {
                root.TrackPropertyValue(serializedObject.FindProperty(path), _ => Rebuild());
            }

            // Live edits in play mode bake the control again.
            root.TrackSerializedObjectValue(serializedObject, _ =>
            {
                if (Application.isPlaying) ((HVRVixxyControl)target).DebugOnly_ReBakeControl();
            });

            root.RegisterCallback<AttachToPanelEvent>(_ => Undo.undoRedoPerformed += Rebuild);
            root.RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= Rebuild);

            BuildContent();
            return root;
        }

        /// Builds the whole inspector again. Used after structural changes (choices, subjects, arrays) and undo.
        internal void Rebuild()
        {
            if (_content == null || target == null) return;
            serializedObject.Update();
            _content.Clear();
            BuildContent();
        }

        private void BuildContent()
        {
            var my = (HVRVixxyControl)target;

            if (Application.isPlaying)
            {
                _content.Add(VUI.Help(HVRVixxyLocalizationPhrase.MsgCannotEditInPlayMode, HelpBoxMessageType.Warning));
            }

            _content.Add(_settings.BuildChoices());
            _content.Add(_settings.BuildSettings());

            var toggleObjects = VUI.MakeFoldout(HVRVixxyLocalizationPhrase.ToggleObjectsViewLabel, _toggleObjectsFoldout, value => _toggleObjectsFoldout = value, my.activations.Length > 0, FilledColor);
            toggleObjects.Add(_toggleObjects.Build());
            _content.Add(toggleObjects);

            var changeProperties = VUI.MakeFoldout(HVRVixxyLocalizationPhrase.ChangePropertiesViewLabel, _changePropertiesFoldout, value => _changePropertiesFoldout = value, my.subjects.Length > 0, FilledColor);
            changeProperties.Add(_changeProperties.Build());
            _content.Add(changeProperties);

            _content.Add(VUI.Space());
            _content.Add(VUI.Bold(HVRVixxyLocalizationPhrase.AdvancedLabel));
            var advanced = VUI.MakeFoldout(HVRVixxyLocalizationPhrase.AddressAndNetworking, _advancedSettingsFoldout, value => _advancedSettingsFoldout = value);
            advanced.Add(_settings.BuildAdvancedSettings());
            _content.Add(advanced);

            if (my.transition == HVRVixxyTransitionMode.Advanced)
            {
                var filters = VUI.MakeFoldout(HVRVixxyLocalizationPhrase.AdvancedTransitionLabel, _filtersFoldout, value => _filtersFoldout = value, my.filters.Count > 0, FilledColor);
                filters.Add(_filters.Build());
                _content.Add(filters);
            }

            _content.Add(VUI.Space());
            _content.Add(VUI.Bold(HVRVixxyLocalizationPhrase.DebugLabel));
            var developer = VUI.MakeFoldout(HVRVixxyLocalizationPhrase.DeveloperViewLabel, _developerViewFoldout, value => _developerViewFoldout = value);
            developer.Add(_developerView.Build());
            var defaultInspector = new VisualElement();
            InspectorElement.FillDefaultInspector(defaultInspector, serializedObject, this);
            developer.Add(defaultInspector);
            _content.Add(developer);

            _content.Bind(serializedObject);
        }

        public static void LayoutAddressSelector(SerializedProperty property)
        {
            var assetSp = property.FindPropertyRelative(nameof(HVRAddressSelector.asset));
            var pathSp = property.FindPropertyRelative(nameof(HVRAddressSelector.path));

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Address", GUILayout.Width(100));

            if (assetSp.objectReferenceValue != null)
            {
                EditorGUI.BeginDisabledGroup(true);
                EditorGUILayout.TextField(((HVRAddress)assetSp.objectReferenceValue).AsPath());
                EditorGUI.EndDisabledGroup();
            }
            else
            {
                EditorGUILayout.PropertyField(pathSp, GUIContent.none);
            }

            EditorGUI.BeginDisabledGroup(!string.IsNullOrWhiteSpace(pathSp.stringValue));
            EditorGUILayout.PropertyField(assetSp, GUIContent.none);
            EditorGUI.EndDisabledGroup();

            EditorGUI.BeginDisabledGroup(string.IsNullOrWhiteSpace(pathSp.stringValue) && assetSp.objectReferenceValue == null);
            if (GUILayout.Button(HVR_EditorHelpers.CrossSymbol, GUILayout.Width(HVR_EditorHelpers.DeleteButtonWidth)))
            {
                assetSp.objectReferenceValue = null;
                pathSp.stringValue = "";
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.EndHorizontal();
        }

        public void AddChoice()
        {
            var my = (HVRVixxyControl)target;
            Undo.RecordObject(my, HVRVixxyLocalizationPhrase.AddChoiceLabel);
            my.choices = my.choices.Concat(new[] { new HVRVixxyChoiceControl
            {
                value = my.choices.Length
            } }).ToArray();
            var newNumberOfChoices = my.choices.Length;

            foreach (var activation in my.activations)
            {
                var last = activation.choices.Last();
                activation.choices = activation.choices.Concat(new[] { last }).ToArray();
                activation.EnsureOpacityCount(newNumberOfChoices - 1);
                activation.opacities = activation.opacities.Concat(new[] { activation.opacities.Length > 0 ? activation.opacities.Last() : 1f }).ToArray();
            }
            foreach (var subject in my.subjects)
            {
                foreach (var property in subject.properties)
                {
                    property.PruneArrays(newNumberOfChoices);
                }
            }
            EditorUtility.SetDirty(my);
        }

        public void RemoveChoice(int choiceIndex)
        {
            var my = (HVRVixxyControl)target;
            if (!my.HasThreeOrMoreChoices) return;

            Undo.RecordObject(my, HVRVixxyLocalizationPhrase.RemoveChoiceLabel);
            foreach (var activation in my.activations)
            {
                activation.EnsureOpacityCount(activation.choices.Length);
                activation.choices = activation.choices.Where((_, i) => i != choiceIndex).ToArray();
                activation.opacities = activation.opacities.Where((_, i) => i != choiceIndex).ToArray();
            }
            foreach (var subject in my.subjects)
            {
                foreach (var property in subject.properties)
                {
                    if (property == null) continue; // SerializeReference
                    property.RemoveChoiceAtIndex(choiceIndex);
                }
            }
            my.choices = my.choices.Where((_, i) => i != choiceIndex).ToArray();
            EditorUtility.SetDirty(my);
        }

        public void MoveChoiceUp(int choiceIndex)
        {
            MoveChoice(choiceIndex, choiceIndex - 1);
        }

        public void MoveChoiceDown(int choiceIndex)
        {
            var my = (HVRVixxyControl)target;
            if (choiceIndex >= my.choices.Length - 1) return;

            MoveChoice(choiceIndex, choiceIndex + 1);
        }

        private void MoveChoice(int fromIndex, int toIndex)
        {
            if (fromIndex < 0 || toIndex < 0) return;

            var my = (HVRVixxyControl)target;
            if (fromIndex >= my.choices.Length || toIndex >= my.choices.Length) return;

            Undo.RecordObject(my, "Swap choices");
            foreach (var activation in my.activations)
            {
                (activation.choices[fromIndex], activation.choices[toIndex]) = (activation.choices[toIndex], activation.choices[fromIndex]);
                activation.EnsureOpacityCount(activation.choices.Length);
                (activation.opacities[fromIndex], activation.opacities[toIndex]) = (activation.opacities[toIndex], activation.opacities[fromIndex]);
            }
            foreach (var subject in my.subjects)
            {
                foreach (var property in subject.properties)
                {
                    property.SwapChoiceIndices(fromIndex, toIndex);
                }
            }
            (my.choices[fromIndex], my.choices[toIndex]) = (my.choices[toIndex], my.choices[fromIndex]);
            EditorUtility.SetDirty(my);
        }

        internal static string EditorChoiceDescription(int choiceIndex, HVRVixxyChoiceControl[] choices)
        {
            var descriptionTemp = choiceIndex >= 0 && choiceIndex < choices.Length ? choices[choiceIndex].title : "";
            var description = !string.IsNullOrWhiteSpace(descriptionTemp) ? $"#{choiceIndex + 1} {descriptionTemp}" : $"#{choiceIndex + 1}";
            return $"{description} (={choices[choiceIndex].value:0})";
        }

        public bool IsSystemAddress()
        {
            var my = (HVRVixxyControl)target;
            return my.address.TryResolvePath(out var actualAddress) && HVRAddress.IsSystemAddressName(actualAddress);
        }
    }
}
