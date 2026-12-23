// 换模型、选思考程度的小菜单，两个输入框旁边都有。
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

/// 显示现在用哪个模型，点开按供应商列出来
class Pick : Grid {
    readonly Settings set;
    readonly Button face;
    readonly TextBlock name = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis }, level = Look.Text("", 13, Look.Mute);
    readonly Popup pop;
    int shut; // 上次收起是什么时候
    public event Action<Shop, string> Use;
    public event Action<string> Think; // 选了哪一档思考
    public event Action Manage;

    /// most：名字最多占多宽，再长就省略
    public Pick(Settings s, double most) {
        set = s;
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
        Refresh();
    }
    public bool Open {
        get { return pop.IsOpen; }
        set { if (value) pop.Child = List(); pop.IsOpen = value; }
    }
    /// 换过了，或者设置里改过
    public void Refresh() {
        var p = set.Now;
        name.Text = p.Model.Length > 0 ? p.Model : "还没填模型";
        level.Text = p.Level(p.Model);
        level.Visibility = level.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        face.ToolTip = p.Name.Length == 0 ? null
            : p.Name + "：" + p.Model + (level.Text.Length > 0 ? "，思考程度：" + Mind.Say(level.Text) : "") + "。点一下换";
    }
    /// 正在用的模型能不能调思考
    public bool Tunes { get { return level.Text.Length > 0; } }
    public string Says { get { return (name.Text + " " + level.Text).Trim(); } }

    /// 菜单里的内容
    public FrameworkElement List() {
        var list = new StackPanel { Margin = new Thickness(7) };
        foreach (var x in set.Shops) {
            var p = x;
            var owes = Look.Text(p.Owes ? "余额不足" : "", 12.5, Look.Bad);
            var head = Look.Ends(Look.Text(p.Name, 12.5, Look.Mute), owes);
            head.Margin = new Thickness(9, list.Children.Count == 0 ? 3 : 7, 9, 1);
            list.Children.Add(head);
            foreach (string m in p.Models) {
                string word = m;
                bool on = p == set.Now && m == p.Model, blind = p.Sees(m) == false;
                var tick = Look.Row(Look.Text(blind ? "看不了图" : "", 12.5, Look.Mute), Look.Text(on ? " ✓" : "", 13, Look.Mark));
                var say = Look.Text(m, 14, Look.Ink);
                say.TextWrapping = TextWrapping.NoWrap;
                say.TextTrimming = TextTrimming.CharacterEllipsis;
                list.Children.Add(Row(Look.Ends(say, tick), () => { if (Use != null) Use(p, word); }));
            }
        }
        var foot = new StackPanel { Margin = new Thickness(7, 0, 7, 7) };
        foot.Children.Add(Rule());
        if (set.Now.Model.Length > 0) { foot.Children.Add(Levels(set.Now)); foot.Children.Add(Rule()); }
        foot.Children.Add(Row(Look.Text("管理供应商", 13, Look.Mute), () => { if (Manage != null) Manage(); }));
        var scroll = Look.Scroll();
        scroll.MaxHeight = 320;
        scroll.Content = list;
        var all = new StackPanel(); // 思考程度一直看得到，模型多了只滚上面
        all.Children.Add(scroll);
        all.Children.Add(foot);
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
    static Border Rule() { return new Border { Height = 1, Background = Look.Line, Margin = new Thickness(2, 6, 2, 4) }; }
    /// 正在用的模型想多深。每个模型各记各的
    UIElement Levels(Shop p) {
        var mind = p.Mind(p.Model);
        string now = p.Level(p.Model);
        var all = new StackPanel { Margin = new Thickness(9, 3, 9, 4) };
        all.Children.Add(Look.Text("思考程度", 12.5, Look.Mute));
        var row = new WrapPanel { Margin = new Thickness(0, 6, -8, 0) };
        foreach (string x in mind.Levels) {
            string level = x;
            var b = Look.Button(x == now ? "Dark" : "Chip", x, () => { Open = false; if (Think != null) Think(level); });
            b.Padding = new Thickness(7, 2, 7, 3);
            b.FontSize = 12.5;
            b.ToolTip = Mind.Say(x);
            b.Focusable = false;
            b.Margin = new Thickness(0, 0, 4, 5);
            row.Children.Add(b);
        }
        if (mind.Levels.Count > 0) all.Children.Add(row);
        var say = Look.Text(
            mind.Levels.Count == 0 ? "这家由服务商决定，这里调不了。"
                : "越高越准，也越慢越贵。" + (mind.Levels[0] == "minimal" ? "minimal 接近关掉。" : mind.Levels[0] != "off" ? "这个模型关不掉。" : ""),
            12.5, Look.Mute);
        say.Margin = new Thickness(0, mind.Levels.Count == 0 ? 4 : 1, 0, 0);
        all.Children.Add(say);
        return all;
    }
    Button Row(UIElement content, Action click) {
        var b = Look.Button("Item", content, () => { Open = false; click(); });
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Focusable = false; // 字还打在输入框里
        b.VerticalAlignment = VerticalAlignment.Stretch;
        return b;
    }
}
