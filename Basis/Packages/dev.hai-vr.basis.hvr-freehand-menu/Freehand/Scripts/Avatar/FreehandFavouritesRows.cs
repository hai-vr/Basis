// Favourites (called Shortcuts in the code): the page that lists the settings the player put among the Basis "setting favourites" (Basis/FreehandSettingFavourites.cs) and
// changes them. Four kinds: a toggle (ON / OFF, flips in place), a slider (its value text, which Basis formats with its unit; the row opens the slider page), a choice (two options: flips like a
// toggle and shows the chosen one; three or more: opens a page of the options with the empty / filled circle, like the other choice pages) and a button (centred; a button that looks like a reset
// button, by its setting key or title, needs two clicks: the first one shows "Are you sure?"). The menu's own favourited sub-menus are called Bookmarks.
// With no favourites the page shows "None". The rows, the edit mode (reordering) and the groups are the ones of the Avatar page (Avatar/FreehandAvatarRows.cs, Avatar/FreehandAvatarOrganisation.cs).
//
// The menu holds it as _favs.

using System;
using UnityEngine;
using static HVR.Freehand.Internal.FreehandSlots;
using static HVR.Freehand.Internal.FreehandAvatarOrganisation;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandFavouritesRows
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandFavouritesRows(FreehandMenuCore menu)
        {
            _menu = menu;
        }


        internal const int ShMax = 32;                  // BasisSettingFavourites.MaxFavourites
        internal const int FavToggle = 0;               // FreehandSettingFavourites.Toggle, Slider, Choice, Button
        internal const int FavSlider = 1;
        internal const int FavChoice = 2;
        internal const int FavButton = 3;

        // ---- State (a copy of the favourites in the order of Basis, read again when Basis' version of the list changes) ----
        internal int _shCount;                      // how many favourites there are
        internal int _shVersion;                    // Basis' version of the list when they were read
        internal string[] _shKey;                   // the identifier of each ("fav|" + setting key); the index is Basis' index
        internal string[] _shTitle;
        internal byte[] _shOn;
        internal byte[] _shKind;                    // FavToggle / FavSlider / FavChoice / FavButton
        internal string[] _shValue;                 // a slider: its value text; a choice: the label of the chosen option
        internal int[] _shSelected;                 // a choice: the chosen option (-1 none)
        internal int[] _shOptionCount;              // a choice: how many options
        internal byte[] _shPercent;                 // a slider whose range is shown as 0% to 100% (only those get the Snap sliders setting)
        internal byte[] _shReset;                   // a button that looks like a reset button: it asks "Are you sure?" first
        internal int _favArmHand = -1;              // the hand whose click armed a reset button (the next click on the same one presses it), -1 none
        internal string _favArmKey = "";

        // Called from Start.
        internal void InitShortcuts()
        {
            _shKey = new string[ShMax];
            _shTitle = new string[ShMax];
            _shOn = new byte[ShMax];
            _shKind = new byte[ShMax];
            _shValue = new string[ShMax];
            _shSelected = new int[ShMax];
            _shOptionCount = new int[ShMax];
            _shPercent = new byte[ShMax];
            _shReset = new byte[ShMax];
            _shVersion = -1;
            for (int i = 0; i < ShMax; i++)
            {
                _shKey[i] = "";
                _shTitle[i] = "";
                _shValue[i] = "";
                _shSelected[i] = -1;
            }
        }

        // The index of a favourite by its identifier, -1 when Basis does not have it (any more).
        internal int FavIndexOf(string key)
        {
            for (int i = 0; i < _shCount; i++) if (_shKey[i] == key) return i;
            return -1;
        }

        private float _shCheckAt;

        // The favourites read and up to date (every half second at most), for what needs them before the Favourites page was ever opened: the bookmarks bar, which shows a bookmark of a favourite
        // or of a group of favourites only when it exists.
        internal void EnsureFresh()
        {
            if (_shVersion != -1 && Time.time < _shCheckAt) return;
            _shCheckAt = Time.time + 0.5f;
            int ver;
            try { ver = FreehandSettingFavourites.GetVersion(); }
            catch (Exception) { return; }
            if (ver != _shVersion) ReadShortcuts(true);
        }

        // True when the favourite opens a page of its own (a slider, or a choice of three or more values); a toggle flips in place.
        internal bool FavOpensPage(int favIndex)
        {
            return favIndex >= 0 && (_shKind[favIndex] == FavSlider || (_shKind[favIndex] == FavChoice && _shOptionCount[favIndex] >= 3));
        }

        // Reads the favourites (when Basis says they changed, or when `force`) and brings the arrangement in line with them.
        internal void ReadShortcuts(bool force)
        {
            int count;
            int ver = 0;
            try
            {
                ver = FreehandSettingFavourites.GetVersion();
                if (!force && ver == _shVersion)
                {
                    RefreshFavValues();   // (the values of sliders and choices change without the list changing)
                    return;
                }
                count = FreehandSettingFavourites.GetCount();
                if (count > ShMax) count = ShMax;
                for (int i = 0; i < count; i++)
                {
                    _shKey[i] = FavItemPrefix + FreehandSettingFavourites.GetKey(i);
                    _shTitle[i] = Clean(FreehandSettingFavourites.GetTitle(i), MaxChars);
                    ReadFavStatic(i);
                    ReadFavState(i);
                }
            }
            catch (Exception e)
            {
                BasisDebug.LogOnce("[FreehandMenu] The setting favourites could not be read: " + e.Message, BasisDebug.LogTag.Avatar);
                count = 0;
            }
            _shVersion = ver;
            _shCount = count;
            _menu._org.SyncOrg(CollFavourites);
        }

        // What does not change while the list stays the same: the kind, whether a slider is a 0% to 100% one, whether a button is a reset button.
        internal void ReadFavStatic(int i)
        {
            int kind = FreehandSettingFavourites.GetKind(i);
            _shKind[i] = (byte)(kind < 0 ? 0 : kind);
            _shPercent[i] = 0;
            _shReset[i] = 0;
            if (kind == FavSlider)
            {
                // Basis writes a percentage slider as "NN%" and the others with their unit ("12.5 m", "90°"): the snap points mean something only for a range that reads 0% to 100%
                string lo = FreehandSettingFavourites.FormatValue(i, FreehandSettingFavourites.GetMin(i));
                string hi = FreehandSettingFavourites.FormatValue(i, FreehandSettingFavourites.GetMax(i));
                _shPercent[i] = lo == "0%" && hi == "100%" ? (byte)1 : (byte)0;
            }
            else if (kind == FavButton)
            {
                string k = _shKey[i].ToLower();
                string t = _shTitle[i].ToLower();
                _shReset[i] = k.IndexOf("reset") >= 0 || t.IndexOf("reset") >= 0 ? (byte)1 : (byte)0;
            }
        }

        // What changes: ON / OFF, the value text of a slider, the chosen option of a choice.
        internal void ReadFavState(int i)
        {
            int kind = _shKind[i];
            _shOn[i] = 0;
            _shValue[i] = "";
            _shSelected[i] = -1;
            _shOptionCount[i] = 0;
            if (kind == FavSlider) _shValue[i] = Clean(FreehandSettingFavourites.GetValueText(i), MaxChars);
            else if (kind == FavChoice)
            {
                int n = FreehandSettingFavourites.GetOptionCount(i);
                int sel = FreehandSettingFavourites.GetSelected(i);
                _shOptionCount[i] = n;
                _shSelected[i] = sel;
                if (sel >= 0 && sel < n) _shValue[i] = Clean(FreehandSettingFavourites.GetOptionLabel(i, sel), MaxChars);
            }
            else if (kind == FavToggle) _shOn[i] = FreehandSettingFavourites.IsOn(i) ? (byte)1 : (byte)0;
        }

        internal void RefreshFavValues()
        {
            try
            {
                for (int i = 0; i < _shCount; i++) ReadFavState(i);
            }
            catch (Exception e) { BasisDebug.LogOnce("[FreehandMenu] The setting favourites could not be read: " + e.Message, BasisDebug.LogTag.Avatar); }
        }

        // The favourite shown by the slider / choice page of the hand, -1 when the page is not one of a favourite.
        internal int FavPageIndex(int hand)
        {
            int kind = _menu._nav.PageKind(hand);
            if (kind != KindSlider && kind != KindChoice) return -1;
            string key = _menu._nav._pageKey[hand * MaxDepth + _menu._hands[hand].Depth];
            if (key.Length < 5 || _menu._org.KeyColl(key) != CollFavourites) return -1;
            if (_shVersion == -1) ReadShortcuts(true);
            return FavIndexOf(key);
        }

        internal float FavFraction(int favIndex)
        {
            return Mathf.Clamp01(FreehandSettingFavourites.GetNormalized(favIndex));
        }

        // The text of the slider page of a favourite: its value as Basis formats it (with its unit), or, while dragging, the value under the aim.
        internal string FavSliderText(int hand, int favIndex)
        {
            if (_menu._input[hand].Drag != 1) return _shValue[favIndex];
            float lo = FreehandSettingFavourites.GetMin(favIndex);
            float hi = FreehandSettingFavourites.GetMax(favIndex);
            return Clean(FreehandSettingFavourites.FormatValue(favIndex, lo + _menu._input[hand].DragFrac * (hi - lo)), MaxChars);
        }

        // True when the reset button of this row was clicked once ("Are you sure?" is shown).
        internal bool FavArmed(int hand, string key)
        {
            return _favArmHand == hand && _favArmKey == key;
        }

        internal void FavDisarm(int hand)
        {
            if (_favArmHand == hand)
            {
                _favArmHand = -1;
                _favArmKey = "";
            }
        }

        // A click on a favourite row. Returns true (the page stays open).
        internal bool ActivateFavourite(int hand, int slot)
        {
            string key = _menu._avatarRows._avKey[hand * MaxRows + slot];
            int favIndex = FavIndexOf(key);
            if (favIndex < 0) return true;
            if (_favArmHand == hand && _favArmKey != key) FavDisarm(hand);   // another row was clicked: "Are you sure?" is gone
            int kind = _shKind[favIndex];
            if (kind == FavSlider)
            {
                _menu._nav.OpenItemPage(hand, KindSlider, -1, key, slot);   // the slider page: value, line and disc
                return true;
            }
            if (kind == FavChoice && _shOptionCount[favIndex] >= 3)
            {
                _menu._nav.OpenItemPage(hand, KindChoice, -1, key, slot);   // the options page
                return true;
            }
            if (kind == FavButton && _shReset[favIndex] == 1 && !FavArmed(hand, key))
            {
                _favArmHand = hand;   // first click on a reset button: "Are you sure?"
                _favArmKey = key;
                _menu._avatarRows.RefreshRows(hand);
                return true;
            }
            FavDisarm(hand);
            try
            {
                bool ok;
                if (kind == FavButton) ok = FreehandSettingFavourites.Press(favIndex);
                else if (kind == FavChoice) ok = _shOptionCount[favIndex] == 2 && FreehandSettingFavourites.Select(favIndex, _shSelected[favIndex] == 0 ? 1 : 0);   // two options: a toggle
                else ok = FreehandSettingFavourites.SetOn(favIndex, _shOn[favIndex] == 0);
                BasisDebug.Log("[FreehandMenu] favourite " + _shKey[favIndex] + (ok ? " set" : " refused"), BasisDebug.LogTag.Avatar);
            }
            catch (Exception e) { BasisDebug.Log("[FreehandMenu] The favourite could not be set: " + e.Message, BasisDebug.LogTag.Avatar); }
            ReadShortcuts(true);
            _menu._avatarRows.RefreshRows(hand);
            return true;
        }
    }
}
