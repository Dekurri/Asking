// 历史页。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Media;

/// 历史记录，和答案在同一个小窗里
class PastView : Grid {
    readonly StackPanel list = new StackPanel { Margin = new Thickness(10, 8, 6, 8) };
    readonly ScrollViewer scroll = Look.Scroll();
    readonly TextBlock none, foot = Look.Text("", 12.5, Look.Mute);
    readonly Button back, clear;
    public event Action Back, Close; public event Action<Record> Open, Gone; // Gone：删一条；null 是全部
    public PastView() {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition());
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); });
        cross.FontSize = 19;
        cross.ToolTip = "收起";
        back = Look.Button("Plain", "‹ 返回", () => { if (Back != null) Back(); });
        back.FontSize = 13;
        clear = Look.Sure("全部清空", "真的全部清空？", () => { if (Gone != null) Gone(null); });
        clear.FontSize = 13;
        clear.ToolTip = "历史和 Asking 留的备份都彻底删掉";
        back.Margin = new Thickness(-6, 0, 8, 0);
        Children.Add(Look.At(Look.Head(Look.Row(back, Look.Text("历史", 13, Look.Mute)), Look.Row(clear, cross)), 0, 0));
        scroll.Content = list;
        Children.Add(Look.At(scroll, 1, 0));
        none = Look.Text("", 14, Look.Mute); none.HorizontalAlignment = HorizontalAlignment.Center; Children.Add(Look.At(none, 1, 0));
        foot.Margin = new Thickness(20, 8, 20, 14);
        Children.Add(Look.At(foot, 2, 0));
        Tell("");
        Fill(null, false);
    }
    /// 底下那句。平时说清楚存在哪、删了会怎样；bad：没删成时说为什么
    public void Tell(string bad) {
        foot.Text = bad.Length > 0 ? bad : "加密存在这台电脑上，最多留最近 " + Past.Most + " 次。记录删掉时，助手那次改文件前留的备份也一起彻底删，找不回来。";
        foot.Foreground = bad.Length > 0 ? Look.Bad : Look.Mute;
    }
    /// all：null 表示还在读
    public void Fill(IList<Record> all, bool canBack) {
        list.Children.Clear();
        back.Visibility = canBack ? Visibility.Visible : Visibility.Collapsed;
        clear.Visibility = all != null && all.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        none.Text = all == null ? "正在读…" : all.Count == 0 ? "还没有记录" : ""; if (all == null) return;
        foreach (var x in all) {
            var r = x;
            Button item = null;
            var del = Look.Sure("×", "删掉？", () => {
                list.Children.Remove(item);
                if (list.Children.Count == 0) { none.Text = "还没有记录"; clear.Visibility = Visibility.Collapsed; }
                if (Gone != null) Gone(r);
            });
            del.FontSize = 14;
            del.ToolTip = "删掉这一条";
            DockPanel.SetDock(del, Dock.Right);
            var row = new DockPanel(); row.Children.Add(del); var pic = r.Faces.Select(Look.Open).FirstOrDefault(p => p != null);
            var hold = new Grid { Width = 72, Margin = new Thickness(0, 0, 12, 0) };
            if (pic != null)
                hold.Children.Add(
                    new Border {
                        Height = 44, CornerRadius = new CornerRadius(7),
                        Background = new ImageBrush(pic) { Stretch = Stretch.UniformToFill }, BorderBrush = Look.Line,
                        BorderThickness = new Thickness(1)
                    });
            else
                hold.Children.Add(
                    new Border {
                        Height = 44, CornerRadius = new CornerRadius(7), Background = Look.Soft,
                        Child = new TextBlock {
                            Text = r.Seen ? "整屏" : r.Turns.Any(s => s.Docs.Count > 0) ? "文件" : "文字", FontSize = 12, Foreground = Look.Mute,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                        }
                    });
            row.Children.Add(hold);
            var q = Look.Text(Regex.Replace(r.Turns[0].Question, @"\s+", " "), 14, Look.Ink);
            q.TextWrapping = TextWrapping.NoWrap;
            q.TextTrimming = TextTrimming.CharacterEllipsis;
            var when = Look.Text((r.Busy ? r.State : Past.Day(r.Local, DateTime.Now)) + (r.Turns.Count > 1 ? "　问了 " + r.Turns.Count + " 次" : ""), 12, Look.Mute);
            when.Margin = new Thickness(0, 4, 0, 0);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(q);
            words.Children.Add(when);
            row.Children.Add(words);
            item = new Button { Style = Look.Get("Item"), Content = row };
            item.Click += (o, e) => { if (e.OriginalSource == item && Open != null) Open(r); };
            list.Children.Add(item);
        }
        scroll.ScrollToTop();
    }
    public int Count { get { return list.Children.Count; } }
}
