// The input of the menu of one hand (index 0 left, 1 right; the desktop uses 1): the hand bone, the buttons as they were last frame, the thumbstick picking
// (Allow thumbstick select, UI/Input/FreehandStickInput.cs) and the drag of a slider or of the colour picker. The menu has two of these (_input).
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandHandInput
    {
        public Transform Hand;                // the hand bone the menu follows (null until the avatar is known)
        public byte Blocked;                  // 1 while this hand's pointer ray and pickups are blocked because its menu is open (SetHandBlock)
        public byte TrigOn;
        public byte CloseOnRelease;           // 1 = the item clicked by the trigger / mouse button has CloseMenuOnRelease: the menu closes when that button goes up
        public byte RKeyOn;                   // desktop: 1 while the R key is held (the thumbstick click of hand 1)
        public byte MouseOn;
        public byte StickDeb;
        public float StickDebT;
        public Vector2 StickV;                // the thumbstick, read in Tick
        public byte StickOut;                 // 1 while pushed
        public byte StickUsed;                // 1 once the thumbstick has picked (since the menu opened / the page changed)
        public byte StickHeld;                // 1 when it was already pushed at the opening, at StickHeldAng
        public float StickHeldAng;
        public byte StickDrag;                // 1 while the thumbstick drags the slider of this hand
        public byte StickWasOut;
        public float StickPushAt;             // when the push began
        public float StickPrevAng;
        public float StickAcc;                // the angle followed as a turn that does not wrap, 0 to 360 degrees
        public float StickIdleSince = -1f;          // since when the thumbstick has been at rest in thumbstick mode, -1 while pushed
        public float StickFrac;               // the slider fraction it gives
        public byte Drag;                     // 1 while the slider of this hand is being dragged (trigger / mouse button held)
        public float DragFrac;                // the fraction (0-1) under the aim while dragging
        public float DragAt;
        public byte DragSet;                  // 1 once the aim has set the value of this drag (a click that never moved the aim leaves the existing value alone)
        public byte DragSlot;                 // which control of the picker is dragged (Drag*)
    }
}
