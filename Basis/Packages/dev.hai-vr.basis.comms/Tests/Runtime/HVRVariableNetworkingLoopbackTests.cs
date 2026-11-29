using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using Basis.Network.Core;
using HVR.Basis.Comms;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace HVR.Basis.Comms.Tests
{
    /// A wearer and its remotes, connected by a transmitter which hands every packet over at once: the real sending, packet
    /// serialization, receiving and interpolation code, without a server.
    public class HVRVariableNetworkingLoopbackTests
    {
        private readonly List<GameObject> _holders = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var holder in _holders) Object.DestroyImmediate(holder);
            _holders.Clear();
        }

        [TestCase("Small", 24, false, 1)]
        [TestCase("SmallOtherSeed", 40, false, 2)]
        [TestCase("Ushort", 300, true, 3)]
        public void Remotes_end_up_with_the_values_of_the_wearer(string name, int variableCount, bool resyncFirst, int seed)
        {
            var session = new Session(this, name, variableCount);
            var early = session.AddRemote();
            // Beyond 255 variables, the remotes learn that addresses are two bytes long when they are resynchronized.
            if (resyncFirst) session.Wearer.OnResyncEveryoneRequested();

            var random = new System.Random(seed);
            Remote late = null;
            for (var tick = 0; tick < 400; tick++)
            {
                if (tick == 200)
                {
                    late = session.AddRemote();
                    session.Wearer.OnResyncEveryoneRequested();
                }
                session.ChangeSomeValues(random);
                session.Tick(0.1f);
            }
            for (var tick = 0; tick < 100; tick++) session.Tick(1f);

            session.AssertConverged(early);
            session.AssertConverged(late);
            Assert.Greater(session.CountOfType(AvatarMessageProcessing.NewNet_WearerUpgradesFloatToHighFrequency), 0);
            Assert.Greater(session.CountOfType(AvatarMessageProcessing.NewNet_WearerSubmitsUpdatedHighFrequencyVariables), 0);
            Assert.Greater(session.CountOfType(AvatarMessageProcessing.NewNet_WearerSubmitsUpdatedVariables_Mixed), 0);
            TestContext.WriteLine($"TRANSCRIPT {name} packets={session.PacketCount} sha256={session.Digest()}");
        }

        [UnityTest]
        public IEnumerator Idle_variables_are_downgraded_and_stay_correct()
        {
            var session = new Session(this, "Downgrade", 12);
            var remote = session.AddRemote();
            var random = new System.Random(4);
            // A variable is upgraded after 120 changes.
            for (var tick = 0; tick < 300; tick++)
            {
                session.ChangeSomeValues(random);
                session.Tick(0.1f);
            }
            Assert.Greater(session.CountOfType(AvatarMessageProcessing.NewNet_WearerUpgradesFloatToHighFrequency), 0);

            var previousScale = Time.timeScale;
            var previousMaximum = Time.maximumDeltaTime;
            // Frames pass while waiting, and the test scene has no BasisScene, which other systems report as an error. Only the
            // errors of the comms code fail this test.
            var commsErrors = new List<string>();
            void Collect(string message, string stackTrace, LogType type)
            {
                if ((type == LogType.Error || type == LogType.Exception) && (message + stackTrace).Contains("HVR")) commsErrors.Add(message);
            }
            var previousIgnore = LogAssert.ignoreFailingMessages;
            try
            {
                LogAssert.ignoreFailingMessages = true;
                Application.logMessageReceived += Collect;
                Time.maximumDeltaTime = 10f;
                Time.timeScale = 100f;
                var giveUpAt = Time.realtimeSinceStartup + 60f;
                var downgradedAt = -1d;
                // A few more seconds of game time after the first downgrade packet, so that it is committed.
                while (downgradedAt < 0d || Time.timeAsDouble - downgradedAt < 15d)
                {
                    Assert.Less(Time.realtimeSinceStartup, giveUpAt, "No downgrade happened");
                    session.Tick(Time.deltaTime);
                    if (downgradedAt < 0d && session.CountOfType(AvatarMessageProcessing.NewNet_WearerDowngradesFloatToLowFrequency) > 0) downgradedAt = Time.timeAsDouble;
                    yield return null;
                }
            }
            finally
            {
                Application.logMessageReceived -= Collect;
                LogAssert.ignoreFailingMessages = previousIgnore;
                Time.timeScale = previousScale;
                Time.maximumDeltaTime = previousMaximum;
            }

            Assert.IsEmpty(commsErrors);
            for (var tick = 0; tick < 50; tick++) session.Tick(1f);
            session.AssertConverged(remote);

            // The downgraded variables travel through the reliable channel again.
            for (var tick = 0; tick < 5; tick++)
            {
                session.ChangeSomeValues(random);
                session.Tick(0.1f);
            }
            for (var tick = 0; tick < 50; tick++) session.Tick(1f);
            session.AssertConverged(remote);
        }

        private GameObject NewHolder(string name)
        {
            var holder = new GameObject(name);
            holder.SetActive(false);
            _holders.Add(holder);
            return holder;
        }

        private static HVRVariableNetworking NewNetworking(GameObject holder, HVRVariableStore store)
        {
            var comms = holder.AddComponent<HVRAvatarComms>();
            typeof(HVRAvatarComms).GetProperty(nameof(HVRAvatarComms.VariableStore)).SetValue(comms, store);
            var networking = holder.AddComponent<HVRVariableNetworking>();
            networking.comms = comms;
            return networking;
        }

        private class Remote
        {
            public HVRVariableNetworking.HVRVariableBehaviour_Remote Behaviour;
            public readonly Dictionary<int, float> Values = new();
        }

        private class Session : IHVRTransmitter
        {
            public readonly HVRVariableNetworking.HVRVariableBehaviour_Wearer Wearer;
            private readonly HVRVariableNetworkingLoopbackTests _test;
            private readonly HVRVariableStore _wearerStore = AcquisitionService.SceneInstance.VariableStore;
            private readonly List<Remote> _remotes = new();
            private readonly List<byte[]> _packets = new();
            private readonly int[] _addresses;
            private readonly float[] _values;

            public Session(HVRVariableNetworkingLoopbackTests test, string name, int variableCount)
            {
                _test = test;
                var networking = NewNetworking(test.NewHolder("Wearer"), _wearerStore);
                networking.isWearer = true;
                networking.transmitter = this;
                Wearer = new HVRVariableNetworking.HVRVariableBehaviour_Wearer(networking);

                _addresses = new int[variableCount];
                _values = new float[variableCount];
                for (var i = 0; i < variableCount; i++)
                {
                    _addresses[i] = HVRAddress.AddressToId($"Loopback{name}{i}");
                    _wearerStore.SubmitOrDefineDefaultValue(_addresses[i], 0f);
                    Wearer.RequireVariable(new HVRVariable
                    {
                        addressId = _addresses[i],
                        initialValue = 0f,
                        variableTypeCode = HVRVariableTypeCode.Float,
                        needsInterpolation = i % 3 != 0,
                        min = i % 4 == 0 ? -1f : 0f,
                        max = 1f
                    });
                }
            }

            public Remote AddRemote()
            {
                var remote = new Remote();
                var store = new HVRVariableStore();
                store.RegisterAddresses(_addresses, (addressId, value) => remote.Values[addressId] = value);
                remote.Behaviour = new HVRVariableNetworking.HVRVariableBehaviour_Remote(NewNetworking(_test.NewHolder("Remote"), store));
                _remotes.Add(remote);
                return remote;
            }

            /// The first variables change all the time, so that they are upgraded to high frequency. The others change now and then,
            /// often to 0 or 1, which are sent in their own packets.
            public void ChangeSomeValues(System.Random random)
            {
                for (var i = 0; i < _addresses.Length; i++)
                {
                    var always = i < 5;
                    if (!always && random.Next(40) != 0) continue;

                    var roll = always ? 2 : random.Next(4);
                    var value = roll == 0 ? 0f : roll == 1 ? 1f : (float)random.NextDouble();
                    _values[i] = value;
                    _wearerStore.Submit(_addresses[i], value);
                }
            }

            public void Tick(float deltaTime)
            {
                Wearer.Update(deltaTime);
                foreach (var remote in _remotes) remote.Behaviour.Update(deltaTime);
            }

            public void AssertConverged(Remote remote)
            {
                for (var i = 0; i < _addresses.Length; i++)
                {
                    Assert.IsTrue(remote.Values.TryGetValue(_addresses[i], out var value), $"Variable {i} never arrived");
                    // One step of the byte encoding, over a range of at most 2.
                    Assert.AreEqual(_values[i], value, 2f / 254f + 0.0001f, $"Variable {i}");
                }
            }

            public int PacketCount => _packets.Count;

            public int CountOfType(byte packetType)
            {
                var count = 0;
                foreach (var packet in _packets)
                {
                    if (packet[0] == packetType) count++;
                }
                return count;
            }

            public string Digest()
            {
                using var sha = SHA256.Create();
                foreach (var packet in _packets)
                {
                    var length = BitConverter.GetBytes(packet.Length);
                    sha.TransformBlock(length, 0, length.Length, null, 0);
                    sha.TransformBlock(packet, 0, packet.Length, null, 0);
                }
                sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }

            public void NetworkMessageSend(byte[] buffer = null, DeliveryMethod deliveryMethod = DeliveryMethod.Unreliable, ushort[] recipients = null) => Deliver(buffer);
            public void ServerReductionSystemMessageSend(byte[] buffer = null) => Deliver(buffer);

            private void Deliver(byte[] buffer)
            {
                var copy = (byte[])buffer.Clone();
                _packets.Add(copy);
                foreach (var remote in _remotes) remote.Behaviour.OnPacketReceived(0, new ArraySegment<byte>(copy));
            }
        }
    }
}
