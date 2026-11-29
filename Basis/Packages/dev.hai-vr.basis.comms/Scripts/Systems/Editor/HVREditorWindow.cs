using System.Collections.Generic;
using System.Linq;
using Basis.Scripts.BasisSdk;
using HVR.Vixxy;
using HVR.Vixxy.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Basis.Comms.Editor
{
    /// Tools > HVR Editor: an overview of an avatar. Adds face tracking, and lists the Vixxy controls in the order they apply
    /// (depth first, the order of the Hierarchy window, which is their priority order: the earliest wins). Sibling GameObjects that hold controls can be
    /// reordered by dragging, which changes their place in the hierarchy (and so their priority).
    public class HVREditorWindow : EditorWindow
    {
        private const float RowHeight = 22f;

        [SerializeField] private BasisAvatar avatar;

        private VisualElement _content;
        private VisualElement _tabs;
        private VisualElement _rendererGrid;
        private bool _rebuildScheduled;
        private bool _showLayers;
        private string _layerFilter = "";
        private readonly System.Text.StringBuilder _playSignature = new();
        private string _lastPlaySignature = "";

        // Pictures of the renderers: drawn one at a time (a few milliseconds each) so that the window stays responsive, then kept.
        private readonly Queue<(Renderer renderer, Image image)> _thumbnailQueue = new();
        private readonly Dictionary<Renderer, Texture2D> _thumbnailCache = new();
        private RendererThumbnails _thumbnails;

        [MenuItem("Tools/HVR Editor")]
        public static void Open()
        {
            var window = GetWindow<HVREditorWindow>();
            window.titleContent = new GUIContent("HVR Editor");
            window.Show();
        }

        private void OnEnable()
        {
            if (avatar == null && Selection.activeGameObject != null) avatar = Selection.activeGameObject.GetComponentInParent<BasisAvatar>(true);
            EditorApplication.hierarchyChanged += ScheduleRebuild;
            Undo.undoRedoPerformed += ScheduleRebuild;
        }

        private void OnDisable()
        {
            EditorApplication.hierarchyChanged -= ScheduleRebuild;
            Undo.undoRedoPerformed -= ScheduleRebuild;
            _thumbnailQueue.Clear();
            foreach (var texture in _thumbnailCache.Values) if (texture != null) Object.DestroyImmediate(texture);
            _thumbnailCache.Clear();
            _thumbnails?.Dispose();
            _thumbnails = null;
        }

        public void CreateGUI()
        {
            rootVisualElement.style.flexDirection = FlexDirection.Row;

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            scroll.style.flexBasis = 0;
            scroll.style.minWidth = 320;
            scroll.contentContainer.style.paddingLeft = 6;
            scroll.contentContainer.style.paddingRight = 6;
            scroll.contentContainer.style.paddingTop = 6;
            rootVisualElement.Add(scroll);

            var avatarField = new ObjectField("Avatar") { objectType = typeof(BasisAvatar), allowSceneObjects = true, value = avatar };
            avatarField.RegisterValueChangedCallback(evt =>
            {
                avatar = evt.newValue as BasisAvatar;
                Rebuild();
            });
            scroll.Add(avatarField);
            scroll.Add(VUI.Space());

            // Tabs: the controls in priority order, or what each toggle and property gets from all of them.
            var tabs = VUI.Row();
            tabs.name = "tabs";
            foreach (var (label, layers) in new[] { ("Controls", false), ("Layers", true) })
            {
                var showLayers = layers;
                var tab = new Button(() => SetTab(showLayers)) { text = label, name = layers ? "tab-layers" : "tab-controls" };
                tab.style.flexGrow = 1;
                tabs.Add(tab);
            }
            scroll.Add(tabs);
            scroll.Add(VUI.Space());
            _tabs = tabs;

            _content = new VisualElement();
            scroll.Add(_content);

            // At the right: a grid of squares, one per renderer of the avatar.
            var gridScroll = new ScrollView(ScrollViewMode.Vertical);
            gridScroll.style.width = 300;
            gridScroll.style.minWidth = 150;
            gridScroll.style.flexShrink = 1;
            gridScroll.style.borderLeftWidth = 1;
            gridScroll.style.borderLeftColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
            _rendererGrid = gridScroll.contentContainer;
            _rendererGrid.style.flexDirection = FlexDirection.Row;
            _rendererGrid.style.flexWrap = Wrap.Wrap;
            _rendererGrid.style.paddingLeft = _rendererGrid.style.paddingRight = _rendererGrid.style.paddingTop = _rendererGrid.style.paddingBottom = 6;
            rootVisualElement.Add(gridScroll);

            rootVisualElement.schedule.Execute(DrawNextThumbnail).Every(15);
            rootVisualElement.schedule.Execute(RefreshLayersWhilePlaying).Every(250);
            Rebuild();
        }

        /// For tests: show this avatar.
        internal void SetAvatar(BasisAvatar value)
        {
            avatar = value;
            Rebuild();
        }

        private void ScheduleRebuild()
        {
            if (_rebuildScheduled || _content == null) return;
            _rebuildScheduled = true;
            // Several hierarchy changes often come in a row: build once, after them.
            _content.schedule.Execute(() =>
            {
                _rebuildScheduled = false;
                Rebuild();
            });
        }

        /// In play mode the controls change value without any hierarchy change: the Layers tab (current choice, result, opacity) is rebuilt
        /// when the current choice of a control changed. Not while the Filter field is being typed in, so that it keeps the focus.
        private void RefreshLayersWhilePlaying()
        {
            if (!Application.isPlaying || !_showLayers || avatar == null || _content == null)
            {
                _lastPlaySignature = "";
                return;
            }
            if (_content.Q<TextField>()?.focusController?.focusedElement is VisualElement focused && _content.Contains(focused)) return;

            _playSignature.Clear();
            foreach (var control in avatar.GetComponentsInChildren<HVRVixxyControl>(true))
            {
                _playSignature.Append(control.GetEntityId().ToString()).Append(':').Append(control.IsInitialized ? Mathf.RoundToInt(control.ActuatedValue) : -1).Append(';');
            }
            var signature = _playSignature.ToString();
            if (signature == _lastPlaySignature) return;
            _lastPlaySignature = signature;
            Rebuild();
        }

        internal void SetTab(bool showLayers)
        {
            _showLayers = showLayers;
            Rebuild();
        }

        private void Rebuild()
        {
            if (_content == null) return;
            _content.Clear();
            if (_tabs != null)
            {
                _tabs.Q<Button>("tab-controls").style.opacity = _showLayers ? 0.6f : 1f;
                _tabs.Q<Button>("tab-layers").style.opacity = _showLayers ? 1f : 0.6f;
            }
            BuildRendererGrid();
            if (avatar == null)
            {
                _content.Add(VUI.Help("Select a BasisAvatar.", HelpBoxMessageType.Info));
                return;
            }

            if (_showLayers)
            {
                _content.Add(HVREditorLayers.BuildView(avatar.transform, _layerFilter, value => _layerFilter = value));
                return;
            }

            BuildFaceTracking();
            _content.Add(VUI.Space(10f));
            BuildControls();
        }

        // ---------- Renderers ----------

        private const float SquareSize = 72f;

        /// The controls that toggle this renderer (its component, or its GameObject through its Transform), in priority order,
        /// each with whether that toggle has all its opacities at 1 (it is then not layered).
        internal static List<(HVRVixxyControl control, bool fullyOpaque)> ControlsToggling(Renderer renderer, List<(GameObject go, List<HVRVixxyControl> controls)> entries)
        {
            var result = new List<(HVRVixxyControl, bool)>();
            foreach (var (_, controls) in entries)
            {
                foreach (var control in controls)
                {
                    if (control.activations == null) continue;
                    foreach (var activation in control.activations)
                    {
                        var component = activation?.component;
                        if (component == null) continue;
                        var togglesRenderer = component == renderer || (component is Transform && component.gameObject == renderer.gameObject);
                        if (togglesRenderer) result.Add((control, activation.IsFullyOpaque(control.NumberOfChoices)));
                    }
                }
            }
            return result;
        }

        private void BuildRendererGrid()
        {
            if (_rendererGrid == null) return;
            _rendererGrid.Clear();
            _thumbnailQueue.Clear();
            if (avatar == null) return;

            var entries = CollectControlsDepthFirst(avatar.transform);
            foreach (var renderer in avatar.GetComponentsInChildren<Renderer>(true))
            {
                // What a Vixxy control toggles is shown with that control, in the list at the left, not here.
                if (ControlsToggling(renderer, entries).Count > 0) continue;

                _rendererGrid.Add(MakeRendererSquare(renderer, SquareSize, $"{HierarchyPath(renderer.transform, avatar.transform)} ({renderer.GetType().Name})"));
            }
        }

        /// A square with the picture of a renderer: its component icon at once, then the picture when it is drawn (see DrawNextThumbnail).
        private VisualElement MakeRendererSquare(Renderer renderer, float size, string tooltip)
        {
            var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.image = _thumbnailCache.TryGetValue(renderer, out var cached) && cached != null ? cached : RendererThumbnails.IconOf(renderer);
            if (!_thumbnailCache.ContainsKey(renderer)) _thumbnailQueue.Enqueue((renderer, image));
            return Square(image, size, tooltip);
        }

        private static VisualElement Square(Image image, float size, string tooltip)
        {
            var square = new VisualElement();
            square.style.width = size;
            square.style.height = size;
            square.style.flexShrink = 0;
            square.style.marginRight = 4;
            square.style.marginBottom = 4;
            VUI.Fill(square, 0.2f, 0.9f, Color.white, 3f);
            square.tooltip = tooltip;
            image.style.flexGrow = 1;
            image.style.marginLeft = image.style.marginRight = image.style.marginTop = image.style.marginBottom = 2;
            square.Add(image);
            return square;
        }

        internal static string HierarchyPath(Transform transform, Transform root)
        {
            var path = transform.name;
            for (var current = transform.parent; current != null && current != root.parent; current = current.parent) path = $"{current.name}/{path}";
            return path;
        }

        /// Draws the picture of one renderer per call. Does nothing in batch mode (no graphics device).
        private void DrawNextThumbnail()
        {
            if (Application.isBatchMode) return;
            while (_thumbnailQueue.Count > 0)
            {
                var (renderer, image) = _thumbnailQueue.Dequeue();
                if (renderer == null || image.panel == null) continue;

                _thumbnails ??= new RendererThumbnails();
                var texture = _thumbnails.Render(renderer);
                _thumbnailCache[renderer] = texture; // Also remembers the failures (null), so they are not tried again
                if (texture != null) image.image = texture;
                return;
            }
        }

        // ---------- Face tracking ----------

        private void BuildFaceTracking()
        {
            _content.Add(VUI.Bold("Face tracking"));
            var existing = avatar.GetComponentInChildren<AutomaticFaceTracking>(true);
            if (existing != null)
            {
                var row = VUI.Row();
                var label = new Label("This avatar has Automatic Face Tracking.");
                label.style.flexGrow = 1;
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                row.Add(label);
                row.Add(VUI.Btn("Select", () => SelectAndPing(existing.gameObject), 80f));
                _content.Add(row);
                return;
            }

            _content.Add(VUI.Btn($"{HVR_EditorHelpers.PlusSymbol} Add Face Tracking", AddFaceTracking));
        }

        internal void AddFaceTracking()
        {
            if (avatar == null) return;
            var go = new GameObject("Automatic Face Tracking");
            Undo.RegisterCreatedObjectUndo(go, "Add Face Tracking");
            Undo.SetTransformParent(go.transform, avatar.transform, "Add Face Tracking");
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            Undo.AddComponent<AutomaticFaceTracking>(go);
            // Same as the component's own inspector: face tracking needs the HVR networking prefab on the avatar.
            HVRAvatarCommsEditor.EnsureAvatarHasPrefab(go.transform);
            SelectAndPing(go);
            Rebuild();
        }

        // ---------- Vixxy controls ----------

        /// The GameObjects that hold Vixxy controls, in depth-first order, as in the Hierarchy window (as HVRVixxyOrchestrator gives priorities), with their controls
        /// in component order. Consecutive entries with the same parent are siblings.
        internal static List<(GameObject go, List<HVRVixxyControl> controls)> CollectControlsDepthFirst(Transform root) => CollectEntriesDepthFirst(root, false);

        /// A menu item that is attached to no control is a folder: the objects below it belong to it.
        internal static bool IsFolder(HVRVixxyMenuItem menu) => menu.GetComponents<HVRVixxyControl>().Length == 0 && !menu.TryResolveActualControl(out _);

        /// Like CollectControlsDepthFirst; with includeFolders, the objects that are folders are listed too (with no control).
        internal static List<(GameObject go, List<HVRVixxyControl> controls)> CollectEntriesDepthFirst(Transform root, bool includeFolders)
        {
            var result = new List<(GameObject, List<HVRVixxyControl>)>();
            Visit(root);
            return result;

            void Visit(Transform current)
            {
                var controls = current.GetComponents<HVRVixxyControl>();
                var isFolder = includeFolders && controls.Length == 0 && current.GetComponents<HVRVixxyMenuItem>().Any(IsFolder);
                if (controls.Length > 0 || isFolder) result.Add((current.gameObject, controls.ToList()));
                for (var i = 0; i < current.childCount; i++) Visit(current.GetChild(i));
            }
        }

        private readonly Dictionary<GameObject, HVRVixxyMenuItem> _folders = new();
        private readonly Dictionary<HVRVixxyControl, HVRVixxyMenuItem> _menus = new();
        private readonly Dictionary<GameObject, int> _firstIndex = new();
        private readonly Dictionary<int, GameObject> _treeObjects = new();

        private void BuildControls()
        {
            var entries = CollectEntriesDepthFirst(avatar.transform, true);
            var count = entries.Sum(entry => entry.controls.Count);
            _content.Add(VUI.Bold($"Vixxy controls ({count})"));
            if (entries.Count == 0)
            {
                _content.Add(VUI.Help("This avatar has no Vixxy control.", HelpBoxMessageType.Info));
                return;
            }
            _content.Add(new Label("In priority order: the earliest wins. Drag objects to reorder them; drop one onto another control to make a folder with both; drop it onto a folder to put it in.") { style = { opacity = 0.7f, marginBottom = 4, whiteSpace = WhiteSpace.Normal } });

            // Which controls have a menu item, resolved the way the menu item does it at runtime: their name is the menu's title.
            // A menu item attached to no control is a folder.
            _menus.Clear();
            _folders.Clear();
            foreach (var menu in avatar.GetComponentsInChildren<HVRVixxyMenuItem>(true))
            {
                if (IsFolder(menu)) { if (!_folders.ContainsKey(menu.gameObject)) _folders.Add(menu.gameObject, menu); }
                else if (menu.TryResolveActualControl(out var control) && control != null && !_menus.ContainsKey(control)) _menus.Add(control, menu);
            }

            _firstIndex.Clear();
            var index = 0;
            foreach (var entry in entries)
            {
                _firstIndex[entry.go] = index;
                index += entry.controls.Count;
            }

            _content.Add(BuildTree(entries));
        }

        private readonly HashSet<Transform> _shown = new();
        private readonly List<(GameObject go, VisualElement node)> _nodes = new();
        private VisualElement _dropNode;

        /// The objects that have a row (controls, folders), and their ancestors, as a tree of the hierarchy: plain elements, one per object,
        /// indented by depth (there are few of them, so no virtualized list). A handle on each row drags it.
        private VisualElement BuildTree(List<(GameObject go, List<HVRVixxyControl> controls)> entries)
        {
            _shown.Clear();
            _nodes.Clear();
            _dropNode = null;
            foreach (var entry in entries)
            {
                for (var t = entry.go.transform; t != null && _shown.Add(t); t = t.parent) { }
            }

            var tree = new VisualElement { name = "control-tree" };
            void Add(Transform t, int depth)
            {
                var node = BuildNode(t.gameObject, depth);
                tree.Add(node);
                _nodes.Add((t.gameObject, node));
                for (var i = 0; i < t.childCount; i++)
                {
                    if (_shown.Contains(t.GetChild(i))) Add(t.GetChild(i), depth + 1);
                }
            }
            Add(avatar.transform, 0);
            return tree;
        }

        private VisualElement BuildNode(GameObject go, int depth)
        {
            var node = new VisualElement { name = "tree-node" };
            node.style.flexDirection = FlexDirection.Row;
            node.style.alignItems = Align.Center;
            node.style.marginLeft = depth * 16;

            var grip = new Label("::") { tooltip = "Drag to move this object: onto a control to make a folder, onto a folder to put it in, between rows to reorder." };
            grip.name = "tree-grip";
            grip.style.width = 18;
            grip.style.flexShrink = 0;
            grip.style.unityTextAlign = TextAnchor.MiddleCenter;
            var canDrag = go != avatar.gameObject && !IsLockedByPrefab(go);
            grip.style.opacity = canDrag ? 0.7f : 0.15f;
            if (canDrag)
            {
                grip.RegisterCallback<PointerDownEvent>(evt =>
                {
                    if (evt.button != 0) return;
                    grip.CapturePointer(evt.pointerId);
                    evt.StopPropagation();
                });
                grip.RegisterCallback<PointerMoveEvent>(evt =>
                {
                    if (!grip.HasPointerCapture(evt.pointerId)) return;
                    ShowDropTarget(PlanDropAt(go, evt.position));
                });
                grip.RegisterCallback<PointerUpEvent>(evt =>
                {
                    if (!grip.HasPointerCapture(evt.pointerId)) return;
                    grip.ReleasePointer(evt.pointerId);
                    var plan = PlanDropAt(go, evt.position);
                    ShowDropTarget(null);
                    if (plan != null && ApplyDrop(go, plan.Parent, plan.Before, plan.Into)) ScheduleRebuild();
                });
                grip.RegisterCallback<PointerCaptureOutEvent>(_ => ShowDropTarget(null));
            }
            node.Add(grip);

            var row = BuildRowFor(go);
            row.style.flexGrow = 1;
            node.Add(row);
            node.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target is VisualElement hit && hit.GetFirstAncestorOfType<TextField>() == null && hit is not TextField) SelectAndPing(go);
            });
            return node;
        }

        internal class DropPlan
        {
            public GameObject Parent;
            public GameObject Before;
            public bool Into;
            public VisualElement Node;
            public float Rel;
        }

        private DropPlan PlanDropAt(GameObject moved, Vector2 position)
        {
            foreach (var (go, node) in _nodes)
            {
                var bounds = node.worldBound;
                if (!bounds.Contains(position)) continue;
                var plan = PlanDrop(moved, go, (position.y - bounds.y) / Mathf.Max(1f, bounds.height));
                if (plan != null) plan.Node = node;
                return plan;
            }
            return null;
        }

        /// Where `moved` goes when released on `target`, at height `rel` (0 top, 1 bottom) of its row: the top quarter puts it before the
        /// target, the bottom quarter after it, between them it goes into the target. Null if it cannot go there.
        internal DropPlan PlanDrop(GameObject moved, GameObject target, float rel)
        {
            if (moved == null || target == null || moved == target) return null;
            if (target == avatar.gameObject || (rel >= 0.25f && rel <= 0.75f)) return new DropPlan { Parent = target, Into = true, Rel = rel };

            var parent = target.transform.parent;
            if (parent == null) return null;
            if (rel < 0.25f) return new DropPlan { Parent = parent.gameObject, Before = target, Rel = rel };

            GameObject next = null;
            for (var i = target.transform.GetSiblingIndex() + 1; i < parent.childCount && next == null; i++)
            {
                if (_shown.Contains(parent.GetChild(i))) next = parent.GetChild(i).gameObject;
            }
            return new DropPlan { Parent = parent.gameObject, Before = next, Rel = rel };
        }

        private void ShowDropTarget(DropPlan plan)
        {
            if (_dropNode != null)
            {
                _dropNode.style.borderTopWidth = _dropNode.style.borderBottomWidth = _dropNode.style.borderLeftWidth = _dropNode.style.borderRightWidth = 0;
                _dropNode = null;
            }
            if (plan?.Node == null) return;

            _dropNode = plan.Node;
            var cyan = new Color(0f, 0.9f, 1f, 1f);
            _dropNode.style.borderTopColor = _dropNode.style.borderBottomColor = _dropNode.style.borderLeftColor = _dropNode.style.borderRightColor = cyan;
            if (plan.Into) _dropNode.style.borderTopWidth = _dropNode.style.borderBottomWidth = _dropNode.style.borderLeftWidth = _dropNode.style.borderRightWidth = 1;
            else if (plan.Rel < 0.5f) _dropNode.style.borderTopWidth = 2;
            else _dropNode.style.borderBottomWidth = 2;
        }

        /// The row of an object of the tree: its controls, a folder, or a plain object that only holds others.
        internal VisualElement BuildRowFor(GameObject go)
        {
            var controls = go.GetComponents<HVRVixxyControl>().ToList();
            if (controls.Count == 0 && !_folders.ContainsKey(go))
            {
                var plain = VUI.Row();
                plain.name = "plain-row";
                plain.style.height = RowHeight;
                plain.style.alignItems = Align.Center;
                plain.Add(new Label(go == avatar.gameObject ? $"{go.name} (avatar)" : go.name) { style = { opacity = 0.6f } });
                return plain;
            }
            return BuildRow(go, controls, _menus, _firstIndex.TryGetValue(go, out var first) ? first : 0, true);
        }

        /// What happens when `moved` is dropped into `parent`, before the object `before` (null: last). Released onto a control that
        /// is not a folder (makeFolder), it makes a folder holding both. Returns false when nothing was done.
        internal static bool ApplyDrop(GameObject moved, GameObject parent, GameObject before, bool makeFolder = false)
        {
            if (moved == null || parent == null || moved == parent || parent.transform.IsChildOf(moved.transform)) return false;
            if (IsLockedByPrefab(moved) || IsLockedByPrefab(parent)) return false;

            Undo.SetCurrentGroupName("Move Vixxy control");
            var group = Undo.GetCurrentGroup();
            var oldParent = moved.transform.parent;
            var sameParent = oldParent == parent.transform;
            if (makeFolder && !sameParent && parent.transform.parent != null && parent.GetComponent<HVRVixxyControl>() != null)
            {
                var folder = new GameObject("Folder");
                Undo.RegisterCreatedObjectUndo(folder, "Move Vixxy control");
                folder.transform.SetParent(parent.transform.parent, false);
                folder.transform.SetSiblingIndex(parent.transform.GetSiblingIndex());
                Undo.AddComponent<HVRVixxyMenuItem>(folder);
                Undo.SetTransformParent(parent.transform, folder.transform, "Move Vixxy control");
                Undo.SetTransformParent(moved.transform, folder.transform, "Move Vixxy control");
                PruneEmptyFolders(oldParent);
                Undo.CollapseUndoOperations(group);
                return true;
            }

            if (!sameParent) Undo.SetTransformParent(moved.transform, parent.transform, "Move Vixxy control");
            if (before != null && before.transform.parent == parent.transform)
            {
                var index = before.transform.GetSiblingIndex();
                if (moved.transform.GetSiblingIndex() < index) index--;
                moved.transform.SetSiblingIndex(index);
            }
            else
            {
                moved.transform.SetAsLastSibling();
            }
            PruneEmptyFolders(oldParent);
            Undo.CollapseUndoOperations(group);
            return true;
        }

        /// A folder that a move left empty (no child, nothing but its transform and menu item, no icon) is deleted, and so on up
        /// the folders that held it.
        internal static void PruneEmptyFolders(Transform folder)
        {
            while (folder != null && folder.parent != null && IsEmptyFolder(folder.gameObject))
            {
                var parent = folder.parent;
                Undo.DestroyObjectImmediate(folder.gameObject);
                folder = parent;
            }
        }

        internal static bool IsEmptyFolder(GameObject go)
        {
            if (go.transform.childCount > 0 || IsLockedByPrefab(go)) return false;
            var components = go.GetComponents<Component>();
            if (components.Length != 2 || components[0] is not Transform || components[1] is not HVRVixxyMenuItem menu) return false;
            return IsFolder(menu) && menu.icon == null;
        }

        private static bool IsLockedByPrefab(GameObject go) => PrefabUtility.IsPartOfPrefabInstance(go) && !PrefabUtility.IsAddedGameObjectOverride(go);

        /// Sets the name of a menu item the way its inspector does: the name of the GameObject when it uses the object name, else its title.
        internal static void ApplyMenuName(HVRVixxyMenuItem menuItem, string value)
        {
            if (menuItem.titleSelection == HVRVixxyTitleSelection.UseObjectName)
            {
                var serializedGameObject = new SerializedObject(menuItem.gameObject);
                serializedGameObject.FindProperty("m_Name").stringValue = value;
                serializedGameObject.ApplyModifiedProperties();
            }
            else
            {
                var serializedMenu = new SerializedObject(menuItem);
                serializedMenu.FindProperty(nameof(HVRVixxyMenuItem.title)).stringValue = value;
                serializedMenu.ApplyModifiedProperties();
            }
        }

        private static Label ToggledTag(string text)
        {
            var tag = new Label(text) { tooltip = text };
            tag.style.fontSize = 10;
            tag.style.marginRight = 3;
            tag.style.marginBottom = 1;
            tag.style.paddingLeft = tag.style.paddingRight = 3;
            tag.style.borderTopLeftRadius = tag.style.borderTopRightRadius = tag.style.borderBottomLeftRadius = tag.style.borderBottomRightRadius = 3;
            tag.style.backgroundColor = new Color(1f, 1f, 1f, 0.12f);
            tag.style.maxWidth = 190;
            tag.style.overflow = Overflow.Hidden;
            tag.style.textOverflow = TextOverflow.Ellipsis;
            return tag;
        }

        /// The objects the controls toggle (a Transform stands for its GameObject), each once, in the order of the controls.
        private static List<(Component component, string name)> ToggledObjects(List<HVRVixxyControl> controls)
        {
            var result = new List<(Component, string)>();
            foreach (var control in controls)
            {
                if (control.activations == null) continue;
                foreach (var activation in control.activations)
                {
                    var component = activation?.component;
                    if (component == null || result.Exists(item => item.Item1 == component)) continue;
                    result.Add((component, component is Transform ? component.gameObject.name : $"{component.gameObject.name} ({component.GetType().Name})"));
                }
            }
            return result;
        }

        /// Height of the row of an object: one line, or three when its controls toggle something (the icons of those objects are then shown).
        private float RowHeightOf(List<HVRVixxyControl> controls)
        {
            if (ToggledObjects(controls).Count > 0) return RowHeight * 3f;
            return ChangedRenderers(controls, avatar.transform, null).Count > 0 ? RowHeight * 2f : RowHeight;
        }

        /// The renderers whose properties the controls change, each once, with a tag per modified blend shape and its values for each choice.
        /// Renderers that the controls toggle (`toggledRenderers`) are left out, as they are shown with the toggles.
        internal static List<(Renderer renderer, List<string> tags)> ChangedRenderers(List<HVRVixxyControl> controls, Transform context, HashSet<Renderer> toggledRenderers)
        {
            var result = new List<(Renderer renderer, List<string> tags)>();
            foreach (var control in controls)
            {
                if (control.subjects == null) continue;
                foreach (var subject in control.subjects)
                {
                    if (subject?.properties == null) continue;
                    var targets = HVRVixxyControl.ResolveSubjectObjects(subject, context);
                    foreach (var property in subject.properties)
                    {
                        if (property == null || !HVR_ComponentDictionary.TryGetComponentType(property.fullClassName, out var type) || !typeof(Renderer).IsAssignableFrom(type)) continue;
                        foreach (var target in targets)
                        {
                            if (target == null) continue;
                            var renderer = target.GetComponent(type) as Renderer;
                            if (renderer == null && property.variant == HVRVixxyPropertyVariant.MaterialProperty) renderer = target.GetComponent<Renderer>();
                            if (renderer == null || (toggledRenderers != null && toggledRenderers.Contains(renderer))) continue;

                            var index = result.FindIndex(entry => entry.renderer == renderer);
                            if (index < 0)
                            {
                                result.Add((renderer, new List<string>()));
                                index = result.Count - 1;
                            }
                            if (property.variant == HVRVixxyPropertyVariant.BlendShape && property is HVRVixxyProperty<float> blendShape && blendShape.choices != null)
                            {
                                var tag = $"{property.propertyName} {string.Join(" \u2192 ", blendShape.choices.Select(value => value.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)))}";
                                if (!result[index].tags.Contains(tag)) result[index].tags.Add(tag);
                            }
                        }
                    }
                }
            }
            return result;
        }

        private VisualElement BuildRow(GameObject go, List<HVRVixxyControl> controls, Dictionary<HVRVixxyControl, HVRVixxyMenuItem> menus, int index, bool draggable)
        {
            var toggled = ToggledObjects(controls);
            var row = VUI.Row();
            row.name = "control-row";
            row.style.height = RowHeightOf(controls);
            row.style.alignItems = Align.Center;

            var isFolderRow = controls.Count == 0 && _folders.ContainsKey(go);
            var number = new Label(isFolderRow ? "Dir" : $"#{index + 1}");
            number.style.width = 34;
            number.style.opacity = 0.6f;
            row.Add(number);

            // A control with a menu item has an editable name, with the behaviour of the menu item: the name of the GameObject
            // (UseObjectName) or the custom title; with UseChoicesOnly there is no title, so the name is not editable.
            HVRVixxyMenuItem menuItem = null;
            foreach (var control in controls)
            {
                if (menus.TryGetValue(control, out var found)) { menuItem = found; break; }
            }

            VisualElement name;
            if (menuItem == null && isFolderRow) menuItem = _folders[go];
            if (menuItem != null && menuItem.titleSelection != HVRVixxyTitleSelection.UseChoicesOnly)
            {
                var usesObjectName = menuItem.titleSelection == HVRVixxyTitleSelection.UseObjectName;
                var field = new TextField { value = usesObjectName ? menuItem.gameObject.name : (menuItem.title ?? ""), isDelayed = true }; // Delayed: the hierarchy is rebuilt after each change
                field.name = "menu-name";
                field.tooltip = usesObjectName ? "Menu title: the name of the object" : "Menu title";
                field.style.marginLeft = field.style.marginRight = field.style.marginTop = field.style.marginBottom = 0;
                field.RegisterValueChangedCallback(evt => { if (menuItem != null) ApplyMenuName(menuItem, evt.newValue); });
                name = field;
            }
            else
            {
                name = new Label(go.name);
            }
            name.style.flexGrow = 1;
            name.style.flexShrink = 1;
            name.style.minWidth = 60;
            name.style.overflow = Overflow.Hidden;
            if (name is Label nameLabel) nameLabel.style.textOverflow = TextOverflow.Ellipsis;
            if (!go.activeInHierarchy) name.style.opacity = 0.6f;
            row.Add(name);
            if (controls.Count > 1) row.Add(new Label($"({controls.Count} controls)") { style = { opacity = 0.6f, marginLeft = 4 } });

            // The icons of what the controls toggle, as large as the three lines allow. Those that do not fit are cut off at the right.
            if (toggled.Count > 0)
            {
                // The type names of the toggled components come first, then the list of icons.
                var types = new VisualElement();
                types.style.flexDirection = FlexDirection.Row;
                types.style.flexShrink = 1;
                types.style.overflow = Overflow.Hidden;
                types.style.maxWidth = 260;
                var icons = new VisualElement();
                icons.style.flexDirection = FlexDirection.Row;
                icons.style.flexShrink = 1;
                icons.style.flexGrow = 0;
                icons.style.overflow = Overflow.Hidden;
                icons.style.maxWidth = 360;
                var typeCounts = new List<(string text, int count, string tip)>();
                foreach (var (component, label) in toggled)
                {
                    var tip = $"{label}\nToggled by this control";
                    var size = RowHeight * 3f - 6f;
                    var renderer = component as Renderer ?? (component is Transform ? component.GetComponent<Renderer>() : null);
                    if (renderer != null)
                    {
                        icons.Add(MakeRendererSquare(renderer, size, tip));
                        continue;
                    }

                    // Not a renderer: no icon, only the type of the component. A toggled GameObject that has no renderer stands for its
                    // first other component; one with no other component shows its own name.
                    var shown = component is Transform ? component.GetComponents<Component>().FirstOrDefault(other => other != null && other is not Transform) : component;
                    var text = shown != null && shown is not Transform ? shown.GetType().Name : component.gameObject.name;
                    var existing = typeCounts.FindIndex(entry => entry.text == text);
                    if (existing >= 0) typeCounts[existing] = (text, typeCounts[existing].count + 1, typeCounts[existing].tip + "\n" + label);
                    else typeCounts.Add((text, 1, tip));
                }

                // The same type toggled several times is written once, with the number of times.
                foreach (var (text, times, tip) in typeCounts)
                {
                    var typeName = new Label(times > 1 ? $"{text} \u00D7{times}" : text) { tooltip = tip };
                    typeName.name = "toggled-type";
                    typeName.style.maxWidth = 130;
                    typeName.style.marginRight = 6;
                    typeName.style.flexShrink = 0;
                    typeName.style.overflow = Overflow.Hidden;
                    typeName.style.textOverflow = TextOverflow.Ellipsis;
                    types.Add(typeName);
                }
                if (types.childCount > 0) row.Add(types);
                row.Add(icons);
            }

            // The renderers whose properties the controls change: two lines high, once each, with a tag per modified blend shape.
            var toggledRenderers = new HashSet<Renderer>();
            foreach (var (component, _) in toggled)
            {
                if (component is Renderer toggledRenderer) toggledRenderers.Add(toggledRenderer);
                else if (component is Transform) foreach (var found in component.GetComponents<Renderer>()) toggledRenderers.Add(found);
            }
            foreach (var (renderer, tags) in ChangedRenderers(controls, avatar.transform, toggledRenderers))
            {
                var item = new VisualElement { name = "changed-renderer" };
                item.style.flexDirection = FlexDirection.Row;
                item.style.alignItems = Align.Center;
                item.style.flexShrink = 0;
                item.Add(MakeRendererSquare(renderer, RowHeight * 2f - 6f, $"{HierarchyPath(renderer.transform, avatar.transform)} ({renderer.GetType().Name})\nProperties changed by this control"));
                if (tags.Count > 0)
                {
                    var tagBox = new VisualElement { name = "blendshape-tags" };
                    tagBox.style.flexDirection = FlexDirection.Row;
                    tagBox.style.flexWrap = Wrap.Wrap;
                    tagBox.style.maxWidth = 200;
                    tagBox.style.maxHeight = RowHeight * 2f - 4f;
                    tagBox.style.overflow = Overflow.Hidden;
                    foreach (var tag in tags) tagBox.Add(ToggledTag(tag));
                    item.Add(tagBox);
                }
                row.Add(item);
            }

            // Rows that are not in a ListView select their object on click (ListView rows do it through the selection).
            if (!draggable) row.RegisterCallback<ClickEvent>(_ => SelectAndPing(go));
            return row;
        }

        internal static void SelectAndPing(GameObject go)
        {
            if (go == null) return;
            Selection.activeGameObject = go;
            EditorGUIUtility.PingObject(go);
        }
    }
}
