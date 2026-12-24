// 把关：助手每次要动手都先来问，这里决定放不放行。动已有的文件之前先备份。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// 权限等级。Listed：只做勾上的，清单外的先拦下，做完再给用户点；Folder：工作区里放手做，别处先问
enum Rule { Listed, Folder }
enum Verdict { No, Ask, Yes }

/// 助手想做的一步
class Want : Json {
    public string Kind = "other", Title = "", Command = "", Folder = "", Odd = ""; // Folder：工作区，里面的文件只写名字；Odd：认不出来的那个地方，它原来怎么写的
    public List<string> Paths = new List<string>(); // 完整路径。认不出来的是空字符串，不会放行
    public string Why = "";                         // 动手前它自己说的那句：要干什么
    public bool Online, Digs;                       // Online：要上网；Digs：不只是看有哪些文件，还要翻里面的内容
    public string From = "", To = "";               // 要挪东西时，从哪到哪。说不清的是空的
    string link = "";                               // 它写的网址

    // 只写了文件名的，要名字对得上才算；写了完整路径的，不管叫什么都算。文件的内容里也会有路径，不能算
    static readonly Regex named = new Regex(@"(?i)^(target|absolute|file|source|destination|dest|new|old|directory|search)?_?(path|file|filepath|filename|uri)$"),
        body = new Regex(@"(?i)content|text|patch|diff|instruction|description|prompt|explanation|reason|string|query|pattern"),
        tool = new Regex(@"(?i)^(create|write|overwrite|edit|insert|replace|str_replace|append|view|read)$"), // 改文件的工具也管自己的动作叫 command
        rooted = new Regex(@"^(file:|[A-Za-z]:|\\|/|~)"),
        drops = new Regex(@"(?i)\b(delete|remove|unlink|rename|move)\b|删除|移动|改名"),
        moves = new Regex(@"(?i)\b(rename|move)\b|移动|改名"),
        source = new Regex(@"(?i)^(from|src|source|old|original)(_?(path|file|name|uri))*$"),
        target = new Regex(@"(?i)^(to|dst|dest|destination|new|target)(_?(path|file|name|uri))*$"),
        site = new Regex(@"(?i)^https?://"),
        lines = new Regex(@"(?<=\.\w{1,8})(:\d+([-:]\d+)*|#L\d+(-L?\d+)?)$"), // 看第几行到第几行，跟在文件名后面
        dig = new Regex(@"(?i)query|pattern|regex|glob|include|needle|^(paths|files)$|search_?(term|text|string)"),
        surf = new Regex(@"(?i)web[ _]?search|search_web|\b(search|searching|browse|browsing|google)\b.*\b(web|internet|online)\b|联网|上网|网页");
    public static Want Of(object call, string folder) {
        var w = new Want { Kind = Str(call, "kind").ToLowerInvariant(), Title = Str(call, "title"), Folder = folder };
        if (w.Kind.Length == 0) w.Kind = "other";
        var found = Each(call, "locations").Select(x => Str(x, "path"))
            .Concat(Each(call, "content").Where(x => Str(x, "type") == "diff").Select(x => Str(x, "path"))).ToList();
        w.Dig(Get(call, "rawInput"), "", found, 0);
        // 上网：明说的，写了网址的，说是在网上搜的。同时提到电脑上的文件，就不只是上网
        bool looks = w.Kind == "read" || w.Kind == "search", near = found.Any(x => x.Length > 0 && !site.IsMatch(x));
        w.Online = w.Kind == "fetch" || !near && (w.link.Length > 0 || found.Any(site.IsMatch) || looks && surf.IsMatch(w.Title));
        if (w.Online && looks) w.Kind = "fetch";
        var raw = Get(call, "rawInput") as Dictionary<string, object>;
        w.Digs = raw != null && raw.Count > 0 ? raw.Keys.Any(dig.IsMatch) : w.Kind == "search"; // 说不清的搜索，当成要翻内容
        foreach (string x in found.Where(x => x.Length > 0 && !(w.Kind == "fetch" && site.IsMatch(x)))) {
            string p = Gate.Full(looks ? lines.Replace(x, "") : x, folder) ?? ""; // 只有看的时候才去掉行号：写的时候，冒号后面是另一份内容
            if (p.Length == 0 && w.Odd.Length == 0) w.Odd = Short(x);
            if (!w.Paths.Contains(p, StringComparer.OrdinalIgnoreCase)) w.Paths.Add(p);
        }
        if (w.Command.Length > 0) w.Kind = "execute";
        else if (w.Kind == "other" && drops.IsMatch(w.Title)) w.Kind = moves.IsMatch(w.Title) ? "move" : "delete";
        if (w.Kind != "move") return w;
        w.From = Gate.Full(w.From, folder) ?? "";
        var rest = w.Paths.Where(p => p.Length > 0 && (w.To.Length == 0 || !p.EndsWith("\\" + w.To.Replace('/', '\\').TrimStart('\\'), StringComparison.OrdinalIgnoreCase) && !Gate.Same(p, Gate.Full(w.To, folder) ?? ""))).ToList();
        if (w.From.Length == 0 && rest.Count == 1) w.From = rest[0]; // 只说了新的叫什么，剩下那个就是要挪的
        string up = w.From.Length > 0 ? Path.GetDirectoryName(w.From) : null;
        w.To = Gate.Full(w.To, w.To.IndexOfAny(new[] { '\\', '/' }) < 0 && up != null ? up : folder) ?? ""; // 只写了名字，就是原地改名
        if (w.From.Length > 0 && w.To.Length > 0 && Directory.Exists(w.To) && !Gate.Same(w.From, w.To)) w.To = Path.Combine(w.To, Path.GetFileName(w.From)); // 说的是放进哪个文件夹
        return w;
    }
    void Dig(object o, string key, List<string> found, int deep) {
        var map = o as Dictionary<string, object>;
        var list = o as System.Collections.ArrayList;
        var s = o as string;
        if (deep > 6) return;
        if (map != null) foreach (var x in map) Dig(x.Value, x.Key, found, deep + 1);
        else if (list != null) foreach (object x in list) Dig(x, key, found, deep + 1);
        else if (string.IsNullOrWhiteSpace(s)) return;
        else if (Regex.IsMatch(key, @"(?i)^(command|commandline|command_line|cmd|script|shell)$")) { if (!tool.IsMatch(s)) Command = s; }
        else if (!body.IsMatch(key) && s.Length < 1000 && !s.Contains("\n")) {
            if (From.Length == 0 && source.IsMatch(key)) From = s; else if (To.Length == 0 && target.IsMatch(key)) To = s;
            if (site.IsMatch(s)) link = s;
            if (rooted.IsMatch(s) || named.IsMatch(key)) found.Add(s);
        }
    }
    /// 上网查什么
    public string Topic { get { return Title.Length > 0 ? Short(Title) : link.Length > 0 ? Short(link) : "查资料"; } }
    /// 写给用户看：它想干什么
    public string Say {
        get {
            string where = string.Join("、", Paths.Select(p => p.Length == 0 ? "“" + Odd + "”（认不出来是哪里）" : Gate.Under(p, Folder) ? p.Substring(Folder.TrimEnd('\\').Length + 1) : FolderMenu.Nice(p)));
            switch (Kind) {
                case "execute": return "运行命令" + (Command.Length > 0 ? "：" + Short(Command) : Title.Length > 0 ? "：" + Short(Title) : "");
                case "delete": return "删除或移动" + (where.Length > 0 ? "：" + where : Title.Length > 0 ? "：" + Short(Title) : "文件");
                case "move": return "移动或改名" + (where.Length > 0 ? "：" + where : "");
                case "switch_mode": return "自己换权限";
                case "edit": if (where.Length > 0) return (Paths.All(Gate.Has) ? "改动：" : "新建：") + where; break;
                case "read": case "search": if (where.Length > 0) return "读：" + where; break;
                case "fetch": return "上网：" + Topic;
            }
            return Title.Length > 0 ? Short(Title) : "做一件没说清楚的事";
        }
    }
    public static string Short(string s, int most = 80) { s = Regex.Replace(s, @"\s+", " ").Trim(); return s.Length > most ? s.Substring(0, most) + "…" : s; }
}

