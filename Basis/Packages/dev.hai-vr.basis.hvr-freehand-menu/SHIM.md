# Freehand shim API

Using the Freehand Menu Shim, you can create custom menus that can be accessed through the Freehand menu.
- Only Cilbox scripts inside props and worlds can use the shim. Avatar scripts are not allowed to.
- The menus of both end up in the *Prop* sub-menu: for the Freehand menu, a world that creates menu items counts as a prop.

In general, this is how it goes:
- Instantiate the `BasisFreehandMenuShim`.
- Generate a UUID, and to use as `systemUuid`. This is used to prevent conflicts between multiple systems created by different authors that have the same name, when creating bookmarks.
- Choose a `menuId` for your menu.
- Declare all the items of your menus on `Start()`. All items must have a unique `itemId`.
  - If you have some items that need to hide at first, use the `Hidden` or `HiddenButTakesSpace` flag.
  - Not all menu items need to be clickable. Consider using the `Unclickable` flag to display information.
- Add all of your localizations.
  - By default, the `itemId` is used as the localization key.
  - If you have multiple menu items that are the same word with the same meaning, you can use the second parameter after `itemId` called `localizationKey` to make them different.
- To respond to events, add listeners to the items before `AddRoot`: `OnPress`, `OnRelease`, `OnHoverStart` and `OnHoverEnd`. For `OnPress` the constructor takes it directly: `new FreehandItem(id, OnPress)` or `new FreehandItem(id, localizationKey, OnPress)`.
  - An event is only raised for an item that has a listener for it: an item with no `OnPress` listener tells the prop nothing when clicked.
  - In `Update()`, call `_freehand.PumpEvents()`: the listeners are called then, on your thread, in the order the events happened.
- Use `SetLabelKey` if you want to dynamically change the text of that menu item.

## Quick start

```csharp
private BasisFreehandMenuShim _freehand;

public TextAsset japaneseTexts; // ja.json

void Start()
{
    _freehand = new BasisFreehandMenuShim(this);

    // This is the language that you want your prop users to default to if a localization doesn't exist.
    // Typically it's "en".
    // Use language codes like "en" or "ja".
    _freehand.SetFallbackLanguage("en");

    // You can define localization keys from a dictionary, or from a JSON TextAsset, or from a JSON string.
    _freehand.AddLocalization("en", new Dictionary<string, string>
    {
        { "menu.main", "My prop" },
        { "red", "Red" },
        { "menu.more", "More" },
        { "blue", "Blue" },
        { "logo", "Logo" }
    });
    _freehand.AddLocalization("fr", new Dictionary<string, string>
    {
        { "red", "Rouge" },
        { "menu.more", "Plus" }
    });
    // The same from a JSON file of the project (see ja.json below), assigned in the Inspector
    _freehand.AddLocalization("ja", japaneseTexts);

    _freehand.AddRoot(new FreehandRootMenu(
        "00000000-0000-0000-0000-000000000000", // Generate a new UUID, replace this.
        // Do NOT generate a new UUID every time this runs, this must be a stable UUID when new versions of the prop are deployed.
        // This will be used as an identifier for the Bookmarks in the Freehand menu.
        "main", // This is the menuId.
        "menu.main", // This is the localization key of the title. This is mandatory.
        new FreehandMenu
        {
            Layout = FreehandLayout.Vertical,
            Items =
            {
                // The first parameter is the itemId that refers to this item uniquely within this Root. It must not be reused in the sub-menus either.
                // This itemId is also used as a localization key, unless the second optional parameter is defined (explained below).
                new FreehandItem("red", OnItemPressed), // The OnPress listener can be given to the constructor.
                new FreehandItem("logo") { CustomIcon = "logo" },

                // This item has two identifiers:
                // - The first parameter is the itemId, it obeys the same rules as explained above, however
                // - The second parameter is now the localization key, which is used to look up the label. There are two purposes to this:
                //   - You can have multiple ids that refer to the same localization key, so you only need to translate the same word once.
                //   - You can dynamically change the label of this key to something else using SetLabelKey(menuId, itemId, localizationKey).
                new FreehandItem("more", "menu.more", OnItemPressed) // id, localization key, OnPress listener
                {
                    Icon = FreehandIconRef.FromName("folder"),
                    Submenu = new FreehandMenu() // Titled by the label of this item
                    {
                        Layout = FreehandLayout.RadialClockwise,
                        Items = { new FreehandItem("blue", e => Debug.Log(e.Id)) } // a lambda works too
                    }
                }
            }
        })
    {
        HasThemeColor = true, // Optional.
        ThemeColor = new Color(0.2f, 0.7f, 0.4f),
        Anchor = transform // Optional: the menu draws a line to this Transform's position when the player aims at the menu.
    });
}

// Listeners go on the items before AddRoot, which copies the tree.
// OnPress can be given to the constructor: new FreehandItem(id, OnPress) or new FreehandItem(id, localizationKey, OnPress).
private void OnItemPressed(FreehandInteractionEvent e)
{
    // e.Id is "red" or "more"; e.Hand is FreehandHand.LeftHand, RightHand or NonHand; e.EventType is FreehandInteractionEventType.Press
}
// The other listeners are added with += on the item: item.OnRelease, item.OnHoverStart and item.OnHoverEnd.

void Update()
{
    _freehand.PumpEvents(); // calls the listeners
}

// Subscribe once (before or after AddRoot): _freehand.OnIconRequested += OnIconRequested;
void OnIconRequested(string iconName)   // raised by PumpEvents
{
    // the menu wants the picture of a CustomIcon item; iconName is "logo"
    Texture picture = MyPicture(iconName); // a texture you keep alive; null if there is none
    if (picture == null) _freehand.SkipIcon(iconName);
    else _freehand.SendIconTexture(iconName, picture);
}

void OnDestroy() { _freehand.Stop(); }
```

