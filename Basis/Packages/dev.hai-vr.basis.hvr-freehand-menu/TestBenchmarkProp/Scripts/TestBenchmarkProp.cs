using System.Collections.Generic;
using HVR.Freehand;
using UnityEngine;

namespace HaiVr
{
    // A test and benchmark client of the Freehand menu (it exercises every layout and feature; the living documentation is prop-freehand-example), through BasisFreehandMenuShim (HVR.Freehand): the calls go directly to the menu.
    // It is a small coloured cube. It gives the menu a root menu "Colour cube" (the items show up under Props... on the menu's north-east) with FreehandMenu / FreehandItem objects (AddRoot),
    // and reacts to the items: Red / Green / Blue / Reset colour the cube, Spin toggles its rotation, Layout cycles the eight layouts, "More..." / "Fewer..." adds / removes five items
    // (the menu tree is given again with AddRoot, which replaces the previous one).
    // The shim gives the menus to the Freehand menu by itself, also when the menu appears or restarts; interactions reach the items' listeners (OnPress) when Update calls PumpEvents; Stop on disable and destroy.
    // Labels are localization keys (the id is the key unless a key is given): the texts come from AddLocalization (English is the fallback language), never from the items.
    [Cilboxable]   // the Basis build hook only turns scripts with this attribute into Cilbox scripts; without it the client gets a missing script and Start never runs
    public class TestBenchmarkProp : MonoBehaviour
    {
        private const string PropUuid = "5d1a0c3e-7b42-4f0a-9c6e-2f8b1d4a6e90";   // the stable UUID of this prop (never changes)
        private const string RootId = "colour-cube";                              // the stable identifier of the root menu

        private BasisFreehandMenuShim _fh;
        private bool _more;
        private float _nextClock;
        private bool _spin;
        private int _layout;
        private int _colour;                 // 0 white, 1 red, 2 green, 3 blue, 4 yellow, 5 cyan, 6 magenta
        private Transform _cube;
        private Material _mat;

        // The state (colour, spin, layout, "More...") is not saved: a prop script that runs in Cilbox may not use PlayerPrefs (persistence is BasisSaveShim only).
        // It is not shared with the other players either: each player sees their own cube.

        private static readonly FreehandLayout[] Layouts =
        {
            FreehandLayout.Vertical, FreehandLayout.Settings, FreehandLayout.Horizontal, FreehandLayout.RadialClockwise,
            FreehandLayout.Cardinal, FreehandLayout.RadialUpDown, FreehandLayout.Vertical, FreehandLayout.Settings
        };

        private static readonly string[] LayoutNames = { "vertical", "settings", "horizontal", "radial", "cardinal", "updown", "vertical, Up", "settings, Up" };

        private void Start()
        {
            // the script sits on a child of the prop's root and the cube is its sibling
            Transform root = transform.parent != null ? transform.parent : transform;
            _cube = root.Find("Cube");
            if (_cube != null) _mat = _cube.GetComponent<MeshRenderer>().material;
            else Debug.LogWarning("[TestBenchmarkProp] the Cube was not found");
            _fh = new BasisFreehandMenuShim(this);
            _fh.OnIconRequested += OnIconRequested;
            AddTexts();
            ApplyColour();
            BuildMenus();
        }

        private void OnDestroy()
        {
            if (_fh != null) _fh.Stop();
            for (int i = 0; i < _icoTextures.Count; i++) { if (_icoTextures[i] != null) Destroy(_icoTextures[i]); }
        }

        private void OnDisable()
        {
            if (_fh != null) _fh.Stop();
        }

        // Stop() made the menu and the shim forget the menus: enabled again, the prop gives them again. (The first OnEnable comes before Start, which builds them.)
        private void OnEnable()
        {
            if (_fh != null) BuildMenus();
        }

        // ---- texts: localization key -> text ----

