#nullable enable
using System;
using System.Collections.Generic;
using HVR.Basis.NDMF.ModularAvatar.MAPort;
using nadena.dev.modular_avatar.core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HVR.Basis.NDMF.ModularAvatar
{
    // The analysis follows Modular Avatar 1.19.0, Editor/ReactiveObjects/AnimationGeneration/ReactiveObjectAnalyzer*.cs:
    // one "property" (here PropKey) per thing a reactive component changes, holding the rules of every component that changes it,
    // in hierarchy order; the last active rule wins.

    internal enum PropKind
    {
        /// GameObject.activeSelf of Target.
        ObjectActive,
        /// A blend shape (Name) of the SkinnedMeshRenderer Target.
        BlendShape,
        /// The triangles moved by a blend shape (Name) of the SkinnedMeshRenderer Target: Shape Changer "Delete".
        ShapeDelete,
        /// The triangles of the SkinnedMeshRenderer Target selected by Selector: Mesh Cutter.
        MeshCut,
        /// The material slot Index of the Renderer Target.
        MaterialSlot,
    }

    internal sealed class PropKey : IEquatable<PropKey>
    {
        public readonly PropKind Kind;
        public readonly Object Target;
        public readonly string Name;
        public readonly int Index;
        public readonly IMeshSelector? Selector;

        public PropKey(PropKind kind, Object target, string name = "", int index = 0, IMeshSelector? selector = null)
        {
            Kind = kind;
            Target = target;
            Name = name ?? "";
            Index = index;
            Selector = selector;
        }

        public bool Equals(PropKey? other)
        {
            if (other is null) return false;
            return Kind == other.Kind && ReferenceEquals(Target, other.Target) && Name == other.Name && Index == other.Index && Equals(Selector, other.Selector);
        }

        public override bool Equals(object? obj) => obj is PropKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Kind, Target != null ? Target.GetEntityId().GetHashCode() : 0, Name, Index, Selector);
        public override string ToString() => $"{Kind} {(Target != null ? Target.name : "null")} {Name} {Index}";
    }

    /// What a rule does to its property when it is the active one.
    internal sealed class Act
    {
        public bool Active;              // ObjectActive
        public float Value;              // BlendShape
        public Material? Material;       // MaterialSlot
        /// ShapeDelete / MeshCut: the triangles to hide. Null on a ShapeDelete property means "retain" (a Shape Changer that sets
        /// the same blend shape: in Modular Avatar, it cancels an earlier delete of that shape).
        public IMeshSelector? Hide;

        public static Act SetActive(bool active) => new() { Active = active };
        public static Act SetValue(float value) => new() { Value = value };
        public static Act SetMaterial(Material? material) => new() { Material = material };
        public static Act HideSection(IMeshSelector? selector) => new() { Hide = selector };
    }

    /// A menu item parameter (one address in Vixxy), and the menu items that select its values.
    internal sealed class MenuParam
    {
        public string Name = "";
        public readonly List<ModularAvatarMenuItem> Items = new();
        public readonly Dictionary<ModularAvatarMenuItem, float> Values = new();
        public float DefaultValue;
        public bool Saved;
        public bool Synced;

        /// Every value the parameter can take from the menu, sorted: the choices of the Vixxy controls on that address.
        /// 0 is always one of them: a toggle (or a button) that is turned off sets its parameter to 0.
        public List<float> ChoiceValues()
        {
            var values = new SortedSet<float> { 0f, DefaultValue };
            foreach (var value in Values.Values) values.Add(value);
            return new List<float>(values);
        }
    }

    /// The condition contributed by the closest Menu Item: the parameter is within (Lo, Hi).
    internal sealed class MenuCond
    {
        public string ParamName = "";
        public MenuParam? Param;       // null: no menu drives this parameter, so it keeps its default (0)
        public float Lo, Hi;
        public bool InRange(float value) => value > Lo && value < Hi;
    }

    /// The conditions of a reactive component (Modular Avatar BuildConditions): the closest menu item, and the activeSelf of
    /// the component's GameObject and every parent up to the avatar root (except the parents of the affected object).
    internal sealed class CondSet
    {
        public MenuCond? Menu;
        public readonly List<GameObject> Objects = new();
    }

    internal sealed class Rule
    {
        public int Order;                    // hierarchy order of the component
        public ReactiveComponent Component = null!;
        public PropKey Key = null!;
        public Act Act = null!;
        public bool Inverted;
        public CondSet Conds = null!;
    }

    /// A rule after the constant conditions were folded.
    internal enum Folded { Never, Always, Dynamic }

    /// The result for one property: the build-time state (Base: the action of the last always-active rule, or null to keep the authored
    /// state), and the rules after it that can change at runtime.
    internal sealed class KeyPlan
    {
        public PropKey Key = null!;
        public Act? Base;
        public readonly List<Rule> Dynamic = new();
    }

    /// The runtime condition of a component whose rules are dynamic: its GameObject active in the hierarchy (when a parent can change),
    /// and/or a menu condition, then inverted.
    internal sealed class DynamicCond
    {
        public bool DependsOnObjects;
        public MenuCond? Menu;
        public bool Inverted;
    }

    internal enum MAReactiveSeverity { Information, Warning, Error }

    internal sealed class MAReactiveMessage
    {
        public MAReactiveSeverity Severity;
        public string Key = "";
        public string Text = "";
        public Object? Reference;
        public override string ToString() => $"{Severity} {Key}: {Text}";
    }
}
