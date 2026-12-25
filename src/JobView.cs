// 交给助手以后，答案的位置显示这些：清单、进度、做好的文件。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Path = System.IO.Path;

/// 用户在清单上点了什么
class Orders {
    public Action Start = () => { }, Drop = () => { }, Just = () => { };             // 开始做、算了、不用做直接回答
    public Action<bool> Nod = y => { };                                              // 清单外的那一步，同不同意
    public Action<string> Model = m => { }, Level = l => { }, Move = f => { };       // 换模型、换思考程度、选工作区
    public Action<Agent> Swap = a => { };                                            // 换个助手
    public Func<string> Usual = () => "";                                            // 默认的工作区，空的就是没有
    public Action<Rule> Rule = r => { };
    public Action<Job> Fork = j => { };                                              // 不动原来的，另存一份；再点换回去
    public Func<bool> Calls = () => false;                                           // 做完了小人会不会来说一声
    public Action<Errand> More = e => { }, Undo = e => { };                          // 先拦下的那几样让它做，接着做；做完了撤回
    public Action<string> Open = p => { }, Near = p => { };                          // 打开文件、打开所在的文件夹
    public Action<Turn, Shown, string> Show = (t, x, p) => { };                      // 有好几个同名的，用户点了要打开的那个
    public Func<string, string> Browse = f => null;                                  // 让用户挑一个文件夹，null 就是没挑
}

/// 工作区：助手待在哪个文件夹
class FolderMenu : Menu {
    readonly Errand e;
    readonly Orders o;
    static string Dir(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    public FolderMenu(Errand e, Orders o) : base(300) { this.e = e; this.o = o; Say(Nice(e.Folder), ""); face.ToolTip = e.Folder + "。点一下换，只管这次对话"; }
    /// 桌面和文档不写一长串
    public static string Nice(string folder) {
        string desk = Dir(Environment.SpecialFolder.DesktopDirectory), docs = Dir(Environment.SpecialFolder.MyDocuments);
        return Gate.Same(folder, desk) ? "桌面" : Gate.Under(folder, desk) ? "桌面" + folder.Substring(desk.Length)
            : Gate.Under(folder, docs) ? "文档" + folder.Substring(docs.Length) : folder;
    }
    /// 短一点，又看得出在哪：上一层文件夹加名字
    public static string Brief(string path, string folder) {
        string p = path.TrimEnd('\\'), nice = Nice(p), up = Path.GetFileName(Path.GetDirectoryName(p) ?? "");
        return (Gate.Under(p, folder) ? p.Substring(folder.TrimEnd('\\').Length + 1) : nice != p || up.Length == 0 ? nice : up + "\\" + Path.GetFileName(p))
            + (path.EndsWith("\\") ? "（整个文件夹）" : "");
    }
    /// 写在一句话里的，太长就只留最后一层
    public static string Quote(string folder) { string s = Nice(folder); return "“" + (s.Length <= 18 ? s : "…\\" + Path.GetFileName(folder.TrimEnd('\\'))) + "”"; }
    protected override void Fill(StackPanel list, StackPanel foot) {
        string usual = o.Usual();
        foreach (string f in new[] { e.Folder, usual }.Where(Gate.Room).Distinct(StringComparer.OrdinalIgnoreCase)) {
            string to = f;
            list.Children.Add(Line(Nice(f), Gate.Same(f, usual) ? "默认" : "", Gate.Same(f, e.Folder), () => o.Move(to)));
        }
        foot.Children.Add(Split());
        foot.Children.Add(Row(Look.Text("选别的文件夹…", 13, Look.Mute), () => { string to = o.Browse(e.Folder); if (to != null) o.Move(to); }));
        var about = Look.Text("助手在这里面随便看，别处的先拦下。换了只管这次对话，默认的在设置里改。", 12.5, Look.Mute);
        about.Margin = new Thickness(9, 3, 9, 4);
        foot.Children.Add(about);
    }
}

/// 交给谁、用哪个模型、想多深
class HelperMenu : Menu {
    readonly Errand e;
    readonly Orders o;
    public HelperMenu(Errand e, Orders o) : base(250) {
        this.e = e;
        this.o = o;
        string model = Choices.Name(e.Can.Models, e.Can.Model);
        if (e.Name.StartsWith("DeepSeek")) model = System.Text.RegularExpressions.Regex.Replace(model, "(?i)^deepseek-", ""); // 前面写过了
        Say(e.Name + (model.Length > 0 ? "，" + model : ""), e.Can.Levels.Count > 0 ? Choices.Name(e.Can.Levels, e.Can.Level).ToLowerInvariant() : "");
        face.ToolTip = "点一下换" + (Agent.Found.Count > 1 ? "助手、" : "") + "模型" + (e.Can.Levels.Count > 0 ? "和思考程度" : "") + "，会记住";
    }
    static TextBlock Head(string s) { var t = Look.Text(s, 12.5, Look.Mute); t.Margin = new Thickness(9, 3, 9, 1); return t; }
    protected override void Fill(StackPanel list, StackPanel foot) {
        var here = Agent.Found;
        if (here.Count > 1) {
            list.Children.Add(Head("交给谁"));
            foreach (var x in here) { var a = x; bool now = Agent.Of(e.By) == a; list.Children.Add(Line(a.Name, "", now, () => { if (!now) o.Swap(a); })); }
            list.Children.Add(Split());
        }
        list.Children.Add(Head(e.Can.Models.Count > 0 ? e.Name + " 里能用的模型" : "正在打开 " + e.Name + "…"));
        foreach (var m in e.Can.Models) { string id = m.Id; list.Children.Add(Line(m.Name, "", m.Id == e.Can.Model, () => o.Model(id))); }
        if (e.Can.Levels.Count == 0) return;
        foot.Children.Add(Split());
        foot.Children.Add(Levels(e.Can.Levels.Select(l => new Choice { Id = l.Id, Name = l.Name.ToLowerInvariant() }).ToList(), e.Can.Level, l => o.Level(l), "越高越准，也越慢。每个模型各记各的。"));
    }
}

/// 权限等级
class RuleMenu : Menu {
    readonly Errand e;
    readonly Orders o;
    // {0}：工作区。写“这个文件夹”看不出是哪个
    static readonly string[] names = { "只做勾上的", "{0}里放手做" },
        tips = { "只做勾上的，中途不用你确认。", "{0}里新建、改、删都不问你，先备份，能撤回。运行命令、动别处的文件先问。" },
        about = { "清单外的先拦下，你点一下再接着做", "这里面新建、改、改名、删都不问你，能撤回；别处的、没说过的上网先问" };
    static string Fit(string[] all, int i, Errand e) { return all[i].Replace("{0}", FolderMenu.Quote(e.Folder)); }
    public static string Tip(Errand e) { return Fit(tips, (int)e.Rule, e); }
    public RuleMenu(Errand e, Orders o) : base(300) { this.e = e; this.o = o; Say(Fit(names, (int)e.Rule, e), ""); face.ToolTip = "点一下换，会记住"; }
    protected override void Fill(StackPanel list, StackPanel foot) {
        for (int i = 0; i < names.Length; i++) {
            var rule = (Rule)i;
            var words = new StackPanel();
            words.Children.Add(Look.Text(Fit(names, i, e), 14, Look.Ink));
            words.Children.Add(Look.Text(about[i], 12.5, Look.Mute));
            list.Children.Add(Row(Look.Ends(words, Look.Text(rule == e.Rule ? " ✓" : "", 13, Look.Mark)), () => o.Rule(rule)));
        }
        foot.Children.Add(Split());
        var all = Look.Text("运行命令，哪一档都要你一条条点头。改动、删除已有的文件前，先备份。", 12.5, Look.Mute);
        all.Margin = new Thickness(9, 3, 9, 4);
        foot.Children.Add(all);
    }
}

class JobView : StackPanel {
    readonly Errand e;
    public Errand Of { get { return e; } }
    readonly Orders o;
    readonly StackPanel body = new StackPanel(), foot = new StackPanel(); // foot：按钮。没变时不重画，免得正点着就换掉了
    int seen = -1;
    object kept;
    bool past;
    Button go;
    public FolderMenu Folder;
    public HelperMenu Helper;
    public RuleMenu Rule;