        private void AddTexts()
        {
            _fh.SetFallbackLanguage("en");
            _fh.AddLocalization("en", new Dictionary<string, string>
            {
                { RootId, "Colour cube" },
                { "heading", "Cube colour" },
                { "red", "Red" }, { "green", "Green" }, { "blue", "Blue" }, { "reset", "Reset" },
                { "spin", "Spin" }, { "layout", "Layout" }, { "more", "More..." }, { "fewer", "Fewer..." },
                { "only-left", "Left hand only" }, { "only-right", "Right hand only" }, { "only-desktop", "Desktop only" },
                { "palette", "Palette" }, { "clock", "Uptime" },
                { "extra-1", "Extra 1" }, { "extra-2", "Extra 2" }, { "extra-3", "Extra 3" }, { "extra-4", "Extra 4" }, { "extra-5", "Extra 5" },
                { "pal-yellow", "Yellow" }, { "cool", "Cool colours" }, { "sides", "Center and sides" }, { "crowded", "Crowded radial" },
                { "pal-cyan", "Cyan" }, { "pal-magenta", "Magenta" }, { "ico-cyan", "Cyan" }, { "ico-magenta", "Magenta" },
                { "s-top", "Top item" }, { "s-bottom", "Bottom item" }, { "s-l1", "Left side, first" }, { "s-l2", "Left" }, { "s-r1", "Right side, long text" },
                { "crowd-0", "Increase brightness" }, { "crowd-1", "Decrease brightness" }, { "crowd-2", "Toggle the whole thing" }, { "crowd-3", "Reset everything now" },
                { "crowd-4", "Previous preset" }, { "crowd-5", "Next preset" }, { "crowd-6", "Save as new preset" }, { "crowd-7", "Load default preset" }, { "crowd-8", "Short" }
            });
            _fh.AddLocalization("ja", new Dictionary<string, string> { { "clock", "稼働時間" } });
            _fh.AddLocalization("ko", new Dictionary<string, string> { { "clock", "가동 시간" } });
            _fh.AddLocalization("zh-Hant", new Dictionary<string, string> { { "clock", "運作時間" } });
            _fh.AddLocalization("zh-Hans", new Dictionary<string, string> { { "clock", "运行时间" } });
            _fh.AddLocalization("es", new Dictionary<string, string> { { "clock", "Tiempo activo" } });
            _fh.AddLocalization("de", new Dictionary<string, string> { { "clock", "Laufzeit" } });
            _fh.AddLocalization("fr", new Dictionary<string, string> { { "clock", "Durée" } });
        }

        // ---- the menus ----

        // In the "updown" layout the items go to the four lists: Red, Green, Blue up; Reset, Spin down; Layout left; More right.
        private FreehandItem Item(string id, FreehandItemList list, FreehandItemFlags flags = FreehandItemFlags.None, string value = "")
        {
            FreehandItem it = new FreehandItem(id);
            it.Flags = flags;
            it.ValueRaw = value;
            it.List = _layout == 5 ? list : FreehandItemList.Default;
            return it;
        }

        private FreehandItem ExtraItem(string id)
        {
            return Item(id, FreehandItemList.Default, FreehandItemFlags.ValueIsCaption, "caption");
        }

        private static string ColourName(int id)
        {
            string[] names = { "white", "red", "green", "blue", "yellow", "cyan", "magenta" };
            return id >= 0 && id < names.Length ? names[id] : "white";
        }

        private static string UptimeText()
        {
            return ((int)Time.time) + " s";
        }

