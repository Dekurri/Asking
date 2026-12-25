// 说“打开某某”：在电脑上找到它，用平时的软件打开。只看名字，不看内容；程序和脚本要用户自己点一下。
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Controls;

/// 要打开的一个
class Shown {
    public string Name = "", At = "", Why = "";     // Name：用户怎么说的；At：打开了的，完整路径，空的就是还没打开；Why：为什么没直接打开
    public List<string> Picks = new List<string>(); // 拿不准的，或者是程序：列出来等用户点
    /// 写给用户看的一行
    public string Say() { return At.Length == 0 ? Why : "打开了" + (Directory.Exists(At) ? "文件夹 " : " ") + Finder.Title(At) + Where(At); }
    static string Where(string path) { string up = Path.GetDirectoryName(path.TrimEnd('\\')); return string.IsNullOrEmpty(up) ? "" : "，在 " + FolderMenu.Nice(up); }
}
/// 一句话要打开的，可能有好几个
class Opening {
    public List<Shown> All = new List<Shown>();
    [ScriptIgnore] public bool Good { get { return All.Count > 0 && All.All(x => x.At.Length > 0 || x.Picks.Count > 0); } }
    public string Say() { return string.Join("\n\n", All.Select(x => x.Say())); }
    /// 写给模型看：打开的是哪个，没打开的有哪几个能选，都带完整路径
    public string Tell() {
        return string.Join("\n", All.Select(x => x.At.Length > 0 ? "已经在用户的电脑上打开了 " + x.At
            : "没有打开“" + x.Name + "”：" + x.Why + (x.Picks.Count > 0 ? "\n" + string.Join("\n", x.Picks.Select(p => "- " + p)) : "")));
    }
}

/// 按名字找文件和文件夹
static class Finder {
    const int Most = 8, Deep = 5;    // 最多列几个给用户选；往里找几层
    public static int Patience = 2500; // 最多找多久，毫秒
    /// 平时放东西的地方。自测时换掉
    public static Func<List<string>> Places = () => new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Shelf.Downloads, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
    /// 真的打开。返回没打开的原因，打开了就是空的。自测时换掉
    public static Func<string, string> Start = Launch;

    // 打开只是看的。别的都可能运行起来：程序、脚本、快捷方式、带宏的 Office 文件
    static readonly Regex calm = new Regex(@"(?i)\.(txt|md|markdown|csv|tsv|log|json|xml|ya?ml|toml|ini|srt|vtt|ass|lrc|tex|bib|rtf|pdf|epub|mobi|azw3|docx?|xlsx?|pptx?|wps|et|dps|od[tsp]|pages|numbers|key|html?|mht|png|jpe?g|jfif|bmp|gif|webp|tiff?|heic|avif|svg|ico|psd|ai|sketch|fig|drawio|vsdx?|xmind|mp3|wav|flac|m4a|aac|ogg|opus|wma|mp4|mkv|mov|avi|webm|wmv|flv|m4v|zip|rar|7z|tar|gz)$"),
        junk = new Regex(@"(?i)^(node_modules|__pycache__|appdata|\..+|\$.+)$"),
        tail = new Regex(@"(这个|那个|的)?(文件夹|文件|目录)$");
    /// 打开它会不会运行什么
    public static bool Calm(string path) { return Directory.Exists(path) || calm.IsMatch(path); }
    public static string Title(string path) { string s = Path.GetFileName(path.TrimEnd('\\')); return s.Length > 0 ? s : path; }

