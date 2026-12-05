// The state of the menu of one hand (index 0 left, 1 right; on the desktop only 1 is used): whether it is open, where it is, what is aimed at and hovered, the page depth and
// the title animations. The menu has two of these (_hands). Per-slot state (hand * Slots + slot) and the state of the input, the sliders, the avatar editor and the
// mirroring stay with the code that uses them.
using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandHandState
    {
        // ---- open, drawn, hovered ----
        public byte Open;                     // 1 while the menu of this hand is open
        public byte Drawn;                    // 1 while it was drawn last frame
        public int Hover;                     // hovered slot, -1 = none
        public int Flash;                     // slot flashed by a thumbstick release, -1 = none
        public float FlashT;
        public Vector3 CamLast;               // desktop: where the camera was last frame (the open menu follows its movement)
        public byte AnchorHold;               // a sub-menu was just entered: no line until the aim has left its title
        public byte Opened;                   // 1 while the press that opened the menu is still held
        public float CloseAt;

        // ---- where the menu is (UI/Layout/FreehandLayoutEngine.cs) ----
        public Vector3 Start;
        public Quaternion MenuRot;            // the plane of the menu: the camera's rotation when it opened, swung so that its back points along the sphere's axis
        public Vector3 Up;
        public Vector3 Normal;
        public float Radius;
        public float MScale;
        public float SphereScale;             // the scale of the virtual sphere (avatar scale, half in VR); the menu scale is this times SizeFactor
        public float FovScale;                // desktop: the part of SphereScale that follows the camera's field of view (1 in VR)

        // ---- Keep menus centred (UI/Layout/FreehandCentering.cs) ----
        public Vector3 Origin;                // where the menu opened (the point the centre of a page is brought to)
        public Vector3 CenFrom;
        public Vector3 CenTo;
        public float CenT;
        public byte CenOn;                    // 1 while the menu glides to its new place
        public Vector3 Sph;                   // where the virtual sphere touches the plane of the menu. The items are laid out flat from Start and projected on that sphere. The sphere does NOT
                                              // move (it stays at the place the menu opened): a centred menu is slid across it and projected again.

        // ---- the aim (UI/Input/FreehandAim.cs) ----
        public float AimX;                    // the aim in flat layout coordinates
        public float AimY;
        public byte AimOk;                    // 1 when the ray hits the menu's sphere in front of the player
        public Vector3 AimHit;                // the hit on the sphere (world)

        // ---- navigation (UI/Pages/FreehandNavigation.cs) ----
        public int Depth;                     // depth of the page stack (kept when the menu closes: the menu reopens on the last page)
        public int PageVerSeen;               // the layout version (_pver) of the prop page that is laid out
        public float EnterAt = -100f;         // when the current sub-menu was entered (its title is still moving in), -100 = no animation
        public float OutAt = -100f;           // when < Back left a sub-menu (its title is moving out), -100 = no animation
        public float EnterFx;                 // where the entering title starts from: the place of the item that opened the sub-menu, in the new page's flat layout coordinates
        public float EnterFy;
        public float ShownShiftX;             // StartShiftX / Y of the page last drawn (Keep menus centred moves the start of the layout from page to page)
        public float ShownShiftY;
        public string OutText = "";
        public int OutLang;
        public float OutFx;
        public float OutFy;
        public float OutTx;
        public float OutTy;

        // ---- the faint background (UI/View/FreehandMenuDrawer.cs): its centre, in flat coordinates from the sphere's anchor (Sph) ----
        public float GlowU;                   // where it is drawn now
        public float GlowV;
        public float GlowFromU;               // where it was when the page changed
        public float GlowFromV;
        public float GlowAt = -100f;          // when the page changed (it is moving to its new place), -100 = no animation
        public float GlowSeconds;             // how long that move takes: as long as the title's

        // ---- mirroring: what the other players were told (Net/FreehandMirroring.cs) ----
        public byte NetSent;                  // 1 while the other players have been told this menu is open
        public byte NetDirty;
        public float NetLast;
        public int ActKind;
        public int ActSeq;
        public int ActSlot = -1;                 // the last click sent to the other players: slot, ActKind (1 = trigger pulse / 2 = thumbstick release flash), ActSeq (counter)
        public int NetHover = -2;                // the hovered slot last sent to the other players (starts at -2)

        // ---- the bookmarks bar (Bookmarks/FreehandBookmarkBar.cs) ----
        public float BarY;                    // the height of the bookmarks bar (it starts at FavY when the menu opens and only goes up, to stay above the title)
        public float BarYShown;               // the height it is drawn at now (it eases to BarY)
        public float BarFrom;                 // where the move started
        public float BarT = -100f;            // and when
        public int FavMask = -1;              // which bookmarks were available when the menu was last laid out
    }
}