        // The whole tree: the root menu and its nested sub-menus (held by the items). Giving it again replaces the previous one.
        private void BuildMenus()
        {
            FreehandMenu root = new FreehandMenu();
            root.Layout = Layouts[_layout];
            root.PositionHint = _layout >= 6 ? FreehandPositionHint.Up : FreehandPositionHint.Default;   // the last two entries are Vertical and Settings going up
            root.Flags = FreehandMenuFlags.Flip;
            List<FreehandItem> items = root.Items;
            // when expanded ("More..."), five extra items are at the top of the list
            if (_more)
            {
                for (int x = 1; x <= 5; x++) items.Add(ExtraItem("extra-" + x));
            }
            items.Add(Item("heading", FreehandItemList.Default, FreehandItemFlags.Centered | FreehandItemFlags.Unclickable));   // a centred item that cannot be clicked
            items.Add(Item("red", FreehandItemList.Up));
            items.Add(Item("green", FreehandItemList.Up));
            items.Add(Item("blue", FreehandItemList.Up));
            items.Add(Item("reset", FreehandItemList.Down));
            items.Add(Item("spin", FreehandItemList.Down, FreehandItemFlags.None, _spin ? "ON" : "OFF"));
            items.Add(Item("layout", FreehandItemList.Left, FreehandItemFlags.None, LayoutNames[_layout]));
            FreehandItem more = Item("more", FreehandItemList.Right);
            more.LocalizationKey = _more ? "fewer" : "more";
            items.Add(more);
            if (!_more)   // (the menu holds 16 items: these three leave room for the extra items)
            {
                items.Add(Item("only-left", FreehandItemList.Down, FreehandItemFlags.LeftHandOnly));       // only shown in the menu of the left hand
                items.Add(Item("only-right", FreehandItemList.Down, FreehandItemFlags.RightHandOnly));     // only shown in the menu of the right hand
                items.Add(Item("only-desktop", FreehandItemList.Down, FreehandItemFlags.NonHandOnly));     // only shown in desktop mode
            }
            // opens a nested sub-menu; the current colour is a caption under the label
            FreehandItem palette = Item("palette", FreehandItemList.Right, FreehandItemFlags.ValueIsCaption, ColourName(_colour));
            palette.Icon = FreehandIconRef.FromName("palette");
            palette.Submenu = BuildPalette();
            items.Add(palette);
            // The value is a live row: it is changed 2 times a second with SetValue (see Update), the tree is not given again.
            items.Add(Item("clock", FreehandItemList.Right, FreehandItemFlags.ValueIsCaption | FreehandItemFlags.Unclickable, UptimeText()));

            ListenToPress(root);
            FreehandRootMenu rootMenu = new FreehandRootMenu(PropUuid, RootId, RootId, root);
            rootMenu.HasThemeColor = true;
            rootMenu.ThemeColor = new Color(0.2f, 0.7f, 0.3f);   // thematic colour: only its chroma and hue are used (a green hover colour inside this menu)
            rootMenu.Anchor = _cube;                             // the menu draws a line to this transform when the player aims at our menu
            if (!_fh.AddRoot(rootMenu))
                Debug.LogWarning("[TestBenchmarkProp] the menu tree was refused");
        }

        // An item only raises the events it has a listener for: every item of the tree (and of its sub-menus) gets an OnPress listener, before AddRoot copies the tree.
        // (OnRelease, OnHoverStart and OnHoverEnd work the same way.)
        private void ListenToPress(FreehandMenu menu)
        {
            for (int i = 0; i < menu.Items.Count; i++)
            {
                FreehandItem it = menu.Items[i];
                it.OnPress += OnItemPressed;
                if (it.Submenu != null) ListenToPress(it.Submenu);
            }
        }

        private void OnItemPressed(FreehandInteractionEvent e)
        {
            OnActivated(e.Id, e.Hand);
        }

        private FreehandMenu BuildPalette()
        {
            FreehandMenu m = new FreehandMenu();
            m.Items.Add(new FreehandItem("pal-yellow"));
            FreehandItem cool = new FreehandItem("cool");   // a sub-menu inside a sub-menu
            cool.Submenu = BuildCool();
            m.Items.Add(cool);
            FreehandItem sides = new FreehandItem("sides");   // the "sides" layout demo
            sides.Icon = FreehandIconRef.FromName("settings");
            sides.Submenu = BuildSides();
            m.Items.Add(sides);
            FreehandItem crowded = new FreehandItem("crowded");   // a radial menu whose texts would overlap: the menu spreads them
            crowded.Submenu = BuildCrowded();
            m.Items.Add(crowded);
            return m;
        }

