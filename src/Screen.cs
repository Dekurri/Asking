// 截屏，以及把圈画变成要发的图。截图只在内存里；存进历史的只有圈住的小图。这里的坐标都是屏幕像素。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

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
    public static void OnTop(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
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
    static RectangleF Bounds(IList<PointF> s) { float l = s.Min(p => p.X), t = s.Min(p => p.Y); return new RectangleF(l, t, s.Max(p => p.X) - l, s.Max(p => p.Y) - t); }
    /// 只是点了一下，不算圈
    public static bool Tiny(IList<PointF> s) { var b = Bounds(s); return b.Width < 8 && b.Height < 8; }
    /// 头尾接上了的圈
    public static bool Closed(IList<PointF> s) {
        var b = Bounds(s); if (Math.Min(b.Width, b.Height) < 20) return false;
        double dx = s[0].X - s[s.Count - 1].X, dy = s[0].Y - s[s.Count - 1].Y; return Math.Sqrt(dx * dx + dy * dy) < 0.3 * (b.Width + b.Height);
    }
    /// 这一笔指的是哪一块。圈和框就是里面，划线指的是线上面那行字
    public static Rectangle Region(IList<PointF> s, Size screen) {
        var b = Bounds(s); float k = Math.Max(1, screen.Height / 1080f), pad = 8 * k;
        if (b.Height < 24 * k && b.Width > b.Height * 3) b = RectangleF.FromLTRB(b.Left - pad, b.Top - 36 * k, b.Right + pad, b.Bottom + pad);
        else b.Inflate(pad, pad);
        if (b.Width < 80 * k) b.Inflate((80 * k - b.Width) / 2, 0);
        if (b.Height < 40 * k) b.Inflate(0, (40 * k - b.Height) / 2);
        return Rectangle.Intersect(Rectangle.Round(b), new Rectangle(Point.Empty, screen));
    }
    /// 几笔挨着、叠着的算一块
    public static List<Rectangle> Regions(IEnumerable<IList<PointF>> all, Size screen) {
        var o = new List<Rectangle>();
        foreach (var s in all) {
            var r = Region(s, screen); if (r.Width < 1 || r.Height < 1) continue;
            for (int i = 0; i < o.Count; ) if (o[i].IntersectsWith(r)) { r = Rectangle.Union(r, o[i]); o.RemoveAt(i); i = 0; } else i++;
            o.Add(r);
        }
        return o;
    }
}

static class Pictures {
    const int Longest = 2560, Heavy = 3000000;
    /// 要发的图，变成 data: 地址。整屏上带着笔迹，圈住的部分不带，免得挡住字
    public static List<string> Build(Bitmap shot, IList<IList<PointF>> marks, bool only) {
        var o = new List<string>(); var parts = Marks.Regions(marks, shot.Size);
        if (parts.Count == 0 || !only) using (var all = new Bitmap(shot)) {
            using (var g = Graphics.FromImage(all)) using (var p = new Pen(Marks.Pen, Math.Max(3, shot.Height / 300f)) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                g.SmoothingMode = SmoothingMode.AntiAlias; foreach (var s in marks) if (s.Count > 1) g.DrawLines(p, s.ToArray()); }
            o.Add(Encode(all, Math.Min(1, (double)Longest / Math.Max(all.Width, all.Height))));
        }
        foreach (var r in parts.Take(4)) using (var c = shot.Clone(r, shot.PixelFormat)) {
            int side = Math.Max(c.Width, c.Height); o.Add(Encode(c, side > Longest ? (double)Longest / side : Math.Max(1, Math.Min(2, 1300.0 / side)))); // 小块放大，小字看得更清楚
        }
        return o;
    }
    /// 存进历史的小图：只有圈住的部分，缩小
    public static List<string> Small(Bitmap shot, IList<IList<PointF>> marks) {
        return Marks.Regions(marks, shot.Size).Take(3).Select(r => { using (var c = shot.Clone(r, shot.PixelFormat)) return Encode(c, Math.Min(1, 640.0 / Math.Max(c.Width, c.Height)), 0); }).ToList();
    }
    /// heavy：PNG 超过这么大就换成 JPEG
    public static string Encode(Bitmap b, double k, int heavy = Heavy) {
        Bitmap s = null;
        try {
            if (k != 1) {
                s = new Bitmap(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(s)) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(b, new Rectangle(Point.Empty, s.Size)); }
            }
            using (var m = new MemoryStream()) {
                (s ?? b).Save(m, ImageFormat.Png); if (m.Length <= heavy) return "data:image/png;base64," + Convert.ToBase64String(m.ToArray());
                m.SetLength(0); // 照片、游戏画面存成 PNG 太大，换 JPEG
                using (var q = new EncoderParameters(1)) { q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 90L); (s ?? b).Save(m, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), q); }
                return "data:image/jpeg;base64," + Convert.ToBase64String(m.ToArray());
            }
        } finally { if (s != null) s.Dispose(); }
    }
    /// 设置里测试用的小图
    public static string Number(string n) {
        using (var b = new Bitmap(360, 140, PixelFormat.Format24bppRgb)) {
            using (var g = Graphics.FromImage(b)) using (var f = new Font("Arial", 64, GraphicsUnit.Pixel)) { g.Clear(Color.White); g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; g.DrawString(n, f, Brushes.Black, 70, 30); }
            return Encode(b, 1);
        }
    }
}
