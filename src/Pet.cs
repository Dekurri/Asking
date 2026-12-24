// 桌面小人的窗口：点一下、拖动、右键、摸头、调大小、接住拖来的文件，把剧情（Story）画出来；闲着时变淡。截图时由外面藏起来。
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
    // 闲多久变淡（毫秒）；窗口多大、淡到多少、脚底在图里多高、最多走离原地多远、最小最大几倍
    public const int Idle = 4000; public const double Side = 108, Faint = 0.6, Foot = 245.0 / 256, Far = 300, Small = 0.7, Large = 2;
    const int Bend = 230, Melt = 110; // 换姿势时蹲一下、换动作时化开，各要多久（毫秒）
    // Area：现在这块屏幕能走动的范围；Keep：挪到不出屏幕的地方
    public event Action Tapped, Dropped, Menu, Sized;
    public event Action<string[]> Fed; // 有文件拖过来，松手了
    public event Action<bool> Offered; // 文件拖到身上了、又拿走了
    public readonly Story Life = new Story(Environment.TickCount);
    public Func<double> Away = Native.Away, Hour = () => DateTime.Now.TimeOfDay.TotalHours;
    public Func<Rect> Area = () => Rect.Empty;
    public Func<Rect, Point> Keep = r => r.TopLeft;
    readonly double scale;
    readonly Grid stage = new Grid();
    readonly Image face = new Image { Stretch = Stretch.Uniform }, under = new Image { Stretch = Stretch.Uniform };
    readonly ScaleTransform squash = new ScaleTransform();
    // 文件拖到身上时亮的一圈。里面垫一层看不出的颜色，不然透明的地方接不住
    readonly System.Windows.Shapes.Ellipse ring = new System.Windows.Shapes.Ellipse { Stroke = Look.Mark, StrokeThickness = 3, Fill = Look.B(0x02FFFFFF), Visibility = Visibility.Collapsed };
    readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
    readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
    static readonly HashSet<string> art = new HashSet<string>(typeof(Pet).Assembly.GetManifestResourceNames());
    readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>();
    bool pressed, dragging, swapped;
    Point from, corner;
    long still, top, last, bend = -1, melt = -1, over = -1, swing;
    double home, edge, zoom, dial;
    int side, turns, held;
    volatile int tall;
    Point feet, put = new Point(double.NaN, 0);
    long rolled = -1, away = -1; // away：拖着的文件什么时候离开的
    bool offered;
    // 放大到几倍；平时待的地方（左边）；现在的边长
    public double Zoom { get { return zoom; } } public double Nest { get { return home; } } double Big { get { return Side * zoom; } }

    /// scale：一个界面单位等于几个屏幕像素；zoom：放大到几倍
    public Pet(double scale, double zoom = 1) {
        this.scale = scale;
        this.zoom = dial = Within(zoom);
        Title = "Asking 小人";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Height = Width = Big;
        Cursor = Cursors.Hand;
        foreach (var i in new[] { under, face }) {
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            stage.Children.Add(i);
        }
        stage.RenderTransformOrigin = new Point(0.5, Foot);
        stage.RenderTransform = squash;
        Content = new Grid { Children = { ring, stage } };
        Drops.On(this, all => { Offer(false); Withdraw(); if (Fed != null) Fed(all); }, Offer);
        Life.Room = way => Room(way) / this.zoom;
        Load();
        Paint();
        MouseLeftButtonDown += (o, e) => { e.Handled = true; if (CaptureMouse()) Press(Spot()); };
        MouseMove += (o, e) => { if (pressed) Drag(Spot()); else Rub(e.GetPosition(this), clock.ElapsedMilliseconds); };
        MouseLeftButtonUp += (o, e) => {
            e.Handled = true;
            bool mine = pressed;
            Point p = Spot();
            if (mine) Release(p);
            ReleaseMouseCapture();
        };
        LostMouseCapture += delegate { if (pressed) { bool moved = dragging; Reset(); if (moved) Land(); } }; // 被别的窗口抢走，收不到松手
        MouseRightButtonUp += (o, e) => { e.Handled = true; if (!pressed && Menu != null) Menu(); }; MouseEnter += delegate { Wake(); };
        beat.Tick += delegate { Step(clock.ElapsedMilliseconds); };
        IsVisibleChanged += delegate {
            Reset();
            Withdraw();
            Wake();
            if (IsVisible) { Life.Enter(); Calm(); Step(clock.ElapsedMilliseconds); }
            beat.IsEnabled = IsVisible;
        };
        Reset();
        // 滚轮：Ctrl 按没按看消息里带的，因为焦点不在它身上。点它不激活
        SourceInitialized += delegate {
            var h = (HwndSource)PresentationSource.FromVisual(this);
            Native.Quiet(h.Handle);
            h.AddHook((IntPtr w, int m, IntPtr a, IntPtr b, ref bool done) => {
                if (m == 0x20A) { done = true; long v = a.ToInt64(); Wheel((v & 8) != 0, (short)(v >> 16)); return IntPtr.Zero; }
                if (m != 0x21) return IntPtr.Zero;
                done = true;
                return new IntPtr(3);
            });
        };
    }
    public bool CanTop = true; public double Shade { get { return stage.Opacity; } } public double Squash { get { return squash.ScaleY; } }
    Point Spot() { var p = Forms.Cursor.Position; return new Point(p.X / scale, p.Y / scale); }
    public void Wake() { still = clock.ElapsedMilliseconds; stage.Opacity = 1; }
    void Reset() { pressed = dragging = false; }
    /// 放到这里，以后就在这附近活动
    public void Put(Point p) { Left = home = p.X; Top = p.Y; }
    public void Press(Point p) { Wake(); pressed = true; dragging = false; from = p; corner = new Point(Left, Top); }
    public void Drag(Point p) {
        if (!dragging && Math.Abs(p.X - from.X) + Math.Abs(p.Y - from.Y) < 6) return;
        if (!dragging) Life.Hold(); dragging = true; Left = corner.X + p.X - from.X; Top = corner.Y + p.Y - from.Y;
    }
    void Land() { home = Left; Life.Drop(); if (Dropped != null) Dropped(); }
    public void Release(Point p) {
        Drag(p);
        bool moved = dragging;
        Reset();
        Wake();
        if (moved) { Land(); return; }
        Life.Poke();
        if (Tapped != null) Tapped();
    }
    // ---- 拖来的文件 ----
    public void Offer(bool on) {
        Wake();
        away = on ? -1 : clock.ElapsedMilliseconds; // 从一处挪到另一处也会说离开，等一下再当真
        if (!on || offered) return;
        offered = true;
        ring.Visibility = Visibility.Visible;
        Life.Hold();
        if (Offered != null) Offered(true);
    }
    void Withdraw() {
        away = -1;
        if (!offered) return;
        offered = false;
        ring.Visibility = Visibility.Collapsed;
        Life.Drop();
        if (Offered != null) Offered(false);
    }
    /// 鼠标没按下，在头上来回扫几下就是摸头
    public void Rub(Point p, long ms) {
        if (p.Y > Big * 0.55) { turns = 0; return; }
        if (ms - swing > 900) { turns = side = 0; edge = p.X; swing = ms; }
        double d = p.X - edge;
        if (Math.Abs(d) < 7) return;
        int s = Math.Sign(d);
        if (side != 0 && s != side) turns++;
        side = s;
        edge = p.X;
        swing = ms;
        if (turns >= 3) { turns = 0; Wake(); Life.Rub(); }
    }
    double Room(int way) {
        var a = Area();
        return a.IsEmpty ? 0 : Math.Max(0, way < 0 ? Left - Math.Max(a.Left, home - Far) : Math.Min(a.Right - Big, home + Far) - Left);
    }

    // ---- 大小 ----
    static double Within(double z) { return z > 0 ? Math.Round(Math.Max(Small, Math.Min(Large, z)), 4) : 1; }
    /// 按住 Ctrl 滚一格，大小差一成。没按 Ctrl 不理，免得滚网页时路过碰到
    public void Wheel(bool ctrl, int delta) {
        if (!ctrl || pressed) return;
        if (Math.Abs(dial - zoom) > 0.01) dial = zoom;
        dial = Within(dial + delta / 1200.0);
        Resize(dial);
    }
    /// 脚站在原地变大变小，靠边了就往里让；让过以后再变回来，还站回原处
    public void Resize(double z) {
        z = Math.Round(Within(z), 2);
        if (z == zoom) return;
        if (Left != put.X || Top != put.Y) feet = new Point(Left + Big / 2, Top + Big * Foot);
        zoom = z;
        var p = Keep(new Rect(feet.X - Big / 2, feet.Y - Big * Foot, Big, Big));
        home += p.X - Left;
        var h = new WindowInteropHelper(this).Handle;
        // 位置和大小一次改完，不抖
        if (h != IntPtr.Zero && IsVisible) Native.Place(h, p.X * scale, p.Y * scale, Big * scale);
        else { Width = Height = Big; Left = p.X; Top = p.Y; }
        put = new Point(Left, Top); rolled = last; Calm(); Paint(); Wake();
    }
    void Load() {
        tall = (int)Math.Ceiling(Big * scale);
        System.Threading.Tasks.Task.Run(() => { foreach (var c in Story.Clips) for (int i = 1; i <= c.Value; i++) Art(c.Key, i); });
    }

    // ---- 画面 ----
    /// 按屏幕上的实际大小读进来，省内存也更清楚。没有动作图时，所有动作都用同一张
    BitmapSource Art(string clip, int n) {
        string name = "pet/" + clip + "_" + n + ".png"; if (!art.Contains(name)) name = "pet.png"; lock (cache) {
            if (held != tall) { cache.Clear(); held = tall; }
            BitmapSource b;
            if (cache.TryGetValue(name, out b)) return b;
            var pic = new BitmapImage();
            using (var s = typeof(Pet).Assembly.GetManifestResourceStream(name)) {
                pic.BeginInit();
                pic.CacheOption = BitmapCacheOption.OnLoad;
                pic.DecodePixelHeight = name == "pet.png" ? held : Math.Min(256, held);
                pic.StreamSource = s;
                pic.EndInit();
            }
            pic.Freeze();
            return cache[name] = pic;
        }
    }
    // 趴着的图画高了一点，往下挪到同一条地面上
    void Paint() {
        face.Source = Art(Life.Clip, Life.Frame);
        face.RenderTransform = new MatrixTransform(
            Life.Left ? -1 : 1, 0, 0, 1, Life.Left ? Big : 0, Life.Clip == "sleep" ? Big * 10 / 256 : 0);
    }
    void Calm() { bend = melt = -1; squash.ScaleX = squash.ScaleY = 1; face.Opacity = 1; under.Source = null; }
    public void Step(long ms) {
        long gone = Math.Max(0, Math.Min(80, ms - last));
        last = ms;
        if (away >= 0 && ms - away > 200) Withdraw();
        if (IsMouseOver) { if (over < 0) over = ms; if (ms - over > 700) Life.Near(); Life.Halt(); } else over = -1;
        if (Life.Step(ms, Away(), Hour())) {
            if (Life.Change == 2 && bend < 0) { bend = ms; swapped = false; } else if (Life.Change == 1 && bend < 0) {
                under.Source = face.Source;
                under.RenderTransform = face.RenderTransform;
                face.Opacity = 0;
                melt = ms;
            }
            if (bend < 0 || swapped) Paint();
        }
        if (rolled >= 0 && ms - rolled > 400) { rolled = -1; Load(); Paint(); if (Sized != null) Sized(); } // 滚完了再按新的大小读图、存设置
        if (bend >= 0) { /* 蹲到最低时换姿势，再弹起来 */
            double t = (double)(ms - bend) / Bend;
            if (t >= 0.4 && !swapped) { swapped = true; melt = -1; face.Opacity = 1; under.Source = null; Paint(); }
            double y = t >= 1 ? 1 : t < 0.4 ? 1 - 0.14 * Math.Sin(t / 0.4 * Math.PI / 2) : t < 0.75 ? 0.86 + 0.17 * (t - 0.4) / 0.35
                : 1.03 - 0.03 * (t - 0.75) / 0.25;
            if (t >= 1) bend = -1;
            squash.ScaleY = y;
            squash.ScaleX = 1 + (1 - y) * 0.5;
        }
        if (melt >= 0) {
            double t = Math.Min(1, (double)(ms - melt) / Melt);
            face.Opacity = t;
            if (t >= 1) { melt = -1; under.Source = null; }
        }
        if (Life.Way != 0 && !pressed) {
            double to = Left + Life.Way * Math.Min(Room(Life.Way), Story.Speed * zoom * gone / 1000);
            if (to != Left) Left = to;
        }
        var pace = TimeSpan.FromMilliseconds(bend >= 0 || melt >= 0 || Life.Way != 0 ? 25 : Life.Lively ? 40 : 90);
        if (beat.Interval != pace) beat.Interval = pace;
        if (pressed || IsMouseOver || Life.Lively) { still = ms; stage.Opacity = 1; }
        if (ms - still >= Idle && stage.Opacity > Faint) stage.Opacity = Math.Max(Faint, stage.Opacity - 0.05);
        // 别的置顶窗口可能盖住它
        if (CanTop && ms - top > 1000) {
            top = ms;
            var h = new WindowInteropHelper(this).Handle;
            if (h != IntPtr.Zero && IsVisible) Native.OnTop(h);
        }
    }
    /// 整个留在离它最近的那块屏幕里
    public static Point Fit(Rect me, IEnumerable<Rect> screens) {
        var mid = new Point(me.X + me.Width / 2, me.Y + me.Height / 2);
        Func<Rect, double> far = r => {
            double x = Math.Max(0, Math.Max(r.Left - mid.X, mid.X - r.Right)), y = Math.Max(0, Math.Max(r.Top - mid.Y, mid.Y - r.Bottom));
            return x * x + y * y;
        };
        var s = screens.OrderBy(far).First();
        return new Point(Math.Max(s.Left, Math.Min(me.X, s.Right - me.Width)), Math.Max(s.Top, Math.Min(me.Y, s.Bottom - me.Height)));
    }
}