        private FreehandMenu BuildCool()
        {
            FreehandMenu m = new FreehandMenu();
            m.Layout = FreehandLayout.Horizontal;
            m.Items.Add(new FreehandItem("pal-cyan"));
            m.Items.Add(new FreehandItem("pal-magenta"));
            FreehandItem a = new FreehandItem("ico-cyan");       // large icons: a picture and no text; the menu asks for the picture by this name (see MakeIcons)
            a.CustomIcon = "disc-cyan";
            m.Items.Add(a);
            FreehandItem b = new FreehandItem("ico-magenta");
            b.CustomIcon = "disc-magenta";
            m.Items.Add(b);
            return m;
        }

        // The "Center and sides" layout: Up / Down are rows above / below < Back, Left is a column with right-aligned texts, Right a column with left-aligned texts; Flip mirrors it for the left hand.
        private FreehandMenu BuildSides()
        {
            FreehandMenu m = new FreehandMenu();
            m.Layout = FreehandLayout.CenterAndSides;
            m.Flags = FreehandMenuFlags.Flip;
            string[] ids = { "s-top", "s-bottom", "s-l1", "s-l2", "s-r1" };
            FreehandItemList[] lists = { FreehandItemList.Up, FreehandItemList.Down, FreehandItemList.Left, FreehandItemList.Left, FreehandItemList.Right };
            for (int i = 0; i < ids.Length; i++)
            {
                FreehandItem it = new FreehandItem(ids[i]);
                it.List = lists[i];
                m.Items.Add(it);
            }
            return m;
        }

        // A radial menu with many long labels (and a caption): on the ring they would overlap, the menu moves them outwards until they do not.
        private FreehandMenu BuildCrowded()
        {
            FreehandMenu m = new FreehandMenu();
            m.Layout = FreehandLayout.RadialClockwise;
            for (int i = 0; i < 9; i++)
            {
                FreehandItem it = new FreehandItem("crowd-" + i);
                if (i == 3) { it.ValueRaw = "with a caption"; it.Flags |= FreehandItemFlags.ValueIsCaption; }
                m.Items.Add(it);
            }
            return m;
        }

        private void Update()
        {
            _fh.PumpEvents();   // calls the listeners of the items
            MakeIcons();
            if (Time.time >= _nextClock)
            {
                _nextClock = Time.time + 0.5f;
                _fh.SetValueRaw("", "clock", UptimeText());   // (menu id ("" = our own menu), item id, text): the tree is not given again
            }
            if (_spin && _cube != null) _cube.Rotate(Vector3.up, 90f * Time.deltaTime);
        }

        private static Color ColourOf(int id)
        {
            if (id == 1) return Color.red;
            if (id == 2) return Color.green;
            if (id == 3) return Color.blue;
            if (id == 4) return Color.yellow;
            if (id == 5) return Color.cyan;
            if (id == 6) return Color.magenta;
            return Color.white;
        }

        private void ApplyColour()
        {
            if (_mat != null) _mat.color = ColourOf(_colour);
        }

        // A colour was chosen here: shown on the cube and in the menu (it is not saved, see above).
        private void SetColour(int id)
        {
            _colour = id;
            ApplyColour();
            BuildMenus();   // the caption of Palette shows the new colour
        }

