// Word 文件：读出里面的字，从头写一份，在原来的上面只改几处。不用装 Word。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

static class Docx {
    static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main", MC = "http://schemas.openxmlformats.org/markup-compatibility/2006", M = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    const string Kind = "application/vnd.openxmlformats-officedocument.wordprocessingml.";

    // ---- 一段里的字 ----
    /// 一段里的一小截：字、换行，或者动不了的东西（图、公式、脚注）
    class Atom { public XElement At; public string Text = ""; public char Fixed; } // Fixed：动不了的，用一个平时用不到的字代替它
    const char First = '\uE000';
    static readonly Regex held = new Regex(@"〔(图|公式|注)(\d+)[^〕]*〕");
    static List<Atom> Atoms(XElement p) { var all = new List<Atom>(); Gather(p, all); return all; }
    static void Gather(XElement x, List<Atom> all) {
        foreach (var c in x.Elements()) {
            string n = c.Name.LocalName;
            bool w = c.Name.Namespace == W;
            if (w && (n == "pPr" || n == "rPr" || n == "del" || n == "moveFrom" || n == "p") || c.Name == MC + "Fallback") continue; // 删掉的、别处的段落不算
            if (w && n == "t") all.Add(new Atom { At = c, Text = c.Value });
            else if (w && n == "tab") all.Add(new Atom { At = c, Text = "\t" });
            else if (w && (n == "br" || n == "cr")) { if ((string)c.Attribute(W + "type") == null || (string)c.Attribute(W + "type") == "textWrapping") all.Add(new Atom { At = c, Text = "\n" }); }
            else if (w && n == "noBreakHyphen") all.Add(new Atom { At = c, Text = "-" });
            else if (w && (n == "drawing" || n == "pict" || n == "object" || n == "footnoteReference" || n == "endnoteReference") || c.Name == M + "oMath") {
                char k = (char)(First + all.Count(a => a.Fixed != 0));
                all.Add(new Atom { At = c, Text = k.ToString(), Fixed = k });
            } else Gather(c, all);
        }
    }
    /// 写给人看：动不了的东西写成〔图1〕
    static string Show(List<Atom> atoms, bool lines) {
        var o = new StringBuilder();
        foreach (var a in atoms) {
            if (a.Fixed == 0) { o.Append(a.Text); continue; }
            string n = a.At.Name.LocalName, says = n == "oMath" ? string.Join("", a.At.Descendants(M + "t").Select(t => t.Value)).Replace('〕', ')') : "";
            o.Append("〔" + (n == "oMath" ? "公式" : n.EndsWith("Reference") ? "注" : "图") + (a.Fixed - First + 1) + (says.Length > 0 ? "：" + says : "") + "〕");
        }
        return lines ? o.ToString().Replace("\n", "↵") : o.ToString();
    }

