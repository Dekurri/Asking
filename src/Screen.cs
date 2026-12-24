// 截屏、从剪贴板拿图，以及把框选和圈画变成要发的图。截图只在内存里；存进历史的只有框住或圈住的小图。这里的坐标都是屏幕像素。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

static class Native {
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    /// 点它也不抢走别的窗口的焦点，也不出现在 Alt+Tab 里
    public static void Quiet(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80); }
    [DllImport("user32.dll")] static extern void mouse_event(uint what, int x, int y, uint data, UIntPtr extra);
    /// 把键盘接过来。文件是从别的窗口拖来的，松手时 Windows 不让直接抢；先送一个原地不动的鼠标动作，就肯了
    public static void Front(IntPtr h) {
        SetForegroundWindow(h);
        if (GetForegroundWindow() == h) return;
        mouse_event(1, 0, 0, 0, UIntPtr.Zero);
        SetForegroundWindow(h);
    }
    public static void OnTop(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
    public static void Place(IntPtr h, double x, double y, double side) {
        int n = (int)Math.Round(side);
        SetWindowPos(h, IntPtr.Zero, (int)Math.Round(x), (int)Math.Round(y), n, n, 0x14);
    }
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
    /// 键盘鼠标多久没人动了（毫秒）。只知道时间，不知道按了什么
    public static double Away() {
        var i = new LastInput { Size = 8 };
        return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.Time) : 0;
    }
}

static class Shot {
    public static Bitmap Take(Rectangle r) {
        var b = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
        return b;
    }
    /// 整块同一个颜色：多半是游戏独占全屏，截不到
    public static bool Blank(Bitmap b) {
        Color c = b.GetPixel(0, 0);
        for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 60)) for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 100)) {
            Color d = b.GetPixel(x, y); if (Math.Abs(c.R - d.R) + Math.Abs(c.G - d.G) + Math.Abs(c.B - d.B) > 12) return false;
        }
        return true;
    }
}

static class Marks {
    public static readonly Color Pen = Color.FromArgb(255, 92, 53);
    /// 只是点了一下，不算画
    public static bool Tiny(IList<PointF> s) { return s.Max(p => p.X) - s.Min(p => p.X) < 8 && s.Max(p => p.Y) - s.Min(p => p.Y) < 8; }
    /// 从一个角拖到另一个角，框住的是哪一块
    public static Rectangle Box(PointF a, PointF b, Size screen) {
        return Rectangle.Intersect(
            Rectangle.FromLTRB(
                (int)Math.Min(a.X, b.X), (int)Math.Min(a.Y, b.Y), (int)Math.Ceiling(Math.Max(a.X, b.X)),
                (int)Math.Ceiling(Math.Max(a.Y, b.Y))), new Rectangle(Point.Empty, screen));
    }
    /// 圈的线占的地方，周围留一点。没画、或者几乎占满屏幕，就不用单独放大了
    public static Rectangle? Around(IList<IList<PointF>> all, Size screen) {
        if (all.Count == 0) return null; var p = all.SelectMany(s => s).ToList(); float pad = 40 * Math.Max(1, screen.Height / 1080f);
        var r = Box(
            new PointF(p.Min(q => q.X) - pad, p.Min(q => q.Y) - pad), new PointF(p.Max(q => q.X) + pad, p.Max(q => q.Y) + pad), screen);
        return (double)r.Width * r.Height > 0.6 * screen.Width * screen.Height ? (Rectangle?)null : r;
    }
    public static bool Small(Rectangle r) { return r.Width < 8 || r.Height < 8; }
}

