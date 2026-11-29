// One menu of another player that this client draws (a "ghost", from "Show menu to other users"; Net/FreehandMirroring.cs): who it is, where it is and what it shows
// besides its slots. FreehandGhosts holds Ghosts (4) of these (State), and the per-slot arrays (ghost * Slots + slot) are in FreehandGhosts.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandGhostState
    {
        public int Id = -1;                   // player id * 2 + hand, -1 = free
        public float HeardAt;
        public Vector3 Start;
        public Vector3 Normal;
        public Quaternion MenuRot;
        public float Radius;
        public float MScale;
        public int Hover;
        public float HoverR;
        public float HoverG;
        public float HoverB;
        public byte Slider;                   // 1 while it shows a slider page
        public float SliderFraction;
        public float SliderX;
        public float SliderY;
        public int Depth;                     // how deep in the sub-menus the sender is (a title animation starts when it changes)
        public float EnterT = -100f;          // when the sender entered a sub-menu (-100 = no animation)
        public float OutT = -100f;            // when the sender left one (its title, ghost slot SlotTitleOut, moves back to the item)
        public float OutTitleX;
        public float OutTitleY;
        public int ActSeq = -1;               // the last click counter seen (-1 = none yet)
        public int Flash = -1;                // the slot the sender released the thumbstick on (FlashHighlight and growing, the others hidden), -1 = none
        public float FlashT;
        // the sender's cursor (PacketCursor): it glides from where it was drawn to each new place
        public float CursorSize;              // the ring's scale over the menu's, 0 = no cursor
        public Vector3 CursorFrom;            // from the sphere's anchor, in the menu's frame at menu scale 1
        public Vector3 CursorTo;
        public float CursorT;                 // when CursorTo arrived
        public Vector3 CursorTrail;           // the trailing ring, from the anchor (world)
        public bool CursorTrailing;           // it was drawn last frame

        // Where the cursor is now.
        public Vector3 CursorNow(float now)
        {
            return Vector3.Lerp(CursorFrom, CursorTo, (now - CursorT) / FreehandPacket.CursorSeconds);
        }
    }
}
