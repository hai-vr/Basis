using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;

namespace HVR.Freehand.Internal
{
    // Options > Snap sliders: six modes.
    internal sealed class FreehandSnapPage : FreehandPage
    {
        public FreehandSnapPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 6; }
        public override string Label(int hand, int i) { return m._strings.Join(Radio(m._settings.SnapModeAt(i) == m._settings._options.Snap), m._settings.SnapText(m._settings.SnapModeAt(i))); }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateSnap(slot); }
        public override string Key(int hand) { return KeySnap; }   // (a column under < Back)
    }
}
