using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandSettingsPages;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Options, and its Appearance page: setting rows (UI/Pages/FreehandSettingsPages.cs).
    internal sealed class FreehandOptionsPage : FreehandPage
    {
        private readonly int _kind;
        public FreehandOptionsPage(FreehandMenuCore menu, int kind) : base(menu) { _kind = kind; }
        public override int Count(int hand) { return _kind == KindOptions ? OptionRows : AppearanceRows; }
        public override string Label(int hand, int i) { return m._translations.T(m._settings.OptionLabelKey(m._settings.OptionOf(_kind, i))); }
        public override string Value(int hand, int i) { return m._settings.OptionValue(m._settings.OptionOf(_kind, i)); }

        public override int Flags(int hand, int i)
        {
            if (_kind != KindOptions) return 0;
            int opt = m._settings.OptionOf(_kind, i);
            return opt == OptDebug || opt == OptAppearance ? FlagCenter : 0;   // "Debug" and "Appearance" open a page: centred on their place, no label / value split
        }

        public override bool Activate(int hand, int slot) { return m._settings.ActivateOptions(hand, slot); }
        public override string Key(int hand) { return _kind == KindOptions ? KeyOptions : KeyAppearance; }
        public override int Layout(int hand) { return LaySettings; }
    }
}
