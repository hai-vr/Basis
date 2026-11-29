using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;

namespace HVR.Freehand.Internal
{
    // Debug > Favourite paths: the technical path saved for each bookmark (Bookmarks/FreehandBookmarkBar.cs).
    internal sealed class FreehandFavPathsPage : FreehandPage
    {
        public FreehandFavPathsPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return m._bookmarkBar.FavPathsCount(); }
        public override string Label(int hand, int i) { return m._bookmarkBar.FavPathsLabel(i); }
        public override string Value(int hand, int i) { return m._bookmarkBar.FavPathsValue(); }
        public override int Lang(int hand, int i) { return m._bookmarkBar._bookmarks.Count > 0 ? m._bookmarkBar.FavPathsLang() : m._translations.Lang; }
        public override int ValueLang(int hand, int i) { return m._translations.Lang; }   // "Delete"
        public override int Flags(int hand, int i) { return m._bookmarkBar.FavPathsFlags(); }
        public override bool Activate(int hand, int slot) { return m._bookmarkBar.ActivateFavPaths(hand, slot); }
        public override string Key(int hand) { return KeyFavPaths; }
        public override int Layout(int hand) { return LaySettings; }   // the path, and its Delete button
    }
}
