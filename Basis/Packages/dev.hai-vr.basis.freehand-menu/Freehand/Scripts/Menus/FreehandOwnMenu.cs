// What the menu's own menus can have and props' menus cannot. A menu of our own is registered through the same private API as a prop's (Menus/FreehandMenuApi.cs) and drawn
// by the same page (UI/Pages/Kinds/FreehandPropPage.cs); these two classes carry the rest: they ride on FreehandMenuSpec.Own and FreehandItemSpec.Own, which the shim never sets.
//
// The texts of our own items are read live (every frame, like any page of the menu), so they follow the settings without being pushed: a callback gets the hand and the row
// (the place of the item on its page) and returns a text the menu already holds (translations, FreehandStringCache), so that nothing is allocated per frame.

using System;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandOwnMenu
    {
        public string Key = "";                  // its bookmark key; the same text as when the page was not built through the API, so that saved bookmarks still find it
        public int TitleText = -1;               // the translation key (T_*) of its title
        public FreehandOwnMenu Parent;           // the page it is opened from: a bookmark pushes it first, so that < Back goes there (null = the main page, or ParentKind)
        public int ParentKind = -1;              // with no Parent: the page made by hand it is opened from (a page kind, FreehandNavigation.Kind*), -1 = the main page
        public bool Repeats;                     // its one item stands for every row (Count gives the rows): a list that can be longer than a menu's MaxItems items
        public Func<int, int> Count;             // (hand) the items shown now; null = every item of the menu that is not hidden
        public int Place = -1;                   // its registry place, given by the API (FreehandPropRegistry.OwnBase and after)
        public FreehandOwnSlider Slider;         // the page is a slider of a value of ours (item 0: the percentage, item 1: the line and its disc); null = not one
        public FreehandOwnColor Color;           // the page is the colour picker (UI/Widgets/FreehandColorPickerWidget.cs); null = not one
    }

    // The value a slider page of ours moves, 0-100 (Appearance > Text brightness, Text shadow, the two background opacities).
    internal sealed class FreehandOwnSlider
    {
        public Func<int> Get;
        public Action<int> Set;                  // (the value, clamped to 0-100 by the caller's own setter) on every frame of a drag and at its end
    }

    // The colour a colour picker page of ours picks. The units are those of the picker: lightness in steps of 0.005 (-1 = the lightness the menu uses for its own colours),
    // chroma in steps of 0.002, hue in degrees.
    internal sealed class FreehandOwnColor
    {
        public int Mode;                         // 0 = "ch" (fixed lightness: Text colour), 1 = "lch" (all three: Debug > Colour picker)
        public Func<int> L;
        public Func<int> C;
        public Func<int> H;
        public Action<int, int, int> Set;        // (lightness, chroma, hue) on every frame of a drag
        public Action Commit;                    // the colour is to be kept (now and then during a drag, and at its end); null = nothing to keep
    }

    internal sealed class FreehandOwnItem
    {
        public int Text = -1;                    // the translation key of a label that is always the same text (T_*); -1 = the Label callback or a raw text
        public Func<int, int, string> Label;     // (hand, row) the label; null = Text
        public Func<int, int, string> Value;     // (hand, row) the value of a settings row; null = none
        public Func<int, int, int> Flags;        // (hand, row) the Flag* bits now; null = the item's static flags
        public Func<int, int, int> Lang;         // (hand, row) the language (Lang*) of its label, which picks the font; null = the menu's language
        public Func<int, int, int> ValueLang;    // (hand, row) the same for its value; null = Lang
        public Func<int, int, int> TextKey;      // (hand, row) the translation key the other players read the label in (-1: the literal text); null = Text
        public Func<int, int, int> ValueKey;     // (hand, row) the same for the value; null = -1
        public Func<int, int, bool> Activate;    // (hand, row) it was clicked; returns true when the menu stays open. null = nothing happens (true)
        public FreehandOwnMenu Opens;            // clicking it opens this menu of our own (after Activate), its < Back where the item is
        public bool OwnClick;                    // it plays its click itself (Options > Menu sound: OFF is silent, ON clicks)

        public int TextKeyAt(int hand, int row)
        {
            return TextKey != null ? TextKey(hand, row) : Text;
        }

        public int ValueKeyAt(int hand, int row)
        {
            return ValueKey != null ? ValueKey(hand, row) : -1;
        }
    }
}