/// 一条命令有多大风险。只看字面，看不全，最后还是用户点头
static class Risk {
    static readonly Regex hidden = new Regex(@"(?i)\s[-/]e(c|nc|ncodedcommand)?\s+[a-z0-9+/=]{16,}|frombase64string|certutil\b.*-decode|\b(mshta|regsvr32)\b"),
        dire = new Regex(@"(?i)\bformat(\.com)?\s+[a-z]:|\b(diskpart|bcdedit|vssadmin|wbadmin)\b|\bcipher\b.*/w|\bformat-volume\b|\bclear-disk\b"
            + @"|\b(del|erase|rd|rmdir|rm|ri|remove-item)\b[^|;&]*\s[""']?([a-z]:[\\/]*(\*(\.\*)?)?|/|~[\\/]?|%userprofile%[\\/]?|\$home[\\/]?|\$env:userprofile[\\/]?|[a-z]:[\\/]+(windows|program files)[^\s""']*|[a-z]:[\\/]+users([\\/]+[^\\/\s""']+)?[\\/]*)[""']?(\s|$)");
    static readonly string[][] kinds = {
        new[] { "会删东西，删了可能找不回来", @"\b(del|erase|rd|rmdir|rm|ri|remove-item|clear-content|clear-recyclebin)\b" },
        new[] { "会装东西或卸载东西", @"\b(winget|choco|scoop|pip3?|npm|pnpm|yarn|cargo|gem|conda|uv|dotnet|go)\b.*\b(install|uninstall|add|remove|i)\b|\bmsiexec\b|\b(un)?install-(module|package|script)\b|\b(setup|install(er)?)[\w.-]*\.(exe|msi)\b" },
        new[] { "会从网上下一段程序直接运行，看不到里面写了什么", @"\b(iex|invoke-expression)\b|\|\s*(ba|z)?sh\b|\b(npx|bunx|uvx)\b" },
        new[] { "会连网，可能把东西发出去", @"\b(curl|wget|iwr|irm|invoke-webrequest|invoke-restmethod|start-bitstransfer|ssh|scp|sftp|ftp|rclone|send-mailmessage)\b|\bgit\b.*\b(push|clone|pull|fetch)\b|https?://" },
        new[] { "会改系统或软件的设置", @"\breg(\.exe)?\s+(add|delete|import)\b|\b(set|new|remove)-itemproperty\b|\bhk(lm|cu):|\b(schtasks|netsh|setx|takeown|icacls|runas)\b|\bsc(\.exe)?\s+(create|config|delete|stop)\b|\bset-(executionpolicy|service|mppreference)\b|-verb\s+runas|\.(ssh|gemini|aws|gnupg)\b" },
        new[] { "会关掉正在用的程序，或者关机重启", @"\b(taskkill|stop-process|shutdown|restart-computer|stop-computer|logoff)\b" },
        new[] { "会运行一个脚本，里面写了什么这里看不到", @"[\w)""']\.(ps1|bat|cmd|vbs|js|wsf|py|sh)\b" }
    };
    /// 为什么连问都不用问，直接不让跑。可以问的就是空的
    public static string Bar(string command) {
        return command.Trim().Length == 0 ? "看不到命令原文" : hidden.IsMatch(command) ? "内容藏起来了，看不出会干什么" : dire.IsMatch(command) ? "太危险，可能毁掉整台电脑" : "";
    }
    /// 要特别提醒的几样
    public static List<string> Of(string command) { return kinds.Where(k => Regex.IsMatch(command, "(?i)" + k[1])).Select(k => k[0]).ToList(); }
}

