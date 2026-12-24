// 把 md 写的文稿拆成一块一块，好写成 Word 和 PDF。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

/// 一小段字，样子都一样
class Span {
    public string Text = "", Link = "";
    public bool Bold, Slant, Code;
}

/// 文稿里的一块
class Slab {
    public enum Sort { Head, Text, Item, Quote, Code, Table, Line }
    public Sort Is;
    public int Level;            // 第几级标题；列表缩进了几层
    public string Mark = "";     // 列表前面的数字。空的就是圆点
    public string Raw = "";      // 代码原文
    public List<Span> Words = new List<Span>();
    public List<List<List<Span>>> Rows = new List<List<List<Span>>>(); // 表格：一行行，一格格

    static readonly Regex fence = new Regex(@"^\s*(```|~~~)"), head = new Regex(@"^\s{0,3}(#{1,6})\s+(.+?)\s*#*\s*$"), line = new Regex(@"^\s*([-*_])(\s*\1){2,}\s*$"),
        item = new Regex(@"^(\s*)([-*+•]|\d{1,4}[.)、])\s+(.+)$"), quote = new Regex(@"^\s*>\s?(.*)$"), rule = new Regex(@"^\s*\|?\s*:?-+:?\s*(\|\s*:?-+:?\s*)*\|?\s*$");

