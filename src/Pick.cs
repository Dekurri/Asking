// 换模型的小菜单，两个输入框旁边都有。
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
    readonly TextBlock name = new TextBlock { FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly Popup pop;
    int shut; // 上次收起是什么时候
    public event Action<Shop, string> Use;
    public event Action Manage;

    /// most：名字最多占多宽，再长就省略
    public Pick(Settings s, double most) {
        set = s;
        name.MaxWidth = most;
        var arrow = Look.Text("▾", 11, Look.Mute);
        arrow.Margin = new Thickness(5, 0, 0, 0);
        face = Look.Button("Name", Look.Row(name, arrow), () => {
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
        face.ToolTip = p.Name.Length > 0 ? p.Name + "：" + p.Model + "，点一下换" : null;
    }
    public string Says { get { return name.Text; } }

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
                var tick = Look.Text(p == set.Now && m == p.Model ? "✓" : "", 13, Look.Mark);
                var say = Look.Text(m, 14, Look.Ink);
                say.TextWrapping = TextWrapping.NoWrap;
                say.TextTrimming = TextTrimming.CharacterEllipsis;
                list.Children.Add(Row(Look.Ends(say, tick), () => { if (Use != null) Use(p, word); }));
            }
        }
        list.Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(2, 6, 2, 4) });
        list.Children.Add(Row(Look.Text("管理供应商", 13, Look.Mute), () => { if (Manage != null) Manage(); }));
        var scroll = Look.Scroll();
        scroll.MaxHeight = 420;
        scroll.Content = list;
        var g = new Grid { Width = 268, Margin = new Thickness(12), Cursor = Cursors.Arrow };
        var round = new CornerRadius(13);
        g.Children.Add(
            new Border { CornerRadius = round, Background = Look.Panel, Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Direction = 270, Opacity = 0.25 } });
        g.Children.Add(
            new Border { CornerRadius = round, Background = Look.Panel, BorderBrush = Look.Line, BorderThickness = new Thickness(1), Child = scroll });
        System.Windows.Documents.TextElement.SetFontFamily(g, Look.Font);
        TextOptions.SetTextFormattingMode(g, Look.Mode);
        return g;
    }
    Button Row(UIElement content, Action click) {
        var b = Look.Button("Item", content, () => { Open = false; click(); });
        b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        b.Focusable = false; // 字还打在输入框里
        b.VerticalAlignment = VerticalAlignment.Stretch;
        return b;
    }
}