static class Pictures {
    const int Longest = 2560, Heavy = 3000000, Lap = 60; // Lap：相邻两块重叠多少
    public const int Clear = 1300;                       // 长边超过这么多，接口会再缩小，小字就糊了
    /// 圈的线有多粗，图上的像素
    public static float Thick(Bitmap shot) { return Math.Max(3, shot.Height / 300f); }
    static void Ink(Graphics g, IEnumerable<IList<PointF>> marks, float thick) {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = new Pen(Marks.Pen, thick) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            foreach (var s in marks) if (s.Count > 1) g.DrawLines(p, s.ToArray());
    }
    /// 给用户看的小图，长边不超过 most。再怎么缩小，圈的线也看得见
    public static Bitmap Face(Pic p, Rectangle r, int most) {
        double k = Math.Min(1, (double)most / Math.Max(r.Width, r.Height));
        var b = new Bitmap(Math.Max(1, (int)(r.Width * k)), Math.Max(1, (int)(r.Height * k)), PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear; // 每画一笔都要重做，比 Bicubic 快
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(p.Shot, new Rectangle(Point.Empty, b.Size), r, GraphicsUnit.Pixel);
            g.ScaleTransform((float)k, (float)k);
            g.TranslateTransform(-r.X, -r.Y);
            Ink(g, p.Strokes, Math.Max(Thick(p.Shot), (float)(2 / k)));
        }
        return b;
    }
    /// 截出一块，带着圈画的线
    public static Bitmap Crop(Bitmap shot, Rectangle box, IEnumerable<IList<PointF>> marks) {
        var c = shot.Clone(box, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(c)) { g.TranslateTransform(-box.X, -box.Y); Ink(g, marks, Thick(shot)); }
        return c;
    }
    /// 要发的图，变成 data: 地址。whole：带上整个屏幕；box：再加这一块，小的放大；没有 box 就把整屏切成几块清楚的。都没有就是空的
    public static List<string> Build(Bitmap shot, Rectangle? box, IList<IList<PointF>> marks, bool whole) {
        var o = new List<string>();
        var cut = whole && box == null ? Tiles(shot.Size) : new List<Rectangle>();
        int most = cut.Count > 0 ? Clear : Longest;
        if (whole)
            using (var all = new Bitmap(shot)) {
                using (var g = Graphics.FromImage(all)) Ink(g, marks, Thick(shot));
                o.Add(Encode(all, Math.Min(1, (double)most / Math.Max(all.Width, all.Height))));
            }
        foreach (var r in cut) using (var c = Crop(shot, r, marks)) o.Add(Encode(c, Grow(c, Clear, 2), Heavy / 3));
        if (box != null) using (var c = Crop(shot, box.Value, marks)) { o.Add(Encode(c, Grow(c, Longest, 2))); } // 放大后小字看得更清楚
        return o;
    }
    /// 小的放大到长边 1300，最多放大 up 倍；超过 most 才缩小
    static double Grow(Bitmap c, int most, double up) {
        int side = Math.Max(c.Width, c.Height);
        return side > most ? (double)most / side : Math.Max(1, Math.Min(up, (double)Clear / side));
    }
    /// 把整屏切成最多 6 块，从左到右、从上到下，每块尽量小，好放大了看。屏幕本来就小就不切
    public static List<Rectangle> Tiles(Size s) {
        var o = new List<Rectangle>();
        if (Math.Max(s.Width, s.Height) <= Clear) return o;
        int cols = 1, rows = 1;
        double best = double.MaxValue;
        for (int n = 1; n <= 6; n++)
            for (int c = 1; c <= n; c++)
                if (n % c == 0) {
                    double side = Math.Max((double)s.Width / c, (double)s.Height * c / n);
                    if (side < best) { best = side; cols = c; rows = n / c; }
                }
        for (int y = 0; y < rows; y++)
            for (int x = 0; x < cols; x++)
                o.Add(
                    Rectangle.FromLTRB(
                        Math.Max(0, s.Width * x / cols - Lap / 2), Math.Max(0, s.Height * y / rows - Lap / 2),
                        Math.Min(s.Width, s.Width * (x + 1) / cols + Lap / 2), Math.Min(s.Height, s.Height * (y + 1) / rows + Lap / 2)));
        return o;
    }
    /// 存进历史的小图：只有框住或圈住的部分，缩小
    public static List<string> Small(Bitmap shot, Rectangle? box, IList<IList<PointF>> marks) {
        var o = new List<string>();
        if (box != null) using (var c = Crop(shot, box.Value, marks)) o.Add(Encode(c, Math.Min(1, 640.0 / Math.Max(c.Width, c.Height)), 0));
        return o;
    }
    /// heavy：PNG 超过这么大就换成 JPEG
    public static string Encode(Bitmap b, double k, int heavy = Heavy) {
        Bitmap s = null;
        try {
            if (k != 1) {
                s = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(s)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(b, new Rectangle(Point.Empty, s.Size));
                }
            }
            using (var m = new MemoryStream()) {
                (s ?? b).Save(m, ImageFormat.Png);
                if (m.Length <= heavy) return "data:image/png;base64," + Convert.ToBase64String(m.ToArray());
                m.SetLength(0); // 照片、游戏画面存成 PNG 太大，换 JPEG
                using (var q = new EncoderParameters(1)) {
                    q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L);
                    (s ?? b).Save(m, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), q);
                }
                return "data:image/jpeg;base64," + Convert.ToBase64String(m.ToArray());
            }
        } finally { if (s != null) s.Dispose(); }
    }
    /// 设置里测试用的小图
    public static string Number(string n) {
        using (var b = new Bitmap(360, 140, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(b))
                using (var f = new Font("Arial", 64, GraphicsUnit.Pixel)) {
                    g.Clear(Color.White);
                    g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                    g.DrawString(n, f, Brushes.Black, 70, 30);
                }
            return Encode(b, 1);
        }
    }
}

