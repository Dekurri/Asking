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

/// 这一件是哪种事。Write：新建、改动文件；Get：下载；Move：改名、移动；Drop：删除；Run：运行命令。写文件和跑命令靠助手，别的 Asking 自己来
enum Act { Write, Get, Move, Drop, Run }
/// 挪一个文件或文件夹：从哪到哪。删除的没有 To
class Hop { public string From = "", To = ""; public bool Did; }

/// 清单上的一件
class Job {
    public string Title = "", Detail = "";
    public Act Act;
    public List<Hop> Asks = new List<Hop>(), Hops = new List<Hop>();            // 助手写的，To 在工作区里的只写里面那一段；放好以后的，动得了的才在里面
    public List<string> Skips = new List<string>();                             // 动不了的，和为什么
    public string Link = "";                                                    // 直接下载的地址。空的就是做的时候再上网找
    public List<string> Names = new List<string>(), Paths = new List<string>(), // 助手写的文件名；放好以后的完整路径
        Reads = new List<string>(),                                             // 要先读的文件，只看不改。文件夹最后带反斜杠
        Made = new List<string>(),                                              // 名字没定的那种，做的时候新建出来的
        Same = new List<string>(),                                              // 原来就有，它看过、没有改动的
        Blind = new List<string>(),                                             // 要看的文件夹里读不了的，带着为什么
        Was = new List<string>();                                               // 另存一份以前的 Names，一一对应。空的就是没有另存
    public string Into = "", Place = "";                                        // 要新建好几个文件，名字还说不出来：放在哪个文件夹（. 就是工作区）；完整路径
    [ScriptIgnore] public string Base = "";                                     // 助手说：做的是哪个已有文件的改过版
    public string Web = "";                                                     // 要上网查什么。空的就是不用
    public bool On, Old, Did, Anew;                                             // Old：会改动已有的文件；Did：做好了；Anew：用户说了要从头重写，原来的排版不要了
    public string No = "", Cannot = "", Result = "", Why = "";                  // No：助手自己说做不了；Cannot：勾不了的原因；Why：勾了，没做成的原因
    [ScriptIgnore] public bool Now, Seen, Slip, Held;                           // Now：正在做这件；Seen：看过文件夹里的情况了；Slip：写的时候出过错；Held：草稿写好了，等着变成真的文件
    [ScriptIgnore] public string At = "";                                       // 正在写哪个文件
    /// 它看过，觉得一个都不用改。不算做好了，也不算没做成
    [ScriptIgnore] public bool Fine { get { return !Did && Same.Count > 0; } }
    /// 能替用户勾上的：只新建、名字说得出来、不上网；或者只是挪个地方，随时能挪回来
    [ScriptIgnore] public bool Safe { get { return Cannot.Length == 0 && !Old && Into.Length == 0 && Web.Length == 0 && (Act == Act.Write || Act == Act.Move); } }
    /// 会把已有的 Word、Excel 整个换掉：排版和图都没了，清单上要说清楚
    [ScriptIgnore] public bool Redo { get { return Anew && Old && Act == Act.Write && Paths.Any(p => Office.Makes(p) && Gate.Has(p)); } }
    /// Asking 自己来的，不用助手
    [ScriptIgnore] public bool Own { get { return Act == Act.Get || Act == Act.Move || Act == Act.Drop; } }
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
            string p = Gate.Full(n, folder);
            if (p == null || !File.Exists(p)) { all.Add(n); continue; }
            string to = Gate.Free(p, taken);
            taken.Add(to);
            all.Add(Inside(to, folder));
        }
        Was = Names;
        Names = all;
        Reads.AddRange(Spared(folder).Where(p => Gate.Shut(p).Length == 0)); // 可能要照着原来的改
    }
    /// 在工作区里的，只留里面那一段：换工作区时要跟着走
    public static string Inside(string path, string folder) { return Gate.Under(path, folder) ? path.Substring(folder.TrimEnd('\\').Length + 1) : path; }
    /// 放到这个文件夹里会是什么情况。coming：前面几件会做出来的
    public void Put(string folder, ICollection<string> coming) {
        if (No.Length > 0) { Cannot = No; return; }
        if (Act == Act.Move || Act == Act.Drop) { Carry(folder, coming); return; }
        Paths = Names.Select(n => Gate.Full(n, folder) ?? "").ToList();
        Place = Into.Length > 0 ? Gate.Full(Into, folder) ?? "" : "";
        // 网络上的，用户自己选了那个文件夹才行
        Func<string, bool> away = p => p.Length == 0 || Gate.Far(p) && !Gate.Same(p, folder) && !Gate.Under(p, folder);
        bool lost = Paths.Any(away) || Into.Length > 0 && away(Place);
        if (!lost) Paths = Paths.Select(p => Act == Act.Get || Act == Act.Write && Office.Drawn(p) && File.Exists(p) ? Gate.Free(p, coming) : p).ToList(); // 下载的、做成 PDF 的，有同名的就换个名字，不盖掉
        Old = !lost && Act != Act.Get && Paths.Any(File.Exists);
        Cannot = Paths.Count == 0 && Into.Length == 0 && Act != Act.Run ? "没说清楚要写哪个文件，做不了。换个说法再试"
            : lost ? "这个地方不能动" : Paths.Concat(new[] { Place }).Any(p => p.Length > 0 && Gate.Gone(p)) ? "要放的那个盘没找到"
            : Paths.Any(p => !Gate.Takes(Path.GetDirectoryName(p))) || Into.Length > 0 && !Gate.Takes(Place) ? "这个地方不能动"
            : Into.Length > 0 && Act != Act.Get && Gate.Root(Place) ? "好几个名字没定的文件，不能直接放在盘的最外面。说一个文件夹再试"
            : Act == Act.Write && Paths.Any(p => !Gate.Makes(p)) ? Paths.Select(Office.Never).Where(s => s.Length > 0).Select(s => "这个文件" + s).FirstOrDefault() ?? "只会写 Word、Excel、PDF、csv、md 和 txt" : "";
        // 命令什么文件都能用；助手自己看的，得是读得出来的
        Func<string, string> closed = p => { string s = Gate.Shut(p); return s.Length > 0 || p.EndsWith("\\") || Act == Act.Run ? s : Office.Shut(p); };
        string shut = Reads.FirstOrDefault(p => closed(p).Length > 0);
        if (Cannot.Length == 0 && shut != null) Cannot = "要读的“" + FolderMenu.Brief(shut, folder) + "”" + closed(shut);
    }
    /// 一个个看能不能动、放到哪。动不了的单独说，不耽误别的
    void Carry(string folder, ICollection<string> coming) {
        var same = StringComparer.OrdinalIgnoreCase;
        var used = new HashSet<string>(coming, same);
        var gone = new HashSet<string>(same);
        Hops = new List<Hop>();
        Skips = new List<string>();
        foreach (var a in Asks.GroupBy(x => x.From, same).Select(g => g.First())) {
            string from = a.From, to = Act == Act.Drop ? "" : Gate.Full(a.To, folder) ?? "";
            string why = coming.Contains(from) ? "" : Gate.Pinned(from, folder);
            if (why.Length == 0 && Act == Act.Move) {
                why = from == to ? "已经是这样了" : Gate.Lands(from, to, folder);
                if (why.Length == 0 && !Gate.Same(from, to)) to = Gate.Free(Directory.Exists(from) ? to + "\\" : to, used, gone);
                used.Add(to);
            }
            if (why.Length > 0) { Skips.Add("“" + (from.Length > 0 ? Path.GetFileName(from) : "?") + "”" + why); continue; }
            gone.Add(from);
            Hops.Add(new Hop { From = from, To = to });
        }
        Cannot = Hops.Count > 0 ? "" : Skips.Count > 0 ? Skips[0] : "没说清楚要动哪个，做不了。换个说法再试";
        if (Cannot.Length > 0 && Skips.Count > 0) Skips.RemoveAt(0);
    }
    /// 做完会多出来的
    [ScriptIgnore] public IEnumerable<string> Yields { get { return Cannot.Length > 0 ? new List<string>() : Act == Act.Move ? Hops.Select(h => h.To) : Paths; } }
    /// 几个名字，太多就只写前几个
    public static string Few(IEnumerable<string> names, int most = 3) { var all = names.ToList(); return string.Join("、", all.Take(most)) + (all.Count > most ? " 等 " + all.Count + " 个" : ""); }
    /// 做成了什么，写成一句
    public string Told() {
        var done = Hops.Where(h => h.Did).ToList();
        return Act == Act.Move ? Few(done.Select(h => h.From + " → " + h.To), 20) + (Result.Length > 0 ? "（" + Result + "）" : "") : Act == Act.Drop ? "放进了回收站：" + Few(done.Select(h => h.From), 20)
            : string.Join("、", All.Take(20)) + (Result.Length == 0 ? "" : All.Count > 0 ? "（" + Result + "）" : Result);
    }
    [ScriptIgnore] public string Files { get { return string.Join("、", Paths.Select(Path.GetFileName)); } }
    /// 归它写的：名字定了的，和做的时候才有名字的
    [ScriptIgnore] public List<string> All { get { return Paths.Concat(Made).ToList(); } }
}