/// 它想做、清单上没写的一步。用户点个头就能做
class Wish {
    public string Kind = "", What = "", To = ""; // Kind：read、write、drop、move、web、run；What：哪个文件，上网查什么，什么命令；To：挪到哪
    public bool On, Old;                         // Old：会改动已有的文件
    [ScriptIgnore] public bool Loose { get { return Kind == "web" || Kind == "run"; } } // 说不准是哪一个，允许了就是一类
    /// 要动手做的，不只是答应它看什么
    [ScriptIgnore] public bool Acts { get { return Kind == "write" || Kind == "drop" || Kind == "move"; } }
    /// 点了头就单独算一件，按清单上的来做：删和挪由 Asking 动手，Word 这些要先写草稿
    [ScriptIgnore] public bool Own { get { return Kind == "drop" || Kind == "move" || Kind == "write" && Office.Is(What); } }
    public Wish() { }
    public Wish(string kind, string what, string to = "") { Kind = kind; What = what; To = to; Look(); On = !Old && Kind != "drop"; }
    /// 变成清单上的一件
    public Job Job() {
        string name = Path.GetFileName(What.TrimEnd('\\'));
        return Kind == "write" ? new Job { Title = (Old ? "改 " : "写 ") + name, Detail = "刚才你想写它、先拦下了，用户现在允许了", Names = { What }, On = true }
            : new Job { Title = (Kind == "drop" ? "删除 " : "移动 ") + name, Act = Kind == "drop" ? Act.Drop : Act.Move, Asks = { new Hop { From = What.TrimEnd('\\'), To = To } }, On = true };
    }
    /// 再看一眼是新建还是改动。变了就返回 true
    public bool Look() { bool was = Old; Old = Kind == "write" && Gate.Has(What); return was != Old; }
}

