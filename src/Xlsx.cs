// Excel 文件：读出每张表，从头写一份，在原来的上面只改几格。不用装 Excel。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// 一格里写的是什么
class Cell {
    public enum Sort { Empty, Text, Number, Truth, Formula }
    public Sort Is;
    public string Text = "", Look = ""; // Look：该怎么显示，比如 0%、yyyy-mm-dd。空的就是平常样子
    static readonly Regex number = new Regex(@"^-?(0|[1-9]\d{0,14})(\.\d{1,12})?([eE][+-]\d{1,3})?$"), comma = new Regex(@"^-?[1-9]\d{0,2}(,\d{3})+(\.\d{1,8})?$"), percent = new Regex(@"^-?\d{1,12}(\.\d{1,8})?%$"),
        signed = new Regex(@"^\+(\d{1,6}|\d+\.\d+|\d+(\.\d+)?%|\d{1,3}(,\d{3})+(\.\d+)?)$"), tail = new Regex(@"^-?\d+\.\d*0$"), // 带加号的数；末尾有 0 的小数
        dash = new Regex(@"(?<=^|[eE])[−–－](?=\d)"), // 论文和网页里的负号，和键盘上的 - 不是同一个字
        date = new Regex(@"^(\d{4})[-/](\d{1,2})[-/](\d{1,2})(?:[ T](\d{1,2}):(\d{2})(?::(\d{2}))?)?$"), risky = new Regex(@"(?i)\b(webservice|call|register(\.id)?|exec|hyperlink)\s*\(|^=[^""(]*\|"); // 公式里会连网、会跑程序的
    static readonly CultureInfo plain = CultureInfo.InvariantCulture;
    static string Number(double d) { return d.ToString("R", plain); }
    /// 数字照原来的写法显示：一样多位的小数，加号留着。t：不带加号的写法
    static string Shape(string t, bool plus, string whole, string end = "") {
        int dot = t.IndexOf('.');
        string s = whole + (dot < 0 ? "" : "." + new string('0', t.Skip(dot).Count(char.IsDigit))) + end;
        return plus ? "+" + s + ";-" + s : s;
    }
    /// 反过来：文件里只存着 27.4，看它的样子补回 27.40、+0.55，和用户看到的一样。只补不舍
    public static string Shown(string n, string look) {
        var m = Regex.Match(look, @"^(\+)?(?:#,##)?0(?:\.(0+))?%?(?:;|$)");
        if (!m.Success || n.Contains("E")) return n;
        int dot = n.IndexOf('.'), more = m.Groups[2].Length - (dot < 0 ? 0 : n.Length - dot - 1);
        if (more > 0) n += (dot < 0 ? "." : "") + new string('0', more);
        return (m.Groups[1].Success && n[0] != '-' ? "+" : "") + n;
    }
    /// 0012、1E5 这样的编号、太长的数字、+86 开头的手机号，都当文字，不然会变样
    public static Cell Of(string s) {
        string t = s.Trim();
        if (t.Length == 0) return new Cell();
        double d;
        if (t[0] == '=' && t.Length > 1) {
            if (risky.IsMatch(t)) throw new UserError("公式“" + Want.Short(t, 40) + "”会连网或者跑程序，没有写进去");
            return new Cell { Is = Sort.Formula, Text = t.Substring(1) };
        }
        bool plus = signed.IsMatch(t);
        string n = plus ? t.Substring(1) : dash.Replace(t, "-");
        if (number.IsMatch(n) && n.Count(char.IsDigit) <= 17 && double.TryParse(n, NumberStyles.Float, plain, out d)) return new Cell { Is = Sort.Number, Text = Number(d), Look = plus || tail.IsMatch(n) ? Shape(n, plus, "0") : "" };
        if (comma.IsMatch(n) && double.TryParse(n.Replace(",", ""), NumberStyles.Float, plain, out d)) return new Cell { Is = Sort.Number, Text = Number(d), Look = Shape(n, plus, "#,##0") };
        if (percent.IsMatch(n)) return new Cell { Is = Sort.Number, Text = Number((double)(decimal.Parse(n.TrimEnd('%'), plain) / 100)), Look = Shape(n, plus, "0", "%") };
        var m = date.Match(t);
        if (m.Success) {
            Func<int, int> at = i => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            try {
                var day = new DateTime(at(1), at(2), at(3), at(4), at(5), at(6));
                if (day.Year >= 1901) return new Cell { Is = Sort.Number, Text = Number(day.ToOADate()), Look = m.Groups[4].Success ? "yyyy-mm-dd hh:mm" : "yyyy-mm-dd" };
            }
            catch (ArgumentOutOfRangeException) { } // 没有这一天，当文字
        }
        if (t == "TRUE" || t == "FALSE") return new Cell { Is = Sort.Truth, Text = t == "TRUE" ? "1" : "0" };
        return new Cell { Is = Sort.Text, Text = s };
    }
    /// 列的字母和第几列，互相换
    public static int Col(string letters) { return letters.ToUpperInvariant().Aggregate(0, (n, c) => n * 26 + c - 'A' + 1); }
    public static string Col(int n) { string s = ""; for (; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s; return s; }
}

/// 一整本：打开、读、改
class Xlsx {
    static readonly XNamespace S = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    const string Kind = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
    public const int Rows = 1048576, Cols = 16384;

    /// 一张表
    class Tab {
        public string Name = "", Part = "";
        public bool Hidden;
        public XDocument Doc;
        public Dictionary<int, XElement> Rows = new Dictionary<int, XElement>();
        public XElement Data { get { return Doc.Root.Element(S + "sheetData"); } }
    }
    readonly Pack pack;
    readonly string main;
    readonly XDocument book;
    readonly List<Tab> tabs = new List<Tab>();
    readonly List<string> words = new List<string>();                                // 公用的文字
    readonly List<XElement> says = new List<XElement>();                             // 公用的文字，连着每一截的样子
    readonly List<string> looks = new List<string>();                                // 每种样式怎么显示数字
    readonly Dictionary<string, int> dressed = new Dictionary<string, int>();        // 新加的样式
    readonly string stylePart;
    readonly XDocument styles;
    readonly bool from1904;
    bool moved; // 格子里的内容变了，不只是颜色

