using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBigIcons;
using static HVR.Freehand.Internal.FreehandLayoutEngine;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // A prop's menu or one of its nested sub-menus (page argument: its registry place). Activating an item tells the prop (ActivatePropItem).
    internal sealed class FreehandPropPage : FreehandPage
    {
        public FreehandPropPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return m._propHost.ShownItems(hand); }

        private int At(int hand, int i)
        {
            return m._nav.PageArg(hand) * MaxItems + m._propHost.RealItem(hand, i);
        }

        public override string Label(int hand, int i)
        {
            int pi = At(hand, i);
            FreehandPropRegistry r = m._propHost._registry;
            if ((r.Flags[pi] & FlagBig) != 0) return BigIconText;   // a large icon: no text; this stands in until the picture is there (and gives the item its room and its hover area)
            bool valueArrow = (r.Flags[pi] & FlagOpens) != 0 && (r.Flags[pi] & FlagCaption) == 0 && m._layout.PageLayout(hand) == LaySettings && r.Value[pi].Length > 0;   // the ">" goes after the value of a settings row that has one
            string sub = (r.Flags[pi] & FlagOpens) != 0 && !valueArrow ? SubIcon : "";
            if (r.Icon[pi].Length > 0 && m._layout.IconOnRight(hand, i, r.Flags[pi])) return m._strings.Join(r.Label[pi], r.IconAfter[pi], sub);
            return m._strings.Join(r.Icon[pi], r.Label[pi], sub);
        }

        public override string Value(int hand, int i)
        {
            int pi = At(hand, i);
            FreehandPropRegistry r = m._propHost._registry;
            if ((r.Flags[pi] & FlagCaption) != 0) return r.Value[pi];   // the caption: the value, under the label, in any layout
            if (m._layout.PageLayout(hand) != LaySettings) return "";
            return m._strings.Join(r.Value[pi], r.Value[pi].Length > 0 && (r.Flags[pi] & FlagOpens) != 0 ? SubIcon : "");
        }

        public override int Lang(int hand, int i) { return m._propHost._registry.LabelLang[At(hand, i)]; }
        public override int ValueLang(int hand, int i) { return m._propHost._registry.ValueLang[At(hand, i)]; }
        public override int Flags(int hand, int i) { return m._propHost._registry.Flags[At(hand, i)] & (FlagCenter | FlagNoClick | FlagListMask | FlagCaption | FlagInvisible | FlagBig); }
        public override string Key(int hand) { return m._bookmarkBar.PropKey(m._nav.PageArg(hand)); }

        public override int Layout(int hand)
        {
            int lay = m._propHost._registry.Layout[m._nav.PageArg(hand)];
            if (lay == LayCardinal && m._propHost.ShownItems(hand) > 4) return LayRadial;
            return lay;
        }
    }
}