`ja.json`, a text file in the project assigned to `japaneseTexts`:

```json
{
  "menu.main": "私のプロップ",
  "red": "赤",
  "menu.more": "もっと",
  "blue": "青",
  "logo": "ロゴ"
}
```

## Lifecycle

1. `AddRoot` checks the tree, keeps it in the shim, and gives it to the menu at once (root first, then each sub-menu).
2. To change the menus, call `AddRoot` again with a new tree: it replaces the root and every sub-menu. For single items use the `Set*` functions.
3. If the Freehand menu appears later or is replaced, the shim gives everything to it by itself.
4. `Stop()` makes the menu forget the prop. The shim forgets its menus too (and the events not read yet), so a menu that appears later does not get them; `AddRoot` brings them back. Translations are kept. The menu also forgets a prop when its owner object is destroyed.

## Building menus

```csharp
bool AddRoot(FreehandRootMenu menu)
```

`FreehandRootMenu` holds the prop's root `FreehandMenu` (described below) with what only a root has:

```csharp
new FreehandRootMenu(string propUuid, string id, string localizationKey, FreehandMenu menu)
```

| Member | Meaning |
|---|---|
| `PropUuid` | A fixed UUID of the prop, never changed between versions; not empty and not the Nil UUID (`ArgumentException`). With `Id` it identifies the bookmarks. |
| `Id` | The `menuId`, stable and not empty. |
| `LocalizationKey` | Key of the title text. Mandatory: not `null`, not `""` (`ArgumentException`). |
| `Menu` | The prop's root `FreehandMenu`. Its sub-menus are held by its items. |
| `HasThemeColor` | `false` (default): the menu uses its own hover colour. Set it to `true` to use `ThemeColor`. |
| `ThemeColor` | The hover colour (sRGB), used when `HasThemeColor`. Only its chroma and hue are used; the menu picks the lightness. |
| `Anchor` | `Transform`, optional. While the player aims at this root menu, the menu draws a line to the world position of this `Transform`. The menu reads the position itself, only when it draws that line, so a moving object needs no update calls. `null` (default): no line. If the Transform is destroyed the line disappears. |

- To change anything, including `ThemeColor` and `Anchor`, call `AddRoot` again with a new `FreehandRootMenu`.
- Returns `false`, changing nothing, for an invalid tree: more than 16 items in a menu, 32 sub-menus in all or 5 levels, a null `Menu`, an empty `PropUuid` / root `Id` / item `Id`, an empty localization key, or two sub-menus with the same item `Id`.
- The root, including its listeners, theme colour and anchor, is copied: changing it afterwards changes nothing.

### FreehandMenu

```csharp
new FreehandMenu()
```

A sub-menu has no id and no title of its own: the item that opens it gives its `Id`, and its label is the title.

| Member | Meaning |
|---|---|
| `Layout` | A `FreehandLayout`. Default `Vertical`. |
| `PositionHint` | `Default` or `Up`. With `Vertical` or `Settings`, `Up` makes the column go up from < Back. Ignored by other layouts. |
| `Flags` | `FreehandMenuFlags.Flip`: may be mirrored for the left hand (default: never). |
| `Items` | Up to 16 `FreehandItem`. |

