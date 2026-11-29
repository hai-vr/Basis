using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Options > Debug: Favourite paths, Colour picker, Language (the framework's), Reset to defaults (asks first: "Are you sure?").
    internal sealed class FreehandDebugPage : FreehandPage
    {
        public FreehandDebugPage(FreehandMenuCore menu) : base(menu) { }
        internal const int RowFavPaths = 0;
        internal const int RowColorPicker = 1;
        internal const int RowLanguage = 2;
        internal const int RowReset = 3;

        public override int Count(int hand) { return 4; }
        public override string Label(int hand, int i) { return m._translations.T(LabelKey(i)); }

        internal static int LabelKey(int row) { return row == RowFavPaths ? T_FavPathsSub : (row == RowColorPicker ? T_ColorPickerSub : (row == RowLanguage ? T_Language : T_Reset)); }

        public override string Value(int hand, int i)
        {
            if (i == RowLanguage) return m._strings.Join(NativeNameOfCode(CurrentCode), SubIcon);   // the language's own name
            return i == RowReset && m._settings._resetHand == hand ? m._translations.T(T_AreYouSure) : "";
        }

        public override int Flags(int hand, int i) { return i < RowLanguage ? FlagCenter : 0; }   // Favourite paths and Colour picker open a page: centred, no label / value split

        public override bool Activate(int hand, int slot)
        {
            if (slot == RowFavPaths) m._nav.OpenPage(hand, KindFavPaths, -1, slot);
            else if (slot == RowColorPicker) m._nav.OpenPage(hand, KindColorTest, -1, slot);
            else if (slot == RowLanguage) m._nav.OpenPage(hand, KindLanguage, -1, slot);
            else if (m._settings._resetHand != hand) m._settings._resetHand = hand;   // first click: "Are you sure?" (until the page is left)
            else m._settings.ResetSettings();
            return true;
        }
        public override string Key(int hand) { return KeyDebug; }
        public override int Layout(int hand) { return LaySettings; }
    }
}
