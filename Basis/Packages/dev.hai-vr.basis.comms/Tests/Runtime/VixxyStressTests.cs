using System;
using System.Collections.Generic;
using System.Diagnostics;
using Basis.Scripts.LayeredControl;
using HVR.Vixxy;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Tests
{
    /// Not a correctness test: measures what a frame of Vixxy actuation costs (orchestrator tick + LayeredControl) and prints it
    /// (look for "[vstress]" in the log). Run with the filter HVR.Basis.Comms.Tests.VixxyStressTests.
    [Category("Stress")]
    public class VixxyStressTests
    {
        private const int Warmup = 20;
        private const int Batches = 9;
        private const int BatchFrames = 60;
        private const int Frames = Batches * BatchFrames;

        private readonly List<Object> _toDestroy = new();
        private GameObject _root;
        private GameObject _targets;

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("Root");
            _toDestroy.Add(_root);
            _targets = new GameObject("Targets");
            _targets.transform.SetParent(_root.transform);
            var orchestrator = VixxySetup.EnsureInitialized(_root.transform, false);
            orchestrator.VariableStore = AcquisitionService.SceneInstance.VariableStore;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _toDestroy) if (o != null) Object.DestroyImmediate(o);
            _toDestroy.Clear();
            foreach (var orchestrator in Object.FindObjectsByType<HVRVixxyOrchestrator>(FindObjectsInactive.Include)) Object.DestroyImmediate(orchestrator.gameObject);
            foreach (var layered in Object.FindObjectsByType<BasisLayeredControl>(FindObjectsInactive.Include)) Object.DestroyImmediate(layered);
        }

        private List<HVRVixxyControl> Build(int controls, int targetsPerControl)
        {
            var result = new List<HVRVixxyControl>();
            for (var c = 0; c < controls; c++)
            {
                var targets = new GameObject[targetsPerControl];
                for (var i = 0; i < targetsPerControl; i++)
                {
                    targets[i] = new GameObject($"T{c}_{i}");
                    targets[i].transform.SetParent(_targets.transform);
                }

                var go = new GameObject("C" + c);
                go.SetActive(false);
                go.transform.SetParent(_root.transform);
                var control = go.AddComponent<HVRVixxyControl>();
                control.networked = false;
                control.subjects = new[]
                {
                    new HVRVixxySubject
                    {
                        selection = HVRVixxySelection.Normal,
                        targets = targets,
                        childrenOf = Array.Empty<GameObject>(),
                        exceptions = Array.Empty<GameObject>(),
                        properties = new List<HVRVixxyPropertyBase>
                        {
                            new HVRVixxyPropertyVector3
                            {
                                fullClassName = typeof(Transform).FullName,
                                variant = HVRVixxyPropertyVariant.Standard,
                                propertyName = "localScale",
                                choices = new[] { Vector3.one, Vector3.one * 2f }
                            }
                        }
                    }
                };
                result.Add(control);
            }
            foreach (var control in result) control.gameObject.SetActive(true);
            result[0].orchestrator.SimulateTick();
            BasisLayeredControl.SimulateAll();
            return result;
        }

        // Bytes allocated per phase (profiler counter), summed over the measured frames.
        private static long _submitBytes, _tickBytes, _layeredBytes, _tickTicks, _layeredTicks;
        private static ProfilerRecorder _counter;

        private static long Step(List<HVRVixxyControl> controls, HVRVixxyOrchestrator orchestrator, float value, Stopwatch watch, bool countPhases = false)
        {
            long c0 = 0, c1 = 0, c2 = 0, c3 = 0, t1 = 0, t2 = 0;
            watch.Restart();
            if (countPhases) c0 = _counter.CurrentValue;
            foreach (var control in controls) AcquisitionService.SceneInstance.Submit(control.AddressId, value);
            if (countPhases) c1 = _counter.CurrentValue;
            if (countPhases) t1 = watch.ElapsedTicks;
            orchestrator.SimulateTick();
            if (countPhases) { c2 = _counter.CurrentValue; t2 = watch.ElapsedTicks; }
            BasisLayeredControl.SimulateAll();
            if (countPhases) c3 = _counter.CurrentValue;
            watch.Stop();
            if (countPhases)
            {
                _submitBytes += c1 - c0;
                _tickBytes += c2 - c1;
                _layeredBytes += c3 - c2;
                _tickTicks += t2 - t1;
                _layeredTicks += watch.ElapsedTicks - t2;
            }
            return watch.ElapsedTicks;
        }

        private static bool Measure(string name, List<HVRVixxyControl> controls, Func<int, float> valueAt)
        {
            var orchestrator = controls[0].orchestrator;
            var watch = new Stopwatch();
            var allocated = 0L;
            var batchMs = new List<double>();

            // The test runs inside one frame, so the profiler's per-frame GC counter adds up everything allocated since the frame began.
            using var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _counter = recorder;
            _submitBytes = _tickBytes = _layeredBytes = _tickTicks = _layeredTicks = 0;
            long Counter() => recorder.Valid ? recorder.CurrentValue : -1;
            var probeBefore = Counter();
            var probe = new byte[100_000];
            GC.KeepAlive(probe);
            var probeSeen = Counter() - probeBefore;

            var frame = 0;
            for (; frame < Warmup; frame++) Step(controls, orchestrator, valueAt(frame), watch);

            var counterStart = Counter();
            for (var batch = 0; batch < Batches; batch++)
            {
                var ticks = 0L;
                for (var i = 0; i < BatchFrames; i++, frame++)
                {
                    var memoryBefore = GC.GetTotalMemory(false);
                    ticks += Step(controls, orchestrator, valueAt(frame), watch, true);
                    allocated += Math.Max(0, GC.GetTotalMemory(false) - memoryBefore);
                }
                batchMs.Add(ticks * 1000.0 / Stopwatch.Frequency / BatchFrames);
            }
            var counted = Counter() - counterStart;
            batchMs.Sort();
            var layers = 0;
            foreach (var control in controls) layers += control.subjects[0].targets.Length;
            Debug.Log($"[vstress] {name}: {controls.Count} controls, {layers} layers: median {batchMs[Batches / 2]:F3} ms/frame (min {batchMs[0]:F3}), {counted / Frames} bytes/frame (profiler counter; probe of 100000 B read as {probeSeen}), {allocated / Frames} bytes/frame (GetTotalMemory); per frame: submit {_submitBytes / Frames} B, orchestrator tick (Vixxy) {_tickBytes / Frames} B, LayeredControl {_layeredBytes / Frames} B; time: tick {_tickTicks * 1000.0 / Stopwatch.Frequency / Frames:F3} ms, LayeredControl {_layeredTicks * 1000.0 / Stopwatch.Frequency / Frames:F3} ms");
            return true;
        }

        [Test]
        public void Blend_20Controls_25Targets_AllChanging() =>
            Measure("blend, all changing", Build(20, 25), f => (f % 100) / 100f);

        [Test]
        public void ToggleToDefaultAndBack_20Controls_25Targets() =>
            Measure("toggle default<->active each frame", Build(20, 25), f => f % 2);

        [Test]
        public void SameState_20Controls_25Targets() =>
            Measure("beyond range (same state), value changes each frame", Build(20, 25), f => 1f + f);

        [Test]
        public void FanOut_1Control_1000Targets_Blend() =>
            Measure("fan-out, blend", Build(1, 1000), f => (f % 100) / 100f);

        [Test]
        public void FanOut_1Control_1000Targets_Toggle() =>
            Measure("fan-out, toggle", Build(1, 1000), f => f % 2);

        /// The floor: what writing the same property directly costs (500 localScale writes), without Vixxy or LayeredControl.
        [Test]
        public void Floor_500DirectLocalScaleWrites()
        {
            var transforms = new List<Transform>();
            for (var i = 0; i < 500; i++)
            {
                var go = new GameObject("F" + i);
                go.transform.SetParent(_targets.transform);
                transforms.Add(go.transform);
            }
            var watch = new Stopwatch();
            var batchMs = new List<double>();
            for (var warm = 0; warm < Warmup; warm++) foreach (var t in transforms) t.localScale = Vector3.one * (1 + warm % 2);
            for (var batch = 0; batch < Batches; batch++)
            {
                watch.Restart();
                for (var i = 0; i < BatchFrames; i++)
                {
                    var v = Vector3.one * (1 + (i % 100) / 100f);
                    foreach (var t in transforms) t.localScale = v;
                }
                watch.Stop();
                batchMs.Add(watch.ElapsedTicks * 1000.0 / Stopwatch.Frequency / BatchFrames);
            }
            batchMs.Sort();
            Debug.Log($"[vstress] floor, direct localScale writes: 0 controls, 500 layers: median {batchMs[Batches / 2]:F3} ms/frame (min {batchMs[0]:F3}), 0 bytes/frame");
        }
    }
}
