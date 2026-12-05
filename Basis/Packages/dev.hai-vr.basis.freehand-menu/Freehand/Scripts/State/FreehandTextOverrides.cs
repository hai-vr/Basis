// The menu's texts carried by the hot-reload module (development only). The module build (basis-freehand-menu--hotreload-module) embeds Freehand/Localization/Languages/*.json in
// HVR.Freehand.Module.dll as resources named "HVR.Freehand.Localization.<file>.json", so a reloaded module brings its texts with it: the framework's tables only have the texts of the
// client build (Addressables content), which a module cannot change. FreehandTranslations reads these first when there are any. The package itself embeds nothing: in a client build this
// finds no resource and the texts come from the framework, as always.
// The files are in the framework's language-file format: { "code": "...", "nativeName": "...", "entries": [ { "key": "...", "value": "..." }, ... ] }.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Basis.BasisUI;

namespace HVR.Freehand.Internal
{
    internal static class FreehandTextOverrides
    {
        internal const string ResourcePrefix = "HVR.Freehand.Localization.";

        private static Dictionary<string, Dictionary<string, string>> s_tables;   // language code (case ignored) to key to text; empty when the assembly carries no files

        // True when this assembly carries the texts (the hot-reload module).
        internal static bool Active
        {
            get
            {
                Load();
                return s_tables.Count > 0;
            }
        }

        // The text of key in the language code, else in English; false when the files have neither.
        internal static bool TryGet(string code, string key, out string text)
        {
            Load();
            text = null;
            Dictionary<string, string> t;
            if (!string.IsNullOrEmpty(code) && s_tables.TryGetValue(code, out t) && t.TryGetValue(key, out text)) return true;
            return s_tables.TryGetValue("en", out t) && t.TryGetValue(key, out text);
        }

        private static void Load()
        {
            if (s_tables != null) return;
            s_tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            System.Reflection.Assembly asm = typeof(FreehandTextOverrides).Assembly;
            string[] names;
            try { names = asm.GetManifestResourceNames(); }
            catch (Exception) { return; }
            int entries = 0;
            foreach (string name in names)
            {
                if (!name.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string json;
                    using (Stream s = asm.GetManifestResourceStream(name))
                    using (StreamReader r = new StreamReader(s, Encoding.UTF8)) json = r.ReadToEnd();
                    string code;
                    Dictionary<string, string> table = ParseLanguageFile(json, out code);
                    if (string.IsNullOrEmpty(code)) code = name.Substring(ResourcePrefix.Length, name.Length - ResourcePrefix.Length - 5);   // (no "code": the file name)
                    s_tables[code] = table;
                    entries += table.Count;
                }
                catch (Exception e)
                {
                    BasisDebug.LogWarning("[Freehand] The texts " + name + " carried by the module cannot be read: " + e.Message, BasisDebug.LogTag.Language);
                }
            }
            if (s_tables.Count > 0) BasisDebug.Log("[Freehand] Texts from the module: " + s_tables.Count + " languages, " + entries + " entries (they take precedence over the client's localization files).", BasisDebug.LogTag.Language);
        }

        // ---- a small reader for the language files (no JSON library is shared by the client and a module) ----

        internal static Dictionary<string, string> ParseLanguageFile(string json, out string code)
        {
            int i = 0;
            object root = ReadValue(json, ref i);
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            code = null;
            var obj = root as Dictionary<string, object>;
            if (obj == null) throw new FormatException("not an object");
            object c;
            if (obj.TryGetValue("code", out c)) code = c as string;
            object list;
            if (obj.TryGetValue("entries", out list) && list is List<object> items)
            {
                foreach (object item in items)
                {
                    var e = item as Dictionary<string, object>;
                    if (e == null) continue;
                    object k, v;
                    if (e.TryGetValue("key", out k) && e.TryGetValue("value", out v) && k is string ks && v is string vs) table[ks] = vs;
                }
            }
            return table;
        }

        private static object ReadValue(string s, ref int i)
        {
            SkipSpace(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end");
            char ch = s[i];
            if (ch == '{')
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                i++;
                SkipSpace(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    SkipSpace(s, ref i);
                    string key = ReadString(s, ref i);
                    SkipSpace(s, ref i);
                    Expect(s, ref i, ':');
                    o[key] = ReadValue(s, ref i);
                    SkipSpace(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, '}');
                    return o;
                }
            }
            if (ch == '[')
            {
                var a = new List<object>();
                i++;
                SkipSpace(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(ReadValue(s, ref i));
                    SkipSpace(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    Expect(s, ref i, ']');
                    return a;
                }
            }
            if (ch == '"') return ReadString(s, ref i);
            int start = i;   // a number, true, false or null: not used by the language files, skipped
            while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']' && !char.IsWhiteSpace(s[i])) i++;
            if (i == start) throw new FormatException("unexpected '" + ch + "' at " + i);
            return null;
        }

        private static string ReadString(string s, ref int i)
        {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                char ch = s[i++];
                if (ch == '"') return sb.ToString();
                if (ch != '\\') { sb.Append(ch); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case 'n': sb.Append('\n'); break;
                    case 't': sb.Append('\t'); break;
                    case 'r': sb.Append('\r'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("bad \\u escape");
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(e); break;   // \" \\ \/
                }
            }
            throw new FormatException("unterminated string");
        }

        private static void SkipSpace(string s, ref int i)
        {
            while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == '\uFEFF')) i++;   // (and a byte order mark)
        }

        private static void Expect(string s, ref int i, char ch)
        {
            if (i >= s.Length || s[i] != ch) throw new FormatException("expected '" + ch + "' at " + i);
            i++;
        }
    }
}