    // ---- 读 ----
    /// 每种样式是第几级标题，0 就不是
    static Dictionary<string, int> Heads(Pack p, string main) {
        var all = new Dictionary<string, int>();
        var at = p.To(main, "styles");
        var x = at.Count == 0 ? null : p.Xml(at[0].Value);
        if (x == null) return all;
        foreach (var s in x.Root.Elements(W + "style")) {
            string id = (string)s.Attribute(W + "styleId") ?? "", name = s.Element(W + "name") == null ? "" : (string)s.Element(W + "name").Attribute(W + "val") ?? "";
            var m = Regex.Match(name, @"(?i)^(heading|标题)\s*(\d)$");
            all[id] = m.Success ? int.Parse(m.Groups[2].Value) : Regex.IsMatch(name, "(?i)^(title|标题)$") ? 1 : 0;
        }
        return all;
    }
    static XElement Body(XDocument x, string name) {
        var b = x.Root.Name == W + "document" ? x.Root.Element(W + "body") : null;
        if (b == null) throw new UserError("“" + name + "”这种 Word 文件认不出来。先在 Word 里另存成普通的 docx。");
        return b;
    }
    /// 所有段落，按先后。编号就是它在这里面排第几，从 1 开始
    static List<XElement> Paras(XElement body) { return body.Descendants(W + "p").Where(p => !p.Ancestors(MC + "Fallback").Any()).ToList(); }
    /// marks：每段前面写上编号，好说清要改哪段
    public static string Read(string path, bool marks) {
        var p = Pack.Open(path);
        string main = p.Main(Path.GetFileName(path));
        var body = Body(p.Xml(main), Path.GetFileName(path));
        var heads = Heads(p, main);
        var ids = new Dictionary<XElement, int>();
        foreach (var x in Paras(body)) ids[x] = ids.Count + 1;
        var o = new StringBuilder();
        Walk(body, o, ids, heads, marks);
        return Regex.Replace(o.ToString(), @"\n{3,}", "\n\n").Trim('\n');
    }
    static void Walk(XElement box, StringBuilder o, Dictionary<XElement, int> ids, Dictionary<string, int> heads, bool marks) {
        foreach (var c in box.Elements()) {
            if (c.Name == W + "p") One(c, o, ids, heads, marks);
            else if (c.Name == W + "tbl") Table(c, o, ids, marks);
            else if (c.Name == W + "sdt") { if (c.Element(W + "sdtContent") != null) Walk(c.Element(W + "sdtContent"), o, ids, heads, marks); }
            else if (c.Name == W + "ins" || c.Name == W + "customXml" || c.Name == W + "smartTag") Walk(c, o, ids, heads, marks);
        }
    }
    static void One(XElement p, StringBuilder o, Dictionary<XElement, int> ids, Dictionary<string, int> heads, bool marks) {
        var pr = p.Element(W + "pPr");
        string style = pr == null || pr.Element(W + "pStyle") == null ? "" : (string)pr.Element(W + "pStyle").Attribute(W + "val") ?? "", text = Show(Atoms(p), marks);
        int head;
        heads.TryGetValue(style, out head);
        bool item = head == 0 && pr != null && pr.Element(W + "numPr") != null;
        if (marks) o.Append("[" + ids[p] + (head > 0 ? " 标题" + head : item ? " 列表" : text.Trim().Length == 0 ? " 空行" : "") + "] " + text + "\n");
        else o.Append((text.Trim().Length == 0 ? "" : head > 0 ? new string('#', Math.Min(6, head)) + " " : item ? "- " : "") + text + "\n" + (item ? "" : "\n"));
        foreach (var x in p.Descendants(W + "txbxContent").Where(t => !t.Ancestors(MC + "Fallback").Any() && t.Ancestors(W + "p").First() == p)) { // 文本框里的字
            o.Append("（文本框）\n");
            Walk(x, o, ids, heads, marks);
        }
    }
    static void Table(XElement t, StringBuilder o, Dictionary<XElement, int> ids, bool marks) {
        o.Append(marks ? "（表格，一行一行的）\n" : "\n");
        bool first = true;
        foreach (var r in t.Elements(W + "tr")) {
            var cells = Cells(r).Select(c => string.Join(marks ? " ¶ " : " ", c.Descendants(W + "p").Where(ids.ContainsKey).Select(p => (marks ? "[" + ids[p] + "] " : "") + Show(Atoms(p), marks).Replace("\n", " ").Replace("|", marks ? "|" : "\\|")))).ToList();
            o.Append("| " + string.Join(" | ", cells) + " |\n");
            if (first && !marks) o.Append("|" + string.Join("|", cells.Select(c => "---")) + "|\n");
            first = false;
        }
        o.Append("\n");
    }
    static IEnumerable<XElement> Cells(XElement row) { return row.Elements().SelectMany(c => c.Name == W + "tc" ? new[] { c } : c.Name == W + "sdt" ? c.Descendants(W + "tc") : new XElement[0]); }

