// Copied from Modular Avatar 1.19.0 (https://github.com/bdunderscore/modular-avatar, Editor/ReactiveObjects/MeshFiltering or Editor),
// MIT License, Copyright (c) 2022 bd_. See LICENSE-ModularAvatar.md in this folder.
// Changes from the original are marked with "HVR:".
#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

using nadena.dev.modular_avatar.core;

namespace HVR.Basis.NDMF.ModularAvatar.MAPort
{
    internal static class MeshFilterUtilities
    {
        internal static IMeshSelector AggregateVertexFilters(IEnumerable<IMeshSelector?> filters)
        {
            var list = filters.ToList();
            var filter = list.LastOrDefault(f => f != null);
            if (filter is VertexFilterByShape filterByShape)
            {
                return new VertexFilterByShape(filterByShape.Shapes, list
                    .OfType<VertexFilterByShape>()
                    .Min(x => x.Threshold));
            }

            return filter ?? throw new InvalidOperationException("Expected at least one vertex filter to aggregate");
        }
    }
}