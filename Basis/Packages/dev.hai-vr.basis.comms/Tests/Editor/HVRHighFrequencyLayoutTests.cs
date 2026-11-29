using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace HVR.Basis.Comms.Tests
{
    public class HVRHighFrequencyLayoutTests
    {
        private readonly Dictionary<int, double> _lastChange = new();
        private readonly List<int> _removed = new();
        private HVRHighFrequencyLayout _sut;

        [SetUp]
        public void SetUp()
        {
            _lastChange.Clear();
            _removed.Clear();
            _sut = new HVRHighFrequencyLayout();
            _lastChange[1] = 0;
            _lastChange[2] = 0;
            _sut.Upgrade(new[] { 1, 2 });
        }

        private HVRDowngradeStep Advance(double time) => _sut.Advance(time, addressId => _lastChange[addressId], _removed);

        [Test]
        public void It_should_not_allocate_while_waiting()
        {
            System.Func<int, double> lastChange = addressId => _lastChange[addressId];
            var time = 0d;
            // Before anything is idle, then while a downgrade is scheduled: the two states checked on nearly every frame.
            TestDelegate advance = () => _sut.Advance(time, lastChange, _removed);
            advance();
            Assert.That(advance, Is.Not.AllocatingGCMemory());

            time = 60;
            advance();
            Assert.That(advance, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void It_should_increase_the_version_on_upgrade()
        {
            Assert.AreEqual(1, _sut.Version);
            CollectionAssert.AreEqual(new[] { 1, 2 }, _sut.AddressIds);
        }

        [Test]
        public void It_should_announce_30s_after_a_variable_has_been_idle_for_60s_and_commit_5s_later()
        {
            _lastChange[2] = 1000;

            Assert.AreEqual(HVRDowngradeStep.None, Advance(59));
            Assert.AreEqual(HVRDowngradeStep.None, Advance(60)); // Scheduled for 90.
            Assert.AreEqual(HVRDowngradeStep.None, Advance(89.9));
            Assert.AreEqual(HVRDowngradeStep.Announce, Advance(90));
            CollectionAssert.AreEqual(new[] { 2 }, _sut.PendingAddressIds);
            Assert.AreEqual(2, _sut.PendingVersion);
            Assert.IsTrue(_sut.Contains(1)); // The old layout stays in use until the commit.
            Assert.AreEqual(1, _sut.Version);

            Assert.AreEqual(HVRDowngradeStep.None, Advance(94.9));
            Assert.AreEqual(HVRDowngradeStep.Commit, Advance(95));
            CollectionAssert.AreEqual(new[] { 1 }, _removed);
            CollectionAssert.AreEqual(new[] { 2 }, _sut.AddressIds);
            Assert.IsFalse(_sut.Contains(1));
            Assert.IsFalse(_sut.IsDowngradePending);
            Assert.AreEqual(2, _sut.Version);
        }

        [Test]
        public void It_should_not_announce_when_the_variables_changed_before_the_trigger()
        {
            Advance(60);
            _lastChange[1] = 70;
            _lastChange[2] = 70;

            Assert.AreEqual(HVRDowngradeStep.None, Advance(90));
            Assert.IsFalse(_sut.IsDowngradePending);
        }

        [Test]
        public void It_should_only_downgrade_variables_idle_for_the_full_duration_at_the_trigger()
        {
            _lastChange[2] = 31;

            Advance(60); // Scheduled for 90, when variable 2 has only been idle for 59s.

            Assert.AreEqual(HVRDowngradeStep.Announce, Advance(90));
            CollectionAssert.AreEqual(new[] { 2 }, _sut.PendingAddressIds);
        }

        [Test]
        public void It_should_downgrade_a_variable_which_changes_after_the_announcement()
        {
            _lastChange[2] = 1000;
            Advance(60);
            Advance(90);
            _lastChange[1] = 92;

            Assert.AreEqual(HVRDowngradeStep.Commit, Advance(95));
            CollectionAssert.AreEqual(new[] { 1 }, _removed);
        }

        [Test]
        public void It_should_refuse_upgrades_while_a_downgrade_is_pending()
        {
            Advance(60);
            Advance(90);

            Assert.Throws<System.InvalidOperationException>(() => _sut.Upgrade(new[] { 3 }));
        }

        [Test]
        public void It_should_wrap_the_version_around()
        {
            for (var i = 0; i < 255; i++) _sut.Upgrade(new int[0]);

            Assert.AreEqual(0, _sut.Version);
        }
    }
}
