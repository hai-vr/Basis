// Bookmarks (called Favourites in the code): the star that bookmarks a sub-menu, the triangles that move a bookmark, the row of bookmarks above the menu (the bookmarks bar), the stable identifiers (keys) of the pages, and the
// "Favourite paths" page (Options > Debug > Favourite paths). Saving and loading them is in Data/FreehandSettingsFile.cs.
// The menu holds it as _bookmarkBar.

using System;
using HVR.Vixxy;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandBookmarkBar
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandBookmarkBar(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        // ---- Limits and stable identifiers ----
        internal const int MaxFavs = FreehandBookmarks.Max;                    // 4 rows of 8 places above the menu (each place is a pre-built text slot)
        // The stable identifiers of the favourites (a path of identifiers, joined with "/"). Our own pages: main, props, avatars, options, languages, options/text-size,
        // options/snap-sliders, options/debug, options/debug/favourite-paths. An Avatar slider or choice: "avatar|TITLE" (plus "|N" for the N-th later item with the same title).
        // A sub-menu of a prop: "prop|UUID|MENUID|INDEX" (the UUID and the identifier the prop registered with, INDEX = which live copy of that prop it is, 0 = the first); the path of a
        // sub-menu inside it would continue with "|identifier" per level.
        internal const string KeyMain = "main";
        internal const string KeyProps = "props";
        internal const string KeyAvatars = "avatars";
        internal const string KeyOptions = "options";
        internal const string KeyShortcuts = "shortcuts";
        internal const string KeyLanguage = "languages";
        internal const string KeyContentLanguage = "options/user-content-language";
        internal const string KeyTextColor = "options/text-color";
        internal const string KeyBright = "options/text-brightness";
        internal const string KeyShadow = "options/text-shadow";
        internal const string KeyShare = "options/show-menu-to-others";
        internal const string KeyAlyx = "options/alyx-weapon-switch";
        internal const string KeyAppearance = "options/appearance";
        internal const string KeyBackground = "options/background-transparency";
        internal const string KeyMenuBackground = "options/background-opacity";
        internal const string KeyTextSize = "options/text-size";                    // Text size (VR)
        internal const string KeyTextSizeDesktop = "options/text-size-non-vr";    // Text size (Non-VR)
        internal const string KeySnap = "options/snap-sliders";
        internal const string KeyBookmarks = "options/bookmarks";
        internal const string KeyCenter = "options/keep-centered";   // no page anymore (see FavAvailable)
        internal const string KeyDebug = "options/debug";
        internal const string KeyFavPaths = "options/debug/favourite-paths";
        internal const string KeyColorTest = "options/debug/color-picker";
        internal const string KeyFavEdit = "shortcuts/edit-mode";
        internal const string KeyFavOrder = "shortcuts/edit-mode/order";
        internal const string KeyFavRemove = "shortcuts/edit-mode/remove";

        // ---- State ----
        internal readonly FreehandBookmarks _bookmarks = new FreehandBookmarks();

        // Called from Start.
        internal void InitFavourites()
        {
            for (int hand = 0; hand < 2; hand++)
            {
                _menu._hands[hand].BarY = FavY;
                _menu._hands[hand].BarYShown = FavY;
                _menu._hands[hand].BarFrom = FavY;
            }
        }

        // ---- identifiers, the row, the star and the triangles ----

        // The key of the current page, "" when it cannot be favourited.
        internal string PageKey(int hand)
        {
            return _menu._router._pages[_menu._nav.PageKind(hand)].Key(hand);   // UI/Pages/FreehandPage.cs
        }

        internal string PropKey(int propIndex)
        {
            if (propIndex >= MaxProps) return _menu._strings.Join(_menu._propHost._registry.FavKey[_menu._propHost._registry.Owner[propIndex]], "/", _menu._propHost._registry.SubmenuId[propIndex]);   // a nested sub-menu: its prop's key and its identifier
            return _menu._propHost._registry.FavKey[propIndex];
        }

        internal bool IsPropKey(string key)
        {
            return key.Length > 5 && key.StartsWith("prop|", System.StringComparison.Ordinal);
        }

        // The live prop a favourite refers to (same UUID, identifier and index), -1 when it is not registered right now.
        internal int FindPropKey(string key)
        {
            for (int i = 0; i < Regs; i++) if (_menu._propHost._registry.Prop[i] != null && PropKey(i) == key) return i;
            return -1;
        }

        // The slider of a prop's item: "pslider|" + the key of its menu + "#" + the item's identifier.
        internal const string PropSliderPrefix = "pslider|";

        internal static bool IsPropSliderKey(string key)
        {
            return key.StartsWith(PropSliderPrefix, System.StringComparison.Ordinal);
        }

        internal string PropSliderKey(int reg, string itemId)
        {
            return PropSliderPrefix + PropKey(reg) + "#" + itemId;
        }

        // The slider item (reg * MaxItems + item) of such a key, -1 when it is not there now (no prop, no item, or no longer a slider).
        internal int FindPropSlider(string key)
        {
            if (!IsPropSliderKey(key)) return -1;
            FreehandPropRegistry r = _menu._propHost._registry;
            for (int reg = 0; reg < Regs; reg++)
            {
                if (r.Prop[reg] == null) continue;
                string menuKey = PropKey(reg);
                int idAt = PropSliderPrefix.Length + menuKey.Length + 1;
                if (key.Length <= idAt || key[idAt - 1] != '#' || string.CompareOrdinal(key, PropSliderPrefix.Length, menuKey, 0, menuKey.Length) != 0) continue;
                for (int j = 0; j < r.Count[reg]; j++)
                {
                    string id = r.ItemId[reg * MaxItems + j];
                    if ((r.Flags[reg * MaxItems + j] & (FlagSlider | FlagHidden)) == FlagSlider && key.Length == idAt + id.Length && string.CompareOrdinal(key, idAt, id, 0, id.Length) == 0) return reg * MaxItems + j;
                }
            }
            return -1;
        }

        // The item of the prop slider page of the hand, -1 when this is no such page or the item is gone.
        internal int PageSliderItem(int hand)
        {
            return _menu._nav.PageKind(hand) == KindPropSlider ? FindPropSlider(_menu._nav.CurrentPageKey(hand)) : -1;
        }

        // A favourite (a Basis setting put in the Favourites page): "fav|" + its setting key.
        internal bool IsFavItemKey(string key)
        {
            return key.Length > 4 && key.StartsWith(FavItemPrefix, System.StringComparison.Ordinal);
        }

        internal bool IsAvatarKey(string key)
        {
            return key.Length > 7 && key.StartsWith("avatar|", System.StringComparison.Ordinal);
        }

        internal bool FavAvailable(string key)
        {
            if (key == KeyAlyx) return FreehandMenuSettings.HoldClickOffered;   // a saved bookmark of the disabled option is kept, not shown
            if (key == KeyCenter) return false;   // the page Keep menus centred had before it was a switch: a saved bookmark of it is kept, not shown
            if (IsAvatarKey(key)) return _menu._org.AvatarIndexOf(key) >= 0;
            if (IsFavItemKey(key))
            {
                _menu._favs.EnsureFresh();   // (the favourites were not read before the Favourites page was opened)
                return _menu._favs.FavOpensPage(_menu._favs.FavIndexOf(key));
            }
            if (_menu._org.IsGroupKey(key))
            {
                _menu._favs.EnsureFresh();   // (the groups of favourites are arranged when the favourites are read)
                int group = _menu._org.FindGroupKey(key);
                return group >= 0 && !(_menu._org._avByHierarchy && _menu._org._groupColl[group] == CollAvatar);   // (the avatar's own folders replace the groups)
            }
            if (key == KeyProps) return _menu._propHost._registry.OrderCount > 0;
            if (IsPropKey(key)) return FindPropKey(key) >= 0;
            if (IsPropSliderKey(key)) return FindPropSlider(key) >= 0;
            return key.Length > 0;
        }

        // The favourite shown in the j-th place of the row (the favourites whose submenu exists right now), -1 when there are fewer.
        internal int FavAt(int j)
        {
            int n = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++)
            {
                if (!FavAvailable(_bookmarks.Keys[i])) continue;
                if (n == j) return i;
                n++;
            }
            return -1;
        }

        internal int FavMaskNow()
        {
            int mask = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++) if (FavAvailable(_bookmarks.Keys[i])) mask = mask | (1 << i);
            return mask | (_bookmarks.Count << 16);
        }

        internal int FavShownCount()
        {
            int n = 0;
            for (int i = 0, iEnd = _bookmarks.Count; i < iEnd; i++) if (FavAvailable(_bookmarks.Keys[i])) n++;
            return n;
        }

        internal int FavIndex(string key)
        {
            return _bookmarks.IndexOf(key);
        }

        // A favourite's key as its path of identifiers, e.g. ["options","snap-sliders"] or ["prop","UUID","menu-id","0"].
        internal string PathText(string key)
        {
            string r = "[\"";
            for (int i = 0; i < key.Length; i++)
            {
                if (key[i] == '/' || key[i] == '|') r = r + "\",\"";
                else r = r + key[i];
            }
            return r + "\"]";
        }

        // The translation key of the name of one of our own pages, -1 for an Avatar or a prop page (their names are literal).
        internal int KeyTextKey(string key)
        {
            if (key == KeyMain) return T_Freehand;
            if (key == KeyProps) return T_Props;
            if (key == KeyOptions) return T_Options;
            if (key == KeyShortcuts) return T_Shortcuts;
            if (key == KeyAvatars) return T_Avatar;
            if (key == KeyTextSize) return T_TextSize;
            if (key == KeyTextSizeDesktop) return T_TextSizeDesktop;
            if (key == KeyAppearance) return T_Appearance;
            if (key == KeyShare) return T_ShareMenu;
            if (key == KeyAlyx) return T_HoldClick;
            if (key == KeyBackground) return T_Background;
            if (key == KeyMenuBackground) return T_MenuBackground;
            if (key == KeyShadow) return T_Shadow;
            if (key == KeyBright) return T_Brightness;
            if (key == KeyTextColor) return T_TextColor;
            if (key == KeySnap) return T_Snap;
            if (key == KeyBookmarks) return T_Lock;
            if (key == KeyLanguage) return T_Language;
            if (key == KeyContentLanguage) return T_ContentLang;
            if (key == KeyDebug) return T_Debug;
            if (key == KeyFavPaths) return T_FavPaths;
            if (key == KeyColorTest) return T_ColorPicker;
            if (key == KeyFavEdit) return T_EditMode;
            if (key == KeyFavOrder) return T_FavOrder;
            if (key == KeyFavRemove) return T_FavRemove;
            return -1;
        }

        internal string FavName(string key)
        {
            int tk = KeyTextKey(key);
            if (tk >= 0) return _menu._translations.T(tk);
            if (IsPropSliderKey(key))
            {
                int at = FindPropSlider(key);
                return at >= 0 ? _menu._propHost._registry.Label[at] : "";
            }
            if (IsAvatarKey(key)) return _menu._org.AvatarNameOf(key);
            if (key.Length > 4 && _menu._org.KeyColl(key) == CollFavourites)
            {
                int ff = _menu._favs.FavIndexOf(key);   // the slider / options page of a setting favourite is titled with the setting
                return ff >= 0 ? _menu._favs._shTitle[ff] : "";
            }
            if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                return fg >= 0 ? _menu._strings.Join(IconFolder, Clean(_menu._org.GroupName(fg), MaxChars)) : "";   // the folder icon marks a group, in its title and in the row of favourites
            }
            int propIndex = FindPropKey(key);
            return propIndex >= 0 ? _menu._propHost._registry.Title[propIndex] : "";
        }

        internal int FavLang(string key)
        {
            if (key == KeyMain) return _menu._translations.Lang;
            if (IsPropSliderKey(key))
            {
                int at = FindPropSlider(key);
                return at >= 0 ? _menu._propHost._registry.LabelLang[at] : LangEn;
            }
            if (IsPropKey(key))
            {
                int propIndex = FindPropKey(key);
                return propIndex >= 0 ? _menu._propHost._registry.TitleLang[propIndex] : LangEn;
            }
            return _menu._translations.Lang;
        }

        // The text of the star (a filled one for a favourite) or of a place of the row; "" = nothing there.
        internal string FavLabel(int hand, int slot)
        {
            if (slot == SlotTitle)
            {
                string tk = PageKey(hand);
                if (_menu._nav.PageKind(hand) == KindMain) return _menu._settings._options.RootTitle == 1 ? _menu._translations.T(T_FreehandMenu) : "";   // the main menu is named too (Options > Show root menu title)
                return tk.Length == 0 ? "" : FavName(tk);
            }
            if (slot == SlotTitleOut) return Time.time < _menu._hands[hand].OutAt + OutSeconds ? _menu._hands[hand].OutText : "";
            if (slot == SlotClose) return _menu._settings._options.CloseButton == 1 ? "\ue5cd" : "";   // the Material Icons "close" (x)
            if (_menu._settings._options.LockBookmarks != 0 && (slot == SlotStar || slot == SlotLeft || slot == SlotRight)) return "";   // locked: the favourites cannot be edited
            if (slot == SlotStar)
            {
                string key = PageKey(hand);
                if (key.Length == 0) return "";
                return FavIndex(key) >= 0 ? "" : "";
            }
            if (slot == SlotLeft || slot == SlotRight)
            {
                string pk = PageKey(hand);
                if (pk.Length == 0 || FavIndex(pk) < 0 || FavShownCount() < 2) return "";
                return slot == SlotLeft ? "" : "";
            }
            if (_menu._settings._options.LockBookmarks == 2) return "";   // Bookmarks: Hidden, the bar is not shown at all
            int bookmark = FavAt(slot - SlotFav0);
            if (bookmark < 0) return "";
            return FavName(_bookmarks.Keys[bookmark]);   // the current one is drawn as a negative image (UI/Widgets/FreehandPlates.cs)
        }

        // The favourite this page's favourite would swap places with when a triangle is clicked, -1 when it is at that end of the row (the row does not cycle).
        internal int ArrowTarget(int hand, int slot)
        {
            int cur = FavIndex(PageKey(hand));
            if (cur < 0) return -1;
            int jc = -1;
            for (int j = 0; j < MaxFavs; j++)
            {
                int bookmark = FavAt(j);
                if (bookmark < 0) break;
                if (bookmark == cur) jc = j;
            }
            if (jc < 0) return -1;
            int dir = slot == SlotLeft ? -1 : 1;
            if (_menu._layout.Flip(hand)) dir = -dir;   // the row is mirrored with the menu
            int t = jc + dir;
            return t >= 0 ? FavAt(t) : -1;
        }

        internal void MoveFav(int hand, int slot)
        {
            int to = ArrowTarget(hand, slot);
            int from = FavIndex(PageKey(hand));
            if (to < 0 || from < 0) return;
            _bookmarks.Swap(from, to);
            _menu._settingsFile.SettingsChanged();
        }

        internal bool IsFavSlot(int slot)
        {
            return slot >= SlotFav0 && slot < SlotFav0 + MaxFavs;
        }

        internal string FavLabelAt(int hand, int j)
        {
            return FavLabel(hand, SlotFav0 + j);
        }

        // The favourite at index i leaves the list (the others close up).
        internal void RemoveFavAt(int i)
        {
            _bookmarks.RemoveAt(i);
        }

        internal void ToggleFav(int hand)
        {
            string key = PageKey(hand);
            if (key.Length == 0) return;
            int at = FavIndex(key);
            if (at >= 0) RemoveFavAt(at);
            else _bookmarks.Add(key);
            _menu._settingsFile.SettingsChanged();
        }

        // Switches directly to a favourite: its < Back goes where this page's < Back is (the centre on the main page), and goes back to the main page.
        internal void JumpToFav(int hand, int bookmark)
        {
            string key = _bookmarks.Keys[bookmark];
            if (IsPropKey(key) && FindPropKey(key) < 0) return;   // the prop of this favourite is not registered right now (it left, or has not announced itself yet): nothing to open
            if (IsPropSliderKey(key) && FindPropSlider(key) < 0) return;
            float anchorX = 0f;
            float anchorY = 0f;
            if (_menu._hands[hand].Depth > 0)
            {
                anchorX = _menu._nav._backX[hand * MaxDepth + _menu._hands[hand].Depth];
                anchorY = _menu._nav._backY[hand * MaxDepth + _menu._hands[hand].Depth];
            }
            _menu._hands[hand].Depth = 0;
            if (key == KeyMain)
            {
                _menu._nav.NewPage(hand);
                return;
            }
            PushAncestors(hand, key, anchorX, anchorY);   // so that < Back leads to the parent of the page, not to the main menu
            if (key == KeyProps) _menu._nav.OpenPageAt(hand, KindProps, -1, anchorX, anchorY);
            else if (key == KeyOptions) _menu._nav.OpenPageAt(hand, KindOptions, -1, anchorX, anchorY);
            else if (key == KeyShortcuts) _menu._nav.OpenPageAt(hand, KindShortcuts, -1, anchorX, anchorY);
            else if (key == KeyTextSize) _menu._nav.OpenPageAt(hand, KindTextSize, -1, anchorX, anchorY);
            else if (key == KeyTextSizeDesktop) _menu._nav.OpenPageAt(hand, KindTextSizeDesktop, -1, anchorX, anchorY);
            else if (key == KeyAppearance) _menu._nav.OpenPageAt(hand, KindAppearance, -1, anchorX, anchorY);
            else if (key == KeyShare) _menu._nav.OpenPageAt(hand, KindShare, -1, anchorX, anchorY);
            else if (key == KeyAlyx) _menu._nav.OpenPageAt(hand, KindAlyx, -1, anchorX, anchorY);
            else if (key == KeyBackground) _menu._nav.OpenPageAt(hand, KindBgSlider, -1, anchorX, anchorY);
            else if (key == KeyMenuBackground) _menu._nav.OpenPageAt(hand, KindMenuBgSlider, -1, anchorX, anchorY);
            else if (key == KeyShadow) _menu._nav.OpenPageAt(hand, KindShadowSlider, -1, anchorX, anchorY);
            else if (key == KeyBright) _menu._nav.OpenPageAt(hand, KindBrightSlider, -1, anchorX, anchorY);
            else if (key == KeyTextColor) _menu._nav.OpenPageAt(hand, KindTextColor, -1, anchorX, anchorY);
            else if (key == KeySnap) _menu._nav.OpenPageAt(hand, KindSnap, -1, anchorX, anchorY);
            else if (key == KeyBookmarks) _menu._nav.OpenPageAt(hand, KindBookmarks, -1, anchorX, anchorY);
            else if (key == KeyLanguage) _menu._nav.OpenPageAt(hand, KindLanguage, -1, anchorX, anchorY);
            else if (key == KeyContentLanguage) _menu._nav.OpenPageAt(hand, KindContentLanguage, -1, anchorX, anchorY);
            else if (key == KeyDebug) _menu._nav.OpenPageAt(hand, KindDebug, -1, anchorX, anchorY);
            else if (key == KeyFavPaths) _menu._nav.OpenPageAt(hand, KindFavPaths, -1, anchorX, anchorY);
            else if (key == KeyColorTest) _menu._nav.OpenPageAt(hand, KindColorTest, -1, anchorX, anchorY);
            else if (key == KeyFavEdit) _menu._nav.OpenPageAt(hand, KindFavEdit, -1, anchorX, anchorY);
            else if (key == KeyFavOrder) _menu._org.OpenFavOrder(hand, anchorX, anchorY);
            else if (key == KeyFavRemove) _menu._nav.OpenPageAt(hand, KindFavRemove, -1, anchorX, anchorY);
            else if (key == KeyAvatars)
            {
                _menu._avatarRows.LoadItems();
                _menu._nav.OpenPageAt(hand, KindAvatar, -1, anchorX, anchorY);
            }
            else if (IsFavItemKey(key))
            {
                // the slider page or the values page of a favourite (like the Favourites page opens them: no Avatar index, the page is found by the key)
                _menu._favs.ReadShortcuts(true);
                int favIndex = _menu._favs.FavIndexOf(key);
                if (!_menu._favs.FavOpensPage(favIndex)) return;
                _menu._nav.PushPage(hand, _menu._favs._shKind[favIndex] == FreehandFavouritesRows.FavSlider ? KindSlider : KindChoice, -1, key, anchorX, anchorY);
            }
            else if (IsAvatarKey(key))
            {
                _menu._avatarRows.LoadItems();
                int avatarIndex = _menu._org.AvatarIndexOf(key);
                if (avatarIndex < 0 || _menu._avatarRows._avAll[avatarIndex] == null) return;
                HVRVixxyMenuItem target = _menu._avatarRows._avAll[avatarIndex];
                _menu._nav.PushPage(hand, FreehandVixxy.IsFolder(target) ? KindFolder : FreehandVixxy.IsSlider(target) ? KindSlider : KindChoice, avatarIndex, key, anchorX, anchorY);
            }
            else if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                if (fg >= 0) _menu._nav.OpenPageAt(hand, KindGroup, fg, anchorX, anchorY);
            }
            else if (IsPropSliderKey(key)) _menu._nav.PushPage(hand, KindPropSlider, FindPropSlider(key) / MaxItems, key, anchorX, anchorY);
            else _menu._nav.OpenPageAt(hand, KindProp, FindPropKey(key), anchorX, anchorY);
        }

        // The pages above the page of a bookmark (Options for Snap sliders, the Props list and the parent sub-menus for a prop's sub-menu...), pushed under it with their < Back at the same place,
        // so that < Back on the page opened from the bookmarks bar goes to its parent like when it was opened by hand.
        internal void PushAncestors(int hand, string key, float anchorX, float anchorY)
        {
            if (key == KeyTextSize || key == KeyTextSizeDesktop || key == KeyBackground || key == KeyMenuBackground || key == KeyShadow || key == KeyBright || key == KeyTextColor)
            {
                _menu._nav.PushPage(hand, KindOptions, -1, "", anchorX, anchorY);
                _menu._nav.PushPage(hand, KindAppearance, -1, "", anchorX, anchorY);
            }
            else if (key == KeyAppearance || key == KeyShare || key == KeyAlyx || key == KeySnap || key == KeyBookmarks || key == KeyDebug || key == KeyContentLanguage) _menu._nav.PushPage(hand, KindOptions, -1, "", anchorX, anchorY);
            else if (key == KeyFavEdit) _menu._nav.PushPage(hand, KindShortcuts, -1, "", anchorX, anchorY);
            else if (key == KeyFavOrder || key == KeyFavRemove)
            {
                _menu._nav.PushPage(hand, KindShortcuts, -1, "", anchorX, anchorY);
                _menu._nav.PushPage(hand, KindFavEdit, -1, "", anchorX, anchorY);
            }
            else if (key == KeyFavPaths || key == KeyColorTest || key == KeyLanguage)
            {
                _menu._nav.PushPage(hand, KindOptions, -1, "", anchorX, anchorY);
                _menu._nav.PushPage(hand, KindDebug, -1, "", anchorX, anchorY);
            }
            else if (IsFavItemKey(key)) _menu._nav.PushPage(hand, KindShortcuts, -1, "", anchorX, anchorY);   // its parent is the Favourites page
            else if (IsAvatarKey(key))
            {
                _menu._avatarRows.LoadItems();
                _menu._nav.PushPage(hand, KindAvatar, -1, "", anchorX, anchorY);
                int at = _menu._org.AvatarIndexOf(key);
                if (at >= 0) PushFolders(hand, _menu._org._avParent[at], 0, anchorX, anchorY);
            }
            else if (_menu._org.IsGroupKey(key))
            {
                int fg = _menu._org.FindGroupKey(key);
                if (fg >= 0) _menu._nav.PushPage(hand, _menu._org._groupColl[fg] == CollFavourites ? KindShortcuts : KindAvatar, -1, "", anchorX, anchorY);
            }
            else if (key != KeyProps && key != KeyOptions && key != KeyShortcuts && key != KeyAvatars)
            {
                bool slider = IsPropSliderKey(key);
                int sliderAt = slider ? FindPropSlider(key) : -1;
                int propIndex = slider ? (sliderAt < 0 ? -1 : sliderAt / MaxItems) : FindPropKey(key);
                if (propIndex < 0) return;
                int[] chain = new int[MaxDepth];
                int n = 0;
                int c = propIndex;
                while (c >= MaxProps && n < MaxDepth - 2)
                {
                    int parent = ParentSub(c);
                    if (parent < 0) break;
                    chain[n++] = parent;
                    c = parent;
                }
                _menu._nav.PushPage(hand, KindProps, -1, "", anchorX, anchorY);
                for (int i = n - 1; i >= 0; i--) _menu._nav.PushPage(hand, KindProp, chain[i], "", anchorX, anchorY);
                if (slider) _menu._nav.PushPage(hand, KindProp, propIndex, "", anchorX, anchorY);   // the menu that holds the item
            }
        }

        // The folders of the avatar down to `folder` (outermost first).
        private void PushFolders(int hand, int folder, int depth, float anchorX, float anchorY)
        {
            if (folder < 0 || depth >= MaxDepth) return;
            PushFolders(hand, _menu._org._avParent[folder], depth + 1, anchorX, anchorY);
            _menu._nav.PushPage(hand, KindFolder, folder, _menu._org._avIdKey[folder], anchorX, anchorY);
        }

        // The menu of a prop that has the item opening the nested sub-menu in place `sub`, -1 when none (the prop changed its menu).
        internal int ParentSub(int sub)
        {
            int owner = _menu._propHost._registry.Owner[sub];
            for (int c = 0; c < Regs; c++)
            {
                if (_menu._propHost._registry.Prop[c] == null || _menu._propHost._registry.Owner[c] != owner || c == sub) continue;
                for (int j = 0; j < _menu._propHost._registry.Count[c] && j < MaxItems; j++)
                    if ((_menu._propHost._registry.Flags[c * MaxItems + j] & FlagSub) != 0 && _menu._propHost._registry.ItemId[c * MaxItems + j] == _menu._propHost._registry.SubmenuId[sub]) return c;
            }
            return -1;
        }

        internal const float FavMoveSeconds = 0.05f;   // the bookmarks bar goes up in this time when the page needs room

        // Every frame: eases the bookmarks bar towards its height (an ease-out cubic), moving the places of its labels.
        internal void AnimateFavBar(int hand)
        {
            if (_menu._hands[hand].BarYShown == _menu._hands[hand].BarY) return;
            float progress = Mathf.Clamp01((Time.time - _menu._hands[hand].BarT) / FavMoveSeconds);
            float y = progress >= 1f ? _menu._hands[hand].BarY : Mathf.Lerp(_menu._hands[hand].BarFrom, _menu._hands[hand].BarY, _menu._nav.EaseOutCubic(progress));
            float d = y - _menu._hands[hand].BarYShown;
            _menu._hands[hand].BarYShown = y;
            int slotBase = hand * Slots;
            for (int j = 0; j < MaxFavs; j++)
            {
                int i = slotBase + SlotFav0 + j;
                _menu._layout._offsetY[i] += d;
                _menu._layout._pos[i] = _menu._layout.PosAt(hand, _menu._layout._offsetX[i], _menu._layout._offsetY[i]);
            }
            _menu._hands[hand].NetDirty = 1;
        }

        // ---- hooks used by the rest of the menu ----

        // A click on the star, on a triangle or on a favourite of the row. Returns false when the slot is none of those.
        internal bool ActivateFavSlot(int hand, int slot)
        {
            if (slot == SlotClose)
            {
                _menu._router.Click(hand, slot);
                _menu._controls.ForceMenu(hand, 2);   // closes like the thumbstick: the page stack is kept, so the menu reopens on this page
                return true;
            }
            if (slot == SlotStar)
            {
                _menu._router.Click(hand, slot);
                ToggleFav(hand);
                return true;
            }
            if (slot == SlotLeft || slot == SlotRight)
            {
                if (ArrowTarget(hand, slot) < 0) return true;   // cannot move: not clickable (no sound, nothing happens)
                _menu._router.Click(hand, slot);
                MoveFav(hand, slot);
                return true;
            }
            if (IsFavSlot(slot))
            {
                int bookmark = FavAt(slot - SlotFav0);
                _menu._router.Click(hand, slot);
                if (bookmark >= 0) JumpToFav(hand, bookmark);
                return true;
            }
            return false;
        }

        // ---- the "Remove favourites" page (Favourites > Edit mode > Remove favourites): each favourite with a Remove button ----

        internal int FavRemoveCount()
        {
            return _menu._favs._shCount > 0 ? Mathf.Min(_menu._favs._shCount, MaxItems) : 1;
        }

        internal string FavRemoveLabel(int i)
        {
            return _menu._favs._shCount == 0 ? _menu._translations.T(T_None) : _menu._favs._shTitle[i];
        }

        internal string FavRemoveValue()
        {
            return _menu._favs._shCount > 0 ? _menu._translations.T(T_Remove) : "";
        }

        internal int FavRemoveFlags()
        {
            return _menu._favs._shCount == 0 ? FlagCenter | FlagNoClick : 0;   // "None" only shows something
        }

        // Remove: Basis takes the favourite out of its list; the page stays open with the others.
        internal bool ActivateFavRemove(int hand, int slot)
        {
            if (slot < _menu._favs._shCount)
            {
                try
                {
                    bool ok = FreehandSettingFavourites.Remove(slot);
                    BasisDebug.Log("[FreehandMenu] favourite " + _menu._favs._shKey[slot] + (ok ? " removed" : " not removed"), BasisDebug.LogTag.Avatar);
                }
                catch (Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be removed: " + e.Message, BasisDebug.LogTag.Avatar); }
                _menu._favs.ReadShortcuts(true);
                _menu._org.AvatarRowsChanged();
                _menu._layout.Layout(hand);
            }
            return true;
        }

        // ---- the "Favourite paths" page (Options > Debug > Favourite paths): the technical path of each favourite, one per line, with a Delete button ----

        internal int FavPathsCount()
        {
            return _bookmarks.Count > 0 ? _bookmarks.Count : 1;
        }

        internal string FavPathsLabel(int i)
        {
            return _bookmarks.Count == 0 ? _menu._translations.T(T_None) : PathText(_bookmarks.Keys[i]);   // the technical path of the favourite
        }

        internal string FavPathsValue()
        {
            return _bookmarks.Count > 0 ? _menu._translations.T(T_Delete) : "";
        }

        internal int FavPathsLang()
        {
            return LangEn;   // technical text: Latin
        }

        internal int FavPathsFlags()
        {
            return _bookmarks.Count == 0 ? FlagCenter | FlagNoClick : 0;   // "None" only shows something; the other rows have a Delete button
        }

        // Delete: this favourite is removed from the list (the others close up). Returns true (the page stays open).
        internal bool ActivateFavPaths(int hand, int slot)
        {
            if (slot < _bookmarks.Count)
            {
                RemoveFavAt(slot);
                _menu._settingsFile.SettingsChanged();
                _menu._layout.Layout(hand);
            }
            return true;
        }
    }
}
