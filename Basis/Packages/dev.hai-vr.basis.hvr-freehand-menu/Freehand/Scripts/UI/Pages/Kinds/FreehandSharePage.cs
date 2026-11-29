using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Options > Show menu to other users: a description and three choices.
    internal sealed class FreehandSharePage : FreehandPage
    {
        public FreehandSharePage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 4; }
        public override string Label(int hand, int i) { return i == 0 ? m._settings.DescriptionText(T_ShareDesc) : m._strings.Join(Radio(i - 1 == m._settings._options.Share), m._translations.T(m._settings.ShareKey(i - 1))); }
        public override int Flags(int hand, int i) { return i == 0 ? FlagNoClick | FlagDesc : 0; }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateShare(slot); }
        public override string Key(int hand) { return KeyShare; }
    }
}
