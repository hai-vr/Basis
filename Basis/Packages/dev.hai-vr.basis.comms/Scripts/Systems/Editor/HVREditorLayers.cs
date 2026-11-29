using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Vixxy;
using HVR.Vixxy.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Basis.Comms.Editor
{
    /// What the Vixxy controls of an avatar do to each individual toggle and property, as BasisLayeredControl layers them at run time
    /// but worked out in edit mode, from the authored data with every control at its default value: the layers of each target, in
    /// priority order (the first wins), with their opacity and value, and what comes out.
    internal class HVREditorLayerTarget
    {
        public bool IsToggle;
        public GameObject Object;
        public UnityEngine.Object Subject; // The GameObject or component that is toggled or changed
        public string Title;
        public string Kind;
        public readonly List<HVREditorLayer> Layers = new();
        public string Result;
        public bool? InitialToggle;  // Toggles: what the object is before any layer applies (null if it cannot be told)
        public string InitialValue;  // Properties: the value the object has before any layer applies
    }

    internal class HVREditorLayer
    {
        public HVRVixxyControl Control;
        public int Rank;          // Place of the control in the priority order (0 = first)
        public bool High;         // Some opacity below 1: above every normal layer
        public int Priority;      // The number BasisLayeredControl gets: the lowest wins
        public float Opacity;     // At the current choice of the control (the default out of play mode)
        public string Value;      // At the current choice of the control (the default out of play mode)
        public float? Number;     // The value as a number, when it is one
        public int DefaultIndex;  // The choice the control has by default
        public int CurrentIndex;  // The choice the control is at now (in play mode; the default otherwise)
        public string Choices;    // Every choice: value and opacity
        public List<(bool on, float opacity)> ToggleChoices; // Toggles only: every choice, to be drawn as checkboxes
        public List<(string value, float opacity)> PropertyChoices; // Properties only: every choice, to be drawn as value cells
        public int ChoiceCount => ToggleChoices?.Count ?? PropertyChoices?.Count ?? 0;
    }

    internal static class HVREditorLayers
    {
        private const int NormalPriorityOffset = 1 << 20; // As in HVRVixxyOrchestrator
        private const float ChoiceColumnWidth = 22f;
        private const float PropertyColumnWidth = 52f;

        private static string Format(object value)
        {
            switch (value)
            {
                case null: return "(none)";
                case float f: return f.ToString("0.###", CultureInfo.InvariantCulture);
                case bool b: return b ? "on" : "off";
                default: return value.ToString();
            }
        }

        private static float? ToNumber(object value)
        {
            switch (value)
            {
                case float f: return f;
                case int i: return i;
                case bool b: return b ? 1f : 0f;
                default: return null;
            }
        }

        internal static List<HVREditorLayerTarget> Build(Transform avatarRoot)
        {
            var ordered = HVREditorWindow.CollectControlsDepthFirst(avatarRoot).SelectMany(entry => entry.controls).ToList();
            var targets = new List<HVREditorLayerTarget>();
            var byToggle = new Dictionary<Component, HVREditorLayerTarget>();
            var byProperty = new Dictionary<(GameObject, string, string, HVRVixxyPropertyVariant), HVREditorLayerTarget>();

            HVREditorLayerTarget Get<TKey>(Dictionary<TKey, HVREditorLayerTarget> map, TKey key, Func<HVREditorLayerTarget> create)
            {
                if (!map.TryGetValue(key, out var target))
                {
                    target = create();
                    map[key] = target;
                    targets.Add(target);
                }
                return target;
            }

            for (var rank = 0; rank < ordered.Count; rank++)
            {
                var control = ordered[rank];
                var count = Mathf.Max(1, control.choices != null ? control.choices.Length : 2);
                var index = Mathf.Clamp(Mathf.RoundToInt(control.defaultValue), 0, count - 1);
                var current = control.IsInitialized ? Mathf.Clamp(Mathf.RoundToInt(control.ActuatedValue), 0, count - 1) : index;

                foreach (var activation in control.activations ?? Array.Empty<HVRVixxyActivation>())
                {
                    if (activation?.component == null || !activation.HasAnyOpacity()) continue;
                    var component = activation.component;
                    var target = Get(byToggle, component, () => new HVREditorLayerTarget
                    {
                        IsToggle = true,
                        Object = component.gameObject,
                        Subject = component is Transform ? component.gameObject : component,
                        InitialToggle = activation.InitialValueOrNull is bool initial ? initial : SceneToggleOf(component),
                        Title = HVREditorWindow.HierarchyPath(component.gameObject.transform, avatarRoot),
                        Kind = component is Transform ? "GameObject active" : $"{component.GetType().Name} enabled",
                    });

                    bool Choice(int i) => activation.choices != null && i < activation.choices.Length && activation.choices[i];
                    var high = !activation.IsFullyOpaque(count);
                    var number = Choice(current) ? 1f : 0f;
                    target.Layers.Add(new HVREditorLayer
                    {
                        Control = control, Rank = rank, High = high, Priority = high ? rank : rank + NormalPriorityOffset, DefaultIndex = index, CurrentIndex = current,
                        Opacity = activation.OpacityOf(current), Value = Format(Choice(current)), Number = number,
                        Choices = string.Join(" | ", Enumerable.Range(0, count).Select(i => $"{i}: {Format(Choice(i))} at {activation.OpacityOf(i):0.##}")),
                        ToggleChoices = Enumerable.Range(0, count).Select(i => (Choice(i), activation.OpacityOf(i))).ToList(),
                    });
                }

                foreach (var subject in control.subjects ?? Array.Empty<HVRVixxySubject>())
                {
                    if (subject?.properties == null) continue;
                    var objects = HVRVixxyControl.ResolveSubjectObjects(subject, avatarRoot);
                    foreach (var property in subject.properties)
                    {
                        if (property == null || !property.HasAnyOpacity()) continue;
                        var className = property.fullClassName;
                        if (property.variant == HVRVixxyPropertyVariant.MaterialProperty
                            && (className == typeof(SkinnedMeshRenderer).FullName || className == typeof(MeshRenderer).FullName))
                        {
                            className = typeof(Renderer).FullName; // As in VixxyOverlap: the two kinds of mesh renderer share their properties
                        }

                        object ValueOf(int i)
                        {
                            try { return property.GetValueForChoice(i).Boxed(); }
                            catch (Exception) { return null; }
                        }

                        var high = !property.IsFullyOpaque(count);
                        foreach (var go in objects)
                        {
                            if (go == null) continue;
                            var shortClass = (property.fullClassName ?? "").Split('.').Last();
                            var target = Get(byProperty, (go, className, property.propertyName, property.variant), () => new HVREditorLayerTarget
                            {
                                Object = go,
                                Subject = SubjectOf(go, property),
                                InitialValue = property.InitialValueOrNull(go) is { } initial ? Format(initial) : SceneValueOf(go, property),
                                Title = $"{HVREditorWindow.HierarchyPath(go.transform, avatarRoot)}: {property.propertyName}",
                                Kind = property.variant switch
                                {
                                    HVRVixxyPropertyVariant.BlendShape => "Blend shape",
                                    HVRVixxyPropertyVariant.MaterialProperty => "Material property",
                                    HVRVixxyPropertyVariant.MeshRegion => "Mesh region (shown)",
                                    _ => $"{shortClass} property",
                                },
                            });
                            var value = ValueOf(current);
                            target.Layers.Add(new HVREditorLayer
                            {
                                Control = control, Rank = rank, High = high, Priority = high ? rank : rank + NormalPriorityOffset, DefaultIndex = index, CurrentIndex = current,
                                Opacity = property.OpacityOf(current), Value = Format(value), Number = ToNumber(value),
                                Choices = string.Join(" | ", Enumerable.Range(0, count).Select(i => $"{i}: {Format(ValueOf(i))} at {property.OpacityOf(i):0.##}")),
                                PropertyChoices = Enumerable.Range(0, count).Select(i => (Format(ValueOf(i)), property.OpacityOf(i))).ToList(),
                            });
                        }
                    }
                }
            }

            foreach (var target in targets)
            {
                target.Layers.Sort((a, b) => a.Priority.CompareTo(b.Priority));
                target.Result = Resolve(target);
            }
            return targets;
        }

        /// What the layers make: layers without opacity have no say; the first (highest priority) layer with full opacity decides
        /// where the ones above it, partly transparent, blend in. Without a fully opaque layer the object's own value shows through.
        private static string Resolve(HVREditorLayerTarget target)
        {
            var active = target.Layers.Where(layer => layer.Opacity > 0f).ToList();
            if (active.Count == 0) return "No layer has any say: the object keeps its own value.";

            var opaque = active.FindIndex(layer => layer.Opacity >= 1f);
            var above = opaque >= 0 ? active.GetRange(0, opaque) : active;
            var baseLayer = opaque >= 0 ? active[opaque] : null;
            var throughText = baseLayer == null ? " (with the object's own value showing through)" : "";

            if (baseLayer != null && above.Count == 0) return $"{baseLayer.Value}  (from {baseLayer.Control.name})";

            if (active.All(layer => layer.Number.HasValue))
            {
                var value = baseLayer?.Number ?? 0f;
                for (var i = above.Count - 1; i >= 0; i--) value = Mathf.Lerp(value, above[i].Number.Value, above[i].Opacity);
                var text = target.IsToggle ? (value >= 0.5f ? "on" : "off") : value.ToString("0.###", CultureInfo.InvariantCulture);
                var partly = value > 0.001f && value < 0.999f ? $" (blend {value:0.##})" : "";
                return $"{text}{partly}{throughText}";
            }

            // Not numbers: the layer with the most opacity wins, as in BasisLayeredControl for values that cannot be mixed.
            var heaviest = active.OrderByDescending(layer => layer.Opacity).ThenBy(layer => layer.Priority).First();
            return $"{heaviest.Value}  (from {heaviest.Control.name}, the one with the most opacity){throughText}";
        }

        private static bool? SceneToggleOf(Component component)
        {
            switch (component)
            {
                case Transform t: return t.gameObject.activeSelf;
                case Behaviour b: return b.enabled;
                case Renderer r: return r.enabled;
                case Collider c: return c.enabled;
                default: return null;
            }
        }

        /// The value a property has now on the object, as text; empty if it cannot be read.
        private static string SceneValueOf(GameObject go, HVRVixxyPropertyBase property)
        {
            try
            {
                if (!HVR_ComponentDictionary.TryGetComponentType(property.fullClassName, out var type)) return "";
                var component = go.GetComponent(type);
                if (component == null && property.variant == HVRVixxyPropertyVariant.MaterialProperty) component = go.GetComponent<Renderer>();
                if (component == null) return "";

                if (property.variant == HVRVixxyPropertyVariant.MeshRegion)
                {
                    if (component is BasisMeshRegionSelector regions)
                    {
                        var index = regions.IndexOfRegion(property.propertyName);
                        if (index >= 0 && regions.regionVisible != null && index < regions.regionVisible.Length) return Format(regions.regionVisible[index]);
                    }
                    return "";
                }

                if (property.variant == HVRVixxyPropertyVariant.BlendShape)
                {
                    if (component is SkinnedMeshRenderer smr && smr.sharedMesh != null)
                    {
                        var index = smr.sharedMesh.GetBlendShapeIndex(property.propertyName);
                        if (index >= 0) return Format(smr.GetBlendShapeWeight(index));
                    }
                    return "";
                }

                if (property.variant == HVRVixxyPropertyVariant.MaterialProperty)
                {
                    if (component is not Renderer renderer) return "";
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null || !material.HasProperty(property.propertyName)) continue;
                        switch (property)
                        {
                            case HVRVixxyPropertyColor or HVRVixxyPropertyColor32 or HVRVixxyPropertyColorHDR: return material.GetColor(property.propertyName).ToString();
                            case HVRVixxyPropertyFloat: return Format(material.GetFloat(property.propertyName));
                            case HVRVixxyPropertyInt: return material.GetInt(property.propertyName).ToString();
                            case HVRVixxyPropertyVector4 or HVRVixxyPropertyVector3: return material.GetVector(property.propertyName).ToString();
                            case HVRVixxyPropertyTexture: return material.GetTexture(property.propertyName) is { } texture ? texture.name : "(none)";
                        }
                    }
                    return "";
                }

                var field = HVRVixxyControl.GetFieldInfoOrNull(type, property.propertyName);
                if (field != null) return Format(field.GetValue(component));
                var info = HVRVixxyControl.GetPropertyInfoOrNull(type, property.propertyName);
                if (info != null) return Format(info.GetValue(component));
            }
            catch (Exception)
            {
                // Something that cannot be read in edit mode: no value
            }
            return "";
        }

        /// The component a property is changed on, or the GameObject when it has none.
        private static UnityEngine.Object SubjectOf(GameObject go, HVRVixxyPropertyBase property)
        {
            if (HVR_ComponentDictionary.TryGetComponentType(property.fullClassName, out var type))
            {
                var component = go.GetComponent(type);
                if (component == null && property.variant == HVRVixxyPropertyVariant.MaterialProperty) component = go.GetComponent<Renderer>();
                if (component != null) return component;
            }
            return go;
        }

        // ---------- View ----------

        /// filter: the text of the Filter field, kept by the window across rebuilds; setFilter is told each change.
        internal static VisualElement BuildView(Transform avatarRoot, string filter, Action<string> setFilter)
        {
            var root = new VisualElement { name = "layers-view" };
            // What several layers act on, and what a single layer acts on with an opacity below 1 on some choice
            // (that layer lets the scene value, or a lower layer, show through).
            var targets = Build(avatarRoot).Where(target => target.Layers.Count >= 2 || target.Layers.Any(layer => layer.High)).ToList();
            root.Add(VUI.Bold("Layers"));

            var list = new VisualElement { name = "layers-list" };
            var currentFilter = filter;

            void Fill()
            {
                list.Clear();
                foreach (var target in targets)
                {
                    if (!string.IsNullOrEmpty(currentFilter)
                        && !target.Title.Contains(currentFilter, StringComparison.OrdinalIgnoreCase)
                        && !target.Layers.Any(layer => layer.Control.name.Contains(currentFilter, StringComparison.OrdinalIgnoreCase))) continue;
                    list.Add(BuildTarget(target));
                }
                if (list.childCount == 0) list.Add(new Label("Nothing to show.") { style = { opacity = 0.7f } });
            }

            var filterField = new TextField("Filter") { value = filter };
            filterField.RegisterValueChangedCallback(evt => { currentFilter = evt.newValue; setFilter?.Invoke(currentFilter); Fill(); });
            root.Add(filterField);
            root.Add(VUI.Space());
            Fill();
            root.Add(list);

            return root;
        }

        /// The usual object field, disabled so that it is clear it cannot be changed. A disabled field takes no clicks, so its elements
        /// ignore the pointer and a wrapper around it selects (and pings) the object.
        private static VisualElement DisabledField(UnityEngine.Object value, GameObject select, string fieldName)
        {
            var field = new UnityEditor.UIElements.ObjectField { objectType = value.GetType(), allowSceneObjects = true, value = value, name = fieldName };
            field.SetEnabled(false);
            field.style.flexGrow = 1;
            field.style.marginLeft = field.style.marginRight = field.style.marginTop = field.style.marginBottom = 0;
            field.Query<VisualElement>().ForEach(element => element.pickingMode = PickingMode.Ignore);
            var wrapper = new VisualElement { tooltip = "Click to select" };
            wrapper.style.flexGrow = 1;
            wrapper.style.flexShrink = 1;
            wrapper.style.minWidth = 60;
            wrapper.Add(field);
            wrapper.RegisterCallback<ClickEvent>(_ => HVREditorWindow.SelectAndPing(select));
            return wrapper;
        }

        private static VisualElement BuildTarget(HVREditorLayerTarget target)
        {
            var box = VUI.Box();
            box.name = "layer-target";
            box.style.marginBottom = 4;
            var header = VUI.Row();
            var title = new Label(target.Title);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.flexGrow = 1;
            title.style.flexShrink = 1;
            title.style.overflow = Overflow.Hidden;
            title.style.textOverflow = TextOverflow.Ellipsis;
            header.Add(title);
            header.Add(new Label(target.Kind) { style = { opacity = 0.6f, marginLeft = 6 } });
            box.Add(header);
            if (target.Subject != null) box.Add(DisabledField(target.Subject, target.Object, "layer-subject"));
            box.Add(new Label($"Result: {target.Result}") { name = "layer-result", style = { whiteSpace = WhiteSpace.Normal } });

            // One column per choice (checkboxes for toggles, values for properties), lined up from one layer to the next so that
            // they can be compared, with the value in the scene under them.
            var columns = target.Layers.Max(layer => layer.ChoiceCount);
            var columnWidth = target.IsToggle ? ChoiceColumnWidth : PropertyColumnWidth;
            {
                var heading = VUI.Row();
                heading.style.alignItems = Align.Center;
                heading.Add(new Label("") { style = { flexGrow = 1 } });
                heading.Add(new Label("choice") { style = { opacity = 0.5f, fontSize = 10, marginRight = 4 } });
                for (var i = 0; i < columns; i++) heading.Add(new Label($"{i}") { style = { width = columnWidth, minWidth = columnWidth, unityTextAlign = TextAnchor.MiddleCenter, opacity = 0.6f, fontSize = 10 } });
                heading.Add(new Label("") { style = { width = 46 } });
                box.Add(heading);
            }

            foreach (var layer in target.Layers)
            {
                var row = VUI.Row();
                row.name = "layer-row";
                row.tooltip = layer.Choices;
                row.style.alignItems = Align.Center;
                if (layer.Opacity <= 0f) row.style.opacity = 0.45f;

                row.Add(new Label($"#{layer.Rank + 1}") { style = { width = 34, opacity = 0.6f } });
                row.Add(new Label(layer.High ? "high" : "normal") { style = { width = 46, opacity = 0.8f } });
                var control = layer.Control;
                row.Add(DisabledField(control, control.gameObject, "layer-control"));
                for (var choiceIndex = 0; choiceIndex < layer.ChoiceCount; choiceIndex++)
                {
                    VisualElement cell;
                    if (target.IsToggle)
                    {
                        var (on, opacity) = layer.ToggleChoices[choiceIndex];
                        cell = VUI.ReadOnlyTriState(on, opacity);
                    }
                    else
                    {
                        var (value, opacity) = layer.PropertyChoices[choiceIndex];
                        cell = VUI.ReadOnlyValueCell(value, opacity);
                    }
                    if (choiceIndex == layer.DefaultIndex) VUI.GreenOutline(cell);
                    cell.style.width = columnWidth;
                    cell.style.minWidth = columnWidth;
                    cell.style.maxWidth = columnWidth;
                    row.Add(choiceIndex == layer.CurrentIndex ? VUI.RedSquare(cell, columnWidth) : cell);
                }
                for (var i = layer.ChoiceCount; i < columns; i++) row.Add(new VisualElement { style = { width = columnWidth, minWidth = columnWidth } });
                row.Add(new Label($"\u00D7{layer.Opacity.ToString("0.##", CultureInfo.InvariantCulture)}") { style = { width = 46, unityTextAlign = TextAnchor.MiddleRight }, tooltip = "Opacity at the current choice of the control (the default out of play mode)" });
                box.Add(row);
            }

            // The value the object has now in the scene, under the values of the layers.
            if (target.IsToggle ? target.InitialToggle.HasValue : !string.IsNullOrEmpty(target.InitialValue))
            {
                var scene = VUI.Row();
                scene.name = "layer-initial";
                scene.style.alignItems = Align.Center;
                scene.Add(new Label("Initial") { style = { flexGrow = 1, opacity = 0.7f, unityTextAlign = TextAnchor.MiddleRight, marginRight = 6 }, tooltip = "The value before any layer applies (in play mode, what it was when Vixxy took it over)" });
                var cell = target.IsToggle ? VUI.ReadOnlyTriState(target.InitialToggle.Value, 1f) : VUI.ReadOnlyValueCell(target.InitialValue, 1f);
                cell.style.width = columnWidth;
                cell.style.minWidth = columnWidth;
                cell.style.maxWidth = columnWidth;
                scene.Add(cell);
                for (var i = 1; i < columns; i++) scene.Add(new VisualElement { style = { width = columnWidth, minWidth = columnWidth } });
                scene.Add(new Label("") { style = { width = 46 } });
                box.Add(scene);
            }
            return box;
        }
    }
}