    Xlsx(string path) {
        pack = Pack.Open(path);
        string name = Path.GetFileName(path);
        main = pack.Main(name);
        book = pack.Xml(main);
        if (book.Root.Name != S + "workbook") throw new UserError("“" + name + "”这种 Excel 文件认不出来。先在 Excel 里另存成普通的 xlsx。");
        var pr = book.Root.Element(S + "workbookPr");
        from1904 = pr != null && Regex.IsMatch((string)pr.Attribute("date1904") ?? "", "^(1|true)$");
        var parts = pack.To(main, "worksheet").ToDictionary(x => x.Key, x => x.Value);
        foreach (var s in book.Root.Elements(S + "sheets").Elements(S + "sheet")) {
            string part;
            if (!parts.TryGetValue((string)s.Attribute(Pack.R + "id") ?? "", out part) || !pack.Has(part)) continue; // 图表单独占一张的，没有格子
            var t = new Tab { Name = (string)s.Attribute("name") ?? "", Part = part, Hidden = ((string)s.Attribute("state") ?? "visible") != "visible", Doc = pack.Xml(part) };
            if (t.Doc.Root.Name != S + "worksheet" || t.Data == null) continue;
            Number(t);
            tabs.Add(t);
        }
        if (tabs.Count == 0) throw new UserError("“" + name + "”里面没有表。");
        foreach (var x in pack.To(main, "sharedStrings").Take(1)) if (pack.Has(x.Value)) says.AddRange(pack.Xml(x.Value).Root.Elements(S + "si"));
        words.AddRange(says.Select(Say));
        stylePart = pack.To(main, "styles").Select(x => x.Value).FirstOrDefault(pack.Has) ?? "";
        styles = stylePart.Length > 0 ? pack.Xml(stylePart) : null;
        if (styles == null) return;
        var own = styles.Root.Elements(S + "numFmts").Elements(S + "numFmt").GroupBy(f => (int)f.Attribute("numFmtId")).ToDictionary(g => g.Key, g => (string)g.First().Attribute("formatCode") ?? "");
        looks.AddRange(Forms.Elements(S + "xf").Select(x => Format((int?)x.Attribute("numFmtId") ?? 0, own)));
    }
    XElement Forms { get { return styles.Root.Element(S + "cellXfs") ?? new XElement(S + "cellXfs"); } }
    /// 有的软件不写行号和格子号，就是一个挨一个。都补上，后面好找
    static void Number(Tab t) {
        int r = 0;
        foreach (var row in t.Data.Elements(S + "row")) {
            r = (int?)row.Attribute("r") ?? r + 1;
            row.SetAttributeValue("r", r);
            t.Rows[r] = row;
            int c = 0;
            foreach (var x in row.Elements(S + "c")) {
                c = x.Attribute("r") == null ? c + 1 : Cell.Col(Regex.Match((string)x.Attribute("r"), "^[A-Za-z]+").Value);
                x.SetAttributeValue("r", Cell.Col(c) + r);
            }
        }
    }
    /// 一格里的字可能分成好几截，各有各的样子。注音不算
    static string Say(XElement x) { return string.Join("", x.Descendants(S + "t").Where(t => t.Parent.Name != S + "rPh").Select(t => t.Value)); }
    static readonly Dictionary<int, string> known = new Dictionary<int, string> { { 1, "0" }, { 2, "0.00" }, { 3, "#,##0" }, { 4, "#,##0.00" }, { 9, "0%" }, { 10, "0.00%" }, { 49, "@" } };
    static string Format(int id, Dictionary<int, string> own) {
        string s;
        if (own.TryGetValue(id, out s) || known.TryGetValue(id, out s)) return s;
        return id >= 14 && id <= 17 || id >= 27 && id <= 31 || id == 36 || id >= 50 && id <= 54 || id == 57 || id == 58 ? "yyyy-mm-dd" : id == 22 ? "yyyy-mm-dd hh:mm" : id >= 18 && id <= 21 || id >= 32 && id <= 35 || id >= 45 && id <= 47 || id == 55 || id == 56 ? "hh:mm" : "";
    }
    /// 日期和时间在文件里也是数字，要看它的样子才知道
    static string Clock(string look) {
        string s = Regex.Replace(look, "\"[^\"]*\"|\\\\.|\\[[^\\]]*\\]|_.|\\*.", "").Split(';')[0].ToLowerInvariant();
        bool day = s.Contains("y") || s.Contains("d"), time = s.Contains("h") || s.Contains("s");
        return day && time ? "both" : day || s.Contains("m") && !time && !s.Contains("0") ? "day" : time ? "time" : "";
    }
    string Look(XElement c) { int i = (int?)c.Attribute("s") ?? 0; return i >= 0 && i < looks.Count ? looks[i] : ""; }

