// 设置页最上面那块：存了哪几家供应商，添加、修改、删除。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

/// 平时是列表；添加或修改时换成一张表
class ShopView : StackPanel {
    // 名字、地址、格式：选了哪家就填好
    static readonly string[][] kinds = {
        new[] { "DeepSeek", "https://api.deepseek.com", "openai" }, new[] { "OpenAI", "https://api.openai.com/v1", "openai" },
        new[] { "Anthropic", "https://api.anthropic.com", "anthropic" }, new[] { "Gemini", "https://" + Shop.Google, "gemini" },
        new[] { "Kimi", "https://api.moonshot.cn/v1", "openai" }, new[] { "其他", "", "openai" }
    };
    readonly Settings set;
    TextBlock say;
    public event Action<Shop, string> Use;
    public event Action Changed;                             // 存了、删了、测出来了
    public Func<Shop, Task<Listing>> Ask;                    // 问这个 Key 能用哪些模型
    public Func<Shop, string, Task<Tested>> Try;             // 真的问这个模型一句

    public ShopView(Settings s) { set = s; Start(); }
    /// 一家都没存时，直接就是填写的表
    public void Start() { if (set.Shops.Count > 0) List(); else Edit(new Shop()); }
    /// 别处换了模型。正在填表就不打断
    public void Refresh() { if (form == null) List(); }
    public void Tell(string s, Brush c) { say.Text = s; say.Foreground = c; }
    public string Said { get { return say.Text; } }

    // ---- 列表 ----
    void List() {
        form = null;
        round++;
        Children.Clear();
        var list = new StackPanel();
        foreach (var p in set.Shops) list.Children.Add(Card(p));
        var add = Look.Button("Chip", "＋ 添加一家", () => Edit(new Shop()));
        add.FontSize = 13;
        say = Look.Text("Key 都加密存在本机，只发给它自己那家。", 13, Look.Mute);
        say.Margin = new Thickness(12, 0, 0, 0);
        var line = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        line.Children.Add(add);
        line.Children.Add(say);
        list.Children.Add(line);
        var row = SetView.Field("供应商", list);
        var label = (FrameworkElement)row.Children[0];
        label.VerticalAlignment = VerticalAlignment.Top;
        label.Margin = new Thickness(0, 12, 14, 0);
        Children.Add(row);
    }
    /// 一家：名字和它的模型，点模型就换
    UIElement Card(Shop p) {
        bool on = p == set.Now;
        var title = Look.Text(p.Name, 14, Look.Ink);
        title.FontWeight = FontWeights.SemiBold;
        var state = Look.Text(p.Owes ? "余额不足" : on ? "正在用" : "", 13, p.Owes ? Look.Bad : Look.Mute);
        state.Margin = new Thickness(8, 0, 0, 0);
        var edit = Look.Button("Plain", "修改", () => Edit(p));
        edit.FontSize = 13;
        edit.Margin = new Thickness(0, 0, -6, 0);
        var names = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (string m in p.Models) {
            string word = m;
            var b = Look.Button(on && m == p.Model ? "Dark" : "Chip", new TextBlock { Text = m, MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis }, () => {
                if (Use != null) Use(p, word);
            });
            b.ToolTip = m; // 太长的看不全
            b.FontSize = 13;
            b.Margin = new Thickness(0, 0, 8, 5);
            names.Children.Add(b);
        }
        var all = new StackPanel();
        all.Children.Add(Look.Ends(Look.Row(title, state), edit));
        all.Children.Add(names);
        return new Border {
            Child = all, Background = Brushes.White, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = on ? Look.Ink : Look.Line, Padding = new Thickness(12, 7, 12, 5), Margin = new Thickness(0, 0, 0, 8)
        };
    }

    // ---- 添加和修改 ----
    Shop form;                                               // 正在改哪家；null 就是列表
    string kind, format;                                     // kind：选了哪家，null 是还没选；改已经存的就是空的
    bool open, all, loading, seen;                           // open：看得到名字和地址；all：用不上的也列出来；seen：问过一次列表了
    int round;                                               // 问列表时记下，回来时变了就不要了
    string asked = "", from = "";                            // asked：提醒过换了哪家，Key 要重填；from：上次问的是哪个地址
    Listing found = new Listing();                           // 问到的
    List<string> ticked = new List<string>(), own = new List<string>(); // 勾上的；自己填的、以前存的
    readonly HashSet<string> testing = new HashSet<string>();
    readonly Dictionary<string, string> wrong = new Dictionary<string, string>(); // 哪个没连上，为什么
    TextBox name, url, find;
    PasswordBox key;
    TextBlock about, count;                                  // about：Key 下面那句
    StackPanel rows;
    FrameworkElement box;                                    // 挑模型的那一块
    Button test, rest;
    DispatcherTimer typing;