        // ---- large icons ----
        // The menu asks for the picture of a custom icon the first time it has to draw it (OnIconRequested is raised by PumpEvents, once per name; the names wait in _icoAsked while a picture is being drawn).
        // The picture is sent with SendIconTexture: a Texture2D made here from 128 x 128 pixels of 4 bytes (red, green, blue, alpha), rows from the bottom up.
        // Here the picture is drawn by code, a few rows per frame (a real prop would have its pictures ready).
        private byte[] _icoBuf;
        private readonly System.Collections.Generic.List<Texture2D> _icoTextures = new System.Collections.Generic.List<Texture2D>();
        private int _icoRow = 128;                      // the next row to draw of the picture of _icoName; 128 = it is complete
        private string _icoName = "";
        private readonly System.Collections.Generic.List<string> _icoAsked = new System.Collections.Generic.List<string>();

        // raised by _fh.PumpEvents (a method of this MonoBehaviour: Cilbox only calls delegates that target one)
        private void OnIconRequested(string name)
        {
            _icoAsked.Add(name);
        }

        private void MakeIcons()
        {
            if (_icoRow >= 128)   // no picture is being drawn: take the next request
            {
                if (_icoAsked.Count == 0) return;
                string name = _icoAsked[0];
                _icoAsked.RemoveAt(0);
                if (name != "disc-cyan" && name != "disc-magenta") { _fh.SkipIcon(name); return; }
                _icoName = name;
                _icoRow = 0;
                if (_icoBuf == null) _icoBuf = new byte[65536];
            }
            bool magenta = _icoName == "disc-magenta";
            for (int n = 0; n < 8 && _icoRow < 128; n++)
            {
                int y = _icoRow++;
                for (int x = 0; x < 128; x++)
                {
                    // a disc that is lighter towards the top (so that an upside-down picture is noticed), with a dark rim, on a transparent background
                    int dx = x * 2 - 127;
                    int dy = y * 2 - 127;
                    int d2 = dx * dx + dy * dy;
                    int at = (y * 128 + x) * 4;
                    int light = 110 + y;
                    if (d2 > 120 * 120) { _icoBuf[at] = 0; _icoBuf[at + 1] = 0; _icoBuf[at + 2] = 0; _icoBuf[at + 3] = 0; continue; }
                    if (d2 > 104 * 104) light = 40;
                    _icoBuf[at] = (byte)(magenta ? light : light / 4);
                    _icoBuf[at + 1] = (byte)(magenta ? light / 4 : light);
                    _icoBuf[at + 2] = (byte)light;
                    _icoBuf[at + 3] = 255;
                }
            }
            if (_icoRow < 128) return;
            Texture2D picture = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            picture.wrapMode = TextureWrapMode.Clamp;
            picture.LoadRawTextureData(_icoBuf);
            picture.Apply();
            _icoTextures.Add(picture);   // the menu uses it as it is: it stays ours, and is destroyed with this prop
            _fh.SendIconTexture(_icoName, picture);
        }

        // One of our items was activated.
        private void OnActivated(string id, FreehandHand hand)
        {
            if (id == "only-left" || id == "only-right" || id == "only-desktop") { SetColour(hand == FreehandHand.LeftHand ? 5 : (hand == FreehandHand.RightHand ? 6 : 4)); return; }
            Debug.Log("[TestBenchmarkProp] item " + id + " (" + hand + ")");
            if (id == "red") SetColour(1);
            else if (id == "green") SetColour(2);
            else if (id == "blue") SetColour(3);
            else if (id == "reset") SetColour(0);
            else if (id == "spin")
            {
                _spin = !_spin;
                BuildMenus();
            }
            else if (id == "layout")
            {
                _layout = (_layout + 1) % Layouts.Length;
                BuildMenus();
            }
            else if (id == "palette" || id == "cool" || id == "sides" || id == "crowded") { }   // the items that open a sub-menu: the menu opens them itself, it only tells us
            else if (id == "pal-yellow") SetColour(4);
            else if (id == "pal-cyan" || id == "ico-cyan") SetColour(5);
            else if (id == "pal-magenta" || id == "ico-magenta") SetColour(6);
            else if (id == "more")
            {
                _more = !_more;
                BuildMenus();   // giving the tree again replaces the items
            }
        }
    }
}
