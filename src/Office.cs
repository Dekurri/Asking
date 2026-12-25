// Word、Excel、PDF、PPT 的总入口；还有助手的草稿桌：抄一份字给它看，收它写的草稿，变成真的文件。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

/// 读出来的一份
class Paper {
    public string Text = "";
    public bool Cut, Scanned; // Cut：太长，只有前面一部分；Scanned：扫描的 PDF，里面没有字
    public int Pages;         // PDF 有几页
}

static class Office {
    /// 里面的字读得出来的几种。助手自己看不懂，要替它抄出来
    public static bool Is(string path) { return Makes(path) || End(path) == ".pptx"; }
    /// 做得出来的几种
    public static bool Makes(string path) { return Regex.IsMatch(path, @"(?i)\.(docx|xlsx|pdf)$"); }
    public static bool Drawn(string path) { return End(path) == ".pdf"; }
    public static string End(string path) { return Path.GetExtension(path).ToLowerInvariant(); }
    public static string Call(string path) { return End(path) == ".docx" ? "Word" : End(path) == ".xlsx" ? "Excel" : End(path) == ".pptx" ? "PPT" : "PDF"; }
    /// 认得、可是打不开的几种，说为什么。不是这几种就是空的
    public static string Old(string path) {
        switch (End(path)) {
            case ".doc": return "是老格式，先在 Word 里另存成 docx";
            case ".xls": return "是老格式，先在 Excel 里另存成 xlsx";
            case ".docm": case ".dotx": return "这种 Word 文件不支持，先另存成 docx";
            case ".xlsm": case ".xlsb": return "这种 Excel 文件不支持，先另存成 xlsx";
            case ".ppt": return "是老格式，先在 PowerPoint 里另存成 pptx";
            case ".pptm": case ".ppsx": case ".potx": return "这种 PPT 文件不支持，先另存成 pptx";
            case ".wps": case ".et": case ".dps": return "是 WPS 自己的格式，先在 WPS 里另存成 docx、xlsx 或 pptx";
        }
        return "";
    }
    static readonly string[][] dark = {
        new[] { "老格式", "doc|xls|ppt" }, new[] { "要先另存", "docm|dotx|xlsm|xlsb|pptm|ppsx|potx|wps|et|dps" }, new[] { "压缩包", "zip|rar|7z|tar|gz|tgz|bz2|xz|iso|cab" },
        new[] { "视频", "mp4|mkv|avi|mov|wmv|flv|webm|m4v|mpe?g|rmvb|3gp" }, new[] { "音频", "mp3|wav|flac|m4a|aac|ogg|wma|ape|amr" },
        new[] { "程序", "exe|msi|dll|com|scr|apk" }, new[] { "快捷方式", "lnk|url" }, new[] { "电子书", "epub|mobi|azw3?" }, new[] { "设计图", "psd|ai|cdr|sketch|dwg|dxf|skp|max|blend" }
    };
    /// 读不了的是哪一类，两三个字。能读的、说不准的，就是空的
    public static string Kind(string path) { return dark.Where(k => Regex.IsMatch(End(path), @"^\.(" + k[1] + ")$")).Select(k => k[0]).FirstOrDefault() ?? ""; }
    /// 为什么读不了，说成一句话。能读就是空的
    public static string Shut(string path) { string s = Old(path), kind = Kind(path); return s.Length > 0 ? s : kind.Length > 0 ? "是" + kind + "，读不了里面的内容" : ""; }
    /// 为什么写不了。说不出就是空的
    public static string Never(string path) { return Regex.IsMatch(End(path), "^\\.(ppt|pps|pot)") ? "是 PPT，只能读，还不会做和改" : Old(path); }
    /// 加了密码的，或者改了后缀的老格式。只看开头几个字节。只在网盘上、还没下载到电脑的不去碰
    public static bool Locked(string path) {
        if (!Is(path) || Drawn(path)) return false;
        try {
            if (((int)File.GetAttributes(path) & 0x441000) != 0) return false;
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return f.ReadByte() == 0xD0 && f.ReadByte() == 0xCF;
        }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    /// 文件里面乱七八糟的，说人话。打不开的照原样往外报
    static T Try<T>(string path, Func<T> work) {
        try { return work(); }
        catch (UserError) { throw; } catch (IOException) { throw; } catch (UnauthorizedAccessException) { throw; } catch (OperationCanceledException) { throw; }
        catch (Exception) { throw new UserError("“" + Path.GetFileName(path) + "”里面有认不出来的东西，处理不了。"); }
    }

    /// 里面的字，最多 most 个
    public static Paper Read(string path, int most) {
        return Try(path, () => {
            var p = new Paper();
            if (End(path) == ".docx") p.Text = Docx.Read(path, false);
            else if (End(path) == ".xlsx") p.Text = Xlsx.Read(path, most, out p.Cut);
            else if (End(path) == ".pptx") p.Text = Pptx.Read(path);
            else {
                Pdf.Pages(path, 0, 1, out p.Pages);
                var all = Pdf.Words(path);
                p.Scanned = all.Sum(s => s.Count(c => !char.IsWhiteSpace(c))) < 8 * p.Pages;
                if (!p.Scanned) p.Text = all.Count != p.Pages ? string.Join("\n\n", all) : string.Join("\n\n", all.Select((s, i) => "—— 第 " + (i + 1) + " 页 ——\n" + s));
            }
            if (p.Text.Length <= most) return p;
            p.Cut = true;
            p.Text = p.Text.Substring(0, char.IsHighSurrogate(p.Text[most - 1]) ? most - 1 : most);
            return p;
        });
    }
    /// 带着编号的原文，好说清要改哪里
    public static string Marked(string path) { bool cut; return Try(path, () => End(path) == ".docx" ? Docx.Read(path, true) : Xlsx.Read(path, 2000000, out cut, true)); }

    /// 照草稿从头做一份。先在 room 里做好、打开看过没问题，再放过去。返回里面有多少东西
    public static string Create(string draft, string to, string room) {
        return Try(to, () => {
            string half = Half(to, room);
            if (draft.Trim().Length == 0) throw new UserError("助手写的草稿是空的");
            if (End(to) == ".docx") Docx.Create(draft, half);
            else if (End(to) == ".xlsx") Xlsx.Create(draft, half);
            else Pdf.Save(Slab.Html(draft, Path.GetFileNameWithoutExtension(to)), half, room);
            string says = Brief(half);
            Place(half, to);
            return says;
        });
    }
    /// 在 from 的基础上改，存到 to。返回改了几处，一处没改就什么都不存
    public static int Change(string from, string orders, string to, string room) {
        return Try(from, () => {
            string half = Half(to, room);
            int n = End(from) == ".docx" ? Docx.Change(from, orders, half) : Xlsx.Change(from, orders, half);
            if (n == 0) return 0;
            Brief(half);
            Place(half, to);
            return n;
        });
    }
    static string Half(string to, string room) { Directory.CreateDirectory(room); return Path.Combine(room, Guid.NewGuid().ToString("N").Substring(0, 8) + End(to)); }
    static void Place(string half, string to) {
        try { File.Copy(half, to, true); }
        catch (IOException) { throw new UserError("“" + Path.GetFileName(to) + "”写不进去，可能正被 " + Call(to) + " 打开着。关掉它再试"); }
        catch (UnauthorizedAccessException) { throw new UserError("“" + Path.GetFileName(to) + "”不让写，可能是只读的"); }
        File.Delete(half);
    }
    static string Brief(string path) {
        if (End(path) == ".xlsx") return Xlsx.Brief(path);
        if (End(path) == ".docx") return "全文 " + Docx.Read(path, false, false).Count(c => !char.IsWhiteSpace(c)) + " 个字";
        int n;
        Pdf.Pages(path, 0, 1, out n);
        return "一共 " + n + " 页";
    }
    /// 自己放临时东西的文件夹，用完删掉。Edge 可能还没走干净，多试几下
    public static void Wipe(string folder) {
        for (int i = 0; i < 10 && Directory.Exists(folder); i++)
            try { Directory.Delete(folder, true); }
            catch (IOException) { Thread.Sleep(150); } catch (UnauthorizedAccessException) { Thread.Sleep(150); }
    }
}

/// 草稿桌。助手看不懂、也写不出 Word、Excel、PDF：把里面的字抄出来给它看，它写草稿，再由这里变成真的文件
class Desk {
    /// 在用户的临时文件夹里。写全名：系统给的临时文件夹可能是缩写，和助手说的对不上
    public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "Asking");
    public static bool Has(string path) { return Gate.Under(path, Root); }

