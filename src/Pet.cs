// 桌面小人。点一下、拖动、右键是三件事；闲着时变淡。截图时由外面藏起来。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

class Pet : Window {
    public const int Idle = 4000; public const double Tall = 84, Faint = 0.6; // 闲多久变淡（毫秒）；多高、淡到多少
    public event Action Tapped, Dropped, Menu;
    readonly double scale; readonly Image face; readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
    bool pressed, dragging; Point from, corner; long still, top;

    /// scale：一个界面单位等于几个屏幕像素
    public Pet(double scale) {
        this.scale = scale; var pic = new BitmapImage(); using (var s = typeof(Pet).Assembly.GetManifestResourceStream("pet.png")) { pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.StreamSource = s; pic.EndInit(); } pic.Freeze();
        Title = "Asking 小人"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; ShowActivated = false; Topmost = true; Focusable = false; WindowStartupLocation = WindowStartupLocation.Manual;
        Height = Tall; Width = Math.Ceiling(Tall * pic.PixelWidth / pic.PixelHeight); Cursor = Cursors.Hand;
        face = new Image { Source = pic, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality);
        Content = face;
        MouseLeftButtonDown += (o, e) => { e.Handled = true; if (CaptureMouse()) Press(Spot()); };
        MouseMove += (o, e) => { if (pressed) Drag(Spot()); };
        MouseLeftButtonUp += (o, e) => { e.Handled = true; bool mine = pressed; Point p = Spot(); if (mine) Release(p); ReleaseMouseCapture(); };
        LostMouseCapture += delegate { if (pressed) { bool moved = dragging; Reset(); if (moved && Dropped != null) Dropped(); } }; // 被别的窗口抢走，收不到松手
        MouseRightButtonUp += (o, e) => { e.Handled = true; if (!pressed && Menu != null) Menu(); }; MouseEnter += delegate { Wake(); };
        beat.Tick += delegate { Step(clock.ElapsedMilliseconds); }; IsVisibleChanged += delegate { Reset(); Wake(); beat.IsEnabled = IsVisible; }; Reset();
        SourceInitialized += delegate { var h = (HwndSource)PresentationSource.FromVisual(this); Native.Quiet(h.Handle); h.AddHook((IntPtr w, int m, IntPtr a, IntPtr b, ref bool done) => { if (m != 0x21) return IntPtr.Zero; done = true; return new IntPtr(3); }); }; // 点它不激活
    }
    public bool CanTop = true; public double Shade { get { return face.Opacity; } }
    Point Spot() { var p = Forms.Cursor.Position; return new Point(p.X / scale, p.Y / scale); }
    public void Wake() { still = clock.ElapsedMilliseconds; face.Opacity = 1; }
    void Reset() { pressed = dragging = false; }
    public void Press(Point p) { Wake(); pressed = true; dragging = false; from = p; corner = new Point(Left, Top); }
    public void Drag(Point p) {
        if (!dragging && Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) < 6) return;
        dragging = true; Left = corner.X + p.X - from.X; Top = corner.Y + p.Y - from.Y;
    }
    public void Release(Point p) { Drag(p); bool moved = dragging; Reset(); Wake(); var f = moved ? Dropped : Tapped; if (f != null) f(); }
    public void Step(long ms) {
        if (pressed || IsMouseOver) still = ms; if (ms - still >= Idle && face.Opacity > Faint) face.Opacity = Math.Max(Faint, face.Opacity - 0.05);
        if (CanTop && ms - top > 1000) { top = ms; var h = new WindowInteropHelper(this).Handle; if (h != IntPtr.Zero && IsVisible) Native.OnTop(h); } // 别的置顶窗口可能盖住它
    }
    /// 整个留在离它最近的那块屏幕里
    public static Point Fit(Rect me, IEnumerable<Rect> screens) {
        var mid = new Point(me.X + me.Width / 2, me.Y + me.Height / 2); Func<Rect, double> far = r => { double x = Math.Max(0, Math.Max(r.Left - mid.X, mid.X - r.Right)), y = Math.Max(0, Math.Max(r.Top - mid.Y, mid.Y - r.Bottom)); return x * x + y * y; };
        var s = screens.OrderBy(far).First(); return new Point(Math.Max(s.Left, Math.Min(me.X, s.Right - me.Width)), Math.Max(s.Top, Math.Min(me.Y, s.Bottom - me.Height)));
    }
}
