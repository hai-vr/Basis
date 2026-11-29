using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace HVR.Basis.Comms
{
    /// Overrides the value of the Vixxy controls on the same GameObject, based on whether some components are enabled.
    /// A component counts as enabled when its GameObject is active in the hierarchy (not only active itself) and, if it has an enabled
    /// state (Behaviour, Renderer, Collider, Cloth, LODGroup, or any other type with a public bool "enabled" property), that state is on.
    /// A Transform, or a component with no enabled state, stands for its GameObject: only whether the GameObject is active in the hierarchy counts.
    /// The priorities are checked in order, the first one that passes decides; otherwise the fallback decides.
    /// This works whatever the enabled state of this component, or the active state of its GameObject.
    [HelpURL("https://docs.hai-vr.dev/docs/basis/avatar-customization/component-condition")]
    [AddComponentMenu("HVR.Basis/HVR Component Condition")]
    public class HVRComponentCondition : MonoBehaviour
    {
        public event ConditionChanged OnConditionChanged;
        public delegate void ConditionChanged(HVRComponentConditionEffect effect, float value);

        [SerializeField] internal HVRComponentConditionEffect fallbackEffect = HVRComponentConditionEffect.DoNotOverride;
        [SerializeField] internal float fallbackOutput = 0f;

        [SerializeField] internal HVRComponentConditionPriority[] priorities = {
            new()
            {
                subjects = Array.Empty<Component>(),
                condition = HVRComponentConditionCheck.IsAnyEnabled,
                effect = HVRComponentConditionEffect.OverrideValue,
                output = 1f,
            }
        };

        private readonly List<RuntimePriority> _runtimePriorities = new();
        private float _previousValue = float.MinValue;
        private HVRComponentConditionEffect _previousEffect = HVRComponentConditionEffect.DoNotOverride;

        // Built when a control registers this component with the orchestrator, not in Awake: this component needs to work even if it is
        // disabled or its GameObject was never active, and a component added by code in play mode (e.g. generated during an NDMF build in
        // Test in Editor) runs Awake before its fields are set, which would leave it with no priorities.
        internal void BuildPriorities()
        {
            _runtimePriorities.Clear();

            foreach (var priority in priorities)
            {
                if (priority?.subjects == null) continue;

                var subjects = new List<Component>();
                foreach (var subject in priority.subjects)
                {
                    if (null != subject) subjects.Add(subject);
                }
                if (subjects.Count == 0) continue;

                _runtimePriorities.Add(new RuntimePriority
                {
                    subjects = subjects,
                    condition = priority.condition,
                    effect = priority.effect,
                    output = priority.output,
                });
            }
        }

        /// The next Evaluate notifies the result even if it did not change, so that a control that registers late gets it.
        /// Several controls on the same GameObject can listen to the same condition.
        internal bool HasListeners => OnConditionChanged != null;

        internal void ResetNotification()
        {
            _previousValue = float.MinValue;
            _previousEffect = HVRComponentConditionEffect.DoNotOverride;
        }

        public bool Evaluate()
        {
            var (newEffect, newValue) = Calculate();
            if (!Mathf.Approximately(newValue, _previousValue) || newEffect != _previousEffect)
            {
                _previousValue = newValue;
                _previousEffect = newEffect;
                OnConditionChanged?.Invoke(newEffect, newEffect == HVRComponentConditionEffect.OverrideValue ? newValue : 0f);
                return true;
            }

            return false;
        }

        private (HVRComponentConditionEffect, float) Calculate()
        {
            foreach (var priority in _runtimePriorities)
            {
                if (Passes(priority)) return (priority.effect, priority.output);
            }

            return (fallbackEffect, fallbackEffect == HVRComponentConditionEffect.OverrideValue ? fallbackOutput : 0f);
        }

        private static bool Passes(RuntimePriority priority)
        {
            var condition = priority.condition;
            var wantsEnabled = condition == HVRComponentConditionCheck.IsAnyEnabled || condition == HVRComponentConditionCheck.AreAllEnabled;
            var all = condition == HVRComponentConditionCheck.AreAllEnabled || condition == HVRComponentConditionCheck.AreAllDisabled;
            foreach (var subject in priority.subjects)
            {
                var matches = IsEnabled(subject) == wantsEnabled;
                if (all && !matches) return false;
                if (!all && matches) return true;
            }
            return all;
        }

        /// Whether the component is enabled: its GameObject is active in the hierarchy, and its own enabled state (if it has one) is on.
        /// A destroyed component is not enabled.
        public static bool IsEnabled(Component component)
        {
            if (null == component) return false;
            if (!component.gameObject.activeInHierarchy) return false;
            switch (component)
            {
                case Transform: return true;
                case Behaviour behaviour: return behaviour.enabled;
                case Renderer renderer: return renderer.enabled;
                case Collider collider: return collider.enabled;
                case Cloth cloth: return cloth.enabled;
                case LODGroup lodGroup: return lodGroup.enabled;
                default:
                    var getter = EnabledGetterOf(component.GetType());
                    return getter == null || getter(component);
            }
        }

        /// Whether the component has an enabled state of its own (otherwise it stands for its GameObject).
        public static bool HasEnabledState(Component component)
        {
            if (null == component) return false;
            return component switch
            {
                Transform => false,
                Behaviour or Renderer or Collider or Cloth or LODGroup => true,
                _ => EnabledGetterOf(component.GetType()) != null,
            };
        }

        private static readonly Dictionary<Type, Func<Component, bool>> EnabledGetters = new();

        private static readonly MethodInfo TypedGetterMethod = typeof(HVRComponentCondition).GetMethod(nameof(TypedGetter), BindingFlags.NonPublic | BindingFlags.Static);

        /// A delegate on the getter itself: reading it through PropertyInfo.GetValue would box the bool every frame.
        [UnityEngine.Scripting.Preserve]
        private static Func<Component, bool> TypedGetter<T>(MethodInfo getMethod) where T : Component
        {
            var typed = (Func<T, bool>)getMethod.CreateDelegate(typeof(Func<T, bool>));
            return component => typed((T)component);
        }

        /// Other types with a public bool "enabled" property; null when the type has none.
        private static Func<Component, bool> EnabledGetterOf(Type type)
        {
            if (EnabledGetters.TryGetValue(type, out var getter)) return getter;
            var property = type.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance);
            getter = property != null && property.PropertyType == typeof(bool) && property.CanRead && property.GetIndexParameters().Length == 0
                ? (Func<Component, bool>)TypedGetterMethod.MakeGenericMethod(type).Invoke(null, new object[] { property.GetGetMethod() })
                : null;
            EnabledGetters[type] = getter;
            return getter;
        }

        private class RuntimePriority
        {
            public List<Component> subjects;
            public HVRComponentConditionCheck condition;
            public float output;
            public HVRComponentConditionEffect effect;
        }
    }

    [Serializable]
    public class HVRComponentConditionPriority
    {
        /// The components to check. A Transform stands for its GameObject (only whether it is active in the hierarchy counts).
        public Component[] subjects;
        public HVRComponentConditionCheck condition;
        public HVRComponentConditionEffect effect;
        public float output;
    }

    [Serializable]
    public enum HVRComponentConditionCheck
    {
        IsAnyEnabled,
        AreAllEnabled,
        IsAnyDisabled,
        AreAllDisabled,
    }

    [Serializable]
    public enum HVRComponentConditionEffect
    {
        OverrideValue,
        DoNotOverride,
    }
}
