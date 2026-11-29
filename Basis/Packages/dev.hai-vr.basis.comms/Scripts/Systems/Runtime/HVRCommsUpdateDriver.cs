using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using Basis.Scripts.MeshRegions;
using Basis.Scripts.LayeredControl;
using HVR.Vixxy;
using Unity.Profiling;

namespace HVR.Basis.Comms
{
    /// <summary>
    /// Batches the per-frame work of the comms components into a single update pumped by
    /// BasisEventDriver, replacing one MonoBehaviour.Update() invocation per instance.
    /// Components register on enable and unregister on disable.
    /// </summary>
    [NoAutoStaticsCleanup]
    public static class HVRCommsUpdateDriver
    {
        private static readonly TickList<Action> Measures = new();
        private static readonly TickList<HVRVixxyOrchestrator> Orchestrators = new();
        private static readonly TickList<FaceTrackingActivityRelay> ActivityRelays = new();
        private static readonly TickList<HVRVariableNetworking> VariableNetworkers = new();
        private static readonly TickList<EyeTrackingBoneActuation> EyeActuations = new();

        private static readonly ProfilerMarker MeasureMarker = new ProfilerMarker("HVRComms.Measure");
        private static readonly ProfilerMarker VixxyMarker = new ProfilerMarker("HVRComms.VixxyOrchestrator");
        private static readonly ProfilerMarker LayeredControlMarker = new ProfilerMarker("HVRComms.BasisLayeredControl");
        private static readonly ProfilerMarker ComponentConditionMarker = new ProfilerMarker("HVRComms.ComponentCondition");
        private static readonly ProfilerMarker MeshRegionsMarker = new ProfilerMarker("HVRComms.MeshRegions");
        private static readonly ProfilerMarker ActivityMarker = new ProfilerMarker("HVRComms.FaceTrackingActivity");
        private static readonly ProfilerMarker VariableNetworkingMarker = new ProfilerMarker("HVRComms.VariableNetworking");
        private static readonly ProfilerMarker EyeActuationMarker = new ProfilerMarker("HVRComms.EyeTrackingBoneActuation");

        /// HVRMeasure registers its own private tick, so that the method does not need to be visible here.
        internal static void RegisterMeasure(Action tick) => Measures.Add(tick);
        internal static void UnregisterMeasure(Action tick) => Measures.Remove(tick);

        internal static void Register(HVRVixxyOrchestrator instance) => Orchestrators.Add(instance);
        internal static void Unregister(HVRVixxyOrchestrator instance) => Orchestrators.Remove(instance);

        internal static void Register(EyeTrackingBoneActuation instance) => EyeActuations.Add(instance);
        internal static void Unregister(EyeTrackingBoneActuation instance) => EyeActuations.Remove(instance);

        internal static void Register(FaceTrackingActivityRelay instance) => ActivityRelays.Add(instance);
        internal static void Unregister(FaceTrackingActivityRelay instance) => ActivityRelays.Remove(instance);

        internal static void Register(HVRVariableNetworking instance) => VariableNetworkers.Add(instance);
        internal static void Unregister(HVRVariableNetworking instance) => VariableNetworkers.Remove(instance);

        /// <summary>
        /// Runs the full batch in its original order. Equivalent to
        /// <see cref="SimulateActuators"/> followed by <see cref="SimulateVariableNetworking"/>.
        /// The pieces are also exposed individually so the caller can slot each one in front of a
        /// different JobHandle.Complete() barrier, hiding the main-thread cost behind in-flight jobs.
        /// </summary>
        public static void SimulateAll()
        {
            SimulateActuators();
            SimulateVariableNetworking();
        }

        /// <summary>
        /// Measures, eye actuation, Vixxy orchestration and face-tracking activity, in that order.
        /// Vixxy actuates blendshapes/materials here, so this must run before BasisBlendShapeDriver
        /// and before the avatar renders.
        /// </summary>
        public static void SimulateActuators()
        {
            SimulateMeasures();
            SimulateEyeActuations();
            SimulateOrchestrators();
            SimulateLayeredControls();
            SimulateComponentConditions();
            SimulateMeshRegions();
            SimulateActivityRelays();
            HVRVixxyPersistentStore.Tick();
        }

        /// Runs first, so that the measured values drive the controls within the same frame.
        public static void SimulateMeasures()
        {
            using (MeasureMarker.Auto())
            {
                var items = Measures.Snapshot(out var count);
                for (var i = 0; i < count; i++)
                {
                    try { items[i](); }
                    catch (Exception ex)
                    {
                        if (Measures.IsFirstFailure(items[i])) BasisDebug.LogError($"HVRMeasure update failed: {ex}", BasisDebug.LogTag.Avatar);
                    }
                }
            }
        }

        public static void SimulateEyeActuations()
        {
            using (EyeActuationMarker.Auto())
            {
                var items = EyeActuations.Snapshot(out var count);
                for (var i = 0; i < count; i++)
                {
                    try { items[i].SimulateTick(); }
                    catch (Exception ex)
                    {
                        if (EyeActuations.IsFirstFailure(items[i])) BasisDebug.LogError($"EyeTrackingBoneActuation update failed: {ex}", BasisDebug.LogTag.Avatar);
                    }
                }
            }
        }

