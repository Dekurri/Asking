// 答案窗口的内容：一问一答往下排，最下面接着问。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

class AnswerView : Grid {
    /// 一问一答在界面上的各个部分
    class Item {
        public Turn Turn;
        public RichTextBox Box;
        public StackPanel Below, Mind; // Mind：思考过程
        public string Seen = "", Mused = "";
        public Button Head;
        public TextBlock Flow, From;   // From：换成谁回答了
        public ScrollViewer View;
        public bool? Want;             // 用户自己展开或收起过
        public bool Open;
    }
    const string Plain = "接着问，我听着呢", Near = "接着问，刚才那张图我还记得", Far = "接着问，我只记得文字，看不到当时的图了";
    readonly List<Item> items = new List<Item>();
    readonly StackPanel list = new StackPanel { Margin = new Thickness(20, 14, 14, 6) };
    readonly ScrollViewer scroll = Look.Scroll();
    readonly TextBlock status = Look.Text("", 12.5, Look.Mute), cost = Look.Text("", 12.5, Look.Mute);
    readonly Field field = new Field(14, 30, 100);
    readonly Settings set;
    Button send, copy, snap, fresh;
    string hint = Plain;
    public readonly Pick Pick;
    bool busy;
    public event Action<Draft> Ask;
    public event Action Stop, New, Close, Retry, Old, More; // More：再截一张图来问
    public event Action<Shop> Swap;                        // 这家用不了，换一家再试
    public event Action<Pic> Big;                          // 点开了一张小图
    public Action<string> Open = u => { }, Copied = t => { };
    public Func<Turn, string> Cost = t => "";

    public bool Busy { get { return busy; } }
    public Field Field { get { return field; } }
    public TextBox Input { get { return field.Input; } }
    public string Hint { get { return field.Ghost.Text; } }
    public string Told { get { return cost.Text; } }
    public Turn Last { get { return items.Count == 0 ? null : items[items.Count - 1].Turn; } }

