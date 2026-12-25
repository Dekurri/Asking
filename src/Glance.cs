// 有的助手没有读文件的工具，看个文件也是跑命令。这里认出“只是看看”的命令，按读文件算；有一点认不准，就还是命令，要用户点头。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

/// 一条只看不改的命令：看哪几个地方
class Glance {
    readonly List<string> places = new List<string>();
    bool digs, lists; // digs：要翻里面的内容找；lists：只看有哪些文件

    class Word { public string Text = ""; public bool Bare; } // Bare：没加引号
    /// 一个命令能带的：哪几栏是路径，哪几栏后面跟一个值，哪几个只是开关。没列出来的一概不认
    class Tool {
        public readonly HashSet<string> Paths, Values, Flags;
        public Tool(string paths, string values, string flags, bool exact = false) { Paths = Set(paths, exact); Values = Set(exact ? values : values + " erroraction", exact); Flags = Set(flags, exact); }
        static HashSet<string> Set(string s, bool exact) { return new HashSet<string>(s.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), exact ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase); }
    }
    static readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
        { "gc", "get-content" }, { "cat", "get-content" }, { "type", "get-content" }, { "gci", "get-childitem" }, { "ls", "get-childitem" }, { "dir", "get-childitem" }, { "sls", "select-string" },
        { "gi", "get-item" }, { "ipcsv", "import-csv" }, { "pwd", "get-location" }, { "gl", "get-location" }, { "rg.exe", "rg" },
        { "select", "select-object" }, { "sort", "sort-object" }, { "measure", "measure-object" }, { "ft", "format-table" }, { "fl", "format-list" }, { "where", "where-object" }, { "?", "where-object" }, { "group", "group-object" }
    };
    static readonly Dictionary<string, Tool> looks = new Dictionary<string, Tool>(StringComparer.OrdinalIgnoreCase) {
        { "get-content", new Tool("path literalpath", "totalcount head first tail last encoding readcount", "raw force") },
        { "get-childitem", new Tool("path literalpath", "filter include exclude depth", "recurse force file directory name hidden") },
        { "select-string", new Tool("path literalpath", "pattern context encoding include exclude", "simplematch casesensitive list quiet allmatches notmatch") },
        { "import-csv", new Tool("path literalpath", "delimiter encoding header", "") },
        { "test-path", new Tool("path literalpath", "pathtype", "") }, { "get-item", new Tool("path literalpath", "", "force") }, { "resolve-path", new Tool("path literalpath", "", "") }, { "get-location", new Tool("", "", "") },
        { "rg", new Tool("", "-g --glob --iglob -t --type -T --type-not -e --regexp -m --max-count --max-depth -A -B -C --context --after-context --before-context --sort --color --encoding",
            "-n -i -S -F -l -c -w -s -v -o -u -uu -H -N -I -U -nH -ni -in -nS -Sn -nF -Fn -il -li -niF -nSF --files --hidden --no-ignore --line-number --no-line-number --ignore-case --smart-case --case-sensitive --fixed-strings --files-with-matches --count --word-regexp --no-heading --heading --with-filename --no-filename --only-matching --multiline --no-messages", true) } // 大小写不能混：-F 是照字面找，-f 是去读一个文件
    };
    /// 接在后面的：只是挑一挑、排一排前面看到的
    static readonly Dictionary<string, Tool> sifts = new Dictionary<string, Tool>(StringComparer.OrdinalIgnoreCase) {
        { "select-object", new Tool("", "first last skip skiplast property expandproperty index", "unique") }, { "sort-object", new Tool("", "property", "descending unique casesensitive") },
        { "measure-object", new Tool("", "property", "line word character sum average maximum minimum") }, { "group-object", new Tool("", "property", "noelement") },
        { "format-table", new Tool("", "property", "autosize wrap hidetableheaders") }, { "format-list", new Tool("", "property", "") }, { "out-string", new Tool("", "width", "stream") },
        { "convertfrom-csv", new Tool("", "delimiter header", "") }, { "convertfrom-json", new Tool("", "depth", "") }, { "where-object", new Tool("", "property value", "eq ne gt lt ge le like notlike match notmatch contains notcontains") }
    };
    // 开头先把输出改成 UTF-8，不算做事
    static readonly Regex utf8 = new Regex(@"(?i)^\s*(\$OutputEncoding\s*=\s*)?\[(System\.)?Console\]::OutputEncoding\s*=\s*(\[(System\.)?Text\.Encoding\]::UTF8|\[(System\.)?Text\.UTF8Encoding\]::new\((\$false)?\))\s*[;\r\n]");

    /// 换成“读这几个地方”的说法。不是只看看的，就是 null。at：命令在哪个文件夹里跑
    public static Dictionary<string, object> Of(string command, string at) {
        var g = new Glance();
        var all = Split(utf8.Replace(command, ""));
        if (all == null || all.Count == 0 || !all.All(g.Read)) return null;
        var to = new ArrayList();
        foreach (string p in g.places) {
            string full = p == "." ? at : Regex.IsMatch(p, @"^([A-Za-z]:|\\)") ? p : at.TrimEnd('\\', '/') + "\\" + p;
            to.Add(Json.Map("path", full));
        }
        return Json.Map("kind", g.digs || g.lists ? "search" : "read", "title", "", "rawInput", g.digs ? Json.Map("pattern", "*") : Json.Map("look", true), "locations", to);
    }

    // ---- 拆开 ----
    /// 几句命令，每句几段（用 | 接着），每段几个词。同一串字，不同的命令行读法不一样，所以引号里外都只认最没有歧义的写法
    static List<List<List<Word>>> Split(string s) {
        var all = new List<List<List<Word>>>();
        var line = new List<List<Word>>();
        var part = new List<Word>();
        s = s.Trim() + "\n";
        for (int i = 0; i < s.Length;) {
            char c = s[i];
            if (c == ' ' || c == '\t' || c == '\r') { i++; continue; }
            if (c == ',') { if (part.Count == 0) return null; i++; continue; } // 一次写了几个
            if (c == '|' || c == ';' || c == '\n') {
                bool more = c == '|';
                if (part.Count > 0) line.Add(part); else if (more || line.Count > 0) return null;
                part = new List<Word>();
                if (!more && line.Count > 0) { all.Add(line); line = new List<List<Word>>(); }
                i++;
                continue;
            }
            bool quoted = c == '\'' || c == '"';
            int from = quoted ? i + 1 : i, to = from;
            while (quoted ? s[to] != c : Bare(s[to])) { if (quoted && !Plain(s[to], c)) return null; to++; }
            if (quoted) i = to + 1; else i = to;
            if (to == from && !quoted || i < s.Length && " \t\r\n,;|".IndexOf(s[i]) < 0) return null;
            part.Add(new Word { Text = s.Substring(from, to - from), Bare = !quoted });
        }
        return line.Count > 0 || part.Count > 0 ? null : all;
    }
    static bool Bare(char c) { return char.IsLetterOrDigit(c) || "_-.\\/:*?+~".IndexOf(c) >= 0; }
    /// 引号里能有的。弯引号在 PowerShell 里也是引号，会提前结束
    static bool Plain(char c, char quote) { return !char.IsControl(c) && "\"'&<>^%`=\u2018\u2019\u201a\u201b\u201c\u201d\u201e".IndexOf(c) < 0 && (c != '$' || quote == '\'') && c != '\u2028' && c != '\u2029'; }

    // ---- 看懂 ----
    static string Name(Word w) { string full; return !w.Bare ? "" : names.TryGetValue(w.Text, out full) ? full : w.Text.ToLowerInvariant(); }
    bool Read(List<List<Word>> line) {
        for (int i = 0; i < line.Count; i++) {
            string name = Name(line[i][0]);
            Tool t;
            var rest = line[i].Skip(1).ToList();
            if (looks.TryGetValue(name, out t) && (i == 0 || name == "get-content" || name == "select-string")) { if (!Look(name, t, rest, i > 0)) return false; }
            else if (i == 0 || !sifts.TryGetValue(name, out t) || !Take(t, rest, null, null)) return false;
        }
        return true;
    }
    /// 一个个看过去：放路径的、放值的、开关，剩下的放进 loose。有不认识的就不行
    static bool Take(Tool t, List<Word> words, List<Word> found, List<Word> loose, List<string> used = null) {
        for (int i = 0; i < words.Count; i++) {
            var w = words[i];
            if (!w.Bare || w.Text[0] != '-') { if (loose != null) loose.Add(w); continue; }
            string key = w.Text.StartsWith("--") || t.Flags.Contains(w.Text) || t.Values.Contains(w.Text) ? w.Text : w.Text.Substring(1);
            if (t.Flags.Contains(key)) { if (used != null) used.Add(key); continue; }
            bool path = t.Paths.Contains(key);
            if (!path && !t.Values.Contains(key) || i + 1 >= words.Count || words[i + 1].Bare && words[i + 1].Text[0] == '-') return false;
            if (used != null) used.Add(key);
            i++;
            if (path) found.Add(new Word { Text = words[i].Text, Bare = key.ToLowerInvariant() != "literalpath" }); // 这里的 Bare：里面的 * 算不算通配
        }
        return true;
    }
    bool Look(string name, Tool t, List<Word> words, bool piped) {
        var found = new List<Word>();
        var loose = new List<Word>();
        var used = new List<string>();
        if (name == "rg" && words.Any(w => !w.Bare && w.Text.StartsWith("-"))) return false; // 加了引号，它也当成开关，里面有能运行别的程序的
        if (!Take(t, words, found, loose, used)) return false;
        bool files = name == "rg" && used.Contains("--files"), search = name == "select-string" || name == "rg" && !files;
        if (search && !used.Any(k => Regex.IsMatch(k, "(?i)^(pattern|-e|--regexp)$"))) { if (loose.Count == 0) return false; loose.RemoveAt(0); } // 头一个是要找的字
        if (name == "get-childitem" && loose.Count > 1) loose.RemoveAll(w => w != loose[0] && w.Text.IndexOf('*') >= 0); // 第二个是要哪种文件
        found.AddRange(loose.Select(w => new Word { Text = w.Text, Bare = true }));
        bool here = name == "get-childitem" || name == "rg" || name == "get-location";
        if (found.Count == 0) { if (!here && !piped) return false; if (here) places.Add("."); }
        bool open = name == "get-content" || name == "import-csv";
        if (search || piped && open) digs = true; else if (!open) lists = true;
        return found.All(w => Place(w.Text, w.Bare, open));
    }
    /// 看的是哪里。写了通配的，算它在的那个文件夹
    bool Place(string p, bool wild, bool open) {
        if (p.StartsWith("/")) return false; // dir /s 这种是开关，不是路径
        p = p.Replace('/', '\\');
        if (p.Length == 0 || p.Contains("..") || p[0] == '~' || p.StartsWith("\\\\?") || p.StartsWith("\\\\.")) return false;
        int colon = p.LastIndexOf(':');
        if (colon >= 0 && (colon != 1 || !(p[0] >= 'a' && p[0] <= 'z' || p[0] >= 'A' && p[0] <= 'Z') || p.Length < 3 || p[2] != '\\')) return false; // Env: 这些不是文件夹
        int star = p.IndexOfAny(wild ? new[] { '*', '?', '[' } : new[] { '*', '?' });
        if (star >= 0) {
            int cut = p.LastIndexOf('\\', star);
            if (!wild || p.IndexOf('\\', star) >= 0) return false;
            p = cut < 0 ? "." : p.Substring(0, cut + 1);
            if (open) digs = true;
        }
        places.Add(p);
        return true;
    }
}