    public JobView(Errand e, Orders o) {
        this.e = e;
        this.o = o;
        Margin = new Thickness(0, 0, 6, 8);
        Children.Add(body);
        Children.Add(foot);
        Refresh();
    }
    /// 已经在说下一句了：结果留着看，不能再接着做
    public void Past() { past = true; seen = -1; kept = null; Refresh(); }
    public void Refresh() {
        if (e.Stamp == seen) return;
        seen = e.Stamp;
        body.Children.Clear();
        object now = e.Step == Step.Run ? Tuple.Create(e.Step, e.Rule, e.Asking) : (object)e.Stamp;
        bool same = now.Equals(kept);
        kept = now;
        if (!same) { foot.Children.Clear(); Folder = null; Helper = null; Rule = null; }
        switch (e.Step) {
            case Step.Look: if (e.Homeless) Pick(); else body.Children.Add(Small("先列出要做哪几件给你看，还没有动手。")); break;
            case Step.List: List(); break;
            case Step.Run: Run(!same); break;
            case Step.Done: Done(); break;
            case Step.Off: body.Children.Add(Small("好，什么都没做。想换个说法，直接在下面写。")); Strays(); break;
        }
    }
    // ---- 小零件 ----
    static TextBlock Small(string s, Brush c = null) { var t = Look.Text(s, 13, c ?? Look.Mute); t.Margin = new Thickness(0, 0, 0, 8); t.LineHeight = 20; return t; }
    static TextBlock Title(string s, Brush c = null) {
        var t = Look.Text(s, 15.5, c ?? Look.Ink);
        t.FontWeight = FontWeights.Bold;
        t.Margin = new Thickness(0, 0, 0, 8);
        return t;
    }
    /// 要用户勾的一行
    static CheckBox Tick(object words, bool on, Action<bool> set) {
        var c = new CheckBox {
            Style = Look.Get("Check"), Content = words, IsChecked = on, VerticalContentAlignment = VerticalAlignment.Top, // 勾对着大字那一行
            Margin = new Thickness(-8, 0, 0, 2)
        };
        c.Click += delegate { set(c.IsChecked == true); };
        return c;
    }
    static Button Chip(string style, string s, Action click) { var b = Look.Button(style, s, click); b.FontSize = 13; b.Margin = new Thickness(8, 0, 0, 0); return b; }
    static StackPanel Words(string title, string more, Brush c) {
        var s = new StackPanel();
        s.Children.Add(Look.Text(title, 14.5, Look.Ink));
        if (more.Length > 0) s.Children.Add(Sub(more, c));
        return s;
    }
    static TextBlock Sub(string s, Brush c) { var t = Look.Text(s, 13, c); t.Margin = new Thickness(0, 2, 0, 0); return t; }
    /// 要用户拿主意的一步
    static Border Card(StackPanel words, params Button[] all) {
        if (all.Length > 0) { var b = Buttons(all); b.Margin = new Thickness(0, 10, 0, 0); words.Children.Add(b); }
        return new Border {
            Child = words, BorderBrush = Look.Mark, BorderThickness = new Thickness(1.5), Background = Brushes.White, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(13, 10, 13, 11), Margin = new Thickness(0, 2, 0, 8)
        };
    }
    static StackPanel Buttons(params Button[] all) {
        var r = Look.Row(all);
        r.HorizontalAlignment = HorizontalAlignment.Right;
        r.Margin = new Thickness(0, 4, 0, 4);
        return r;
    }

