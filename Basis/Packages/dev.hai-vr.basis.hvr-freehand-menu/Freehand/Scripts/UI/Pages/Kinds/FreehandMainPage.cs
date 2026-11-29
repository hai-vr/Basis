using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // The main menu, a "Center and sides" menu: Options on top, Avatar and Favourites on the left, Props on the right, nothing at the bottom.
    internal sealed class FreehandMainPage : FreehandPage
    {
        internal const int SlotAvatar = 0, SlotOptions = 1, SlotProps = 2, SlotShortcuts = 3;
        public FreehandMainPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 4; }

        public override string Label(int hand, int i)
        {
            if (i == SlotAvatar) return m._translations.T(T_AvatarSub);
            if (i == SlotOptions) return m._translations.T(T_OptionsSub);
            if (i == SlotShortcuts) return m._translations.T(T_ShortcutsSub);
            return m._propHost._registry.OrderCount > 0 ? m._translations.T(T_PropsSub) : "";   // Props takes its room even when it is not shown
        }

        // the list of each item (FlagListMask): 0 top, 8 left, 12 right
        public override int Flags(int hand, int i) { return i == SlotOptions ? 0 : (i == SlotProps ? 12 : 8); }

        public override bool Activate(int hand, int slot)
        {
            if (slot == SlotAvatar)
            {
                m._avatarRows.LoadItems();
                m._nav.OpenPage(hand, KindAvatar, -1, slot);
            }
            else if (slot == SlotOptions) m._nav.OpenPage(hand, KindOptions, -1, slot);
            else if (slot == SlotShortcuts) m._nav.OpenPage(hand, KindShortcuts, -1, slot);
            else if (slot == SlotProps && m._propHost._registry.OrderCount > 0) m._nav.OpenPage(hand, KindProps, -1, slot);
            return true;
        }
        public override string Key(int hand) { return KeyMain; }
        public override int Layout(int hand) { return LaySides; }
    }
}
