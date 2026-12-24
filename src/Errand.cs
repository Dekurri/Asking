// 交给助手的一件任务：要做哪几件、勾了哪些、做到哪了、结果怎么样。只有内容，不管怎么做和怎么显示。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// Look：正在列清单；List：等用户勾；Run：正在做；Done：做完了或停下了；Off：没有做
enum Step { Look, List, Run, Done, Off }

/// 清单上的一件
class Job {
    public string Title = "", Detail = "";
    public List<string> Names = new List<string>(), Paths = new List<string>(), // 助手写的文件名；放好以后的完整路径
        Reads = new List<string>(),                                             // 要先读的文件，只看不改。文件夹最后带反斜杠
        Made = new List<string>(),                                              // 名字没定的那种，做的时候新建出来的
        Same = new List<string>(),                                              // 原来就有，它看过、没有改动的
        Was = new List<string>();                                               // 另存一份以前的 Names，一一对应。空的就是没有另存
    public string Into = "", Place = "";                                        // 要新建好几个文件，名字还说不出来：放在哪个文件夹（. 就是工作区）；完整路径
    public string Web = "";                                                     // 要上网查什么。空的就是不用
    public bool On, Old, Did;                                                   // Old：会改动已有的文件；Did：做好了
    public string Cannot = "", Result = "";                                     // Cannot：这一版做不了的原因
    [ScriptIgnore] public bool Now, Seen, Slip;                                 // Now：正在做这件；Seen：看过文件夹里的情况了；Slip：写的时候出过错
    [ScriptIgnore] public string At = "";                                       // 正在写哪个文件
    /// 它看过，觉得一个都不用改。不算做好了，也不算没做成
    [ScriptIgnore] public bool Fine { get { return !Did && Same.Count > 0; } }
    /// 能替用户勾上的：只新建、名字说得出来、不上网
    [ScriptIgnore] public bool Safe { get { return Cannot.Length == 0 && !Old && Into.Length == 0 && Web.Length == 0; } }
    /// 另存了一份的，原来那几个在哪。它们不能动
    public List<string> Spared(string folder) { return Was.Where((n, i) => n != Names[i]).Select(n => Gate.Full(n, folder)).ToList(); }
    /// 不另存了，还是原来那几个文件
    public void Back(string folder) {
        if (Was.Count == 0) return;
        var own = Spared(folder);
        Reads.RemoveAll(own.Contains);
        Names = Was;
        Was = new List<string>();
    }
    /// 已经有的不动，换个没人用的名字。used：别的几件要写的
    public void Fork(string folder, IEnumerable<string> used) {
        Back(folder);
        var taken = new HashSet<string>(used.Concat(Names.Select(n => Gate.Full(n, folder) ?? "")), StringComparer.OrdinalIgnoreCase);
        var all = new List<string>();
        foreach (string n in Names) {
            string p = Gate.Full(n, folder), to = p;
            if (p == null || !File.Exists(p)) { all.Add(n); continue; }
            for (int i = 2; taken.Contains(to) || File.Exists(to) || Directory.Exists(to); i++)
                to = Path.Combine(Path.GetDirectoryName(p), Path.GetFileNameWithoutExtension(p) + " (" + i + ")" + Path.GetExtension(p));
            taken.Add(to);
            all.Add(Gate.Under(to, folder) ? to.Substring(folder.TrimEnd('\\').Length + 1) : to); // 在工作区里的，换工作区时要跟着走
        }
        Was = Names;
        Names = all;
        Reads.AddRange(Spared(folder).Where(p => Gate.Shut(p).Length == 0)); // 可能要照着原来的改
    }
    /// 放到这个文件夹里会是什么情况
    public void Put(string folder) {
        Paths = Names.Select(n => Gate.Full(n, folder) ?? "").ToList();
        Place = Into.Length > 0 ? Gate.Full(Into, folder) ?? "" : "";
        // 网络上的，用户自己选了那个文件夹才行
        Func<string, bool> away = p => p.Length == 0 || Gate.Far(p) && !Gate.Same(p, folder) && !Gate.Under(p, folder);
        bool lost = Paths.Any(away) || Into.Length > 0 && away(Place);
        Old = !lost && Paths.Any(File.Exists);
        Cannot = Paths.Count == 0 && Into.Length == 0 ? "这一版只会新建和改文字类的文件，这件还做不了"
            : lost || Paths.Any(p => !Gate.Fits(Path.GetDirectoryName(p))) || Into.Length > 0 && !Gate.Fits(Place) ? "这个地方不能动"
            : Paths.Any(p => !Gate.Text(p)) ? "这一版只会写 csv、md 和 txt" : "";
        string shut = Reads.FirstOrDefault(p => Gate.Shut(p).Length > 0);
        if (Cannot.Length == 0 && shut != null) Cannot = "要读的“" + FolderMenu.Brief(shut, folder) + "”" + Gate.Shut(shut);
    }
    [ScriptIgnore] public string Files { get { return string.Join("、", Paths.Select(Path.GetFileName)); } }
    /// 归它写的：名字定了的，和做的时候才有名字的
    [ScriptIgnore] public List<string> All { get { return Paths.Concat(Made).ToList(); } }
}

