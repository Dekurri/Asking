// 读 PPT（pptx）里的字：一页页的标题、正文、表格、流程图里的字和备注。只读，不会做也不会改。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// 只按名字认，不管前面的网址：另存成“严格”格式的，网址不一样，名字是一样的
static class Pptx {
    /// 一页里看不到的东西各有几个
    class Unseen { public int Pictures, Charts, Media, Formulas; }

    public static string Read(string path) {
        string name = Path.GetFileName(path);
        var p = Pack.Open(path);
        string main = p.Main(name);
        var deck = p.Xml(main).Root;
        if (deck.Name.LocalName != "presentation") throw new UserError("“" + name + "”这种 PPT 文件认不出来。先在 PowerPoint 里另存成普通的 pptx。");
        var parts = p.To(main, "slide").ToDictionary(x => x.Key, x => x.Value);
        var o = new StringBuilder();
        int n = 0;
        foreach (var id in Down(deck, "sldIdLst", "sldId")) { // 按放映的先后，不按文件里的编号
            n++;
            string part;
            var page = parts.TryGetValue(Link(id, "id"), out part) ? p.Xml(part) : null;
            o.Append("—— 第 " + n + " 页" + (page != null && ((string)page.Root.Attribute("show") ?? "1").Trim() == "0" ? "，放映时隐藏" : "") + " ——\n");
            if (page == null) o.Append("（这一页坏了，读不出来）\n"); else Page(p, part, page.Root, o);
            o.Append("\n");
        }
        if (n == 0) throw new UserError("“" + name + "”里面一页都没有。");
        return o.ToString().Trim();
    }
    static void Page(Pack p, string part, XElement page, StringBuilder o) {
        var shapes = Down(page, "cSld", "spTree").SelectMany(Flat).ToList();
        var none = new Unseen();
        // 标题排最前，别的照原来的先后
        foreach (var s in shapes.OrderBy(s => Title(s) ? 0 : 1)) {
            string kind = s.Name.LocalName;
            if (kind == "pic") { if (s.Descendants().Any(x => x.Name.LocalName == "videoFile" || x.Name.LocalName == "audioFile")) none.Media++; else none.Pictures++; continue; }
            if (kind == "graphicFrame") { Frame(p, part, s, o, none); continue; }
            string holds = Holder(s);
            if (kind != "sp" || holds == "sldNum" || holds == "dt" || holds == "ftr" || holds == "hdr") continue; // 页码、日期、页眉页脚，每页都一样
            string say = Words(Kids(s, "txBody"), none);
            if (say.Length > 0) o.Append((Title(s) ? "标题：" + say.Replace("\n", " ") : say) + "\n");
        }
        var dark = new[] { Count(none.Pictures, "张图"), Count(none.Charts, "个图表"), Count(none.Media, "段视频或声音"), Count(none.Formulas, "个公式") }.Where(x => x.Length > 0).ToList();
        if (dark.Count > 0) o.Append("（这一页还有 " + string.Join("、", dark) + "，看不到）\n");
        foreach (var x in p.To(part, "notesSlide").Take(1)) {
            var notes = p.Xml(x.Value);
            if (notes == null) continue;
            string say = string.Join("\n", Down(notes.Root, "cSld", "spTree").SelectMany(Flat).Where(s => Holder(s) == "body").Select(s => Words(Kids(s, "txBody"), new Unseen())).Where(s => s.Length > 0));
            if (say.Length > 0) o.Append("备注：" + say + "\n");
        }
    }
    static string Count(int n, string of) { return n > 0 ? n + " " + of : ""; }