/// 要发的一张图：哪个画面、发哪一块、圈了什么。
/// 三种：屏幕上框住的一块、整个屏幕、用户贴进来的。后两种圈了重点时，圈的地方会另外放大一张
class Pic {
    public readonly Bitmap Shot;
    public readonly Rectangle Area;
    public readonly IList<IList<PointF>> Strokes;
    public readonly bool Whole, Pasted;

    /// box：框住的地方；null 就是整个屏幕
    public Pic(Bitmap shot, Rectangle? box, IList<IList<PointF>> strokes) {
        Shot = shot;
        Whole = box == null;
        Area = box ?? new Rectangle(Point.Empty, shot.Size);
        Strokes = strokes;
    }
    /// 贴进来的
    public Pic(Bitmap pasted) : this(pasted, new Rectangle(Point.Empty, pasted.Size), new List<IList<PointF>>()) { Pasted = true; }

    Rectangle? Ringed { get { return Marks.Around(Strokes, Shot.Size); } }
    /// 要看清楚的那一块：框住的、贴的就是全部；整个屏幕时是圈的地方
    public Rectangle? Part { get { return Whole ? Ringed : Area; } }
    /// 贴的图太大，发过去会缩小，圈的地方就再单独放大一张
    public bool Zooms { get { return Pasted && Ringed != null && Math.Max(Area.Width, Area.Height) > Pictures.Clear; } }
    public List<string> Build() {
        var o = Pictures.Build(Shot, Part, Strokes, Whole);
        if (Zooms) o.AddRange(Pictures.Build(Shot, Ringed, Strokes, false));
        return o;
    }
    public List<string> Small() { return Pictures.Small(Shot, Part, Strokes); }
}

/// 从剪贴板拿图和复制的文件。只在用户要粘贴时才看
static class Clips {
    public static Func<bool> Has = () => Look(d => Shows(d)); // 自测时换掉
    public static Func<Bitmap> Read = () => Look(d => Pick(d));
    public static Func<string[]> Files = () => Look(d => d.GetData(Forms.DataFormats.FileDrop) as string[]); // 复制的文件，没有就是 null

    static T Look<T>(Func<Forms.IDataObject, T> see) {
        try { var d = Forms.Clipboard.GetDataObject(); return d == null ? default(T) : see(d); }
        catch (ExternalException) { return default(T); } // 别的软件正占着
    }
    /// 有图，而且没有文字。从表格里复制时两样都有，那是要贴文字
    public static bool Shows(Forms.IDataObject d) {
        return !d.GetDataPresent(Forms.DataFormats.UnicodeText) && (d.GetDataPresent("PNG") || d.GetDataPresent(Forms.DataFormats.Bitmap));
    }
    /// 有 PNG 就用 PNG，透明的地方才不会变黑。图是坏的就返回 null
    public static Bitmap Pick(Forms.IDataObject d) {
        try {
            var png = d.GetData("PNG") as Stream;
            using (var i = png != null ? Image.FromStream(png) : d.GetData(Forms.DataFormats.Bitmap) as Image) return i == null ? null : Flat(i);
        } catch (ArgumentException) { return null; }
    }
    /// 透明的地方垫成白的
    public static Bitmap Flat(Image i) {
        var b = new Bitmap(i.Width, i.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(b)) { g.Clear(Color.White); g.DrawImage(i, new Rectangle(Point.Empty, b.Size)); }
        return b;
    }
}
