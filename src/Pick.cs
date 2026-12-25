// 弹出的小菜单。这里有换模型、选思考程度的那个，两个输入框旁边都有。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

/// 点一下弹出小菜单的文字。菜单里有什么，由各个菜单自己定
abstract class Menu : Grid {
    protected readonly TextBlock name = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, level = Look.Text("", 13, Look.Mute);
    protected readonly Button face;
    readonly Popup pop;
    int shut; // 上次收起是什么时候

    /// most：名字最多占多宽，再长就省略
    protected Menu(double most) {
        name.MaxWidth = most;
        level.Margin = new Thickness(5, 0, 0, 0);
        var arrow = Look.Text("▾", 11, Look.Mute);
        arrow.Margin = new Thickness(5, 0, 0, 0);
        face = Look.Button("Name", Look.Row(name, level, arrow), () => {
            // 菜单开着时点这里，会先因为“点了外面”收起来，别又打开
            if (unchecked(Environment.TickCount - shut) > 250) Open = !Open;
        });
        pop = new Popup {
            PlacementTarget = face, Placement = PlacementMode.Top, VerticalOffset = -2, StaysOpen = false, AllowsTransparency = true
        };
        pop.Closed += delegate { shut = Environment.TickCount; };
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(face);
        Children.Add(pop);
    }
    public bool Open {
        get { return pop.IsOpen; }
        set { if (value) pop.Child = List(); pop.IsOpen = value; }
    }
    public string Says { get { return (name.Text + " " + level.Text).Trim(); } }
    protected void Say(string what, string more) {
        name.Text = what;
        level.Text = more;
        level.Visibility = more.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    /// 能滚的那部分，和一直看得到的那部分（没有就是 null）
    protected abstract void Fill(StackPanel list, StackPanel foot);
    /// 菜单里的内容
    public FrameworkElement List() {
        var list = new StackPanel { Margin = new Thickness(7) };
        var foot = new StackPanel { Margin = new Thickness(7, 0, 7, 7) };
        Fill(list, foot);
        var scroll = Look.Scroll();
        scroll.MaxHeight = 320;
        scroll.Content = list;
        var all = new StackPanel(); // 思考程度一直看得到，模型多了只滚上面
        all.Children.Add(scroll);
        if (foot.Children.Count > 0) all.Children.Add(foot);
        var g = new Grid { Width = 316, Margin = new Thickness(12), Cursor = Cursors.Arrow };
        var round = new CornerRadius(13);
        g.Children.Add(
            new Border { CornerRadius = round, Background = Look.Panel, Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.25 } });
        g.Children.Add(
            new Border { CornerRadius = round, Background = Look.Panel, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Child = all });
        System.Windows.Documents.TextElement.SetFontFamily(g, Look.Font);
        TextOptions.SetTextFormattingMode(g, Look.Mode);
        return g;
    }
    protected static Border Split() { return new Border { Height = 1, Background = Look.Line, Margin = new Thickness(2, 6, 2, 4) }; }
    /// 一行能点的。on：现在用的就是它；note：右边的小字
    protected Button Line(string word, string note, bool on, Action click) {
        var say = Look.Text(word, 14, Look.Ink);
        say.TextWrapping = TextWrapping.NoWrap;
        say.TextTrimming = TextTrimming.CharacterEllipsis;
        return Row(Look.Ends(say, Look.Row(Look.Text(note, 12.5, Look.Mute), Look.Text(on ? " ✓" : "", 13, Look.Mark))), click);
    }
    protected Button Row(UIElement content, Action click) {
        var b = Look.Button("Item", content, () => { Open = false; click(); });
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Focusable = false; // 字还打在输入框里
        b.VerticalAlignment = VerticalAlignment.Stretch;
        return b;
    }
    /// 思考程度：一排小按钮，下面一句说明。levels：给程序的名字和给人看的名字
    protected UIElement Levels(IList<Choice> levels, string now, Action<string> pick, string about) { return Chips("思考程度", levels, now, pick, about, Mind.Say); }
    /// 一排小按钮，选一个。tip：鼠标停在上面时说什么
    protected UIElement Chips(string title, IList<Choice> choices, string now, Action<string> pick, string about, Func<string, string> tip) {
        var all = new StackPanel { Margin = new Thickness(9, 3, 9, 4) };
        all.Children.Add(Look.Text(title, 12.5, Look.Mute));
        var row = new WrapPanel { Margin = new Thickness(0, 6, -8, 0) };
        foreach (var x in choices) {
            string id = x.Id;
            var b = Look.Button(id == now ? "Dark" : "Chip", x.Name, () => { Open = false; pick(id); });
            b.Padding = new Thickness(7, 2, 7, 3);
            b.FontSize = 12.5;
            b.ToolTip = tip(id);
            b.Focusable = false;
            b.Margin = new Thickness(0, 0, 4, 5);
            row.Children.Add(b);
        }
        if (choices.Count > 0) all.Children.Add(row);
        var say = Look.Text(about, 12.5, Look.Mute);
        say.Margin = new Thickness(0, choices.Count == 0 ? 4 : 1, 0, 0);
        all.Children.Add(say);
        return all;
    }
}