    // ---- 找东西 ----
    static IEnumerable<XElement> Kids(XElement x, string name) { return x.Elements().Where(e => e.Name.LocalName == name); }
    /// 一层层往里找
    static IEnumerable<XElement> Down(XElement x, params string[] names) { return names.Aggregate((IEnumerable<XElement>)new[] { x }, (all, n) => all.SelectMany(e => Kids(e, n)).ToList()); }
    /// 里面全部的这一种。给老软件准备的那一份（Fallback）是重复的，不要
    static IEnumerable<XElement> All(XElement x, string name) { return x.Descendants().Where(e => e.Name.LocalName == name && !e.Ancestors().Any(a => a.Name.LocalName == "Fallback")); }
    /// 编号是带前缀的那种，好和它自己的 id 分开
    static string Link(XElement x, string name) { return x.Attributes().Where(a => a.Name.LocalName == name && a.Name.NamespaceName.EndsWith("/relationships")).Select(a => a.Value).FirstOrDefault() ?? ""; }
    /// 组合在一起的拆开
    static IEnumerable<XElement> Flat(XElement box) {
        foreach (var x in box.Elements())
            switch (x.Name.LocalName) {
                case "sp": case "pic": case "graphicFrame": yield return x; break;
                case "grpSp": case "Choice": foreach (var y in Flat(x)) yield return y; break;
                case "AlternateContent": foreach (var y in Kids(x, "Choice").Take(1).SelectMany(Flat)) yield return y; break;
            }
    }
    /// 是版式里的哪一格：title、body 这类。不是就是空的
    static string Holder(XElement s) {
        var ph = s.Elements().SelectMany(x => Kids(x, "nvPr")).SelectMany(x => Kids(x, "ph")).FirstOrDefault();
        return ph == null ? "" : (string)ph.Attribute("type") ?? "body";
    }
    static bool Title(XElement s) { string h = Holder(s); return h == "title" || h == "ctrTitle"; }

    // ---- 字 ----
    /// 一段一行，缩进的前面空两格
    static string Words(IEnumerable<XElement> bodies, Unseen none) {
        var lines = new List<string>();
        foreach (var p in bodies.SelectMany(b => Kids(b, "p"))) {
            string s = Line(p, none).Trim();
            int level;
            int.TryParse(Kids(p, "pPr").Select(x => (string)x.Attribute("lvl")).FirstOrDefault() ?? "", out level);
            if (s.Length > 0) lines.Add(level > 0 ? new string(' ', Math.Min(8, level) * 2) + "- " + s : s);
        }
        return string.Join("\n", lines);
    }
    static string Line(XElement p, Unseen none) {
        var o = new StringBuilder();
        foreach (var x in p.Elements())
            switch (x.Name.LocalName) {
                case "r": case "fld": foreach (var t in Kids(x, "t")) o.Append(t.Value); break;
                case "br": o.Append("\n"); break;
                case "AlternateContent": case "m": o.Append("〔公式〕"); none.Formulas++; break;
            }
        return o.ToString();
    }
    /// 表格、流程图、图表
    static void Frame(Pack p, string part, XElement s, StringBuilder o, Unseen none) {
        var table = All(s, "tbl").FirstOrDefault();
        var drawn = All(s, "relIds").FirstOrDefault();
        if (table != null) { Table(table, o, none); return; }
        if (drawn != null) {
            string id = Link(drawn, "dm"), data = p.To(part, "diagramData").Where(x => x.Key == id).Select(x => x.Value).FirstOrDefault();
            var x2 = data == null ? null : p.Xml(data);
            var says = x2 == null ? new List<string>() : All(x2.Root, "pt").SelectMany(t => Kids(t, "t")).Select(t => Words(new[] { t }, none).Replace("\n", " ")).Where(t => t.Length > 0).ToList();
            if (says.Count > 0) o.Append("（流程图里的字）" + string.Join("；", says) + "\n"); else none.Charts++;
            return;
        }
        none.Charts++; // 图表、嵌进来的表格文件
    }
    static void Table(XElement t, StringBuilder o, Unseen none) {
        o.Append("\n");
        bool first = true;
        foreach (var r in Kids(t, "tr")) {
            // 合并掉的那几格是空的，字在第一格里
            var cells = Kids(r, "tc").Select(c => Regex.Replace(Words(Kids(c, "txBody"), none), @"\s*\n\s*", " ").Replace("|", "\\|")).ToList();
            o.Append("| " + string.Join(" | ", cells) + " |\n");
            if (first) o.Append("|" + string.Join("|", cells.Select(c => "---")) + "|\n");
            first = false;
        }
        o.Append("\n");
    }
}
