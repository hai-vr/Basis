using static HVR.Freehand.Internal.FreehandTranslations;
using static HVR.Freehand.Internal.FreehandBookmarkBar;
using static HVR.Freehand.Internal.FreehandMenuCore;
using static HVR.Freehand.Internal.FreehandPropHost;

namespace HVR.Freehand.Internal
{
    // Options > User-content language: a description and the four choices (FreehandContentLanguage): which of a prop's translations this player reads.
    internal sealed class FreehandContentLanguagePage : FreehandPage
    {
        public FreehandContentLanguagePage(FreehandMenuCore menu) : base(menu) { }
        public override int Count(int hand) { return 1 + FreehandContentLanguage.Count; }
        public override string Label(int hand, int i) { return i == 0 ? m._settings.DescriptionText(T_ContentLangDesc) : m._strings.Join(Radio(i - 1 == m._settings._options.ContentLanguage), m._translations.T(m._settings.ContentLanguageKey(i - 1))); }
        public override int Flags(int hand, int i) { return i == 0 ? FlagNoClick | FlagDesc : 0; }
        public override bool Activate(int hand, int slot) { return m._settings.ActivateContentLanguage(slot); }
        public override string Key(int hand) { return KeyContentLanguage; }
    }
}
