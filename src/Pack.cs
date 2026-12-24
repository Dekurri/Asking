// Word、Excel 和 PPT 文件其实是压缩包，里面一份份 XML。打开、改几份、原样装回去。
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

class Pack {
    const long Most = 200000000; // 拆开以后一共最多多大
    public static readonly XNamespace Types = "http://schemas.openxmlformats.org/package/2006/content-types", Links = "http://schemas.openxmlformats.org/package/2006/relationships",
        R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public const string Rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    readonly List<string> order = new List<string>();
    readonly Dictionary<string, byte[]> parts = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    public static Pack Open(string path) {
        var p = new Pack();
        string name = "“" + Path.GetFileName(path) + "”";
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            var top = new byte[4];
            int n = f.Read(top, 0, 4);
            if (n == 4 && top[0] == 0xD0 && top[1] == 0xCF) throw new UserError(name + "加了密码，或者是改了后缀的老格式，读不了。先在 " + App(path) + " 里去掉密码，另存一份。");
            if (n < 4 || top[0] != 'P' || top[1] != 'K') throw new UserError(name + "不是真的 " + App(path) + " 文件，读不了。");
            f.Position = 0;
            try {
                using (var z = new ZipArchive(f, ZipArchiveMode.Read)) {
                    long all = 0;
                    foreach (var e in z.Entries.Where(e => e.Name.Length > 0)) {
                        if ((all += e.Length) > Most) throw new UserError(name + "太大了，读不了。");
                        using (var from = e.Open()) p.Put(e.FullName.Replace('\\', '/').TrimStart('/'), All(from, e.Length));
                    }
                }
            }
            catch (InvalidDataException) { throw new UserError(name + "坏了，打不开。"); }
        }
        return p;
    }
    static string App(string path) { return Office.End(path) == ".pptx" ? "PowerPoint" : Office.Call(path); }
    /// 不信它自己写的大小：多出来的就是有问题
    static byte[] All(Stream from, long size) {
        var m = new MemoryStream();
        var b = new byte[81920];
        for (int n; (n = from.Read(b, 0, b.Length)) > 0;) {
            m.Write(b, 0, n);
            if (m.Length > size) throw new InvalidDataException();
        }
        return m.ToArray();
    }
    public void Save(string path) {
        using (var f = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (var z = new ZipArchive(f, ZipArchiveMode.Create))
            foreach (string n in order.OrderBy(n => n == "[Content_Types].xml" ? 0 : 1)) // 说明书要放在最前面
                using (var to = z.CreateEntry(n, CompressionLevel.Optimal).Open()) to.Write(parts[n], 0, parts[n].Length);
    }
    public bool Has(string part) { return parts.ContainsKey(part); }
    public byte[] Bytes(string part) { return parts[part]; }
    public void Put(string part, byte[] b) { if (!parts.ContainsKey(part)) order.Add(part); parts[part] = b; }
    public void Drop(string part) { order.RemoveAll(n => string.Equals(n, part, StringComparison.OrdinalIgnoreCase)); parts.Remove(part); }

    /// 读一份 XML。不认外面引来的东西
    public XDocument Xml(string part) {
        byte[] b;
        if (!parts.TryGetValue(part, out b)) return null;
        try {
            using (var r = XmlReader.Create(new MemoryStream(b), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null })) return XDocument.Load(r, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException) { throw new UserError("这个文件里面坏了，读不了。"); }
    }
    public void Put(string part, XDocument x) {
        var m = new MemoryStream();
        x.Declaration = new XDeclaration("1.0", "utf-8", "yes");
        using (var w = XmlWriter.Create(m, new XmlWriterSettings { Encoding = new UTF8Encoding(false), NewLineHandling = NewLineHandling.Entitize })) x.Save(w);
        Put(part, m.ToArray());
    }
    public void Put(string part, XElement x) { Put(part, new XDocument(x)); }

    // ---- 谁连着谁 ----
    /// 这一份的关系表在哪
    static string RelsOf(string part) { int at = part.LastIndexOf('/'); return part.Substring(0, at + 1) + "_rels/" + part.Substring(at + 1) + ".rels"; }
    /// 这一份连着的、某一种的几份：编号和在哪
    public List<KeyValuePair<string, string>> To(string part, string kind) {
        var x = Xml(RelsOf(part));
        return x == null ? new List<KeyValuePair<string, string>>() : x.Root.Elements(Links + "Relationship")
            .Where(r => ((string)r.Attribute("Type") ?? "").EndsWith("/" + kind) && (string)r.Attribute("TargetMode") != "External")
            .Select(r => new KeyValuePair<string, string>((string)r.Attribute("Id") ?? "", Join(part, (string)r.Attribute("Target") ?? ""))).ToList();
    }
    static string Join(string part, string to) {
        if (to.StartsWith("/")) return to.TrimStart('/');
        var at = part.Split('/').ToList();
        at.RemoveAt(at.Count - 1);
        foreach (string s in to.Split('/')) if (s == "..") { if (at.Count > 0) at.RemoveAt(at.Count - 1); } else if (s != "." && s.Length > 0) at.Add(s);
        return string.Join("/", at);
    }
    /// 正文是哪一份
    public string Main(string name) {
        var all = To("", "officeDocument");
        if (all.Count == 0 || !Has(all[0].Value)) throw new UserError("“" + name + "”里面缺东西，读不了。");
        return all[0].Value;
    }
    /// 加一份，连上，登记种类。返回编号
    public string Join(string part, string kind, string to, XElement x, string type) {
        Put(to, x);
        var types = Xml("[Content_Types].xml");
        types.Root.Add(new XElement(Types + "Override", new XAttribute("PartName", "/" + to), new XAttribute("ContentType", type)));
        Put("[Content_Types].xml", types);
        var rels = Xml(RelsOf(part)) ?? new XDocument(new XElement(Links + "Relationships"));
        var used = new HashSet<string>(rels.Root.Elements().Select(r => (string)r.Attribute("Id")));
        int n = 1;
        while (used.Contains("rId" + n)) n++;
        string up = part.Substring(0, part.LastIndexOf('/') + 1);
        rels.Root.Add(new XElement(Links + "Relationship", new XAttribute("Id", "rId" + n), new XAttribute("Type", Rel + kind), new XAttribute("Target", to.StartsWith(up) ? to.Substring(up.Length) : "/" + to)));
        Put(RelsOf(part), rels);
        return "rId" + n;
    }
    /// 去掉一份，也不再连着它
    public void Cut(string part, string to) {
        if (!Has(to)) return;
        Drop(to);
        var types = Xml("[Content_Types].xml");
        types.Root.Elements(Types + "Override").Where(o => string.Equals((string)o.Attribute("PartName"), "/" + to, StringComparison.OrdinalIgnoreCase)).Remove();
        Put("[Content_Types].xml", types);
        var rels = Xml(RelsOf(part));
        if (rels == null) return;
        rels.Root.Elements(Links + "Relationship").Where(r => (string)r.Attribute("TargetMode") != "External" && string.Equals(Join(part, (string)r.Attribute("Target") ?? ""), to, StringComparison.OrdinalIgnoreCase)).Remove();
        Put(RelsOf(part), rels);
    }
    /// 新建一个空包，只写好正文在哪
    public static Pack New(string main, string type) {
        var p = new Pack();
        p.Put("[Content_Types].xml", new XElement(Types + "Types",
            new XElement(Types + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(Types + "Default", new XAttribute("Extension", "xml"), new XAttribute("ContentType", "application/xml")),
            new XElement(Types + "Override", new XAttribute("PartName", "/" + main), new XAttribute("ContentType", type))));
        p.Put("_rels/.rels", new XElement(Links + "Relationships", new XElement(Links + "Relationship", new XAttribute("Id", "rId1"), new XAttribute("Type", Rel + "officeDocument"), new XAttribute("Target", main))));
        return p;
    }
    static readonly Regex bad = new Regex("[\\x00-\\x08\\x0B\\x0C\\x0E-\\x1F\\uFFFE\\uFFFF]|[\\uD800-\\uDBFF](?![\\uDC00-\\uDFFF])|(?<![\\uD800-\\uDBFF])[\\uDC00-\\uDFFF]");
    /// XML 里不能有的字去掉
    public static string Clean(string s) { return bad.Replace(s, ""); }
}