### FreehandLayout

| Value | Layout |
|---|---|
| `Vertical` | Column under < Back (default). |
| `Settings` | Rows: label right-aligned left of the middle, value left-aligned right of it. |
| `Horizontal` | A row. |
| `RadialClockwise` | First item north, then clockwise; < Back in the middle. |
| `Cardinal` | North, east, south, west (more than 4 items: radial). |
| `RadialUpDown` | A ring with four lists chosen by `FreehandItem.List`: Up (top) and Down (bottom) read left to right, Left and Right fill the sides top to bottom. |
| `CenterAndSides` | < Back in the middle; Up row above, Down row below, Left column (right-aligned texts) and Right column (left-aligned). `Flip` swaps the sides when mirrored. |

### FreehandItem

```csharp
new FreehandItem(string id, string localizationKey = null)
new FreehandItem(string id, Action<FreehandInteractionEvent> onPress)
new FreehandItem(string id, string localizationKey, Action<FreehandInteractionEvent> onPress)
```

| Member | Meaning |
|---|---|
| `Id` | Mandatory, not empty. Given to the listeners in `FreehandInteractionEvent.Id`, addressed by `Set*`; also the sub-menu id for an item with a `Submenu`. |
| `LocalizationKey` | Key of the label (up to 256 characters). `null` = the `Id` is the key. Never `""`. |
| `LabelRaw` | A raw label, shown as it is in every language (a time, a name), instead of the text of the key. `""` = the label is the text of the key. |
| `ValueRaw` | The value as a raw text, shown as it is in every language (a number, what the player typed). Shown by the `Settings` layout, or as a caption with `ValueIsCaption`. |
| `ValueKey` | The value as a localization key: each player reads it in their language, also on other players' copies of your menu. Used instead of `ValueRaw` when it is not `""`. |
| `Flags`, `List` | `FreehandItemFlags` and `FreehandItemList`. |
| `Icon` | `FreehandIconRef` before the label. |
| `CustomIcon` | The item becomes a large picture with no text; the menu asks for it by this name (see Custom icons). |
| `Submenu` | A `FreehandMenu` this item opens (up to 5 levels). Implies `FreehandItemFlags.Submenu`. |
| `Slider` | A `FreehandSlider` this item opens (see Sliders). Ignored with a `Submenu`. |
| `OnPress` `OnRelease` `OnHoverStart` `OnHoverEnd` | Listeners (`event Action<FreehandInteractionEvent>`), see Events from the menu. Add them before `AddRoot`: they are copied with the item. |

### FreehandItemFlags

A `[Flags]` enum.

| Value | Effect |
|---|---|
| `Submenu` | Opens the sub-menu with this item's id; a `>` is added. |
| `Unclickable` | No sound, no `Press` or `Release`; changes colour on hover but does not grow. It can still raise `HoverStart` / `HoverEnd`. |
| `CloseMenuOnRelease` | Clicking the item closes the menu of that hand when the button that clicked it is released (trigger / left mouse button; the menu reopens on the same page). For an item that leaves the menu for something else, such as a keyboard. No effect on an `Unclickable` item or on one that opens a sub-menu. The item's `Release` event comes first. With the hold-and-release of the thumbstick the menu closes after any click anyway. |
| `Centered` | In `Settings`, the label is centred (no label / value split). |
| `ValueIsCaption` | The value is written smaller, in italic, below the label. |
| `Hidden` | Does not exist for now: not drawn, takes no place. |
| `HiddenButTakesSpace` | Not drawn and not clickable, keeps its place. |
| `LeftHandOnly` `RightHandOnly` `NonHandOnly` | Shown only in those modes (`NonHandOnly`: desktop); none = everywhere. |
| `IconLeftSide` `IconRightSide` | The icon is always on that side of the label, even when the menu is mirrored for the left hand (both: right). Without them, see Icons. |

`FreehandItemList { Default, Up, Down, Left, Right }`: the list of an item in `RadialUpDown` and `CenterAndSides`.

### Icons

`FreehandIconRef.FromName("settings")` takes a Google Fonts Material Icons identifier (lowercase with underscores, as on fonts.google.com/icons: `"arrow_back"`, `"play_arrow"`). The shipped font is the classic set (about 2200 icons); an unknown name shows no icon and is logged once. `FreehandIconRef.FromCodePoint(0xe8b8)` takes a code point. The default value means no icon. Icons do not count in the 256 characters.

