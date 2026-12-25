// 提问的画面：定住的屏幕，在上面框选、圈重点、打字。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GdiBitmap = System.Drawing.Bitmap;
using PointF = System.Drawing.PointF;

/// 定住的画面 + 框选、圈重点 + 输入框
class AskView : Grid {
    public readonly GdiBitmap Shot;
    public readonly List<IList<PointF>> Strokes = new List<IList<PointF>>();
    public readonly CheckBox All, Web;
    public readonly Border Panel;
    public event Action<Draft> Send;
    public event Action<Pic> Big; // 点开了一张小图
    public event Action Cancel;

    readonly double scale;
    readonly Field field = new Field(17, 38, 130);
    readonly Ink ink;
    readonly Path dim = new Path { Fill = Look.B(0x75131B26) };
    readonly Rectangle edge = new Rectangle {
        Stroke = Look.Mark, StrokeThickness = 1.5, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
    };
    readonly TextBlock tip, keys;
    public readonly Pick Pick;
    readonly StackPanel chips = new StackPanel { Orientation = Orientation.Horizontal };
    readonly WrapPanel own = new WrapPanel { Margin = new Thickness(0, 10, 0, -6) }; // 用户自己加的按钮
    readonly Settings set;
    Quick quick;                     // 按了哪个按钮的快捷键：框完就发它的话。null 就是平常提问
    readonly TranslateTransform shift = new TranslateTransform();
    readonly DispatcherTimer turn = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
    readonly Client with;
    bool web;                        // 用户想不想联网。这家做不到时开关是关的，换回来还记得
    readonly bool blank, more;       // more：接着问，不是新的问题
    PointF? corner;                  // 正在拖的框，从哪个角开始
    System.Drawing.Rectangle trial;  // 正在拖的框
    bool inkLast, moved;             // inkLast：最后做的是圈画，不是打字；moved：用户自己挪过输入框
    Point? grab;
    string mood;
    int at;

    public Field Field { get { return field; } }
    public TextBox Input { get { return field.Input; } }
    public WrapPanel Thumbs { get { return field.Strip; } }
    public string Ghost { get { return field.Ghost.Text; } }
    /// 框住的地方，屏幕像素；null 就是没框。带上整个屏幕时不用框，直接画
    public System.Drawing.Rectangle? Box { get; private set; }
    bool Whole { get { return All.IsChecked == true; } }
    /// 屏幕上要发的图。没框、也没带整个屏幕，就是没有
    Pic Seen { get { return Whole ? new Pic(Shot, null, Strokes) : Box != null ? new Pic(Shot, Box, Strokes) : null; } }
    /// 要单独放大的那一块：框住的地方；带整个屏幕时，是圈的地方
    public System.Drawing.Rectangle? Part { get { var s = Seen; return s == null ? null : s.Part; } }
    /// 有没有图和文件要发。没有就是单纯提问
    public bool Sees { get { return Seen != null || field.Pics.Count > 0 || field.Docs.Count > 0; } }

