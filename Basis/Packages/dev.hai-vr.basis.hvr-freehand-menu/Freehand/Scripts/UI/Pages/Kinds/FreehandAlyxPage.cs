using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Options > Alyx-style weapon switch (hold-and-release, FreehandControls.ReleaseActivates): a description, then OFF and ON.
    internal sealed class FreehandAlyxPage : FreehandPage
    {
        public FreehandAlyxPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 3; }
        public override string Label(int hand, int i)
        {
            if (i == 0) return m._settings.DescriptionText(T_AlyxDesc);
            return m._strings.Join(Radio(i - 1 == m._settings._options.HoldClick), m._translations.T(i == 1 ? T_Off : T_On));
        }
        public override int Flags(int hand, int i) { return i == 0 ? FlagNoClick | FlagDesc : 0; }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateAlyx(slot); }
        public override string Key(int hand) { return KeyAlyx; }
    }
}