    // ---- 第一次：选工作区 ----
    void Pick() {
        body.Children.Add(Title("先给助手选个工作区"));
        if (e.Tip.Length > 0) body.Children.Add(Small(e.Tip + "。", Look.Bad));
        body.Children.Add(Small("就是一个你指定的文件夹。助手在里面随便看，做好的文件也放这里；别处的文件，清单上没写就先拦下。"));
        body.Children.Add(Small(o.Usual().Length == 0 ? "选好就记成默认的，以后在设置里能改，每个对话也能单独换。" : "只管这次对话，默认的在设置里改。"));
        var pick = Chip("Dark", "选文件夹…", () => { string to = o.Browse(""); if (to != null) o.Move(to); });
        var drop = Chip("Chip", "算了", () => o.Drop());
        foot.Children.Add(e.Typed ? Buttons(drop, Chip("Chip", "不用做，直接回答", () => o.Just()), pick) : Buttons(drop, pick));
    }

    // ---- 清单 ----
    /// 大字是整体做什么；小字一行一个，写勾上以后它能读什么、写什么、改什么
    StackPanel Item(Job j) {
        if (j.Cannot.Length > 0) return Words(j.Title, j.Cannot, Look.Mute);
        var s = Words(j.Title, "", Look.Mute);
        if (j.Detail.Length > 0) s.ToolTip = j.Detail;
        string to = j.Paths.All(p => Gate.Same(Path.GetDirectoryName(p), e.Folder)) ? j.Files : string.Join("、", j.Paths.Select(FolderMenu.Nice));
        Action<TextBlock, IEnumerable<string>> add = (t, paths) => { t.ToolTip = string.Join("\n", paths); s.Children.Add(t); };
        if (j.Reads.Count > 0) add(Sub("会读：" + string.Join("、", j.Reads.Select(p => FolderMenu.Brief(p, e.Folder))), Look.Mute), j.Reads);
        if (j.Blind.Count > 0) add(Sub("里面读不了的：" + Job.Few(j.Blind), Look.Bad), j.Blind.Take(60));
        if (j.Web.Length > 0) s.Children.Add(Sub("会上网：" + j.Web, Look.Mute));
        if (j.Act == Act.Get) {
            string from = Fetch.Host(j.Link), name = j.Paths.Count > 0 ? to : "找到的文件，放进" + FolderMenu.Quote(j.Place);
            var line = Sub("会下载：" + name + "（" + (from.Length > 0 ? "来自 " + from + "，" : "") + "只保存，不打开）", Look.Mute);
            line.ToolTip = (j.Link.Length > 0 ? j.Link + "\n" : "") + string.Join("\n", j.Paths);
            s.Children.Add(line);
            if (j.Paths.Any(Gate.Program)) s.Children.Add(Sub("这是能直接运行的程序，打开前先看清是不是官方的", Look.Bad));
            return s;
        }
        if (j.Hops.Count > 0) { foreach (var g in Hops(j)) add(g.Key, g.Value); }
        if (j.Skips.Count > 0) add(Sub("动不了：" + Job.Few(j.Skips), Look.Bad), j.Skips);
        if (j.Act == Act.Run) {
            s.Children.Add(Sub("会运行命令：每条先给你看，你点了才跑。命令做的事撤不回来", Look.Bad));
            if (j.Paths.Count > 0) add(Sub((j.Old ? "会改：" : "会做出：") + to + (j.Old ? "（改前先备份）" : ""), j.Old ? Look.Bad : Look.Mute), j.Paths);
            return s;
        }
        if (j.Redo) add(Sub("会整份重写：" + to + "（原来的排版和图会没，改前先备份）", Look.Bad), j.Paths);
        else if (j.Paths.Count > 0) add(Writes(to, j.Old, j.Paths.All(p => p.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) ? "，Excel 能打开" : j.Paths.Any(Office.Makes) && (j.Was.Count == 0 || j.Anew) && j.Reads.Any(Office.Is) ? "，图和排版带不过去" : ""), j.Paths);
        if (j.Place.Length > 0) add(Sub("会写：" + FolderMenu.Quote(j.Place) + "里的多个新文件，名字做的时候才定", Look.Mute), new[] { j.Place });
        if (j.Act != Act.Write || !j.Old && j.Was.Count == 0) return s;
        var fork = Look.Button("Chip", j.Old ? "另存一份，不动原来的" : "不另存了，还是改原来的", () => o.Fork(j));
        fork.Click += (x, k) => k.Handled = true; // 按钮在勾选框里面，别让勾选框也当成被点了
        fork.FontSize = 12.5;
        fork.Padding = new Thickness(10, 2, 10, 3);
        fork.Margin = new Thickness(0, 6, 0, 4);
        fork.HorizontalAlignment = HorizontalAlignment.Left;
        s.Children.Add(fork);
        return s;
    }
    /// 挪和删，一行一种：去同一个地方的写在一起
    IEnumerable<KeyValuePair<TextBlock, IEnumerable<string>>> Hops(Job j) {
        Func<string, string> up = Path.GetDirectoryName, name = p => FolderMenu.Brief(p, up(p)), brief = p => FolderMenu.Brief(p, e.Folder);
        Func<string, Brush, IEnumerable<string>, KeyValuePair<TextBlock, IEnumerable<string>>> line = (s, c, tip) => new KeyValuePair<TextBlock, IEnumerable<string>>(Sub(s, c), tip.Take(60));
        if (j.Act == Act.Drop) { yield return line("会删除：" + Job.Few(j.Hops.Select(h => brief(h.From))) + "（进回收站）", Look.Bad, j.Hops.Select(h => h.From)); yield break; }
        var here = j.Hops.Where(h => Gate.Same(up(h.From), up(h.To))).ToList();
        if (here.Count > 0) yield return line("会改名：" + Job.Few(here.Select(h => brief(h.From) + " → " + name(h.To))), Look.Mute, here.Select(h => h.From + "\n　→ " + h.To));
        var rest = j.Hops.Except(here).GroupBy(h => up(h.To), StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var g in rest.Take(6))
            yield return line("会移动：" + Job.Few(g.Select(h => brief(h.From) + (Gate.Same(name(h.From), name(h.To)) ? "" : "（改叫 " + name(h.To) + "）"))) + " → " + FolderMenu.Quote(g.Key) + (Directory.Exists(g.Key) ? "" : "（新建的文件夹）") + (g.Any(h => Gate.Across(h.From, h.To)) ? "，换了个盘，东西多要等一会儿" : ""), Look.Mute, g.Select(h => h.From + "\n　→ " + h.To));
        if (rest.Count > 6) yield return line("还会移动到另外 " + (rest.Count - 6) + " 个文件夹", Look.Mute, rest.Skip(6).SelectMany(g => g.Select(h => h.From + "\n　→ " + h.To)));
    }
    /// more：新建的，还要说的一句
    static TextBlock Writes(string to, bool old, string more) {
        return old ? Sub("会改：" + to + "（改前先备份）", Look.Bad) : Sub("会写：" + to + "（新建" + more + "）", Look.Mute);
    }
    void List() {
        body.Children.Add(Title("要做这几件，勾上的才做"));
        foreach (var x in e.Jobs) {
            var j = x;
            bool can = j.Cannot.Length == 0;
            var c = Tick(Item(j), j.On && can, on => { j.On = on; Count(); });
            c.IsEnabled = can;
            c.Opacity = can ? 1 : 0.6;
            body.Children.Add(c);
        }
        Strays();
        var rows = new Grid { Margin = new Thickness(0, 8, 0, 6) };
        rows.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        rows.ColumnDefinitions.Add(new ColumnDefinition());
        Row(rows, "工作区", Folder = new FolderMenu(e, o));
        Row(rows, "交给", Helper = new HelperMenu(e, o));
        Row(rows, "权限", Rule = new RuleMenu(e, o));
        foot.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 6, 0, 0) });
        foot.Children.Add(rows);
        if (e.Tip.Length > 0) foot.Children.Add(Small(e.Tip + "。", Look.Bad));
        foot.Children.Add(Small(RuleMenu.Tip(e)));
        go = Chip("Dark", "", () => o.Start());
        var drop = Chip("Chip", "算了", () => o.Drop());
        foot.Children.Add(e.Typed ? Buttons(drop, Chip("Chip", "不用做，直接回答", () => o.Just()), go) : Buttons(drop, go));
        Count();
    }
    static void Row(Grid rows, string name, Menu menu) {
        int at = rows.RowDefinitions.Count;
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        rows.Children.Add(Look.At(Look.Text(name, 13, Look.Mute), at, 0));
        menu.HorizontalAlignment = HorizontalAlignment.Left;
        menu.Margin = new Thickness(6, 0, 0, 0);
        rows.Children.Add(Look.At(menu, at, 1));
    }
    void Count() { int n = e.Todo.Count; go.Content = "开始做 " + n + " 件"; go.IsEnabled = n > 0; }

    // ---- 正在做 ----
    void Run(bool fresh) {
        var todo = e.Todo;
        body.Children.Add(Title(todo.All(j => j.Did) && e.Granted.Count > 0 ? "正在做你刚允许的" : "正在做，做好 " + todo.Count(j => j.Did) + " 件，共 " + todo.Count + " 件"));
        // 还没动笔：它在看、在想。写明了，不然像卡住了
        var next = todo.Any(j => j.Now) || e.Asking != null ? null : todo.FirstOrDefault(j => !j.Did && !j.Held && j.Why.Length == 0);
        foreach (var j in todo) {
            var mark = new Ellipse {
                Width = 13, Height = 13, StrokeThickness = 2, Stroke = j.Did ? Look.Good : j.Now || j == next ? Look.Mark : Look.Line, Fill = j.Did ? Look.Good : Brushes.White,
                Margin = new Thickness(2, 4, 11, 0), VerticalAlignment = VerticalAlignment.Top
            };
            DockPanel.SetDock(mark, Dock.Left);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            row.Children.Add(mark);
            row.Children.Add(Words(j.Title, How(j, j == next), j.Why.Length > 0 ? Look.Bad : Look.Mute));
            body.Children.Add(row);
        }
        if (e.Stopped.Count > 0) body.Children.Add(Small("它还想：" + string.Join("；", e.Stopped) + "。没让它做。", Look.Bad));
        if (e.Wishes.Count > 0) body.Children.Add(Small("它还想做清单上没写的，先拦下了：" + string.Join("；", e.Wishes.Select(Line)) + "。", Look.Bad));
        if (!fresh) return;
        if (e.Asking != null && e.Asking.Kind == "execute") foot.Children.Add(Command(e.Asking));
        else if (e.Asking != null)
            foot.Children.Add(Card(Words("这一步清单里没有，让它做吗？", e.Asking.Say, Look.Ink), Chip("Chip", "不行", () => o.Nod(false)), Chip("Dark", "同意这一次", () => o.Nod(true))));
        var rule = Look.Row(Look.Text("权限", 13, Look.Mute), Rule = new RuleMenu(e, o));
        Rule.Margin = new Thickness(4, 0, 0, 0);
        foot.Children.Add(rule);
        foot.Children.Add(Small("可以收起窗口去忙别的" + (o.Calls() ? "，做好了我叫你" : "") + "。要停，点右下角的方块。"));
    }

    /// 一件做到哪了。next：下一个就轮到它
    static string How(Job j, bool next) {
        if (j.Why.Length > 0) return "没做成：" + j.Why;
        int n = j.Hops.Count(h => h.Did);
        switch (j.Act) {
            case Act.Write: return j.Did ? "写好了" : j.Held && !j.Now ? "草稿写好了，最后存成 " + j.At : j.Now ? "正在写 " + (j.At.Length > 0 ? j.At : j.Files) : j.Made.Count > 0 ? "写好 " + j.Made.Count + " 个了" : next ? "正在看内容，还没开始写" : "等着";
            case Act.Get: return j.Did ? "下载好了" : j.Now ? j.At.Length > 0 ? "正在下载 " + j.At : "正在找下载地址" : "等着";
            case Act.Run: return j.Did ? "做好了" : next ? "正在做，有命令要运行会先问你" : "等着";
        }
        return j.Did ? "做好了" : j.Now ? "正在" + (j.Act == Act.Drop ? "删" : "挪") + " " + j.At + (j.Hops.Count > 1 ? "，好了 " + n + " 个，共 " + j.Hops.Count + " 个" : "") : "等着";
    }
    /// 要运行一条命令：它说要干什么、要小心什么、命令原文，全给用户看
    Border Command(Want w) {
        var s = Words("要运行这条命令，可以吗？", w.Why.Length > 0 ? e.Name + " 说：" + w.Why : e.Name + " 没说这条命令要干什么。看不懂就点“不行”。", w.Why.Length > 0 ? Look.Ink : Look.Bad);
        foreach (string x in Risk.Of(w.Command)) s.Children.Add(Sub("小心：" + x, Look.Bad));
        var code = new TextBox {
            Text = w.Command, IsReadOnly = true, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxHeight = 150, Foreground = Look.Ink,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Look.Soft, BorderThickness = new Thickness(0), Padding = new Thickness(8, 6, 8, 7), Margin = new Thickness(0, 9, 0, 0)
        };
        code.Resources.Add(typeof(System.Windows.Controls.Primitives.ScrollBar), Look.Bar);
        s.Children.Add(code);
        s.Children.Add(Sub("跑完撤不回来。", Look.Mute));
        return Card(s, Chip("Chip", "不行", () => o.Nod(false)), Chip("Dark", "运行这一条", () => o.Nod(true)));
    }

    // ---- 先拦下的 ----
    /// 写法和清单上一样
    string Line(Wish w) {
        string to = w.Loose ? w.What : FolderMenu.Brief(w.What, e.Folder);
        if (w.Kind == "drop") return "会删除：" + to + "（进回收站）";
        if (w.Kind == "move") return Gate.Same(Path.GetDirectoryName(w.What.TrimEnd('\\')), Path.GetDirectoryName(w.To)) ? "会改名：" + to + " → " + Path.GetFileName(w.To) : "会移动：" + to + " → " + FolderMenu.Brief(w.To, e.Folder);
        return w.Kind == "run" ? "会运行命令：" + to + "（每条先给你看）" : w.Kind == "web" ? "会上网：" + to : w.Kind == "read" ? "会读：" + to : w.Old ? "会改：" + to + "（改前先备份）" : "会写：" + to + "（新建）";
    }
    /// 一样的直接点，几样的一个个勾
    Border Wishes() {
        var all = new StackPanel();
        all.Children.Add(Title(e.More && !past ? "它还想做这" + (e.Wishes.Count > 1 ? "几" : "一") + "步，清单上没写，先拦下了" : "它还想做的，清单上没写，没让它做"));
        ((TextBlock)all.Children[0]).FontSize = 14.5;
        if (!e.More || past) {
            foreach (var w in e.Wishes) all.Children.Add(Sub(Line(w), Look.Mute));
            all.Children.Add(Sub("需要的话在下面说一声，会重新列清单。", Look.Mute));
            return Card(all);
        }
        var go = Chip("Dark", "让它做，接着做", () => o.More(e));
        if (e.Wishes.Count == 1) e.Wishes[0].On = true; // 点按钮就是答应这一样
        foreach (var x in e.Wishes) {
            var w = x;
            var words = Sub(Line(w), w.Old || w.Kind == "drop" ? Look.Bad : Look.Ink);
            words.ToolTip = w.What + (w.To.Length > 0 ? "\n　→ " + w.To : "");
            all.Children.Add(e.Wishes.Count == 1 ? (UIElement)words : Tick(words, w.On, on => { w.On = on; go.IsEnabled = e.Ready; }));
        }
        if (e.Wishes.Any(w => w.Kind == "run")) all.Children.Add(Sub("命令做的事撤不回来。", Look.Mute));
        if (e.Wishes.Any(w => w.Kind == "web")) all.Children.Add(Sub("上网只管这次的这几件，做完就收回。", Look.Mute));
        go.IsEnabled = e.Ready;
        return Card(all, go);
    }
    /// 没来问就做了的、看了清单外的，都照实说
    void Strays() {
        if (e.Loose.Count > 0) body.Children.Add(Small("它没来问就做了：" + string.Join("；", e.Loose) + "。这类操作你在 " + e.Name + " 里允许过，所以这里拦不到。", Look.Bad));
        if (e.Peeked.Count == 0) return;
        var t = Small("它还看了：" + string.Join("；", e.Peeked.Take(5)) + (e.Peeked.Count > 5 ? "……一共 " + e.Peeked.Count + " 处" : "") + "。"
            + (e.Peeked.Any(p => p.EndsWith("（没来问）")) ? "没来问的是 " + e.Name + " 自己放行的，这里拦不到。" : ""));
        t.ToolTip = string.Join("\n", e.Peeked);
        body.Children.Add(t);
    }

    // ---- 做完了 ----
    void Done() {
        if (e.Undone || e.Undoing) { Undone(); return; }
        var did = e.Todo.Where(j => j.Did).ToList();
        var not = e.Todo.Where(j => !j.Did && !j.Fine).ToList();
        var part = not.Where(j => j.Made.Count > 0 || j.Hops.Any(h => h.Did)).ToList(); // 做了几个就断了
        bool all = not.Count == 0;
        body.Children.Add(Title(
            all ? did.Count > 0 ? "做好了，共 " + did.Count + " 件" : "看过了，没有改动" : (e.Halted ? "停下了，" : "没做完，") + (did.Count > 0 ? "做好 " + did.Count + " 件" : part.Count > 0 ? "只做了一部分" : "一件都没做成"), all && did.Count > 0 ? Look.Good : Look.Ink));
        if (e.Error.Length > 0) body.Children.Add(Small(e.Error, Look.Bad));
        foreach (var j in e.Todo) {
            Moved(j);
            if (j.Did || j.Fine) foreach (string p in j.Paths) body.Children.Add(FileRow(p, j.Same.Contains(p) ? "原来就有，没有改动" : j.All.Count == 1 ? j.Result : j.Title));
            if (j.Made.Count > 3) body.Children.Add(FileRow(j.Place, "都在" + FolderMenu.Quote(j.Place) + "里", j.Made));
            else foreach (string p in j.Made) body.Children.Add(FileRow(p, j.Did && j.All.Count == 1 ? j.Result : j.Title));
        }
        if (e.Todo.Any(j => j.Same.Count > 0)) body.Children.Add(Small(e.Name + " 看过，觉得不用改，就没有动。想重新做，在下面说“重新做，盖掉原来的”。"));
        foreach (string p in e.Extra.Where(File.Exists)) body.Children.Add(FileRow(p, e.Granted.Any(w => Gate.Same(w.What, p)) ? "清单外，你允许的" : "清单外的"));
        if (e.Also.Count > 0) { var also = Small("清单外，它在工作区里还" + Job.Few(e.Also, 5) + "。备份过了，点“撤回这次”能拿回来。"); also.ToolTip = string.Join("\n", e.Also.Take(60)); body.Children.Add(also); }
        var idle = e.Granted.Where(w => w.Kind == "write" && !e.Extra.Any(p => Gate.Same(p, w.What))).ToList();
        if (idle.Count > 0) body.Children.Add(Small("你允许了，它没写：" + string.Join("、", idle.Select(w => FolderMenu.Brief(w.What, e.Folder)))));
        foreach (var j in not.Where(j => j.Why.Length > 0)) body.Children.Add(Small("“" + j.Title + "”没做成：" + j.Why, Look.Bad));
        if (e.Unread.Count > 0) { var dark = Small("没读到或没读全，结果里可能缺它们：" + Job.Few(e.Unread, 5), Look.Bad); dark.ToolTip = string.Join("\n", e.Unread.Take(60)); body.Children.Add(dark); }
        if (part.Count > 0) body.Children.Add(Small("只做了一部分：" + string.Join("、", part.Select(j => j.Title + "（做好 " + (j.Made.Count + j.Hops.Count(h => h.Did)) + " 个）"))));
        var idler = not.Except(part).Where(j => j.Why.Length == 0).ToList();
        if (idler.Count > 0) body.Children.Add(Small("还没做：" + Errand.Names(idler)));
        if (e.Ran.Count > 0) { var ran = Small("运行过的命令：" + Job.Few(e.Ran)); ran.ToolTip = string.Join("\n", e.Ran); body.Children.Add(ran); }
        if (e.Left.Count > 0) body.Children.Add(Small("你没勾，没有做：" + Errand.Names(e.Left)));
        if (e.Wishes.Count > 0) body.Children.Add(Wishes());
        var never = e.Stopped.Where(e.Barred.Contains).ToList();
        var other = e.Stopped.Except(never).ToList();
        if (other.Count > 0) body.Children.Add(Small("它还想：" + string.Join("；", other) + "。没让它做。需要的话在下面说一声。", Look.Bad));
        if (never.Count > 0) body.Children.Add(Small("它还想：" + string.Join("；", never) + "。不让它做这类事。", Look.Bad));
        Strays();
        if (e.Said.Length > 0) body.Children.Add(Small(e.Name + " 说：" + e.Said));
        if (e.Trail.Count > 0) {
            var undo = Look.Sure("撤回这次", "再点一下就撤回", () => o.Undo(e));
            undo.FontSize = 13;
            foot.Children.Add(Look.Ends(Look.Text(e.Ran.Count > 0 ? "做得不对？除了命令做的，都能变回原样。" : "做得不对？能全部变回原样。", 13, Look.Mute), undo));
        }
        if (e.Kept.Length == 0 || e.Todo.Any(j => j.Fine) && !e.Todo.Any(j => j.Old && !j.Fine) && e.Extra.Count + e.Also.Count + e.Loose.Count == 0) return; // 原来的一个都没动，就不提备份
        var back = Chip("Chip", "看备份", () => o.Open(e.Kept));
        back.Padding = new Thickness(10, 2, 10, 3);
        var line = Look.Ends(Look.Text("改动前的原文件留了一份。", 13, Look.Mute), back);
        foot.Children.Add(line);
    }
    /// 挪好的、删掉的。做了一半的也写
    void Moved(Job j) {
        var done = j.Hops.Where(h => h.Did).ToList();
        if (done.Count == 0) return;
        if (j.Act == Act.Move && j.Result.Length > 0) body.Children.Add(Small(j.Result, Look.Bad));
        if (j.Act == Act.Drop) { var t = Small("放进了回收站：" + Job.Few(done.Select(h => FolderMenu.Brief(h.From, e.Folder)))); t.ToolTip = string.Join("\n", done.Take(60).Select(h => h.From)); body.Children.Add(t); return; }
        Func<Hop, string> how = h => Gate.Same(Path.GetDirectoryName(h.From), Path.GetDirectoryName(h.To)) ? "原来叫 " + Path.GetFileName(h.From) : "从" + FolderMenu.Quote(Path.GetDirectoryName(h.From)) + "移过来的";
        if (done.Count <= 3) foreach (var h in done) body.Children.Add(FileRow(h.To, how(h)));
        else foreach (var g in done.GroupBy(h => Path.GetDirectoryName(h.To), StringComparer.OrdinalIgnoreCase)) body.Children.Add(FileRow(g.Key, "都在" + FolderMenu.Quote(g.Key) + "里", g.Select(h => h.To).ToList(), " 个文件"));
    }
    /// 撤回了：说清楚退回了多少
    void Undone() {
        if (e.Undoing) { body.Children.Add(Title("正在撤回…")); return; }
        body.Children.Add(Title(e.Stuck.Count == 0 ? "撤回了，都变回原样了" : "撤回了，有 " + e.Stuck.Count + " 个没退回去", e.Stuck.Count == 0 ? Look.Good : Look.Ink));
        foreach (string s in e.Stuck) body.Children.Add(Small(s, Look.Bad));
        body.Children.Add(Small("撤回的是：" + Errand.Names(e.Todo.Where(j => j.Did || j.Made.Count > 0 || j.Hops.Any(h => h.Did))) + "。新做的文件放进了回收站，还想要可以去那里拿。"));
        if (e.Ran.Count > 0) body.Children.Add(Small("命令做的事撤不回来：" + Job.Few(e.Ran), Look.Bad));
    }
    /// many：很多个文件，合成一行
    UIElement FileRow(string path, string more, List<string> many = null, string unit = " 个新文件") {
        return many == null ? FileRow(path, more, () => o.Open(path), () => o.Near(path)) : Strip(many.Count + unit, more, string.Join("\n", many.Take(30)), Chip("Chip", "所在文件夹", () => o.Open(path)));
    }
    /// 一个文件一行，右边能打开
    public static UIElement FileRow(string path, string more, Action open, Action near) {
        return Strip(Path.GetFileName(path), more, path, Chip("Chip", "打开", open), Chip("Chip", "所在文件夹", near));
    }
    static UIElement Strip(string title, string more, string tip, params UIElement[] right) {
        var words = Words(title, more, Look.Mute);
        words.VerticalAlignment = VerticalAlignment.Center;
        words.ToolTip = tip;
        return new Border {
            Child = Look.Ends(words, Look.Row(right)),
            BorderBrush = Look.Line, BorderThickness = new Thickness(1), Background = Brushes.White, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 8, 10, 9), Margin = new Thickness(0, 0, 0, 8)
        };
    }
}

