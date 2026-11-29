using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;

namespace HVR.Freehand.Internal
{
    // Options > Bookmarks: Editable, Shown, Hidden.
    internal sealed class FreehandBookmarksPage : FreehandPage
    {
        public FreehandBookmarksPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 3; }
        public override string Label(int hand, int i) { return m._strings.Join(Radio(i == m._settings._options.LockBookmarks), m._translations.T(m._settings.BookmarksKey(i))); }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateBookmarks(slot); }
        public override string Key(int hand) { return KeyBookmarks; }
    }
}