The icon is on the left of the label, except for the items on the left of `< Back` (as drawn, so after mirroring for the left hand) in `Cardinal`, `RadialClockwise` and `RadialUpDown`, and for the Left column of `CenterAndSides`: there it is on the right of the label, towards `< Back`. An item right above or below `< Back` keeps it on the left. The flags `IconLeftSide` and `IconRightSide` override this.

## Sliders

An item with a `Slider` gets a `>` and opens a slider page titled by its label. The player drags it like any slider of the menu, and can bookmark it.

```csharp
FreehandItem force = new FreehandItem("force") { Slider = new FreehandSlider(0f, 2f, 1f) }; // Min, Max, Value
force.Slider.OnValueChanged += e => _force = e.Value;
```

- `Max` must be greater than `Min`, otherwise `AddRoot` returns `false`. `Value` is kept between them.
- While the item has no `ValueRaw` and no `ValueKey`, the menu shows a percentage of the range, and the player's "Snap sliders" setting applies. To show something else, set a value text and update it in `OnValueChanged` (`SetValueRaw`); the slider is then not snapped.
- In the `Settings` layout the item's value is that same text. Other layouts show it only on the slider page (and with `ValueIsCaption`).
- The listeners are on the `FreehandSlider`, not on the item. Add them before `AddRoot`. They are those of the Basis UI slider (`PanelSlider`). `SetSliderValue` raises none of them.

| Listener | Raised |
|---|---|
| `OnDragBegan` | The player takes the slider. |
| `OnValueDragged` | The slider moves during the drag, in either mode (about 20 times a second at most). |
| `OnValueChanged` | The player lets go. With `Slider.ApplyMode = FreehandSliderApplyMode.WhileDragging`, also during the drag. |
| `OnDragEnded` | The player lets go, after `OnValueChanged`. |

- Leaving the slider page or closing the menu during a drag counts as letting go. `OnValueChanged` is not raised at the release if the drag never set a value.
- Values of one drag that are not pumped yet are merged: each listener gets the latest.
- The menu does not save the value: give your current value in `Slider.Value` when you build the menu.
- `Press` and `Release` of the item work as for an item that opens a sub-menu. `Unclickable` items do not open their slider; `CloseMenuOnRelease` does nothing on them.

## Updating items

These change single items without rebuilding the page. They also change the stored menu, so they work before registration and survive a reload of the Freehand menu. `menuId` `""` is the root menu, otherwise the `Id` of the item that opens the sub-menu. Unknown items are skipped.

```csharp
void SetLabelKey(string menuId, string itemId, string localizationKey) // the label is the text of the key
void SetLabelRaw(string menuId, string itemId, string text) // the label is this text, as it is in every language
void SetValueKey(string menuId, string itemId, string localizationKey) // the value is the text of the key, in each player's language
void SetValueRaw(string menuId, string itemId, string text) // the value is this text, as it is in every language
void SetFlags(string menuId, string itemId, FreehandItemFlags flags, FreehandItemList list = FreehandItemList.Default) // keeps the icons
void SetIcon(string menuId, string itemId, FreehandIconRef icon) // default(FreehandIconRef) removes it
void SetCustomIcon(string menuId, string itemId, string name) // "" removes it
void ClearIcons(string menuId, string itemId)
void SetSliderValue(string menuId, string itemId, float value) // moves the slider; no OnValueChanged
```

## Enums

`FreehandHand` is `{ LeftHand, RightHand, NonHand }`. `NonHand` is the desktop menu; in VR it means the right hand. `FreehandInteractionEventType` is `{ Press, Release, HoverStart, HoverEnd, ValueChanged, ValueDragged, DragBegan, DragEnded }`. `FreehandSliderApplyMode` is `{ OnRelease, WhileDragging }`.

## Events from the menu

```csharp
void PumpEvents() // calls the listeners of the events that happened since the last call
// on FreehandItem: event Action<FreehandInteractionEvent> OnPress, OnRelease, OnHoverStart, OnHoverEnd
// on FreehandSlider: event Action<FreehandInteractionEvent> OnValueChanged, OnValueDragged, OnDragBegan, OnDragEnded
// FreehandInteractionEvent: Id (the item), Hand (the hand in VR, NonHand on desktop), EventType, Value (ValueChanged and ValueDragged)
```

