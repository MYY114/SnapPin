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

        public bool AutoStart;
        public bool CaptureCursor;
        public int PinOpacity = 100;
        public bool PinTopMost = true;

        // 顶部挂载：没有独立快捷键，集中放在设置里配置。
        public int MountWidth = 240;
        public int MountMaxHeight = 300;
        public int MountExpandDelay = 120;
        public int MountCollapseDelay = 650;
        public bool MountAutoTile = true;
        public bool MountTopMost = true;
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
                    if (line.Length == 0 || line.StartsWith(";", StringComparison.Ordinal) || line.StartsWith("#", StringComparison.Ordinal)) continue;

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
                        case "pin.topmost": s.PinTopMost = val != "0"; break;
                        case "mount.width":
                            int mw;
                            if (int.TryParse(val, out mw)) s.MountWidth = Math.Max(140, Math.Min(520, mw));
                            break;
                        case "mount.maxheight":
                            int mh;
                            if (int.TryParse(val, out mh)) s.MountMaxHeight = Math.Max(120, Math.Min(600, mh));
                            break;
                        case "mount.expanddelay":
                            int med;
                            if (int.TryParse(val, out med)) s.MountExpandDelay = Math.Max(0, Math.Min(800, med));
                            break;
                        case "mount.collapsedelay":
                            int mcd;
                            if (int.TryParse(val, out mcd)) s.MountCollapseDelay = Math.Max(100, Math.Min(3000, mcd));
                            break;
                        case "mount.autotile": s.MountAutoTile = val != "0"; break;
                        case "mount.topmost": s.MountTopMost = val != "0"; break;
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

        public AppSettings Copy() => (AppSettings)MemberwiseClone();

        public bool Save()
        {
            string temp = null;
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
                lines.Add("pin.topmost=" + (PinTopMost ? "1" : "0"));
                lines.Add("mount.width=" + MountWidth.ToString(CultureInfo.InvariantCulture));
                lines.Add("mount.maxheight=" + MountMaxHeight.ToString(CultureInfo.InvariantCulture));
                lines.Add("mount.expanddelay=" + MountExpandDelay.ToString(CultureInfo.InvariantCulture));
                lines.Add("mount.collapsedelay=" + MountCollapseDelay.ToString(CultureInfo.InvariantCulture));
                lines.Add("mount.autotile=" + (MountAutoTile ? "1" : "0"));
                lines.Add("mount.topmost=" + (MountTopMost ? "1" : "0"));
                lines.Add("ink.color=" + InkColor);
                lines.Add("ink.width=" + InkWidth.ToString(CultureInfo.InvariantCulture));
                temp = Path.Combine(Dir, Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllLines(temp, lines, Encoding.UTF8);
                if (File.Exists(FilePath)) File.Replace(temp, FilePath, null);
                else File.Move(temp, FilePath);
                return true;
            }
            catch
            {
                if (temp != null)
                {
                    try { File.Delete(temp); } catch { }
                }
                return false;
            }
        }

        // 试用另一个副本时，不接管仍然有效的开机启动路径。显式保存设置时再应用。
        public void EnsureAutoStart()
        {
            if (!AutoStart) return;
            try
            {
                using (var rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    var existing = rk?.GetValue("SnapPin") as string;
                    if (!string.IsNullOrWhiteSpace(existing) && File.Exists(existing.Trim().Trim('"'))) return;
                }
                ApplyAutoStart();
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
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
                        rk.SetValue("SnapPin", "\"" + System.Reflection.Assembly.GetEntryAssembly().Location + "\"");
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