/// 提问用哪个模型，按供应商列出来；底下还能选要动手时交给谁
class Pick : Menu {
    readonly Settings set;
    public event Action<Shop, string> Use;
    public event Action<string> Think; // 选了哪一档思考
    public event Action<Agent> Hire;   // 要动手时交给谁
    public event Action Manage;

    public Pick(Settings s, double most) : base(most) { set = s; Refresh(); }
    /// 换过了，或者设置里改过
    public void Refresh() {
        var p = set.Now;
        Say(p.Model.Length > 0 ? p.Model : "还没填模型", p.Level(p.Model));
        face.ToolTip = p.Name.Length == 0 ? null
            : p.Name + "：" + p.Model + (level.Text.Length > 0 ? "，思考程度：" + Mind.Say(level.Text) : "") + "。点一下换";
    }
    /// 正在用的模型能不能调思考
    public bool Tunes { get { return level.Text.Length > 0; } }

    protected override void Fill(StackPanel list, StackPanel foot) {
        foreach (var x in set.Shops) {
            var p = x;
            var owes = Look.Text(p.Owes ? "余额不足" : "", 12.5, Look.Bad);
            var head = Look.Ends(Look.Text(p.Name, 12.5, Look.Mute), owes);
            head.Margin = new Thickness(9, list.Children.Count == 0 ? 3 : 7, 9, 1);
            list.Children.Add(head);
            foreach (string m in p.Models) {
                string word = m;
                list.Children.Add(Line(m, p.Sees(m) == false ? "看不了图" : "", p == set.Now && m == p.Model, () => { if (Use != null) Use(p, word); }));
            }
        }
        foot.Children.Add(Split());
        if (set.Now.Model.Length > 0) {
            var levels = set.Now.Mind(set.Now.Model).Levels;
            foot.Children.Add(Levels(
                levels.Select(l => new Choice { Id = l, Name = l }).ToList(), set.Now.Level(set.Now.Model), l => { if (Think != null) Think(l); },
                levels.Count == 0 ? "这家由服务商决定，这里调不了。"
                    : "越高越准，也越慢越贵。" + (levels[0] == "minimal" ? "minimal 接近关掉。" : levels[0] != "off" ? "这个模型关不掉。" : "")));
            foot.Children.Add(Split());
        }
        var here = Agent.Found;
        if (here.Count > 1) {
            foot.Children.Add(Chips("要动手时交给", here.Select(a => new Choice { Id = a.Id, Name = a.Name }).ToList(), Agent.Now(set.Aide).Id,
                id => { if (Hire != null) Hire(Agent.Of(id)); }, "只管动手做事，提问还是用上面选的模型。", id => null));
            foot.Children.Add(Split());
        }
        foot.Children.Add(Row(Look.Text("管理供应商", 13, Look.Mute), () => { if (Manage != null) Manage(); }));
    }
}
