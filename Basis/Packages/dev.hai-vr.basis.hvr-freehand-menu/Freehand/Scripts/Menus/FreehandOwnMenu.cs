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
        public FreehandOwnMenu Parent;           // the page it is opened from: a bookmark pushes it first, so that < Back goes there (null = the main page)
        public Func<int, int> Count;             // (hand) the items shown now; null = every item of the menu that is not hidden
        public int Place = -1;                   // its registry place, given by the API (FreehandPropRegistry.OwnBase and after)
    }

    internal sealed class FreehandOwnItem
    {
        public int Text = -1;                    // the translation key of a label that is always the same text (T_*); -1 = the Label callback or a raw text
        public Func<int, int, string> Label;     // (hand, row) the label; null = Text
        public Func<int, int, string> Value;     // (hand, row) the value of a settings row; null = none
        public Func<int, int, int> Flags;        // (hand, row) the Flag* bits now; null = the item's static flags
        public Func<int, int, int> Lang;         // (hand, row) the language (Lang*) of its label, which picks the font; null = the menu's language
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
