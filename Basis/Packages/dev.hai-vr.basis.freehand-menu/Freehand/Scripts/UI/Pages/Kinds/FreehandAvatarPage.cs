using HVR.Vixxy;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandFavouritesRows;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Avatar (the Vixxy menu items of the local avatar), a group of it, and Favourites (the setting favourites of Basis): the rows of Avatar/FreehandAvatarRows.cs.
    internal sealed class FreehandAvatarPage : FreehandPage
    {
        private readonly int _kind;
        public FreehandAvatarPage(FreehandMenuCore menu, int kind) : base(menu) { _kind = kind; }
        public override int Count(int hand) { return m._avatarRows._avCount[hand]; }
        public override string Label(int hand, int i) { return m._org.AvatarRowLabel(hand, i); }

        public override string Value(int hand, int i)
        {
            string v = m._avatarRows._avVal[hand * MaxRows + i];
            return m._strings.Join(v, v.Length > 0 && m._avatarRows.ItemOpensPage(hand, i) ? SubIcon : "");   // sliders and 3+ choices open a page: ">" after the value; a 2-value toggle does not
        }

        public override int Flags(int hand, int i)
        {
            int rowKind = i < m._avatarRows._avCount[hand] ? m._org._avRowKind[hand * MaxRows + i] : RowOther;
            if (rowKind == RowEditSub) return FlagCenter;   // "Edit mode >" opens a page: centred, no label / value split
            if (rowKind == RowEdit || rowKind == RowReset) return 0;   // (the Reset values row is a row with its label and a value ("Are you sure?"), clickable)
            if (rowKind == RowGroup) return m._org._avEdit == 1 ? 0 : FlagCenter;   // a group: centred with its folder icon, or left-aligned with its handle in edit mode
            if (rowKind == RowItem && m._org.PageColl(hand) == CollFavourites)
            {
                int ffi = m._favs.FavIndexOf(m._avatarRows._avKey[hand * MaxRows + i]);
                return ffi >= 0 && m._favs._shKind[ffi] == FavButton && !m._org.AvatarLeftRow(hand, i) ? FlagCenter : 0;   // a setting favourite: a row with its value; a button is centred
            }
            HVRVixxyMenuItem item = m._avatarRows._avItem[hand * MaxRows + i];
            if (item == null) return FlagCenter | FlagNoClick;
            if (FreehandVixxy.IsFolder(item)) return m._org._avEdit == 1 ? 0 : FlagCenter;   // a folder: drawn like a group
            if (!FreehandVixxy.HasControl(item)) return FlagNoClick;
            return 0;
        }

        public override bool Activate(int hand, int slot) { return m._avatarRows.ActivateAvatarItem(hand, slot); }
        public override int Layout(int hand) { return LaySettings; }

        public override string Key(int hand)
        {
            if (_kind == KindShortcuts) return m._org.FavOrderPage(hand) ? KeyFavOrder : KeyShortcuts;
            if (_kind == KindAvatar) return KeyAvatars;
            if (_kind == KindFolder) return m._nav.CurrentPageKey(hand);
            int group = m._nav.PageArg(hand);   // a group
            return group >= 0 && group < MaxGroups && m._org._groupUsed[group] == 1 ? m._org.GroupKey(group) : "";
        }
    }
}