class Errand {
    public string Task = "", Folder = "";              // Folder：工作区。空的就是还没选
    public List<string> Given = new List<string>();    // 用户拖进来的文件和文件夹
    [ScriptIgnore] public List<string> Met = new List<string>(); // 这次对话前面碰过的文件，新的在前
    public Step Step;
    public bool Typed;                                 // 用户自己打的那句话，不是点“交给助手…”来的
    public List<Job> Jobs = new List<Job>();
    public List<string> Stopped = new List<string>(),  // 它想做，没让它做的
        Loose = new List<string>(),                    // 它没来问就做了的：用户在助手自己那里允许过
        Peeked = new List<string>(),                   // 另外看了的：上了什么网；没来问就读了什么
        Extra = new List<string>(),                    // 清单外、允许了的文件
        Ran = new List<string>(),                      // 用户点了头、运行过的命令
        Stuck = new List<string>(),                    // 撤回时退不回去的
        Unread = new List<string>(),                   // 要看、可是没读到或没读全的，带着为什么
        Barred = new List<string>(),                   // Stopped 里面，哪个等级都不会放行的
        Also = new List<string>();                     // 清单外，它在工作区里删了什么、挪了什么
    public string By = "";                             // 交给了哪个助手。以前没记，就是 agy
    [ScriptIgnore] public string Name { get { return Agent.Of(By).Name; } }
    public List<Wish> Wishes = new List<Wish>(),       // 它想做、清单上没写的，用户点一下就能接着做
        Granted = new List<Wish>();                    // 用户后来点了让它做的
    public string Said = "", Kept = "", Error = "";    // Said：它最后说的话；Kept：备份在哪；Error：没做完的原因
    public bool Halted, Undone;                        // Halted：用户叫停的；Undone：做完又撤回了
    public List<Trace> Trail = new List<Trace>();      // 一步步动过什么，好撤回
    [ScriptIgnore] public bool Undoing;                // 正在撤回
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
    /// 拦下了，用户点头就能做的。上网和命令各只算一样，几次都写在一起
    public void Miss(IEnumerable<Wish> all) {
        foreach (var w in all) {
            var had = Wishes.FirstOrDefault(x => x.Kind == w.Kind && (w.Loose || Gate.Same(x.What, w.What)));
            if (had == null) Wishes.Add(w); else if (w.Kind == "move") had.To = w.To; // 改了主意，按后说的
            if (had != null && w.Loose && !had.What.Contains(w.What) && had.What.Length < 200) had.What += "；" + w.What;
        }
        Touch();
    }
    /// 它要删、要挪的，清单上有没有。null：没有；true：勾了，Asking 会来做；false：用户没勾
    public bool? Planned(Want w) {
        var act = w.Kind == "delete" ? Act.Drop : Act.Move;
        var all = w.Kind == "delete" ? w.Paths : new List<string> { w.From };
        if (w.Kind != "delete" && w.Kind != "move" || all.Count == 0 || all.Any(p => p.Length == 0)) return null;
        var its = all.Select(p => Jobs.FirstOrDefault(j => j.Act == act && j.Cannot.Length == 0 && j.Hops.Any(h => Gate.Same(h.From, p)))).ToList();
        return its.Any(j => j == null) ? null : (bool?)its.All(j => j.On);
    }
    /// 点了有没有用：还有没做完的，或者要多做一件
    [ScriptIgnore] public bool More { get { return !Undone && Wishes.Count > 0 && (Todo.Any(j => !j.Did) || Wishes.Any(w => w.Acts)); } }
    [ScriptIgnore] public bool Ready { get { return Wishes.Any(w => w.On) && (Todo.Any(j => !j.Did) || Wishes.Any(w => w.On && w.Acts)); } }
    /// 用户让它做勾上的这几样，接着做。没有要接着做的，或者文件刚刚变了，就返回 false
    public bool Grant() {
        var moved = Wishes.Where(w => w.Look()).ToList();
        foreach (var w in moved) w.On = !w.Old;
        if (moved.Count > 0) Touch();
        if (moved.Count > 0 || !Ready) return false;
        Granted.AddRange(Wishes.Where(w => w.On && !w.Own));
        var own = Wishes.Where(w => w.On && w.Own).ToList();
        Wishes.Clear();
        Stopped.Clear();
        Barred.Clear();
        Error = Said = "";
        Halted = false;
        // 删、挪和写 Word 这些，单独算一件，照清单上的规矩来：先看能不能动，做完能撤回。要删的几个合成一件，要挪的也是
        foreach (var g in own.GroupBy(w => w.Kind == "write" ? w.What : w.Kind)) {
            var j = g.First().Job();
            foreach (var w in g.Skip(1)) j.Asks.AddRange(w.Job().Asks);
            if (g.Count() > 1) j.Title += " 等 " + g.Count() + " 个";
            j.Put(Folder, Todo.Where(x => !x.Did).SelectMany(x => x.Yields).ToList());
            j.Seen = true;
            foreach (string s in j.Skips) Stop((j.Act == Act.Drop ? "删除" : "移动") + s);
            if (j.Cannot.Length > 0) Stop(j.Title + "（" + j.Cannot + "）"); else Jobs.Add(j);
        }
        return true;
    }
    /// 换个工作区。会改动已有文件的、名字还没定的、要上网的，不替用户勾
    public void Move(string folder) {
        if (!Gate.Same(folder, Folder)) foreach (var j in Jobs.Where(j => !j.Was.Where((n, i) => n != j.Names[i]).Any(Path.IsPathRooted))) j.Back(Folder); // 换了地方，同名的不一定还在。原来那个写着完整路径的，不受影响
        Folder = folder;
        var coming = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var j in Jobs) {
            bool was = j.Old, fresh = !j.Seen;
            j.Put(folder, coming);
            coming.UnionWith(j.Yields);
            j.Seen = true;
            if (j.Cannot.Length > 0 || j.Old && !was) j.On = false; else if (fresh || was && !j.Old) j.On = j.Safe;
        }
        Touch();
    }
    /// 会改动已有文件的那件：另存一份，不动原来的。已经另存了的，换回去
    public void Fork(Job j) {
        bool back = j.Was.Count > 0 && !j.Old; // 另存的名字又被占了，就再换一个
        if (back) j.Back(Folder); else j.Fork(Folder, Jobs.Where(x => x != j).SelectMany(x => x.Paths));
        j.Put(Folder, new string[0]);
        j.On = !back && j.Cannot.Length == 0 && !j.Old && (j.On || j.Safe);
        Touch();
    }

    /// 从一段话里找出那段 JSON。没有就是 null
    public static object Parse(string text) {
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        return a < 0 || b < a ? null : Json.Parse(new JavaScriptSerializer(), text.Substring(a, b - a + 1));
    }
    /// 读助手列的清单。看不懂就返回 false
    public bool Read(string text) {
        var all = Parse(text);
        if (all == null || !(Json.Get(all, "tasks") is System.Collections.ArrayList)) return false;
        Jobs = Json.Each(all, "tasks").Take(8).Select(x => new Job {
            Title = Line(Json.Str(x, "title"), 40), Detail = Line(Json.Str(x, "detail"), 160),
            Names = Json.Each(x, "files").Select(f => (f as string ?? "").Trim()).Concat(new[] { Json.Str(x, "file").Trim() }).Where(f => f.Length > 0).Distinct().ToList(),
            Act = Kind(x), Link = Fetch.Host(Json.Str(x, "url")).Length > 0 ? Json.Str(x, "url").Trim() : "", No = Json.Str(x, "do") == "no" ? Line("这件它做不了" + (Json.Str(x, "detail").Length > 0 ? "：" + Json.Str(x, "detail") : ""), 160) : "",
            Asks = Json.Each(x, "moves").Take(500).Select(h => new Hop { From = Json.Str(h, "from").Trim(), To = Json.Str(h, "to").Trim() }).ToList(),
            Reads = Json.Each(x, "reads").Select(f => (f as string ?? "").Trim()).Where(f => f.Length > 0).Take(8).ToList(),
            Into = Json.Str(x, "into").Trim(), Base = Json.Str(x, "base").Trim(), Web = Line(Json.Str(x, "web"), 80), Anew = Json.Yes(x, "anew")
        }).Where(j => j.Title.Length > 0).ToList();
        string to = Json.Str(all, "folder").Trim(), home = Folder; // home：没写完整的，算在哪个文件夹里
        if (to.Length > 0) { // 用户说了放在别处：文件跟着去，工作区还是用户选的那个
            to = Gate.Full(to, Folder);
            if (!Gate.Takes(to) || Gate.Far(to) && !Gate.Same(to, Folder) && !Gate.Under(to, Folder)) Tip = "你说的那个文件夹不能放，先放在工作区里";
            else if (!Gate.Same(home = to, Folder)) foreach (var j in Jobs) {
                j.Names = j.Names.Select(n => Gate.Full(n, to) ?? n).ToList();
                if (j.Into.Length > 0) j.Into = Gate.Full(j.Into, to) ?? j.Into;
            }
        }
        foreach (var j in Jobs.Where(j => j.Act == Act.Get)) {
            if (j.Names.Count == 0 && j.Into.Length == 0) j.Into = home; // 名字下载时才知道
            if (j.Link.Length == 0 && j.Web.Length == 0) j.Web = "找下载地址";
        }
        foreach (var j in Jobs.Where(j => j.Into.Length > 0)) {
            string full = Gate.Full(j.Into, Folder) ?? "";
            if (Gate.Same(full, Folder)) j.Into = "."; else if (full.Length > 0) j.Into = Job.Inside(full, Folder);
        }
        foreach (var j in Jobs) Aim(j, home);
        foreach (var j in Jobs.Where(j => j.Act == Act.Write)) Match(j);
        Sift();
        Move(Folder);
        return true;
    }
    /// 是哪种事。没写明的，看它填了什么
    static Act Kind(object x) {
        string s = Json.Str(x, "do").ToLowerInvariant();
        bool moves = Json.Each(x, "moves").Any();
        if (s == "run") return Act.Run;
        if (s == "delete" || moves && s != "move" && Json.Each(x, "moves").All(h => Json.Str(h, "to").Trim().Length == 0)) return Act.Drop;
        return s == "move" || moves ? Act.Move : s == "download" || s.Length == 0 && Json.Str(x, "url").Trim().Length > 0 ? Act.Get : Act.Write;
    }
    /// 要写的是不是已经有的文件：用户拖进来的、这次对话前面碰过的，多半不在工作区里，只按工作区去找，就会当成没有、从头新做一份，批注、图和排版全没了
    void Match(Job j) {
        Func<string, string> known = n => Given.Concat(Met).FirstOrDefault(p => string.Equals(Path.GetFileName(p), Path.GetFileName(n), StringComparison.OrdinalIgnoreCase) && File.Exists(p));
        Func<string, bool> bare = n => n.IndexOfAny(new[] { '\\', '/' }) < 0;
        j.Names = j.Names.Select(n => bare(n) && !Office.Drawn(n) && known(n) != null ? Job.Inside(known(n), Folder) : n).Distinct().ToList(); // 只写了名字，就是在那个文件上改
        // 做到别处去的：照着原来那个改
        var was = j.Names.Select(n => {
            string to = Gate.Full(n, Folder), from = j.Names.Count == 1 && j.Base.Length > 0 ? bare(j.Base) && known(j.Base) != null ? known(j.Base) : Gate.Full(j.Base, Folder) : known(n);
            return to != null && from != null && Office.Makes(to) && !Office.Drawn(to) && !File.Exists(to) && Office.End(from) == Office.End(to) && File.Exists(from) && Gate.Shut(from).Length == 0 ? from : n;
        }).ToList();
        if (was.SequenceEqual(j.Names)) return;
        j.Was = was;
        j.Reads.AddRange(j.Spared(Folder));
    }
    /// 从哪、到哪，都写成说得清的。From 是现成的东西，换了工作区也还在那；To 在工作区里的，要跟着工作区走
    void Aim(Job j, string home) {
        var bare = j.Asks.Select(h => h.To).Where(t => t.IndexOfAny(new[] { '\\', '/' }) < 0).GroupBy(t => t).Where(g => g.Count() > 1).Select(g => g.Key).ToList(); // 好几个都去同一个地方，那是文件夹
        foreach (var h in j.Asks) {
            string from = (Gate.Full(h.From, home) ?? "").TrimEnd('\\'), said = h.To, up = from.Length > 0 ? Path.GetDirectoryName(from) : null;
            h.From = from;
            if (said.Length == 0 || up == null) continue;
            bool plain = said.IndexOfAny(new[] { '\\', '/' }) < 0, dir = Directory.Exists(from);
            string to = Gate.Full(said, plain ? up : home) ?? ""; // 只写了名字，就是原地改名
            if (to.Length == 0) { h.To = ""; continue; }
            if (bare.Contains(said) || said.EndsWith("\\") || said.EndsWith("/") || Directory.Exists(to) && !Gate.Same(to, from)) to = Path.Combine(to, Path.GetFileName(from));
            else if (plain && !dir && Path.GetExtension(to).Length == 0) to += Path.GetExtension(from); // 漏写了后缀
            h.To = Gate.Same(Path.GetDirectoryName(to), up) ? to : Job.Inside(to, Folder);
        }
    }
    /// 要读的：换成完整路径。找不到的，用户提过名字才留着提醒，别的是助手乱写的；要改的那个文件自己、前一件会写出来的，不用另外写
    void Sift() {
        Func<Job, IEnumerable<string>> makes = j => j.Names.Select(n => Gate.Full(n, Folder));
        var made = Jobs.SelectMany(makes).Concat(Jobs.SelectMany(j => j.Asks.Where(h => h.To.Length > 0).Select(h => Gate.Full(h.To, Folder) ?? ""))).ToList();
        var same = StringComparer.OrdinalIgnoreCase;
        foreach (var j in Jobs) {
            var own = makes(j).ToList();
            var kept = own.Where(p => p != null && Office.Drawn(p) && Gate.Has(p)).ToList(); // 已经有的 PDF 改不了，只能照着它做一份新的，所以要读它
            own = own.Except(kept).ToList();
            if (j.Act == Act.Write) j.Reads.AddRange(kept);
            j.Reads = j.Reads.Select(r => Gate.Mark(Gate.Full(r, Folder) ?? "")).Where(r => r.Length > 0 && !own.Contains(r, same)
                && (Gate.There(r) || !made.Contains(r, same) && Task.IndexOf(Path.GetFileName(r), StringComparison.OrdinalIgnoreCase) >= 0)).Distinct(same).ToList();
        }
        // 用户拖进来的，就是要给它看的。清单上漏了，就补到每一件里
        foreach (string g in Given.Select(Gate.Mark).Where(g => !made.Contains(g, same) && !Jobs.Any(j => j.Reads.Any(r => Gate.Same(r, g) || Gate.Under(r, g)))).ToList())
            foreach (var j in Jobs.Where(j => j.Act == Act.Write && (j.Names.Count > 0 || j.Into.Length > 0) || j.Act == Act.Run)) j.Reads.Add(g);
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
        foreach (var j in did) o.Append("\n- " + j.Title + "：" + j.Told());
        if (fine.Count > 0) o.Append("\n原来就有，助手觉得不用改：" + string.Join("、", fine.SelectMany(j => j.Paths)));
        if (not.Count > 0) o.Append("\n没做完：" + string.Join("、", not.Select(j => j.Title + (j.Why.Length > 0 ? "（" + j.Why + "）" : "") + (j.Made.Count > 0 ? "（已经新建了 " + j.Made.Count + " 个文件）" : j.Hops.Any(h => h.Did) ? "（做了一部分：" + j.Told() + "）" : ""))));
        if (Error.Length > 0) o.Append("\n原因：" + Error); else if (Halted) o.Append("\n用户叫停了。");
        if (Left.Count > 0) o.Append("\n用户没勾，没有做：" + Names(Left));
        if (Ran.Count > 0) o.Append("\n运行过的命令：" + string.Join("；", Ran));
        if (Extra.Count > 0) o.Append("\n清单外、允许了的：" + string.Join("、", Extra));
        if (Also.Count > 0) o.Append("\n清单外，在工作区里还做了：" + string.Join("；", Also));
        if (Stopped.Count > 0) o.Append("\n没让它做的：" + string.Join("；", Stopped));
        if (Wishes.Count > 0) o.Append("\n清单上没写、先拦下的：" + string.Join("；", Wishes.Select(w => Plain[w.Kind] + w.What + (w.To.Length > 0 ? " → " + w.To : ""))));
        if (Unread.Count > 0) o.Append("\n没读到或没读全的：" + Job.Few(Unread, 30));
        if (Loose.Count > 0) o.Append("\n它没来问就做了的：" + string.Join("；", Loose));
        if (Peeked.Count > 0) o.Append("\n另外看了的：" + string.Join("；", Peeked));
        if (Said.Length > 0) o.Append("\n助手说：" + Said);
        if (Undone) o.Append("\n做完以后，用户撤回了，上面动过的文件都变回了原样" + (Stuck.Count > 0 ? "，除了：" + string.Join("；", Stuck) : "") + "。" + (Ran.Count > 0 ? "命令做的事没有撤回。" : ""));
        return o.ToString();
    }
    static readonly Dictionary<string, string> Plain = new Dictionary<string, string> { { "read", "读 " }, { "write", "写 " }, { "drop", "删除 " }, { "move", "移动 " }, { "web", "上网：" }, { "run", "运行命令：" } };
    public static string Names(IEnumerable<Job> jobs) { return string.Join("、", jobs.Select(j => j.Title)); }
}

