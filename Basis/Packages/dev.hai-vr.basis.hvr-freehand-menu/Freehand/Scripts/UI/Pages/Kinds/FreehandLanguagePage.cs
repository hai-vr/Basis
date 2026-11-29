using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;

namespace HVR.Freehand.Internal
{
    // Language: the languages of the Basis Framework (its list, English at the top), each name in its own font. A page has at most MaxItems (16) rows: when the framework has more languages than that,
    // the list is in pages of 15 languages, and the last row is "»" (the next page) or "«" (back to the first).
    internal sealed class FreehandLanguagePage : FreehandPage
    {
        private const string NextPage = "»";
        private const string PreviousPage = "«";
        private int _page;                                             // the page of the list shown

        public FreehandLanguagePage(FreehandMenuCore menu) : base(menu) { }

        private static int PerPage => FreehandPropRegistry.MaxItems - 1;   // the languages of a page when the list has several (the last row moves between the pages)
        private static bool Paged => LanguageCount > FreehandPropRegistry.MaxItems;
        private int Pages => (LanguageCount + PerPage - 1) / PerPage;
        private bool IsNav(int i) { return Paged && i == Count(0) - 1; }
        private int PlaceAt(int i) { return Paged ? _page * PerPage + i : i; }

        public override int Count(int hand)
        {
            if (!Paged) return LanguageCount;
            if (_page >= Pages) _page = 0;
            int onPage = LanguageCount - _page * PerPage;
            if (onPage > PerPage) onPage = PerPage;
            return onPage + 1;   // + the row that moves between the pages
        }

        public override string Label(int hand, int i)
        {
            if (IsNav(i)) return _page + 1 < Pages ? NextPage : PreviousPage;
            return m._strings.Join(Radio(PlaceAt(i) == CurrentPlace()), NameAt(PlaceAt(i)));   // the language's own name, with a bullet on the current one
        }

        public override int Lang(int hand, int i) { return IsNav(i) ? LangEn : LangAt(PlaceAt(i)); }   // (its font)

        // A language was chosen: the framework switches to it (and remembers the choice), and the menu follows when the framework announces it (FreehandMenuCore.OnFrameworkLanguageChanged). Returns true (the page stays open).
        public override bool Activate(int hand, int slot)
        {
            if (IsNav(slot))
            {
                _page = _page + 1 < Pages ? _page + 1 : 0;
                for (int h = 0; h < 2; h++) if (m._hands[h].Open == 1) m._layout.Layout(h);
                return true;
            }
            SelectLanguage(PlaceAt(slot));
            return true;
        }
        public override string Key(int hand) { return KeyLanguage; }   // (a column above < Back, see Above)
    }
}
