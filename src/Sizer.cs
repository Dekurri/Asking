// 让小窗能拉大拉小：四条边、四个角都能拖；双击顶上的空白处，一下拉到和屏幕一样高。
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

class Sizer {
    public const double Narrow = 380, Short = 340; // 最小能拉到多小，连外面的阴影一起算
    public const double Gap = 14;                  // 拉满时离屏幕上下边多远。再小，连阴影一起就超过系统准许的高度了
    readonly Sheet win;
    readonly double scale;
    readonly List<Thumb> grips = new List<Thumb>();
    Rect from, rest; // from：开始拖的时候；rest：没拉满时在哪、多大
    Point at;
    public bool Tall { get; private set; }         // 正拉得和屏幕一样高
    public event Action Done;                      // 拉完了
    public Func<Point> Mouse;                      // 鼠标在屏幕上的位置，自测时换掉
    public IList<Thumb> Grips { get { return grips; } }

    public Sizer(Sheet win, double scale, bool tall) {
        this.win = win;
        this.scale = scale;
        Tall = tall;
        Mouse = () => { var p = Forms.Cursor.Position; return new Point(p.X / scale, p.Y / scale); };
        // 角放在后面加，盖在边上面
        foreach (var d in new[] { "-1,0", "1,0", "0,-1", "0,1", "-1,-1", "1,-1", "-1,1", "1,1" }) {
            var side = Vector.Parse(d);
            Add((int)side.X, (int)side.Y);
        }
        win.Twice = o => { if (!TopBar.Has(o)) return false; Full(); return true; };
    }
    /// 一条边或一个角。x、y：-1 是左和上，1 是右和下，0 是不动。看不见，只有鼠标会变样子
    void Add(int x, int y) {
        const double Out = 5; // 伸到外面一点，好抓，也少挡里面的
        bool corner = x != 0 && y != 0;
        double size = Out + (!corner ? 3 : y > 0 ? 16 : 8), edge = Sheet.Edge - Out; // 上面的角小一点，别挡住 ×
        var face = new FrameworkElementFactory(typeof(Border));
        face.SetValue(Border.BackgroundProperty, Look.B(0x01000000)); // 全透明的地方点不到
        var g = new Thumb {
            Template = new ControlTemplate(typeof(Thumb)) { VisualTree = face }, Tag = new Vector(x, y), Margin = new Thickness(edge),
            HorizontalAlignment = x < 0 ? HorizontalAlignment.Left : x > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
            VerticalAlignment = y < 0 ? VerticalAlignment.Top : y > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch,
            Cursor = y == 0 ? Cursors.SizeWE : x == 0 ? Cursors.SizeNS : x == y ? Cursors.SizeNWSE : Cursors.SizeNESW
        };
        if (x != 0) g.Width = size;
        if (y != 0) g.Height = size;
        g.DragStarted += delegate { from = Now; at = Mouse(); };
        g.DragDelta += delegate {
            var by = Mouse() - at;
            if (y != 0 && by.Y != 0) Tall = false; // 只拉宽的话，还是和屏幕一样高
            Move(Pull(from, x, y, by));
        };
        g.DragCompleted += delegate { Finish(); };
        grips.Add(g);
        ((Grid)win.Content).Children.Add(g);
    }
    /// 拉了以后在哪、多大。对面那条边不动；太小了就停住
    public static Rect Pull(Rect r, int x, int y, Vector by) {
        double w = Math.Max(Narrow, r.Width + x * by.X), h = Math.Max(Short, r.Height + y * by.Y);
        return new Rect(x < 0 ? r.Right - w : r.Left, y < 0 ? r.Bottom - h : r.Top, w, h);
    }
    /// 放到哪、多大。正拉满着，就在那块屏幕上还是拉满
    public void Put(Rect r) {
        rest = r;
        Move(Tall ? Filled(r) : r);
    }
    /// 拉到和屏幕一样高，或者变回来。宽窄不变
    public void Full() {
        var r = Now;
        if (!Tall) rest = r;
        Tall = !Tall;
        if (Tall) Move(Filled(r));
        else {
            var a = Area(r);
            double h = Math.Min(rest.Height, a.Height);
            Move(new Rect(r.X, Math.Max(a.Top, Math.Min(rest.Top, a.Bottom - h)), r.Width, h));
        }
        Finish();
    }
    void Finish() { if (Done != null) Done(); }
    Rect Now { get { return new Rect(win.Left, win.Top, win.Width, win.Height); } }
    Rect Filled(Rect r) {
        var a = Area(r);
        const double Over = Sheet.Edge - Gap; // 阴影可以伸到外面
        return new Rect(r.X, a.Top - Over, r.Width, a.Height + Over * 2);
    }
    /// 这个位置在哪块屏幕上，那块屏幕除了任务栏还剩多大
    Rect Area(Rect r) {
        var a = Forms.Screen.FromRectangle(
            new System.Drawing.Rectangle((int)(r.X * scale), (int)(r.Y * scale), (int)(r.Width * scale), (int)(r.Height * scale))).WorkingArea;
        return new Rect(a.X / scale, a.Y / scale, a.Width / scale, a.Height / scale);
    }
    /// 位置和大小一次换好，拉左边、上边时对面才不会抖
    void Move(Rect r) {
        var h = new WindowInteropHelper(win).Handle;
        if (h == IntPtr.Zero) {
            win.Left = r.X;
            win.Top = r.Y;
            win.Width = r.Width;
            win.Height = r.Height;
            return;
        }
        int x = (int)Math.Round(r.Left * scale), y = (int)Math.Round(r.Top * scale);
        Native.SetWindowPos(h, IntPtr.Zero, x, y, (int)Math.Round(r.Right * scale) - x, (int)Math.Round(r.Bottom * scale) - y, 0x14);
    }
}
