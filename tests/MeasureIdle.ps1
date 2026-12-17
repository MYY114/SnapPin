# 在独立的临时源码副本中测试。避免抢占日常热键、改写启动项和现有配置。
param([Parameter(Mandatory=$true)][string]$Source, [int]$Runs = 3)
$ErrorActionPreference = 'Stop'
if (!('IdleCheck' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class IdleCheck {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    public static extern IntPtr FindWindow(string cls, string title);
    public static IntPtr Locate(string title) { return FindWindow(null, title); }
    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr window, int msg, IntPtr w, IntPtr l);
}
'@
}
$root = Join-Path ([IO.Path]::GetTempPath()) ("SnapPinIdle-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root | Out-Null
try {
    foreach ($item in 'Assets','Core','UI','Program.cs','SnapPin.csproj','app.manifest') {
        Copy-Item -LiteralPath (Join-Path $Source $item) -Destination $root -Recurse
    }
    $app = Join-Path $root 'Core\AppSettings.cs'
    $program = Join-Path $root 'Program.cs'
    $text = [IO.File]::ReadAllText($app)
    $text = $text.Replace('Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)', 'AppDomain.CurrentDomain.BaseDirectory')
    $text = $text.Replace('public void ApplyAutoStart()', 'public void ApplyAutoStart() { } private void UnusedAutoStart()')
    if (!$text.Contains('UnusedAutoStart') -or !$text.Contains('AppDomain.CurrentDomain.BaseDirectory')) { throw 'Unable to isolate config' }
    [IO.File]::WriteAllText($app, $text)
    $text = [IO.File]::ReadAllText($program).Replace('SnapPin.SingleInstance.v1', [guid]::NewGuid().ToString())
    $text = $text.Replace('Application.EnableVisualStyles();','Application.EnableVisualStyles(); Application.ThreadException += (s,e) => System.IO.File.WriteAllText(AppDomain.CurrentDomain.BaseDirectory + "error.log",e.Exception.ToString());')
    [IO.File]::WriteAllText($program, $text)
    # 只给本轮唯一名称的隐藏窗口投递命令。替换真实截屏入口，保留消息循环和编辑器。
    $id = [guid]::NewGuid().ToString('N')
    $tray = Join-Path $root 'Core\TrayHost.cs'
    if (Test-Path -LiteralPath $tray) {
        $text = [IO.File]::ReadAllText($tray).Replace('ClassName, "SnapPin", 0', ('ClassName, "' + $id + '", 0'))
        [IO.File]::WriteAllText($tray, $text)
    }
    $form = Join-Path $root 'UI\MainForm.cs'
    $text = [IO.File]::ReadAllText($form).Replace('Text = "SnapPin";', ('Text = "' + $id + '";'))
    $pos = $text.IndexOf('private void Dispatch(int id)')
    if ($pos -lt 0) { throw 'Missing dispatch' }
    $text = $text.Insert($text.IndexOf('{', $pos) + 1, @'
            System.IO.File.WriteAllText(AppDomain.CurrentDomain.BaseDirectory + "received", id.ToString());
            if (id == 7) { ExitApp(); return; }
            if (id == 1) {
                var image = new Bitmap(1920,1080);
                using (var g = Graphics.FromImage(image)) g.Clear(Color.White);
                using (var f = new CaptureOverlay(image, new Rectangle(0,0,1920,1080), CaptureMode.Rect))
                    f.Exercise();
                System.IO.File.WriteAllText(AppDomain.CurrentDomain.BaseDirectory + "done", "ok");
                return;
            }
'@)
    [IO.File]::WriteAllText($form, $text)
    $overlay = Join-Path $root 'UI\CaptureOverlay.cs'
    $text = [IO.File]::ReadAllText($overlay).Replace('InstallEditorHotkeyHook();', '')
    $text = $text.Insert($text.IndexOf('protected override void Dispose(bool disposing)'), @'
        public void Exercise() {
            _sel = new Rectangle(0,0,1920,1080);
            EnterEditMode();
            _tool = EditorTool.Pen;
            for (int i=0; i<12; i++) {
                PushWorkUndo();
                DrawPen(new Point(20,10+70*i), new Point(280,30+70*i));
                EndAnnotationAction();
            }
            for (int i=0; i<12; i++) UndoWork();
            for (int i=0; i<12; i++) RedoWork();
        }
'@)
    [IO.File]::WriteAllText($overlay, $text)
    dotnet build (Join-Path $root 'SnapPin.csproj') -c Release -p:NuGetAudit=false | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    $bin = Join-Path $root 'bin\Release\net48'
    $settings = Join-Path $bin 'SnapPin'
    New-Item -ItemType Directory -Path $settings | Out-Null
    $k = 13
    'capture','pin','scroll','color','ruler','magnifier','passthrough' | ForEach-Object {
        "hotkey.$_=Ctrl+Alt+Shift+F$k"
        $k++
    } | Set-Content -Path (Join-Path $settings 'settings.ini') -Encoding Ascii
    foreach ($i in 1..$Runs) {
        $proc = Start-Process -FilePath (Join-Path $bin 'SnapPin.exe') -WindowStyle Hidden -PassThru
        try {
            Start-Sleep -Seconds 3
            $proc.Refresh()
            $cpu = $proc.TotalProcessorTime
            Start-Sleep -Seconds 5
            $proc.Refresh()
            if ($proc.HasExited) { throw "Process exited early" }
            'idle,{0:F2},{1:F2},{2:F2},{3:F2}' -f ($proc.PeakWorkingSet64 / 1MB), ($proc.WorkingSet64 / 1MB), ($proc.PrivateMemorySize64 / 1MB), ($proc.TotalProcessorTime - $cpu).TotalMilliseconds
            $hwnd = [IdleCheck]::Locate($id)
            if ($hwnd -eq [IntPtr]::Zero -or ![IdleCheck]::PostMessage($hwnd, 0x312, [IntPtr]1, [IntPtr]::Zero)) { throw 'Tray unavailable' }
            $done = Join-Path $bin 'done'
            $watch = [Diagnostics.Stopwatch]::StartNew()
            while (!(Test-Path -LiteralPath $done)) {
                $errorLog = Join-Path $bin 'error.log'
                if (Test-Path -LiteralPath $errorLog) { throw [IO.File]::ReadAllText($errorLog) }
                if ($watch.Elapsed.TotalSeconds -gt 12 -or $proc.HasExited) {
                    $ack = Test-Path -LiteralPath (Join-Path $bin 'received')
                    throw "Activation failed. Command received = $ack"
                }
                Start-Sleep -Milliseconds 100
            }
            Remove-Item -LiteralPath $done
            Start-Sleep -Seconds 5
            $proc.Refresh()
            'warm,{0:F2},{1:F2},{2:F2}' -f ($proc.PeakWorkingSet64 / 1MB), ($proc.WorkingSet64 / 1MB), ($proc.PrivateMemorySize64 / 1MB)
            if (![IdleCheck]::PostMessage($hwnd, 0x312, [IntPtr]7, [IntPtr]::Zero) -or !$proc.WaitForExit(5000)) { throw 'Exit failed' }
        } finally {
            if (!$proc.HasExited) { $proc.Kill(); $proc.WaitForExit() }
            $proc.Dispose()
        }
    }
} finally {
    if ((Resolve-Path -LiteralPath $root).Path -eq $root -and (Split-Path -Leaf $root) -match '^SnapPinIdle-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