    /// 找一个。talk：这次对话里说到、做出来的，新的在前；space：工作区；said：用户的原话。放到后台做
    public static Shown Look(string name, IList<string> talk, string space, string said, CancellationToken stop) {
        name = Regex.Replace(name.Trim(), @"^[\s""“”'‘’《》`*]+|[\s""“”'‘’《》`*。]+$", "").Replace('/', '\\');
        var o = new Shown { Name = name };
        if (name.Length == 0) { o.Why = "没听出来要打开哪个。说一下它的名字，或者在哪个文件夹里。"; return o; }
        if (Gate.Far(name) && !Gate.Same(name, space) && !Gate.Under(name, space)) { o.Why = "“" + name + "”在网络上，我不替你打开。"; return o; } // 光看一眼就会把登录信息发给那台电脑
        string full = Whole(name, space), near = "";
        if (full != null) {
            if (Gate.Far(full) ? Directory.Exists(full) || File.Exists(full) : Gate.There(full)) return Take(o, full);
            near = Path.GetDirectoryName(full.TrimEnd('\\')) ?? "";
            name = Title(full);
        }
        // 先看刚才聊到的，再看他说的那个文件夹，最后看平时放东西的地方
        var had = talk.Where(Gate.There).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var named = Shelf.Named(said);
        if (near.Length > 0 && !Gate.Far(near) && Directory.Exists(near)) named.Insert(0, near);
        var rest = new[] { space }.Concat(Places()).Where(p => p.Length > 0 && (p == space || !Gate.Far(p)) && Directory.Exists(p)).ToList();
        bool whole = true;
        List<string> first = null, all = null;
        foreach (string n in new[] { name, tail.Replace(name, "") }.Where(n => n.Length > 0).Distinct()) {
            if (first == null) first = Walk(named, ref whole, stop);
            var hit = near.Length > 0 ? new List<string>() : Same(had, n);
            if (hit.Count == 0) hit = Same(first, n);
            if (hit.Count > 0) return Offer(o, hit, "");
            if (all == null) all = Walk(rest, ref whole, stop);
            hit = Same(had.Concat(all), n);
            if (hit.Count > 0) return Offer(o, hit, near.Length > 0 ? "你说的那个地方没有“" + name + "”，别处有。点一下要打开的：" : "");
        }
        var like = Like(had.Concat(first).Concat(all), tail.Replace(name, ""));
        if (like.Count > 0) return Offer(o, like, "没有正好叫“" + name + "”的，是不是下面这" + (like.Count > 1 ? "几个里的？" : "个？") + "点一下就打开：");
        o.Why = "没找到“" + name + "”。" + (whole ? "" : "文件太多，没有全部看完。") + "我找了这次聊到的文件、" + (space.Length > 0 ? "工作区、" : "") + "桌面、下载和文档。告诉我它在哪个文件夹，我再找一次。";
        return o;
    }
    /// 写了在哪的，换成完整路径。只有名字的是 null
    static string Whole(string name, string space) {
        if (Regex.IsMatch(name, @"^[A-Za-z]:")) return Gate.Full(name, "");
        if (Gate.Far(name)) return name;
        int cut = name.IndexOf('\\');
        string head = cut < 0 ? name : name.Substring(0, cut), rest = cut < 0 ? "" : name.Substring(cut + 1);
        var usual = Places();
        string at = Regex.IsMatch(head, "(?i)^(桌面|desktop)$") ? usual[0] : Regex.IsMatch(head, "(?i)^(下载|downloads?)(文件夹|目录)?$") ? usual[1]
            : Regex.IsMatch(head, "(?i)^(我的)?(文档|documents)(文件夹|目录)?$") ? usual[2] : Regex.IsMatch(head, "^(工作区|输出文件夹)$") ? space : "";
        if (at.Length == 0) at = cut > 0 && space.Length > 0 && Directory.Exists(Path.Combine(space, head)) ? Path.Combine(space, head) : "";
        return at.Length == 0 ? null : rest.Length == 0 ? at : Gate.Full(rest, at);
    }
    static Shown Take(Shown o, string path) {
        if (Calm(path)) { o.At = path; return o; }
        o.Picks.Add(path);
        o.Why = "“" + Title(path) + "”可能是程序，打开就会运行。确定要打开，就点一下：";
        return o;
    }
    /// 只有一个就是它；好几个，或者拿不准（why），让用户点
    static Shown Offer(Shown o, List<string> hit, string why) {
        if (hit.Count == 1 && why.Length == 0) return Take(o, hit[0]);
        o.Why = why.Length > 0 ? why : "有 " + hit.Count + " 个都叫这个名字，" + (hit.Count > Most ? "先列 " + Most + " 个，" : "") + "点一下要打开的：";
        o.Picks = hit.Take(Most).ToList();
        return o;
    }
    /// 名字一样的；没有，再看不算后缀一样的
    static List<string> Same(IEnumerable<string> all, string name) {
        var list = all.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string end = "\\" + name.Trim('\\');
        var hit = list.Where(p => p.TrimEnd('\\').EndsWith(end, StringComparison.OrdinalIgnoreCase)).ToList();
        return hit.Count > 0 ? hit : list.Where(p => Bare(p).EndsWith(end, StringComparison.OrdinalIgnoreCase)).ToList();
    }
    /// 去掉后缀。文件夹没有后缀
    static string Bare(string path) { string e = path.EndsWith("\\") ? "" : Path.GetExtension(path); return path.TrimEnd('\\').Substring(0, path.TrimEnd('\\').Length - e.Length); }
    /// 名字像的，越像越前
    static List<string> Like(IEnumerable<string> all, string name) {
        string key = Path.GetFileName(Bare(name));
        if (key.Length < 2) return new List<string>();
        Func<string, string> stem = p => Path.GetFileName(Bare(p));
        Func<string, string, bool> has = (a, b) => a.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0;
        return all.Distinct(StringComparer.OrdinalIgnoreCase).Where(p => { string s = stem(p); return has(s, key) || s.Length > 2 && s.Length * 2 >= key.Length && has(key, s); })
            .OrderBy(p => Math.Abs(stem(p).Length - key.Length)).Take(Most).ToList();
    }
    /// 一层一层往里看有哪些名字，文件夹最后带反斜杠。藏起来的、软件自己的不看。没看完的 whole 是 false
    static List<string> Walk(IEnumerable<string> roots, ref bool whole, CancellationToken stop) {
        var found = new List<string>();
        var next = new Queue<KeyValuePair<string, int>>(roots.Distinct(StringComparer.OrdinalIgnoreCase).Select(r => new KeyValuePair<string, int>(r, Path.GetDirectoryName(r) == null ? Deep : 1))); // 整个盘只看最外面一层
        var clock = Stopwatch.StartNew();
        while (next.Count > 0) {
            var at = next.Dequeue();
            try {
                foreach (var x in new DirectoryInfo(at.Key).EnumerateFileSystemInfos()) {
                    stop.ThrowIfCancellationRequested();
                    if (clock.ElapsedMilliseconds > Patience) { whole = false; return found; }
                    if ((x.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    bool folder = (x.Attributes & FileAttributes.Directory) != 0;
                    if (folder && junk.IsMatch(x.Name)) continue;
                    found.Add(folder ? x.FullName + "\\" : x.FullName);
                    if (folder && at.Value < Deep) next.Enqueue(new KeyValuePair<string, int>(x.FullName, at.Value + 1));
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return found;
    }

    /// 和双击一样。文件夹最后带反斜杠，免得旁边有个同名的程序被当成它
    static string Launch(string path) {
        try {
            bool folder = Directory.Exists(path);
            using (Process.Start(new ProcessStartInfo(folder ? path.TrimEnd('\\') + "\\" : path) { UseShellExecute = true, WorkingDirectory = folder ? "" : Path.GetDirectoryName(path) })) return "";
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 1155 ? "电脑上没有能打开它的软件。" : e.NativeErrorCode == 1223 ? "你点了取消。" : "可能挪走了，或者正被别的软件占着。"; }
        catch (Exception) { return "可能挪走了，或者正被别的软件占着。"; }
    }
}

/// 等用户点的那几个：一个一行，点一下就打开。点错了还能再点别的
class PickView : StackPanel {
    public PickView(Turn t, Orders o) {
        foreach (var x in t.Opening.All) foreach (string p in x.Picks) {
            var one = x; string path = p;
            Children.Add(JobView.FileRow(path.TrimEnd('\\'), (Finder.Calm(path) ? "" : "可能是程序，打开就会运行。") + "在 " + FolderMenu.Nice(Path.GetDirectoryName(path.TrimEnd('\\')) ?? path), () => o.Show(t, one, path), () => o.Near(path.TrimEnd('\\'))));
        }
    }
}