    const string Copied = ".原文.txt"; // 原来的字抄在这
    /// 一份要做的：To 放在哪；From 照着哪份来，空的就是没有。草稿只收一种：Change 有就只收改动，空的才收 Whole（全部内容）
    class Sketch { public Job Job; public string To = "", From = "", Whole = "", Change = ""; public bool Fresh; }
    /// 名字没定的那几件：草稿放在 At，做好放进 Job.Place
    class Lot { public Job Job; public string At = ""; }
    readonly string room;
    readonly List<Sketch> all = new List<Sketch>();
    readonly List<Lot> lots = new List<Lot>();
    readonly StringBuilder copied = new StringBuilder();
    readonly HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // 写完了的草稿
    public readonly List<string> Files = new List<string>(), Reads = new List<string>();   // 助手能写的草稿；能看的抄本
    public readonly List<string> Unread = new List<string>();                              // 没读到、没读全的，带着为什么，写给用户看
    public readonly Dictionary<string, string> Says = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // 做好的那份，里面有多少东西
    public readonly Dictionary<Job, string> Bad = new Dictionary<Job, string>();           // 没做成的，和为什么
    public readonly List<KeyValuePair<Job, string>> Made = new List<KeyValuePair<Job, string>>();

    public Desk() {
        try {
            if (Directory.Exists(Root)) foreach (string d in Directory.GetDirectories(Root).Where(d => Directory.GetCreationTimeUtc(d) < DateTime.UtcNow.AddDays(-1))) Office.Wipe(d); // 上次没收干净的
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        room = Path.Combine(Root, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
    }
    public List<string> Into { get { return lots.Select(l => l.At).ToList(); } }
    public void Clear() { Office.Wipe(room); }

    public const int Most = 200; // 一个文件夹里最多抄几个
    /// 要抄哪几个：一个文件，或者文件夹里这一层的。读不了的放进 dark，写成“名字（为什么）”。藏起来的、正开着的记号（~$ 开头）不算
    static List<string> Spread(string path, List<string> dark) {
        if (!Directory.Exists(path)) return new[] { path }.Where(p => Office.Is(p) && File.Exists(p)).ToList();
        var all = new List<FileInfo>();
        int inner = 0;
        try {
            var top = new DirectoryInfo(path);
            all = top.EnumerateFiles().Where(f => (f.Attributes & FileAttributes.Hidden) == 0 && !f.Name.StartsWith("~$")).OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            inner = top.EnumerateDirectories().Count(d => (d.Attributes & FileAttributes.Hidden) == 0);
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        var good = all.Where(f => Office.Is(f.Name)).Select(f => f.FullName).ToList();
        dark.AddRange(all.Where(f => Office.Kind(f.Name).Length > 0).Select(f => f.Name + "（" + Office.Kind(f.Name) + "）"));
        dark.AddRange(good.Skip(Most).Select(p => Path.GetFileName(p) + "（太多了，只读前 " + Most + " 个）"));
        if (inner > 0) dark.Add(inner + " 个子文件夹（只看最外面一层）");
        return good.Take(Most).ToList();
    }
    /// 列清单时先看一眼：要看的这些里面，哪些读不了
    public static List<string> Dark(IEnumerable<string> reads) {
        var dark = new List<string>();
        foreach (string r in reads) dark.InsertRange(0, Spread(r, dark).Where(Office.Locked).Select(p => Path.GetFileName(p) + "（加了密码）").ToList());
        return dark.Distinct().ToList();
    }

    /// 摆好：要改的、要读的都抄一份字，草稿写在哪也定下来。reads：用户要它看的；also：前面做好了的，看不了也不用说；folder：工作区
    public void Lay(IEnumerable<Job> jobs, IEnumerable<string> reads, string folder, IEnumerable<string> also = null, Action<string> at = null, CancellationToken stop = default(CancellationToken)) {
        int n = 0;
        foreach (var j in jobs.Where(j => j.Act == Act.Write)) {
            try { Lay(j, folder, ref n); }
            catch (UserError e) { Bad[j] = e.Message; } catch (IOException) { Bad[j] = "“" + j.Files + "”打不开"; } catch (UnauthorizedAccessException) { Bad[j] = "“" + j.Files + "”不让看"; }
            if (Bad.ContainsKey(j)) all.RemoveAll(s => s.Job == j);
        }
        string side = Path.Combine(room, "抄本");
        var same = StringComparer.OrdinalIgnoreCase;
        bool runs = jobs.Any(j => j.Act == Act.Run); // 命令什么文件都能用，读不了的不用说
        var asked = new HashSet<string>(same);       // 读不了要跟用户说的
        foreach (string r in reads.Distinct(same)) {
            var dark = new List<string>();
            asked.UnionWith(Spread(r, dark));
            if (runs) continue;
            foreach (string s in dark) copied.Append("- " + s + " → 读不了，跳过它\n");
            Unread.AddRange(dark);
        }
        var copies = asked.Concat((also ?? new string[0]).SelectMany(r => Spread(r, new List<string>()))).Distinct(same).ToList();
        for (int i = 0; i < copies.Count; i++) {
            stop.ThrowIfCancellationRequested();
            string name = Path.GetFileName(copies[i]);
            if (at != null) at(name + (copies.Count > 1 ? "，第 " + (i + 1) + " 个，共 " + copies.Count + " 个" : ""));
            string bad = Copy(copies[i], side);
            if (bad.Length > 0 && !runs && asked.Contains(copies[i])) Unread.Add(name + "（" + bad + "）");
        }
    }
    void Lay(Job j, string folder, ref int n) {
        for (int i = 0; i < j.Paths.Count; i++) {
            string to = j.Paths[i];
            if (!Office.Makes(to)) continue;
            string at = Path.Combine(room, (++n).ToString()), name = Path.GetFileName(to);
            var s = new Sketch { Job = j, To = to, Fresh = !File.Exists(to), Whole = Path.Combine(at, name + (Office.End(to) == ".xlsx" ? ".csv" : ".md")) };
            Directory.CreateDirectory(at);
            string from = !s.Fresh ? to : j.Was.Count > i && j.Was[i] != j.Names[i] ? Gate.Full(j.Was[i], folder) ?? "" : ""; // 另存一份的，照着原来那份改
            if (from.Length > 0 && !Office.Drawn(from) && File.Exists(from) && Office.End(from) == Office.End(to)) {
                string text = Path.Combine(at, name + Copied);
                File.WriteAllText(text, j.Anew ? Office.Read(from, 2000000).Text : Office.Marked(from), new UTF8Encoding(false));
                s.From = from;
                if (!j.Anew) s.Change = Path.Combine(at, name + ".改动.txt"); // 两种都给它挑，它会把原来的整个换掉，排版就没了
                Reads.Add(text);
            }
            Files.Add(s.Change.Length > 0 ? s.Change : s.Whole);
            all.Add(s);
        }
        if (j.Place.Length == 0) return;
        var lot = new Lot { Job = j, At = Path.Combine(room, "新" + ++n) };
        Directory.CreateDirectory(lot.At);
        lots.Add(lot);
    }
    /// 抄一份。没读到、没读全的，返回为什么
    string Copy(string path, string side) {
        string say, bad = "";
        try {
            Directory.CreateDirectory(side);
            string to = Gate.Free(Path.Combine(side, Path.GetFileName(path) + ".txt"), new string[0]);
            var p = Office.Read(path, 2000000);
            if (p.Scanned) {
                var pages = new List<string>();
                int count;
                foreach (var b in Pdf.Pages(path, 20, 1400, out count)) {
                    string one = Gate.Free(Path.Combine(side, Path.GetFileName(path) + " 第" + (pages.Count + 1) + "页.png"), new string[0]);
                    File.WriteAllBytes(one, b);
                    pages.Add(one);
                }
                Reads.AddRange(pages);
                if (count > pages.Count) bad = "扫描的，一共 " + count + " 页，只看了前 " + pages.Count + " 页";
                say = "是扫描的，里面没有字，每页画成了图" + (count > pages.Count ? "（一共 " + count + " 页，只画了前 " + pages.Count + " 页）" : "") + "：" + string.Join("、", pages);
            } else {
                File.WriteAllText(to, p.Text, new UTF8Encoding(false));
                Reads.Add(to);
                say = to + (p.Cut ? "（太长，只有前面一部分）" : "");
                if (p.Cut) bad = "太长，只读了前面一部分";
            }
        }
        catch (UserError e) { say = "读不了，" + e.Message; bad = Office.Locked(path) ? "加了密码" : e.Message.Replace("“" + Path.GetFileName(path) + "”", "").TrimEnd('。'); }
        catch (IOException) { say = "读不了，打不开"; bad = "打不开"; }
        catch (UnauthorizedAccessException) { say = "读不了，不让看"; bad = "不让看"; }
        copied.Append("- " + path + " → " + say + "\n");
        return bad;
    }

    // ---- 告诉助手 ----
    /// 这一件里的几份各写在哪
    public string Tell(Job j) {
        var o = new StringBuilder();
        foreach (var s in all.Where(s => s.Job == j)) {
            string kind = "（" + Office.Call(s.To) + "）", was = Path.Combine(Path.GetDirectoryName(s.Whole), Path.GetFileName(s.To) + Copied);
            if (s.From.Length == 0) o.Append("   要做出：" + s.To + kind + "。不要直接写它，把全部内容写进草稿：" + s.Whole + "\n");
            else if (s.Change.Length == 0) o.Append((s.From == s.To ? "   要从头重写：" + s.To + kind : "   要做出：" + s.To + kind + "，照 " + s.From + " 从头重写") + "。不要直接写它。原来的内容抄在：" + was + "，先读；把全部内容写进草稿：" + s.Whole + "\n");
            else o.Append((s.From == s.To ? "   要改：" + s.To + kind : "   要做出：" + s.To + kind + "，在 " + s.From + " 的基础上改") + "。不要直接写它。原来的内容抄在：" + was + "，先读；要改的地方写进：" + s.Change
                + "\n   （只写要改的那几处，别把全部内容重写一遍：没提到的会原样留着，排版和图也在）\n");
        }
        foreach (var l in lots.Where(l => l.Job == j)) o.Append("   要做成 Word、Excel、PDF 的，草稿写进：" + l.At + "，名字写成“名字.docx.md”“名字.xlsx.csv”“名字.pdf.md”，Asking 会变成真的文件放过去\n");
        return o.ToString();
    }
    const string Dye = "样子\tSheet1!A1:D1\t底色 FFF2CC\t字色 C00000\t加粗\n一行一片格子，用制表符（Tab）隔开，要换哪几样就写哪几样。颜色写六位的代码；去掉就写 底色 无、字色 无、不加粗。整列写 Sheet1!B:B，整行写 Sheet1!3:3。\n"; // Excel 里换颜色怎么写
    const string Cells = "数字照原文写，末尾的 0 和前面的加号都留着；公式以 = 开头，比如 =SUM(B2:B9)；百分数写 12.5%，日期写 2026-12-25。\n"; // Excel 里的一格怎么写
    /// 草稿怎么写。用得上的才说
    public string Rules() {
        if (all.Count + lots.Count == 0 && copied.Length == 0) return "";
        Func<string, bool> has = end => all.Any(s => s.Change.Length == 0 && Office.End(s.To) == end); // 要写全部内容的。只写改动的，另有一套写法
        bool any = lots.Count > 0;
        var o = new StringBuilder();
        if (copied.Length > 0) o.Append("Word、Excel、PDF、PPT 里的字已经抄出来了，读箭头后面抄好的，不要去读原文件：\n" + copied);
        if (all.Count > 0) o.Append("Word、Excel、PDF 你都只写草稿，Asking 会变成真的文件，不用你管后面的。\n");
        if (any || all.Count > 0) o.Append("用户看不到草稿，也不用知道有草稿：最后说结果时，就当文件已经做好了，用它真的名字。\n");
        if (any || has(".docx") || has(".pdf")) o.Append("Word 和 PDF 的草稿用 md 写：标题、加粗、列表、表格都行，图带不过去。只写正文，不要写“下面是”这类话。\n");
        if (any || has(".docx")) o.Append("用户要页眉、页脚、页码的（只有 Word 行），在草稿最前面单独写一行，“页眉”或“页脚”后面一个制表符（Tab）再写内容：\n页脚\t第 〔页码〕 页，共 〔总页数〕 页\n");
        if (any || has(".xlsx")) o.Append("Excel 的草稿是逗号隔开的：每张表前面单独一行写 == 表名 ==，下面第一行是表头；里面有逗号或换行的格子加双引号；" + Cells
            + "表头本来就加粗、带浅灰底。用户还要别的颜色、加粗的，在最后加几行，写法是（表名用你上面起的）：\n" + Dye);
        if (all.Any(s => s.Change.Length > 0 && Office.End(s.To) == ".docx")) o.Append("Word 的改动这样写，一行一处，没提到的原样留着。编号就是抄出来的原文里方括号中的数字，后面一个制表符（Tab），再写整段新的字：\n"
            + "12\t第 12 段整段换成这些字\n12+\t在第 12 段后面加一段，样子照第 12 段\n12+15\t也是加在第 12 段后面，样子照第 15 段\n12-\n行12+\t甲\t乙\n行12-\n"
            + "“12-”是删掉第 12 段；“行12+”是在第 12 段所在的那行表格后面加一行，一格一个；“行12-”是删掉那行表格。段落里面换行写 ↵；〔图1〕〔公式1〕这样的是动不了的东西，照抄留着。编号一直按原文的，不会因为前面加了、删了就变。\n"
            + "页眉页脚列在原文后面，也有编号，照样改；没列出来就是还没有，这样加，每页都有，平时居中，要靠边就写“页脚 靠右”：\n页眉\t公司内部资料\n页脚\t第 〔页码〕 页，共 〔总页数〕 页\n"
            + "〔页码〕〔总页数〕会变成自己会变的数字，原来就有的照抄留着。加批注这样写，前一行对着第 12 段里的那几个字（照抄原文），后一行对着整段：\n批注12“三十日”\t和第 5 段写的六十日对不上\n批注12\t这一段缺违约责任\n"
            + "已经有的批注列在最后，只能看，改不了也删不了，用户要的话在最后说一声。\n");
        if (all.Any(s => s.Change.Length > 0 && Office.End(s.To) == ".xlsx")) o.Append("Excel 的改动这样写，一行一格，表名、感叹号、格子，后面一个制表符（Tab），再写新内容；没提到的原样留着：\n"
            + "Sheet1!B3\t1280\nSheet1!B9\t=SUM(B2:B8)\n+汇总\n汇总!A1\t名称\n“+汇总”是加一张叫汇总的新表。内容空着就是清掉那一格。要加行，就接着最后一行往下写。" + Cells + "换颜色、加粗这样写，内容不用再写一遍：\n" + Dye
            + "原来就有颜色、加粗的格子，列在每张表的后面。插行、删行、图表、边框、列宽改不了，用户要的话在最后说一声。\n");
        return o.ToString();
    }
    /// 草稿对着的是哪个文件，写给用户看。抄本就是空的
    public string Real(string path) {
        var s = all.FirstOrDefault(x => Gate.Same(x.Whole, path) || Gate.Same(x.Change, path));
        if (s != null) return s.To;
        var l = lots.FirstOrDefault(x => Gate.Under(path, x.At));
        return l == null ? "" : Path.Combine(l.Job.Place, Name(path));
    }
    public Job Whose(string path) {
        var s = all.FirstOrDefault(x => Gate.Same(x.Whole, path) || Gate.Same(x.Change, path));
        var l = lots.FirstOrDefault(x => Gate.Under(path, x.At));
        return s != null ? s.Job : l != null ? l.Job : null;
    }
    public void Wrote(string path) { lock (done) done.Add(path); }
    /// 它最后说的话里要是还提到草稿的名字，换成真的名字
    public static string Plain(string say) { return Regex.Replace(say, @"(?i)(\.(?:docx|xlsx|pdf))\.(?:md|csv)(?![A-Za-z0-9])", "$1"); }
    /// 草稿的名字去掉最后那截，就是真的名字
    static string Name(string path) { string n = Path.GetFileName(path), bare = Path.GetFileNameWithoutExtension(n); return Office.Makes(bare) ? bare : n; }

    // ---- 变成真的文件 ----
    /// whole：助手从头做到尾了。中途断了的，只做它写完了的那几份。在后台做
    public void Make(bool whole, Action<string> at) {
        Func<string, bool> good = p => { lock (done) return p.Length > 0 && File.Exists(p) && (whole || done.Contains(p)); };
        foreach (var x in all) {
            var s = x;
            string from = s.Change.Length > 0 ? s.Change : s.Whole;
            if (!good(from)) {
                if (from != s.Whole && good(s.Whole)) Bad[s.Job] = "它把全部内容重写了一遍，没有只写改动。用了的话原来的排版会没，就没有动“" + Path.GetFileName(s.To) + "”";
                continue;
            }
            at(Path.GetFileName(s.To));
            Try(s.Job, s.To, () => {
                if (s.Fresh && File.Exists(s.To)) throw new UserError("“" + Path.GetFileName(s.To) + "”刚刚已经有了，没有盖掉它");
                if (from == s.Whole) { Says[s.To] = Office.Create(Text(from), s.To, room); return; }
                int n = Office.Change(s.From, Text(from), s.To, room);
                if (n > 0) Says[s.To] = (s.From == s.To ? "共 " : "照原来的改了 ") + n + " 处";
            });
        }
        foreach (var x in lots) {
            var l = x;
            foreach (string f in Directory.Exists(l.At) ? Directory.GetFiles(l.At, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).ToList() : new List<string>()) {
                string from = f, to = Gate.Free(Path.Combine(l.Job.Place, Name(f)), new string[0]);
                if (!good(from) || !Gate.Text(from)) continue;
                at(Path.GetFileName(to));
                Try(l.Job, to, () => {
                    if (Office.Makes(to)) Says[to] = Office.Create(Text(from), to, room); else File.Copy(from, to);
                    Made.Add(new KeyValuePair<Job, string>(l.Job, to));
                });
            }
        }
    }
    static string Text(string path) { return File.ReadAllText(path); }
    void Try(Job j, string to, Action work) {
        string why = "";
        try { work(); }
        catch (UserError e) { why = e.Message; }
        catch (IOException) { why = "“" + Path.GetFileName(to) + "”写不进去"; }
        catch (UnauthorizedAccessException) { why = "“" + Path.GetFileName(to) + "”不让写"; }
        if (why.Length > 0 && !Bad.ContainsKey(j)) Bad[j] = why;
    }
}
