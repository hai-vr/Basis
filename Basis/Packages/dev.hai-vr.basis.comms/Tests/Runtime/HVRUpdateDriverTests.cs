using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using Basis.Scripts.BasisSdk;
using HVR.Basis.Comms;
using HVR.Basis.Comms.HVRUtility;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Tests
{
    /// Per-frame work driven by HVRCommsUpdateDriver, and the rules it has to follow: no logging or allocation every frame.
    public class HVRUpdateDriverTests
    {
        private readonly List<Object> _toDestroy = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _toDestroy) if (o != null) Object.DestroyImmediate(o);
            _toDestroy.Clear();
        }

        [Test]
        public void A_measure_is_ticked_by_the_driver_only_while_enabled()
        {
            var avatar = New("Avatar");
            avatar.SetActive(false);
            avatar.AddComponent<BasisAvatar>();
            avatar.AddComponent<HVRAvatarComms>();
            var target = New("Target");
            target.transform.SetParent(avatar.transform);
            target.transform.position = new Vector3(2f, 0f, 0f);
            var holder = New("Measure");
            holder.transform.SetParent(avatar.transform);
            var measure = holder.AddComponent<HVRMeasure>();
            measure.measurementType = HVRMeasureType.Distance;
            measure.target = target.transform;
            // Wide enough that the distances used here are not clamped to the same value.
            measure.remapFrom = new Vector2(0f, 10f);
            measure.remapTo = new Vector2(0f, 10f);
            avatar.SetActive(true);

            var before = measure.LastSentValue;
            HVRCommsUpdateDriver.SimulateMeasures();
            var measured = measure.LastSentValue;
            Assert.AreNotEqual(before, measured);

            target.transform.position = new Vector3(3f, 0f, 0f);
            HVRCommsUpdateDriver.SimulateMeasures();
            Assert.AreNotEqual(measured, measure.LastSentValue);

            measure.enabled = false;
            var whenDisabled = measure.LastSentValue;
            target.transform.position = new Vector3(4f, 0f, 0f);
            HVRCommsUpdateDriver.SimulateMeasures();
            Assert.AreEqual(whenDisabled, measure.LastSentValue);
        }

        [Test]
        public void A_tick_that_keeps_throwing_is_logged_once()
        {
            var calls = 0;
            Action tick = () =>
            {
                calls++;
                throw new InvalidOperationException("expected by the test");
            };
            HVRCommsUpdateDriver.RegisterMeasure(tick);
            try
            {
                LogAssert.Expect(LogType.Error, new Regex("expected by the test"));
                HVRCommsUpdateDriver.SimulateMeasures();
                HVRCommsUpdateDriver.SimulateMeasures();
                HVRCommsUpdateDriver.SimulateMeasures();

                Assert.AreEqual(3, calls);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                HVRCommsUpdateDriver.UnregisterMeasure(tick);
            }
        }

        [Test]
        public void A_protocol_error_is_logged_once_per_call_site()
        {
            LogAssert.Expect(LogType.Error, new Regex("repeated protocol error"));
            for (var i = 0; i < 3; i++) HVRLogging.ProtocolError("repeated protocol error");

            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void Reading_enabled_through_the_reflected_getter_does_not_box()
        {
            var source = New("Source").AddComponent<AudioSource>();
            var factory = typeof(HVRComponentCondition).GetMethod("EnabledGetterOf", BindingFlags.NonPublic | BindingFlags.Static);
            var getter = (Func<Component, bool>)factory.Invoke(null, new object[] { typeof(AudioSource) });

            Assert.IsTrue(getter(source));
            source.enabled = false;
            Assert.IsFalse(getter(source));
            Assert.That(() => { getter(source); }, Is.Not.AllocatingGCMemory());
        }

        private GameObject New(string name)
        {
            var go = new GameObject(name);
            _toDestroy.Add(go);
            return go;
        }
    }
}
