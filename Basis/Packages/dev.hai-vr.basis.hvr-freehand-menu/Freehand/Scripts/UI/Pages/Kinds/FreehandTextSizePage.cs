using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandMenuCore;

namespace HVR.Freehand.Internal
{
    // Appearance > Text size (VR) and Text size (Non-VR): four sizes each.
    internal sealed class FreehandTextSizePage : FreehandPage
    {
        private readonly bool _desktop;
        public FreehandTextSizePage(FreehandMenuCore menu, bool desktop) : base(menu) { _desktop = desktop; }
        public override int Count(int hand) { return 4; }
        public override string Label(int hand, int i) { return m._strings.Join(Radio(i == (_desktop ? m._settings._options.TextSizeDesktop : m._settings._options.TextSize)), m._settings.SizeText(i)); }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateTextSize(slot, _desktop); }
        public override string Key(int hand) { return _desktop ? KeyTextSizeDesktop : KeyTextSize; }
        public override int Layout(int hand) { return LayHorizontal; }   // its four choices on one line
    }
}