class Gate {
    public string Folder = "";                      // 工作区。只有用户能选，助手换不了；里面随便看
    public bool Web, Runs;                          // Web：用户允许上网了；Runs：用户勾了要运行命令的那件，每条还是要点头
    public List<string> Files = new List<string>(), // 勾上的那几件要动的文件，完整路径
        Reads = new List<string>(),                 // 允许它看的文件和文件夹，只能看
        Into = new List<string>(),                  // 这些文件夹里能新建文件，名字做的时候才定。已有的不能动
        Made = new List<string>();                  // 在那里面新建出来的，还能接着改

    /// 删除、移动、换权限，哪个等级都不让它自己来：要写进清单，由 Asking 动手。命令要勾了那件事，再一条条点头
    public Verdict Judge(Want w, Rule rule) {
        bool writes = w.Kind == "edit", reads = w.Kind == "read" || w.Kind == "search";
        if (w.Kind == "execute") return Runs && Risk.Bar(w.Command).Length == 0 ? Verdict.Ask : Verdict.No;
        if (Banned(w.Kind) || writes && w.Paths.Any(Office.Is)) return Verdict.No; // Word 这些它写不出真的，只能写草稿
        if ((writes || reads) && w.Paths.Count > 0 && w.Paths.All(Notes)) return Verdict.Yes;
        if (w.Paths.Any(p => p.Length > 0 && Never(p))) return Verdict.No;
        if (w.Kind == "fetch" && Web && w.Paths.Count == 0) return Verdict.Yes;
        bool known = w.Paths.Count > 0 && w.Paths.All(p => p.Length > 0);
        if ((writes || reads) && known) {
            if (w.Paths.All(p => reads ? Sees(p, w.Digs) : Writes(p))) return Verdict.Yes;
            if (rule == Rule.Folder && w.Paths.All(p => reads ? Sees(p, w.Digs) : Writes(p) || Under(p, Folder) && !Winds(p, Folder) && !Program(p))) return Verdict.Yes;
        }
        return rule == Rule.Listed ? Verdict.No : Verdict.Ask;
    }
    bool Listed(string path) { return Files.Any(f => Same(f, path)) && !Link(path); }
    bool Writes(string path) { return Listed(path) || Fresh(path); }
    /// 名字没定的那几件：在说好的文件夹里，是文字文件
    public bool Inside(string path) { return Text(path) && Into.Any(d => Under(path, d) && !Winds(path, d)); }
    /// 而且是新的，不会盖掉用户的东西
    public bool Fresh(string path) { return Inside(path) && (Made.Any(m => Same(m, path)) || !Has(path)); }
    /// 能看的：工作区里的，能写的，允许过的文件，允许过的文件夹里面的。工作区外面那些放新文件的文件夹，只能看有哪些文件名，不能翻内容（digs）
    public bool Sees(string path, bool digs = false) {
        return Listed(path) || Same(path, Folder) || Under(path, Folder) && !Winds(path, Folder)
            || Reads.Concat(Made).Any(r => Same(r, path) && !Link(path) || Under(path, r) && !Winds(path, r)) || !digs && Into.Any(d => Same(d, path));
    }
    static bool Banned(string kind) { return kind == "delete" || kind == "move" || kind == "switch_mode"; }
    /// 怎么都不会放行的
    public static bool Barred(Want w) { return w.Kind == "switch_mode" || w.Kind == "execute" && Risk.Bar(w.Command).Length > 0 || w.Paths.Any(p => p.Length > 0 && Never(p)); }
    /// 拦下的这一步，差哪几样没允许。用户点个头就能做的才算，不然就是空的
    public List<Wish> Missing(Want w) {
        var none = new List<Wish>();
        bool writes = w.Kind == "edit", reads = w.Kind == "read" || w.Kind == "search";
        if (Barred(w)) return none;
        if (w.Kind == "delete") return w.Paths.Count > 0 && w.Paths.All(p => Pinned(p, Folder).Length == 0) ? w.Paths.Select(p => new Wish("drop", Mark(p))).ToList() : none;
        if (w.Kind == "move") return w.From.Length > 0 && w.To.Length > 0 && w.From != w.To && Pinned(w.From, Folder).Length == 0 && Lands(w.From, w.To, Folder).Length == 0 ? new List<Wish> { new Wish("move", Mark(w.From), w.To) } : none;
        if (w.Kind == "execute") return Runs ? none : new List<Wish> { new Wish("run", Want.Short(w.Command)) };
        if (w.Kind == "fetch") return w.Paths.Count == 0 ? new List<Wish> { new Wish("web", w.Topic) } : none;
        var lack = w.Paths.Where(p => !(reads ? Sees(p, w.Digs) : Writes(p))).ToList();
        if (!writes && !reads || lack.Any(p => reads ? Shut(p).Length > 0 : !Open(p))) return none;
        return lack.Select(p => new Wish(reads ? "read" : "write", Mark(p))).ToList();
    }
    /// 用户点个头就能写的：写得出来的，不在网络上，不在不让动的地方。已有的 PDF 改不了
    public static bool Open(string path) { return path.Length > 0 && Makes(path) && !Far(path) && !Never(path) && !Desk.Has(path) && !Link(path) && !Directory.Exists(path) && Takes(Path.GetDirectoryName(path)) && !(Office.Drawn(path) && Has(path)); }
    /// 助手自己写得出来的几种
    public static bool Text(string path) { return Regex.IsMatch(path, @"(?i)\.(csv|md|txt)$"); }
    /// 清单上能写的几种
    public static bool Makes(string path) { return Text(path) || Office.Makes(path); }
    /// 在网络上的。光看一眼有没有，就会把登录信息发给那台电脑
    public static bool Far(string path) { return path.StartsWith(@"\\"); }
    /// 有没有这个文件。网络上的不去看
    public static bool Has(string path) { return !Far(path) && File.Exists(path); }
    /// 在不在，文件夹也算
    public static bool There(string path) { return Has(path) || !Far(path) && Directory.Exists(path); }
    /// 文件夹在最后加一个反斜杠，好和文件分开
    public static string Mark(string path) { return There(path) && Directory.Exists(path) ? path.TrimEnd('\\') + "\\" : path; }
    /// 为什么不能让它看。能看就是空的
    public static string Shut(string path) {
        if (Far(path)) return "在网络上，这一版不让读";
        if (!There(path)) return "没找到，看看路径对不对";
        if (Never(path) || Link(path)) return "是系统或软件自己的，不让读";
        return Directory.Exists(path) && !Fits(path) ? "范围太大，不让读" : "";
    }

