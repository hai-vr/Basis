// Copied from Modular Avatar 1.19.0 (https://github.com/bdunderscore/modular-avatar, Editor/ReactiveObjects/MeshFiltering or Editor),
// MIT License, Copyright (c) 2022 bd_. See LICENSE-ModularAvatar.md in this folder.
// Changes from the original are marked with "HVR:".
#nullable enable

using nadena.dev.modular_avatar.core.vertex_filters;
using nadena.dev.ndmf.preview;

using nadena.dev.modular_avatar.core;
using UnityEngine;

namespace HVR.Basis.NDMF.ModularAvatar.MAPort
{
    internal interface IMeshSelectorProvider
    {
        IMeshSelector GetSelectorFor(Component behavior, ComputeContext context); // HVR: Component (IMeshSelectorBehavior is internal to Modular Avatar)
    }
}