        public static void SimulateOrchestrators()
        {
            using (VixxyMarker.Auto())
            {
                var items = Orchestrators.Snapshot(out var count);
                for (var i = 0; i < count; i++)
                {
                    try { items[i].SimulateTick(); }
                    catch (Exception ex)
                    {
                        if (Orchestrators.IsFirstFailure(items[i])) BasisDebug.LogError($"HVRVixxyOrchestrator update failed: {ex}", BasisDebug.LogTag.Avatar);
                    }
                }
            }
        }

        /// Applies the BasisLayeredControl layers that changed (including the ones the orchestrators just set).
        /// Must run after SimulateOrchestrators.
        public static void SimulateLayeredControls()
        {
            using (LayeredControlMarker.Auto())
            {
                BasisLayeredControl.SimulateAll();
            }
        }

        /// Checks the component conditions against what BasisLayeredControl just applied. When a condition changes the value of a
        /// control, that control is actuated and BasisLayeredControl applies again, so that conditions which depend on each other settle
        /// within the frame. The number of passes is random (5 to 9) so that nothing relies on a specific number of passes.
        /// Must run after SimulateLayeredControls.
        public static void SimulateComponentConditions()
        {
            using (ComponentConditionMarker.Auto())
            {
                var items = Orchestrators.Snapshot(out var count);
                var passesLeft = -1;
                while (true)
                {
                    var anyActuated = false;
                    for (var i = 0; i < count; i++)
                    {
                        try { anyActuated |= items[i].EvaluateComponentConditions(); }
                        catch (Exception ex)
                        {
                            if (items[i].componentConditionFailureLogged) continue;
                            items[i].componentConditionFailureLogged = true;
                            BasisDebug.LogError($"HVRVixxyOrchestrator component condition failed: {ex}", BasisDebug.LogTag.Avatar);
                        }
                    }
                    if (!anyActuated) return;

                    BasisLayeredControl.SimulateAll();
                    if (passesLeft < 0) passesLeft = UnityEngine.Random.Range(5, 10);
                    passesLeft--;
                    if (passesLeft <= 0) return;
                }
            }
        }

        /// Applies the hidden and shown mesh regions to the meshes (com.basis.meshregions: a compute shader rewrites the index buffer, only for the
        /// components whose regions changed). Must run after SimulateLayeredControls, which writes the visibility of the regions.
        public static void SimulateMeshRegions()
        {
            using (MeshRegionsMarker.Auto())
            {
                BasisMeshRegionSystem.SimulateAll();
            }
        }

        public static void SimulateActivityRelays()
        {
            using (ActivityMarker.Auto())
            {
                var items = ActivityRelays.Snapshot(out var count);
                for (var i = 0; i < count; i++)
                {
                    try { items[i].SimulateTick(); }
                    catch (Exception ex)
                    {
                        if (ActivityRelays.IsFirstFailure(items[i])) BasisDebug.LogError($"FaceTrackingActivityRelay update failed: {ex}", BasisDebug.LogTag.Avatar);
                    }
                }
            }
        }

        /// <summary>
        /// Advances the remote variable interpolation tapes and runs wearer variable sends.
        /// Produces no avatar-visible write this frame (it only Submits values that dirty Vixxy for
        /// the next tick), so it can be pumped in front of any later barrier in the frame.
        /// </summary>
        public static void SimulateVariableNetworking()
        {
            using (VariableNetworkingMarker.Auto())
            {
                var deltaTime = UnityEngine.Time.deltaTime;
                var items = VariableNetworkers.Snapshot(out var count);
                for (var i = 0; i < count; i++)
                {
                    try { items[i].SimulateTick(deltaTime); }
                    catch (Exception ex)
                    {
                        if (VariableNetworkers.IsFirstFailure(items[i])) BasisDebug.LogError($"HVRVariableNetworking update failed: {ex}", BasisDebug.LogTag.Avatar);
                    }
                }
            }
        }

        /// <summary>
        /// Registration list with a cached T[] view so tick loops avoid List get_Item/get_Count
        /// per element and stay safe against register/unregister during a tick. Alloc-free at steady state.
        /// </summary>
        private sealed class TickList<T>
        {
            private readonly List<T> _items = new();
            private T[] _array = Array.Empty<T>();
            private int _count;
            private bool _dirty;
            private HashSet<T> _failed;

            /// True once per registered item, so that an item which throws every frame is only logged once.
            public bool IsFirstFailure(T item) => (_failed ??= new HashSet<T>()).Add(item);

            public void Add(T item)
            {
                _items.Add(item);
                _dirty = true;
            }

            public void Remove(T item)
            {
                if (!_items.Remove(item)) return;
                _dirty = true;
                _failed?.Remove(item);
            }

            public T[] Snapshot(out int count)
            {
                if (_dirty)
                {
                    int needed = _items.Count;
                    if (_array.Length < needed) _array = new T[Math.Max(needed, _array.Length * 2)];
                    _items.CopyTo(_array);
                    for (int i = needed; i < _count; i++) _array[i] = default;
                    _count = needed;
                    _dirty = false;
                }
                count = _count;
                return _array;
            }
        }
    }
}
