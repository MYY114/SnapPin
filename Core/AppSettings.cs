using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace SnapPin
{
    internal sealed class AppSettings
    {
        private static readonly string Dir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapPin");

        private static readonly string FilePath = Path.Combine(Dir, "settings.ini");

        public string CaptureHotkey = "F1";
        public string PinHotkey = "F3";
        public string ScrollHotkey = "Ctrl+Alt+S";
        public string ColorHotkey = "F4";
        public string RulerHotkey = "F6";
        public string MagnifierHotkey = "F7";
        public string PassThroughHotkey = "Ctrl+Shift+T";

        // 截图 / 编辑窗口内的快捷键，可在设置中分别修改或清空。
        public string EditorCopyHotkey = "Ctrl+C";
        public string EditorSaveHotkey = "Ctrl+S";
        public string EditorPinHotkey = "Ctrl+T";
        public string EditorCopyFileHotkey = "Ctrl+Shift+C";
        public string EditorUndoHotkey = "Ctrl+Z";
        public string EditorRedoHotkey = "Ctrl+Y";
        public string EditorEyedropperHotkey = "V";

        public string SaveDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapPin");

        public bool AutoStart = false;
        public bool CaptureCursor = false;
        public int PinOpacity = 100;
        public string LastRect = "";
        public string InkColor = "E53935";
        public int InkWidth = 3;

        public static AppSettings Current;

        static AppSettings()
        {
            Current = Load();
        }

        public static AppSettings Load()
        {
            AppSettings s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;

                foreach (string raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#")) continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();

                    switch (key)
                    {
                        case "hotkey.capture": s.CaptureHotkey = val; break;
                        case "hotkey.pin": s.PinHotkey = val; break;
                        case "hotkey.scroll": s.ScrollHotkey = val; break;
                        case "hotkey.color": s.ColorHotkey = val; break;
                        case "hotkey.ruler": s.RulerHotkey = val; break;
                        case "hotkey.magnifier": s.MagnifierHotkey = val; break;
                        case "hotkey.passthrough": s.PassThroughHotkey = val; break;
                        case "hotkey.editor.copy": s.EditorCopyHotkey = val; break;
                        case "hotkey.editor.save": s.EditorSaveHotkey = val; break;
                        case "hotkey.editor.pin": s.EditorPinHotkey = val; break;
                        case "hotkey.editor.copyfile": s.EditorCopyFileHotkey = val; break;
                        case "hotkey.editor.undo": s.EditorUndoHotkey = val; break;
                        case "hotkey.editor.redo": s.EditorRedoHotkey = val; break;
                        case "hotkey.editor.eyedropper": s.EditorEyedropperHotkey = val; break;
                        case "save.dir": if (val.Length > 0) s.SaveDir = val; break;
                        case "auto.start": s.AutoStart = val == "1"; break;
                        case "capture.cursor": s.CaptureCursor = val == "1"; break;
                        case "last.rect": s.LastRect = val; break;
                        case "pin.opacity":
                            int op;
                            if (int.TryParse(val, out op)) s.PinOpacity = Math.Max(20, Math.Min(100, op));
                            break;
                        case "ink.color": if (val.Length == 6) s.InkColor = val.ToUpperInvariant(); break;
                        case "ink.width":
                            int w;
                            if (int.TryParse(val, out w)) s.InkWidth = Math.Max(1, Math.Min(10, w));
                            break;
                    }
                }
            }
            catch
            {
                // 配置文件损坏时按默认值继续跑
            }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                List<string> lines = new List<string>();
                lines.Add("; SnapPin 设置文件，热键写法示例：F1 / Ctrl+Alt+S");
                lines.Add("hotkey.capture=" + CaptureHotkey);
                lines.Add("hotkey.pin=" + PinHotkey);
                lines.Add("hotkey.scroll=" + ScrollHotkey);
                lines.Add("hotkey.color=" + ColorHotkey);
                lines.Add("hotkey.ruler=" + RulerHotkey);
                lines.Add("hotkey.magnifier=" + MagnifierHotkey);
                lines.Add("hotkey.passthrough=" + PassThroughHotkey);
                lines.Add("hotkey.editor.copy=" + EditorCopyHotkey);
                lines.Add("hotkey.editor.save=" + EditorSaveHotkey);
                lines.Add("hotkey.editor.pin=" + EditorPinHotkey);
                lines.Add("hotkey.editor.copyfile=" + EditorCopyFileHotkey);
                lines.Add("hotkey.editor.undo=" + EditorUndoHotkey);
                lines.Add("hotkey.editor.redo=" + EditorRedoHotkey);
                lines.Add("hotkey.editor.eyedropper=" + EditorEyedropperHotkey);
                lines.Add("save.dir=" + SaveDir);
                lines.Add("auto.start=" + (AutoStart ? "1" : "0"));
                lines.Add("capture.cursor=" + (CaptureCursor ? "1" : "0"));
                lines.Add("last.rect=" + LastRect);
                lines.Add("pin.opacity=" + PinOpacity.ToString(CultureInfo.InvariantCulture));
                lines.Add("ink.color=" + InkColor);
                lines.Add("ink.width=" + InkWidth.ToString(CultureInfo.InvariantCulture));
                File.WriteAllLines(FilePath, lines, Encoding.UTF8);
            }
            catch
            {
                // 写入失败不打断主流程
            }
        }

        public void ApplyAutoStart()
        {
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return;

                    if (AutoStart)
                    {
                        rk.SetValue("SnapPin", "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    }
                    else if (rk.GetValue("SnapPin") != null)
                    {
                        rk.DeleteValue("SnapPin", false);
                    }
                }
            }
            catch
            {
                // 注册表被策略锁定时不处理
            }
        }

        public string EnsureSaveDir()
        {
            try
            {
                Directory.CreateDirectory(SaveDir);
            }
            catch
            {
                SaveDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapPin");
                try { Directory.CreateDirectory(SaveDir); } catch { }
            }
            return SaveDir;
        }
    }
}
