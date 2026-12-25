// Word 文件：读出里面的字（连页眉页脚和批注），从头写一份，在原来的上面只改几处。不用装 Word。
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
    class Atom { public XElement At; public string Text = "", Page = ""; public char Fixed; public List<XElement> All; } // Fixed：动不了的，用一个平时用不到的字代替它。Page：会自己变的页码、总页数，All 是它的每一块
    const char First = '\uE000', PageNo = '\uE400', PageAll = '\uE401'; // 后两个：要新加的页码、总页数
    /// 会自己变的字（Word 叫“域”），从哪里开始、写的是什么
    class Field { public int From; public string Code = ""; public List<XElement> All = new List<XElement>(); }
    static string Page(string code) { var m = Regex.Match(code ?? "", @"(?i)^\s*(PAGE|NUMPAGES|SECTIONPAGES)\b"); return !m.Success ? "" : m.Groups[1].Value.Length == 4 ? "页码" : "总页数"; }
    static readonly Regex paged = new Regex(@"〔(页码|总页数)[^〕]*〕");
    static string New(Match m) { return (m.Groups[1].Value == "页码" ? PageNo : PageAll).ToString(); }
    static readonly Regex held = new Regex(@"〔(图|公式|注)(\d+)[^〕]*〕");
    static List<Atom> Atoms(XElement p) { var all = new List<Atom>(); Gather(p, all, new Stack<Field>()); return all; }
    static void Hold(List<Atom> all, XElement at, string page = "", List<XElement> parts = null) {
        char k = (char)(First + all.Count(a => a.Fixed != 0));
        all.Add(new Atom { At = at, Text = k.ToString(), Fixed = k, Page = page, All = parts });
    }
    static void Gather(XElement x, List<Atom> all, Stack<Field> open) {
        foreach (var c in x.Elements()) {
            string n = c.Name.LocalName;
            bool w = c.Name.Namespace == W;
            if (w && (n == "pPr" || n == "rPr" || n == "del" || n == "moveFrom" || n == "p") || c.Name == MC + "Fallback") continue; // 删掉的、别处的段落不算
            if (w && n == "t") all.Add(new Atom { At = c, Text = c.Value });
            else if (w && n == "tab") all.Add(new Atom { At = c, Text = "\t" });
            else if (w && (n == "br" || n == "cr")) { if ((string)c.Attribute(W + "type") == null || (string)c.Attribute(W + "type") == "textWrapping") all.Add(new Atom { At = c, Text = "\n" }); }
            else if (w && n == "noBreakHyphen") all.Add(new Atom { At = c, Text = "-" });
            else if (w && (n == "drawing" || n == "pict" || n == "object" || n == "footnoteReference" || n == "endnoteReference") || c.Name == M + "oMath") Hold(all, c);
            else if (w && n == "fldSimple" && Page((string)c.Attribute(W + "instr")).Length > 0) Hold(all, c, Page((string)c.Attribute(W + "instr")), new List<XElement> { c });
            else if (w && n == "instrText") { if (open.Count > 0) { open.Peek().Code += c.Value; open.Peek().All.Add(c); } }
            else if (w && n == "fldChar") {
                string how = (string)c.Attribute(W + "fldCharType");
                if (how == "begin") open.Push(new Field { From = all.Count });
                if (open.Count == 0) continue;
                var f = open.Peek();
                f.All.Add(c);
                if (how != "end") continue;
                open.Pop();
                string page = Page(f.Code);
                if (page.Length == 0) continue; // 别的（目录、引用、日期）照旧当普通的字
                f.All.AddRange(all.Skip(f.From).Select(a => a.At));
                all.RemoveRange(f.From, all.Count - f.From);
                Hold(all, f.All[0], page, f.All);
            } else Gather(c, all, open);
        }
    }
    /// 写给人看：动不了的东西写成〔图1〕
    static string Show(List<Atom> atoms, bool lines) {
        var o = new StringBuilder();
        foreach (var a in atoms) {
            if (a.Fixed == 0) { o.Append(a.Text); continue; }
            if (a.Page.Length > 0) { o.Append("〔" + a.Page + "〕"); continue; }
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
    /// marks：每段前面写上编号，好说清要改哪段；more：页眉页脚和批注也写在后面
    public static string Read(string path, bool marks, bool more = true) {
        var p = Pack.Open(path);
        string main = p.Main(Path.GetFileName(path));
        var body = Body(p.Xml(main), Path.GetFileName(path));
        var heads = Heads(p, main);
        var ids = new Dictionary<XElement, int>();
        var edges = more ? Edges(p, main, body) : new List<Edge>();
        foreach (var x in Paras(body).Concat(edges.SelectMany(e => Paras(e.Doc.Root)))) ids[x] = ids.Count + 1; // 页眉页脚的编号接着正文往下数，Change 里也是
        var o = new StringBuilder();
        Walk(body, o, ids, heads, marks);
        foreach (var e in edges) {
            var one = new StringBuilder();
            Walk(e.Doc.Root, one, ids, heads, marks);
            if (marks || one.ToString().Trim().Length > 0) o.Append((marks ? "" : "\n") + "（" + e.Name + "）\n" + one);
        }
        if (more) Told(p, main, body, ids, marks, o);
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
        var body = Body(doc, Path.GetFileName(path));
        var edges = Edges(pack, main, body);
        var all = Paras(body).Concat(edges.SelectMany(e => Paras(e.Doc.Root))).ToList();
        Notes notes = null;
        var after = new Dictionary<XElement, XElement>(); // 在同一处加好几段时，后加的排在后面
        int n = 0;
        foreach (string raw in orders.Replace("\r", "").TrimStart('\uFEFF').Split('\n')) {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("```")) continue;
            var m = edge.Match(raw);
            if (m.Success) { if (Border(pack, main, body, edges, m.Groups["which"].Value == "页脚", m.Groups["how"].Value, m.Groups["say"].Value)) n++; continue; }
            m = note.Match(raw);
            if (m.Success) {
                int on;
                var at = int.TryParse(m.Groups["id"].Value, out on) && on >= 1 && on <= all.Count ? all[on - 1] : null;
                if (at == null) throw new UserError("助手写的改动看不懂：“" + Want.Short(raw, 40) + "”，原文件没有动");
                if (at.Parent == null || at.Ancestors().Last() != doc.Root) throw new UserError("批注加不上：那一段已经删掉了，或者在页眉页脚里，原文件没有动");
                (notes = notes ?? new Notes(pack, main, doc)).Add(at, m.Groups["on"].Value, m.Groups["say"].Value);
                n++;
                continue;
            }
            m = one.Match(raw);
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
        foreach (var e in edges.Where(e => e.Moved)) pack.Put(e.Part, e.Doc);
        if (notes != null) notes.Save();
        pack.Put(main, doc);
        pack.Save(to);
        return n;
    }
    static void Put(Dictionary<XElement, XElement> after, XElement at, XElement x) {
        XElement last;
        (after.TryGetValue(at, out last) && last.Parent != null ? last : at).AddAfterSelf(x);
        after[at] = x;
    }
    /// 删掉一段。格子、页眉页脚里最后一段，管着分节的那段，不能没有，只清空
    static void Gone(XElement p) {
        bool only = new[] { "tc", "hdr", "ftr", "sdtContent" }.Contains(p.Parent.Name.LocalName) && p.Parent.Elements(W + "p").Count() == 1, ends = p.Element(W + "pPr") != null && p.Element(W + "pPr").Element(W + "sectPr") != null;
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
    static string Plain(string s) { return held.Replace(paged.Replace(s.Replace("↵", "\n"), m => New(m)), ""); }
    static XElement Run(XElement pr, string s) { return new XElement(W + "r", pr, Bits(s)); }
    /// 字、换行、制表各是各的写法
    static List<XElement> Bits(string s) {
        var all = new List<XElement>();
        foreach (Match m in Regex.Matches(Pack.Clean(s), "[\n\t" + PageNo + PageAll + "]|[^\n\t" + PageNo + PageAll + "]+"))
            if (m.Value[0] == PageNo || m.Value[0] == PageAll) { // 会自己变的页码：Word 打开时填上真的数
                Func<string, XElement> mark = how => new XElement(W + "fldChar", new XAttribute(W + "fldCharType", how));
                all.AddRange(new[] { mark("begin"), new XElement(W + "instrText", new XAttribute(XNamespace.Xml + "space", "preserve"), m.Value[0] == PageNo ? " PAGE " : " NUMPAGES "), mark("separate"), new XElement(W + "t", "1"), mark("end") });
            } else all.Add(m.Value == "\n" ? new XElement(W + "br") : m.Value == "\t" ? new XElement(W + "tab") : new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), m.Value));
        return all;
    }

    // ---- 页眉页脚 ----
    /// 一份页眉或页脚。Usual：第一节平常页用的那份，新加的也是它
    class Edge { public string Name = "", Part = ""; public bool Foot, Usual, Fresh, Moved; public XDocument Doc; }
    static readonly Regex edge = new Regex(@"^\s*(?<which>页眉|页脚)\s*(?<how>靠左|居中|靠右)?\s*(?:\t|[:：])\s*(?<say>.*)$"), note = new Regex(@"^\s*批注\s*\[?(?<id>\d+)\]?\s*(?:[“""「『](?<on>.+?)[”""」』])?\s*(?:\t|[:：]|\s)\s*(?<say>.*\S)\s*$");
    static bool On(XElement x) { return x != null && !Regex.IsMatch((string)x.Attribute(W + "val") ?? "1", "^(0|false|off)$"); }
    /// 文件分成几节，每节管自己的页眉页脚；没写的跟着上一节
    static List<XElement> Sections(XElement body) { return body.Descendants(W + "sectPr").Where(s => s.Parent == body || s.Parent.Name == W + "pPr").ToList(); }
    /// 看得见的那几份，一份只说一次
    static List<Edge> Edges(Pack p, string main, XElement body) {
        var all = new List<Edge>();
        var set = p.To(main, "settings").Select(x => x.Value).Where(p.Has).Select(p.Xml).FirstOrDefault();
        var parts = Sections(body);
        bool even = set != null && On(set.Root.Element(W + "evenAndOddHeaders")), first = parts.Any(s => On(s.Element(W + "titlePg")));
        for (int i = 0; i < parts.Count; i++) foreach (var r in parts[i].Elements().Where(r => r.Name == W + "headerReference" || r.Name == W + "footerReference").OrderBy(r => r.Name == W + "footerReference")) {
            string type = (string)r.Attribute(W + "type") ?? "default", id = (string)r.Attribute(Pack.R + "id");
            bool foot = r.Name == W + "footerReference";
            string part = p.To(main, foot ? "footer" : "header").Where(x => x.Key == id).Select(x => x.Value).FirstOrDefault(p.Has);
            if (part == null || type == "first" && !first || type == "even" && !even || all.Any(e => e.Part == part)) continue;
            var now = new Edge { Name = (i > 0 ? "第 " + (i + 1) + " 节的" : "") + (type == "first" ? "首页" : type == "even" ? "偶数页" : "") + (foot ? "页脚" : "页眉"), Part = part, Foot = foot, Usual = i == 0 && type == "default", Doc = p.Xml(part) };
            now.Doc.Changed += delegate { now.Moved = true; };
            all.Add(now);
        }
        return all;
    }
    /// 写页眉、页脚。已经有的，换掉有字的那一段；没有的就加一份，每页都有
    static bool Border(Pack pack, string main, XElement body, List<Edge> edges, bool foot, string how, string say) {
        var e = edges.FirstOrDefault(x => x.Usual && x.Foot == foot);
        string jc = how == "靠左" ? "left" : how == "靠右" ? "right" : "center";
        Func<XElement> line = () => new XElement(W + "p", new XElement(W + "pPr", new XElement(W + "spacing", A("before", 0), A("after", 0)), new XElement(W + "ind", A("firstLineChars", 0), A("firstLine", 0)), V("jc", jc)), Run(new XElement(W + "rPr", V("sz", 18), V("szCs", 18)), Plain(say)));
        if (e != null && e.Fresh) { e.Doc.Root.Add(line()); return true; } // 刚加的，又写了一行
        if (e != null) {
            var all = Paras(e.Doc.Root);
            var p = all.FirstOrDefault(x => Show(Atoms(x), false).Trim().Length > 0) ?? all.FirstOrDefault();
            if (p == null) { e.Doc.Root.Add(line()); return true; }
            bool any = Rewrite(p, say);
            var pr = p.Element(W + "pPr");
            if (how.Length == 0 || pr != null && pr.Element(W + "jc") != null && (string)pr.Element(W + "jc").Attribute(W + "val") == jc) return any;
            if (pr == null) p.AddFirst(pr = new XElement(W + "pPr"));
            pr.Elements(W + "jc").Remove();
            var next = pr.Elements().FirstOrDefault(x => new[] { "textDirection", "textAlignment", "textboxTightWrap", "outlineLvl", "divId", "cnfStyle", "rPr", "sectPr", "pPrChange" }.Contains(x.Name.LocalName)); // 先后有规定
            if (next != null) next.AddBeforeSelf(V("jc", jc)); else pr.Add(V("jc", jc));
            return true;
        }
        string kind = foot ? "footer" : "header", part = Spare(pack, main, kind);
        var root = new XElement(W + (foot ? "ftr" : "hdr"), new XAttribute(XNamespace.Xmlns + "w", W), new XAttribute(XNamespace.Xmlns + "r", Pack.R), line());
        string id = pack.Join(main, kind, part, root, Kind + kind + "+xml");
        var sect = Sections(body).FirstOrDefault();
        if (sect == null) body.Add(sect = new XElement(W + "sectPr"));
        sect.Elements(W + (kind + "Reference")).Where(r => ((string)r.Attribute(W + "type") ?? "default") == "default").Remove(); // 指着的那份已经不在了
        if (body.GetPrefixOfNamespace(Pack.R) == null) body.Document.Root.SetAttributeValue(XNamespace.Xmlns + "r", Pack.R);
        sect.AddFirst(new XElement(W + (kind + "Reference"), A("type", "default"), new XAttribute(Pack.R + "id", id)));
        edges.Add(new Edge { Part = part, Foot = foot, Usual = true, Fresh = true, Moved = true, Doc = new XDocument(root) });
        return true;
    }
    /// 还没人用的名字
    static string Spare(Pack pack, string main, string kind) {
        string at = main.Substring(0, main.LastIndexOf('/') + 1) + kind;
        int n = 1;
        while (pack.Has(at + n + ".xml")) n++;
        return at + n + ".xml";
    }

    // ---- 批注 ----
    static readonly XNamespace W14 = "http://schemas.microsoft.com/office/word/2010/wordml", W15 = "http://schemas.microsoft.com/office/word/2012/wordml";
    /// 每条批注：对着哪一段的哪几个字，谁写的，说了什么
    static void Told(Pack p, string main, XElement body, Dictionary<XElement, int> ids, bool marks, StringBuilder o) {
        var x = p.To(main, "comments").Select(c => c.Value).Where(p.Has).Select(p.Xml).FirstOrDefault();
        if (x == null) return;
        var more = p.To(main, "commentsExtended").Select(c => c.Value).Where(p.Has).Select(p.Xml).FirstOrDefault();
        var tied = more == null ? new Dictionary<string, XElement>() : more.Root.Elements(W15 + "commentEx").GroupBy(c => (string)c.Attribute(W15 + "paraId") ?? "").ToDictionary(g => g.Key, g => g.First()); // 是不是回复、解决了没有，另写在一份里
        var at = new Dictionary<string, XElement>();
        var said = new Dictionary<string, StringBuilder>();
        var open = new List<string>();
        foreach (var e in body.Descendants()) {
            string id = (string)e.Attribute(W + "id") ?? "";
            if (e.Name == W + "p") { foreach (string s in open.Where(s => !at.ContainsKey(s))) at[s] = e; }
            else if (e.Name == W + "commentRangeStart") {
                var on = e.Ancestors(W + "p").FirstOrDefault();
                if (on != null) at[id] = on;
                said[id] = new StringBuilder();
                open.Add(id);
            } else if (e.Name == W + "commentRangeEnd") open.Remove(id);
            else if (e.Name == W + "commentReference") { if (!at.ContainsKey(id)) at[id] = e.Ancestors(W + "p").FirstOrDefault(); }
            else if (e.Name == W + "t") foreach (string s in open) if (said[s].Length < 40) said[s].Append(e.Value);
        }
        var all = new StringBuilder();
        foreach (var c in x.Root.Elements(W + "comment")) {
            string id = (string)c.Attribute(W + "id") ?? "", who = (string)c.Attribute(W + "author") ?? "", say = string.Join("\n", c.Descendants(W + "p").Select(q => Show(Atoms(q), false))).Trim();
            XElement on, tie = null;
            if (!at.TryGetValue(id, out on) || on == null || !ids.ContainsKey(on) || say.Length == 0) continue; // 正文里已经没有它了
            foreach (var q in c.Descendants(W + "p")) if (tie == null) tied.TryGetValue((string)q.Attribute(W14 + "paraId") ?? "", out tie);
            string words = said.ContainsKey(id) ? said[id].ToString().Trim() : "";
            if (words.Length > 30) words = words.Substring(0, 30) + "…";
            all.Append((marks ? "[" + ids[on] + "] " : "- ") + (who.Length > 0 ? who : "有人") + (tie != null && tie.Attribute(W15 + "paraIdParent") != null ? "回复" : words.Length > 0 ? "对着“" + words + "”说" : "说") + "：" + say.Replace("\n", marks ? "↵" : " ") + (tie != null && Regex.IsMatch((string)tie.Attribute(W15 + "done") ?? "", "^(1|true)$") ? "（已解决）" : "") + "\n");
        }
        if (all.Length > 0) o.Append((marks ? "" : "\n") + "（批注" + (marks ? "，前面是它对着第几段" : "") + "）\n" + all);
    }
    /// 往文件里加批注
    class Notes {
        readonly Pack pack;
        readonly string main, part;
        readonly XDocument all;
        int last;
        public Notes(Pack p, string m, XDocument doc) {
            pack = p;
            main = m;
            part = p.To(m, "comments").Select(x => x.Value).FirstOrDefault(p.Has) ?? "";
            all = part.Length > 0 ? p.Xml(part) : new XDocument(new XElement(W + "comments", new XAttribute(XNamespace.Xmlns + "w", W)));
            last = all.Root.Elements(W + "comment").Concat(doc.Descendants().Where(x => x.Name == W + "commentRangeStart" || x.Name == W + "commentReference")).Select(x => { int n; return int.TryParse((string)x.Attribute(W + "id"), out n) ? n : -1; }).DefaultIfEmpty(-1).Max();
        }
        /// on：只对着这几个字；空着，或者找不到，就对着整段
        public void Add(XElement p, string on, string say) {
            string id = (++last).ToString(), text = string.Join("", Atoms(p).Select(a => a.Text));
            all.Root.Add(new XElement(W + "comment", A("id", id), A("author", "Asking"), A("date", DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss") + "Z"), A("initials", "A"), say.Replace("↵", "\n").Split('\n').Select(s => new XElement(W + "p", Docx.Run(null, s)))));
            XElement start = new XElement(W + "commentRangeStart", A("id", id)), end = new XElement(W + "commentRangeEnd", A("id", id)), mark = new XElement(W + "r", new XElement(W + "commentReference", A("id", id)));
            int at = on.Length > 0 ? text.IndexOf(on.Replace("↵", "\n"), StringComparison.Ordinal) : -1;
            if (at >= 0 && Slit(p, at + on.Length) && Slit(p, at)) {
                Piece(p, at).AddBeforeSelf(start);
                Piece(p, at + on.Length - 1).AddAfterSelf(end, mark);
                return;
            }
            var pr = p.Element(W + "pPr");
            if (pr != null) pr.AddAfterSelf(start); else p.AddFirst(start);
            p.Add(end, mark);
        }
        public void Save() { if (part.Length > 0) pack.Put(part, all); else pack.Join(main, "comments", pack.Has(main.Substring(0, main.LastIndexOf('/') + 1) + "comments.xml") ? Spare(pack, main, "comments") : main.Substring(0, main.LastIndexOf('/') + 1) + "comments.xml", all.Root, Kind + "comments+xml"); }
        /// 第 at 个字在哪一截里
        static Atom Spot(XElement p, int at, out int from) {
            from = 0;
            foreach (var a in Atoms(p)) { if (at < from + a.Text.Length) return a; from += a.Text.Length; }
            return null;
        }
        static XElement Piece(XElement p, int at) { int from; return Spot(p, at, out from).At.Parent; }
        /// 在第 at 个字前面分开，前后各是一截，样子一样。分不了返回 false
        static bool Slit(XElement p, int at) {
            int from;
            var a = Spot(p, at, out from);
            if (a == null) return true; // 正好是末尾
            var e = a.At;
            var r = e.Parent;
            if (r.Name != W + "r") return false;
            if (at > from) {
                if (e.Name != W + "t") return false;
                var rest = new XElement(W + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), a.Text.Substring(at - from));
                e.Value = a.Text.Substring(0, at - from);
                e.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                e.AddAfterSelf(rest);
                e = rest;
            }
            if (!e.ElementsBeforeSelf().Any(x => x.Name != W + "rPr")) return true;
            var move = new[] { e }.Concat(e.ElementsAfterSelf()).ToList();
            var tail = new XElement(W + "r", Copy(r.Element(W + "rPr")));
            foreach (var x in move) { x.Remove(); tail.Add(x); }
            r.AddAfterSelf(tail);
            return true;
        }
    }

    /// 换成新的字，没变的字保持原来的样子（加粗、颜色、字号），图和公式留在原处。真的变了才返回 true
    static bool Rewrite(XElement p, string say) {
        var atoms = Atoms(p);
        string old = string.Join("", atoms.Select(a => a.Text)), now = Pack.Clean(say.Replace("↵", "\n"));
        now = held.Replace(now, m => { int k = int.Parse(m.Groups[2].Value) - 1; return k >= 0 && k < 1000 && atoms.Any(a => a.Fixed == First + k) ? ((char)(First + k)).ToString() : ""; });
        var left = atoms.Where(a => a.Page.Length > 0).ToList(); // 原来就有的页码留着，多写的才是新加
        now = paged.Replace(now, m => { var a = left.FirstOrDefault(x => x.Page == m.Groups[1].Value); left.Remove(a); return a == null ? New(m) : a.Text; });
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
        var beside = new Dictionary<int, string[]>();                   // 旁边没有字，只挨着图、公式、页码的：写在它前面、后面
        string lone = "";                                               // 什么都没挨着的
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
                if (at < 0 && (o < old.Length || from > 0)) {
                    int by = where[o < old.Length ? o : from - 1].Key;
                    if (!beside.ContainsKey(by)) beside[by] = new[] { "", "" };
                    beside[by][o < old.Length ? 0 : 1] += more;
                } else if (at < 0) lone += more;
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
        var look = lone.Length + beside.Count > 0 ? Look(p) : null;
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
            if (beside.ContainsKey(i)) for (int k = 0; k < 2; k++) if (beside[i][k].Length > 0) Beside(x, beside[i][k], k == 1, look);
            if (!same && x.All != null) foreach (var y in x.All) y.Remove(); // 页码能去掉，图和公式不能
            if (same || x.Fixed != 0) continue;
            if (Soft(x)) x.At.ReplaceWith(Bits(s.ToString())); else x.At.Remove(); // 去掉的换行、制表
        }
        if (lone.Length > 0) p.Add(Run(look, lone));
        return true;
    }
    /// 紧挨着动不了的东西写字。页码旁边的，样子跟着页码
    static void Beside(Atom a, string s, bool after, XElement look) {
        var x = a.All == null ? a.At : after ? a.All.Last(e => e.Name == W + "fldChar" || e.Name == W + "fldSimple") : a.All[0];
        bool same = (a.All != null || a.Fixed == 0) && x.Parent.Name == W + "r";
        if (!same) x = x.Ancestors(W + "r").FirstOrDefault() ?? (x.Parent.Name == M + "oMathPara" ? x.Parent : x);
        object more = same ? (object)Bits(s) : Run(Copy(look), s);
        if (after) x.AddAfterSelf(more); else x.AddBeforeSelf(more);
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
        var lines = md.Replace("\r", "").TrimStart('\uFEFF').Split('\n').ToLookup(s => Regex.IsMatch(s, @"^\s*页[眉脚]\s*(靠左|居中|靠右)?\s*\t"));
        if (lines[true].Any()) { // 先做好，再加页眉页脚
            Create(string.Join("\n", lines[false]), to);
            Change(to, string.Join("\n", lines[true]), to);
            return;
        }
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
