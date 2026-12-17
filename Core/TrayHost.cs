using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SnapPin
{
    // 首次使用前只需要 Windows 消息队列、托盘和热键。激活后沿用同一个窗口和
    // 托盘 ID，消息由 WinForms 的消息循环分发，无需重建图标、二次注册或轮询。
    internal sealed class TrayHost : IDisposable
    {
        public const int Menu = 0, Capture = 1, Pin = 2, Scroll = 3, Color = 4,
            Ruler = 5, Magnifier = 6, PassThrough = 7;
        private const uint TrayMessage = 0x8001;
        private const string ClassName = "SnapPin.Tray.Host";
        private const uint Add = 0, Modify = 1, Delete = 2;
        private const uint Callback = 1, Icon = 2, Tip = 4, Info = 16;
        private readonly WindowProc _procedure;
        private readonly IntPtr _module = NativeMethods.GetModuleHandle(null);
        private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        private NotifyData _data;
        private int _first = -1;
        private bool _registered;
        public event Action<int> Command;
        public event Func<int, uint, bool> RecordKey;
        public IntPtr Handle => _data.Window;

        public TrayHost()
        {
            _procedure = WndProc;
            var wc = new WindowClass { Procedure = _procedure, Module = _module, Name = ClassName };
            if (RegisterClass(ref wc) == 0) throw new Win32Exception();
            try
            {
                _data.Size = (uint)Marshal.SizeOf<NotifyData>();
                _data.Window = CreateWindowEx(0, ClassName, "SnapPin", 0, 0, 0, 0, 0,
                    IntPtr.Zero, IntPtr.Zero, _module, IntPtr.Zero);
                if (Handle == IntPtr.Zero) throw new Win32Exception();
                _data.Id = 1;
                _data.Message = TrayMessage;
                _data.ToolTip = "SnapPin 截图贴图";
                // C# 编译器的 ApplicationIcon 资源 ID。自定义构建若改变 ID 则回退到 EXE 提取。
                _data.Image = LoadImage(_module, (IntPtr)32512, 1,
                    NativeMethods.GetSystemMetrics(49), NativeMethods.GetSystemMetrics(50), 0);
                if (_data.Image == IntPtr.Zero &&
                    ExtractIconEx(System.Reflection.Assembly.GetEntryAssembly().Location, 0,
                        IntPtr.Zero, out _data.Image, 1) != 1)
                    _data.Image = NativeMethods.CopyIcon(LoadIcon(IntPtr.Zero, (IntPtr)32512));
                ShowIcon();
                RegisterAll();
            }
            catch { Dispose(); throw; }
        }

        private void ShowIcon()
        {
            _data.Flags = Callback | Icon | Tip;
            if (!Shell_NotifyIcon(Add, ref _data)) Shell_NotifyIcon(Modify, ref _data);
        }

        public void Toast(string text)
        {
            var data = _data;
            data.Flags = Info;
            data.Title = "SnapPin";
            data.Body = text.Length < 256 ? text : text.Substring(0, 254) + "…";
            data.InfoFlags = 1;
            data.Timeout = 2500;
            Shell_NotifyIcon(Modify, ref data);
        }

        public bool RegisterAll()
        {
            UnregisterAll();
            AppSettings cfg = AppSettings.Current;
            string[] keys = { "", cfg.CaptureHotkey, cfg.PinHotkey, cfg.ScrollHotkey, cfg.ColorHotkey,
                cfg.RulerHotkey, cfg.MagnifierHotkey, cfg.PassThroughHotkey };
            string[] names = { "", "区域截图", "贴图", "长截图", "取色", "屏幕标尺", "放大镜", "鼠标穿透" };
            var failed = new List<string>();
            _registered = true;
            for (int id = Capture; id <= PassThrough; id++)
            {
                if (string.IsNullOrWhiteSpace(keys[id])) continue;
                if (!HotkeyDef.Parse(keys[id]).Register(Handle, id))
                    failed.Add(names[id] + " " + keys[id]);
            }
            if (failed.Count == 0) return true;
            Toast("热键不可用：" + string.Join("、", failed) + "。可在设置中更换。");
            return false;
        }

        private void UnregisterAll()
        {
            if (!_registered) return;
            for (int id = Capture; id <= PassThrough; id++)
                NativeMethods.UnregisterHotKey(Handle, id);
            _registered = false;
        }

        private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
        {
            if (msg == _taskbarCreated && msg != 0) ShowIcon();
            else if (msg == TrayMessage)
            {
                if (l == (IntPtr)0x202) Dispatch(Capture); // WM_LBUTTONUP
                if (l == (IntPtr)0x205) Dispatch(Menu);    // WM_RBUTTONUP
            }
            else if (msg == NativeMethods.WM_HOTKEY)
            {
                // 已注册的组合键由系统送到此处，录制框收不到普通 KeyDown。
                // 只在录制框持有焦点时消费消息，切到其他应用后热键仍然可用。
                int data = unchecked((int)l.ToInt64());
                if (RecordKey?.Invoke((data >> 16) & 0xffff, (uint)(data & 0xf)) != true)
                    Dispatch(unchecked((int)w.ToInt64()));
            }
            else return DefWindowProc(hwnd, msg, w, l);
            return IntPtr.Zero;
        }

        private void Dispatch(int id)
        {
            if (id < Menu || id > PassThrough) return;
            if (Command != null) Command(id);
            else if (_first < 0)
            {
                _first = id;
                NativeMethods.PostMessage(Handle, 0, IntPtr.Zero, IntPtr.Zero);
            }
        }

        public int WaitForCommand()
        {
            while (_first < 0)
            {
                Message m;
                int status = GetMessage(out m, IntPtr.Zero, 0, 0);
                if (status < 0) throw new Win32Exception();
                if (status == 0) return -1;
                DispatchMessage(ref m);
            }
            return _first;
        }

        public void Dispose()
        {
            if (Handle != IntPtr.Zero)
            {
                UnregisterAll();
                Shell_NotifyIcon(Delete, ref _data);
                DestroyWindow(Handle);
                _data.Window = IntPtr.Zero;
            }
            if (_data.Image != IntPtr.Zero) NativeMethods.DestroyIcon(_data.Image);
            _data.Image = IntPtr.Zero;
            UnregisterClass(ClassName, _module);
            GC.KeepAlive(_procedure);
        }

        private delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public uint Style;
            public WindowProc Procedure;
            public int ClassExtra, WindowExtra;
            public IntPtr Module, Icon, Cursor, Background, Menu;
            public string Name;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Message
        {
            public IntPtr Window;
            public uint Id;
            public IntPtr WParam, LParam;
            public uint Time;
            public int X, Y;
            public uint Private;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NotifyData
        {
            public uint Size;
            public IntPtr Window;
            public uint Id, Flags, Message;
            public IntPtr Image;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string ToolTip;
            public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Body;
            public uint Timeout;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern ushort RegisterClass(ref WindowClass wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool UnregisterClass(string name, IntPtr module);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string name, string title, uint style,
            int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadImage(IntPtr instance, IntPtr name, uint type, int w, int h, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DefWindowProc(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterWindowMessage(string message);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr LoadIcon(IntPtr instance, IntPtr name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetMessage(out Message m, IntPtr hwnd, uint min, uint max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr DispatchMessage(ref Message m);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern bool Shell_NotifyIcon(uint action, ref NotifyData data);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(string file, int index, IntPtr large, out IntPtr small, uint count);
    }
}