class Errand {
    public string Task = "", Folder = "";              // Folder：工作区。空的就是还没选
    public List<string> Given = new List<string>();    // 用户拖进来的文件和文件夹
    public Step Step;
    public bool Typed;                                 // 用户自己打的那句话，不是点“交给助手…”来的
    public List<Job> Jobs = new List<Job>();
    public List<string> Stopped = new List<string>(),  // 它想做，没让它做的
        Loose = new List<string>(),                    // 它没来问就做了的：用户在助手自己那里允许过
        Peeked = new List<string>(),                   // 另外看了的：上了什么网；没来问就读了什么
        Extra = new List<string>(),                    // 清单外、允许了的文件
        Barred = new List<string>();                   // Stopped 里面，哪个等级都不会放行的
    public List<Wish> Wishes = new List<Wish>(),       // 它想做、清单上没写的，用户点一下就能接着做
        Granted = new List<Wish>();                    // 用户后来点了让它做的
    public string Said = "", Kept = "", Error = "";    // Said：它最后说的话；Kept：备份在哪；Error：没做完的原因
    public bool Halted;                                // 用户叫停的
    [ScriptIgnore] public Rule Rule;
    [ScriptIgnore] public Want Asking;                 // 正等用户点头的那一步
    [ScriptIgnore] public string Tip = "";             // 清单上要特别说的一句
    [ScriptIgnore] public Choices Can = new Choices(); // 助手能用哪些模型
    [ScriptIgnore] public int Stamp;                   // 变一次加一，界面看它要不要重画
    public void Touch() { Stamp++; }
    /// 还没有工作区，等用户选
    [ScriptIgnore] public bool Homeless { get { return Step == Step.Look && Folder.Length == 0; } }

