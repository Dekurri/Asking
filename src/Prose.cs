// 把答案里的简单记号排成能看的样子。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

/// 简单的排版：加粗、标题、列表、代码、链接。接口偶尔还是会用这些记号
static class Prose {
    static readonly Regex Bits = new Regex(@"\*\*(?=\S)(.+?)(?<=\S)\*\*|`([^`\n]+)`|\[([^\]\n]+)\]\((https?://[^\s)]+)\)");
    public static void Fill(FlowDocument d, string text, double size, Action<string> open) {
        d.Blocks.Clear(); bool code = false; Paragraph box = null, last = null;
        foreach (string raw in text.Replace("\r", "").Trim().Split('\n')) {
            string s = raw.TrimEnd();
            if (Regex.IsMatch(s, @"^\s*```")) { code = !code; box = last = null; continue; }
            if (code) {
                if (box == null)
                    d.Blocks.Add(
                        box = new Paragraph {
                            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), FontSize = size - 1, Background = Look.Soft,
                            Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 2, 0, 9)
                        });
                else box.Inlines.Add(new LineBreak());
                box.Inlines.Add(new Run(s)); continue;
            }
            if (s.Trim().Length == 0) { last = null; continue; }
            if (Regex.IsMatch(s, @"^\s*([-*_])(\s*\1){2,}\s*$")) continue; // 分隔线
            var p = new Paragraph { Margin = new Thickness(0, 0, 0, 8), LineHeight = size * 1.62 };
            var m = Regex.Match(s, @"^\s*#{1,6}\s+(.+?)\s*#*$");
            var li = Regex.Match(s, @"^(\s*)([-*•]|\d+[.、)])\s+(.+)$");
            if (m.Success) { p.FontWeight = FontWeights.Bold; Inline(p, m.Groups[1].Value.Replace("**", ""), size, open); }
            else if (li.Success) {
                bool dot = "-*•".Contains(li.Groups[2].Value); double left = size * 1.5 + Math.Min(3, li.Groups[1].Length / 2) * size;
                p.Margin = new Thickness(left, 0, 0, 5);
                p.TextIndent = -size * 1.3;
                p.Inlines.Add(new Run(dot ? "•　" : li.Groups[2].Value + " "));
                Inline(p, li.Groups[3].Value, size, open);
            } else if (last != null) { last.Inlines.Add(new LineBreak()); Inline(last, s, size, open); continue; }
            else { Inline(p, s, size, open); last = p; }
            if (m.Success || li.Success) last = null;
            d.Blocks.Add(p);
        }
    }
    static void Inline(Paragraph p, string s, double size, Action<string> open) {
        int at = 0;
        foreach (Match m in Bits.Matches(s)) {
            if (m.Index > at) p.Inlines.Add(new Run(s.Substring(at, m.Index - at)));
            if (m.Groups[1].Success) p.Inlines.Add(new Run(m.Groups[1].Value.Replace("`", "")) { FontWeight = FontWeights.Bold });
            else if (m.Groups[2].Success)
                p.Inlines.Add(
                    new Run(m.Groups[2].Value) { FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), Background = Look.Soft });
            else { string url = m.Groups[4].Value; p.Inlines.Add(LinkTo(m.Groups[3].Value, url, open)); }
            at = m.Index + m.Length;
        }
        if (at < s.Length) p.Inlines.Add(new Run(s.Substring(at)));
    }
    public static Hyperlink LinkTo(string text, string url, Action<string> open) {
        var h = new Hyperlink(new Run(text)) { Foreground = Look.Link, TextDecorations = null, ToolTip = url, Cursor = Cursors.Hand };
        h.Click += delegate { open(url); };
        return h;
    }
    // 指向电脑里文件的链接：地址又长又点不开，只留名字。网页的地址有用，留着
    static readonly Regex Local = new Regex(@"\[([^\]\n]+)\]\(<?(?:file:|[A-Za-z]:[\\/])(?:[^()\n]|\([^()\n]*\))*\)", RegexOptions.IgnoreCase);
    public static string Plain(string s) {
        s = Local.Replace(s, "$1");
        return Regex.Replace(Regex.Replace(s, @"\*\*(?=\S)(.+?)(?<=\S)\*\*", "$1"), @"(?m)^\s*#{1,6}\s+", "").Trim();
    }
}
