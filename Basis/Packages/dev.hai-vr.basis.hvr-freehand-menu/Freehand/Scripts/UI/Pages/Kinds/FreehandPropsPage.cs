using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandNavigation;

namespace HVR.Freehand.Internal
{
    // Props: the registered props, oldest first; each one opens its menu.
    internal sealed class FreehandPropsPage : FreehandPage
    {
        public FreehandPropsPage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return m._propHost._registry.OrderCount; }
        public override string Label(int hand, int i) { return m._strings.Join(m._propHost._registry.Title[m._propHost._registry.Order[i]], SubIcon); }   // each one opens a sub-menu (its title, on that page, has no icon)
        public override int Lang(int hand, int i) { return m._propHost._registry.TitleLang[m._propHost._registry.Order[i]]; }

        public override bool Activate(int hand, int slot)
        {
            m._nav.OpenPage(hand, KindProp, m._propHost._registry.Order[slot], slot);
            return true;
        }
        public override string Key(int hand) { return KeyProps; }   // (a column of the props)
    }
}