    [ScriptIgnore] public List<Job> Todo { get { return Jobs.Where(j => j.On).ToList(); } }
    [ScriptIgnore] public List<Job> Left { get { return Jobs.Where(j => !j.On).ToList(); } }
    public void Stop(string what, bool barred = false) {
        if (!Stopped.Contains(what)) Stopped.Add(what);
        if (barred && !Barred.Contains(what)) Barred.Add(what);
        Touch();
    }
    public void Peek(string what) { if (Peeked.Count < 50 && !Peeked.Contains(what)) Peeked.Add(what); Touch(); }
    /// 拦下了，用户点头就能做的。上网只算一样，查了几次都写在一起
    public void Miss(IEnumerable<Wish> all) {
        foreach (var w in all) {
            var had = Wishes.FirstOrDefault(x => x.Kind == w.Kind && (w.Kind == "web" || Gate.Same(x.What, w.What)));
            if (had == null) Wishes.Add(w);
            else if (w.Kind == "web" && !had.What.Contains(w.What) && had.What.Length < 200) had.What += "；" + w.What;
        }
        Touch();
    }
    /// 点了有没有用：还有没做完的，或者要多写一个文件
    [ScriptIgnore] public bool More { get { return Wishes.Count > 0 && (Todo.Any(j => !j.Did) || Wishes.Any(w => w.Kind == "write")); } }
    [ScriptIgnore] public bool Ready { get { return Wishes.Any(w => w.On) && (Todo.Any(j => !j.Did) || Wishes.Any(w => w.On && w.Kind == "write")); } }
    /// 用户让它做勾上的这几样，接着做。没有要接着做的，或者文件刚刚变了，就返回 false
    public bool Grant() {
        var moved = Wishes.Where(w => w.Look()).ToList();
        foreach (var w in moved) w.On = !w.Old;
        if (moved.Count > 0) Touch();
        if (moved.Count > 0 || !Ready) return false;
        Granted.AddRange(Wishes.Where(w => w.On));
        Wishes.Clear();
        Stopped.Clear();
        Barred.Clear();
        Error = Said = "";
        Halted = false;
        return true;
    }
    /// 换个工作区。会改动已有文件的、名字还没定的、要上网的，不替用户勾
    public void Move(string folder) {
        if (!Gate.Same(folder, Folder)) foreach (var j in Jobs) j.Back(Folder); // 换了地方，同名的不一定还在
        Folder = folder;
        foreach (var j in Jobs) {
            bool was = j.Old, fresh = !j.Seen;
            j.Put(folder);
            j.Seen = true;
            if (j.Cannot.Length > 0 || j.Old && !was) j.On = false; else if (fresh || was && !j.Old) j.On = j.Safe;
        }
        Touch();
    }
    /// 会改动已有文件的那件：另存一份，不动原来的。已经另存了的，换回去
    public void Fork(Job j) {
        bool back = j.Was.Count > 0 && !j.Old; // 另存的名字又被占了，就再换一个
        if (back) j.Back(Folder); else j.Fork(Folder, Jobs.Where(x => x != j).SelectMany(x => x.Paths));
        j.Put(Folder);
        j.On = !back && j.Cannot.Length == 0 && !j.Old && (j.On || j.Safe);
        Touch();
    }

    /// 读助手列的清单。看不懂就返回 false
    public bool Read(string text) {
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        var all = a < 0 || b < a ? null : Json.Parse(new JavaScriptSerializer(), text.Substring(a, b - a + 1));
        if (all == null || !(Json.Get(all, "tasks") is System.Collections.ArrayList)) return false;
        Jobs = Json.Each(all, "tasks").Take(8).Select(x => new Job {
            Title = Line(Json.Str(x, "title"), 40), Detail = Line(Json.Str(x, "detail"), 160),
            Names = Json.Each(x, "files").Select(f => (f as string ?? "").Trim()).Concat(new[] { Json.Str(x, "file").Trim() }).Where(f => f.Length > 0).Distinct().ToList(),
            Reads = Json.Each(x, "reads").Select(f => (f as string ?? "").Trim()).Where(f => f.Length > 0).Take(8).ToList(),
            Into = Json.Str(x, "into").Trim(), Web = Line(Json.Str(x, "web"), 80)
        }).Where(j => j.Title.Length > 0).ToList();
        string to = Json.Str(all, "folder").Trim();
        if (to.Length > 0) { // 用户说了放在别处：文件跟着去，工作区还是用户选的那个
            to = Gate.Full(to, Folder);
            if (!Gate.Fits(to) || Gate.Far(to) && !Gate.Same(to, Folder) && !Gate.Under(to, Folder)) Tip = "你说的那个文件夹不能放，先放在工作区里";
            else if (!Gate.Same(to, Folder)) foreach (var j in Jobs) {
                j.Names = j.Names.Select(n => Gate.Full(n, to) ?? n).ToList();
                if (j.Into.Length > 0) j.Into = Gate.Full(j.Into, to) ?? j.Into;
            }
        }
        foreach (var j in Jobs.Where(j => j.Into.Length > 0)) { // 就在工作区里的，换工作区时要跟着走
            string full = Gate.Full(j.Into, Folder) ?? "";
            if (Gate.Same(full, Folder)) j.Into = "."; else if (Gate.Under(full, Folder)) j.Into = full.Substring(Folder.TrimEnd('\\').Length + 1);
        }
        Sift();
        if (Tip.Length == 0 && word.IsMatch(Task) && Jobs.Any(j => j.Names.Any(n => n.EndsWith(".md", StringComparison.OrdinalIgnoreCase)))) Tip = "这一版还不会写 Word，先写成 md";
        Move(Folder);
        return true;
    }
    static readonly Regex word = new Regex(@"(?i)(?<![a-z])docx?(?![a-z])|word\s*(文|格|版)|[成为出个份]\s*word(?![a-z])");
    /// 要读的：换成完整路径。找不到的，用户提过名字才留着提醒，别的是助手乱写的；要改的那个文件自己、前一件会写出来的，不用另外写
    void Sift() {
        Func<Job, IEnumerable<string>> makes = j => j.Names.Select(n => Gate.Full(n, Folder));
        var made = Jobs.SelectMany(makes).ToList();
        var same = StringComparer.OrdinalIgnoreCase;
        foreach (var j in Jobs) {
            var own = makes(j).ToList();
            j.Reads = j.Reads.Select(r => Gate.Mark(Gate.Full(r, Folder) ?? "")).Where(r => r.Length > 0 && !own.Contains(r, same)
                && (Gate.There(r) || !made.Contains(r, same) && Task.IndexOf(Path.GetFileName(r), StringComparison.OrdinalIgnoreCase) >= 0)).Distinct(same).ToList();
        }
        // 用户拖进来的，就是要给它看的。清单上漏了，就补到每一件里
        foreach (string g in Given.Select(Gate.Mark).Where(g => !made.Contains(g, same) && !Jobs.Any(j => j.Reads.Any(r => Gate.Same(r, g) || Gate.Under(r, g)))).ToList())
            foreach (var j in Jobs.Where(j => j.Names.Count > 0 || j.Into.Length > 0)) j.Reads.Add(g);
    }
    static string Line(string s, int most) { s = Regex.Replace(s, @"\s+", " ").Trim(); return s.Length > most ? s.Substring(0, most) + "…" : s; }

