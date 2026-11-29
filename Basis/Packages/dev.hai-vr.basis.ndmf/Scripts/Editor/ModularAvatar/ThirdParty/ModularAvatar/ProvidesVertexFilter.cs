// Copied from Modular Avatar 1.19.0 (https://github.com/bdunderscore/modular-avatar, Editor/ReactiveObjects/MeshFiltering or Editor),
// MIT License, Copyright (c) 2022 bd_. See LICENSE-ModularAvatar.md in this folder.
// Changes from the original are marked with "HVR:".
#nullable enable

using System;
using JetBrains.Annotations;

using nadena.dev.modular_avatar.core;

namespace HVR.Basis.NDMF.ModularAvatar.MAPort
{
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    [MeansImplicitUse(ImplicitUseKindFlags.InstantiatedWithFixedConstructorSignature, ImplicitUseTargetFlags.Itself)]
    internal class ProvidesVertexFilter : Attribute
    {
        private Type target;

        public ProvidesVertexFilter(Type target)
        {
            this.target = target;
        }

        public Type Target
        {
            get => target;
            set
            {
                if (value == null)
                    throw new ArgumentNullException(nameof(value), "Target type cannot be null.");
                target = value;
            }
        }
    }
}
