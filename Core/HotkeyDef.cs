using System;
using System.Windows.Forms;

namespace SnapPin
{
    /// <summary>一条可注册的全局热键，文本形式如 "F1"、"Ctrl+Alt+S"。</summary>
    internal sealed class HotkeyDef
    {
        public string Text = "F1";
        public Keys Key = Keys.F1;
        public uint Mods;

        public static HotkeyDef Parse(string text)
        {
            HotkeyDef def = new HotkeyDef();
            def.Text = string.IsNullOrEmpty(text) ? "" : text.Trim();
            def.Key = Keys.None;
            def.Mods = 0;

            if (string.IsNullOrEmpty(def.Text)) return def;

            string[] parts = def.Text.Split('+');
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
                    case "enter":
                    case "return":
                        def.Key = Keys.Enter;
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
            return Keys.None;
        }

        public Keys ToKeyData()
        {
            Keys k = Key;
            if ((Mods & NativeMethods.MOD_CONTROL) != 0) k |= Keys.Control;
            if ((Mods & NativeMethods.MOD_ALT) != 0) k |= Keys.Alt;
            if ((Mods & NativeMethods.MOD_SHIFT) != 0) k |= Keys.Shift;
            return k;
        }

        public static bool WinPressed()
        {
            return (NativeMethods.GetKeyState((int)Keys.LWin) & 0x8000) != 0 ||
                   (NativeMethods.GetKeyState((int)Keys.RWin) & 0x8000) != 0;
        }

        public bool Matches(Keys keyData)
        {
            return Key != Keys.None && ToKeyData() == keyData &&
                ((Mods & NativeMethods.MOD_WIN) != 0) == WinPressed();
        }

        public static bool Matches(string text, Keys keyData)
        {
            HotkeyDef def = Parse(text);
            return def.Matches(keyData);
        }

        public static string Format(Keys key, uint mods)
        {
            if (key == Keys.None) return "";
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
                case Keys.None: return "";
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
                case Keys.Enter: return "Enter";
                case Keys.Space: return "Space";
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