    public static List<Slab> Of(string md) {
        var all = new List<Slab>();
        var lines = md.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n');
        Slab open = null; // 还没写完的那一块，下一行接着它
        for (int i = 0; i < lines.Length; i++) {
            string s = lines[i];
            Match m;
            if ((m = fence.Match(s)).Success) {
                var code = new StringBuilder();
                for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith(m.Groups[1].Value); i++) code.Append(code.Length > 0 ? "\n" : "").Append(lines[i]);
                all.Add(new Slab { Is = Sort.Code, Raw = code.ToString() });
                open = null;
            } else if (s.Trim().Length == 0) open = null;
            else if ((m = head.Match(s)).Success) { all.Add(new Slab { Is = Sort.Head, Level = m.Groups[1].Length, Words = Inline(m.Groups[2].Value.Replace("**", "")) }); open = null; }
            else if (line.IsMatch(s)) { all.Add(new Slab { Is = Sort.Line }); open = null; }
            else if (s.Contains("|") && i + 1 < lines.Length && lines[i + 1].Contains("-") && lines[i + 1].Contains("|") && rule.IsMatch(lines[i + 1])) {
                var t = new Slab { Is = Sort.Table };
                t.Rows.Add(Cells(s));
                for (i += 2; i < lines.Length && lines[i].Contains("|") && lines[i].Trim().Length > 0; i++) t.Rows.Add(Cells(lines[i]));
                i--;
                int wide = t.Rows.Max(r => r.Count);
                foreach (var r in t.Rows) while (r.Count < wide) r.Add(new List<Span>());
                all.Add(t);
                open = null;
            } else if ((m = item.Match(s)).Success) {
                string mark = m.Groups[2].Value;
                all.Add(open = new Slab { Is = Sort.Item, Level = Math.Min(5, m.Groups[1].Value.Replace("\t", "    ").Length / 2), Mark = char.IsDigit(mark[0]) ? mark.Substring(0, mark.Length - 1) : "", Words = Inline(m.Groups[3].Value) });
            } else if ((m = quote.Match(s)).Success) {
                if (open != null && open.Is == Sort.Quote) More(open, m.Groups[1].Value); else all.Add(open = new Slab { Is = Sort.Quote, Words = Inline(m.Groups[1].Value) });
            } else if (open != null) More(open, s.Trim());
            else all.Add(open = new Slab { Is = Sort.Text, Words = Inline(s.Trim()) });
        }
        return all;
    }
    /// 接着上一行写的：换一行，还是同一段
    static void More(Slab to, string s) { to.Words.Add(new Span { Text = "\n" }); to.Words.AddRange(Inline(s)); }
    static List<List<Span>> Cells(string row) {
        row = row.Trim();
        if (row.StartsWith("|")) row = row.Substring(1);
        if (row.EndsWith("|") && !row.EndsWith("\\|")) row = row.Substring(0, row.Length - 1);
        return Regex.Split(row, @"(?<!\\)\|").Select(c => Inline(c.Trim())).ToList();
    }

    static readonly Regex bits = new Regex(@"\*\*(?=\S)(?<bold>.+?)(?<=\S)\*\*|`(?<code>[^`]+)`|!\[(?<alt>[^\]]*)\]\([^)]*\)|\[(?<say>[^\]]+)\]\((?<to>https?://[^\s)]+)\)|(?<![\w*\\])\*(?=[^\s*])(?<slant>[^*]+?)(?<=[^\s*])\*(?![\w*])|(?<br><br\s*/?>)", RegexOptions.IgnoreCase),
        slashed = new Regex(@"\\([\\`*_{}\[\]()#+\-.!|>~])");
    public static List<Span> Inline(string s) { var all = new List<Span>(); Inline(s, false, false, all); return all; }
    static void Inline(string s, bool bold, bool slant, List<Span> into) {
        int at = 0;
        Action<string> add = x => { if (x.Length > 0) into.Add(new Span { Text = slashed.Replace(x, "$1"), Bold = bold, Slant = slant }); };
        foreach (Match m in bits.Matches(s)) {
            add(s.Substring(at, m.Index - at));
            at = m.Index + m.Length;
            if (m.Groups["bold"].Success) Inline(m.Groups["bold"].Value, true, slant, into);
            else if (m.Groups["slant"].Success) Inline(m.Groups["slant"].Value, bold, true, into);
            else if (m.Groups["code"].Success) into.Add(new Span { Text = m.Groups["code"].Value, Bold = bold, Slant = slant, Code = true });
            else if (m.Groups["say"].Success) into.Add(new Span { Text = m.Groups["say"].Value, Bold = bold, Slant = slant, Link = m.Groups["to"].Value });
            else if (m.Groups["br"].Success) into.Add(new Span { Text = "\n" });
            else add(m.Groups["alt"].Value); // 图带不过来，留下它的说明
        }
        add(s.Substring(at));
    }
    public static string Plain(IEnumerable<Span> words) { return string.Join("", words.Select(w => w.Text)); }

    // ---- 写成网页，给 Edge 存 PDF 用 ----
    const string Css = "@page{size:A4;margin:20mm 18mm}body{font:11pt/1.7 'Calibri','Microsoft YaHei',sans-serif;color:#1b1e24;margin:0;overflow-wrap:anywhere}h1,h2,h3,h4,h5,h6{line-height:1.35;margin:1.2em 0 .5em;break-after:avoid}"
        + "h1{font-size:20pt}h2{font-size:15.5pt}h3{font-size:13pt}h4,h5,h6{font-size:11.5pt}p{margin:0 0 .7em}ul,ol{margin:0 0 .7em;padding-left:1.6em}li{margin:.2em 0}table{border-collapse:collapse;margin:.4em 0 1em;width:100%}"
        + "th,td{border:1px solid #b9bdc6;padding:4px 8px;text-align:left;vertical-align:top}th{background:#f2f3f5}tr{break-inside:avoid}thead{display:table-header-group}blockquote{margin:0 0 .7em;padding:.1em 0 .1em 1em;border-left:3px solid #c9ccd3;color:#555b66}"
        + "code{font-family:Consolas,'Microsoft YaHei',monospace;font-size:.92em;background:#f2f3f5;padding:0 3px}pre{background:#f2f3f5;padding:8px 11px;white-space:pre-wrap;margin:0 0 .8em}pre code{padding:0}hr{border:0;border-top:1px solid #c9ccd3;margin:1.2em 0}a{color:#1f5fbf}";
    /// 网页里只有字：不带脚本，不去网上拿任何东西
    public static string Html(string md, string title) {
        var o = new StringBuilder("<!doctype html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\"><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>" + Safe(title) + "</title><style>" + Css + "</style></head><body>");
        var lists = new Stack<string>(); // 正开着的几层列表
        foreach (var b in Of(md)) {
            if (b.Is != Sort.Item) while (lists.Count > 0) o.Append("</li></" + lists.Pop() + ">");
            switch (b.Is) {
                case Sort.Head: o.Append("<h" + b.Level + ">" + Html(b.Words) + "</h" + b.Level + ">"); break;
                case Sort.Text: o.Append("<p>" + Html(b.Words) + "</p>"); break;
                case Sort.Quote: o.Append("<blockquote>" + Html(b.Words) + "</blockquote>"); break;
                case Sort.Code: o.Append("<pre><code>" + Safe(b.Raw) + "</code></pre>"); break;
                case Sort.Line: o.Append("<hr>"); break;
                case Sort.Table:
                    o.Append("<table><thead><tr>" + string.Join("", b.Rows[0].Select(c => "<th>" + Html(c) + "</th>")) + "</tr></thead><tbody>");
                    foreach (var r in b.Rows.Skip(1)) o.Append("<tr>" + string.Join("", r.Select(c => "<td>" + Html(c) + "</td>")) + "</tr>");
                    o.Append("</tbody></table>");
                    break;
                case Sort.Item:
                    string kind = b.Mark.Length > 0 ? "ol" : "ul";
                    int deep = Math.Min(b.Level + 1, lists.Count + 1); // 一次最多深一层
                    while (lists.Count > deep) o.Append("</li></" + lists.Pop() + ">");
                    if (lists.Count == deep && lists.Peek() != kind) o.Append("</li></" + lists.Pop() + ">");
                    if (lists.Count == deep) o.Append("</li>");
                    else { lists.Push(kind); o.Append("<" + kind + (kind == "ol" && b.Mark != "1" ? " start=\"" + b.Mark + "\"" : "") + ">"); }
                    o.Append("<li>" + Html(b.Words));
                    break;
            }
        }
        while (lists.Count > 0) o.Append("</li></" + lists.Pop() + ">");
        return o.Append("</body></html>").ToString();
    }
    static string Safe(string s) { return WebUtility.HtmlEncode(s); }
    static string Html(IEnumerable<Span> words) {
        var o = new StringBuilder();
        foreach (var w in words) {
            string s = Safe(w.Text).Replace("\n", "<br>");
            if (w.Code) s = "<code>" + s + "</code>";
            if (w.Link.Length > 0) s = "<a href=\"" + Safe(w.Link) + "\">" + s + "</a>";
            if (w.Slant) s = "<em>" + s + "</em>";
            o.Append(w.Bold ? "<strong>" + s + "</strong>" : s);
        }
        return o.ToString();
    }
}