An event is only raised when its item has a listener for it. Call `PumpEvents` every frame (`Update`): the listeners run inside that call, in order, and may call any function of the shim. An exception thrown by a listener goes to the caller of `PumpEvents`; the events after it stay for the next call. `Stop()` drops the events not pumped yet.

| Event | When | Needs |
|---|---|---|
| `Press` | The item is clicked: trigger / left mouse button, or the hold-and-release of the thumbstick (R on desktop), on the circular layouts only (`RadialClockwise`, `Cardinal` and the other radial ones; not `Vertical`, `Horizontal` or `Settings`), unless the player switched it off. Items that open a sub-menu too. | `OnPress`; never for `Unclickable`. |
| `Release` | The button that pressed the item goes up, or the menu of that hand closes first while it is held (VR). With the hold-and-release of the thumbstick (R), `Press` and `Release` come on the same frame, in that order. | `OnRelease`; never for `Unclickable`. |
| `HoverStart` | The item starts being hovered, however (aim, pointer, thumbstick). | `OnHoverStart`; never for `Hidden` / `HiddenButTakesSpace`; `Unclickable` items can. |
| `HoverEnd` | The item stops being hovered: the aim leaves it, the menu closes, or the menu goes back or opens another page or sub-menu. Always after a `HoverStart` (if the item has both listeners). | `OnHoverEnd`. |
| `ValueChanged` | The player lets go of the item's slider (also during the drag with `WhileDragging`); `Value` is the value. | `OnValueChanged`; never for `Unclickable`. |
| `ValueDragged` | The slider moves during a drag; `Value` is the value. | `OnValueDragged`; never for `Unclickable`. |
| `DragBegan` | The player takes the slider. | `OnDragBegan`; never for `Unclickable`. |
| `DragEnded` | The player lets go of the slider. | `OnDragEnded`. |

The flag values 512, 1024, 2048 and 4096 (the removed `EmitPress`, `EmitRelease`, `EmitHoverStart`, `EmitHoverEnd`) are not reused.

The queue holds 64 entries; when full, new events are dropped (pump every frame if you listen to hover events).

## Custom icons

An item with `CustomIcon = "name"` makes the menu ask for a picture; the prop answers.

```csharp
event Action<string> OnIconRequested // raised by PumpEvents, once per name
void SendIconTexture(string name, Texture texture)
void SkipIcon(string name) // there is no picture of that name: the item keeps its stand-in glyph and the menu stops asking
```

Answer a request in the listener or later (the name is all that matters). Requests wait, up to 64, while there is no listener. A null texture counts as `SkipIcon`. If you send a texture for a skipped name later, it shows. The texture stays yours: keep it alive while the icon is shown. Duplicate requests are ignored.

## Translations

Every label and every menu title is a localization key (the item's `LocalizationKey`, else its `Id`). The texts come only from `AddLocalization`; which of those languages a player reads is their own choice (see below).

```csharp
void AddLocalization(string lang, Dictionary<string, string> texts)
bool AddLocalization(string lang, string json) // flat { "key": "text" } object; false and a warning when invalid
bool AddLocalization(string lang, TextAsset jsonAsset)
bool AddLocalizations(string jsonKeyedByLang) // several languages from one JSON: { "en": { "key": "text" }, "ja": { ... } }; false and a warning when invalid, nothing is added
bool AddLocalizations(TextAsset jsonAssetKeyedByLang) // the same, from a .json file of the project
void SetFallbackLanguage(string lang) // default "en"
```

- `lang` is one of `en ja ko zh-TW zh-CN es es-MX de fr it pt nl ru ar ur hi bn`; `zh-HK` is also accepted. `zh-Hant` also counts for `zh-TW` and `zh-HK`, `zh-Hans` for `zh-CN`, and `es` for `es-MX`.
- Call it once per language, in any order, also after `AddRoot`; later texts win for a repeated key.
- Each player chooses which language they read (Options > User-content language): their menu's language (the default), English or not, and always your fallback language last (`SetFallbackLanguage`, the prop's default). A key with no text in any of the chosen languages shows the key itself. On other players' copies of your menu, each viewer's choice applies, not yours.
- Prefer the `TextAsset` overload for long texts: C# 9 has no raw string literals.

## Limits

16 items per menu, 256 characters per text, 32 sub-menus per root, 5 levels. Main thread only.

> **Status:** the menu implements this API and the package's PlayMode tests pass. The current version has not been tried in VR, on desktop or in a player build yet.
