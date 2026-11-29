using System;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace HVR.Vixxy.Editor
{
    public class VLayoutFilters
    {
        private readonly HVRVixxyControl my;
        private readonly SerializedObject serializedObject;
        private readonly HVRVixxyControlEditor _editor;

        private int _selectedIndex = -1;

        internal VLayoutFilters(HVRVixxyControlEditor editor)
        {
            _editor = editor;
            my = (HVRVixxyControl)editor.target;
            serializedObject = editor.serializedObject;
        }

        private VisualElement _detail;

        internal VisualElement Build()
        {
            var root = new VisualElement();
            root.Add(VUI.Space());

            var filtersSp = serializedObject.FindProperty(nameof(HVRVixxyControl.filters));
            var filtersPath = filtersSp.propertyPath;
            if (_selectedIndex >= filtersSp.arraySize) _selectedIndex = -1;

            var list = VUI.ReorderableList(serializedObject, filtersPath, HVRVixxyLocalizationPhrase.FiltersLabel,
                index =>
                {
                    var element = serializedObject.FindProperty(filtersPath).GetArrayElementAtIndex(index);
                    return element.managedReferenceValue != null ? DisplayNameOf(element.managedReferenceValue.GetType(), element.managedReferenceValue) : "(missing)";
                },
                _selectedIndex,
                index =>
                {
                    _selectedIndex = index;
                    FillDetail();
                },
                null, // Filters are added with the buttons below
                index =>
                {
                    if (index < 0) return;
                    serializedObject.Update();
                    serializedObject.FindProperty(filtersPath).DeleteArrayElementAtIndex(index);
                    serializedObject.ApplyModifiedProperties();
                    _selectedIndex = -1;
                    _editor.Rebuild();
                },
                (from, to) =>
                {
                    _selectedIndex = to;
                    FillDetail();
                });
            root.Add(list);
            root.TrackSerializedObjectValue(serializedObject, _ => list.Refresh());
            root.Add(VUI.Space());

            _detail = new VisualElement();
            root.Add(_detail);
            FillDetail();

            root.Add(AddFilterButton<HVRCurveVixxyFilter>());
            root.Add(AddFilterButton<HVRMoveTowardsVixxyFilter>());
            root.Add(AddFilterButton<HVRSmoothVixxyFilter>());
            root.Add(VUI.Space());

            return root;
        }

        private void FillDetail()
        {
            _detail.Clear();
            var filtersSp = serializedObject.FindProperty(nameof(HVRVixxyControl.filters));
            if (_selectedIndex < 0 || _selectedIndex >= filtersSp.arraySize) return;

            var element = filtersSp.GetArrayElementAtIndex(_selectedIndex);
            if (element.managedReferenceValue == null) return;

            var box = VUI.Box();
            box.Add(VUI.Bold($"{HVRVixxyLocalizationPhrase.FilterLabel} #{_selectedIndex + 1} ({DisplayNameOf(element.managedReferenceValue.GetType())})"));

            if (element.managedReferenceValue is HVRCurveVixxyFilter)
            {
                box.Add(new PropertyField(element.FindPropertyRelative(nameof(HVRCurveVixxyFilter.curve))));
            }
            else if (element.managedReferenceValue is HVRMoveTowardsVixxyFilter)
            {
                box.Add(new PropertyField(element.FindPropertyRelative(nameof(HVRMoveTowardsVixxyFilter.secondsPerUnit))));
            }
            else if (element.managedReferenceValue is HVRSmoothVixxyFilter)
            {
                box.Add(new PropertyField(element.FindPropertyRelative(nameof(HVRSmoothVixxyFilter.secondsPerUnit))));
            }
            _detail.Add(box);
            _detail.Bind(serializedObject);
        }

        private Button AddFilterButton<TFilter>() where TFilter : HVRVixxyFilterBase, new()
        {
            return VUI.Btn(string.Format(HVRVixxyLocalizationPhrase.AddFilterOfTypeLabel, DisplayNameOf<TFilter>()), () =>
            {
                var filtersSp = serializedObject.FindProperty(nameof(HVRVixxyControl.filters));
                var indexToPutData = filtersSp.arraySize;
                filtersSp.arraySize = indexToPutData + 1;
                filtersSp.GetArrayElementAtIndex(indexToPutData).managedReferenceValue = new TFilter();
                serializedObject.ApplyModifiedProperties();
                _selectedIndex = indexToPutData;
                _editor.Rebuild();
            });
        }

        private string DisplayNameOf<TFilter>() where TFilter : HVRVixxyFilterBase
        {
            return DisplayNameOf(typeof(TFilter));
        }

        private static string DisplayNameOf(Type type, object instance = null)
        {
            if (instance != null)
            {
                var prefix = DisplayNameOf(type, null);
                if (instance is HVRMoveTowardsVixxyFilter moveTowards) { return $"{prefix} ({moveTowards.secondsPerUnit:0.##}s per unit)"; }
                if (instance is HVRSmoothVixxyFilter smooth) { return $"{prefix} ({smooth.secondsPerUnit:0.##}s per unit)"; }
                return prefix;
            }

            return type switch
            {
                _ when type == typeof(HVRCurveVixxyFilter) => HVRVixxyLocalizationPhrase.CurveLabel,
                _ when type == typeof(HVRMoveTowardsVixxyFilter) => HVRVixxyLocalizationPhrase.LinearMoveTowardsValueLabel,
                _ when type == typeof(HVRSmoothVixxyFilter) => HVRVixxyLocalizationPhrase.SmoothTowardsValueLabel,
                _ => type.Name
            };
        }
    }
}