/// 点了“交给助手…”：先问清楚想做什么
class Clarify : StackPanel {
    public readonly TextBox Input;
    public readonly Field Field = new Field(14, 30, 90);
    public static readonly string Same = "按我刚才说的做", Table = "把表格存成文件", Note = "把回答存成笔记";
    public Clarify(Turn t, Action<Draft> tell, Action<Pic> big, Action back) {
        Margin = new Thickness(0, 6, 6, 8);
        Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(0, 0, 0, 12) });
        var head = Look.Text("想让助手做什么？", 15.5, Look.Ink);
        head.FontWeight = FontWeights.Bold;
        head.Margin = new Thickness(0, 0, 0, 9);
        Children.Add(head);
        var ideas = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
        foreach (string x in Ideas(t)) {
            string idea = x;
            var b = Look.Button("Chip", idea, () => tell(new Draft { Text = idea }));
            b.FontSize = 13;
            b.Margin = new Thickness(0, 0, 8, 8);
            ideas.Children.Add(b);
        }
        Children.Add(ideas);
        var field = Field;
        Input = field.Input;
        Input.MaxLength = 1000;
        field.Ghost.Text = "或者自己写，比如：翻成中文，存到桌面";
        field.Big += big;
        Action go = () => { if (field.Text.Length > 0) tell(field.Take()); else Input.Focus(); };
        Input.PreviewKeyDown += (o, k) => {
            if (k.Key == System.Windows.Input.Key.Enter) { k.Handled = true; if (field.Enter()) go(); }
            else if (k.Key == System.Windows.Input.Key.Escape) { k.Handled = true; back(); }
        };
        var send = Look.Button("Round", Look.Icon(Look.Up, 13), go);
        send.Width = send.Height = 30;
        send.VerticalAlignment = VerticalAlignment.Bottom;
        var line = Look.Ends(field, send);
        line.Margin = new Thickness(12, 6, 7, 6);
        Children.Add(new Border {
            Child = line, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), BorderBrush = Look.Line, Background = Brushes.White
        });
        var no = Look.Button("Chip", "不用了", back);
        no.FontSize = 13;
        var foot = Look.Ends(Look.Text("先列清单给你看，不会马上动手", 13, Look.Mute), no);
        foot.Margin = new Thickness(0, 10, 0, 0);
        Children.Add(foot);
    }
    /// 合适的才给：原话明显只是在问，就不能“按刚才说的做”
    public static List<string> Ideas(Turn t) {
        var o = new List<string>();
        if (!Asks(t.Question)) o.Add(Same);
        if (System.Text.RegularExpressions.Regex.Matches(t.Answer, @"(?m)^\s*\|.+\|\s*$").Count > 1) o.Add(Table);
        o.Add(Note);
        return o;
    }
    static bool Asks(string s) {
        return s == Draft.Explain || s.StartsWith(Draft.Translate) || System.Text.RegularExpressions.Regex.IsMatch(s,
            @"(?i)[?？]\s*$|[吗呢]\s*[。.]?\s*$|什么|怎么|为何|为什么|多少|哪|是不是|能不能|对不对|谁|如何|解释|\b(what|why|how|who|which|when|where)\b");
    }
}
