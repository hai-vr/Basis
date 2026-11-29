// Copied from Modular Avatar 1.19.0 (https://github.com/bdunderscore/modular-avatar, Editor/ReactiveObjects/MeshFiltering or Editor),
// MIT License, Copyright (c) 2022 bd_. See LICENSE-ModularAvatar.md in this folder.
// Changes from the original are marked with "HVR:".
using UnityEngine;

using nadena.dev.modular_avatar.core;

namespace HVR.Basis.NDMF.ModularAvatar.MAPort
{
    internal static class MeshLODHelper
    {
        public static (int, int) GetSubmeshIndexRange(this Mesh mesh, int submeshIndex)
        {
            var submesh = mesh.GetSubMesh(submeshIndex);
            int start = (int) submesh.indexStart;
            int len = (int) submesh.indexCount;

            #if UNITY_6000_2_OR_NEWER
            var lod = mesh.GetLod(submeshIndex, 0);
            start = (int)lod.indexStart + mesh.GetSubMesh(submeshIndex).indexStart;
            len = (int)lod.indexCount;
            #endif

            return (start, len);
        }

        // HVR: the same range for one Mesh LOD level (level 0 gives exactly the range above).
        public static (int, int) GetSubmeshIndexRange(this Mesh mesh, int submeshIndex, int lodLevel)
        {
            if (lodLevel == 0) return GetSubmeshIndexRange(mesh, submeshIndex);
            var lod = mesh.GetLod(submeshIndex, lodLevel);
            return ((int)lod.indexStart + mesh.GetSubMesh(submeshIndex).indexStart, (int)lod.indexCount);
        }
    }
}