    // ---- 在原来的上面改 ----
    static readonly Regex one = new Regex(@"^\s*(?:\[(?<row>行)?(?<id>\d+)(?:\s*(?:标题\d|列表|空行))?\]|(?<row>行)?\s*(?<id>\d+))(?<how>\+\d*|-)?(?:\t|[ 　]+|[:：]\s*|$)(?<say>.*)$"); // 编号外面多抄了方括号也认
    /// 照着写好的改动来，一行一处。有一行看不懂就整个不改。返回改了几处
    public static int Change(string path, string orders, string to) {
        var pack = Pack.Open(path);
        string main = pack.Main(Path.GetFileName(path));
        var doc = pack.Xml(main);
        var all = Paras(Body(doc, Path.GetFileName(path)));
        var after = new Dictionary<XElement, XElement>(); // 在同一处加好几段时，后加的排在后面
        int n = 0;
        foreach (string raw in orders.Replace("\r", "").TrimStart('\uFEFF').Split('\n')) {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("```")) continue;
            var m = one.Match(raw);
            int id = 0, like = 0;
            string how = m.Groups["how"].Value, say = m.Groups["say"].Value;
            if (!m.Success || !int.TryParse(m.Groups["id"].Value, out id) || id < 1 || id > all.Count || how.Length > 1 && (!int.TryParse(how.Substring(1), out like) || like < 1 || like > all.Count))
                throw new UserError("助手写的改动看不懂：“" + Want.Short(raw, 40) + "”，原文件没有动");
            var p = all[id - 1];
            if (m.Groups["row"].Success) {
                var row = p.Ancestors(W + "tr").FirstOrDefault();
                if (row == null || how.Length == 0) throw new UserError("助手要改表格的一行，可是那里不是表格，原文件没有动");
                if (how == "-") { if (row.Parent == null) continue; var table = row.Parent; row.Remove(); if (!table.Elements(W + "tr").Any()) table.ReplaceWith(new XElement(W + "p")); }
                else { if (row.Parent == null) throw new UserError("助手要加在一行已经删掉的后面，原文件没有动"); Put(after, row, Row(row, say.Split('\t'))); }
                n++;
            } else if (how == "-") { if (p.Parent != null) { Gone(p); n++; } }
            else if (how.Length > 0) { if (p.Parent == null) throw new UserError("助手要加在一段已经删掉的后面，原文件没有动"); Put(after, p, Like(all[(like > 0 ? like : id) - 1], say)); n++; }
            else if (p.Parent != null && Rewrite(p, say)) n++;
        }
        if (n == 0) return 0;
        pack.Put(main, doc);
        pack.Save(to);
        return n;
    }
    static void Put(Dictionary<XElement, XElement> after, XElement at, XElement x) {
        XElement last;
        (after.TryGetValue(at, out last) && last.Parent != null ? last : at).AddAfterSelf(x);
        after[at] = x;
    }
    /// 删掉一段。格子里最后一段、管着分节的那段不能没有，只清空
    static void Gone(XElement p) {
        bool only = p.Parent.Name == W + "tc" && p.Parent.Elements(W + "p").Count() == 1, ends = p.Element(W + "pPr") != null && p.Element(W + "pPr").Element(W + "sectPr") != null;
        if (only || ends) p.Elements().Where(x => x.Name != W + "pPr").Remove(); else p.Remove();
    }
    static XElement Copy(XElement x) { return x == null ? null : new XElement(x); }
    /// 照着一段的样子写新的一段
    static XElement Like(XElement p, string say) {
        var pr = Copy(p.Element(W + "pPr"));
        if (pr != null) pr.Elements().Where(x => x.Name == W + "sectPr" || x.Name == W + "pPrChange").Remove();
        return new XElement(W + "p", pr, Run(Look(p), Plain(say)));
    }
    /// 这段字平时长什么样：看字最多的那一截
    static XElement Look(XElement p) {
        var run = Atoms(p).Where(a => a.Fixed == 0 && a.At.Name == W + "t").OrderByDescending(a => a.Text.Length).Select(a => a.At.Parent).FirstOrDefault(x => x.Name == W + "r");
        var pr = Copy(run != null ? run.Element(W + "rPr") : p.Element(W + "pPr") == null ? null : p.Element(W + "pPr").Element(W + "rPr"));
        if (pr != null) pr.Elements().Where(x => x.Name == W + "ins" || x.Name == W + "del" || x.Name == W + "rPrChange" || x.Name == W + "moveFrom" || x.Name == W + "moveTo").Remove();
        return pr;
    }
    static XElement Row(XElement row, string[] say) {
        var r = new XElement(row);
        foreach (var x in r.DescendantsAndSelf()) x.Attributes().Where(a => a.Name.LocalName == "paraId" || a.Name.LocalName == "textId").Remove(); // 每段一个的编号，不能重
        r.Elements(W + "trPr").Elements(W + "tblHeader").Remove(); // 照着表头加的，也只是普通的一行
        int i = 0;
        foreach (var c in Cells(r).ToList()) {
            var ps = c.Elements(W + "p").ToList();
            if (ps.Count == 0) { i++; continue; }
            c.Elements().Where(x => x.Name != W + "tcPr" && x != ps[0]).Remove();
            var p = Like(ps[0], i < say.Length ? say[i] : "");
            ps[0].ReplaceWith(p);
            i++;
        }
        return r;
    }
    static string Plain(string s) { return held.Replace(s.Replace("↵", "\n"), ""); }
    static XElement Run(XElement pr, string s) { return new XElement(W + "r", pr, Bits(s)); }
    /// 字、换行、制表各是各的写法
    static List<XElement> Bits(string s) {
        var all = new List<XElement>();
        foreach (Match m in Regex.Matches(Pack.Clean(s), @"\n|\t|[^\n\t]+"))
            all.Add(m.Value == "\n" ? new XElement(W + "br") : m.Value == "\t" ? new XElement(W + "tab") : new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), m.Value));
        return all;
    }

    /// 换成新的字，没变的字保持原来的样子（加粗、颜色、字号），图和公式留在原处。真的变了才返回 true
    static bool Rewrite(XElement p, string say) {
        var atoms = Atoms(p);
        string old = string.Join("", atoms.Select(a => a.Text)), now = Pack.Clean(say.Replace("↵", "\n"));
        now = held.Replace(now, m => { int k = int.Parse(m.Groups[2].Value) - 1; return k >= 0 && k < 1000 && atoms.Any(a => a.Fixed == First + k) ? ((char)(First + k)).ToString() : ""; });
        if (old.TrimEnd() == now.TrimEnd()) return false;
        int a0 = 0, b0 = 0; // 前后一样的先放一边
        while (a0 < old.Length && a0 < now.Length && old[a0] == now[a0]) a0++;
        while (b0 < old.Length - a0 && b0 < now.Length - a0 && old[old.Length - 1 - b0] == now[now.Length - 1 - b0]) b0++;
        var keep = Align(old.Substring(a0, old.Length - a0 - b0), now.Substring(a0, now.Length - a0 - b0));

        // 每个字是哪一截的第几个
        var where = new List<KeyValuePair<int, int>>();
        for (int i = 0; i < atoms.Count; i++) for (int k = 0; k < atoms[i].Text.Length; k++) where.Add(new KeyValuePair<int, int>(i, k));
        var cut = new HashSet<int>();                                   // 要去掉的字
        var add = new Dictionary<int, SortedDictionary<int, string>>(); // 哪一截的哪个位置，要加什么
        string lone = "";                                               // 没有一截字能放的
        int o = a0, n = a0, end = old.Length - b0, last = now.Length - b0;
        while (o < end || n < last) {
            int from = o, to = n;
            while (o < end && keep[o - a0] < 0) cut.Add(o++);
            int until = o < end ? keep[o - a0] + a0 : last;
            string more = Regex.Replace(now.Substring(to, until - to), "[\uE000-\uE3FF]", ""); // 图和公式不会多出来
            if (more.Length > 0) {
                int at = Enumerable.Range(from, o - from).Where(i => Soft(atoms[where[i].Key])).GroupBy(i => where[i].Key).OrderByDescending(g => g.Count()).Select(g => g.First()).DefaultIfEmpty(-1).First(), extra = 0;
                if (at < 0 && from > 0 && Soft(atoms[where[from - 1].Key])) { at = from - 1; extra = 1; }
                if (at < 0 && o < old.Length && Soft(atoms[where[o].Key])) at = o;
                if (at < 0) lone += more;
                else {
                    SortedDictionary<int, string> spots;
                    if (!add.TryGetValue(where[at].Key, out spots)) add[where[at].Key] = spots = new SortedDictionary<int, string>();
                    string was;
                    spots.TryGetValue(where[at].Value + extra, out was);
                    spots[where[at].Value + extra] = was + more;
                }
            }
            n = until;
            if (o < end) { o++; n++; } // 对上的这个字留着
        }
        var look = lone.Length > 0 ? Look(p) : null;
        int c = 0;
        for (int i = 0; i < atoms.Count; i++) {
            var x = atoms[i];
            var s = new StringBuilder();
            SortedDictionary<int, string> spots;
            add.TryGetValue(i, out spots);
            bool same = spots == null;
            string more;
            for (int k = 0; k <= x.Text.Length; k++) {
                if (spots != null && spots.TryGetValue(k, out more)) s.Append(more);
                if (k < x.Text.Length) { if (cut.Contains(c)) same = false; else s.Append(x.Text[k]); c++; }
            }
            if (same || x.Fixed != 0) continue;
            if (Soft(x)) x.At.ReplaceWith(Bits(s.ToString())); else x.At.Remove(); // 去掉的换行、制表
        }
        if (lone.Length > 0) p.Add(Run(look, lone));
        return true;
    }
    static bool Soft(Atom a) { return a.Fixed == 0 && a.At.Name == W + "t"; }
    /// 旧的每个字，对着新的第几个字；没有对上的是 -1。改得太多就不一个个对，只对图和公式
    static int[] Align(string old, string now) {
        var to = Enumerable.Repeat(-1, old.Length).ToArray();
        if (old.Length == 0 || now.Length == 0) return to;
        if ((long)old.Length * now.Length <= 4000000) {
            var len = new int[old.Length + 1, now.Length + 1];
            for (int i = old.Length - 1; i >= 0; i--) for (int j = now.Length - 1; j >= 0; j--) len[i, j] = old[i] == now[j] ? len[i + 1, j + 1] + 1 : Math.Max(len[i + 1, j], len[i, j + 1]);
            if (len[0, 0] * 2 >= Math.Min(old.Length, now.Length)) {
                for (int i = 0, j = 0; i < old.Length && j < now.Length;) if (old[i] == now[j]) to[i++] = j++; else if (len[i + 1, j] >= len[i, j + 1]) i++; else j++;
                return to;
            }
        }
        for (int i = 0, j = 0; i < old.Length; i++) {
            if (old[i] < First || old[i] > '\uE3FF') continue;
            int k = now.IndexOf(old[i], j);
            if (k >= 0) { to[i] = k; j = k + 1; }
        }
        return to;
    }

    // ---- 从头写一份 ----
    static XElement E(string name, params object[] inside) { return new XElement(W + name, inside); }
    static XElement V(string name, object val) { return new XElement(W + name, new XAttribute(W + "val", val)); }
    static XAttribute A(string name, object val) { return new XAttribute(W + name, val); }
    public static void Create(string md, string to) {
        const string main = "word/document.xml";
        var p = Pack.New(main, Kind + "document.main+xml");
        var body = E("body");
        var links = new XElement(Pack.Links + "Relationships");
        var lists = new List<int>(); // 每一串有数字的列表，从几开始
        var slabs = Slab.Of(md);
        bool inside = false; // 正在一串列表里
        foreach (var b in slabs) {
            if (b.Is != Slab.Sort.Item) inside = false;
            switch (b.Is) {
                case Slab.Sort.Head: body.Add(E("p", E("pPr", V("pStyle", "Heading" + b.Level)), Runs(b.Words, links))); break;
                case Slab.Sort.Text: body.Add(E("p", Runs(b.Words, links))); break;
                case Slab.Sort.Quote: body.Add(E("p", E("pPr", V("pStyle", "Quote")), Runs(b.Words, links))); break;
                case Slab.Sort.Code: body.Add(E("p", E("pPr", V("pStyle", "CodeBlock")), Run(null, b.Raw))); break;
                case Slab.Sort.Line: body.Add(E("p", E("pPr", E("pBdr", E("bottom", A("val", "single"), A("sz", 6), A("space", 1), A("color", "C9CCD3")))))); break;
                case Slab.Sort.Item:
                    int num = 1; // 圆点的都用第 1 号
                    if (b.Mark.Length > 0) { if (!inside) lists.Add(int.Parse(b.Mark)); num = lists.Count + 1; }
                    inside = b.Mark.Length > 0 || inside;
                    body.Add(E("p", E("pPr", V("pStyle", "ListParagraph"), E("numPr", V("ilvl", b.Level), V("numId", num))), Runs(b.Words, links)));
                    break;
                case Slab.Sort.Table: body.Add(Table(b, links)); break;
            }
            if (b.Is == Slab.Sort.Table) body.Add(E("p", E("pPr", E("spacing", A("before", 0), A("after", 0), A("line", 200), A("lineRule", "exact"))))); // 两张表挨着会连成一张
        }
        if (!body.HasElements) body.Add(E("p"));
        body.Add(E("sectPr", E("pgSz", A("w", 11906), A("h", 16838)), E("pgMar", A("top", 1440), A("right", 1304), A("bottom", 1440), A("left", 1304), A("header", 851), A("footer", 992), A("gutter", 0))));
        p.Put(main, new XElement(W + "document", new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", Pack.R), body));
        p.Put("word/_rels/document.xml.rels", links);
        p.Join(main, "styles", "word/styles.xml", Styles(), Kind + "styles+xml");
        p.Join(main, "numbering", "word/numbering.xml", Numbers(lists), Kind + "numbering+xml");
        p.Save(to);
    }
    static List<XElement> Runs(IEnumerable<Span> words, XElement links) {
        var all = new List<XElement>();
        foreach (var w in words.Where(w => w.Text.Length > 0)) {
            var pr = E("rPr", w.Link.Length > 0 ? V("rStyle", "Hyperlink") : null, w.Code ? E("rFonts", A("ascii", "Consolas"), A("hAnsi", "Consolas")) : null, w.Bold ? E("b") : null, w.Slant ? E("i") : null, w.Code ? E("shd", A("val", "clear"), A("color", "auto"), A("fill", "F2F3F5")) : null);
            var run = Run(pr.HasElements ? pr : null, w.Text);
            if (w.Link.Length == 0) { all.Add(run); continue; }
            string id = "link" + (links.Elements().Count() + 1);
            links.Add(new XElement(Pack.Links + "Relationship", new XAttribute("Id", id), new XAttribute("Type", Pack.Rel + "hyperlink"), new XAttribute("Target", Pack.Clean(w.Link)), new XAttribute("TargetMode", "External")));
            all.Add(E("hyperlink", new XAttribute(Pack.R + "id", id), run));
        }
        return all;
    }
    /// 字的宽度，汉字算两个
    public static int Wide(string s) { return s.Split('\n').Max(x => x.Sum(c => c > 0x2E7F ? 2 : 1)); }
    static XElement Table(Slab b, XElement links) {
        const int all = 9298; // 一行有多宽
        var want = Enumerable.Range(0, b.Rows[0].Count).Select(i => Math.Min(60, Math.Max(6, b.Rows.Max(r => Wide(Slab.Plain(r[i])))))).ToList(); // 字多的列宽一点
        var size = want.Select(w => all * w / want.Sum()).ToList();
        var t = E("tbl", E("tblPr", V("tblStyle", "TableGrid"), E("tblW", A("w", all), A("type", "dxa")), E("tblLook", A("val", "0420"), A("firstRow", 1), A("lastRow", 0), A("firstColumn", 0), A("lastColumn", 0), A("noHBand", 0), A("noVBand", 1))), E("tblGrid", size.Select(w => E("gridCol", A("w", w)))));
        for (int y = 0; y < b.Rows.Count; y++) {
            bool top = y == 0;
            var r = E("tr", E("trPr", E("cantSplit"), top ? E("tblHeader") : null));
            for (int x = 0; x < size.Count; x++) {
                var words = top ? b.Rows[y][x].Select(w => new Span { Text = w.Text, Link = w.Link, Slant = w.Slant, Code = w.Code, Bold = true }) : b.Rows[y][x];
                r.Add(E("tc", E("tcPr", E("tcW", A("w", size[x]), A("type", "dxa")), top ? E("shd", A("val", "clear"), A("color", "auto"), A("fill", "F2F3F5")) : null), E("p", E("pPr", E("spacing", A("before", 50), A("after", 50), A("line", 280), A("lineRule", "auto"))), Runs(words, links))));
            }
            t.Add(r);
        }
        return t;
    }
    static XElement Styles() {
        Func<string, object[], XElement> style = (id, inside) => E("style", A("type", "paragraph"), A("styleId", id), inside);
        var x = new XElement(W + "styles", new XAttribute(XNamespace.Xmlns + "w", W),
            E("docDefaults",
                E("rPrDefault", E("rPr", E("rFonts", A("ascii", "Calibri"), A("eastAsia", "微软雅黑"), A("hAnsi", "Calibri"), A("cs", "Calibri")), V("sz", 22), V("szCs", 22), E("lang", A("val", "en-US"), A("eastAsia", "zh-CN")))),
                E("pPrDefault", E("pPr", E("spacing", A("after", 120), A("line", 320), A("lineRule", "auto"))))),
            E("style", A("type", "paragraph"), A("default", 1), A("styleId", "Normal"), V("name", "Normal"), E("qFormat")),
            E("style", A("type", "character"), A("default", 1), A("styleId", "DefaultParagraphFont"), V("name", "Default Paragraph Font"), V("uiPriority", 1), E("semiHidden")),
            E("style", A("type", "table"), A("default", 1), A("styleId", "TableNormal"), V("name", "Normal Table"), V("uiPriority", 99), E("semiHidden"), E("tblPr", E("tblInd", A("w", 0), A("type", "dxa")), E("tblCellMar", E("top", A("w", 0), A("type", "dxa")), E("left", A("w", 108), A("type", "dxa")), E("bottom", A("w", 0), A("type", "dxa")), E("right", A("w", 108), A("type", "dxa"))))));
        var sizes = new[] { 40, 31, 26, 23, 22, 22 };
        for (int i = 1; i <= 6; i++)
            x.Add(style("Heading" + i, new object[] { V("name", "heading " + i), V("basedOn", "Normal"), V("next", "Normal"), V("uiPriority", 9), E("qFormat"),
                E("pPr", E("keepNext"), E("keepLines"), E("spacing", A("before", i == 1 ? 240 : 200), A("after", 100)), V("outlineLvl", i - 1)), E("rPr", E("b"), E("bCs"), V("sz", sizes[i - 1]), V("szCs", sizes[i - 1])) }));
        x.Add(style("ListParagraph", new object[] { V("name", "List Paragraph"), V("basedOn", "Normal"), V("uiPriority", 34), E("qFormat"), E("pPr", E("spacing", A("after", 60))) }));
        x.Add(style("Quote", new object[] { V("name", "Quote"), V("basedOn", "Normal"), V("uiPriority", 29), E("qFormat"), E("pPr", E("pBdr", E("left", A("val", "single"), A("sz", 18), A("space", 8), A("color", "C9CCD3"))), E("ind", A("left", 240))), E("rPr", V("color", "555B66")) }));
        x.Add(style("CodeBlock", new object[] { V("name", "Code Block"), V("basedOn", "Normal"), E("qFormat"), E("pPr", E("shd", A("val", "clear"), A("color", "auto"), A("fill", "F2F3F5")), E("spacing", A("line", 260), A("lineRule", "auto"))), E("rPr", E("rFonts", A("ascii", "Consolas"), A("hAnsi", "Consolas")), V("sz", 20)) }));
        x.Add(E("style", A("type", "character"), A("styleId", "Hyperlink"), V("name", "Hyperlink"), V("uiPriority", 99), E("rPr", V("color", "1F5FBF"), V("u", "single"))));
        Func<string, XElement> edge = n => E(n, A("val", "single"), A("sz", 4), A("space", 0), A("color", "B9BDC6"));
        x.Add(E("style", A("type", "table"), A("styleId", "TableGrid"), V("name", "Table Grid"), V("basedOn", "TableNormal"), V("uiPriority", 39), E("tblPr", E("tblBorders", edge("top"), edge("left"), edge("bottom"), edge("right"), edge("insideH"), edge("insideV")))));
        return x;
    }
    /// 第 1 号是圆点，后面每一串有数字的列表各一号，各从各的数开始
    static XElement Numbers(List<int> lists) {
        var dots = new[] { "•", "◦", "▪" };
        Func<int, bool, XElement> level = (i, dot) => E("lvl", A("ilvl", i), V("start", 1), V("numFmt", dot ? "bullet" : i % 3 == 1 ? "lowerLetter" : i % 3 == 2 ? "lowerRoman" : "decimal"), V("lvlText", dot ? dots[i % 3] : "%" + (i + 1) + "."), V("lvlJc", "left"),
            E("pPr", E("ind", A("left", 420 * (i + 1)), A("hanging", 420))));
        Func<int, bool, XElement> plan = (id, dot) => E("abstractNum", A("abstractNumId", id), V("multiLevelType", "hybridMultilevel"), Enumerable.Range(0, 9).Select(i => level(i, dot)));
        var x = new XElement(W + "numbering", new XAttribute(XNamespace.Xmlns + "w", W), plan(0, true), plan(1, false), E("num", A("numId", 1), V("abstractNumId", 0)));
        for (int i = 0; i < lists.Count; i++) x.Add(E("num", A("numId", i + 2), V("abstractNumId", 1), E("lvlOverride", A("ilvl", 0), V("startOverride", lists[i]))));
        return x;
    }
}
