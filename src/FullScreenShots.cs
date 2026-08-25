// ============================================================================
//  FullScreenShots — Press PrintScreen, get a full-screen PNG. That's it.
// ---------------------------------------------------------------------------
//  Pressing PrtScn normally opens Snipping Tool on Windows 11. This tiny
//  background app remaps the key so every press silently saves a lossless,
//  native-resolution PNG of ALL monitors to  <Pictures>\Screenshots\
//
//  Feedback per press : brief white flash + shutter ding + thumbnail toast
//                       (bottom-right, auto-dismisses in ~1.8 s)
//  Persistence        : installer registers a per-user Startup shortcut and
//                       a 60-second self-heal Scheduled Task.
//  Requirements       : Windows 10/11 with .NET Framework 4.x (preinstalled).
//                       No admin rights. No external dependencies.
//
//  Build (see installer\install.bat):
//    csc /target:winexe /r:System.Windows.Forms.dll /r:System.Drawing.dll ^
//        FullScreenShots.cs
// ============================================================================

using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace FullScreenShots
{
    internal static class VersionInfo
    {
        public const string App = "1.0.0";
    }

    static class Program
    {
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll")] private static extern IntPtr GetModuleHandle(string lpModuleName);

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int VK_SNAPSHOT = 0x2C;   // PrintScreen

        static Mutex _mutex;
        static IntPtr _hook = IntPtr.Zero;
        static LowLevelKeyboardProc _proc;
        static DateTime _lastFire = DateTime.MinValue;
        static System.Drawing.Bitmap _bmp;
        static readonly object _capLock = new object();
        static string _shutterWav;

#pragma warning disable 649   // fields are populated by the OS via Marshal.PtrToStructure
        struct KBDLLHOOKSTRUCT { public uint vkCode; public uint scanCode; public uint flags; public uint time; public IntPtr extraInfo; }
#pragma warning restore 649

        delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        class HotkeyWindow : NativeWindow
        {
            public HotkeyWindow() { this.CreateHandle(new CreateParams()); }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0312) { Program.OnPrintScreen(); }  // WM_HOTKEY (backup path)
                base.WndProc(ref m);
            }
        }

        [STAThread]
        static void Main()
        {
            bool createdNew;
            _mutex = new Mutex(true, "FullScreenShots_7E19", out createdNew);
            if (!createdNew) return;                 // already running
            try { SetProcessDPIAware(); } catch {}   // true pixel resolution on scaled displays

            _shutterWav = FindShutterSound();

            var win = new HotkeyWindow();
            bool hkOk = false;
            try { hkOk = RegisterHotKey(win.Handle, 1, 0, VK_SNAPSHOT); } catch {}

            _proc = HookProc;
            _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);

            Log((hkOk ? "HotKey registered. " : "HotKey NOT registered (using hook only). ")
              + (_hook != IntPtr.Zero ? "Low-level keyboard hook installed." : "HOOK INSTALLATION FAILED"));

            // Pre-warm: pay the one-time GDI+/JIT cost NOW so even the very
            // first press after login runs at full speed. (No file, no feedback.)
            try { Capture(saveFile: false, feedback: false); Log("Pre-warm done."); }
            catch (Exception ex) { Log("Pre-warm failed: " + ex.Message); }

            Application.Run();  // message loop keeps both the hotkey window and the hook fed
        }

        // Pick a short, camera-like system sound across Windows versions.
        static string FindShutterSound()
        {
            string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[][] options =
            {
                new[] { "dm", "Camera Shutter.wav" },
                new[] { "Ring05.wav" },          // short, subtle
                new[] { "Windows Ding.wav" },    // universal fallback
                new[] { "ding.wav" },
            };
            foreach (var opt in options)
            {
                if (opt.Length == 2)
                {
                    string p = Path.Combine(windir, "Media", opt[0], opt[1]);
                    if (File.Exists(p)) return p;
                }
                else
                {
                    string p = Path.Combine(windir, "Media", opt[0]);
                    if (File.Exists(p)) return p;
                }
            }
            return null;   // silent mode if nothing found
        }

        static IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                KBDLLHOOKSTRUCT s = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if (s.vkCode == VK_SNAPSHOT) OnPrintScreen();
            }
            return CallNextHookEx(_hook, nCode, wParam, lParam);
        }

        // Single entry point for both detection paths; debounced so a press
        // seen by hook + hotkey only captures once.
        public static void OnPrintScreen()
        {
            var now = DateTime.Now;
            if ((now - _lastFire).TotalMilliseconds < 400) return;
            _lastFire = now;

            ThreadPool.QueueUserWorkItem(delegate { Capture(true, true); });
        }

        static void Capture(bool saveFile, bool feedback)
        {
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                string path = null;
                System.Drawing.Bitmap shotCopy = null;
                try
                {
                    var vs = SystemInformation.VirtualScreen;   // all monitors

                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
                        "Screenshots");
                    Directory.CreateDirectory(dir);
                    if (saveFile)
                        path = Path.Combine(dir,
                            DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + ".png");

                    lock (_capLock)
                    {
                        // Reuse the bitmap across captures (recreate only if the
                        // display resolution actually changed).
                        if (_bmp == null || _bmp.Width != vs.Width || _bmp.Height != vs.Height)
                        {
                            if (_bmp != null) _bmp.Dispose();
                            _bmp = new System.Drawing.Bitmap(vs.Width, vs.Height);
                        }
                        using (var g = System.Drawing.Graphics.FromImage(_bmp))
                        {
                            g.CopyFromScreen(vs.X, vs.Y, 0, 0, _bmp.Size);
                        }

                        if (!saveFile) return;   // pre-warm: grab only, write nothing

                        _bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
                        try { shotCopy = (System.Drawing.Bitmap)_bmp.Clone(); } catch {}
                    }

                    Log("Captured " + Path.GetFileName(path));

                    if (feedback && shotCopy != null)
                    {
                        string fname = Path.GetFileName(path);
                        var ui = new Thread(delegate() { ShowFeedback(shotCopy, fname); });
                        ui.SetApartmentState(ApartmentState.STA);
                        ui.IsBackground = true;
                        ui.Start();
                    }
                    return;
                }
                catch (Exception ex)
                {
                    Log("Capture attempt " + attempt + " failed: " + ex.Message);
                    if (shotCopy != null) try { shotCopy.Dispose(); } catch {}
                    Thread.Sleep(250);
                }
            }
        }

        // Runs on its own STA UI thread: ding + white flash + thumbnail toast.
        static void ShowFeedback(System.Drawing.Bitmap shot, string fname)
        {
            try
            {
                if (_shutterWav != null)
                {
                    var sp = new System.Media.SoundPlayer(_shutterWav);
                    sp.Play();   // async, non-blocking
                }
            }
            catch {}

            // White flash across all monitors (~110 ms)
            try
            {
                var vs = SystemInformation.VirtualScreen;
                var flash = new Form();
                flash.FormBorderStyle = FormBorderStyle.None;
                flash.StartPosition = FormStartPosition.Manual;
                flash.Bounds = new System.Drawing.Rectangle(vs.X, vs.Y, vs.Width, vs.Height);
                flash.BackColor = System.Drawing.Color.White;
                flash.Opacity = 0.45;
                flash.TopMost = true;
                flash.ShowInTaskbar = false;
                var ft = new System.Windows.Forms.Timer();
                ft.Interval = 110;
                ft.Tick += delegate { ft.Stop(); flash.Close(); };
                flash.Load += delegate { ft.Start(); };
                flash.Show();
                Application.Run(flash);
            }
            catch {}

            // Thumbnail toast, bottom-right (~1.8 s; click to dismiss)
            try
            {
                var toast = new ToastForm(shot, fname);
                toast.Show();
                Application.Run(toast);
            }
            catch {}
            finally { try { shot.Dispose(); } catch {} }
        }

        static void Log(string msg)
        {
            try
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "FullScreenShots");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"),
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + msg + "\r\n");
            }
            catch {}
        }
    }

    internal class ToastForm : Form
    {
        private readonly System.Drawing.Bitmap _shot;
        private readonly string _fname;
        private readonly int _w, _h;

        public ToastForm(System.Drawing.Bitmap shot, string fname)
        {
            _shot = shot;
            _fname = fname;
            _w = 220;
            _h = Math.Max(40, (int)Math.Round(220f * shot.Height / Math.Max(1, shot.Width)));

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = System.Drawing.Color.FromArgb(28, 28, 30);
            DoubleBuffered = true;

            var wa = Screen.PrimaryScreen.WorkingArea;
            Bounds = new System.Drawing.Rectangle(
                wa.Right - _w - 24,
                wa.Bottom - _h - 34,
                _w, _h + 26);

            var t = new System.Windows.Forms.Timer();
            t.Interval = 1800;
            t.Tick += delegate { t.Stop(); Close(); };
            Load += delegate { t.Start(); };
            Click += delegate { Close(); };

            Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.InterpolationMode =
                    System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                e.Graphics.DrawImage(_shot, new System.Drawing.Rectangle(2, 2, _w - 4, _h - 4));
                using (var fnt = new System.Drawing.Font("Segoe UI", 8.25f))
                    e.Graphics.DrawString(fname + "   saved",
                        fnt, System.Drawing.Brushes.White, 4, _h + 3);
            };
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            try { _shot.Dispose(); } catch {}
        }
    }
}