    // ---- 挪和删 ----
    /// 为什么不能挪走或删掉它。能动就是空的。folder：工作区
    public static string Pinned(string path, string folder) {
        if (path.Length == 0) return "认不出来是哪个";
        if (Far(path)) return "在网络上，这一版不能动";
        if (!There(path)) return "没找到";
        if (Never(path) || Link(path) || Core(path)) return "是系统或软件自己的，不能动";
        if (Same(path, folder) || Under(folder, path)) return "是工作区，不能动";
        return Directory.Exists(path) && !Fits(path) || Known.Any(k => Same(k, path)) || Path.GetDirectoryName(path) == null || Same(Path.GetDirectoryName(path), Dir(Environment.SpecialFolder.UserProfile)) ? "不能动，软件可能要用" : "";
    }
    /// 为什么不能放到那里。能放就是空的
    public static string Lands(string from, string to, string folder) {
        string up = to.Length == 0 ? null : Path.GetDirectoryName(to);
        if (up == null) return "不知道要放到哪";
        if (Far(to) && !Under(to, folder)) return "要放到网络上，这一版不行";
        if (Never(to) || Same(up, Dir(Environment.SpecialFolder.UserProfile)) || Same(up, Main)) return "要放的地方不能动";
        if (Under(to, from)) return "不能放进它自己里面";
        if (Gone(to)) return "要放的那个盘没找到";
        return !Far(to) && Directory.Exists(up) && Link(up) ? "要放的地方指到了别处，不能动" : "";
    }
    /// 说的那个盘，电脑上没有
    public static bool Gone(string path) { return !Far(path) && !Directory.Exists(Path.GetPathRoot(path)); }
    /// 要搬到另一个盘的文件夹。Windows 不能直接挪，得先复制过去
    public static bool Across(string from, string to) { return Directory.Exists(from) && !Same(Path.GetPathRoot(from), Path.GetPathRoot(to)); }
    /// 没人用的名字：有同名的就加个 (2)。used：别的几件要用的；gone：马上就挪走的，不算占着
    public static string Free(string path, ICollection<string> used, ICollection<string> gone = null) {
        bool folder = path.EndsWith("\\");
        path = path.TrimEnd('\\');
        string to = path, name = folder ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path), end = folder ? "" : Path.GetExtension(path);
        for (int i = 2; used.Contains(to) || (File.Exists(to) || Directory.Exists(to)) && (gone == null || !gone.Contains(to)); i++) to = Path.Combine(Path.GetDirectoryName(path), name + " (" + i + ")" + end);
        return to;
    }
    /// Windows 自己标成“系统”的
    static bool Core(string path) { try { return (File.GetAttributes(path) & FileAttributes.System) != 0; } catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; } }
    /// 桌面、文档、下载这几个文件夹自己。里面的东西能动，它们不能
    static readonly List<string> Known = new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos }
        .Select(Dir).Concat(new[] { Shelf.Downloads }).Where(d => d.Length > 0).ToList();

    // ---- 路径 ----
    static readonly Regex drive = new Regex(@"^[\\/]+(?=[A-Za-z]:)"); // 网址写法的 file:///d%3A/a.md，读出来盘符前面会多一个斜杠
    /// 完整的、没有花样的路径。认不出来就是 null
    public static string Full(string path, string folder) {
        try {
            path = path.Trim().Trim('"');
            if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) path = new Uri(path).LocalPath;
            path = drive.Replace(path, "");
            path = path.Replace('/', '\\');
            if (Regex.IsMatch(path, "^[A-Za-z]:$")) path += "\\"; // 只写了 D:，不加斜杠会当成那个盘上正待着的文件夹
            if (path.Length == 0 || path[0] == '~' || path.StartsWith(@"\\?\") || path.StartsWith(@"\\.\")) return null;
            string full = Path.GetFullPath(Path.Combine(folder, path));
            if (full.IndexOf(':', 2) >= 0 || full.IndexOfAny(new[] { '*', '?' }) >= 0) return null; // 冒号后面是藏在文件里的另一份内容
            return full;
        }
        catch (ArgumentException) { return null; } catch (NotSupportedException) { return null; }
        catch (PathTooLongException) { return null; } catch (UriFormatException) { return null; }
        catch (System.Security.SecurityException) { return null; }
    }
    public static bool Same(string a, string b) { return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase); }
    public static bool Under(string path, string folder) {
        return folder.Length > 0 && path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    }
    /// 从文件往上到选的文件夹，中间有没有指到别处去的
    static bool Winds(string path, string folder) {
        for (string p = path; p != null && Under(p, folder); p = Path.GetDirectoryName(p)) if (Link(p)) return true;
        return false;
    }
    static bool Link(string path) {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; } catch (DirectoryNotFoundException) { return false; }
        catch (IOException) { return true; } catch (UnauthorizedAccessException) { return true; }
    }
    /// 助手自己记的草稿，不是用户的东西
    public static bool Notes(string path) {
        return Under(path, Path.Combine(Dir(Environment.SpecialFolder.UserProfile), ".gemini")) && Regex.IsMatch(path, @"(?i)\\brain\\.+\.(md|txt|json)$");
    }
    /// 双击就会运行的。放手做也要先问
    public static bool Program(string path) {
        return Regex.IsMatch(Path.GetExtension(path), @"(?i)^\.(exe|com|scr|bat|cmd|ps1|psm1|vbs|vbe|js|jse|wsf|wsh|hta|msi|reg|lnk|url|dll|cpl|jar|py|pyw|sh)$");
    }
    static string Dir(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    /// 哪个等级都不让动的地方：系统、装好的软件、各软件的设置（包括助手自己的权限）、开机启动、Asking 自己
    static bool Never(string path) {
        string home = Dir(Environment.SpecialFolder.UserProfile);
        if (Desk.Has(path)) return false; // 自己给助手摆的草稿桌
        return new[] {
            Dir(Environment.SpecialFolder.Windows), Dir(Environment.SpecialFolder.ProgramFiles), Dir(Environment.SpecialFolder.ProgramFilesX86),
            Dir(Environment.SpecialFolder.CommonApplicationData), Dir(Environment.SpecialFolder.ApplicationData),
            Dir(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(home, ".gemini"), Path.Combine(home, ".ssh"), Home
        }.Any(d => d.Length > 0 && (Same(path, d) || Under(path, d)));
    }
    public static string Home = AppDomain.CurrentDomain.BaseDirectory; // Asking 自己在哪
    /// 这个文件夹能不能选。太大的（整个盘、整个用户文件夹）和不让动的都不行，空的也不行
    public static bool Fits(string folder) {
        string home = Dir(Environment.SpecialFolder.UserProfile);
        return folder != null && folder.TrimEnd('\\').Length > 2 && !Same(folder, home) && !Under(home, folder) && !Never(folder);
    }
    /// 系统盘最外面一层，比如 C:\
    static readonly string Main = Path.GetPathRoot(Environment.SystemDirectory);
    /// 整个盘，系统盘不算。说得出名字的文件能放在最外面；整个盘还是不让看，也不能当工作区
    public static bool Root(string folder) { return folder != null && Regex.IsMatch(folder, @"^[A-Za-z]:\\?$") && !Same(folder, Main); }
    /// 说得出名字的文件，能不能放进这个文件夹
    public static bool Takes(string folder) { return Fits(folder) || Root(folder); }
    /// 能当工作区的：能选，而且现在就在
    public static bool Room(string folder) { return Fits(folder) && Directory.Exists(folder); }
}

/// 改动之前留一份原来的。一次任务一个文件夹，放在程序旁边的 backup 里
class Backup {
    public static string Where = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backup");
    readonly Dictionary<string, string> kept = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    readonly string into;
    bool used;
    /// old：接着做的，还放在上次那个文件夹里
    public Backup(string old = "") { used = old.Length > 0; into = used ? old : Path.Combine(Where, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")); }
    public string Folder { get { return used ? into : ""; } }
    /// 不管用没用过，备份放哪
    public string Place { get { return into; } }
    /// 从上次问到现在，哪些真的动过了，好撤回。made：不在这里登记过的新文件
    public List<Trace> Tell(IEnumerable<string> made) {
        var all = kept.Where(x => File.Exists(x.Key) && (x.Value.Length == 0 || Proof.Mark(x.Key) != Proof.Mark(x.Value))).Select(x => new Trace(x.Value.Length == 0 ? "new" : "change", x.Key, x.Value))
            .Concat(made.Where(p => !kept.ContainsKey(p) && File.Exists(p)).Select(p => new Trace("new", p))).ToList();
        kept.Clear();
        return all;
    }
    /// 备份好了，或者本来就没有这个文件，返回 true
    public bool Keep(string path) {
        if (kept.ContainsKey(path)) return true;
        if (!File.Exists(path)) { kept[path] = ""; return true; } // 本来没有，后来它自己写的，再改也不用备份
        try {
            Directory.CreateDirectory(into);
            string to = Path.Combine(into, Path.GetFileName(path));
            for (int i = 2; File.Exists(to); i++) to = Path.Combine(into, Path.GetFileNameWithoutExtension(path) + "-" + i + Path.GetExtension(path));
            File.Copy(path, to);
            kept[path] = to;
            return used = true;
        }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
}
