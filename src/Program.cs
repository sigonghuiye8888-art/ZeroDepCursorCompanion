using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ZeroDepCursorCompanion
{
    internal static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll", SetLastError = true)] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll", SetLastError = true)] public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern IntPtr LoadCursorFromFile(string lpFileName);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr CopyCursor(IntPtr hCursor);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool SetSystemCursor(IntPtr hCursor, uint id);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SystemParametersInfo(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);
        [DllImport("user32.dll")] public static extern bool DestroyCursor(IntPtr hCursor);
    }

    internal sealed class Heart
    {
        public double X, Y, Vx, Vy, Life, MaxLife, Size, Rot, RotV;
    }

    // Custom-drawn surface: shadow, optional 1px outline, sprite, hearts, fps.
    internal sealed class Stage : FrameworkElement
    {
        public BitmapSource Frame;
        public BitmapSource Outline;
        public bool ShowOutline;
        public bool Mirror;          // run art faces left; mirror to face right
        public double CharSize = 110; // display height in DIP
        public double TiltDeg;
        public double ScaleX = 1, ScaleY = 1;
        public double JumpPx;         // current height above ground
        public string FpsText;
        public double PixelsPerDip = 1.0;        // null = hidden
        public readonly List<Heart> Hearts = new List<Heart>();
        private static readonly Geometry HeartGeo = BuildHeart();

        private static Geometry BuildHeart()
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(0, 3), true, true);
                c.BezierTo(new Point(-6, -3), new Point(-3, -8), new Point(0, -4), true, false);
                c.BezierTo(new Point(3, -8), new Point(6, -3), new Point(0, 3), true, false);
            }
            g.Freeze();
            return g;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0 || Frame == null) return;
            double cx = w / 2.0;
            double feetY = h * 0.80;
            double s = CharSize;

            // Contact shadow: shrinks and fades with jump height.
            double jumpRatio = Math.Min(1.0, JumpPx / 30.0);
            double shW = s * 0.52 * (1.0 - 0.45 * jumpRatio);
            double shH = s * 0.11 * (1.0 - 0.45 * jumpRatio);
            RadialGradientBrush shadow = new RadialGradientBrush(
                Color.FromArgb((byte)(95 * (1.0 - 0.65 * jumpRatio)), 20, 16, 24),
                Color.FromArgb(0, 20, 16, 24));
            dc.DrawEllipse(shadow, null, new Point(cx, feetY + 2), shW / 2, shH / 2);

            Rect dst = new Rect(cx - s / 2, feetY - s - JumpPx, s, s);
            dc.PushTransform(new RotateTransform(TiltDeg, cx, feetY - JumpPx));
            dc.PushTransform(new ScaleTransform((Mirror ? -1 : 1) * ScaleX, ScaleY, cx, feetY - JumpPx));

            if (ShowOutline && Outline != null)
            {
                // 1px soft light outline: silhouette stamped in 8 directions.
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (dx == 0 && dy == 0) continue;
                        dc.DrawImage(Outline, new Rect(dst.X + dx, dst.Y + dy, dst.Width, dst.Height));
                    }
            }
            dc.DrawImage(Frame, dst);
            dc.Pop();
            dc.Pop();

            // Hearts (positions are relative to character centre / feet).
            foreach (Heart p in Hearts)
            {
                double a = Math.Max(0, Math.Min(1, p.Life / p.MaxLife));
                Brush b = new SolidColorBrush(Color.FromArgb((byte)(220 * a), 244, 114, 182));
                dc.PushTransform(new TranslateTransform(cx + p.X, feetY - s * 0.72 + p.Y));
                dc.PushTransform(new RotateTransform(p.Rot));
                dc.PushTransform(new ScaleTransform(p.Size, p.Size));
                dc.DrawGeometry(b, null, HeartGeo);
                dc.Pop(); dc.Pop(); dc.Pop();
            }

            if (!string.IsNullOrEmpty(FpsText))
            {
                double pixelsPerDip = PixelsPerDip; // cached after Loaded
                FormattedText ft = new FormattedText(FpsText,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12,
                    new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)),
                    pixelsPerDip);
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)), null,
                    new Rect(4, 4, ft.Width + 10, ft.Height + 6));
                dc.DrawText(ft, new Point(9, 7));
            }
        }
    }

    internal sealed class MainWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int VK_LBUTTON = 0x01;
        private const uint OCR_NORMAL = 32512;
        private const uint SPI_SETCURSORS = 0x0057;
        private const uint SPIF_SENDCHANGE = 0x02;

        private readonly Stage stage = new Stage();
        private readonly Dictionary<string, BitmapSource[]> anims = new Dictionary<string, BitmapSource[]>();
        private readonly Dictionary<BitmapSource, BitmapSource> outlines = new Dictionary<BitmapSource, BitmapSource>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Random rng = new Random();
        private Forms.NotifyIcon tray;

        private double lastT;
        private Vector pos;        // feet position, DIP
        private Vector vel;
        private Vector lastCursor;
        private bool haveCursor;
        private double cursorStillTime;
        private double sideSign = 1; // +1 character right of cursor, -1 left
        private double tilt, tiltVel;
        private bool mirror;
        private bool paused;
        private bool showFps;
        private double fpsEma = 60, fpsUiTimer;
        private double animTime;
        private string state = "idle"; // idle run wave scratch walk click
        private double theaterTimer;   // time left in current theater act
        private double theaterPause;   // pause between acts
        private double walkPhase;
        private double jumpT = -1;     // <0 not jumping
        private double squashT = -1;
        private bool prevLButton;
        private bool cursorHosted;
        private double charSize = 110;

        public MainWindow()
        {
            Title = "ZeroDepCursorCompanion";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;
            Content = stage;
            RenderOptions.SetBitmapScalingMode(stage, BitmapScalingMode.HighQuality);
            ApplySize();
            LoadAnims();
            pos = new Vector(SystemParameters.PrimaryScreenWidth / 2, SystemParameters.PrimaryScreenHeight / 2);
            SourceInitialized += OnSourceInitialized;
            Loaded += delegate { stage.PixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip; BuildTray(); CompositionTarget.Rendering += OnFrame; };
            Closed += delegate { RestoreCursor(); if (tray != null) { tray.Visible = false; tray.Dispose(); } };
        }

        private void ApplySize()
        {
            // >=30% transparent padding on every side of the character.
            Width = charSize * 1.7;
            Height = charSize * 1.7;
            stage.CharSize = charSize;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(hwnd, GWL_EXSTYLE);
            Native.SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        private BitmapSource LoadPng(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Stream s = asm.GetManifestResourceStream("assets." + name + ".png");
            if (s == null)
                throw new InvalidOperationException("Embedded resource missing: assets." + name + ".png");
            using (s)
            {
                BitmapImage img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.StreamSource = s;
                img.EndInit();
                img.Freeze();
                return img;
            }
        }

        private void LoadAnims()
        {
            string[] names = { "idle", "run", "wave", "scratch", "click" };
            int[] counts = { 3, 4, 4, 4, 3 };
            for (int i = 0; i < names.Length; i++)
            {
                BitmapSource[] frames = new BitmapSource[counts[i]];
                for (int f = 0; f < counts[i]; f++)
                    frames[f] = LoadPng(names[i] + "." + names[i] + "_" + (f + 1));
                anims[names[i]] = frames;
            }
            stage.Frame = anims["idle"][0];
        }

        private BitmapSource OutlineOf(BitmapSource src)
        {
            BitmapSource cached;
            if (outlines.TryGetValue(src, out cached)) return cached;
            FormatConvertedBitmap conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
            int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
            byte[] px = new byte[stride * h];
            conv.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                byte a = px[i + 3];
                px[i] = 245; px[i + 1] = 242; px[i + 2] = 240;
                px[i + 3] = (byte)(a * 0.55);
            }
            BitmapSource sil = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
            sil.Freeze();
            outlines[src] = sil;
            return sil;
        }

        // ---------- tray ----------
        private void BuildTray()
        {
            tray = new Forms.NotifyIcon();
            tray.Text = "ZeroDep Cursor Companion";
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                    tray.Icon = new Drawing.Icon(s);
            }
            catch { tray.Icon = Drawing.SystemIcons.Application; }

            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();

            Forms.ToolStripMenuItem pause = new Forms.ToolStripMenuItem("暂停 / 恢复");
            pause.Click += delegate { paused = !paused; pause.Checked = paused; };
            menu.Items.Add(pause);

            Forms.ToolStripMenuItem sizeMenu = new Forms.ToolStripMenuItem("尺寸");
            AddSizeItem(sizeMenu, "小", 80);
            AddSizeItem(sizeMenu, "中", 110);
            AddSizeItem(sizeMenu, "大", 140);
            menu.Items.Add(sizeMenu);

            Forms.ToolStripMenuItem outline = new Forms.ToolStripMenuItem("深色壁纸 1px 微轮廓");
            outline.Checked = false; // default off
            outline.Click += delegate { outline.Checked = !outline.Checked; stage.ShowOutline = outline.Checked; };
            menu.Items.Add(outline);

            Forms.ToolStripMenuItem host = new Forms.ToolStripMenuItem("一键托管纯净箭头");
            host.Click += delegate
            {
                if (cursorHosted) { RestoreCursor(); host.Checked = false; }
                else { host.Checked = HostCursor(); }
            };
            menu.Items.Add(host);

            Forms.ToolStripMenuItem autostart = new Forms.ToolStripMenuItem("开机自启");
            autostart.Checked = IsAutostart();
            autostart.Click += delegate { autostart.Checked = !autostart.Checked; SetAutostart(autostart.Checked); };
            menu.Items.Add(autostart);

            Forms.ToolStripMenuItem fps = new Forms.ToolStripMenuItem("显示实时帧率");
            fps.Click += delegate { showFps = !showFps; fps.Checked = showFps; if (!showFps) stage.FpsText = null; };
            menu.Items.Add(fps);

            menu.Items.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem exit = new Forms.ToolStripMenuItem("退出");
            exit.Click += delegate { Close(); };
            menu.Items.Add(exit);

            tray.ContextMenuStrip = menu;
            tray.Visible = true;
        }

        private void AddSizeItem(Forms.ToolStripMenuItem parent, string label, double size)
        {
            Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
            item.Checked = Math.Abs(charSize - size) < 0.1;
            item.Click += delegate
            {
                charSize = size;
                ApplySize();
                foreach (Forms.ToolStripItem it in parent.DropDownItems)
                {
                    Forms.ToolStripMenuItem mi = it as Forms.ToolStripMenuItem;
                    if (mi != null) mi.Checked = (mi == item);
                }
            };
            parent.DropDownItems.Add(item);
        }

        private bool IsAutostart()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                return k != null && k.GetValue("ZeroDepCursorCompanion") != null;
        }

        private void SetAutostart(bool on)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (on) k.SetValue("ZeroDepCursorCompanion", "\"" + Assembly.GetExecutingAssembly().Location + "\"");
                else k.DeleteValue("ZeroDepCursorCompanion", false);
            }
        }

        // ---------- cursor hosting ----------
        private bool HostCursor()
        {
            try
            {
                string tmp = Path.Combine(Path.GetTempPath(), "zerodep-arrow.cur");
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("arrow.cur"))
                {
                    if (s == null) return false;
                    using (FileStream fs = File.Create(tmp)) s.CopyTo(fs);
                }
                IntPtr cur = Native.LoadCursorFromFile(tmp);
                if (cur == IntPtr.Zero) return false;
                IntPtr copy = Native.CopyCursor(cur); // system takes ownership of what we pass
                Native.DestroyCursor(cur);
                if (copy == IntPtr.Zero) return false;
                cursorHosted = Native.SetSystemCursor(copy, OCR_NORMAL);
                return cursorHosted;
            }
            catch { return false; }
        }

        private void RestoreCursor()
        {
            if (!cursorHosted) return;
            Native.SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_SENDCHANGE);
            cursorHosted = false;
        }

        // ---------- main loop ----------
        private Point CursorDip()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            Point pt = new Point(p.X, p.Y);
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
                pt = src.CompositionTarget.TransformFromDevice.Transform(pt);
            return pt;
        }

        private TimeSpan lastRenderTime = TimeSpan.MinValue;
        private void OnFrame(object sender, EventArgs e)
        {
            RenderingEventArgs re = e as RenderingEventArgs;
            if (re != null)
            {
                if (re.RenderingTime == lastRenderTime) return; // same-frame dedup
                lastRenderTime = re.RenderingTime;
            }
            double now = clock.Elapsed.TotalSeconds;
            double dt = now - lastT;
            lastT = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05; // tab-out / hitch guard; physics substeps below
            fpsEma = fpsEma * 0.92 + (1.0 / Math.Max(dt, 0.0001)) * 0.08;
            if (paused) return;
            animTime += dt;

            Point cur = CursorDip();
            Vector cursor = new Vector(cur.X, cur.Y);
            double cursorSpeed = haveCursor ? (cursor - lastCursor).Length / dt : 0;
            if (haveCursor && (cursor - lastCursor).Length > 1.5) cursorStillTime = 0;
            else cursorStillTime += dt;
            lastCursor = cursor; haveCursor = true;

            // Edge-aware side switching with hysteresis.
            double margin = charSize * 1.1;
            double scrL = SystemParameters.VirtualScreenLeft;
            double scrR = scrL + SystemParameters.VirtualScreenWidth;
            if (cursor.X > scrR - margin) sideSign = -1;
            else if (cursor.X < scrL + margin) sideSign = 1;

            Vector target = cursor + new Vector(sideSign * (charSize * 0.55 + 18), charSize * 0.55);
            bool theater = cursorStillTime > 2.5 && (target - pos).Length < 26;
            if (theater && state == "walk")
            {
                walkPhase += dt;
                target.X += Math.Sin(walkPhase * 1.6) * 34;
            }

            // Second-order spring-damper follow (substepped, refresh-rate independent).
            double k = 95.0, c = 2 * 0.72 * Math.Sqrt(k);
            int steps = Math.Max(1, (int)Math.Ceiling(dt / (1.0 / 240.0)));
            double h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                Vector acc = (target - pos) * k - vel * c;
                vel += acc * h;
                pos += vel * h;
            }

            // Facing: art faces left; mirror when moving right.
            if (vel.X > 40) mirror = true;
            else if (vel.X < -40) mirror = false;

            // Tilt from horizontal velocity, spring back to upright.
            double tiltTarget = Math.Max(-10, Math.Min(10, vel.X * 0.016));
            double tk = 140, tc = 2 * 0.55 * Math.Sqrt(tk);
            tiltVel += ((tiltTarget - tilt) * tk - tiltVel * tc) * dt;
            tilt += tiltVel * dt;

            // Click: parabolic hop + hearts.
            bool lb = (Native.GetAsyncKeyState(VK_LBUTTON) & 0x8000) != 0;
            if (lb && !prevLButton && jumpT < 0)
            {
                jumpT = 0;
                for (int i = 0; i < 10; i++)
                {
                    stage.Hearts.Add(new Heart
                    {
                        X = (rng.NextDouble() - 0.5) * charSize * 0.7,
                        Y = (rng.NextDouble() - 0.5) * 14,
                        Vx = (rng.NextDouble() - 0.5) * 46,
                        Vy = -(34 + rng.NextDouble() * 46),
                        Life = 0.9 + rng.NextDouble() * 0.5,
                        MaxLife = 1.2,
                        Size = 0.55 + rng.NextDouble() * 0.7,
                        Rot = (rng.NextDouble() - 0.5) * 40,
                        RotV = (rng.NextDouble() - 0.5) * 70
                    });
                }
            }
            prevLButton = lb;

            double jumpPx = 0, scaleX = 1, scaleY = 1;
            if (jumpT >= 0)
            {
                jumpT += dt;
                double t = jumpT / 0.45;
                if (t >= 1) { jumpT = -1; squashT = 0; }
                else jumpPx = 4 * 26 * t * (1 - t); // parabola, peak 26px
            }
            if (squashT >= 0)
            {
                squashT += dt;
                double t = squashT / 0.22;
                if (t >= 1) squashT = -1;
                else
                {
                    double sq = Math.Sin(t * Math.PI) * 0.09 * (1 - t);
                    scaleY = 1 - sq; scaleX = 1 + sq * 0.8;
                }
            }

            // Hearts physics (dt-driven, smooth at any refresh rate).
            for (int i = stage.Hearts.Count - 1; i >= 0; i--)
            {
                Heart p = stage.Hearts[i];
                p.Life -= dt;
                if (p.Life <= 0) { stage.Hearts.RemoveAt(i); continue; }
                p.Vy -= 26 * dt; // gentle float up, decelerating
                p.X += p.Vx * dt + Math.Sin((animTime + i) * 6) * 9 * dt;
                p.Y += p.Vy * dt;
                p.Rot += p.RotV * dt;
            }

            UpdateState(dt, cursorSpeed, (target - pos).Length, theater);

            // Breathing while calm; slight bob while running.
            if (state == "idle" || state == "wave" || state == "scratch")
            {
                double br = 1 + 0.02 * Math.Sin(animTime * Math.PI * 2 / 2.4);
                scaleY *= br; scaleX *= 1 - (br - 1) * 0.6;
            }
            else if (state == "run" || state == "walk")
            {
                jumpPx += Math.Abs(Math.Sin(animTime * 11)) * 2.5;
            }

            stage.Frame = CurrentFrame();
            stage.Outline = stage.ShowOutline ? OutlineOf(stage.Frame) : null;
            stage.Mirror = mirror;
            stage.TiltDeg = tilt;
            stage.ScaleX = scaleX; stage.ScaleY = scaleY;
            stage.JumpPx = jumpPx;

            fpsUiTimer += dt;
            if (showFps && fpsUiTimer > 0.25)
            {
                fpsUiTimer = 0;
                stage.FpsText = ((int)Math.Round(fpsEma)) + " FPS";
            }

            // Anchor: feet at window centre-x, 80% height; padding prevents clipping.
            Left = pos.X - Width / 2;
            Top = pos.Y - Height * 0.80;
            stage.InvalidateVisual();
        }

        private void UpdateState(double dt, double cursorSpeed, double dist, bool theater)
        {
            if (jumpT >= 0) { state = "click"; return; }
            if (!theater)
            {
                theaterTimer = 0; theaterPause = 0;
                state = (dist > 20 || cursorSpeed > 60) ? "run" : "idle";
                return;
            }
            // Idle theater: random acts with pauses between.
            if (theaterTimer > 0)
            {
                theaterTimer -= dt;
                if (theaterTimer <= 0) { state = "idle"; theaterPause = 1.5 + rng.NextDouble() * 1.5; }
                return;
            }
            if (theaterPause > 0) { theaterPause -= dt; state = "idle"; return; }
            string[] acts = { "idle", "walk", "wave", "scratch" };
            state = acts[rng.Next(acts.Length)];
            walkPhase = 0;
            theaterTimer = state == "walk" ? 3.2 : 2.2;
        }

        private BitmapSource CurrentFrame()
        {
            if (state == "click")
            {
                double t = jumpT < 0 ? 1 : jumpT / 0.45;
                int idx = t < 0.25 ? 0 : (t < 0.75 ? 1 : 2);
                return anims["click"][idx];
            }
            if (state == "run" || state == "walk")
            {
                double fps = state == "walk" ? 6 : Math.Min(14, 7 + vel.Length / 90.0);
                return anims["run"][(int)(animTime * fps) % 4];
            }
            if (state == "wave") return anims["wave"][(int)(animTime * 6) % 4];
            if (state == "scratch") return anims["scratch"][(int)(animTime * 5) % 4];
            // idle: mostly open eyes, brief blink every ~3s
            double cyc = animTime % 3.0;
            if (cyc > 2.75 && cyc < 2.9) return anims["idle"][1];
            return anims["idle"][0];
        }
    }

    internal static class Program
    {
        private static void RestoreSystemCursors()
        {
            // SPI_SETCURSORS reloads system cursors; SetSystemCursor handles are
            // owned/destroyed by the system on success, so no DestroyCursor here.
            Native.SystemParametersInfo(0x0057, 0, IntPtr.Zero, 0x01);
        }

        private static Mutex singleInstance;

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            singleInstance = new Mutex(true, @"Local\ZeroDepCursorCompanion.SingleInstance", out createdNew);
            if (!createdNew) return; // already running: do not spawn a second instance
            try
            {
                AppDomain.CurrentDomain.ProcessExit += delegate { RestoreSystemCursors(); };
                AppDomain.CurrentDomain.UnhandledException += delegate { RestoreSystemCursors(); };
                Microsoft.Win32.SystemEvents.SessionEnding += delegate { RestoreSystemCursors(); };
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.Run(new MainWindow());
            }
            finally
            {
                singleInstance.ReleaseMutex();
                singleInstance.Dispose();
            }
        }
    }
}