    /// scale：一个界面单位等于几个屏幕像素；rest：接着问时，已经写了一半的
    public AskView(GdiBitmap shot, double scale, Settings set, Client with = null, Draft rest = null, Quick quick = null) {
        Shot = shot;
        this.set = set;
        this.quick = quick;
        this.scale = scale;
        this.with = with ?? new Client(set);
        Pick = new Pick(set, 210) { Margin = new Thickness(0, 0, 8, 0) };
        blank = global::Shot.Blank(shot);
        more = rest != null;
        rest = rest ?? new Draft();
        ink = new Ink(Strokes, 1 / scale, PointF.Empty, 3.5);
        Width = shot.Width / scale;
        Height = shot.Height / scale;
        ClipToBounds = true;
        UseLayoutRounding = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        TextElement.SetFontFamily(this, Look.Font);
        TextElement.SetForeground(this, Look.Ink);
        TextOptions.SetTextFormattingMode(this, Look.Mode);

        var pic = new Image { Source = Look.Source(shot), Width = Width, Height = Height, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.NearestNeighbor);
        tip = Look.Hint(VerticalAlignment.Top, new Thickness(0, 16, 0, 0));
        keys = Look.Hint(VerticalAlignment.Bottom, new Thickness(0, 0, 0, 16));
        foreach (var e in new UIElement[] { pic, dim, edge, ink, tip, keys }) Children.Add(e);

        All = Look.Switch("整个屏幕", set.Whole && quick == null); // 从快捷键来的，是要框一块
        Web = Look.Switch("联网搜索", false);
        web = rest.Search ?? set.Search;
        Switches();
        Fit();
        Panel = new Border {
            Child = Sheet.Frame(Body()), Width = Math.Min(844, Width - 20),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, Gap), RenderTransform = shift, Cursor = Cursors.Arrow
        };
        Children.Add(Panel);
        Mouses();
        PreviewKeyDown += Keys;
        Input.TextChanged += delegate { inkLast = false; };
        turn.Tick += delegate { if (Input.Text.Length == 0) Tip(true); };
        IsVisibleChanged += delegate { turn.IsEnabled = IsVisible; };
        field.Dropped += Dismiss;
        field.Big += p => { if (Big != null) Big(p); };
        field.Changed += Refresh;
        Drops.On(this, field.Add);
        field.Give(rest);
        Refresh();
    }
    double Gap { get { return Math.Min(70, Height / 12); } } // 输入框离屏幕下边多远
    /// 两个开关
    void Switches() {
        All.ToolTip = "把整个屏幕也发过去";
        All.Margin = new Thickness(0, 0, 18, 0);
        Web.Margin = new Thickness(0, 0, 14, 0);
        All.Click += delegate { Switched(); };
        ToolTipService.SetShowOnDisabled(Web, true);
        Web.Click += delegate { Tip(false); };
    }
    /// 接口做不到的开关变灰，说明原因
    void Fit() {
        Web.IsEnabled = with.CanSearch;
        Web.IsChecked = with.CanSearch && web;
        Web.ToolTip = with.CanSearch ? null : "现在用的接口没有自带联网搜索";
    }
    /// 记下开关现在拨在哪边
    void Note() {
        if (Web.IsEnabled) web = Web.IsChecked == true;
    }
    /// 换了供应商或模型
    public void Switch() { Note(); Pick.Refresh(); Fit(); Tip(false); }
    void Switched() {
        Box = null;
        if (!Whole) ink.Wipe(); // 关掉时圈的线没处放，一起清掉
        inkLast = Strokes.Count > 0;
        Refresh();
        Input.Focus();
    }
    /// 点了屏幕那张小图的 ×：框就不要了；是整个屏幕，就把开关关掉
    void Dismiss() { All.IsChecked = false; Switched(); }
    /// 输入框那一块：上面是小图和打字的地方，下面是常用问题和开关
    UIElement Body() {
        var cross = Look.Button("Plain", "×", Quit);
        cross.FontSize = 20;
        cross.ToolTip = more ? "回到答案，什么都不发" : "退出，什么都不发";
        cross.VerticalAlignment = VerticalAlignment.Top;
        cross.Margin = new Thickness(8, 0, -4, 0);
        DockPanel.SetDock(cross, Dock.Right);
        var top = new DockPanel();
        foreach (var e in new UIElement[] { cross, field }) top.Children.Add(e);

        Fill();
        var bottom = Look.Ends(chips, Look.Row(All, Web, Pick, Look.Button("Round", Look.Icon(Look.Up, 15), () => Go(null))));
        bottom.Margin = new Thickness(0, 12, 0, 0);
        var body = new StackPanel { Margin = new Thickness(18, 14, 16, 14) };
        body.Children.Add(top);
        body.Children.Add(own);
        body.Children.Add(bottom);
        return body;
    }
    /// 常用的话：现成的四个在开关左边，用户自己加的单独一排。名字一样的，用户的顶掉现成的
    void Fill() {
        chips.Children.Clear();
        own.Children.Clear();
        foreach (var r in Quick.Ready) chips.Children.Add(Chip(set.Quicks.FirstOrDefault(q => q.Name == r.Name) ?? r, 0));
        foreach (var q in set.Quicks.Where(q => Quick.Ready.All(r => r.Name != q.Name))) own.Children.Add(Chip(q, 6));
    }
    UIElement Chip(Quick q, double under) {
        var b = Look.Button("Chip", q.Name, () => Go(q.Say));
        b.FontSize = 13;
        b.Margin = new Thickness(0, 0, 8, under);
        if (set.Quicks.Contains(q)) b.ToolTip = q.Say + (q.Vk == 0 ? "" : "\n快捷键 " + q.Key + "，按了框完就发");
        return b;
    }
    /// 在设置里加了、改了按钮
    public void Renew() { Fill(); Refresh(); }
    /// 已经在这个画面里，又按了一个按钮的快捷键：框好了就直接发，没框就等框完再发
    public void Use(Quick q) {
        if (Sees) { Go(q.Say); return; }
        quick = q;
        Refresh();
        Input.Focus();
    }
    void Mouses() {
        // 输入框挡住要看的地方时，按着它的空白处可以挪开
        Panel.MouseLeftButtonDown += (o, e) => { moved = true; grab = e.GetPosition(this); Panel.CaptureMouse(); e.Handled = true; };
        Panel.MouseMove += (o, e) => {
            if (grab == null) return;
            var p = e.GetPosition(this);
            shift.X += p.X - grab.Value.X;
            shift.Y += p.Y - grab.Value.Y;
            grab = p;
        };
        Panel.MouseLeftButtonUp += (o, e) => { grab = null; Panel.ReleaseMouseCapture(); e.Handled = true; };
        MouseLeftButtonDown += (o, e) => { CaptureMouse(); Down(e.GetPosition(this)); };
        MouseMove += (o, e) => {
            var p = e.GetPosition(this);
            if (ink.Drawing || corner != null) Drag(p); else Cursor = Whole || Inside(Pixel(p)) ? Cursors.Pen : Cursors.Cross;
        };
        MouseLeftButtonUp += (o, e) => Release();
        LostMouseCapture += delegate { Up(); };
    }

    // ---- 框选和圈画 ----
    PointF Pixel(Point p) {
        return new PointF((float)Math.Max(0, Math.Min(Shot.Width - 1, p.X * scale)), (float)Math.Max(0, Math.Min(Shot.Height - 1, p.Y * scale)));
    }
    bool Inside(PointF q) { return Box != null && Box.Value.Contains((int)q.X, (int)q.Y); }
    Rect Area(System.Drawing.Rectangle r) { return new Rect(r.X / scale, r.Y / scale, r.Width / scale, r.Height / scale); }
    /// 在框里按下是圈重点，在框外按下是框一块新的。带上整个屏幕时，哪里都能直接圈
    public void Down(Point p) {
        var q = Pixel(p);
        Panel.Opacity = 0.35;
        if (Whole || Inside(q)) ink.Begin(q); else { corner = q; trial = System.Drawing.Rectangle.Empty; }
    }
    public void Drag(Point p) {
        var q = Pixel(p);
        if (corner == null) { ink.Move(q, Seen.Area); return; }
        trial = Marks.Box(corner.Value, q, Shot.Size);
        Paint(trial);
        ink.Visibility = Visibility.Hidden;
    }
    public void Up() {
        if (corner != null) {
            corner = null;
            if (!Marks.Small(trial)) { Box = trial; ink.Wipe(); inkLast = true; }
        } else if (ink.Drawing) { if (ink.End()) inkLast = true; } else return;
        Panel.Opacity = 1;
        ink.Visibility = Visibility.Visible;
        Refresh();
        Input.Focus();
    }
    /// 松开了鼠标。从快捷键来的，框好就发。拖到一半被别的窗口打断的，不走这里，不会自己发出去
    public void Release() {
        bool framing = corner != null;
        ReleaseMouseCapture();
        Up();
        if (framing && quick != null && !Marks.Small(trial)) Go(null);
    }
    /// 输入框正好压在框上时，挪到上面去。用户自己挪过就不动了
    void Clear() {
        if (moved) return;
        double tall = Panel.ActualHeight;
        var b = Area(Box.Value);
        bool hit = b.Bottom > Height - Gap - tall && b.Right > (Width - Panel.Width) / 2 && b.Left < (Width + Panel.Width) / 2;
        bool top = hit && b.Top > tall + 50;
        Panel.VerticalAlignment = top ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        Panel.Margin = top ? new Thickness(0, 40, 0, 0) : new Thickness(0, 0, 0, Gap);
    }
    /// 先撤圈的线，再撤框
    public bool Undo() {
        if (!ink.Undo()) { if (Box == null) return false; Box = null; }
        inkLast = Box != null || Strokes.Count > 0;
        Refresh();
        return true;
    }

    // ---- 显示 ----
    /// 换小提示。情况变了、从快捷键来的，就从最要紧的那句说起，不然轮到下一句
    public void Tip(bool next) {
        string m = Strokes.Count > 0 ? "圈" : Whole ? "全" : Box != null ? "框" : field.Docs.Count > 0 ? "文件" : field.Pics.Count > 0 ? "贴" : quick != null ? "快" + quick.Name : "空";
        if (m != mood) { at = mood == null && quick == null ? Tips.Start++ : 0; mood = m; } else if (next) at++;
        var l = quick != null && !Sees ? Tips.Quick(quick.Name) : Tips.For(Box != null, Whole, Strokes.Count > 0, Web.IsEnabled ? Web.IsChecked : null, Pick.Tunes, field.Pics.Count > 0, field.Docs.Count > 0);
        field.Ghost.Text = l[at % l.Count];
        if (next) field.Ghost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(350)));
    }
    /// 亮着的就是要发的
    void Paint(System.Drawing.Rectangle? r) {
        Geometry g = new RectangleGeometry(new Rect(0, 0, Width, Height));
        bool on = r != null && !r.Value.IsEmpty;
        edge.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) {
            var a = Area(r.Value);
            g = Geometry.Combine(g, new RectangleGeometry(a), GeometryCombineMode.Exclude, null);
            edge.Margin = new Thickness(a.X, a.Y, 0, 0);
            edge.Width = a.Width;
            edge.Height = a.Height;
        }
        g.Freeze();
        dim.Data = g;
        dim.Opacity = Whole ? 0.3 : 1;
    }
    void Refresh() {
        Paint(Box);
        field.Show(Seen);
        chips.Visibility = Sees ? Visibility.Visible : Visibility.Hidden;
        own.Visibility = Sees && own.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Tip(false);
        tip.Text = blank ? "画面是一片纯色，可能没截到。游戏请改成“无边框窗口”再试"
            : Whole ? "按住鼠标直接圈出重点；不圈也行"
            : Box == null && field.Docs.Count > 0 ? "文件收好了；也可以按住鼠标，在屏幕上再框一块一起问"
            : Box == null && field.Pics.Count > 0 ? "贴的图点开能圈重点；也可以按住鼠标，在屏幕上再框一块"
            : Box == null && quick != null ? "“" + quick.Name + "”：按住鼠标拖一个框，松手就发"
            : Box == null ? "按住鼠标拖一个框，选出想问的地方；不框就是单纯提问"
            : "在框里按住鼠标，圈出重点；在框外重新拖，就换个地方";
        string undo = Strokes.Count > 0 ? "　　Ctrl+Z 撤销一笔" : Box != null ? "　　Ctrl+Z 取消框选" : "　　Ctrl+V 贴图";
        keys.Text = "Enter 发送" + undo + "　　Esc " + (more ? "回到答案" : "退出") + "，什么都不发";
        if (Box != null) { UpdateLayout(); Clear(); } // 小图会把输入框撑高
    }
    /// 小图点开圈过了：屏幕上和小图上的线都重画
    public void Redraw() {
        ink.Redraw();
        field.Redraw();
        inkLast = Strokes.Count > 0;
        Refresh();
        Input.Focus();
    }

    // ---- 发送 ----
    /// 按键。输入法正在选字时，Enter 和 Esc 归输入法，不会走到这里
    void Keys(object o, KeyEventArgs e) {
        bool undo = e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control;
        if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button)) { e.Handled = true; if (field.Enter()) Go(null); }
        else if (e.Key == Key.Escape) { e.Handled = true; if (Pick.Open) Pick.Open = false; else Quit(); }
        else if (undo && (inkLast || Input.Text.Length == 0)) e.Handled = Undo();
    }
    public void Quit() { if (Cancel != null) Cancel(); }
    /// word：点了哪个按钮，发它的话；从快捷键来的，不点也是发它的。已经打了字的话，一起带上
    public void Go(string word) {
        string s = field.Text;
        if (word == null && quick != null) word = quick.Say;
        if (word != null) s = s.Length == 0 ? word : word + "：" + s;
        if (s.Length == 0 && Sees) s = Draft.Blank(Seen != null || field.Pics.Count > 0);
        if (s.Length == 0) { Input.Focus(); return; }
        Note();
        var d = new Draft { Text = s, Search = web };
        if (Seen != null) d.Pics.Add(Seen);
        d.Pics.AddRange(field.Pics);
        d.Docs.AddRange(field.Docs);
        if (Send != null) Send(d);
    }
}