    // ---- 读 ----
    string Value(XElement c) {
        string kind = (string)c.Attribute("t") ?? "n", v = c.Element(S + "v") == null ? "" : c.Element(S + "v").Value;
        int i;
        double d;
        if (kind == "inlineStr") return c.Element(S + "is") == null ? "" : Say(c.Element(S + "is"));
        if (kind == "s") return int.TryParse(v, out i) && i >= 0 && i < words.Count ? words[i] : "";
        if (kind == "b") return v == "1" ? "TRUE" : v == "0" ? "FALSE" : "";
        if (kind != "n" || v.Length == 0 || !double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return v;
        string look = Look(c), clock = Clock(look);
        if (clock.Length > 0 && d >= 0 && d < 2950000) {
            if (clock == "time") { long s = (long)Math.Round(d * 86400); return s / 3600 + ":" + (s / 60 % 60).ToString("00") + ":" + (s % 60).ToString("00"); }
            var t = DateTime.FromOADate(d + (from1904 ? 1462 : 0)).AddMilliseconds(500);
            return t.ToString(clock == "day" ? "yyyy-MM-dd" : t.Second == 0 ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }
        return look.Contains("%") ? Cell.Shown(Math.Round(d * 100, 8).ToString("0.########", CultureInfo.InvariantCulture), look) + "%" : Cell.Shown(d.ToString("G15", CultureInfo.InvariantCulture), look);
    }
    /// 每张表一段：第一行是列的字母，每行前面是行号，用制表符隔开。most：最多多少个字；looks：后面再写上哪些格子有颜色、加粗
    public static string Read(string path, int most, out bool cut, bool looks = false) {
        var x = new Xlsx(path);
        var o = new StringBuilder();
        cut = false;
        foreach (var t in x.tabs) {
            var rows = t.Rows.OrderBy(r => r.Key).Select(r => new KeyValuePair<int, SortedDictionary<int, string>>(r.Key, x.Line(r.Value))).Where(r => r.Value.Count > 0).ToList();
            int wide = rows.Count == 0 ? 0 : rows.Max(r => r.Value.Keys.Last());
            o.Append("== 工作表：" + t.Name + " ==" + (t.Hidden ? "（藏起来的）" : "") + (rows.Count == 0 ? "\n（空的）\n\n" : "\n行\t" + string.Join("\t", Enumerable.Range(1, wide).Select(n => Cell.Col(n))) + "\n"));
            foreach (var r in rows) {
                if (o.Length > most) { cut = true; o.Append("（后面还有，太长没写）\n"); break; }
                o.Append(r.Key + "\t" + string.Join("\t", Enumerable.Range(1, r.Value.Keys.Last()).Select(c => r.Value.ContainsKey(c) ? r.Value[c] : "")) + "\n");
            }
            if (looks && !cut) o.Append(x.Dyed(t));
            o.Append("\n");
            if (cut) break;
        }
        return o.ToString().TrimEnd('\n');
    }
    /// 一行里有东西的格子
    SortedDictionary<int, string> Line(XElement row) {
        var all = new SortedDictionary<int, string>();
        foreach (var c in row.Elements(S + "c")) {
            var f = c.Element(S + "f");
            string v = Value(c).Replace("\r", "").Replace("\n", "↵").Replace("\t", " ");
            if (f != null) v = (v.Length > 0 ? v : "（打开时才算）") + " {=" + (f.Value.Length > 0 ? f.Value : "和上面同一个公式") + "}";
            if (v.Length > 0) all[Cell.Col(Regex.Match((string)c.Attribute("r"), "^[A-Z]+").Value)] = v;
        }
        return all;
    }
    /// 有几张表、几行，写给用户看
    public static string Brief(string path) {
        var x = new Xlsx(path);
        int n = x.tabs.Sum(t => t.Rows.Values.Count(r => x.Line(r).Count > 0));
        return (x.tabs.Count > 1 ? x.tabs.Count + " 张表，" : "") + "一共 " + n + " 行";
    }

    // ---- 在原来的上面改 ----
    static readonly Regex spot = new Regex(@"^\s*(?:(?<tab>.+)[!！])?\$?(?<col>[A-Za-z]{1,3})\$?(?<row>\d{1,7})\s*$");
    /// 照着写好的改动来，一行一格。有一行看不懂就整个不改。返回改了几格
    public static int Change(string path, string orders, string to) {
        var x = new Xlsx(path);
        int n = 0;
        foreach (string raw in orders.Replace("\r", "").TrimStart('\uFEFF').Split('\n')) {
            if (raw.Trim().Length == 0 || raw.TrimStart().StartsWith("```")) continue;
            string s = raw.TrimStart();
            if (s[0] == '+' && !s.Contains("\t")) { if (x.Find(s.Substring(1).Trim()) == null) { x.Add(s.Substring(1).Trim()); n++; } continue; }
            if (Regex.IsMatch(s, @"^样子\s*\t")) { if (x.Dye(raw, s.Substring(s.IndexOf('\t') + 1))) n++; continue; }
            int at = raw.IndexOf('\t');
            var m = spot.Match(at < 0 ? raw : raw.Substring(0, at));
            if (!m.Success && at > 0 && patch.IsMatch(raw.Substring(0, at)) && Wish(raw.Substring(at + 1)) != null) { if (x.Dye(raw, raw)) n++; continue; } // 一整片、整列的，漏写了“样子”也认
            int row = m.Success ? int.Parse(m.Groups["row"].Value) : 0, col = m.Success ? Cell.Col(m.Groups["col"].Value) : 0;
            string tab = m.Groups["tab"].Value.Trim().Trim('\'').Replace("''", "'");
            var t = tab.Length > 0 ? x.Find(tab) : x.tabs.Count == 1 ? x.tabs[0] : null;
            if (t == null || at < 0 || row < 1 || row > Rows || col < 1 || col > Cols) throw new UserError("助手写的改动看不懂：“" + Want.Short(raw, 40) + "”，原文件没有动");
            if (x.Set(t, row, col, raw.Substring(at + 1).Replace("↵", "\n"))) { n++; x.moved = true; }
        }
        if (n == 0) return 0;
        x.Settle();
        x.pack.Save(to);
        return n;
    }
    Tab Find(string name) { return tabs.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) ?? tabs.FirstOrDefault(t => t.Name == Title(name, new string[0])); }
    XElement Find(Tab t, int row, int col) {
        XElement r;
        string at = Cell.Col(col) + row;
        return t.Rows.TryGetValue(row, out r) ? r.Elements(S + "c").FirstOrDefault(c => (string)c.Attribute("r") == at) : null;
    }
    static readonly Regex range = new Regex(@"^\$?([A-Z]+)\$?(\d+)(?::\$?([A-Z]+)\$?(\d+))?$");
    /// A1:C3 这样的一片：左、上、右、下
    static int[] Area(string s) {
        var m = range.Match(s ?? "");
        if (!m.Success) return new[] { 0, 0, -1, -1 };
        int a = Cell.Col(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
        return new[] { a, b, m.Groups[3].Success ? Cell.Col(m.Groups[3].Value) : a, m.Groups[4].Success ? int.Parse(m.Groups[4].Value) : b };
    }
    static bool In(int[] a, int row, int col) { return col >= a[0] && col <= a[2] && row >= a[1] && row <= a[3]; }
    /// 改一格。没变就返回 false
    bool Set(Tab t, int row, int col, string say) {
        // 合并的格子只有左上角那格算数
        foreach (var a in t.Doc.Root.Elements(S + "mergeCells").Elements(S + "mergeCell").Select(m => Area((string)m.Attribute("ref"))).Where(a => In(a, row, col))) {
            if ((row != a[1] || col != a[0]) && say.Trim().Length == 0) return false;
            row = a[1];
            col = a[0];
            break;
        }
        string at = Cell.Col(col) + row;
        foreach (var f in t.Data.Descendants(S + "f").Where(f => (string)f.Attribute("t") == "array" || (string)f.Attribute("t") == "dataTable")) {
            var a = Area((string)f.Attribute("ref"));
            if (In(a, row, col) && (a[0] != a[2] || a[1] != a[3])) throw new UserError("“" + t.Name + "!" + at + "”是一整片公式里的一格，没法单独改，原文件没有动");
        }
        var c = Find(t, row, col);
        var head = Header(t, row, col);
        var v = head != null ? new Cell { Is = Cell.Sort.Text, Text = say.Trim() } : Cell.Of(say);
        if (c == null && v.Is == Cell.Sort.Empty) return false;
        if (c != null) {
            var f = c.Element(S + "f");
            string look = Look(c), was = (string)c.Attribute("t"), old = Value(c);
            bool count = v.Is == Cell.Sort.Number && f == null && (was == "s" || was == "inlineStr") && Cell.Of(old).Is == Cell.Sort.Number; // 原来就把数字当文字存，比如编号
            bool slip = count && look != "@" && "+−–－".IndexOf(old.Trim()[0]) >= 0; // 带正负号的不会是编号，是以前没认出来
            bool same = v.Is == Cell.Sort.Number && v.Look.Length == 0 && (was ?? "n") == "n" && Cell.Of(old).Text == v.Text; // 27.40 的格子里写 27.4
            if (f == null && (old == say && !slip || same) || f != null && v.Is == Cell.Sort.Formula && f.Value == v.Text) return false;
            if (v.Is == Cell.Sort.Number && f == null && (look == "@" || count && !slip)) v = new Cell { Is = Cell.Sort.Text, Text = say };
            Spell(t, c);
        } else c = Make(t, row, col);
        if (head != null) Rename(t, head, v.Text);
        Write(c, v, this);
        return true;
    }
    static void Write(XElement c, Cell v, Xlsx x) {
        c.Elements().Where(e => e.Name != S + "extLst").Remove();
        c.SetAttributeValue("t", v.Is == Cell.Sort.Text ? "inlineStr" : v.Is == Cell.Sort.Truth ? "b" : null);
        c.Attributes("cm").Remove();
        c.Attributes("vm").Remove();
        if (v.Is == Cell.Sort.Text) c.AddFirst(new XElement(S + "is", new XElement(S + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), Pack.Clean(v.Text))));
        else if (v.Is == Cell.Sort.Formula) c.AddFirst(new XElement(S + "f", Pack.Clean(v.Text)));
        else if (v.Is != Cell.Sort.Empty) c.AddFirst(new XElement(S + "v", v.Text));
        if (x == null || v.Look.Length == 0) return;
        string now = x.Look(c), clock = Clock(v.Look); // 已经是差不多的样子，就用原来的
        if (clock.Length > 0 ? Clock(now).Length > 0 : v.Look.Contains("%") ? now.Contains("%") : now.Length > 0 && Clock(now).Length == 0 && !now.Contains("%")) return;
        if (x.styles != null) c.SetAttributeValue("s", x.Dress((int?)c.Attribute("s") ?? 0, v.Look));
    }
    /// 在正确的位置加一格。样子照上面那格，免得接着写的行和前面的不一样；上面是表头就不照
    XElement Make(Tab t, int row, int col, bool blank = false) {
        XElement r;
        if (!t.Rows.TryGetValue(row, out r)) {
            r = new XElement(S + "row", new XAttribute("r", row));
            var end = t.Data.LastNode as XElement; // 多半是接在最后，先看一眼，不用从头找
            var next = end != null && (int?)end.Attribute("r") < row ? null : t.Data.Elements(S + "row").FirstOrDefault(y => (int)y.Attribute("r") > row);
            if (next != null) next.AddBeforeSelf(r); else t.Data.Add(r);
            t.Rows[row] = r;
        }
        r.Attributes("spans").Remove();
        t.Doc.Root.Elements(S + "dimension").Remove();
        var c = new XElement(S + "c", new XAttribute("r", Cell.Col(col) + row));
        var up = blank ? null : Find(t, row - 1, col);
        if (up != null && up.Attribute("s") != null && Find(t, row - 2, col) != null) c.SetAttributeValue("s", (string)up.Attribute("s"));
        var right = r.Elements(S + "c").FirstOrDefault(y => Cell.Col(Regex.Match((string)y.Attribute("r"), "^[A-Z]+").Value) > col);
        if (right != null) right.AddBeforeSelf(c); else { var last = r.Elements(S + "c").LastOrDefault(); if (last != null) last.AddAfterSelf(c); else r.AddFirst(c); }
        return c;
    }
    /// 照着一种样式，换个显示数字的办法。返回新的编号
    int Dress(int like, string look) {
        int had, id;
        if (dressed.TryGetValue(like + " " + look, out had)) return had;
        var forms = Forms;
        var from = forms.Elements(S + "xf").ElementAtOrDefault(like);
        if (from == null) return like;
        if (known.ContainsValue(look)) id = known.First(k => k.Value == look).Key;
        else {
            var all = styles.Root.Element(S + "numFmts");
            if (all == null) styles.Root.AddFirst(all = new XElement(S + "numFmts"));
            id = all.Elements(S + "numFmt").Select(f => (int)f.Attribute("numFmtId")).DefaultIfEmpty(0).Max();
            id = Math.Max(id + 1, 176);
            all.Add(new XElement(S + "numFmt", new XAttribute("numFmtId", id), new XAttribute("formatCode", look)));
            all.SetAttributeValue("count", all.Elements().Count());
        }
        var x = new XElement(from);
        x.SetAttributeValue("numFmtId", id);
        x.SetAttributeValue("applyNumberFormat", 1);
        forms.Add(x);
        int n = forms.Elements(S + "xf").Count();
        forms.SetAttributeValue("count", n);
        looks.Add(look);
        return dressed[like + " " + look] = n - 1;
    }

    // ---- 颜色和加粗 ----
    /// 要换成什么样子：null 是不动，空的是去掉
    class Skin { public string Fill, Ink; public bool? Bold; }
    static readonly Regex patch = new Regex(@"^\s*(?:(?<tab>.+)[!！])?\$?(?<c1>[A-Za-z]{1,3})?\$?(?<r1>\d{1,7})?(?:\s*(?<to>[:：])\s*\$?(?<c2>[A-Za-z]{1,3})?\$?(?<r2>\d{1,7})?)?\s*$"),
        want = new Regex(@"^(?:(?:(?<fill>底色|背景色?|填充色?)|字色|字体颜色|文字颜色)\s*[:：=]?\s*#?(?<to>\S+)|(?<no>不|取消|去掉)?加粗)$");
    static readonly Dictionary<string, string> paints = "无= 没有= 默认= 自动= 红=FF0000 橙=FFC000 黄=FFFF00 绿=00B050 蓝=0070C0 紫=7030A0 灰=D9D9D9 黑=000000 白=FFFFFF 浅红=FFC7CE 粉=FFC7CE 浅橙=FCE4D6 浅黄=FFF2CC 浅绿=E2EFDA 浅蓝=DDEBF7 浅紫=E4DFEC 浅灰=F2F2F2".Split(' ').ToDictionary(s => s.Split('=')[0], s => s.Split('=')[1]);
    static Skin Wish(string say) {
        var k = new Skin();
        foreach (string s in Regex.Split(say, @"[\t;；,，、]").Select(s => s.Trim()).Where(s => s.Length > 0)) {
            var m = want.Match(s);
            if (!m.Success) return null;
            if (!m.Groups["to"].Success) { k.Bold = !m.Groups["no"].Success; continue; }
            string to = m.Groups["to"].Value.ToUpperInvariant(), named;
            if (paints.TryGetValue(to.Length > 1 ? to.TrimEnd('色') : to, out named)) to = named;
            else if (Regex.IsMatch(to, "^([0-9A-F]{2})?[0-9A-F]{6}$")) to = to.Substring(to.Length - 6);
            else return null;
            if (m.Groups["fill"].Success) k.Fill = to; else k.Ink = to;
        }
        return k.Fill == null && k.Ink == null && k.Bold == null ? null : k;
    }
    /// 有东西的到第几行、第几列
    static int[] End(Tab t) {
        var all = t.Data.Elements(S + "row").Elements(S + "c").Select(c => Area((string)c.Attribute("r"))).ToList();
        return new[] { all.Count == 0 ? 0 : all.Max(a => a[1]), all.Count == 0 ? 0 : all.Max(a => a[0]) };
    }
    /// 一片格子换颜色、加粗，内容不动。真的变了才返回 true
    bool Dye(string raw, string order) {
        int cut = order.IndexOf('\t');
        var m = patch.Match(cut < 0 ? order : order.Substring(0, cut));
        var k = cut < 0 ? null : Wish(order.Substring(cut + 1));
        string tab = m.Groups["tab"].Value.Trim().Trim('\'').Replace("''", "'");
        var t = tab.Length > 0 ? Find(tab) : tabs.Count == 1 ? tabs[0] : null;
        Func<string, bool> has = g => m.Groups[g].Success;
        bool cols = has("c1") && has("c2") && !has("r1") && !has("r2"), rows = has("r1") && has("r2") && !has("c1") && !has("c2"), some = has("c1") && has("r1") && has("c2") == has("r2") && has("to") == has("c2");
        if (!m.Success || t == null || k == null || !cols && !rows && !some) throw new UserError("助手写的改动看不懂：“" + Want.Short(raw, 40) + "”，原文件没有动");
        if (styles == null || new[] { "fonts", "fills", "cellXfs" }.Any(n => styles.Root.Element(S + n) == null)) throw new UserError("这个 Excel 文件里没有存样式，改不了颜色。先在 Excel 里另存一份再试，原文件没有动");
        var end = cols || rows ? End(t) : null; // 整行整列的，到有东西的地方为止
        Func<string, int> col = g => Cell.Col(m.Groups[g].Value), row = g => int.Parse(m.Groups[g].Value);
        int x1 = rows ? 1 : col("c1"), x2 = rows ? end[1] : has("c2") ? col("c2") : x1, y1 = cols ? 1 : row("r1"), y2 = cols ? end[0] : has("r2") ? row("r2") : y1;
        if (!rows && x1 > x2) { int z = x1; x1 = x2; x2 = z; }
        if (!cols && y1 > y2) { int z = y1; y1 = y2; y2 = z; }
        if (x1 < 1 || y1 < 1 || x2 > Cols || y2 > Rows) throw new UserError("助手写的改动看不懂：“" + Want.Short(raw, 40) + "”，原文件没有动");
        if ((long)(x2 - x1 + 1) * (y2 - y1 + 1) > 100000) throw new UserError("一次要换颜色的格子太多了，原文件没有动。说小一点的范围再试");
        var areas = t.Doc.Root.Elements(S + "mergeCells").Elements(S + "mergeCell").Select(a => Area((string)a.Attribute("ref"))).Where(a => a[0] <= x2 && a[2] >= x1 && a[1] <= y2 && a[3] >= y1).ToList();
        areas.Add(new[] { x1, y1, x2, y2 }); // 碰到合并的格子，整个一起换
        bool any = false;
        var done = new HashSet<long>();
        foreach (var a in areas) for (int y = a[1]; y <= a[3]; y++) for (int x = a[0]; x <= a[2]; x++) if (done.Add((long)y * Cols + x - 1)) any |= Dye(t, y, x, k);
        return any;
    }
    bool Dye(Tab t, int row, int col, Skin k) {
        var c = Find(t, row, col);
        int was = c != null ? (int?)c.Attribute("s") ?? 0 : Blank(t, row, col), now = Paint(was, k);
        bool any = now != was;
        if (any) { if (c == null) c = Make(t, row, col, true); c.SetAttributeValue("s", now); }
        if (c == null || k.Ink == null && k.Bold == null) return any;
        // 一格里的字分成几截、各有各的样子：每一截都要换，不然看不出来
        int i;
        string kind = (string)c.Attribute("t");
        var say = kind == "inlineStr" ? c.Element(S + "is") : kind == "s" && c.Element(S + "v") != null && int.TryParse(c.Element(S + "v").Value, out i) && i >= 0 && i < says.Count ? says[i] : null;
        if (say == null || !say.Elements(S + "r").Elements(S + "rPr").Any()) return any;
        var own = new XElement(S + "is", say.Elements());
        foreach (var pr in own.Elements(S + "r").Elements(S + "rPr")) Dip(pr, k);
        if (XNode.DeepEquals(own, new XElement(S + "is", say.Elements()))) return any;
        c.Elements().Where(e => e.Name == S + "v" || e.Name == S + "is").Remove();
        c.SetAttributeValue("t", "inlineStr");
        c.AddFirst(own);
        return true;
    }
    /// 还没有这一格时，它的样子跟着整行、整列
    static int Blank(Tab t, int row, int col) {
        XElement r;
        if (t.Rows.TryGetValue(row, out r) && r.Attribute("s") != null && Regex.IsMatch((string)r.Attribute("customFormat") ?? "", "^(1|true)$")) return (int)r.Attribute("s");
        var c = t.Doc.Root.Elements(S + "cols").Elements(S + "col").FirstOrDefault(x => (int)x.Attribute("min") <= col && (int)x.Attribute("max") >= col);
        return c == null ? 0 : (int?)c.Attribute("style") ?? 0;
    }
    /// 照着一种样式换颜色、加粗，别的（边框、对齐、数字的显示）都留着。返回新的编号，没变就是原来的
    int Paint(int like, Skin k) {
        string key = like + "|" + (k.Fill ?? "-") + "|" + (k.Ink ?? "-") + "|" + k.Bold;
        int had;
        if (dressed.TryGetValue(key, out had)) return had;
        var forms = Forms;
        var x = new XElement(forms.Elements(S + "xf").ElementAtOrDefault(like) ?? new XElement(S + "xf", new XAttribute("numFmtId", 0)));
        int fill = (int?)x.Attribute("fillId") ?? 0, font = (int?)x.Attribute("fontId") ?? 0, fill2 = fill, font2 = font;
        if (k.Fill != null) fill2 = k.Fill.Length == 0 ? 0 : Keep("fills", new XElement(S + "fill", new XElement(S + "patternFill", new XAttribute("patternType", "solid"), new XElement(S + "fgColor", new XAttribute("rgb", "FF" + k.Fill)), new XElement(S + "bgColor", new XAttribute("indexed", 64)))));
        if (k.Ink != null || k.Bold != null) {
            var f = new XElement(styles.Root.Element(S + "fonts").Elements(S + "font").ElementAtOrDefault(font) ?? new XElement(S + "font"));
            Dip(f, k);
            font2 = Keep("fonts", f);
        }
        if (fill2 == fill && font2 == font) return dressed[key] = like;
        if (fill2 != fill) { x.SetAttributeValue("fillId", fill2); x.SetAttributeValue("applyFill", 1); }
        if (font2 != font) { x.SetAttributeValue("fontId", font2); x.SetAttributeValue("applyFont", 1); }
        forms.Add(x);
        int n = forms.Elements(S + "xf").Count();
        forms.SetAttributeValue("count", n);
        looks.Add(like >= 0 && like < looks.Count ? looks[like] : "");
        return dressed[key] = n - 1;
    }
    /// 有一模一样的就用原来的，没有才加一个
    int Keep(string box, XElement x) {
        var all = styles.Root.Element(S + box);
        if (box == "fills") while (all.Elements().Count() < 2) all.Add(new XElement(S + "fill", new XElement(S + "patternFill", new XAttribute("patternType", all.HasElements ? "gray125" : "none")))); // 前两个是 Excel 自己留着用的
        int at = all.Elements(x.Name).ToList().FindIndex(y => XNode.DeepEquals(x, y));
        if (at >= 0) return at;
        all.Add(x);
        int n = all.Elements(x.Name).Count();
        all.SetAttributeValue("count", n);
        return n - 1;
    }
    static readonly string[] early = { "b", "i", "strike", "condense", "extend", "outline", "shadow", "u", "vertAlign", "sz" }; // 颜色要排在这几样后面
    static void Dip(XElement f, Skin k) {
        if (k.Bold != null) { f.Elements(S + "b").Remove(); if (k.Bold == true) f.AddFirst(new XElement(S + "b")); }
        if (k.Ink == null) return;
        f.Elements(S + "color").Remove();
        if (k.Ink.Length == 0) return;
        var ink = new XElement(S + "color", new XAttribute("rgb", "FF" + k.Ink));
        var at = f.Elements().LastOrDefault(e => early.Contains(e.Name.LocalName));
        if (at != null) at.AddAfterSelf(ink); else f.AddFirst(ink);
    }

    // ---- 读颜色 ----
    readonly Dictionary<int, string> seen = new Dictionary<int, string>();
    List<string> theme; // 主题里的十二种颜色
    /// 一种样式的底色、字色、加粗，写成改动里的那种说法。平常的就是空的
    string Shade(int id) {
        string s;
        if (seen.TryGetValue(id, out s)) return s;
        s = "";
        var x = styles == null ? null : Forms.Elements(S + "xf").ElementAtOrDefault(id);
        if (x != null) {
            var fill = styles.Root.Elements(S + "fills").Elements(S + "fill").ElementAtOrDefault((int?)x.Attribute("fillId") ?? 0);
            var font = styles.Root.Elements(S + "fonts").Elements(S + "font").ElementAtOrDefault((int?)x.Attribute("fontId") ?? 0);
            var solid = fill == null ? null : fill.Element(S + "patternFill");
            string back = solid != null && (string)solid.Attribute("patternType") == "solid" ? Color(solid.Element(S + "fgColor")) : "", ink = font == null ? "" : Color(font.Element(S + "color"));
            var bold = font == null ? null : font.Element(S + "b");
            s = (back.Length > 0 ? "\t底色 " + back : "") + (ink.Length > 0 && ink != "000000" ? "\t字色 " + ink : "") + (bold != null && !Regex.IsMatch((string)bold.Attribute("val") ?? "1", "^(0|false)$") ? "\t加粗" : "");
        }
        return seen[id] = s;
    }
    static readonly string[] basic = { "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF" };
    string Color(XElement e) {
        if (e == null) return "";
        string rgb = (string)e.Attribute("rgb");
        int? of = (int?)e.Attribute("theme"), old = (int?)e.Attribute("indexed");
        if (rgb != null && rgb.Length >= 6) return rgb.Substring(rgb.Length - 6).ToUpperInvariant();
        if (old != null) return old < 16 ? basic[old.Value % 8] : "";
        if (of == null) return "";
        if (theme == null) {
            var part = pack.To(main, "theme").Select(p => p.Value).FirstOrDefault(pack.Has);
            theme = part == null ? new List<string>() : pack.Xml(part).Descendants().Where(d => d.Name.LocalName == "clrScheme").Take(1).Elements().Select(d => d.Elements().Select(c => (string)c.Attribute("lastClr") ?? (string)c.Attribute("val") ?? "").FirstOrDefault() ?? "").ToList();
        }
        int at = of < 4 ? of.Value ^ 1 : of.Value; // 前四个在两处的先后是反的
        if (at >= theme.Count || !Regex.IsMatch(theme[at], "^[0-9A-Fa-f]{6}$")) return "";
        double tint = (double?)e.Attribute("tint") ?? 0; // 调浅、调深，算个差不多
        return string.Join("", Enumerable.Range(0, 3).Select(i => { double v = Convert.ToInt32(theme[at].Substring(i * 2, 2), 16); return ((int)Math.Round(tint > 0 ? v + (255 - v) * tint : v * (1 + tint))).ToString("X2"); }));
    }
    /// 哪些格子有颜色、加粗。挨着的、一样的合成一片
    string Dyed(Tab t) {
        var done = new List<KeyValuePair<int[], string>>();
        var open = new Dictionary<string, int[]>(); // 上一行到这里还能往下接的
        int last = 0;
        foreach (var r in t.Rows.OrderBy(r => r.Key)) {
            var row = new List<KeyValuePair<int[], string>>();
            foreach (var c in r.Value.Elements(S + "c")) {
                string s = Shade((int?)c.Attribute("s") ?? 0);
                int col = Area((string)c.Attribute("r"))[0];
                if (s.Length == 0) continue;
                if (row.Count > 0 && row[row.Count - 1].Value == s && row[row.Count - 1].Key[2] == col - 1) row[row.Count - 1].Key[2] = col;
                else row.Add(new KeyValuePair<int[], string>(new[] { col, r.Key, col, r.Key }, s));
            }
            var next = new Dictionary<string, int[]>();
            foreach (var x in row) {
                string key = x.Key[0] + ":" + x.Key[2] + x.Value;
                int[] up;
                if (last == r.Key - 1 && open.TryGetValue(key, out up)) { up[3] = r.Key; next[key] = up; } else { done.Add(x); next[key] = x.Key; }
            }
            open = next;
            last = r.Key;
            if (done.Count > 200) break;
        }
        return done.Count == 0 ? "" : "（有颜色、加粗的格子，没列的就是平常的样子）\n" + string.Join("", done.Take(200).Select(x => Cell.Col(x.Key[0]) + x.Key[1] + (x.Key[0] == x.Key[2] && x.Key[1] == x.Key[3] ? "" : ":" + Cell.Col(x.Key[2]) + x.Key[3]) + x.Value + "\n")) + (done.Count > 200 ? "（后面还有，太多没写）\n" : "");
    }

    // ---- “表格”的表头 ----
    /// 这一格是不是某个“表格”的表头。表头的字在两处都写着，要一起改，不然 Excel 会说文件坏了
    XElement Header(Tab t, int row, int col) {
        foreach (var at in pack.To(t.Part, "table")) {
            var x = Table(at.Value);
            if (x == null || (string)x.Root.Attribute("headerRowCount") == "0") continue;
            var a = Area((string)x.Root.Attribute("ref"));
            if (row == a[1] && col >= a[0] && col <= a[2]) return x.Root.Elements(S + "tableColumns").Elements(S + "tableColumn").ElementAtOrDefault(col - a[0]);
        }
        return null;
    }
    readonly Dictionary<string, XDocument> tables = new Dictionary<string, XDocument>();
    XDocument Table(string part) { XDocument x; if (!tables.TryGetValue(part, out x)) tables[part] = x = pack.Xml(part); return x; }
    static void Rename(Tab t, XElement head, string say) {
        string name = say.Replace("\n", "_x000a_");
        if (name.Length == 0 || head.Parent.Elements().Any(h => h != head && string.Equals((string)h.Attribute("name"), name, StringComparison.OrdinalIgnoreCase))) throw new UserError("“" + t.Name + "”的表头不能空着，也不能重名，原文件没有动");
        head.SetAttributeValue("name", Pack.Clean(name));
    }

    // ---- 收尾 ----
    /// 加一张空表
    void Add(string name) {
        name = Title(name, tabs.Select(o => o.Name));
        int n = 1;
        while (pack.Has("xl/worksheets/sheet" + n + ".xml")) n++;
        string part = "xl/worksheets/sheet" + n + ".xml";
        var t = new Tab { Name = name, Part = part, Doc = new XDocument(new XElement(S + "worksheet", new XElement(S + "sheetData"))) };
        string id = pack.Join(main, "worksheet", part, t.Doc.Root, Kind + "worksheet+xml");
        var all = book.Root.Element(S + "sheets");
        int no = all.Elements(S + "sheet").Select(s => (int)s.Attribute("sheetId")).DefaultIfEmpty(0).Max() + 1;
        all.Add(new XElement(S + "sheet", new XAttribute("name", name), new XAttribute("sheetId", no), new XAttribute(Pack.R + "id", id)));
        tabs.Add(t);
    }
    /// 表的名字：不能有这几个符号，不能太长，不能重
    static string Title(string s, IEnumerable<string> used) {
        s = Regex.Replace(Pack.Clean(s), @"[\[\]:*?/\\]", " ").Trim().Trim('\'');
        if (s.Length > 28) s = s.Substring(0, 28);
        if (s.Length == 0) s = "新表";
        string to = s;
        for (int i = 2; used.Contains(to, StringComparer.OrdinalIgnoreCase); i++) to = s + " " + i;
        return to;
    }
    void Settle() {
        foreach (var t in tabs) {
            Whole(t);
            // 算好的旧结果去掉：数字改了，留着就是错的。打开时 Excel 会重新算
            if (moved) foreach (var c in t.Data.Descendants(S + "c").Where(c => c.Element(S + "f") != null).ToList()) { c.Elements(S + "v").Remove(); c.Attributes("t").Remove(); }
            pack.Put(t.Part, t.Doc);
        }
        foreach (var x in tables) if (x.Value != null) pack.Put(x.Key, x.Value);
        if (styles != null) pack.Put(stylePart, styles);
        if (!moved) { pack.Put(main, book); return; }
        foreach (var x in pack.To(main, "calcChain")) pack.Cut(main, x.Value); // 计算的先后，Excel 会自己重写
        var calc = book.Root.Element(S + "calcPr");
        if (calc == null) {
            calc = new XElement(S + "calcPr");
            var before = book.Root.Elements().LastOrDefault(e => new[] { "sheets", "functionGroups", "externalReferences", "definedNames" }.Contains(e.Name.LocalName));
            before.AddAfterSelf(calc);
        }
        calc.SetAttributeValue("fullCalcOnLoad", 1);
        pack.Put(main, book);
    }
    static readonly Regex refs = new Regex(@"""[^""]*""|'[^']*'(?=!)|(?<![\w.$])(\$?)([A-Za-z]{1,3})(\$?)(\d{1,7})(?![\w(.!])");
    /// 往下拖出来的一串公式，只有第一格写着原文，别的都说“和它一样”。存之前看一眼，没有丢了原文的
    static void Whole(Tab t) {
        var all = t.Data.Descendants(S + "f").Where(f => (string)f.Attribute("t") == "shared").ToList();
        foreach (var g in all.GroupBy(f => (string)f.Attribute("si"))) {
            if (g.Any(f => f.Value.Length > 0)) continue;
            throw new UserError("“" + t.Name + "”里有一串公式对不上了，原文件没有动");
        }
    }
    /// 要改的正好是第一格：先替后面的各写各的
    static void Spell(Tab t, XElement first) {
        var f = first.Element(S + "f");
        if (f == null || (string)f.Attribute("t") != "shared" || f.Value.Length == 0) return;
        var from = Area((string)first.Attribute("r"));
        string si = (string)f.Attribute("si");
        foreach (var x in t.Data.Descendants(S + "f").Where(y => y != f && (string)y.Attribute("t") == "shared" && (string)y.Attribute("si") == si && y.Value.Length == 0).ToList()) {
            var at = Area((string)x.Parent.Attribute("r"));
            if (whole.IsMatch(f.Value)) throw new UserError("“" + t.Name + "!" + (string)first.Attribute("r") + "”的公式和后面一片是连着的，没法单独改，原文件没有动");
            x.ReplaceWith(new XElement(S + "f", Shift(f.Value, at[1] - from[1], at[0] - from[0])));
        }
    }
    static readonly Regex whole = new Regex(@"(?<![\w$])\$?[A-Za-z]{1,3}:\$?[A-Za-z]{1,3}(?![\w(])|(?<![\w$:])\$?\d+:\$?\d+(?!\w)"); // A:A、1:1 这样整列整行的
    /// 公式挪了几行几列，里面没有锁住的位置跟着挪
    public static string Shift(string formula, int down, int right) {
        return refs.Replace(formula, m => {
            if (!m.Groups[2].Success) return m.Value;
            int col = Cell.Col(m.Groups[2].Value) + (m.Groups[1].Value == "$" ? 0 : right), row = int.Parse(m.Groups[4].Value) + (m.Groups[3].Value == "$" ? 0 : down);
            if (Cell.Col(m.Groups[2].Value) > Cols) return m.Value; // 是名字，不是位置
            return col < 1 || row < 1 || col > Cols || row > Rows ? "#REF!" : m.Groups[1].Value + Cell.Col(col) + m.Groups[3].Value + row;
        });
    }

    // ---- 从头写一份 ----
    /// 逗号隔开的一张张表，每张前面可以有一行“== 名字 ==”
    public static List<KeyValuePair<string, List<List<string>>>> Sheets(string text) {
        var all = new List<KeyValuePair<string, List<List<string>>>>();
        List<List<string>> now = null;
        text = text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF');
        for (int i = 0; i < text.Length;) {
            int end = text.IndexOf('\n', i);
            string line = (end < 0 ? text.Substring(i) : text.Substring(i, end - i)).Trim();
            var m = Regex.Match(line, @"^==+\s*(?:工作表[:：]\s*)?(.+?)\s*==+$");
            if (m.Success) { all.Add(new KeyValuePair<string, List<List<string>>>(Title(m.Groups[1].Value, all.Select(x => x.Key)), now = new List<List<string>>())); i = end < 0 ? text.Length : end + 1; continue; }
            if (line.Length == 0 && (now == null || now.Count == 0) || line.StartsWith("```")) { i = end < 0 ? text.Length : end + 1; continue; }
            if (now == null) all.Add(new KeyValuePair<string, List<List<string>>>("Sheet1", now = new List<List<string>>()));
            // 一行：引号里的逗号和换行都是内容
            var row = new List<string>();
            var s = new StringBuilder();
            bool quoted = false, over = false;
            while (!over) {
                char c = i < text.Length ? text[i] : '\0';
                if (i >= text.Length) over = true;
                else if (quoted) { if (c != '"') s.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { s.Append('"'); i++; } else quoted = false; }
                else if (c == '"' && s.ToString().Trim().Length == 0) { s.Clear(); quoted = true; }
                else if (c == ',') { row.Add(s.ToString()); s.Clear(); }
                else if (c == '\n') over = true;
                else s.Append(c);
                i++;
            }
            row.Add(s.ToString());
            now.Add(row);
        }
        foreach (var x in all) while (x.Value.Count > 0 && x.Value.Last().All(c => c.Trim().Length == 0)) x.Value.RemoveAt(x.Value.Count - 1);
        return all;
    }
    public static void Create(string text, string to) {
        var lines = text.Replace("\r", "").Split('\n').ToLookup(s => Regex.IsMatch(s, @"^\s*样子\s*\t"));
        if (lines[true].Any()) { // 先做好，再上颜色
            Create(string.Join("\n", lines[false]), to);
            bool one = new Xlsx(to).tabs.Count == 1; // 只有一张表，名字写错了也是它
            Change(to, string.Join("\n", lines[true].Select(s => one ? Regex.Replace(s, @"\t[^\t]*[!！]", "\t") : s)), to);
            return;
        }
        var all = Sheets(text);
        if (all.Count == 0) throw new UserError("助手写的表是空的");
        const string main = "xl/workbook.xml";
        var p = Pack.New(main, Kind + "sheet.main+xml");
        var list = new XElement(S + "sheets");
        // 0 平常，1 表头，2 长文字自动换行，后面用到了哪种显示数字的办法，就加一个
        var forms = new List<string>();
        for (int i = 0; i < all.Count; i++) {
            var rows = all[i].Value;
            int wide = rows.Count == 0 ? 0 : rows.Max(r => r.Count);
            if (rows.Count > Rows || wide > Cols) throw new UserError("表太大了，Excel 放不下");
            var data = new XElement(S + "sheetData");
            var size = new double[wide];
            for (int y = 0; y < rows.Count; y++) {
                var row = new XElement(S + "row", new XAttribute("r", y + 1));
                for (int x = 0; x < rows[y].Count; x++) {
                    string say = rows[y][x];
                    var v = y == 0 ? new Cell { Is = say.Trim().Length == 0 ? Cell.Sort.Empty : Cell.Sort.Text, Text = say.Trim() } : Cell.Of(say);
                    int long1 = v.Is == Cell.Sort.Formula ? 10 : Docx.Wide(say);
                    size[x] = Math.Max(size[x], Math.Min(50, long1 + 2));
                    if (v.Is == Cell.Sort.Empty && y > 0) continue;
                    var c = new XElement(S + "c", new XAttribute("r", Cell.Col(x + 1) + (y + 1)));
                    if (v.Look.Length > 0 && !forms.Contains(v.Look)) forms.Add(v.Look);
                    int form = y == 0 ? 1 : v.Look.Length > 0 ? 3 + forms.IndexOf(v.Look) : v.Is == Cell.Sort.Text && (long1 > 48 || say.Contains("\n")) ? 2 : 0;
                    if (form > 0) c.SetAttributeValue("s", form);
                    Write(c, new Cell { Is = v.Is, Text = v.Text }, null);
                    row.Add(c);
                }
                data.Add(row);
            }
            var sheet = new XElement(S + "worksheet",
                new XElement(S + "sheetViews", new XElement(S + "sheetView", i == 0 ? new XAttribute("tabSelected", 1) : null, new XAttribute("workbookViewId", 0),
                    rows.Count > 1 ? new XElement(S + "pane", new XAttribute("ySplit", 1), new XAttribute("topLeftCell", "A2"), new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")) : null)), // 表头不跟着滚
                wide > 0 ? new XElement(S + "cols", size.Select((w, k) => new XElement(S + "col", new XAttribute("min", k + 1), new XAttribute("max", k + 1), new XAttribute("width", Math.Max(9, w)), new XAttribute("customWidth", 1)))) : null,
                data);
            string id = p.Join(main, "worksheet", "xl/worksheets/sheet" + (i + 1) + ".xml", sheet, Kind + "worksheet+xml");
            list.Add(new XElement(S + "sheet", new XAttribute("name", all[i].Key), new XAttribute("sheetId", i + 1), new XAttribute(Pack.R + "id", id)));
        }
        p.Join(main, "styles", "xl/styles.xml", Styles(forms), Kind + "styles+xml");
        p.Put(main, new XElement(S + "workbook", new XAttribute(XNamespace.Xmlns + "r", Pack.R), new XElement(S + "bookViews", new XElement(S + "workbookView")), list, new XElement(S + "calcPr", new XAttribute("fullCalcOnLoad", 1))));
        p.Save(to);
    }
    static XElement Styles(List<string> forms) {
        Func<string, object, XAttribute> a = (n, v) => new XAttribute(n, v);
        Func<string, object, XElement> val = (n, v) => new XElement(S + n, new XAttribute("val", v));
        Func<bool, XElement> font = bold => new XElement(S + "font", bold ? new XElement(S + "b") : null, val("sz", 11), val("name", "等线"), val("family", 2), val("charset", 134));
        Func<int, int, int, XElement, XElement> xf = (num, f, fill, more) => new XElement(S + "xf", a("numFmtId", num), a("fontId", f), a("fillId", fill), a("borderId", 0), a("xfId", 0),
            num > 0 ? a("applyNumberFormat", 1) : null, f > 0 ? a("applyFont", 1) : null, fill > 0 ? a("applyFill", 1) : null, more != null ? a("applyAlignment", 1) : null, more);
        var own = forms.Where(f => !known.ContainsValue(f)).ToList();
        Func<string, int> id = f => own.Contains(f) ? 176 + own.IndexOf(f) : known.First(k => k.Value == f).Key;
        var top = new XElement(S + "alignment", a("vertical", "top"), a("wrapText", 1));
        var all = new[] { xf(0, 0, 0, null), xf(0, 1, 2, null), xf(0, 0, 0, top) }.Concat(forms.Select(f => xf(id(f), 0, 0, null))).ToList();
        return new XElement(S + "styleSheet",
            own.Count == 0 ? null : new XElement(S + "numFmts", a("count", own.Count), own.Select(f => new XElement(S + "numFmt", a("numFmtId", id(f)), a("formatCode", f)))),
            new XElement(S + "fonts", a("count", 2), font(false), font(true)),
            new XElement(S + "fills", a("count", 3), new XElement(S + "fill", new XElement(S + "patternFill", a("patternType", "none"))), new XElement(S + "fill", new XElement(S + "patternFill", a("patternType", "gray125"))),
                new XElement(S + "fill", new XElement(S + "patternFill", a("patternType", "solid"), new XElement(S + "fgColor", a("rgb", "FFF2F3F5")), new XElement(S + "bgColor", a("indexed", 64))))),
            new XElement(S + "borders", a("count", 1), new XElement(S + "border", new XElement(S + "left"), new XElement(S + "right"), new XElement(S + "top"), new XElement(S + "bottom"), new XElement(S + "diagonal"))),
            new XElement(S + "cellStyleXfs", a("count", 1), new XElement(S + "xf", a("numFmtId", 0), a("fontId", 0), a("fillId", 0), a("borderId", 0))),
            new XElement(S + "cellXfs", a("count", all.Count), all),
            new XElement(S + "cellStyles", a("count", 1), new XElement(S + "cellStyle", a("name", "Normal"), a("xfId", 0), a("builtinId", 0))));
    }
}
