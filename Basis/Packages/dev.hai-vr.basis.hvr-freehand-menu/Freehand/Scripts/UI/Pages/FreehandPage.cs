using static HVR.Freehand.Internal.FreehandLayoutEngine;

namespace HVR.Freehand.Internal
{
    internal abstract class FreehandPage
    {
        protected readonly FreehandMenuCore m;

        protected FreehandPage(FreehandMenuCore menu)
        {
            m = menu;
        }

        public abstract int Count(int hand);
        public abstract string Label(int hand, int i);
        public virtual string Value(int hand, int i) { return ""; }
        public virtual int Lang(int hand, int i) { return m._translations.Lang; }   // the menu's own texts
        public virtual int ValueLang(int hand, int i) { return Lang(hand, i); }     // the language of the value
        public virtual int Flags(int hand, int i) { return 0; }
        // The bookmark key of the page (Bookmarks/FreehandBookmarkBar.cs), "" when it cannot be bookmarked.
        public abstract string Key(int hand);
        // The layout of its items (Lay*, UI/Layout/FreehandLayoutEngine.cs).
        public virtual int Layout(int hand) { return LayVertical; }
        // Returns true when the menu stays open after a thumbstick release (it only moved to another page or changed a setting).
        public virtual bool Activate(int hand, int slot) { return m._router.ActivatePropItem(hand, slot); }
    }
}