    bool Old { get { return set.Shops.Contains(form); } }
    public void Edit(Shop p) {
        form = p;
        kind = Old ? "" : null;
        Reset(p.Format, Old && p.Who.Length == 0);
        ticked = p.Models.ToList();
        own = p.Models.ToList();
        Build(p.Name, p.Url, p.GetKey());
        if (Old) Fetch();
    }
    void Reset(string how, bool show) {
        round++;
        format = how;
        open = show;
        all = loading = seen = false;
        asked = from = "";
        found = new Listing();
        ticked = new List<string>();
        own = new List<string>();
        testing.Clear();
        wrong.Clear();
    }
    /// 选了哪家。前面填的 Key 是给别家的，不留
    public void Choose(string which) {
        var k = kinds.First(x => x[0] == which);
        kind = which;
        Reset(k[2], which == "其他");
        Build(which == "其他" ? "" : k[0], k[1], "");
        if (open) url.Focus(); else key.Focus();
    }
    void Build(string named, string at, string word) {
        Children.Clear();
        bool old = Old, first = set.Shops.Count == 0;
        if (!first) {
            var title = Look.Text(old ? "修改 " + form.Name : "添加一家", 14, Look.Ink);
            title.FontWeight = FontWeights.SemiBold;
            Children.Add(SetView.Field("", title));
        }
        if (!old) {
            var line = new WrapPanel { Margin = new Thickness(0, 0, -6, 0) }; // 最后一个后面的空不算
            foreach (var k in kinds) {
                string which = k[0];
                var b = Look.Button(which == kind ? "Dark" : "Chip", which, () => Choose(which));
                b.Padding = new Thickness(10, 4, 10, 5); // 六家正好排成一行
                b.FontSize = 13;
                b.Margin = new Thickness(0, 0, 6, 4);
                line.Children.Add(b);
            }
            Children.Add(SetView.Field("哪家", line));
        }
        Boxes(named, at, word);
        if (kind != null) {
            if (open) {
                Children.Add(SetView.Field("名字", SetView.Hint(name, "自己认得就行，不填就按地址起")));
                if (kind == "其他" || old && form.Who.Length == 0) Children.Add(SetView.Field("接口格式", Formats()));
                Children.Add(SetView.Field("接口地址", SetView.Hint(url, "服务商给的 Base URL，https:// 开头")));
            }
            Children.Add(Top("Key", KeyRow(), 8));
            Children.Add(box = Top("模型", ModelBox(), 8));
            Fill();
        }
        Children.Add(SetView.Field("", Buttons(old, first)));
        say = Look.Text(kind == null ? "选一家，再填它给你的 Key。" : "只测新勾的模型：发一张小图真的问一句，花一点点 token。", 13, Look.Mute);
        Children.Add(SetView.Field("", say));
    }
    void Boxes(string named, string at, string word) {
        name = SetView.Box();
        name.Text = named;
        name.MaxLength = 20;
        url = SetView.Box();
        url.Text = at;
        url.LostKeyboardFocus += delegate { if (url.Text.Trim() != from) Fetch(); }; // 打完了才问，不把 Key 发给写了一半的地址
        key = new PasswordBox { Style = Look.Get("Box"), FontSize = 14, Password = word };
        if (typing != null) typing.Stop();
        typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        var mine = typing;
        typing.Tick += delegate { mine.Stop(); if (form != null) Fetch(); };
        key.PasswordChanged += delegate { found = new Listing(); round++; loading = false; Status(); mine.Stop(); mine.Start(); };
    }
    /// 标题靠上的一行
    static Grid Top(string label, UIElement e, double down) {
        var g = SetView.Field(label, e);
        var t = (FrameworkElement)g.Children[0];
        t.VerticalAlignment = VerticalAlignment.Top;
        t.Margin = new Thickness(0, down, 14, 0);
        return g;
    }
    UIElement Formats() {
        var line = Look.Row();
        foreach (var x in new[] { "OpenAI 兼容|openai", "Anthropic 兼容|anthropic", "Gemini 兼容|gemini" }) {
            var a = x.Split('|');
            var b = SetView.Pick("format", a[0], () => { if (format == a[1]) return; format = a[1]; Fetch(); });
            b.IsChecked = format == a[1];
            line.Children.Add(b);
        }
        return line;
    }
    UIElement KeyRow() {
        var g = new Grid();
        var hint = Look.Text("粘贴进来，会自动看它能用哪些模型", 13.5, Look.B(0xFF9A9EA8));
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(14, 0, 0, 0);
        Action show = () => hint.Visibility = key.Password.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        key.PasswordChanged += delegate { show(); };
        show();
        g.Children.Add(key);
        g.Children.Add(hint);
        about = Look.Text("", 13, Look.Mute);
        var more = Look.Button("Plain", "改名字和地址", () => { open = true; Build(name.Text, url.Text, key.Password); });
        more.FontSize = 12.5;
        more.Margin = new Thickness(8, 0, -6, 0);
        more.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
        var under = Look.Ends(about, more);
        under.Margin = new Thickness(0, 4, 0, 0);
        var all = new StackPanel();
        all.Children.Add(g);
        all.Children.Add(under);
        return all;
    }
    UIElement Buttons(bool old, bool first) {
        var line = Look.Row();
        if (kind != null) {
            test = Look.Button("Dark", "保存并测试", Check);
            test.FontSize = 13;
            test.Margin = new Thickness(0, 0, 8, 0);
            line.Children.Add(test);
        }
        if (!first) {
            var back = Look.Button("Plain", "返回", List);
            back.FontSize = 13;
            line.Children.Add(back);
        }
        if (!old || set.Shops.Count == 1) return line;
        var p = form;
        var del = Look.Sure("删掉这家", "真的删掉？", () => Cut(p));
        del.FontSize = 13;
        return Look.Ends(line, del);
    }

