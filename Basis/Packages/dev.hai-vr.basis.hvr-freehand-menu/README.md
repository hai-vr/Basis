# Basis Freehand menu

A menu to control avatars, props, and settings and actions.

Cilbox scripts in props and worlds can use `HVR.Freehand.BasisFreehandMenuShim` to create custom menus (not scripts in avatars).

For more information, open [SHIM.md](SHIM.md).

## Source layout

`Freehand/Scripts/FreehandMenu.cs` is the small MonoBehaviour shell on the prefab: the references to the prefab's Unity objects (what Unity serializes) and Unity's messages, forwarded to `FreehandMenuCore.cs`, a plain class that wires the areas together (made in `Awake`, set up in `Start`, run by Basis' update and render events; `shell.Core`). Each area is a class of its own. `FreehandBootstrap.cs` loads the menu prefab when the first scene has loaded, and `BasisFreehandMenuShim.cs` is the API for props. The folders:

- `UI/` what lays out, draws or turns the player's input into menu actions:
  - `UI/Input/` aim, thumbstick picking, buttons, opening and closing
  - `UI/Layout/` where the menu opens, the layout of every page, centring
  - `UI/Pages/` the page stack (`FreehandNavigation`), the router, one class per page kind (`UI/Pages/Kinds`), the Options pages
  - `UI/View/` the Unity objects the menu is drawn with and the drawing
  - `UI/Widgets/` slider, colour picker, big icons, dots, plates, breadcrumb
- `Avatar/` the Avatar and Favourites rows, their arrangement (order, groups, edit mode) and group naming
- `Bookmarks/` the bookmarks bar and the list of bookmarks
- `Props/` the API props use (`FreehandPropHost`), their texts and events
- `Net/` "Show menu to other users": sending (`FreehandMirroring`), the wire format, and the copies of other players' menus (`FreehandGhostView`)
- `Data/` saving and loading: the settings text, the save file store, the translation files
- `State/` plain data (hand state, prop registry, slots, translations)
- `Basis/` direct calls into Basis (input, locks, network, players, setting favourites, audio, Vixxy...)

## Translations

The texts of the menu are in `Freehand/Localization/Languages/<code>.json`, in the Basis Framework's own language-file format (`code`, `nativeName`, `entries`). The framework registers them itself (its `BasisLocalizationAddressableSetup` finds every `Localization/Languages` folder) and merges them by key into its tables, so the menu reads them with `BasisLocalization.Get`, in the language the framework has selected: the menu has no language of its own. There is one file for each language of the framework (en, ja, zh-Hant, zh-Hans, es, es-MX, de, fr, it, pt, nl, ru, ar, ur, hi, bn) plus ko, which the framework does not have. The Language page (Options > Debug > Language) lists the framework's languages, English first. For props' own translations, Options > User-content language chooses which language is read: the menu's language then the prop's default (the default), the menu's language, English, then the prop's default, English then the prop's default, or the prop's default only. It also applies to the copies of other players' menus. Fonts: our own fonts for English (which also draws es, de, fr, it, pt, es-MX, nl), Japanese, Korean, Traditional Chinese (the Taiwan font, or the Hong Kong font while the framework's "CJK glyph style" resolves to Hong Kong, which also puts Han characters in English texts in Hong Kong forms) and Simplified Chinese; Russian, Arabic, Urdu, Hindi and Bengali use a font set made from the English font whose missing glyphs come from the framework's font of that script. A key that a language lacks is shown in English.

## AI Disclosure

TODO

## Font credits

- **Quicksand** (Latin) by Andrew Paglinawan and the Quicksand Project Authors, [SIL Open Font License 1.1](Freehand/Fonts/Quicksand/OFL.txt)
- **Resource Han Rounded** JP, KR, TW, HK and CN v0.990 (Japanese, Korean, Traditional and Simplified Chinese) by Cyano Hao, based on Source Han Sans by Adobe, [SIL Open Font License 1.1](Freehand/Fonts/ResourceHanRounded/LICENSE.txt)
- **Material Icons** by Google, [Apache License 2.0](Freehand/Fonts/MaterialIcons/LICENSE)
