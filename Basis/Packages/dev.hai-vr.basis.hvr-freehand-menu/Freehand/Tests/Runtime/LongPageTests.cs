using System.Collections;
using System.Collections.Generic;
using HVR.Freehand.Internal;
using HVR.Vixxy;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace HVR.Freehand.Tests
{
    // An avatar with more menu items than the 16 item places the other players get: this player sees every row, in columns; the others get 15 rows and "...".
    public class LongPageTests
    {
        private const int R = MenuHarness.Right;
        private MenuHarness _m;
        private readonly List<GameObject> _objects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            LogAssert.ignoreFailingMessages = true;
            FreehandVixxy.Fake = null;
            _m?.Dispose();
            _m = null;
            foreach (GameObject o in _objects) Object.DestroyImmediate(o);
            _objects.Clear();
        }

        private void MakeAvatarItems(int count)
        {
            FreehandVixxy.Fake = new List<HVRVixxyMenuItem>();
            for (int i = 1; i <= count; i++)
            {
                GameObject o = new GameObject("Item " + i.ToString("00"));
                _objects.Add(o);
                FreehandVixxy.Fake.Add(o.AddComponent<HVRVixxyMenuItem>());
            }
        }

        private IEnumerator OpenAvatarPage(bool desktop, int count)
        {
            MakeAvatarItems(count);
            yield return MenuHarness.Create(desktop, m => _m = m);
            yield return _m.Open(R);
            yield return _m.ClickLabel("Avatar");
            yield return _m.Settle();
        }

        [UnityTest]
        public IEnumerator EveryItemIsShown_InColumns_AndCanBeAimedAt()
        {
            yield return OpenAvatarPage(false, 40);
            List<string> labels = _m.ItemLabels(R);
            Assert.AreEqual(42, labels.Count, _m.Describe(R));   // the Edit mode row, 40 items, Reset values
            for (int i = 1; i <= 40; i++) Assert.AreEqual("Item " + i.ToString("00"), labels[i]);

            FreehandMenuCore menu = _m.Menu;
            float[] x = menu._layout._offsetX, y = menu._layout._offsetY;
            int b = R * FreehandSlots.Slots;
            Assert.AreEqual(3, menu._layout._columns[R]);
            Assert.AreEqual(x[b], x[b + 15], 1e-5f, "one column of 16 rows");
            Assert.Greater(x[b + 16], x[b + 15] + 0.1f, "the next column is to the right");
            Assert.AreEqual(y[b], y[b + 16], 1e-5f, "and starts at the top again");

            yield return _m.AimAtSlot(R, MenuHarness.RowBase + 35);
            Assert.AreEqual(35, menu._hands[R].Hover, _m.Describe(R));
            yield return _m.AimAtSlot(R, 3);
            Assert.AreEqual(3, menu._hands[R].Hover, _m.Describe(R));
        }

        [UnityTest]
        public IEnumerator TheOthersGetFifteenRowsAndDots()
        {
            yield return OpenAvatarPage(false, 40);
            FreehandMenuCore menu = _m.Menu;
            menu._hands[R].Hover = 35;   // a row the others do not get
            byte[] packet = menu._mirror.BuildMenuPacket(R, true);
            Assert.AreEqual(0, packet[FreehandPacket.MenuHoverAt]);
            menu._mirror.OnNetMessageTest(77, packet);
            FreehandGhosts ghosts = menu._ghostView._ghosts;
            int ghost = ghosts.Find(77 * 2 + R);
            Assert.GreaterOrEqual(ghost, 0, "the menu is shown");
            int b = ghost * FreehandNetSlots.Slots;
            for (int i = 1; i < 15; i++) Assert.AreEqual("Item " + i.ToString("00"), ghosts.Text[b + i]);
            Assert.AreEqual("...", ghosts.Text[b + 15]);
            for (int i = 0; i < 16; i++) Assert.AreEqual(ghosts.X[b + FreehandNetSlots.SlotBack], ghosts.X[b + i], 0.001f, "one column under < Back, row " + i);
            Assert.AreEqual(1, ghosts.On[b + FreehandNetSlots.SlotTitle]);
            yield return _m.Frames(5);   // (the ghost is drawn)
            menu._ghostView.FreeGhost(ghost);
        }

        [UnityTest]
        public IEnumerator SixteenRows_AreSentWhole_InOneColumn()
        {
            yield return OpenAvatarPage(true, 14);
            Assert.AreEqual(16, _m.ItemLabels(R).Count, _m.Describe(R));
            FreehandMenuCore menu = _m.Menu;
            Assert.AreEqual(1, menu._layout._columns[R]);
            menu._mirror.OnNetMessageTest(77, menu._mirror.BuildMenuPacket(R, true));
            FreehandGhosts ghosts = menu._ghostView._ghosts;
            int ghost = ghosts.Find(77 * 2 + R);
            Assert.GreaterOrEqual(ghost, 0, "the menu is shown");
            for (int i = 0; i < 16; i++) Assert.AreNotEqual("...", ghosts.Text[ghost * FreehandNetSlots.Slots + i]);
            menu._ghostView.FreeGhost(ghost);
        }
    }
}
