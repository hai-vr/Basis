using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Appearance > Text colour, and Debug > Colour picker: the hue ring, a text, the chroma line, a text (UI/Widgets/FreehandColorPickerWidget.cs). Only Reset to defaults of Text colour is
    // clicked; the ring, the square and the line are dragged.
    internal sealed class FreehandColorPage : FreehandPage
    {
        private readonly int _kind;
        public FreehandColorPage(FreehandMenuCore menu, int kind) : base(menu) { _kind = kind; }
        public override int Count(int hand) { return 4; }
        public override string Label(int hand, int i) { return m._colorPicker.ColorLabel(_kind, i); }
        public override int Flags(int hand, int i) { return i < 3 || _kind != KindTextColor ? FlagNoClick : 0; }
        public override bool Activate(int hand, int slot) { return _kind == KindTextColor ? m._settings.ActivateTextColor(slot) : true; }
        public override string Key(int hand) { return _kind == KindTextColor ? KeyTextColor : KeyColorTest; }
    }
}