    public AnswerView(Settings s) {
        set = s;
        Pick = new Pick(s, 150);
        foreach (bool rest in new[] { false, true, false, false })
            RowDefinitions.Add(new RowDefinition { Height = rest ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        scroll.Content = list;
        scroll.PreviewMouseWheel += (o, e) => { scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * 0.6); e.Handled = true; };
        field.Changed += () => Say(hint);
        field.Big += p => { if (Big != null) Big(p); };
        Children.Add(Look.At(MakeHead(), 0, 0));
        Children.Add(Look.At(scroll, 1, 0));
        Children.Add(Look.At(MakeFoot(), 2, 0));
        Children.Add(Look.At(MakeLine(), 3, 0));
        Say(Plain);
        Working(false, "");
    }
    UIElement MakeHead() {
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); });
        cross.FontSize = 19;
        cross.ToolTip = "收起";
        fresh = Look.Button("Plain", "新问题", () => { if (New != null) New(); });
        fresh.FontSize = 13;
        var old = Look.Button("Plain", "历史", () => { if (Old != null) Old(); });
        old.FontSize = 13;
        old.ToolTip = "以前问过的";
        var name = Look.Text("Asking", 13, Look.Mute);
        name.ToolTip = "按住能挪走；双击拉到和屏幕一样高，再双击变回来";
        return Look.Head(name, Look.Row(old, fresh, cross));
    }
    /// 进度和花费，右边是复制
    UIElement MakeFoot() {
        status.TextWrapping = cost.TextWrapping = TextWrapping.NoWrap;
        status.TextTrimming = cost.TextTrimming = TextTrimming.CharacterEllipsis;
        copy = Look.Button("Chip", "复制答案", () => {
            var t = Last;
            if (t == null || t.Answer.Length == 0) return;
            Copied(Prose.Plain(t.Answer));
            copy.Content = "已复制";
        });
        copy.FontSize = 12.5;
        copy.MouseLeave += delegate { copy.Content = "复制答案"; };
        var left = new Grid();
        left.Children.Add(status);
        left.Children.Add(cost);
        var foot = Look.Ends(left, copy);
        foot.Margin = new Thickness(20, 4, 20, 10);
        foot.MinHeight = 28;
        return foot;
    }
    /// 输入框空着时的提示。贴了图就先说图
    void Say(string s) { hint = s; field.Ghost.Text = field.Pics.Count > 0 ? Tips.Got : s; }
    /// 接着问的输入框
    UIElement MakeLine() {
        Input.PreviewKeyDown += (o, e) => {
            if (e.Key == Key.Enter) { e.Handled = true; if (field.Enter() && !busy) Go(); }
            else if (e.Key == Key.Escape) {
                e.Handled = true;
                if (Pick.Open) Pick.Open = false; else if (busy) Halt(); else if (Close != null) Close();
            }
        };
        send = Look.Button("Round", null, () => { if (busy) Halt(); else Go(); });
        send.Width = send.Height = 30;
        send.VerticalAlignment = VerticalAlignment.Bottom;
        snap = Look.Button("Bare", Look.Icon(Look.Snap, 17, Look.Mute, 1.6), () => { if (More != null) More(); });
        snap.Padding = new Thickness(0);
        snap.Width = snap.Height = 30;
        snap.VerticalAlignment = VerticalAlignment.Bottom;
        snap.Margin = new Thickness(4, 0, 6, 0);
        Pick.VerticalAlignment = VerticalAlignment.Bottom;
        Pick.Margin = new Thickness(6, 0, 0, 1);
        ToolTipService.SetShowOnDisabled(snap, true);
        var line = Look.Ends(field, Look.Row(Pick, snap, send));
        line.Margin = new Thickness(12, 6, 7, 6);
        return new Border {
            Child = line, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = Look.Line,
            Background = Brushes.White, Margin = new Thickness(16, 0, 16, 16)
        };
    }
    void Halt() { if (Stop != null) Stop(); }
    public void Go() {
        if (busy || field.Text.Length == 0 && field.Pics.Count == 0) return;
        var d = field.Take();
        if (d.Text.Length == 0) d.Text = Draft.Explain;
        if (Ask != null) Ask(d);
    }

    /// 打开以前的对话。live：最后一句还在回答
    public void Load(IList<Turn> talk, bool live = false) {
        Reset();
        foreach (var t in talk) {
            Begin(t, (t.Load == null ? t.Small : new List<string>()).Select(Look.Open).Where(p => p != null));
            if (live && t == talk[talk.Count - 1]) Working(true, ""); else Finish(null);
        }
        Say(talk.Any(t => t.Lost) ? Far : talk.Any(t => t.Whole || t.Small.Count > 0) ? Near : Plain);
        scroll.UpdateLayout();
        if (live) scroll.ScrollToEnd(); else scroll.ScrollToTop();
    }
    public void Tell(string s) { cost.Text = s; }
    /// 接在花费后面：账户还剩多少
    public void Left(string s, string tip) { cost.Text += (cost.Text.Length > 0 ? "　" : "") + s; cost.ToolTip = tip; }
    public void Reset() {
        field.Wipe();
        Say(Plain);
        items.Clear();
        list.Children.Clear();
        Working(false, "");
    }
    /// 新的一问。crops：一起发的小图
    public void Begin(Turn t, IEnumerable<ImageSource> crops) {
        var pics = (crops ?? new ImageSource[0]).ToList();
        if (t.Whole || pics.Count > 0) Say(Near); else if (items.Count == 0) Say(Plain);
        var q = new DockPanel();
        if (pics.Count == 1) q.Children.Add(Look.Thumb(pics[0], 32));
        else if (pics.Count > 1) { // 好几张就单独排一行
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
            foreach (var c in pics) { var x = (FrameworkElement)Look.Thumb(c, 44); x.Margin = new Thickness(0, 0, 8, 6); row.Children.Add(x); }
            DockPanel.SetDock(row, Dock.Top);
            q.Children.Add(row);
        }
        q.Children.Add(Look.Text(t.Question, Look.Sizes[set.Size], Look.Ink));
        list.Children.Add(
            new Border {
                Child = q, Background = Look.Soft, CornerRadius = new CornerRadius(12), Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, items.Count == 0 ? 0 : 14, 6, 12)
            });
        var box = new RichTextBox {
            IsReadOnly = true, IsDocumentEnabled = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
            Foreground = Look.Ink, Padding = new Thickness(0), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, FontSize = Look.Sizes[set.Size], FontFamily = Look.Font,
            FocusVisualStyle = null, Margin = new Thickness(-5, 0, -5, 0)
        };
        box.Document.PagePadding = new Thickness(0);
        box.Document.Blocks.Clear();
        var below = new StackPanel();
        var i = new Item { Turn = t, Box = box, Below = below };
        i.Head = Look.Button("Plain", "", () => { i.Want = !i.Open; Muse(i, Musing(i)); });
        i.Head.FontSize = 12.5;
        i.Head.HorizontalAlignment = HorizontalAlignment.Left;
        i.Head.Margin = new Thickness(-6, 0, 0, 0);
        i.From = Look.Text("", 12.5, Look.Mute);
        i.From.Margin = new Thickness(0, 0, 0, 6);
        i.From.Visibility = Visibility.Collapsed;
        i.Flow = Look.Text("", 12.5, Look.Mute);
        i.Flow.LineHeight = 20;
        i.View = new ScrollViewer {
            Content = i.Flow, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, BorderBrush = Look.Line,
            BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(10, 0, 0, 0), Margin = new Thickness(1, 3, 6, 0)
        };
        i.Mind = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 10) };
        i.Mind.Children.Add(i.Head);
        i.Mind.Children.Add(i.View);
        list.Children.Add(i.From);
        list.Children.Add(i.Mind);
        list.Children.Add(box);
        list.Children.Add(below);
        items.Add(i);
        scroll.ScrollToEnd();
    }
    public void Working(bool on, string say) {
        busy = on;
        status.Text = say;
        status.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        cost.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
        copy.Visibility = !on && Last != null && Last.Answer.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        send.Content = on ? (object)new Rectangle { Width = 10, Height = 10, RadiusX = 2, RadiusY = 2, Fill = Brushes.White }
            : Look.Icon(Look.Up, 13);
        send.ToolTip = on ? "停下" : null;
        snap.IsEnabled = !on;
        fresh.ToolTip = on ? "重新截一次屏幕再问，这个会在后台答完，存进历史" : "重新截一次屏幕再问";
        snap.ToolTip = on ? "等它写完再截" : "再截一张图，接着问";
        if (!on) cost.ToolTip = null;
        if (!on) cost.Text = Last == null ? "" : Cost(Last);
    }
    /// 中途换了模型：在答案上面写一句换成了谁
    void Whose(Item i) {
        var t = i.Turn;
        var was = items.TakeWhile(x => x != i).Select(x => x.Turn).LastOrDefault(x => x.By.Length > 0 && x.Answer.Length > 0);
        bool on = was != null && t.Answer.Length > 0 && t.By.Length > 0 && (was.By != t.By || was.From != t.From);
        i.From.Text = on ? "换成 " + (was.By != t.By ? t.By : t.From) + " 回答" : "";
        i.From.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }
    /// 还在想，没开始回答
    bool Musing(Item i) { return busy && i == items[items.Count - 1] && i.Turn.Answer.Length == 0; }
    /// 思考过程：想的时候展开，只露最后几行；开始回答就收成一行。用户自己点过的，听用户的
    void Muse(Item i, bool live) {
        string s = i.Turn.Thought.Trim();
        bool on = set.ShowThought && s.Length > 0;
        i.Mind.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        i.Open = i.Want ?? live;
        i.Head.Content = (live || i.Turn.Took == 0 ? "思考过程" : "想了 " + Math.Max(1, (i.Turn.Took + 500) / 1000) + " 秒")
            + (i.Open ? "　▾" : "　▸");
        i.View.Visibility = i.Open ? Visibility.Visible : Visibility.Collapsed;
        i.View.MaxHeight = live ? 140 : double.PositiveInfinity;
        if (!i.Open) return;
        s = live && s.Length > 1200 ? s.Substring(s.Length - 1200) : Prose.Plain(s);
        if (s != i.Mused) { i.Mused = s; i.Flow.Text = s; }
        if (live) i.View.ScrollToEnd();
    }
    /// 把新收到的字画出来。本来就在最底下时才跟着往下滚
    public void Refresh() {
        if (items.Count == 0) return;
        var i = items[items.Count - 1];
        string s = i.Turn.Answer;
        bool end = scroll.VerticalOffset >= scroll.ScrollableHeight - 4;
        Whose(i);
        Muse(i, Musing(i));
        if (s == i.Seen) { if (end) scroll.ScrollToEnd(); return; }
        i.Seen = s;
        Prose.Fill(i.Box.Document, s, Look.Sizes[set.Size], Open);
        if (end) scroll.ScrollToEnd();
    }
    /// 说完了、停下了或者出错了。theirs：是这家供应商的问题
    public void Finish(string error, bool theirs = false) {
        Refresh();
        if (items.Count == 0) return;
        var i = items[items.Count - 1];
        Muse(i, false);
        i.Below.Children.Clear();
        i.Box.Visibility = i.Turn.Answer.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (error != null) {
            var t = Look.Text(error, 13.5, Look.Bad); t.Margin = new Thickness(0, 2, 0, 8); i.Below.Children.Add(t);
            var b = Look.Button("Chip", "再试一次", () => { if (!busy && Retry != null) Retry(); });
            b.FontSize = 12.5;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            var other = theirs ? set.Other(i.Turn.Shop ?? set.Now) : null;
            if (other != null) {
                var swap = Look.Button("Dark", "换成 " + other.Name + " 再试", () => { if (!busy && Swap != null) Swap(other); });
                swap.FontSize = 12.5;
                swap.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(swap);
            }
            line.Children.Add(b);
            i.Below.Children.Add(line);
        } else if (i.Turn.Note.Length > 0) {
            var t = Look.Text(i.Turn.Note, 12.5, Look.Mute);
            t.Margin = new Thickness(0, 0, 0, 8);
            i.Below.Children.Add(t);
        }
        string looked = i.Turn.Looked;
        if (looked.Length > 0) {
            var t = Look.Text(looked, 12.5, Look.Mute);
            if (i.Turn.To != null && Shop.WhoIs(i.Turn.To) == "google") { // 谷歌要求搜的词能点开看搜索结果
                t.Text = "";
                t.Inlines.Add(new Run("搜了："));
                foreach (string w in i.Turn.Words) {
                    if (t.Inlines.Count > 1) t.Inlines.Add(new Run("、"));
                    t.Inlines.Add(Prose.LinkTo(w, "https://www.google.com/search?q=" + Uri.EscapeDataString(w), Open));
                }
            }
            t.Margin = new Thickness(0, 4, 0, 2);
            t.MaxHeight = 38;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            t.ToolTip = looked;
            i.Below.Children.Add(t);
        }
        if (i.Turn.Sources.Count > 0) {
            var h = Look.Text("查了这些网页", 12.5, Look.Mute); h.Margin = new Thickness(0, 6, 0, 3); i.Below.Children.Add(h); int n = 0;
            foreach (var s in i.Turn.Sources) {
                var t = new TextBlock { FontSize = 13, Margin = new Thickness(0, 2, 0, 2), TextTrimming = TextTrimming.CharacterEllipsis };
                t.Inlines.Add(new Run(++n + "　") { Foreground = Look.Link });
                t.Inlines.Add(Prose.LinkTo(s.Title, s.Url, Open));
                i.Below.Children.Add(t);
            }
        }
        Working(false, ""); scroll.UpdateLayout(); if (error != null) scroll.ScrollToEnd();
    }
    /// 再试一次：把刚才的错误擦掉
    public void Wipe() {
        if (items.Count == 0) return;
        var i = items[items.Count - 1];
        i.Below.Children.Clear();
        i.Box.Document.Blocks.Clear();
        i.Box.Visibility = Visibility.Visible;
        i.Mind.Visibility = Visibility.Collapsed;
        i.Want = null;
        i.Seen = i.Mused = "";
    }
    // 自测用
    public string From { get { return items[items.Count - 1].From.Text; } }
    public Button Snap { get { return snap; } }
    public string Head { get { return items[items.Count - 1].Head.Content as string; } }
    public Button HeadButton { get { return items[items.Count - 1].Head; } }
    public string Flow {
        get {
            var i = items[items.Count - 1];
            return i.Mind.Visibility == Visibility.Visible && i.View.Visibility == Visibility.Visible ? i.Flow.Text : null;
        }
    }
    public bool Minds { get { return items[items.Count - 1].Mind.Visibility == Visibility.Visible; } }
}
