using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    internal class VMenuItem
    {
        private readonly HVRVixxyMenuItem my;
        private readonly SerializedObject serializedObject;

        internal VMenuItem(HVRVixxyMenuItemEditor editor)
        {
            my = (HVRVixxyMenuItem)editor.target;
            serializedObject = editor.serializedObject;
        }

        public VisualElement BuildCreatorView()
        {
            var root = new VisualElement();
            var controlsOnThis = my.GetComponents<HVRVixxyControl>();

            root.Add(VUI.Space());

            if (controlsOnThis.Length == 1)
            {
                root.Add(VUI.ReadOnlyObject(HVRVixxyLocalizationPhrase.ControlLabel, controlsOnThis[0], typeof(HVRVixxyControl)));
            }
            else
            {
                root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.control))));
            }

            root.Add(VUI.Space());
            return root;
        }

        public VisualElement BuildMenu()
        {
            var root = new VisualElement();
            root.Add(VUI.Space());
            root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.titleSelection))));
            if (my.titleSelection == HVRVixxyTitleSelection.UseObjectName)
            {
                // The title is the name of the GameObject, which is not a property of this component.
                var nameField = new TextField(HVRVixxyLocalizationPhrase.ObjectNameLabel) { value = my.gameObject.name };
                nameField.RegisterValueChangedCallback(evt =>
                {
                    var go = new SerializedObject(my.gameObject);
                    go.FindProperty("m_Name").stringValue = evt.newValue;
                    go.ApplyModifiedProperties();
                });
                root.Add(nameField);
            }
            else if (my.titleSelection != HVRVixxyTitleSelection.UseChoicesOnly)
            {
                root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.title))));
            }

            root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.presentation))));
            root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.icon))));

            root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.remember))));
            if (my.remember == HVRVixxyRememberScope.RememberInThisTag)
            {
                root.Add(new PropertyField(serializedObject.FindProperty(nameof(HVRVixxyMenuItem.rememberTag))));
            }
            root.Add(VUI.Space());
            return root;
        }
    }
}
