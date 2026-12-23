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
    public string Text = "";
    public List<Pic> Pics = new List<Pic>();
    public bool? Think, Search; // 这次要不要深度思考、联网；null 就和上一次一样
}

/// 输入框，空着的时候显示一句提示
class Field : Grid {
    public readonly TextBox Input;
    public readonly TextBlock Ghost;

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
        Children.Add(Ghost);
        Children.Add(Input);
    }
    public string Text { get { return Input.Text.Trim(); } }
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
    /// deep、web：开关开没开，这家接口没有的就是 null
    public static List<string> For(bool box, bool whole, bool marked, bool? deep, bool? web) {
        string hard = "碰上难题？打开“深度思考”，我多琢磨一会儿"; var o = new List<string>();
        if (marked) o.AddRange(new[] { "重点收到！直接按回车，或者说说想问什么", "圈错了？按 Ctrl + Z，我当没看见" });
        else if (whole) o.AddRange(new[] { "都看着呢！按住鼠标圈一圈，告诉我重点在哪", "字特别小？按住鼠标圈一圈，我看得更准", "不圈也行，直接按回车，我就给你解释一下" });
        else if (box) o.AddRange(new[] { "看到啦！直接按回车，我就给你解释一下", "在框里按住鼠标圈一圈，我就知道重点在哪", "框歪了？在框外面重新拖一个就好" });
        else {
            o.AddRange(new[] { "想问什么？直接打字就行，我不会偷看屏幕", "按住鼠标拖个框，框住哪儿我就看哪儿", "懒得框？打开“整个屏幕”，我全都看" });
            if (deep == true) o.Add("“深度思考”开着呢，赶时间就关掉，我答得快些");
            if (web != null) o.Add(web.Value ? "新鲜事也能问，我会上网帮你翻翻" : "想问新鲜事？打开“联网搜索”，我上网翻翻"); o.Add("以前问过的都在“历史”里，翻旧账我最在行");
        }
        if (deep == false) o.Insert(Math.Min(3, o.Count), hard); return o;
    }
}
