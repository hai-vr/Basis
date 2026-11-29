using System;
using System.Collections.Generic;
using System.Linq;
using HVR.Basis.Comms;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HVR.Vixxy.Editor
{
    /// Knows which toggles and properties are also manipulated by other Vixxy controls of the same avatar (or scene, outside avatars).
    /// Built once per inspector build: it walks every control, so it must not be asked for each row.
    internal class VixxyOverlap
    {
        private readonly HVRVixxyControl _my;
        private readonly Dictionary<Component, HashSet<HVRVixxyControl>> _toggles = new();
        private readonly Dictionary<PropertyKey, HashSet<HVRVixxyControl>> _properties = new();

        private readonly struct PropertyKey : IEquatable<PropertyKey>
        {
            private readonly GameObject _target;
            private readonly string _className;
            private readonly string _name;
            private readonly HVRVixxyPropertyVariant _variant;

            internal PropertyKey(GameObject target, HVRVixxyPropertyBase property)
            {
                _target = target;
                _variant = property.variant;
                _name = property.propertyName;
                // A material property declared on a MeshRenderer also applies to a SkinnedMeshRenderer, and the other way around.
                var className = property.fullClassName;
                if (_variant == HVRVixxyPropertyVariant.MaterialProperty
                    && (className == typeof(SkinnedMeshRenderer).FullName || className == typeof(MeshRenderer).FullName))
                {
                    className = typeof(Renderer).FullName;
                }
                _className = className;
            }

            public bool Equals(PropertyKey other) => _target == other._target && _className == other._className && _name == other._name && _variant == other._variant;
            public override bool Equals(object obj) => obj is PropertyKey other && Equals(other);
            public override int GetHashCode() => HashCode.Combine(_target, _className, _name, _variant);
        }

        internal VixxyOverlap(HVRVixxyControl my)
        {
            _my = my;
            var avatar = HVRCommsUtil.GetAvatar(my);
            var context = avatar != null ? avatar.transform : null;

            var controls = context != null
                ? context.GetComponentsInChildren<HVRVixxyControl>(true)
                : Object.FindObjectsByType<HVRVixxyControl>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                    .Where(control => control.gameObject.scene == my.gameObject.scene).ToArray();

            foreach (var control in controls)
            {
                if (control == null) continue;

                if (control.activations != null)
                {
                    foreach (var activation in control.activations)
                    {
                        if (activation?.component == null) continue;
                        Add(_toggles, activation.component, control);
                    }
                }

                if (control.subjects == null) continue;
                var subjectContext = context != null ? context : control.transform.root;
                foreach (var subject in control.subjects)
                {
                    if (subject?.properties == null || subject.properties.Count == 0) continue;
                    var targets = HVRVixxyControl.ResolveSubjectObjects(subject, subjectContext);
                    foreach (var property in subject.properties)
                    {
                        if (property == null) continue;
                        foreach (var target in targets) Add(_properties, new PropertyKey(target, property), control);
                    }
                }
            }
        }

        private static void Add<TKey>(Dictionary<TKey, HashSet<HVRVixxyControl>> map, TKey key, HVRVixxyControl control)
        {
            if (!map.TryGetValue(key, out var set)) map[key] = set = new HashSet<HVRVixxyControl>();
            set.Add(control);
        }

        private bool HasOther(HashSet<HVRVixxyControl> set) => set != null && set.Any(control => control != _my);

        /// True if another control also toggles this component.
        internal bool IsToggledByAnotherControl(Component component)
        {
            return component != null && _toggles.TryGetValue(component, out var set) && HasOther(set);
        }

        /// True if another control also changes this property on at least one of the objects of the subject.
        internal bool IsChangedByAnotherControl(HVRVixxySubject subject, HVRVixxyPropertyBase property)
        {
            if (property == null) return false;
            var avatar = HVRCommsUtil.GetAvatar(_my);
            var context = avatar != null ? avatar.transform : _my.transform.root;
            foreach (var target in HVRVixxyControl.ResolveSubjectObjects(subject, context))
            {
                if (_properties.TryGetValue(new PropertyKey(target, property), out var set) && HasOther(set)) return true;
            }
            return false;
        }

        /// The opacity controls of one toggle or property are shown when another control also manipulates it,
        /// or when it is not fully opaque (an opacity below 1; a missing opacity counts as 1).
        internal static bool ShowOpacities(bool otherControl, SerializedProperty opacitiesSp)
        {
            if (otherControl) return true;
            for (var i = 0; i < opacitiesSp.arraySize; i++)
            {
                if (opacitiesSp.GetArrayElementAtIndex(i).floatValue < 1f) return true;
            }
            return false;
        }
    }
}
