using System;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>一条可注册的全局热键，文本形式如 "F1"、"Ctrl+Alt+S"。</summary>
    internal sealed class HotkeyDef
    {
        public string Text = "F1";
        public Keys Key = Keys.F1;
        public uint Mods = 0;

        public static HotkeyDef Parse(string text)
        {
            HotkeyDef def = new HotkeyDef();
            def.Text = string.IsNullOrEmpty(text) ? "F1" : text.Trim();
            def.Key = Keys.F1;

            if (string.IsNullOrEmpty(text)) return def;

            string[] parts = text.Split('+');
            foreach (string raw in parts)
            {
                string p = raw.Trim();
                if (p.Length == 0) continue;

                switch (p.ToLowerInvariant())
                {
                    case "ctrl":
                    case "control":
                        def.Mods |= NativeMethods.MOD_CONTROL;
                        continue;
                    case "alt":
                        def.Mods |= NativeMethods.MOD_ALT;
                        continue;
                    case "shift":
                        def.Mods |= NativeMethods.MOD_SHIFT;
                        continue;
                    case "win":
                    case "windows":
                        def.Mods |= NativeMethods.MOD_WIN;
                        continue;
                    case "esc":
                    case "escape":
                        def.Key = Keys.Escape;
                        continue;
                    case "prtsc":
                    case "printscreen":
                        def.Key = Keys.PrintScreen;
                        continue;
                    case "del":
                        def.Key = Keys.Delete;
                        continue;
                    case "ins":
                        def.Key = Keys.Insert;
                        continue;
                }

                def.Key = ParseKey(p);
            }
            return def;
        }

        private static Keys ParseKey(string p)
        {
            string up = p.ToUpperInvariant();

            if (up.Length == 1)
            {
                char c = up[0];
                if (c >= '0' && c <= '9') return (Keys)((int)Keys.D0 + (c - '0'));
                if (c >= 'A' && c <= 'Z') return (Keys)((int)Keys.A + (c - 'A'));
                if (c == ' ') return Keys.Space;
            }

            Keys k;
            if (Enum.TryParse<Keys>(up, true, out k)) return k;
            return Keys.F1;
        }

        public static string Format(Keys key, uint mods)
        {
            string s = "";
            if ((mods & NativeMethods.MOD_CONTROL) != 0) s += "Ctrl+";
            if ((mods & NativeMethods.MOD_ALT) != 0) s += "Alt+";
            if ((mods & NativeMethods.MOD_SHIFT) != 0) s += "Shift+";
            if ((mods & NativeMethods.MOD_WIN) != 0) s += "Win+";
            return s + KeyName(key);
        }

        public static string KeyName(Keys key)
        {
            switch (key)
            {
                case Keys.D0: return "0";
                case Keys.D1: return "1";
                case Keys.D2: return "2";
                case Keys.D3: return "3";
                case Keys.D4: return "4";
                case Keys.D5: return "5";
                case Keys.D6: return "6";
                case Keys.D7: return "7";
                case Keys.D8: return "8";
                case Keys.D9: return "9";
                case Keys.Escape: return "Esc";
                default: return key.ToString().ToUpperInvariant();
            }
        }

        public bool Register(IntPtr hwnd, int id)
        {
            if (Key == Keys.None) return false;
            return NativeMethods.RegisterHotKey(hwnd, id, Mods | NativeMethods.MOD_NOREPEAT, (uint)Key);
        }
    }
}