    /// 写成一段话：存进历史，也让模型接着聊时知道做了什么
    public string Sum() {
        if (Step == Step.Off) return Folder.Length == 0 ? "没有选工作区，什么都没做。" : "清单列好了，用户没有开始，什么都没做。";
        var o = new StringBuilder();
        var did = Todo.Where(j => j.Did).ToList();
        var fine = Todo.Where(j => j.Fine).ToList();
        var not = Todo.Where(j => !j.Did && !j.Fine).ToList();
        o.Append(did.Count > 0 ? "助手做好了 " + did.Count + " 件：" : fine.Count > 0 && not.Count == 0 ? "助手看过了，没有改动。" : "助手没有做成。");
        foreach (var j in did) o.Append("\n- " + j.Title + "：" + string.Join("、", j.All.Take(20)) + (j.Result.Length > 0 ? "（" + j.Result + "）" : ""));
        if (fine.Count > 0) o.Append("\n原来就有，助手觉得不用改：" + string.Join("、", fine.SelectMany(j => j.Paths)));
        if (not.Count > 0) o.Append("\n没做完：" + string.Join("、", not.Select(j => j.Title + (j.Made.Count > 0 ? "（已经新建了 " + j.Made.Count + " 个文件）" : ""))));
        if (Error.Length > 0) o.Append("\n原因：" + Error); else if (Halted) o.Append("\n用户叫停了。");
        if (Left.Count > 0) o.Append("\n用户没勾，没有做：" + Names(Left));
        if (Extra.Count > 0) o.Append("\n清单外、允许了的：" + string.Join("、", Extra));
        if (Stopped.Count > 0) o.Append("\n没让它做的：" + string.Join("；", Stopped));
        if (Wishes.Count > 0) o.Append("\n清单上没写、先拦下的：" + string.Join("；", Wishes.Select(w => Plain[w.Kind] + w.What)));
        if (Loose.Count > 0) o.Append("\n它没来问就做了的：" + string.Join("；", Loose));
        if (Peeked.Count > 0) o.Append("\n另外看了的：" + string.Join("；", Peeked));
        if (Said.Length > 0) o.Append("\n助手说：" + Said);
        return o.ToString();
    }
    static readonly Dictionary<string, string> Plain = new Dictionary<string, string> { { "read", "读 " }, { "write", "写 " }, { "web", "上网：" } };
    public static string Names(IEnumerable<Job> jobs) { return string.Join("、", jobs.Select(j => j.Title)); }
}

