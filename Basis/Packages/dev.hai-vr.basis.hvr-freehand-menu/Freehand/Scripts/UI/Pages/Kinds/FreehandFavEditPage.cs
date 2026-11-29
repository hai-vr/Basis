using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Favourites > Edit mode: a description, Change order and groups, Remove favourites.
    internal sealed class FreehandFavEditPage : FreehandPage
    {
        public FreehandFavEditPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 3; }
        public override string Label(int hand, int i) { return i == 0 ? m._settings.DescriptionText(m._settings.FavEditDescKey()) : m._translations.T(i == 1 ? T_FavOrderSub : T_FavRemoveSub); }
        public override int Flags(int hand, int i) { return i == 0 ? FlagNoClick | FlagDesc : 0; }

        public override bool Activate(int hand, int slot)
        {
            if (slot == 1) m._org.OpenFavOrder(hand, m._layout._offsetX[hand * Slots + slot], m._layout._offsetY[hand * Slots + slot]);
            else if (slot == 2) m._nav.OpenPage(hand, KindFavRemove, -1, slot);
            return true;
        }
        public override string Key(int hand) { return KeyFavEdit; }
    }
}
