using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ZeroDepCursorCompanion
{
    // Custom-drawn surface inside the fixed 260x260 DIP window:
    // shadow, optional 1px outline, sprite, vector particles, bubble, fps.
    internal sealed class Stage : FrameworkElement
    {
        public const double WindowSize = 260;
        public BitmapSource Frame;
        public BitmapSource Outline;
        public bool ShowOutline;
        public bool Mirror;
        public double CharSize = 110;
        public double TiltDeg;
        public double ScaleX = 1, ScaleY = 1;
        public double JumpPx;
        public string FpsText;
        public string Bubble;
        public bool ShowDragHint;
        public double PixelsPerDip = 1.0;
        public List<Particle> Particles = new List<Particle>();

        private static readonly Geometry HeartGeo = BuildHeart();
        private static readonly Geometry BoltGeo = BuildBolt();
        private static readonly Typeface UiTypeface = new Typeface("Segoe UI");
        private static readonly Brush FpsBg = Frozen(new SolidColorBrush(Color.FromArgb(140, 0, 0, 0)));
        private static readonly Brush FpsFg = Frozen(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)));
        private static readonly Brush BubbleBg = Frozen(new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)));
        private static readonly Brush BubbleFg = Frozen(new SolidColorBrush(Color.FromArgb(255, 40, 40, 48)));
        private static readonly Pen DragPen = BuildDragPen();

        private static Brush Frozen(SolidColorBrush b) { b.Freeze(); return b; }

        private static Pen BuildDragPen()
        {
            Pen p = new Pen(new SolidColorBrush(Color.FromArgb(170, 120, 170, 255)), 1.5);
            p.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
            p.Freeze();
            return p;
        }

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

        private static Geometry BuildBolt()
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(2, -11), true, true);
                c.LineTo(new Point(-5, 1), true, false);
                c.LineTo(new Point(-1, 1), true, false);
                c.LineTo(new Point(-2, 11), true, false);
                c.LineTo(new Point(5, -1), true, false);
                c.LineTo(new Point(1, -1), true, false);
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
            shadow.Freeze();
            dc.DrawEllipse(shadow, null, new Point(cx, feetY + 2), shW / 2, shH / 2);

            Rect dst = new Rect(cx - s / 2, feetY - s - JumpPx, s, s);
            dc.PushTransform(new RotateTransform(TiltDeg, cx, feetY - JumpPx));
            dc.PushTransform(new ScaleTransform((Mirror ? -1 : 1) * ScaleX, ScaleY, cx, feetY - JumpPx));
            if (ShowOutline && Outline != null)
            {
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

            if (ShowDragHint)
                dc.DrawRoundedRectangle(null, DragPen,
                    new Rect(cx - s * 0.62, feetY - s - 8, s * 1.24, s + 16), 10, 10);

            // Vector particles, all constrained to the 260x260 window.
            foreach (Particle p in Particles)
            {
                double a = Math.Max(0, Math.Min(1, p.Life / p.MaxLife));
                double px = cx + p.X, py = feetY + p.Y;
                if (p.Kind == 0)
                {
                    SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(220 * a), 244, 114, 182));
                    b.Freeze();
                    dc.PushTransform(new TranslateTransform(px, py));
                    dc.PushTransform(new RotateTransform(p.Rot));
                    dc.PushTransform(new ScaleTransform(p.Size, p.Size));
                    dc.DrawGeometry(b, null, HeartGeo);
                    dc.Pop(); dc.Pop(); dc.Pop();
                }
                else if (p.Kind == 2)
                {
                    SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(235 * a), 250, 204, 21));
                    b.Freeze();
                    dc.PushTransform(new TranslateTransform(px, py));
                    dc.DrawGeometry(b, null, BoltGeo);
                    dc.Pop();
                }
                else
                {
                    SolidColorBrush b = new SolidColorBrush(Color.FromArgb((byte)(190 * a), 148, 163, 184));
                    b.Freeze();
                    FormattedText ft = new FormattedText("Zzz",
                        System.Globalization.CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, UiTypeface, 13, b, PixelsPerDip);
                    dc.DrawText(ft, new Point(px, py));
                }
            }

            if (!string.IsNullOrEmpty(Bubble))
            {
                FormattedText ft = new FormattedText(Bubble,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, UiTypeface, 13, BubbleFg, PixelsPerDip);
                double bw = ft.Width + 18, bh = ft.Height + 10;
                double bx = Math.Max(4, Math.Min(w - bw - 4, cx - bw / 2));
                double by = Math.Max(4, feetY - s - bh - 14);
                dc.DrawRoundedRectangle(BubbleBg, null, new Rect(bx, by, bw, bh), 9, 9);
                dc.DrawText(ft, new Point(bx + 9, by + 5));
            }

            if (!string.IsNullOrEmpty(FpsText))
            {
                FormattedText ft = new FormattedText(FpsText,
                    System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, UiTypeface, 12, FpsFg, PixelsPerDip);
                double bw = ft.Width + 12, bh = ft.Height + 6;
                double bx = (w - bw) / 2, by = h - bh - 6; // bottom centre
                dc.DrawRoundedRectangle(FpsBg, null, new Rect(bx, by, bw, bh), 6, 6);
                dc.DrawText(ft, new Point(bx + 6, by + 3));
            }
        }
    }

    internal sealed class MainWindow : Window
    {
        private const int HotkeyId = 1;

        private readonly Stage stage = new Stage();
        private readonly PhysicsEngine physics = new PhysicsEngine();
        private readonly Settings settings = Settings.Load();
        private readonly Dictionary<string, BitmapSource[]> anims = new Dictionary<string, BitmapSource[]>();
        private readonly Dictionary<BitmapSource, BitmapSource> outlines = new Dictionary<BitmapSource, BitmapSource>();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private Forms.NotifyIcon tray;
        private IntPtr hwnd;
        private HwndSource hwndSource;
        private bool hotkeyRegistered;

        private double lastT;
        private TimeSpan lastRenderTime = TimeSpan.MinValue;
        private double lastGateT;
        private double dpiScaleX = 1, dpiScaleY = 1; // cached TransformToDevice
        private bool paused;
        private bool showFps;
        private double fpsEma = 60, fpsUiTimer;
        private bool prevLButton;
        private bool cursorHosted;
        private double charSize = 110;

        // Alt-drag state
        private bool dragArmed;   // WS_EX_TRANSPARENT temporarily removed
        private bool dragging;
        private Vector grabOffset;
        private readonly List<Vector> dragSamples = new List<Vector>();
        private readonly List<double> dragSampleTimes = new List<double>();

        // Perch / power polling timers
        private double perchTimer, powerTimer;
        private bool wasOnAc = true;

        // Pomodoro
        private double pomodoroLeft = -1;
        private CompanionMode modeBeforePomodoro = CompanionMode.Follow;

        // Tray check-state items
        private Forms.ToolStripMenuItem modeFollowItem, modePinnedItem, modePerchItem;
        private Forms.ToolStripMenuItem capAutoItem, cap120Item, cap60Item;
        private Forms.ToolStripMenuItem pomo25Item, pomo45Item;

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
            Width = Stage.WindowSize;   // fixed compact window, never fullscreen
            Height = Stage.WindowSize;
            Content = stage;
            RenderOptions.SetBitmapScalingMode(stage, BitmapScalingMode.Linear);
            LoadAnims();

            Rect wa = SystemParameters.WorkArea;
            physics.Mode = settings.Mode;
            physics.PinPos = new Vector(
                wa.Left + settings.PinNormX * wa.Width,
                wa.Top + settings.PinNormY * wa.Height);
            physics.Pos = physics.Mode == CompanionMode.Follow
                ? new Vector(wa.Left + wa.Width / 2, wa.Top + wa.Height / 2)
                : physics.PinPos;
            stage.CharSize = charSize;
            stage.Particles = physics.Particles;

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate
            {
                CacheDpi();
                BuildTray();
                CompositionTarget.Rendering += OnFrame;
            };
            DpiChanged += delegate { CacheDpi(); };
            MouseLeftButtonDown += OnDragMouseDown;
            MouseMove += OnDragMouseMove;
            MouseLeftButtonUp += OnDragMouseUp;
            Closed += OnClosed;
        }

        private void CacheDpi()
        {
            // Read DPI only after Loaded (and on DpiChanged), then cache it.
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            stage.PixelsPerDip = dpi.PixelsPerDip;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                Matrix m = src.CompositionTarget.TransformToDevice;
                dpiScaleX = m.M11;
                dpiScaleY = m.M22;
            }
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
                ex | Native.WS_EX_TRANSPARENT | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            hwndSource = HwndSource.FromHwnd(hwnd);
            if (hwndSource != null) hwndSource.AddHook(WndProc);
            hotkeyRegistered = Native.RegisterHotKey(hwnd, HotkeyId,
                Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, Native.VK_P);
        }

        private IntPtr WndProc(IntPtr h, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                ToggleFollowPin();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void OnClosed(object sender, EventArgs e)
        {
            if (hotkeyRegistered && hwnd != IntPtr.Zero)
                Native.UnregisterHotKey(hwnd, HotkeyId);
            if (hwndSource != null) hwndSource.RemoveHook(WndProc);
            RestoreCursor();
            PersistSettings();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
        }

        private void PersistSettings()
        {
            Rect wa = SystemParameters.WorkArea;
            settings.Mode = physics.Mode;
            settings.PinNormX = Clamp01((physics.PinPos.X - wa.Left) / wa.Width);
            settings.PinNormY = Clamp01((physics.PinPos.Y - wa.Top) / wa.Height);
            settings.Save();
        }

        private static double Clamp01(double v)
        {
            if (v < 0) return 0;
            if (v > 1) return 1;
            return v;
        }

        // ---------- assets ----------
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

            Forms.ToolStripMenuItem modeMenu = new Forms.ToolStripMenuItem("常驻模式");
            modeFollowItem = AddModeItem(modeMenu, "跟随鼠标", CompanionMode.Follow);
            modePinnedItem = AddModeItem(modeMenu, "固定位置", CompanionMode.Pinned);
            modePerchItem = AddModeItem(modeMenu, "窗口停靠", CompanionMode.Perch);
            menu.Items.Add(modeMenu);

            Forms.ToolStripMenuItem capMenu = new Forms.ToolStripMenuItem("帧率档位");
            capAutoItem = AddCapItem(capMenu, "自动", 0);
            cap120Item = AddCapItem(capMenu, "锁 120 FPS", 120);
            cap60Item = AddCapItem(capMenu, "锁 60 FPS", 60);
            menu.Items.Add(capMenu);

            Forms.ToolStripMenuItem pomoMenu = new Forms.ToolStripMenuItem("专注计时");
            pomo25Item = AddPomodoroItem(pomoMenu, "25 分钟", 25 * 60);
            pomo45Item = AddPomodoroItem(pomoMenu, "45 分钟", 45 * 60);
            Forms.ToolStripMenuItem pomoCancel = new Forms.ToolStripMenuItem("取消");
            pomoCancel.Click += delegate { CancelPomodoro(); };
            pomoMenu.DropDownItems.Add(pomoCancel);
            menu.Items.Add(pomoMenu);

            Forms.ToolStripMenuItem pause = new Forms.ToolStripMenuItem("暂停 / 恢复");
            pause.Click += delegate { paused = !paused; pause.Checked = paused; };
            menu.Items.Add(pause);

            Forms.ToolStripMenuItem sizeMenu = new Forms.ToolStripMenuItem("尺寸");
            AddSizeItem(sizeMenu, "小", 80);
            AddSizeItem(sizeMenu, "中", 110);
            AddSizeItem(sizeMenu, "大", 140);
            menu.Items.Add(sizeMenu);

            Forms.ToolStripMenuItem outline = new Forms.ToolStripMenuItem("深色壁纸 1px 微轮廓");
            outline.Checked = false;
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
            RefreshTrayChecks();
        }

        private Forms.ToolStripMenuItem AddModeItem(Forms.ToolStripMenuItem parent, string label, CompanionMode mode)
        {
            Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
            item.Click += delegate { SetMode(mode); };
            parent.DropDownItems.Add(item);
            return item;
        }

        private Forms.ToolStripMenuItem AddCapItem(Forms.ToolStripMenuItem parent, string label, int cap)
        {
            Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
            item.Click += delegate
            {
                settings.FpsCap = cap;
                PersistSettings();
                RefreshTrayChecks();
            };
            parent.DropDownItems.Add(item);
            return item;
        }

        private Forms.ToolStripMenuItem AddPomodoroItem(Forms.ToolStripMenuItem parent, string label, double seconds)
        {
            Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
            item.Click += delegate { StartPomodoro(seconds); };
            parent.DropDownItems.Add(item);
            return item;
        }

        private void AddSizeItem(Forms.ToolStripMenuItem parent, string label, double size)
        {
            Forms.ToolStripMenuItem item = new Forms.ToolStripMenuItem(label);
            item.Checked = Math.Abs(charSize - size) < 0.1;
            item.Click += delegate
            {
                charSize = size;
                stage.CharSize = charSize;
                foreach (Forms.ToolStripItem it in parent.DropDownItems)
                {
                    Forms.ToolStripMenuItem mi = it as Forms.ToolStripMenuItem;
                    if (mi != null) mi.Checked = (mi == item);
                }
            };
            parent.DropDownItems.Add(item);
        }

        private void RefreshTrayChecks()
        {
            if (modeFollowItem == null) return;
            modeFollowItem.Checked = physics.Mode == CompanionMode.Follow;
            modePinnedItem.Checked = physics.Mode == CompanionMode.Pinned;
            modePerchItem.Checked = physics.Mode == CompanionMode.Perch;
            capAutoItem.Checked = settings.FpsCap == 0;
            cap120Item.Checked = settings.FpsCap == 120;
            cap60Item.Checked = settings.FpsCap == 60;
            pomo25Item.Checked = pomodoroLeft > 20 * 60;
            pomo45Item.Checked = pomodoroLeft > 40 * 60;
        }

        private void SetMode(CompanionMode mode)
        {
            if (mode == CompanionMode.Pinned) physics.PinPos = physics.Pos;
            physics.Mode = mode;
            PersistSettings();
            RefreshTrayChecks();
        }

        private void ToggleFollowPin()
        {
            if (physics.Mode == CompanionMode.Follow) SetMode(CompanionMode.Pinned);
            else SetMode(CompanionMode.Follow);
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

        // ---------- pomodoro ----------
        private void StartPomodoro(double seconds)
        {
            if (pomodoroLeft < 0 && !physics.IsCelebrating)
                modeBeforePomodoro = physics.Mode;
            pomodoroLeft = seconds;
            physics.EndCelebration();
            physics.PinPos = physics.Pos;
            physics.Mode = CompanionMode.Pinned; // quiet company while focusing
            RefreshTrayChecks();
        }

        private void CancelPomodoro()
        {
            pomodoroLeft = -1;
            if (physics.IsCelebrating)
            {
                physics.EndCelebration();
                SetMode(modeBeforePomodoro);
            }
            RefreshTrayChecks();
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
                cursorHosted = Native.SetSystemCursor(copy, Native.OCR_NORMAL);
                return cursorHosted;
            }
            catch { return false; }
        }

        private void RestoreCursor()
        {
            if (!cursorHosted) return;
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, Native.SPIF_SENDCHANGE);
            cursorHosted = false;
        }

        // ---------- Alt drag ----------
        private void SetClickThrough(bool through)
        {
            if (hwnd == IntPtr.Zero) return;
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
            int next = through
                ? ex | Native.WS_EX_TRANSPARENT
                : ex & ~Native.WS_EX_TRANSPARENT;
            if (next != ex) Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, next);
        }

        private bool CursorOverCharacter(Vector cursor)
        {
            return Math.Abs(cursor.X - physics.Pos.X) < charSize * 0.62
                && cursor.Y < physics.Pos.Y + 10
                && cursor.Y > physics.Pos.Y - charSize * 1.2;
        }

        private void OnDragMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!dragArmed || dragging) return;
            Vector cursor = CursorDipVector();
            dragging = true;
            grabOffset = physics.Pos - cursor;
            dragSamples.Clear();
            dragSampleTimes.Clear();
            CaptureMouse();
            e.Handled = true;
        }

        private void OnDragMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (!dragging) return;
            Vector cursor = CursorDipVector();
            physics.Pos = cursor + grabOffset;
            dragSamples.Add(cursor);
            dragSampleTimes.Add(clock.Elapsed.TotalSeconds);
            while (dragSamples.Count > 4)
            {
                dragSamples.RemoveAt(0);
                dragSampleTimes.RemoveAt(0);
            }
        }

        private void OnDragMouseUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!dragging) return;
            EndDrag();
            e.Handled = true;
        }

        private void EndDrag()
        {
            dragging = false;
            ReleaseMouseCapture();
            Vector velocity = new Vector(0, 0);
            int n = dragSamples.Count;
            if (n >= 2)
            {
                double span = dragSampleTimes[n - 1] - dragSampleTimes[0];
                if (span > 0.001)
                    velocity = (dragSamples[n - 1] - dragSamples[0]) / span;
            }
            if (velocity.Length > 450)
            {
                physics.StartFling(velocity);
            }
            else
            {
                physics.DropAt(physics.Pos); // gentle drop: pin where placed
                PersistSettings();
                RefreshTrayChecks();
            }
            SetClickThrough(true);
            dragArmed = false;
            stage.ShowDragHint = false;
        }

        // ---------- perch / power polling ----------
        private void PollPerch(Vector cursor)
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == hwnd) { physics.HasPerchTarget = false; return; }
            if (Native.IsIconic(fg) || !Native.IsWindowVisible(fg)) { physics.HasPerchTarget = false; return; }
            int cloaked;
            if (Native.DwmGetWindowAttribute(fg, Native.DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                physics.HasPerchTarget = false;
                return;
            }
            StringBuilder cls = new StringBuilder(64);
            Native.GetClassName(fg, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd")
            {
                physics.HasPerchTarget = false;
                return;
            }
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(fg, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r,
                    System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.RECT))) != 0)
            {
                if (!Native.GetWindowRect(fg, out r)) { physics.HasPerchTarget = false; return; }
            }
            // Fullscreen windows (game / video) are left alone.
            double screenW = SystemParameters.PrimaryScreenWidth * dpiScaleX;
            double screenH = SystemParameters.PrimaryScreenHeight * dpiScaleY;
            double area = (double)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (screenW > 0 && screenH > 0 && area >= 0.98 * screenW * screenH)
            {
                physics.HasPerchTarget = false;
                return;
            }
            Rect windowDip = new Rect(
                r.Left / dpiScaleX, r.Top / dpiScaleY,
                (r.Right - r.Left) / dpiScaleX, (r.Bottom - r.Top) / dpiScaleY);
            physics.PerchTarget = PhysicsEngine.ComputePerchTarget(
                windowDip, SystemParameters.WorkArea, cursor.X, charSize);
            physics.HasPerchTarget = true;
        }

        private void PollPower()
        {
            Native.SYSTEM_POWER_STATUS st;
            if (!Native.GetSystemPowerStatus(out st)) return;
            bool onAc = st.ACLineStatus == 1;
            if (onAc && !wasOnAc) physics.SpawnBolt(charSize); // plugged in
            wasOnAc = onAc;
            physics.Lazy = !onAc && st.BatteryLifePercent != 255 && st.BatteryLifePercent < 20;
        }

        // ---------- main loop ----------
        private Vector CursorDipVector()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            return new Vector(p.X / dpiScaleX, p.Y / dpiScaleY);
        }

        private void OnFrame(object sender, EventArgs e)
        {
            RenderingEventArgs re = e as RenderingEventArgs;
            if (re != null)
            {
                if (re.RenderingTime == lastRenderTime) return; // same-frame dedup
                lastRenderTime = re.RenderingTime;
            }
            double now = clock.Elapsed.TotalSeconds;
            // Frame-rate cap gate (Stopwatch interval), for 165-240Hz panels.
            if (settings.FpsCap > 0 && now - lastGateT < 1.0 / settings.FpsCap - 0.0005)
                return;
            double dt = now - lastT;
            lastT = now;
            lastGateT = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;
            fpsEma = fpsEma * 0.92 + (1.0 / Math.Max(dt, 0.0001)) * 0.08;
            if (paused) return;

            Vector cursor = CursorDipVector();
            bool lb = (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0;
            bool clickEdge = lb && !prevLButton;
            prevLButton = lb;
            bool alt = (Native.GetAsyncKeyState(Native.VK_MENU) & 0x8000) != 0;

            // Alt-drag arming: only while Alt is held over the character.
            if (!dragging)
            {
                bool arm = alt && CursorOverCharacter(cursor);
                if (arm != dragArmed)
                {
                    dragArmed = arm;
                    SetClickThrough(!arm);
                    stage.ShowDragHint = arm;
                }
            }
            else if (!alt)
            {
                EndDrag(); // releasing Alt ends the drag immediately
            }

            // Click interactions (not while Alt-dragging).
            if (clickEdge && !dragArmed && !dragging && CursorOverCharacter(cursor))
            {
                if (physics.IsCelebrating)
                {
                    physics.EndCelebration();
                    SetMode(modeBeforePomodoro);
                }
                else if (physics.Mode != CompanionMode.Follow)
                {
                    physics.RegisterPoke(now, SystemParameters.WorkArea);
                }
            }

            // Pomodoro countdown.
            if (pomodoroLeft > 0)
            {
                pomodoroLeft -= dt;
                if (pomodoroLeft <= 0)
                {
                    pomodoroLeft = -1;
                    physics.StartCelebration();
                    RefreshTrayChecks();
                }
            }

            // Throttled polling: perch 100 ms, power 30 s. Never per-frame.
            perchTimer -= dt;
            if (physics.Mode == CompanionMode.Perch && perchTimer <= 0)
            {
                perchTimer = 0.1;
                PollPerch(cursor);
            }
            powerTimer -= dt;
            if (powerTimer <= 0)
            {
                powerTimer = 30;
                PollPower();
            }

            CompanionMode modeBefore = physics.Mode;
            Rect virtualScreen = new Rect(
                SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            physics.Step(dt, cursor, clickEdge, dragging, charSize,
                SystemParameters.WorkArea, virtualScreen);
            if (physics.Mode != modeBefore)
            {
                // Fling settled into Pinned, etc.: persist the new state.
                PersistSettings();
                RefreshTrayChecks();
            }

            stage.Frame = CurrentFrame();
            stage.Outline = stage.ShowOutline ? OutlineOf(stage.Frame) : null;
            stage.Mirror = physics.Mirror;
            stage.TiltDeg = physics.TiltDeg;
            stage.ScaleX = physics.ScaleX;
            stage.ScaleY = physics.ScaleY;
            stage.JumpPx = physics.JumpPx;
            stage.Bubble = physics.Bubble;

            // FPS text rebuilt at most every 0.3 s (no per-frame allocation).
            fpsUiTimer += dt;
            if (showFps && fpsUiTimer >= 0.3)
            {
                fpsUiTimer = 0;
                stage.FpsText = ((int)Math.Round(fpsEma)) + " FPS";
            }

            MoveWindowToCharacter();
            stage.InvalidateVisual();
        }

        private void MoveWindowToCharacter()
        {
            // Hardware move: logical centre -> physical pixels via cached DPI,
            // then SetWindowPos. No Canvas offset, no fullscreen alpha surface.
            double leftDip = physics.Pos.X - Stage.WindowSize / 2;
            double topDip = physics.Pos.Y - Stage.WindowSize * 0.80;
            int px = (int)Math.Round(leftDip * dpiScaleX);
            int py = (int)Math.Round(topDip * dpiScaleY);
            if (hwnd != IntPtr.Zero)
            {
                Native.SetWindowPos(hwnd, IntPtr.Zero, px, py, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
            }
        }

        private BitmapSource CurrentFrame()
        {
            string state = physics.Anim;
            double animTime = physics.AnimTime;
            double speed = physics.Lazy ? 0.55 : 1.0;
            if (state == "click")
                return anims["click"][(int)(animTime * 8) % 3];
            if (state == "run" || state == "walk")
            {
                double fps = state == "walk" ? 6 : Math.Min(14, 7 + physics.Vel.Length / 90.0);
                return anims["run"][(int)(animTime * fps * speed) % 4];
            }
            if (state == "wave") return anims["wave"][(int)(animTime * 6 * speed) % 4];
            if (state == "scratch") return anims["scratch"][(int)(animTime * 5 * speed) % 4];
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
            Native.SystemParametersInfo(Native.SPI_SETCURSORS, 0, IntPtr.Zero, 0x01);
        }

        private static Mutex singleInstance;

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            singleInstance = new Mutex(true, @"Local\ZeroDepCursorCompanion.SingleInstance", out createdNew);
            if (!createdNew) return;
            try
            {
                AppDomain.CurrentDomain.ProcessExit += delegate { RestoreSystemCursors(); };
                AppDomain.CurrentDomain.UnhandledException += delegate { RestoreSystemCursors(); };
                SystemEvents.SessionEnding += delegate { RestoreSystemCursors(); };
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
