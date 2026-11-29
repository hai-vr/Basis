using Unity.Scripting.LifecycleManagement;
using HVR.Basis.Comms.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    [CustomEditor(typeof(HVRVixxyMenuItem))]
    [NoAutoStaticsCleanup]
    public class HVRVixxyMenuItemEditor : UnityEditor.Editor
    {
        private VMenuItem _menuItem;
        private VisualElement _content;

        public static bool _creatorViewFoldout;

        internal const string CreatorView = "Creator View";

        private void OnEnable()
        {
            _menuItem = new VMenuItem(this);
        }

        public override VisualElement CreateInspectorGUI()
        {
            var my = (HVRVixxyMenuItem)target;
            HVRAvatarCommsEditor.EnsureAvatarHasPrefab(my.transform);

            var root = new VisualElement();
            _content = new VisualElement();
            root.Add(_content);

            // These change what is shown, so the inspector is built again when they change.
            foreach (var path in new[] { nameof(HVRVixxyMenuItem.titleSelection), nameof(HVRVixxyMenuItem.remember) })
            {
                root.TrackPropertyValue(serializedObject.FindProperty(path), _ => Rebuild());
            }
            root.RegisterCallback<AttachToPanelEvent>(_ => Undo.undoRedoPerformed += Rebuild);
            root.RegisterCallback<DetachFromPanelEvent>(_ => Undo.undoRedoPerformed -= Rebuild);

            BuildContent();
            return root;
        }

        private void Rebuild()
        {
            if (_content == null || target == null) return;
            serializedObject.Update();
            _content.Clear();
            BuildContent();
        }

        private void BuildContent()
        {
            if (Application.isPlaying)
            {
                _content.Add(VUI.Help(HVRVixxyLocalizationPhrase.MsgCannotEditInPlayMode, HelpBoxMessageType.Warning));
            }

            _content.Add(_menuItem.BuildMenu());

            var creatorView = VUI.MakeFoldout(CreatorView, _creatorViewFoldout, value => _creatorViewFoldout = value);
            creatorView.Add(_menuItem.BuildCreatorView());
            _content.Add(creatorView);

            _content.Bind(serializedObject);
        }
    }
}