    // ---- 挑模型 ----
    /// Key 对不对、有哪些模型。问列表不花 token
    async void Fetch() {
        Uri to;
        try { to = Wire.Check(url.Text); } catch (UserError) { return; }
        string word = key.Password.Trim();
        if (Ask == null || kind == null || word.Length == 0 && !to.IsLoopback) return;
        if (Moved(to)) { Tell(Again, Look.Bad); return; }
        int mine = ++round;
        from = url.Text.Trim();
        var p = new Shop { Name = name.Text.Trim(), Url = from, Format = format };
        try { p.SetKey(word); } catch (Exception) { return; }
        loading = true;
        Status();
        Listing r;
        try { r = await Ask(p); } catch (Exception) { r = new Listing(); }
        if (mine != round) return;
        found = r;
        loading = false;
        seen = true;
        Status();
        Fill();
    }
    void Status() {
        about.Text = loading ? "正在看这个 Key 能用哪些模型…" : found.Error;
        about.Foreground = loading ? Look.Mute : Look.Bad;
        Fill();
    }
    UIElement ModelBox() {
        find = SetView.Box();
        find.TextChanged += delegate { Fill(); };
        find.PreviewKeyDown += (o, e) => { if (e.Key == Key.Enter) { e.Handled = true; Own(); find.Focus(); } };
        rows = new StackPanel { Margin = new Thickness(5, 5, 3, 5) };
        var scroll = Look.Scroll();
        scroll.MaxHeight = 196;
        scroll.Content = rows;
        count = Look.Text("", 12.5, Look.Mute);
        rest = Look.Button("Plain", "", () => { all = !all; Fill(); });
        rest.FontSize = 12.5;
        rest.Margin = new Thickness(6, 0, -6, 0);
        var foot = Look.Ends(count, rest);
        foot.Margin = new Thickness(1, 5, 0, 0);
        var o1 = new StackPanel();
        o1.Children.Add(SetView.Hint(find, "找模型；没有的，填名字按回车加上"));
        o1.Children.Add(new Border {
            Child = scroll, Background = Brushes.White, BorderBrush = Look.Line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 6, 0, 0)
        });
        o1.Children.Add(foot);
        return o1;
    }
    /// 能选的：存着的在最前，然后是列表里的，加上自己填的。用不上的平时收着，勾了的一定在
    List<string> Choices(bool useless) {
        var main = form.Models.Concat(found.All.Where(x => !x.Idle || ticked.Contains(x.Name)).Select(x => x.Name)).Concat(own).Distinct();
        return main.Concat(useless ? found.All.Where(x => x.Idle).Select(x => x.Name) : new string[0]).Distinct().ToList();
    }
    void Fill() {
        if (box == null || rows == null) return;
        box.Visibility = kind == "其他" || Old || seen && !loading && !found.Stranger ? Visibility.Visible : Visibility.Collapsed;
        string q = find.Text.Trim();
        var show = Choices(all).Where(m => m.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        rows.Children.Clear();
        foreach (string x in show) rows.Children.Add(Line(x));
        if (show.Count == 0) {
            var none = Look.Text(q.Length > 0 ? "没有叫这个的。确定名字没错的话，按回车加上。" : seen && !loading ? "这家没给列表。在上面填模型名，按回车加上。" : "填好 Key 就会列出来；也能在上面自己填模型名，按回车加上。", 13, Look.Mute);
            none.Margin = new Thickness(8, 5, 8, 5);
            rows.Children.Add(none);
        }
        int idle = found.All.Count(x => x.Idle);
        rest.Visibility = idle > 0 ? Visibility.Visible : Visibility.Collapsed;
        rest.Content = all ? "收起用不上的" : "还有 " + idle + " 个画图、语音等用不上的";
        Count();
    }
    void Count() { count.Text = ticked.Count == 0 ? "勾上想用的" : "勾了 " + ticked.Count + " 个，菜单里只有它们"; }
    /// 一个模型：打勾，右边写测出来能不能看图，点一下重测
    UIElement Line(string m) {
        var word = Look.Text(m, 13.5, Look.Ink);
        word.TextWrapping = TextWrapping.NoWrap;
        word.TextTrimming = TextTrimming.CharacterEllipsis;
        word.ToolTip = m;
        var tick = new CheckBox { Style = Look.Get("Check"), Content = word, IsChecked = ticked.Contains(m) };
        tick.Click += delegate { if (tick.IsChecked == true) ticked.Add(m); else ticked.Remove(m); Count(); };
        string why;
        bool? sees = form.Sees(m);
        bool failed = wrong.TryGetValue(m, out why);
        if (testing.Contains(m)) return Look.Ends(tick, Look.Text("正在测试…", 12.5, Look.Mute));
        if (sees == null && !failed || !form.Models.Contains(m)) return tick;
        var again = Look.Button("Plain", failed ? "没连上" : sees.Value ? "能看图" : "看不了图", () => Run(new List<string> { m }));
        again.Foreground = !failed && sees.Value ? Look.Good : Look.Bad;
        again.FontSize = 12.5;
        again.ToolTip = failed ? why + "\n点一下重新测" : "点一下重新测";
        return Look.Ends(tick, again);
    }
    /// 按了回车：只剩一个对得上的就勾它，不然就当是自己填的名字
    void Own() {
        string s = find.Text.Trim();
        if (s.Length == 0) return;
        var same = Choices(true).Where(m => m.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
        string pick = same.FirstOrDefault(m => string.Equals(m, s, StringComparison.OrdinalIgnoreCase)) ?? (same.Count == 1 ? same[0] : s);
        if (!own.Contains(pick)) own.Insert(0, pick);
        if (!ticked.Contains(pick)) ticked.Add(pick);
        find.Text = "";
        Fill();
    }

    // ---- 存和测 ----
    const string Again = "接口换了一家，Key 要重新填。";
    /// 换了一家，Key 还是原来那家的：清掉，不发给别家
    bool Moved(Uri to) {
        string was = Host(form), word = key.Password.Trim();
        if (was.Length == 0 || was == to.Host || asked == to.Host || word.Length == 0 || word != form.GetKey()) return false;
        asked = to.Host;
        key.Password = "";
        return true;
    }
    static string Host(Shop p) { try { return Wire.Check(p.Url).Host; } catch (UserError) { return ""; } }
    void Cut(Shop p) {
        set.Drop(p);
        set.Save();
        Start();
        if (Changed != null) Changed();
    }
    /// 存下来，有问题就说哪里不对
    public string Store() {
        var p = form;
        string word = key.Password.Trim();
        Uri to;
        try { to = Wire.Check(url.Text); } catch (UserError e) { return e.Message; }
        if (word.Length == 0 && !to.IsLoopback) return "还没填 Key。";
        if (Moved(to)) return Again;
        if (loading) return "等一下，还在看它能用哪些模型。";
        if (found.Stranger) return "先换一个对的 Key。";
        Own(); // 忘了按回车也算
        if (ticked.Count == 0 && typing.IsEnabled) { typing.Stop(); Fetch(); return "等一下，还在看它能用哪些模型。"; }
        if (ticked.Count == 0) return "至少勾一个模型。";
        if (Host(p) != to.Host) p.Facts.Clear();
        try { p.SetKey(word); } catch (Exception) { return "Key 加密失败，没有保存。"; }
        p.Name = name.Text.Trim();
        if (p.Name == Shop.Call(p.Url)) p.Name = ""; // 本来就是按地址起的，地址变了就跟着变
        p.Format = format;
        p.Url = url.Text.Trim();
        p.Models = Choices(true).Where(ticked.Contains).ToList();
        foreach (var x in found.All) if (ticked.Contains(x.Name)) p.Learn(x.Name, x.Mind);
        set.Keep(p);
        bool ok = set.Save();
        format = p.Format;
        kind = "";
        if (p.Who.Length == 0) open = true; // 不认得的地址，格式要能改
        Build(p.Name, p.Url, p.GetKey()); // 名字、标题这些跟着变
        if (Changed != null) Changed();
        return ok ? null : "存不了设置，看看程序所在的文件夹能不能写。";
    }
    void Check() {
        string bad = Store();
        if (bad != null) { Tell(bad, Look.Bad); return; }
        var fresh = form.Models.Where(m => form.Sees(m) == null).ToList();
        if (fresh.Count == 0) Tell("存好了。没有新勾的，不用再测。", Look.Good); else Run(fresh);
    }
    async void Run(List<string> names) {
        var p = form;
        var mine = say;
        foreach (string m in names) { testing.Add(m); wrong.Remove(m); }
        test.IsEnabled = false;
        Tell((names.Count == 1 ? "正在测 " + names[0] : "存好了，正在测新勾的 " + names.Count + " 个") + "…", Look.Mute);
        Fill();
        var bad = new Dictionary<string, string>();
        await Task.WhenAll(names.Select(async m => {
            var r = new Tested();
            try { r = await Try(p, m); } catch (Exception e) { r.Error = "出错了：" + e.Message; }
            if (r.Refused != null) p.Refuse(m, r.Refused);
            p.Saw(m, r.Sees);
            if (r.Error.Length > 0) bad[m] = r.Error;
            if (say != mine) return; // 等的时候走开了
            testing.Remove(m);
            if (r.Error.Length > 0) wrong[m] = r.Error;
            Fill();
        }));
        set.Save();
        if (Changed != null) Changed();
        if (say != mine) return;
        test.IsEnabled = true;
        var blind = names.Where(m => p.Sees(m) == false).ToList();
        var o = bad.Select(x => x.Key + "：" + x.Value).ToList();
        if (blind.Count > 0) o.Add(string.Join("、", blind) + " 看不了图，只能问文字。");
        int good = names.Count - bad.Count - blind.Count;
        if (o.Count > 0 && good > 0) o.Add("其他 " + good + " 个都好了。");
        Tell(o.Count > 0 ? string.Join("\n", o) : names.Count == 1 ? names[0] + " 连上了，能看图。" : names.Count + " 个都连上了，能看图。", o.Count > 0 ? Look.Bad : Look.Good);
    }
    // 自测用
    public void Enter(string u, string m, string k) { url.Text = u; key.Password = k; if (m != null) { find.Text = m; Own(); } }
    public string KeyBox { get { return key.Password; } }
    public string At { get { return url.Text; } }
    public string About { get { return about.Text; } }
    public bool Editing { get { return form != null; } }
    public bool Choosing { get { return box != null && box.Visibility == Visibility.Visible; } }
    public TextBox Find { get { return find; } }
    public string Counted { get { return count.Text; } }
    public string Named { get { return name.Text; } set { name.Text = value; } }
}
