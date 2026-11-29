using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using nadena.dev.ndmf.preview;
using UnityEngine;

namespace HVR.Basis.NDMF.ModularAvatar.Tests
{
    /// Calls Modular Avatar's own (internal) mesh code by reflection, to check our port against it.
    internal static class MAInternals
    {
        private const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static Assembly Editor => AppDomain.CurrentDomain.GetAssemblies().First(a => a.GetName().Name == "nadena.dev.modular-avatar.core.editor");
        private static Type T(string name) => Editor.GetType("nadena.dev.modular_avatar.core.editor." + name, true);

        /// Modular Avatar's selector for a vertex filter component.
        public static object SelectorFor(Component filterComponent)
        {
            var method = T("VertexFilterRegistry").GetMethod("TryGetVertexFilter", Any);
            var args = new object[] { filterComponent, ComputeContext.NullContext, null };
            method.Invoke(null, args);
            return args[2] ?? throw new InvalidOperationException("no selector");
        }

        /// Modular Avatar's selector for a Shape Changer delete.
        public static object ShapeSelector(string shape, float threshold)
        {
            var type = T("VertexFilterByShape");
            var ctor = type.GetConstructors(Any).First(c =>
            {
                var p = c.GetParameters();
                return p.Length >= 2 && p[0].ParameterType == typeof(string) && p[1].ParameterType == typeof(float);
            });
            var parameters = ctor.GetParameters();
            var args = new object[parameters.Length];
            args[0] = shape;
            args[1] = threshold;
            for (var i = 2; i < args.Length; i++) args[i] = parameters[i].DefaultValue;
            return ctor.Invoke(args);
        }

        private static IList SelectorList(object selector)
        {
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(T("IMeshSelector")));
            list.Add(selector);
            return list;
        }

        /// The mesh with the selected primitives removed from the index buffers, vertices kept (same vertex indices).
        public static Mesh FilterPrimitivesOnly(Renderer renderer, Mesh mesh, object selector) =>
            (Mesh)T("RemoveVerticesFromMesh").GetMethod("FilterPrimitivesOnly", Any).Invoke(null, new object[] { renderer, mesh, SelectorList(selector) });

        /// The mesh with the selected primitives and their unused vertices removed (static removal).
        public static Mesh RemoveVertices(Renderer renderer, Mesh mesh, object selector) =>
            (Mesh)T("RemoveVerticesFromMesh").GetMethod("RemoveVertices", Any).Invoke(null, new object[] { renderer, mesh, SelectorList(selector) });

        /// The triangles of a mesh (LOD 0) as sorted vertex index triples.
        public static HashSet<(int, int, int)> Triangles(Mesh mesh)
        {
            var result = new HashSet<(int, int, int)>();
            for (var sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var t = mesh.GetTriangles(sm, true);
                for (var i = 0; i < t.Length; i += 3) result.Add(Sorted(t[i], t[i + 1], t[i + 2]));
            }
            return result;
        }

        public static (int, int, int) Sorted(int a, int b, int c)
        {
            var arr = new[] { a, b, c };
            Array.Sort(arr);
            return (arr[0], arr[1], arr[2]);
        }
    }
}