/// 一个能选的：Id 是给助手的，Name 是给人看的；Route：走哪条路（账号、Key），没分的是空的
class Choice { public string Id = "", Name = "", Route = ""; }
/// 助手现在用哪个模型、想多深，还能换成什么
class Choices {
    public List<Choice> Models = new List<Choice>(), Levels = new List<Choice>();
    public string Model = "", Level = "";
    public static string Name(IEnumerable<Choice> all, string id) { return all.Where(c => c.Id == id).Select(c => c.Name).FirstOrDefault() ?? id; }
}

/// 对着文件看它到底做没做。不听助手自己说
class Proof {
    readonly Dictionary<string, string> before = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Says = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // Word 这些里面有多少东西，做的时候就知道了
    public Proof(IEnumerable<string> paths) { foreach (string p in paths) before[p] = Mark(p); }
    /// 文件的样子：大小和内容。没有就是空的
    public static string Mark(string path) {
        try {
            if (!File.Exists(path)) return "";
            if (new FileInfo(path).Length > 50000000) return Trace.Stamp(path); // 太大的，看大小和改动时间就够了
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
        var old = wrote.Where(p => before.ContainsKey(p) && !Fresh(p)).ToList();
        j.Result = (old.Count == 0 ? "" : j.Anew && old.Any(Office.Makes) ? "整份重写好了，" : "改好了，") + (j.Made.Count > 1 ? "新建了 " + j.Made.Count + " 个文件" : string.Join("；", wrote.Select(Tell)))
            + (same.Count > 0 ? "；没有改动：" + string.Join("、", same.Select(Path.GetFileName)) : "");
    }
    /// 靠命令做的那件。ok：命令都跑成了。说了会做出哪些文件的，还要真的有
    public void Ran(Job j, bool ok) {
        j.Now = false;
        j.Did = ok && j.Paths.All(p => Mark(p).Length > 0 && Mark(p) != before[p]);
        if (j.Did) j.Result = "命令跑完了" + (j.Paths.Count == 0 ? "，效果你看一眼" : "");
        else if (ok) j.Why = "命令跑完了，没看到该有的文件";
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
    string Tell(string path) {
        string says;
        if (Says.TryGetValue(path, out says) || Office.Is(path)) return says ?? "做好了";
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
