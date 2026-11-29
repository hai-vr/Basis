using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;

namespace HVR.Freehand.Internal
{
    // Favourites > Edit mode > Remove favourites.
    internal sealed class FreehandFavRemovePage : FreehandPage
    {
        public FreehandFavRemovePage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return m._bookmarkBar.FavRemoveCount(); }
        public override string Label(int hand, int i) { return m._bookmarkBar.FavRemoveLabel(i); }
        public override string Value(int hand, int i) { return m._bookmarkBar.FavRemoveValue(); }
        public override int Flags(int hand, int i) { return m._bookmarkBar.FavRemoveFlags(); }
        public override bool Activate(int hand, int slot) { return m._bookmarkBar.ActivateFavRemove(hand, slot); }
        public override string Key(int hand) { return KeyFavRemove; }
        public override int Layout(int hand) { return LaySettings; }
    }
}
