using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // The slider of a prop's item (page argument: the registry place of its menu; the page key names the item). Its one item is the value text, which is only a label.
    internal sealed class FreehandPropSliderPage : FreehandPage
    {
        public FreehandPropSliderPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 1; }

        public override string Label(int hand, int i)
        {
            int at = m._bookmarkBar.PageSliderItem(hand);
            if (at < 0) return "";
            FreehandPropRegistry r = m._propHost._registry;
            if (m._input[hand].Drag == 1 && r.SliderIsPercent(at)) return m._strings.Percent(m._slider.SliderPercent(hand));   // (the value is applied less often than the disc moves)
            return r.Value[at];
        }

        public override int Lang(int hand, int i)
        {
            int at = m._bookmarkBar.PageSliderItem(hand);
            return at < 0 ? base.Lang(hand, i) : m._propHost._registry.ValueLang[at];
        }

        public override int Flags(int hand, int i) { return FlagNoClick; }
        public override int Layout(int hand) { return LayHorizontal; }
        public override string Key(int hand) { return m._nav.CurrentPageKey(hand); }
    }
}
