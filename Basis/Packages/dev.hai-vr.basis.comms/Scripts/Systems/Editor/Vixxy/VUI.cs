using System;
using System.Collections.Generic;
using HVR.Basis.Comms;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace HVR.Vixxy.Editor
{
    /// Small UI Toolkit building blocks shared by the Vixxy inspectors.
    internal static class VUI
    {
        private static readonly Color BorderColor = new Color(0.5f, 0.5f, 0.5f, 0.45f);

        internal static VisualElement Row()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            return row;
        }

        private static float Grey(float dark, float light) => EditorGUIUtility.isProSkin ? dark : light;

        /// Fills an element with a solid color: a grey for the current theme, multiplied by the tint the way GUI.color multiplied the
        /// texture it was drawn on. The result is always about as dark (or light) as the theme, so the text on it stays readable.
        internal static void Fill(VisualElement element, float dark, float light, Color tint, float radius = 3f)
        {
            var grey = Grey(dark, light);
            element.style.backgroundColor = new Color(grey * tint.r, grey * tint.g, grey * tint.b, 1f);
            var border = Grey(0.1f, 0.5f);
            var borderColor = new Color(border * tint.r, border * tint.g, border * tint.b, 1f);
            element.style.borderTopWidth = element.style.borderBottomWidth = element.style.borderLeftWidth = element.style.borderRightWidth = 1;
            element.style.borderTopColor = element.style.borderBottomColor = element.style.borderLeftColor = element.style.borderRightColor = borderColor;
            element.style.borderTopLeftRadius = element.style.borderTopRightRadius = element.style.borderBottomLeftRadius = element.style.borderBottomRightRadius = radius;
        }

        /// The UI Toolkit equivalent of the IMGUI "GroupBox" style, optionally tinted like GUI.color tinted it.
        internal static VisualElement Box(Color? tint = null)
        {
            var box = new VisualElement();
            Fill(box, 0.27f, 0.82f, tint ?? Color.white);
            box.style.paddingLeft = box.style.paddingRight = 6;
            box.style.paddingTop = box.style.paddingBottom = 4;
            box.style.marginTop = box.style.marginBottom = 3;
            return box;
        }

        /// What GUI.color did to a button: the button's own color multiplied by the tint.
        internal static void TintButton(Button button, Color tint)
        {
            var grey = EditorGUIUtility.isProSkin ? 0.345f : 0.894f;
            button.style.backgroundColor = new Color(grey * tint.r, grey * tint.g, grey * tint.b, 1f);
        }

        internal static void UntintButton(Button button)
        {
            button.style.backgroundColor = StyleKeyword.Null;
        }

        /// Width of the slot of an opacity square, the same as a checkbox's.
        internal const float OpacitySlotWidth = 18f;

        /// A 1 px cyan border all around an element: marks a toggle or property that several controls manipulate.
        internal static void CyanOutline(VisualElement element)
        {
            element.style.borderTopWidth = element.style.borderBottomWidth = element.style.borderLeftWidth = element.style.borderRightWidth = 1;
            element.style.borderTopColor = element.style.borderBottomColor = element.style.borderLeftColor = element.style.borderRightColor = Color.cyan;
        }

        private enum SquareLook { Empty, Checked, Cyan, Slash }

        /// A square the size of a checkbox, drawn in one of four looks: an empty checkbox (Empty), a checkbox with a tick (Checked),
        /// a cyan button (Cyan: opacity 1, for properties), and a button with cyan borders and a cyan diagonal line from the top left to
        /// the bottom right (Slash: opacity 0).
        private static VisualElement SquareSlot(SquareLook look)
        {
            var slot = new VisualElement();
            slot.style.width = OpacitySlotWidth;
            slot.style.minWidth = OpacitySlotWidth;
            slot.style.height = OpacitySlotWidth;
            slot.style.alignItems = Align.Center;
            slot.style.justifyContent = Justify.Center;
            slot.tooltip = HVRVixxyLocalizationPhrase.LayerOpacityTooltip;

            var square = new VisualElement();
            square.style.width = 14;
            square.style.height = 14;
            if (look == SquareLook.Cyan)
            {
                square.style.borderTopWidth = square.style.borderBottomWidth = square.style.borderLeftWidth = square.style.borderRightWidth = 1;
                square.style.borderTopColor = square.style.borderBottomColor = square.style.borderLeftColor = square.style.borderRightColor = new Color(0.5f, 0.5f, 0.5f, 1f);
                square.style.borderTopLeftRadius = square.style.borderTopRightRadius = square.style.borderBottomLeftRadius = square.style.borderBottomRightRadius = 2;
                square.style.backgroundColor = Color.cyan;
            }
            else
            {
                if (look == SquareLook.Slash)
                {
                    Fill(square, 0.345f, 0.894f, Color.white, 2f); // Only this one looks like a button
                    square.style.borderTopColor = square.style.borderBottomColor = square.style.borderLeftColor = square.style.borderRightColor = Color.cyan;
                }
                else
                {
                    Fill(square, 0.2f, 0.95f, Color.white, 2f); // Looks like a checkbox: a dark (or light) input field
                }
            }

            if (look == SquareLook.Slash)
            {
                square.generateVisualContent += ctx =>
                {
                    var painter = ctx.painter2D;
                    var rect = square.contentRect;
                    painter.strokeColor = Color.cyan;
                    painter.lineWidth = 1.5f;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(rect.xMin, rect.yMin));
                    painter.LineTo(new Vector2(rect.xMax, rect.yMax));
                    painter.Stroke();
                };
            }
            else if (look == SquareLook.Checked)
            {
                square.generateVisualContent += ctx =>
                {
                    var painter = ctx.painter2D;
                    var rect = square.contentRect;
                    painter.strokeColor = EditorGUIUtility.isProSkin ? new Color(0.9f, 0.9f, 0.9f, 1f) : new Color(0.1f, 0.1f, 0.1f, 1f);
                    painter.lineWidth = 1.5f;
                    painter.lineJoin = LineJoin.Round;
                    painter.BeginPath();
                    painter.MoveTo(new Vector2(rect.xMin + rect.width * 0.18f, rect.yMin + rect.height * 0.55f));
                    painter.LineTo(new Vector2(rect.xMin + rect.width * 0.42f, rect.yMin + rect.height * 0.8f));
                    painter.LineTo(new Vector2(rect.xMin + rect.width * 0.85f, rect.yMin + rect.height * 0.2f));
                    painter.Stroke();
                };
            }
            slot.Add(square);
            return slot;
        }

        /// The opacity of a property's choice: a cyan button for opacity 1, a cyan-bordered button with a diagonal line for opacity 0.
        /// Clicking switches between those two only.
        internal static VisualElement OpacitySquare(SerializedObject serializedObject, SerializedProperty opacitySp, Action onChanged)
        {
            var path = opacitySp.propertyPath;
            var slot = SquareSlot(opacitySp.floatValue >= 0.5f ? SquareLook.Cyan : SquareLook.Slash);
            slot.RegisterCallback<ClickEvent>(_ =>
            {
                serializedObject.Update();
                var sp = serializedObject.FindProperty(path);
                sp.floatValue = sp.floatValue >= 0.5f ? 0f : 1f;
                serializedObject.ApplyModifiedProperties();
                onChanged();
            });
            return slot;
        }

        /// A tri-state checkbox for a toggled object, shown when other controls manipulate it too:
        /// checked with opacity 1 (a button with a tick), unchecked with opacity 1 (an empty button), opacity 0 (cyan borders and a cyan diagonal line).
        /// Clicking cycles: unchecked, checked, opacity 0, then unchecked again. A choice with opacity 0 keeps its checked value.
        internal static VisualElement TriStateToggle(SerializedObject serializedObject, SerializedProperty choiceSp, SerializedProperty opacitySp, Action onChanged)
        {
            var choicePath = choiceSp.propertyPath;
            var opacityPath = opacitySp.propertyPath;
            var opaque = opacitySp.floatValue >= 0.5f;
            var slot = SquareSlot(!opaque ? SquareLook.Slash : choiceSp.boolValue ? SquareLook.Checked : SquareLook.Empty);
            slot.RegisterCallback<ClickEvent>(_ =>
            {
                serializedObject.Update();
                var choice = serializedObject.FindProperty(choicePath);
                var opacity = serializedObject.FindProperty(opacityPath);
                if (opacity.floatValue < 0.5f)
                {
                    opacity.floatValue = 1f;
                    choice.boolValue = false;
                }
                else if (!choice.boolValue)
                {
                    choice.boolValue = true;
                }
                else
                {
                    opacity.floatValue = 0f;
                }
                serializedObject.ApplyModifiedProperties();
                onChanged();
            });
            return slot;
        }

        /// The tri-state look of a toggle choice, read only: empty (off), tick (on), cyan diagonal (opacity below one half).
        internal static VisualElement ReadOnlyTriState(bool value, float opacity)
        {
            var slot = SquareSlot(opacity < 0.5f ? SquareLook.Slash : value ? SquareLook.Checked : SquareLook.Empty);
            slot.name = "choice-square";
            slot.tooltip = $"{(value ? "On" : "Off")}, opacity {opacity:0.##}";
            return slot;
        }

        /// A read-only property value in a fixed column: the value as text, or, when the choice has no opacity (it lets what is
        /// under it through), the cyan outline with the diagonal, as for toggles.
        internal static VisualElement ReadOnlyValueCell(string value, float opacity)
        {
            VisualElement cell;
            if (opacity <= 0f)
            {
                cell = SquareSlot(SquareLook.Slash);
            }
            else
            {
                cell = new VisualElement();
                cell.style.alignItems = Align.Center;
                cell.style.justifyContent = Justify.Center;
                var label = new Label(value) { name = "choice-value" };
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.overflow = Overflow.Hidden;
                label.style.textOverflow = TextOverflow.Ellipsis;
                label.style.maxWidth = Length.Percent(100);
                label.style.paddingLeft = label.style.paddingRight = 0;
                label.style.marginLeft = label.style.marginRight = 0;
                if (opacity < 1f) label.style.opacity = 0.5f + 0.5f * opacity;
                cell.Add(label);
            }
            cell.name = "choice-value-cell";
            cell.tooltip = $"{value}, opacity {opacity:0.##}";
            return cell;
        }

        /// A red square around a choice cell: the choice the control is at now. Inside it, the cell keeps its own outline (e.g. green).
        internal static VisualElement RedSquare(VisualElement cell, float width)
        {
            var frame = new VisualElement { name = "current-choice" };
            frame.style.width = width;
            frame.style.minWidth = width;
            frame.style.maxWidth = width;
            frame.style.alignItems = Align.Center;
            frame.style.justifyContent = Justify.Center;
            frame.style.borderTopWidth = frame.style.borderBottomWidth = frame.style.borderLeftWidth = frame.style.borderRightWidth = 1;
            frame.style.borderTopColor = frame.style.borderBottomColor = frame.style.borderLeftColor = frame.style.borderRightColor = new Color(0.95f, 0.2f, 0.2f, 1f);
            frame.tooltip = "The current choice";
            cell.style.width = cell.style.minWidth = cell.style.maxWidth = width - 2;
            frame.Add(cell);
            return frame;
        }

        /// A 1 px green outline, for the checkbox that is the default of a control.
        internal static void GreenOutline(VisualElement element)
        {
            element.style.borderTopWidth = element.style.borderBottomWidth = element.style.borderLeftWidth = element.style.borderRightWidth = 1;
            element.style.borderTopColor = element.style.borderBottomColor = element.style.borderLeftColor = element.style.borderRightColor = new Color(0.2f, 0.85f, 0.3f, 1f);
            element.style.borderTopLeftRadius = element.style.borderTopRightRadius = element.style.borderBottomLeftRadius = element.style.borderBottomRightRadius = 2;
        }

        /// Grows or shrinks the opacities to one per choice. Unity copies the last value when an array grows, so the new ones are set to 0.
        internal static void EnsureOpacities(SerializedObject serializedObject, SerializedProperty opacitiesSp, int count)
        {
            if (opacitiesSp.arraySize == count) return;
            var previous = opacitiesSp.arraySize;
            opacitiesSp.arraySize = count;
            for (var i = previous; i < count; i++) opacitiesSp.GetArrayElementAtIndex(i).floatValue = 1f; // New ones are opaque by default.
            serializedObject.ApplyModifiedProperties();
        }

        /// The first of those built-in editor icons that exists. (A missing icon is logged as an error by IconContent, so FindTexture is asked.)
        internal static Texture2D FindIcon(params string[] names)
        {
            foreach (var name in names)
            {
                var texture = EditorGUIUtility.FindTexture(name);
                if (texture != null) return texture;
            }
            return null;
        }

        /// A fixed-width column: whatever is in it fills it exactly, so a header and the rows below it line up.
        internal static VisualElement Cell(float width, VisualElement child = null)
        {
            var cell = new VisualElement();
            cell.style.width = width;
            cell.style.minWidth = width;
            cell.style.maxWidth = width;
            cell.style.flexShrink = 0;
            cell.style.flexDirection = FlexDirection.Row;
            if (child != null)
            {
                child.style.flexGrow = 1;
                child.style.flexShrink = 1;
                child.style.width = StyleKeyword.Auto;
                child.style.minWidth = 0;
                child.style.marginLeft = 0;
                child.style.marginRight = 0;
                cell.Add(child);
            }
            return cell;
        }

        /// A column that shares the remaining width equally with the other flexible columns of its row.
        internal static VisualElement FlexCell(VisualElement child)
        {
            var cell = new VisualElement();
            cell.style.flexGrow = 1;
            cell.style.flexShrink = 1;
            cell.style.flexBasis = 0;
            cell.style.minWidth = 0;
            cell.style.flexDirection = FlexDirection.Row;
            child.style.flexGrow = 1;
            child.style.flexShrink = 1;
            child.style.marginLeft = 0;
            child.style.marginRight = 0;
            cell.Add(child);
            return cell;
        }

        internal static Label Bold(string text, float width = -1f)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            if (width > 0f)
            {
                label.style.width = width;
                label.style.minWidth = width;
            }
            return label;
        }

        internal static Label Fixed(string text, float width)
        {
            var label = new Label(text);
            label.style.width = width;
            label.style.minWidth = width;
            return label;
        }

        internal static Button Btn(string text, Action onClick, float width = -1f, bool enabled = true, string tooltip = null)
        {
            var button = new Button(onClick) { text = text, tooltip = tooltip };
            if (width > 0f)
            {
                button.style.width = width;
                button.style.minWidth = width;
            }
            button.SetEnabled(enabled);
            return button;
        }

        internal static VisualElement Space(float height = 6f)
        {
            var space = new VisualElement();
            space.style.height = height;
            return space;
        }

        internal static HelpBox Help(string text, HelpBoxMessageType type) => new HelpBox(text, type);

        /// A PropertyField without a label, filling the available width of a row.
        internal static PropertyField Bare(SerializedProperty property, float width = -1f)
        {
            var field = new PropertyField(property, "");
            if (width > 0f)
            {
                field.style.width = width;
                field.style.minWidth = width;
            }
            else
            {
                field.style.flexGrow = 1;
                field.style.flexShrink = 1;
            }
            return field;
        }

        /// The foldout bar the Vixxy inspectors always had (lilxyzw's "Shuriken module title" bar), colored like GUI.color colored it.
        internal static VFoldout MakeFoldout(string title, bool value, Action<bool> onChanged, bool filled = false, Color fill = default)
        {
            return new VFoldout(title, value, onChanged, filled, fill);
        }

        internal static VList ReorderableList(SerializedObject serializedObject, string arrayPath, string title, Func<int, string> labelOf, int selectedIndex, Action<int> onSelected, Action onAdd, Action<int> onRemove, Action<int, int> onMoved)
        {
            return new VList(serializedObject, arrayPath, title, labelOf, selectedIndex, onSelected, onAdd, onRemove, onMoved);
        }

        /// A segmented bar (the IMGUI toolbar): exactly one button is on, or none when selected is -1.
        internal static ToggleButtonGroup Toolbar(IList<string> labels, int selected, Action<int> onChanged)
        {
            var group = new ToggleButtonGroup { isMultipleSelection = false, allowEmptySelection = false };
            foreach (var label in labels) group.Add(new Button { text = label });
            SetToolbar(group, labels.Count, selected);
            group.RegisterValueChangedCallback(evt =>
            {
                for (var i = 0; i < labels.Count; i++)
                {
                    if (evt.newValue[i])
                    {
                        onChanged(i);
                        return;
                    }
                }
            });
            return group;
        }

        internal static void SetToolbar(ToggleButtonGroup group, int count, int selected)
        {
            group.SetValueWithoutNotify(selected >= 0 ? new ToggleButtonGroupState(1UL << selected, count) : new ToggleButtonGroupState(0UL, count));
        }

        internal static Toggle ReadOnlyToggle(string label, bool value)
        {
            var toggle = new Toggle(label) { value = value };
            toggle.SetEnabled(false);
            return toggle;
        }

        internal static TextField ReadOnlyText(string label, string value)
        {
            var field = new TextField(label) { value = value ?? "" };
            field.SetEnabled(false);
            return field;
        }

        internal static ObjectField ReadOnlyObject(string label, Object value, Type type)
        {
            var field = new ObjectField(label) { objectType = type, allowSceneObjects = true, value = value };
            field.SetEnabled(false);
            return field;
        }

        /// Runs the action now and then every few milliseconds, for as long as the element is in a panel.
        internal static void Poll(VisualElement element, Action action, long milliseconds = 100)
        {
            element.schedule.Execute(action).Every(milliseconds);
        }

        /// Entries for a dropdown that switches an object reference to another component of the same GameObject.
        internal static List<Component> ComponentsOf(Component current)
        {
            var results = new List<Component>();
            if (current == null) return results;
            foreach (var component in current.gameObject.GetComponents<Component>())
            {
                if (component != null && !results.Contains(component)) results.Add(component); // GetComponents may contain null values for unloadable MonoBehaviours
            }
            return results;
        }

        internal static string ComponentDisplayName(Component component, Component current)
        {
            var name = component.GetType().Name;
            return (name == "Transform" ? "GameObject" : name) + (component.GetType() == current.GetType() ? $" {HVRVixxyLocalizationPhrase.CurrentLabel}" : "");
        }

        /// A "Type..." dropdown listing the components of the GameObject of the component currently referenced.
        internal static DropdownField ComponentTypeDropdown(Component current, Action<Component> onSwitch, float width)
        {
            var components = ComponentsOf(current);
            var names = new List<string>();
            var map = new List<Component>();
            foreach (var component in components)
            {
                var name = ComponentDisplayName(component, current);
                if (names.Contains(name)) continue;
                names.Add(name);
                map.Add(component);
            }
            var choices = new List<string> { HVRVixxyLocalizationPhrase.TypeSelectionLabel };
            choices.AddRange(names);
            var dropdown = new DropdownField(choices, 0);
            dropdown.style.width = width;
            dropdown.style.minWidth = width;
            dropdown.RegisterValueChangedCallback(evt =>
            {
                var index = choices.IndexOf(evt.newValue);
                if (index > 0) onSwitch(map[index - 1]);
            });
            return dropdown;
        }

        /// The address selector: a path text field, an asset field, and a button to clear both.
        internal static VisualElement AddressSelector(SerializedObject serializedObject, string addressPropertyPath)
        {
            var property = serializedObject.FindProperty(addressPropertyPath);
            var assetSp = property.FindPropertyRelative(nameof(HVRAddressSelector.asset));
            var pathSp = property.FindPropertyRelative(nameof(HVRAddressSelector.path));
            var assetPath = assetSp.propertyPath;
            var pathPath = pathSp.propertyPath;

            var row = Row();
            row.Add(Fixed("Address", 100));
            var pathField = Bare(pathSp);
            var resolvedField = new TextField { isReadOnly = true };
            resolvedField.style.flexGrow = 1;
            resolvedField.SetEnabled(false);
            var assetField = Bare(assetSp);
            var clear = Btn(HVR_EditorHelpers.CrossSymbol, () =>
            {
                serializedObject.FindProperty(assetPath).objectReferenceValue = null;
                serializedObject.FindProperty(pathPath).stringValue = "";
                serializedObject.ApplyModifiedProperties();
            }, HVR_EditorHelpers.DeleteButtonWidth);

            void Refresh()
            {
                serializedObject.Update();
                var asset = serializedObject.FindProperty(assetPath).objectReferenceValue;
                var path = serializedObject.FindProperty(pathPath).stringValue;
                pathField.style.display = asset != null ? DisplayStyle.None : DisplayStyle.Flex;
                resolvedField.style.display = asset != null ? DisplayStyle.Flex : DisplayStyle.None;
                resolvedField.SetValueWithoutNotify(asset != null ? ((HVRAddress)asset).AsPath() : "");
                assetField.SetEnabled(string.IsNullOrWhiteSpace(path));
                clear.SetEnabled(!string.IsNullOrWhiteSpace(path) || asset != null);
            }

            row.Add(pathField);
            row.Add(resolvedField);
            row.Add(assetField);
            row.Add(clear);
            row.TrackPropertyValue(pathSp, _ => Refresh());
            row.TrackPropertyValue(assetSp, _ => Refresh());
            row.schedule.Execute(Refresh).ExecuteLater(0);
            return row;
        }
    }

    /// A foldout drawn as the old IMGUI bar: 22 pixels high, starting 8 pixels left of the content, with an arrow.
    internal sealed class VFoldout : VisualElement
    {
        private readonly VisualElement _content = new VisualElement();
        private readonly Label _arrow = new Label();
        private bool _value;

        public override VisualElement contentContainer => _content;

        internal VFoldout(string title, bool value, Action<bool> onChanged, bool filled, Color fill)
        {
            _value = value;

            var header = new VisualElement();
            header.style.height = 22;
            header.style.marginLeft = -8;
            header.style.marginTop = 2;
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            VUI.Fill(header, 0.32f, 0.78f, filled ? fill : Color.white);

            _arrow.style.position = Position.Absolute;
            _arrow.style.left = 4;
            _arrow.style.top = 2;
            _arrow.style.width = 13;
            _arrow.style.height = 16;
            _arrow.style.fontSize = 9;
            _arrow.style.unityTextAlign = TextAnchor.MiddleCenter;
            _arrow.style.paddingLeft = _arrow.style.paddingRight = _arrow.style.paddingTop = _arrow.style.paddingBottom = 0;
            _arrow.style.marginLeft = _arrow.style.marginRight = _arrow.style.marginTop = _arrow.style.marginBottom = 0;
            _arrow.pickingMode = PickingMode.Ignore;
            header.Add(_arrow);

            var label = new Label(title);
            label.pickingMode = PickingMode.Ignore;
            label.style.paddingLeft = 20;
            label.style.paddingBottom = 3;
            label.style.marginLeft = 0;
            header.Add(label);

            header.RegisterCallback<ClickEvent>(_ =>
            {
                Set(!_value);
                onChanged(_value);
            });

            hierarchy.Add(header);
            hierarchy.Add(_content);
            Set(value);
        }

        private void Set(bool value)
        {
            _value = value;
            _content.style.display = value ? DisplayStyle.Flex : DisplayStyle.None;
            _arrow.text = value ? "\u25BC" : "\u25B6";
        }
    }

    /// What ReorderableList looked like: a header bar, rows you select and drag, a footer with + and - buttons.
    internal sealed class VList : VisualElement
    {
        private const float RowHeight = 18f;
        private ListView _view;

        /// Draws the rows again, after what they say changed.
        internal void Refresh() => _view?.RefreshItems();

        internal VList(SerializedObject serializedObject, string arrayPath, string title, Func<int, string> labelOf, int selectedIndex, Action<int> onSelected, Action onAdd, Action<int> onRemove, Action<int, int> onMoved)
        {
            var count = serializedObject.FindProperty(arrayPath).arraySize;
            style.marginTop = 2;
            style.marginBottom = 2;

            var header = new Label(title);
            header.style.height = 18;
            header.style.paddingLeft = 6;
            header.style.unityTextAlign = TextAnchor.MiddleLeft;
            VUI.Fill(header, 0.25f, 0.76f, Color.white, 0f);
            Add(header);

            var items = new List<int>();
            for (var i = 0; i < count; i++) items.Add(i);

            var view = new ListView(items, RowHeight, () =>
            {
                var label = new Label();
                label.style.unityTextAlign = TextAnchor.MiddleLeft;
                label.style.paddingLeft = 4;
                return label;
            }, (element, index) => ((Label)element).text = index < count ? labelOf(index) : "")
            {
                reorderable = true,
                reorderMode = ListViewReorderMode.Animated,
                selectionType = SelectionType.Single,
                showBorder = false,
                showAlternatingRowBackgrounds = AlternatingRowBackground.None,
                virtualizationMethod = CollectionVirtualizationMethod.FixedHeight,
                horizontalScrollingEnabled = false,
            };
            _view = view;
            view.style.height = Mathf.Max(count, 1) * RowHeight;
            view.style.flexGrow = 0;
            var scrollView = view.Q<ScrollView>();
            if (scrollView != null) scrollView.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            VUI.Fill(view, 0.21f, 0.86f, Color.white, 0f);
            if (selectedIndex >= 0 && selectedIndex < count) view.SetSelectionWithoutNotify(new[] { selectedIndex });

            // The - button follows the selection: the list is not built again when a row is selected.
            VisualElement minus = null;
            view.selectedIndicesChanged += indices =>
            {
                var first = -1;
                foreach (var index in indices)
                {
                    first = index;
                    break;
                }
                if (minus != null) SetFooterButtonEnabled(minus, first >= 0 && first < count);
                onSelected(first);
            };
            view.itemIndexChanged += (from, to) =>
            {
                serializedObject.Update();
                serializedObject.FindProperty(arrayPath).MoveArrayElement(from, to);
                serializedObject.ApplyModifiedProperties();
                onMoved(from, to);
            };
            Add(view);

            var footer = new VisualElement();
            footer.style.flexDirection = FlexDirection.Row;
            footer.style.justifyContent = Justify.FlexEnd;
            footer.style.height = 16;
            VUI.Fill(footer, 0.25f, 0.76f, Color.white, 0f);
            if (onAdd != null) footer.Add(FooterButton("Toolbar Plus", onAdd, true));
            minus = FooterButton("Toolbar Minus", () =>
            {
                var index = view.selectedIndex;
                if (index >= 0 && index < count) onRemove(index);
            }, selectedIndex >= 0 && selectedIndex < count);
            footer.Add(minus);
            Add(footer);
        }

        private static Texture2D FindIcon(params string[] names) => VUI.FindIcon(names);

        private static VisualElement FooterButton(string icon, Action onClick, bool enabled)
        {
            var button = new VisualElement();
            button.style.width = 25;
            button.style.height = 16;
            button.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
            var image = FindIcon("d_" + icon, icon);
            if (image != null)
            {
                button.style.backgroundImage = new StyleBackground(image);
            }
            else
            {
                var fallback = new Label(icon.EndsWith("Plus") ? "+" : "\u2212");
                fallback.pickingMode = PickingMode.Ignore;
                fallback.style.unityTextAlign = TextAnchor.MiddleCenter;
                fallback.style.flexGrow = 1;
                button.Add(fallback);
            }
            // The callback is always there; it does nothing while the button is disabled (the enabled state can change later).
            SetFooterButtonEnabled(button, enabled);
            button.RegisterCallback<ClickEvent>(_ =>
            {
                if (button.userData is true) onClick();
            });
            return button;
        }

        private static void SetFooterButtonEnabled(VisualElement button, bool enabled)
        {
            button.userData = enabled;
            button.style.opacity = enabled ? 1f : 0.4f;
        }
    }
}
