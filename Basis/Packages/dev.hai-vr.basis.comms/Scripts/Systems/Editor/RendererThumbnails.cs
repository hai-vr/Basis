using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Editor
{
    /// Draws a small picture of a renderer (its mesh, with its own materials), for the grid of the HVR Editor window.
    /// The picture is drawn at bind pose, from the front and slightly above. Renderers that have no mesh (particles, trails, lines)
    /// get the icon of their component instead.
    internal class RendererThumbnails : IDisposable
    {
        private const int Size = 128;
        private PreviewRenderUtility _preview;
        private bool _failed;

        /// The component icon, available at once.
        internal static Texture IconOf(Renderer renderer)
        {
            return EditorGUIUtility.ObjectContent(renderer, renderer.GetType()).image;
        }

        /// Draws the renderer. Returns null if it can't be drawn (no mesh, no graphics device, an error): use IconOf then.
        /// The caller owns the returned texture.
        internal Texture2D Render(Renderer renderer)
        {
            if (_failed || renderer == null) return null;
            var mesh = MeshOf(renderer);
            if (mesh == null) return null;

            try
            {
                _preview ??= new PreviewRenderUtility();
                var materials = renderer.sharedMaterials;

                var bounds = mesh.bounds;
                var radius = Mathf.Max(bounds.extents.magnitude, 0.0001f);
                var camera = _preview.camera;
                camera.fieldOfView = 30f;
                var rotation = Quaternion.Euler(12f, -28f, 0f);
                var distance = radius / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
                camera.transform.rotation = rotation;
                camera.transform.position = bounds.center - rotation * Vector3.forward * distance;
                camera.nearClipPlane = Mathf.Max(distance - radius * 1.2f, 0.001f);
                camera.farClipPlane = distance + radius * 1.2f;
                camera.clearFlags = CameraClearFlags.Color;
                camera.backgroundColor = new Color(0.2f, 0.2f, 0.2f, 1f);
                _preview.lights[0].intensity = 1.1f;
                _preview.lights[0].transform.rotation = Quaternion.Euler(40f, 40f, 0f);
                _preview.lights[1].intensity = 0.6f;
                _preview.ambientColor = new Color(0.35f, 0.35f, 0.35f, 1f);

                _preview.BeginStaticPreview(new Rect(0, 0, Size, Size));
                for (var submesh = 0; submesh < mesh.subMeshCount; submesh++)
                {
                    var material = materials.Length == 0 ? null : materials[Mathf.Min(submesh, materials.Length - 1)];
                    if (material == null) continue;
                    _preview.DrawMesh(mesh, Matrix4x4.identity, material, submesh);
                }
                _preview.Render(true);
                return _preview.EndStaticPreview();
            }
            catch (Exception e)
            {
                // No graphics device (batch mode), or a shader that cannot be drawn here: the icon is used instead, and we stop trying.
                Debug.LogWarning($"HVR Editor: could not draw renderer pictures ({e.GetType().Name}: {e.Message}).");
                _failed = true;
                return null;
            }
        }

        private static Mesh MeshOf(Renderer renderer)
        {
            switch (renderer)
            {
                case SkinnedMeshRenderer smr: return smr.sharedMesh;
                case MeshRenderer mr: return mr.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
                default: return null;
            }
        }

        public void Dispose()
        {
            _preview?.Cleanup();
            _preview = null;
        }
    }
}
