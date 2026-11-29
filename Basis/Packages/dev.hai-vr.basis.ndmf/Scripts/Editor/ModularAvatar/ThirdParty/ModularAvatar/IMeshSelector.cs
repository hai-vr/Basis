// Copied from Modular Avatar 1.19.0 (https://github.com/bdunderscore/modular-avatar, Editor/ReactiveObjects/MeshFiltering or Editor),
// MIT License, Copyright (c) 2022 bd_. See LICENSE-ModularAvatar.md in this folder.
// Changes from the original are marked with "HVR:".
#nullable enable

using System;
using nadena.dev.ndmf.preview;
using Unity.Collections;
using Unity.Jobs;

using nadena.dev.modular_avatar.core;

namespace HVR.Basis.NDMF.ModularAvatar.MAPort
{
    internal interface IMeshSelector : IEquatable<IMeshSelector?>
    {
        /// <summary>
        ///     Sets filtered[i] to true for each primitive (tri or quad) in the mesh that is selected by this IMeshSelector.
        ///     Entries corresponding to unmatched prims are left as-is.
        /// </summary>
        /// <param name="renderer"></param>
        /// <param name="mesh"></param>
        /// <param name="submesh"></param>
        /// <param name="selectedPrimitives"></param>
        JobHandle MarkFilteredPrimitives(MeshSelectorJob job, int submesh, NativeSlice<bool> selectedPrimitives);

        void Observe(ComputeContext context)
        {
        }
    }
}