/// 一个能选的：Id 是给助手的，Name 是给人看的
class Choice { public string Id = "", Name = ""; }
/// 助手现在用哪个模型、想多深，还能换成什么
class Choices {
    public List<Choice> Models = new List<Choice>(), Levels = new List<Choice>();
    public string Model = "", Level = "";
    public static string Name(IEnumerable<Choice> all, string id) { return all.Where(c => c.Id == id).Select(c => c.Name).FirstOrDefault() ?? id; }
}

/// 对着文件看它到底做没做。不听助手自己说
class Proof {
    readonly Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public Proof(IEnumerable<string> paths) { foreach (string p in paths) before[p] = Mark(p); }
    /// 文件的样子：大小和内容。没有就是空的
    static string Mark(string path) {
        try {
            if (!File.Exists(path)) return "";
            using (var h = System.Security.Cryptography.SHA256.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Convert.ToBase64String(h.ComputeHash(f));
        }
        catch (IOException) { return "?"; } catch (UnauthorizedAccessException) { return "?"; }
    }
    bool Fresh(string path) { string was; return before.TryGetValue(path, out was) && was.Length == 0; }
    /// whole：从头做到尾，中途没断。名字没定的那种，不知道该有几个，断了就不能算做好
    /// free：没人拦它，也没出错。这时还没动的，就是它看过、觉得不用动
    public void Check(Job j, bool whole, bool free) {
        j.Now = false;
        j.Made.RemoveAll(p => Mark(p).Length == 0);
        var same = j.Paths.Where(p => Mark(p) == before[p]).ToList();
        bool ok = j.Paths.All(p => Mark(p).Length > 0) && (j.Into.Length == 0 || whole && j.Made.Count > 0)
            && (same.Count == 0 || free && same.All(p => before[p] != "?")); // 读不出来的，说不准动没动
        j.Same = ok ? same : new List<string>();
        j.Did = ok && j.All.Count > same.Count;
        foreach (string p in j.Made) Sign(p);
        if (!j.Did) return;
        foreach (string p in j.Paths.Where(Fresh)) Sign(p);
        var wrote = j.All.Except(same).ToList();
        j.Result = (wrote.Any(p => before.ContainsKey(p) && !Fresh(p)) ? "改好了，" : "") + (j.Made.Count > 1 ? "新建了 " + j.Made.Count + " 个文件" : string.Join("；", wrote.Select(Tell)))
            + (same.Count > 0 ? "；没有改动：" + string.Join("、", same.Select(Path.GetFileName)) : "");
    }
    /// 新的 csv 里有中文时，在最前面加个记号，Excel 打开才不会乱码
    static void Sign(string path) {
        if (Path.GetExtension(path).ToLowerInvariant() != ".csv") return;
        try {
            var all = File.ReadAllBytes(path);
            if (all.Length >= 3 && all[0] == 0xEF && all[1] == 0xBB || all.All(b => b < 128)) return;
            new UTF8Encoding(false, true).GetString(all); // 不是 UTF-8 的就别动
            File.WriteAllBytes(path, new byte[] { 0xEF, 0xBB, 0xBF }.Concat(all).ToArray());
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { } catch (DecoderFallbackException) { }
    }
    static string Tell(string path) {
        try {
            string text = File.ReadAllText(path);
            if (Path.GetExtension(path).ToLowerInvariant() == ".csv") {
                var rows = text.Split('\n').Where(r => r.Trim().Length > 0).ToList();
                return rows.Count == 0 ? "空的" : "表头加 " + (rows.Count - 1) + " 行数据";
            }
            int n = text.Count(c => !char.IsWhiteSpace(c));
            return n == 0 ? "空的" : "全文 " + n + " 个字";
        }
        catch (IOException) { return "读不出来"; } catch (UnauthorizedAccessException) { return "读不出来"; }
    }
}
