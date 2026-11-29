using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandNavigation;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // A slider: of an Avatar item or setting favourite (KindSlider), or of an Appearance option. Its one item is the value, which is only a label.
    internal sealed class FreehandSliderPage : FreehandPage
    {
        private readonly int _kind;
        public FreehandSliderPage(FreehandMenuCore menu, int kind) : base(menu) { _kind = kind; }
        public override int Count(int hand) { return 1; }

        public override string Label(int hand, int i)
        {
            int fs = m._favs.FavPageIndex(hand);
            return fs >= 0 ? m._favs.FavSliderText(hand, fs) : m._strings.Percent(m._slider.SliderPercent(hand));   // (a favourite slider shows its value with its unit, not a percentage)
        }

        public override int Flags(int hand, int i) { return FlagNoClick; }
        public override int Layout(int hand) { return LayHorizontal; }

        public override string Key(int hand)
        {
            if (_kind == KindBgSlider) return KeyBackground;
            if (_kind == KindMenuBgSlider) return KeyMenuBackground;
            if (_kind == KindShadowSlider) return KeyShadow;
            if (_kind == KindBrightSlider) return KeyBright;
            return m._nav._pageKey[hand * MaxDepth + m._hands[hand].Depth];   // an Avatar item or a setting favourite
        }
    }
}
