using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace HVR.Basis.Comms.Tests
{
    public class HVRVariableNetworkingRemoteTests
    {
        private GameObject _holder;
        private HVRVariableNetworking.HVRVariableBehaviour_Remote _sut;
        private readonly Dictionary<int, float> _values = new();
        private int _a;
        private int _b;

        [SetUp]
        public void SetUp()
        {
            _values.Clear();
            _a = HVRAddress.AddressToId("TestRemoteDowngradeA");
            _b = HVRAddress.AddressToId("TestRemoteDowngradeB");

            _holder = new GameObject("RemoteTest");
            _holder.SetActive(false);
            var comms = _holder.AddComponent<HVRAvatarComms>();
            var store = new HVRVariableStore();
            typeof(HVRAvatarComms).GetProperty(nameof(HVRAvatarComms.VariableStore)).SetValue(comms, store);
            store.RegisterAddresses(new[] { _a, _b }, (addressId, value) => _values[addressId] = value);

            var networking = _holder.AddComponent<HVRVariableNetworking>();
            networking.comms = comms;
            _sut = new HVRVariableNetworking.HVRVariableBehaviour_Remote(networking);

            Receive(new HVRPacket_NewVariables
            {
                newGeneralVariables = new List<HVRPacket_NewVariables.Inner_NewVariable>(),
                floatZero = new List<HVRPacket_NewVariables.Inner_NewQuickVariable>
                {
                    new() { address = "TestRemoteDowngradeA", networkId = 1 },
                    new() { address = "TestRemoteDowngradeB", networkId = 2 },
                },
                floatOne = new List<HVRPacket_NewVariables.Inner_NewQuickVariable>()
            }.Serialize(false));
            Upgrade(1, 1, 2);
        }

        [TearDown]
        public void TearDown() => UnityEngine.Object.DestroyImmediate(_holder);

        private void Receive(byte[] packet) => _sut.OnPacketReceived(0, new ArraySegment<byte>(packet));

        private void Upgrade(byte version, params ushort[] networkIds)
        {
            var items = new List<HVRPacket_UpgradeFloatToHighFrequency.Inner_Item>();
            foreach (var networkId in networkIds) items.Add(new HVRPacket_UpgradeFloatToHighFrequency.Inner_Item { networkId = networkId, min = 0f, max = 1f });
            Receive(new HVRPacket_UpgradeFloatToHighFrequency { layoutVersion = version, items = items }.Serialize(false));
        }

        private void Downgrade(byte version, params ushort[] remaining) =>
            Receive(new HVRPacket_DowngradeFloatToLowFrequency { layoutVersion = version, networkIds = new List<ushort>(remaining) }.Serialize(false));

        private void ReceiveReliableOne(ushort networkId) => Receive(new HVRPacket_UpdatedVariables_ZeroesOrOnes
        {
            timingSteps = 3,
            packetType = AvatarMessageProcessing.NewNet_WearerSubmitsUpdatedVariables_Ones,
            networkIds = new List<ushort> { networkId }
        }.Serialize(false));

        private void Frame(byte version, params byte[] values)
        {
            var packet = new byte[3 + values.Length];
            packet[0] = AvatarMessageProcessing.NewNet_WearerSubmitsUpdatedHighFrequencyVariables;
            packet[1] = version;
            packet[2] = 3;
            values.CopyTo(packet, 3);
            Receive(packet);
            _sut.Update(1f);
        }

        [Test]
        public void It_should_decode_each_frame_with_the_layout_of_its_version()
        {
            Frame(1, 255, 51);
            Assert.AreEqual(1f, _values[_a], 0.001f);
            Assert.AreEqual(0.2f, _values[_b], 0.001f);

            Downgrade(2, 2);
            Frame(2, 102);
            Assert.AreEqual(0.4f, _values[_b], 0.001f);

            Frame(1, 51, 153); // Late frame of the previous layout.
            Assert.AreEqual(0.2f, _values[_a], 0.001f);
            Assert.AreEqual(0.6f, _values[_b], 0.001f);
        }

        [Test]
        public void It_should_ignore_frames_of_an_unknown_version_or_of_the_wrong_size()
        {
            Frame(1, 51, 51);

            Frame(9, 255, 255);
            Frame(1, 255);

            Assert.AreEqual(0.2f, _values[_a], 0.001f);
            Assert.AreEqual(0.2f, _values[_b], 0.001f);
        }

        [Test]
        public void It_should_not_let_late_frames_override_the_reliable_value_of_a_downgraded_variable()
        {
            Frame(1, 51, 51);
            Downgrade(2, 2);
            ReceiveReliableOne(1);

            Frame(1, 102, 102);

            Assert.AreEqual(1f, _values[_a], 0.001f);
            Assert.AreEqual(0.4f, _values[_b], 0.001f);
        }

        [Test]
        public void It_should_accept_a_variable_upgraded_again()
        {
            Downgrade(2, 2);
            ReceiveReliableOne(1);

            Upgrade(3, 2, 1);
            Frame(3, 51, 102);

            Assert.AreEqual(0.4f, _values[_a], 0.001f);
            Assert.AreEqual(0.2f, _values[_b], 0.001f);
        }
    }
}
