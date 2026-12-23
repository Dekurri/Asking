// 打字的地方，两个窗口共用。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

/// 写好了要问的：一句话，和要一起发的图
class Draft {
    public const string Explain = "解释一下"; // 有图又没打字，就是让它解释
    public string Text = "";
    public List<Pic> Pics = new List<Pic>();
    public bool? Think, Search;               // 这次要不要深度思考、联网；null 就和上一次一样
}

/// 输入框，空着的时候显示一句提示。上面一排是要一起发的小图
class Field : Grid {
    public const int Most = 6; // 一次最多贴几张
    public readonly TextBox Input;
    public readonly TextBlock Ghost;
    public readonly WrapPanel Strip = new WrapPanel { Visibility = Visibility.Collapsed };
    public event Action<Pic> Big;           // 点开了一张
    public event Action Dropped, Changed; // Dropped：去掉屏幕上的那张；Changed：贴的图多了、少了
    readonly List<Pic> pics = new List<Pic>();
    readonly Dictionary<Pic, ImageSource> faces = new Dictionary<Pic, ImageSource>(); // 贴的图缩好的样子
    readonly TextBlock full = Look.Text("一次最多贴 " + Most + " 张", 12.5, Look.Mute);
    Pic screen;

    public Field(double size, double low, double high) {
        Input = new TextBox {
            FontSize = size, MinHeight = low, MaxHeight = high, MaxLength = 4000, BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, Foreground = Look.Ink, CaretBrush = Look.Mark, Cursor = Cursors.IBeam,
            VerticalContentAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Input.Resources.Add(typeof(ScrollBar), Look.Bar);
        Ghost = Look.Text("", size, Look.B(0xFF9A9EA8));
        Ghost.IsHitTestVisible = false;
        Ghost.Margin = new Thickness(3, 0, 0, 0);
        Input.TextChanged += delegate { Ghost.Visibility = Input.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        // 粘贴：是图就收成小图，是文字就照常。Ctrl+V、Shift+Insert、右键菜单都走这里
        CommandManager.AddPreviewCanExecuteHandler(Input, (o, e) => {
            if (e.Command == ApplicationCommands.Paste && Clips.Has()) e.CanExecute = e.Handled = true;
        });
        CommandManager.AddPreviewExecutedHandler(Input, (o, e) => {
            if (e.Command == ApplicationCommands.Paste && Clips.Has()) { e.Handled = true; Paste(); }
        });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        Children.Add(Strip);
        Children.Add(Look.At(Ghost, 1, 0));
        Children.Add(Look.At(Input, 1, 0));
    }
    public string Text { get { return Input.Text.Trim(); } }
    /// 贴进来的图
    public IList<Pic> Pics { get { return pics; } }
    void Paste() {
        bool room = pics.Count < Most;
        var b = room ? Clips.Read() : null;
        if (b != null) pics.Add(new Pic(b));
        Fill();
        if (!room) Strip.Children.Add(full);
        if (b != null && Changed != null) Changed();
    }
    void Remove(Pic p) {
        if (p == screen) { if (Dropped != null) Dropped(); return; }
        pics.Remove(p);
        faces.Remove(p);
        p.Shot.Dispose();
        Fill();
        if (Changed != null) Changed();
    }
    /// 屏幕上要发的那张，排在最前面；null 就是没有
    public void Show(Pic seen) { screen = seen; Fill(); }
    /// 贴的图上圈过了，小图重新画
    public void Redraw() { faces.Clear(); Fill(); }
    ImageSource Face(Pic p) {
        ImageSource s;
        if (faces.TryGetValue(p, out s)) return s;
        s = Look.Face(p, p.Area, 300);
        if (p.Pasted) faces[p] = s; // 屏幕上那张随时在变，不记
        return s;
    }
    void Fill() {
        Strip.Children.Clear();
        foreach (var x in screen == null ? pics : new[] { screen }.Concat(pics)) {
            var p = x;
            Strip.Children.Add(
                Look.Card(Face(p), 46, () => { if (Big != null) Big(p); }, () => { Remove(p); Input.Focus(); }));
        }
        Strip.Visibility = Strip.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    /// 拿走写好的，清空
    public Draft Take() {
        var d = new Draft { Text = Text, Pics = pics.ToList() };
        pics.Clear();
        Wipe();
        return d;
    }
    /// 放回写了一半的
    public void Give(Draft d) {
        Wipe();
        pics.AddRange(d.Pics);
        Input.Text = d.Text;
        Input.CaretIndex = d.Text.Length;
        Fill();
        if (Changed != null) Changed();
    }
    public void Wipe() {
        foreach (var p in pics) p.Shot.Dispose();
        pics.Clear();
        faces.Clear();
        Input.Text = "";
        Fill();
        if (Changed != null) Changed();
    }
    /// 按了 Enter：带着 Shift 就换行，返回 false；不带就是要发送
    public bool Enter() {
        if (!Look.Shift) return true;
        int at = Input.SelectionStart;
        Input.SelectedText = "\n";
        Input.Select(at + 1, 0);
        return false;
    }
}

/// 输入框空着时轮流显示的小提示，看情况说话
static class Tips {
    public static int Start; // 每次打开从下一句说起
    public const string Got = "图收到啦！直接按回车，我就给你解释一下";
    /// deep、web：开关开没开，这家接口没有的就是 null；pasted：贴了图
    public static List<string> For(bool box, bool whole, bool marked, bool? deep, bool? web, bool pasted = false) {
        var o = new List<string>();
        if (marked) {
            o.Add("重点收到！直接按回车，或者说说想问什么");
            o.Add("圈错了？按 Ctrl + Z，我当没看见");
        } else if (whole) {
            o.Add("都看着呢！按住鼠标圈一圈，告诉我重点在哪");
            o.Add("字特别小？按住鼠标圈一圈，我看得更准");
            o.Add("不圈也行，直接按回车，我就给你解释一下");
        } else if (box) {
            o.Add("看到啦！直接按回车，我就给你解释一下");
            o.Add("在框里按住鼠标圈一圈，我就知道重点在哪");
            o.Add("框歪了？在框外面重新拖一个就好");
        } else if (pasted) {
            o.Add(Got);
            o.Add("点一下小图，就能放大圈重点");
            o.Add("还能接着贴，也能在屏幕上再框一块");
        } else {
            o.Add("想问什么？直接打字就行，我不会偷看屏幕");
            o.Add("按住鼠标拖个框，框住哪儿我就看哪儿");
            o.Add("懒得框？打开“整个屏幕”，我全都看");
            o.Add("截好图了？按 Ctrl + V 贴给我");
            if (deep == true) o.Add("“深度思考”开着呢，赶时间就关掉，我答得快些");
            if (web != null) o.Add(web.Value ? "新鲜事也能问，我会上网帮你翻翻" : "想问新鲜事？打开“联网搜索”，我上网翻翻");
            o.Add("以前问过的都在“历史”里，翻旧账我最在行");
        }
        if (deep == false) o.Insert(Math.Min(3, o.Count), "碰上难题？打开“深度思考”，我多琢磨一会儿");
        return o;
    }
}
