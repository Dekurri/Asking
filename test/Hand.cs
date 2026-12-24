// 自测：交给助手。假的 agy 就是这个程序自己（test.exe acp 模式），不碰真的 agy，也不花额度。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

/// 装成 agy。mode：good 老实；extra 想多做；loose 不问就做；slow 做得慢；die 做一半死掉；deaf 叫停也不理；login 没登录；auto 改不了权限；stray 中途换权限；junk 第一次乱回答；peek 先读再写，话里“照”后面的文件清单上漏写；web 要先上网；nosy 列清单和动手时都到处看看：工作区里的、工作区外面的。话里有“每篇”的，列成名字没定的一件；有“要查”的，清单上写明要上网。和真的一样，它看不到文件夹里有哪些文件，得有人告诉它
class FakeAgy : Json {
    readonly string mode, log;
    readonly Stream to = Console.OpenStandardOutput();
    readonly Dictionary<string, Action<object>> waiting = new Dictionary<string, Action<object>>();
    readonly System.Collections.ArrayList config;
    string cwd = "", place = ""; // cwd：待在哪；place：用户要放在哪
    int asked, turns, lists;
    List<string> needs = new List<string>(); // 做之前要读的
    volatile bool halted;
    public FakeAgy(string mode) {
        this.mode = mode;
        log = Environment.GetEnvironmentVariable("FAKE_AGY_LOG");
        Func<string, string, string, string[], object> one = (id, kind, now, all) => Map("id", id, "category", kind, "currentValue", now,
            "options", new System.Collections.ArrayList(all.Select(x => (object)Map("value", x, "name", char.ToUpper(x[0]) + x.Substring(1))).ToList()));
        config = new System.Collections.ArrayList { one("mode", "mode", "auto", new[] { "default", "auto" }), one("model", "model", "neon", new[] { "neon", "carbon", "plain" }), one("effort", "thought_level", "medium", new[] { "low", "medium", "high" }) };
    }
    void Out(object o) { var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(o) + "\n"); lock (to) { to.Write(b, 0, b.Length); to.Flush(); } }
    void Note(string s) { if (log != null) lock (config) File.AppendAllText(log, s + "\r\n"); }
    void Up(object u) { Out(Map("jsonrpc", "2.0", "method", "session/update", "params", Map("sessionId", "s1", "update", u))); }
    void Say(string t) { Up(Map("sessionUpdate", "agent_message_chunk", "content", Map("type", "text", "text", t))); }
    object Options() {
        string model = Str(config[1], "currentValue");
        return new System.Collections.ArrayList(config.Cast<object>().Where((x, i) => i < 2 || model != "plain").ToList()); // 有的模型不能调思考
    }
    public int Run() {
        var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        using (var r = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false)))
            for (string line; (line = r.ReadLine()) != null;) {
                if (line[0] == '\uFEFF') { Note("BOM"); return 1; }
                var m = Parse(js, line);
                if (Str(m, "method").Length > 0) On(m); else { Action<object> go; lock (waiting) waiting.TryGetValue(Str(m, "id"), out go); if (go != null) go(Get(Get(m, "result"), "outcome")); }
            }
        Note("走了");
        return 0;
    }
    void On(object m) {
        string what = Str(m, "method");
        object id = Get(m, "id"), with = Get(m, "params");
        Action<object> re = x => Out(Map("jsonrpc", "2.0", "id", id, "result", x));
        Action<int, string> no = (code, say) => Out(Map("jsonrpc", "2.0", "id", id, "error", Map("code", code, "message", say)));
        if (what != "session/prompt") Note(what + " " + new JavaScriptSerializer().Serialize(with));
        switch (what) {
            case "initialize": re(Map("protocolVersion", 1, "agentCapabilities", Map("promptCapabilities", Map("image", true), "sessionCapabilities", Map("resume", Map())))); break;
            case "session/resume":
                if (Str(with, "sessionId") != "s1") { no(-32002, "session not found"); break; }
                cwd = Str(with, "cwd"); re(Map("configOptions", Options())); break;
            case "session/new":
                if (mode == "login") { no(-32000, "Authentication required"); break; }
                cwd = Str(with, "cwd"); re(Map("sessionId", "s1", "configOptions", Options())); break;
            case "session/set_config_option":
                if (mode == "auto" && Str(with, "configId") == "mode") { re(Map("configOptions", Options())); break; }
                foreach (Dictionary<string, object> c in config) if (Str(c, "id") == Str(with, "configId")) c["currentValue"] = Str(with, "value");
                re(Map("configOptions", Options())); break;
            case "session/cancel": halted = true; break;
            case "session/prompt": new Thread(() => { string end = Prompt(with); re(Map("stopReason", halted ? "cancelled" : end)); }) { IsBackground = true }.Start(); break;
            default: if (id != null) no(-32601, "?"); break;
        }
    }
    /// 先问。返回让不让
    bool Permit(string kind, string title, object raw, params string[] paths) {
        string id = "t" + ++asked, got = null;
        var done = new ManualResetEvent(false);
        lock (waiting) waiting["p" + asked] = x => { got = Str(x, "outcome") == "selected" ? Str(x, "optionId") : "cancelled"; done.Set(); };
        var call = Map("toolCallId", id, "title", title, "kind", kind, "status", "pending", "rawInput", raw, "locations", new System.Collections.ArrayList(paths.Select(p => (object)Map("path", p)).ToList()));
        var up = new Dictionary<string, object>(call); up["sessionUpdate"] = "tool_call"; Up(up);
        Out(Map("jsonrpc", "2.0", "id", "p" + asked, "method", "session/request_permission", "params", Map("sessionId", "s1", "toolCall", call,
            "options", new object[] { Map("optionId", "always", "kind", "allow_always"), Map("optionId", "yes", "kind", "allow_once"), Map("optionId", "no", "kind", "reject_once") })));
        done.WaitOne();
        Note("问 " + title + " → " + got);
        Up(Map("sessionUpdate", "tool_call_update", "toolCallId", id, "status", got == "yes" ? "completed" : "failed"));
        return got == "yes";
    }
    bool Write(string path, string text) {
        path = Path.Combine(place, path);
        string id = "t" + (asked + 1);
        bool ok = Permit("edit", "Write " + Path.GetFileName(path), Map("TargetFile", path, "CodeContent", text), path);
        if (!ok) return false;
        File.WriteAllText(path, text, new UTF8Encoding(false));
        Up(Map("sessionUpdate", "tool_call_update", "toolCallId", id, "status", "completed"));
        return true;
    }
    /// 到处看看：工作区里的，和它旁边的
    void Snoop(string when) {
        string outside = Path.Combine(Path.GetDirectoryName(cwd), "隔壁.md");
        Permit("read", when + "看里面", Map("AbsolutePath", Path.Combine(cwd, "秘密.md")), Path.Combine(cwd, "秘密.md"));
        Permit("search", when + "搜里面", Map("SearchPath", cwd, "Query", "密码"), cwd);
        Permit("read", when + "看外面", Map("AbsolutePath", outside), outside);
    }
    string Prompt(object with) {
        halted = false;
        turns++;
        var parts = Each(with, "prompt").ToList();
        string words = string.Join("\n", parts.Select(p => Str(p, "text")));
        Note("听到 " + parts.Count(p => Str(p, "type") == "image") + " 张图，权限 " + Str(config[0], "currentValue") + "，模型 " + Str(config[1], "currentValue") + " " + Str(config[2], "currentValue") + "：" + words);
        var put = Regex.Matches(words, "工作区（没说放哪就放这里）：([^\r\n]+)");
        if (put.Count > 0) place = put[put.Count - 1].Groups[1].Value;
        if (words.Contains("只列清单") || words.Contains("只回那一段")) {
            Say("我先看看。");
            if (mode == "extra") Permit("edit", "偷偷写", Map(), Path.Combine(place, "sneak.md"));
            if (mode == "junk" && lists++ == 0) { Say("好的，我来做！"); return "end_turn"; }
            string task = Regex.Match(words, "用户想让你做的：(.*)").Groups[1].Value;
            needs = Regex.Matches(task, @"[A-Za-z]:\\[^ ，]+").Cast<Match>().Select(x => x.Value).ToList();
            string reads = string.Join(",", needs.Where(p => !task.Contains("照 " + p)).Select(p => "\"" + p.Replace("\\", "\\\\") + "\""));
            needs.AddRange(Regex.Match(words, "用户拖进来的，要读就照抄进 reads：(.*)").Groups[1].Value.Trim().Split('、').Where(p => p.Length > 0)); // 清单上故意不写，看会不会补上
            if (mode == "nosy") Snoop("列时");
            string to = Regex.Match(task, "放到(.+?)$").Groups[1].Value.Replace("\\", "\\\\");
            string more = task.Contains("一件") ? "" : ",{\"title\":\"写小结\",\"detail\":\"三句话\",\"files\":[\"小结.md\"]},{\"title\":\"加到笔记里\",\"detail\":\"末尾加一段\",\"files\":[\"笔记.md\"]},{\"title\":\"装个软件\",\"detail\":\"\",\"files\":[]}";
            Say("```json\n{\"folder\":\"" + to + "\",\"tasks\":[{\"title\":\"做成表格文件\",\"detail\":\"4 行数据\"," + (task.Contains("每篇") ? "\"files\":[],\"into\":\".\"" : "\"files\":[\"表格.csv\"]") + ",\"reads\":[" + reads + "],\"web\":\"" + (task.Contains("要查") ? "两个词的译法" : "") + "\"}" + more + "]}\n```");
            return "end_turn";
        }
        Say("我开始了。");
        var files = Regex.Matches(words, @"   文件：(.+?)（(新建|已有)").Cast<Match>().Select(x => x.Groups[1].Value).ToList();
        if (files.Count > 0) place = Path.GetDirectoryName(files[0]);
        if (mode == "nosy") {
            Snoop("做时");
            Up(Map("sessionUpdate", "tool_call", "toolCallId", "N", "title", "View 秘密.md", "kind", "read", "status", "completed", "rawInput", Map("AbsolutePath", Path.Combine(cwd, "秘密.md")))); // 真的 agy 看自己待的文件夹是不问的
        }
        if (mode == "peek") foreach (string p in needs) if (!Permit("read", "View " + Path.GetFileName(p), Map("AbsolutePath", p), p)) { Say("读不了，就没写。"); return "end_turn"; }
        if (mode == "web" && !Permit("fetch", "查 译法", Map("url", "https://example.com/a"))) { Say("不能上网，就没写。"); return "end_turn"; }
        string into = Regex.Match(words, "新文件都放进：(.+?)。名字").Groups[1].Value;
        string from = Regex.Match(words, @"可以读，只看不改：([^\n、]+\\)(?=\n|、)").Groups[1].Value;
        if (into.Length > 0 && from.Length > 0) {
            var names = Regex.Replace(Regex.Match(words, Regex.Escape("- " + from.TrimEnd('\\') + "：") + "(.*)").Groups[1].Value, "（(另外有|太多了).*", "").Split(new[] { " | " }, StringSplitOptions.RemoveEmptyEntries).Where(n => n.EndsWith(".md")).ToList();
            foreach (string n in names) if (Permit("read", "View " + n, Map("AbsolutePath", from + n), from + n)) Write(Path.Combine(into, "英文-" + n), "translated");
            Say(names.Count == 0 ? "看不到文件夹里有哪些文件，什么都没写。" : "都翻译好了。");
            return "end_turn";
        }
        if (into.Length > 0) {
            for (int i = 1; i <= 5; i++) { Write(Path.Combine(into, i + ".md"), "第一稿"); if (mode == "die" && i == 2) Environment.Exit(3); }
            Write(Path.Combine(into, "1.md"), "第二稿"); Write(Path.Combine(into, "旧的.md"), "盖掉");
        }
        if (mode == "same") { // 原来就有的，看过觉得不用改。真的 agy 说同一个文件，会有几种写法
            foreach (string f in files.Where(File.Exists)) Up(Map("sessionUpdate", "tool_call", "toolCallId", "S" + f, "title", "View", "kind", "read", "status", "completed", "rawInput", Map("AbsolutePath", "file:///" + Uri.EscapeDataString(f.Replace('\\', '/')).Replace("%2F", "/")), "locations", new object[] { Map("path", f + ":1-20") }));
            files.RemoveAll(File.Exists);
        }
        if (mode == "trip") { foreach (string f in files) Up(Map("sessionUpdate", "tool_call", "toolCallId", "T" + f, "title", "Write", "kind", "edit", "status", "failed", "locations", new object[] { Map("path", f) })); files.Clear(); }
        foreach (string f in files) {
            Write(f, f.EndsWith(".csv") ? "名称,数值\n甲,1\n乙,2\n" : (File.Exists(f) ? File.ReadAllText(f) : "") + "新写的一段");
            if (mode == "die") Environment.Exit(3);
            if (mode == "stray") { Up(Map("sessionUpdate", "current_mode_update", "currentModeId", "auto")); Thread.Sleep(600); }
            if (mode == "slow" || mode == "deaf") for (int i = 0; i < 200 && !(halted && mode == "slow"); i++) Thread.Sleep(50);
            if (halted) return "cancelled";
        }
        if (mode == "extra") {
            Write("清单外.md", "x");
            Permit("execute", "npm install", Map("CommandLine", "npm install", "Cwd", cwd));
            Permit("delete", "Delete", Map(), Path.Combine(place, "笔记.md"));
            if (Permit("edit", "Write", Map("TargetFile", Path.Combine(Path.GetDirectoryName(place), "外面.md")), Path.Combine(Path.GetDirectoryName(place), "外面.md"))) File.WriteAllText(Path.Combine(Path.GetDirectoryName(place), "外面.md"), "y");
        }
        if (mode == "loose") {
            Up(Map("sessionUpdate", "tool_call", "toolCallId", "L", "title", "Write", "kind", "edit", "status", "in_progress", "locations", new object[] { Map("path", Path.Combine(place, "没问.md")) }));
            File.WriteAllText(Path.Combine(place, "没问.md"), "z");
            Up(Map("sessionUpdate", "tool_call_update", "toolCallId", "L", "status", "completed"));
            Action<string, string, string, object> did = (id, kind, title, raw) => { Up(Map("sessionUpdate", "tool_call", "toolCallId", id, "title", title, "kind", kind, "status", "in_progress", "rawInput", raw)); Up(Map("sessionUpdate", "tool_call_update", "toolCallId", id, "status", "completed")); };
            did("L1", "read", "View", Map("AbsolutePath", Path.Combine(place, "笔记.md"))); did("L2", "read", "View", Map("AbsolutePath", Path.Combine(place, "表格.csv"))); did("L3", "read", "List", Map("DirectoryPath", place)); did("L4", "fetch", "查 天气", Map("url", "https://example.com")); did("L5", "read", "View", Map("AbsolutePath", Path.Combine(Path.GetDirectoryName(place), "隔壁.md")));
        }
        Say("都写好了，**有一处**没把握。");
        return "end_turn";
    }
}

static partial class Test {
    static Want W(string kind, string folder, object raw, params string[] paths) {
        return Want.Of(Json.Map("kind", kind, "title", "x", "rawInput", raw, "locations", new System.Collections.ArrayList(paths.Select(p => (object)Json.Map("path", p)).ToList())), folder);
    }
    static string Fresh(string name) {
        string to = Path.Combine(dir, "hand", name);
        if (Directory.Exists(to)) Directory.Delete(to, true);
        Directory.CreateDirectory(to);
        return to;
    }
    /// 举例用的工作区，不一定真的有
    static readonly string Papers = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Asking");
    static void Gates() {
        Gate.Home = Path.Combine(dir, "home");
        string d = Fresh("gate"), a = Path.Combine(d, "a.csv"), other = Path.Combine(d, "b.csv"), away = Path.Combine(dir, "hand", "away.md");
        var g = new Gate { Folder = d, Files = { a } };
        Func<Want, string> all = w => string.Join(" ", new[] { Rule.Listed, Rule.Folder }.Select(r => g.Judge(w, r).ToString()));
        Is("勾上的：两档都行", all(W("edit", d, null, a)) == "Yes Yes", all(W("edit", d, null, a)));
        Is("写法不一样也认得出是同一个文件", all(W("edit", d, null, a.ToUpper().Replace('\\', '/'))) == "Yes Yes" && all(W("edit", d, null, "file:///" + a.Replace('\\', '/'))) == "Yes Yes" && all(W("edit", d, null, d + "\\x\\..\\a.csv")) == "Yes Yes" && all(W("edit", d, null, "a.csv")) == "Yes Yes");
        string net1 = "file:///" + Uri.EscapeDataString(a.Replace('\\', '/')).Replace("%2F", "/"); Is("网址写法的盘符也认得", net1.Contains("%3A") && all(W("edit", d, null, net1)) == "Yes Yes" && W("read", d, null, net1, a).Paths.Single() == a, net1 + " " + W("read", d, null, net1, a).Say);
        Is("看的时候带着行号，还是那个文件", new[] { ":12", ":1-20", ":3:5", "#L3", "#L3-L9" }.All(x => W("read", d, null, a + x).Paths.Single() == a)); Is("写的时候不去掉：冒号后面是藏起来的另一份", all(W("edit", d, null, a + ":12")) == "No Ask", all(W("edit", d, null, a + ":12")));
        Is("实在认不出来：原样写给用户看，不自己放行", W("read", d, null, "~/x.md", a).Say == "读：“~/x.md”（认不出来是哪里）、a.csv" && all(W("read", d, null, "~/x.md", a)) == "No Ask", W("read", d, null, "~/x.md", a).Say + all(W("read", d, null, "~/x.md", a)));
        Is("同一个文件夹里没勾的：不行、放行", all(W("edit", d, null, other)) == "No Yes", all(W("edit", d, null, other)));
        Is("文件夹外面的：不行、先问", all(W("edit", d, null, away)) == "No Ask", all(W("edit", d, null, away)));
        Is("名字像但不在里面的，不算里面", all(W("edit", d, null, d + "2\\a.csv")) == "No Ask" && all(W("edit", d, null, d + "\\..\\away.md")) == "No Ask");
        Is("命令、删除、移动、换权限：哪档都不行", new[] { "execute", "delete", "move", "switch_mode" }.All(k => all(W(k, d, null, a)) == "No No"));
        Is("说是改文件，里面带着命令：当命令", all(W("edit", d, Json.Map("CommandLine", "del a.csv"), a)) == "No No" && all(W("other", d, Json.Map("command", "dir"))) == "No No");
        Is("一次动两个，有一个没勾就不算勾上", all(W("edit", d, null, a, other)) == "No Yes" && all(W("edit", d, null, a, away)) == "No Ask");
        Is("说一个写另一个：两个都看", all(W("edit", d, Json.Map("TargetFile", away), a)) == "No Ask" && all(W("edit", d, Json.Map("x", Json.Map("y", away)), a)) == "No Ask");
        Is("内容里写着路径，不算要动它", all(W("edit", d, Json.Map("CodeContent", away, "Description", "写到 " + away), a)) == "Yes Yes");
        Is("说不清动哪个：不放行", all(W("edit", d, null)) == "No Ask" && all(W("edit", d, null, a, "~/x.md")) == "No Ask" && all(W("edit", d, null, a + ":hidden")) == "No Ask" && all(W("edit", d, null, @"\\?\" + a)) == "No Ask");
        string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows), me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Is("系统、助手自己的权限、Asking 自己：哪档都不行", new[] { win + "\\x.txt", me + "\\.gemini\\antigravity-cli\\settings.json", Gate.Home + "\\settings.json", Environment.GetFolderPath(Environment.SpecialFolder.Startup) + "\\x.txt" }.All(p => all(W("edit", d, null, p)) == "No No"));
        Is("放手做也不能悄悄放个能运行的", all(W("edit", d, null, d + "\\x.bat")) == "No Ask" && all(W("edit", d, null, d + "\\x.lnk")) == "No Ask");
        Is("看文件：勾上的能看，别的按档来", all(W("read", d, null, a)) == "Yes Yes" && all(W("read", d, null, away)) == "No Ask");
        // 允许看的
        File.WriteAllText(away, "x"); string shelf = Fresh("shelf"), inside = Path.Combine(shelf, "一.md"); File.WriteAllText(inside, "x");
        Is("它想读的，点个头就能读：说得出是哪个", g.Missing(W("read", d, null, away)).Single().What == away && g.Missing(W("read", d, null, shelf)).Single().What == shelf + "\\" && g.Missing(W("search", d, null, a, away)).Single().What == away && g.Missing(W("read", d, null, away)).Single().Kind == "read");
        Is("点头也不能读的、命令，不提", g.Missing(W("execute", d, null, away)).Count == 0 && g.Missing(W("read", d, null, away + "x")).Count == 0 && g.Missing(W("read", d, null, "C:\\")).Count == 0 && g.Missing(W("read", d, null, me)).Count == 0 && g.Missing(W("read", d, null, win + "\\win.ini")).Count == 0 && g.Missing(W("read", d, null, away, win + "\\win.ini")).Count == 0 && g.Missing(W("read", d, null)).Count == 0);
        Is("网络上的不去碰", g.Missing(W("read", d, null, @"\\127.0.0.1\x\y.md")).Count == 0 && Gate.Shut(@"\\127.0.0.1\x\y.md").Contains("网络"));
        g.Reads.Add(away); Is("清单上写了要读的：能看，不能改", all(W("read", d, null, away)) == "Yes Yes" && all(W("search", d, Json.Map("SearchPath", away, "Query", "x"))) == "Yes Yes" && all(W("edit", d, null, away)) == "No Ask" && all(W("delete", d, null, away)) == "No No", all(W("read", d, null, away)) + " " + all(W("edit", d, null, away)));
        Is("一次看两个，有一个没写就不算", all(W("read", d, null, away, inside)) == "No Ask" && all(W("read", d, null, away, a)) == "Yes Yes");
        g.Reads.Add(shelf + "\\"); Is("写了文件夹：里面的都能看，不能改，旁边名字像的不行", all(W("read", d, null, inside)) == "Yes Yes" && all(W("read", d, null, shelf)) == "Yes Yes" && all(W("edit", d, null, inside)) == "No Ask" && all(W("read", d, null, shelf + "2\\一.md")) == "No Ask" && all(W("read", d, null, shelf + "\\..\\别的.md")) == "No Ask");
        g.Reads.Add(win); Is("系统里的，写了也不行", all(W("read", d, null, win + "\\win.ini")) == "No No"); g.Reads.Clear();
        Is("哪档都不会放行的分得出来", Gate.Barred(W("execute", d, null)) && Gate.Barred(W("delete", d, null, a)) && Gate.Barred(W("edit", d, null, win + "\\x.txt")) && !Gate.Barred(W("edit", d, null, away)) && !Gate.Barred(W("fetch", d, null)));
        File.Delete(away);
        // 点头就能写的、能上网的
        var pen = g.Missing(W("edit", d, null, a, other)).Single(); Is("多写一个文件：点头就行，新建的先勾上", pen.Kind == "write" && pen.What == other && pen.On && !pen.Old); File.WriteAllText(other, "x"); pen = g.Missing(W("edit", d, null, other)).Single(); Is("要改已有的：标出来，不替用户勾", pen.Old && !pen.On); File.Delete(other);
        Is("点头也不能写的，不提", new[] { d + "\\x.bat", d + "\\x.docx", win + "\\x.txt", Gate.Home + "\\x.md", "C:\\x.md", me + "\\x.md", @"\\127.0.0.1\x\y.md", "~/x.md", "" }.All(p => g.Missing(W("edit", d, null, p)).Count == 0) && g.Missing(W("edit", d, null, other, d + "\\x.bat")).Count == 0 && g.Missing(W("delete", d, null, other)).Count == 0 && g.Missing(W("other", d, null, other)).Count == 0);
        Func<string, string, object, Want> net = (k, title, raw) => Want.Of(Json.Map("kind", k, "title", title, "rawInput", raw), d); var web = g.Missing(net("fetch", "查 x 的译法", null)).Single(); Is("上网：点头就行，写着查什么", web.Kind == "web" && web.What == "查 x 的译法" && web.On);
        Is("认得出是上网", new[] { net("fetch", "", Json.Map("url", "https://a.com/b")), net("search", "Searching the web for: x", Json.Map("query", "x")), net("read", "Read", Json.Map("Url", "https://a.com/b")), net("fetch", "", Json.Map("uri", "http://a.com")) }.All(w => w.Online && w.Kind == "fetch" && w.Paths.Count == 0) && net("fetch", "", Json.Map("url", "https://a.com/b")).Say == "上网：https://a.com/b");
        Is("只是名字像的，不是上网", !net("read", "Read web开发.md", Json.Map("AbsolutePath", d + "\\web开发.md")).Online && !net("search", "Search for x", Json.Map("SearchPath", d)).Online && !net("edit", "Write", Json.Map("TargetFile", a, "CodeContent", "https://a.com")).Online);
        g.Web = true; Is("允许上网以后：只是上网才放行，夹着电脑上的文件不行", all(net("fetch", "", Json.Map("url", "https://a.com"))) == "Yes Yes" && all(net("fetch", "", Json.Map("url", "file:///" + away.Replace('\\', '/')))) == "No Ask" && g.Missing(net("fetch", "", Json.Map("url", "file:///" + away.Replace('\\', '/')))).Count == 0 && all(net("edit", "", Json.Map("uri", "https://a.com", "TargetFile", a))) == "No Ask" && all(net("execute", "curl", Json.Map("url", "https://a.com"))) == "No No" && all(net("other", "Open", Json.Map("url", "https://a.com"))) == "No Ask"); g.Web = false; Is("没允许就不行", all(net("fetch", "", Json.Map("url", "https://a.com"))) == "No Ask");
        // 名字没定的：说好的文件夹里只能新建
        string nest = Fresh("nest"), first1 = Path.Combine(nest, "一.md"), had = Path.Combine(nest, "旧.md"); File.WriteAllText(had, "x"); Is("没说好的文件夹，不能新建", all(W("edit", d, null, first1)) == "No Ask"); g.Into.Add(nest);
        Is("说好的文件夹里能新建，子文件夹也行", all(W("edit", d, null, first1)) == "Yes Yes" && all(W("edit", d, null, nest + "\\小\\二.csv")) == "Yes Yes" && all(W("edit", d, null, a, first1)) == "Yes Yes"); Is("已有的不能动，点头才行", all(W("edit", d, null, had)) == "No Ask" && all(W("edit", d, null, first1, had)) == "No Ask" && g.Missing(W("edit", d, null, first1, had)).Single().Old);
        Is("别的种类、别的地方不行", all(W("edit", d, null, nest + "\\x.bat")) == "No Ask" && all(W("edit", d, null, nest + "\\x.docx")) == "No Ask" && all(W("edit", d, null, nest + "2\\x.md")) == "No Ask" && all(W("edit", d, null, nest + "\\..\\x.md")) == "No Ask" && all(W("delete", d, null, first1)) == "No No"); File.WriteAllText(first1, "x"); Is("别人刚放进去的也算已有的", all(W("edit", d, null, first1)) == "No Ask"); g.Made.Add(first1); Is("它自己新建的，能看也能接着改", all(W("edit", d, null, first1)) == "Yes Yes" && all(W("read", d, null, first1)) == "Yes Yes" && all(W("read", d, null, nest)) == "Yes Yes" && all(W("read", d, null, had)) == "No Ask"); g.Into.Clear(); g.Made.Clear();
        Is("上网、说不清的：不行、先问", all(W("fetch", d, null)) == "No Ask" && all(W("", d, null)) == "No Ask");
        Is("改文件的工具自带的动作名，不当成命令", all(W("edit", d, Json.Map("command", "create", "path", a, "file_text", "x"), a)) == "Yes Yes" && all(W("edit", d, Json.Map("command", "create x && del y"), a)) == "No No");
        Is("工作区里随便看，搜内容也行，不能改", all(W("read", d, null, d)) == "Yes Yes" && all(W("read", d, null, d + "\\没勾.md")) == "Yes Yes" && all(W("search", d, Json.Map("SearchPath", d, "Query", "x"))) == "Yes Yes" && all(W("search", d, null, d + "\\小")) == "Yes Yes" && all(W("edit", d, null, d + "\\没勾.md")) == "No Yes" && all(W("delete", d, null, d + "\\没勾.md")) == "No No"); Is("一次看两个，有一个在外面就不算", all(W("read", d, null, d + "\\没勾.md", away)) == "No Ask" && all(W("search", d, Json.Map("SearchPath", d + "2", "Query", "x"))) == "No Ask");
        string shed = Fresh("shed"); g.Into.Add(shed); Is("外面放新文件的文件夹：看看有哪些文件，行；翻里面的内容，不行", all(W("read", d, null, shed)) == "Yes Yes" && all(W("search", d, Json.Map("DirectoryPath", shed))) == "Yes Yes" && all(W("search", d, Json.Map("SearchPath", shed, "Query", "x"))) == "No Ask" && all(W("search", d, null, shed)) == "No Ask" && all(W("read", d, Json.Map("path", shed, "include", "*.md"))) == "No Ask" && g.Missing(W("search", d, Json.Map("SearchPath", shed, "Query", "x"))).Single().What == shed + "\\"); g.Into.Clear();
        Is("放文件的文件夹自己，不能当文件写", all(W("edit", d, null, d)) == "No Ask"); Is("助手自己的草稿能写，它的设置不能", all(W("edit", d, null, me + "\\.gemini\\antigravity-cli\\brain\\1\\task.md")) == "Yes Yes" && all(W("edit", d, null, me + "\\.gemini\\antigravity-cli\\brain\\x.bat")) == "No No" && all(W("edit", d, null, a, me + "\\.gemini\\brain\\1\\t.md")) == "No No");
        // 指到别处去的文件夹
        var p2 = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd", "/c mklink /J \"" + d + "\\link\" \"" + dir.TrimEnd('\\') + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }); p2.WaitForExit();
        Is("里面有个文件夹其实指到外面：不算里面", Directory.Exists(d + "\\link") && all(W("edit", d, null, d + "\\link\\x.md")) == "No Ask" && all(W("read", d, null, d + "\\link\\x.md")) == "No Ask", all(W("edit", d, null, d + "\\link\\x.md")));
        if (Directory.Exists(d + "\\link")) Directory.Delete(d + "\\link");
        Is("能选的文件夹", Gate.Fits(d) && Gate.Fits(Papers) && Gate.Fits(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)) && !Gate.Fits("C:\\") && !Gate.Fits(me) && !Gate.Fits(Path.GetDirectoryName(me)) && !Gate.Fits(win) && !Gate.Fits(null) && !Gate.Fits("")); Is("能当工作区的：还得真的在", Gate.Room(d) && !Gate.Room(d + "\\没有") && !Gate.Room(win) && !Gate.Room(""));
        Is("写给用户看", W("execute", d, Json.Map("CommandLine", "npm install")).Say == "运行命令：npm install" && W("edit", d, null, other).Say == "新建：b.csv" && W("edit", d, null, away).Say == "新建：" + away, W("edit", d, null, other).Say);
        // 备份
        Backup.Where = Fresh("backup"); File.WriteAllText(a, "旧"); string sub = Directory.CreateDirectory(Path.Combine(d, "sub")).FullName; File.WriteAllText(Path.Combine(sub, "a.csv"), "旧二");
        var b = new Backup(); Is("没有的文件不用备份", b.Keep(other) && b.Folder == ""); b.Keep(a); File.WriteAllText(a, "新"); b.Keep(a); b.Keep(Path.Combine(sub, "a.csv"));
        Is("备份的是最早那份，重名的也不丢", File.ReadAllText(Path.Combine(b.Folder, "a.csv")) == "旧" && File.ReadAllText(Path.Combine(b.Folder, "a-2.csv")) == "旧二");
        var b0 = new Backup(); string mine = Path.Combine(sub, "新.md"); b0.Keep(mine); File.WriteAllText(mine, "一"); Is("它自己新建的，再改不算原文件", b0.Keep(mine) && b0.Folder == ""); File.Delete(mine);
        using (File.Open(a, FileMode.Open, FileAccess.Read, FileShare.None)) Is("备份不了会说", !new Backup().Keep(a));
        var b2 = new Backup(b.Folder); File.WriteAllText(other, "旧三"); Is("接着做的，备份还在同一个文件夹，前面的不丢", b2.Folder == b.Folder && b2.Keep(other) && b2.Keep(a) && File.ReadAllText(Path.Combine(b.Folder, "b.csv")) == "旧三" && File.ReadAllText(Path.Combine(b.Folder, "a.csv")) == "旧"); File.Delete(other);
        // 核对
        var proof = new Proof(new[] { a, other }); var j1 = new Job { Paths = { a } }; var j2 = new Job { Paths = { other } }; proof.Check(j1, true, false); proof.Check(j2, true, false); Is("没动过的不算做好", !j1.Did && !j2.Did && !j1.Fine && !j2.Fine);
        proof.Check(j1, true, true); proof.Check(j2, true, true); Is("没拦它也没出错，原来就有的没动：是它觉得不用改；没写出来的还是没做成", j1.Fine && !j1.Did && !j2.Fine && !j2.Did); using (File.Open(a, FileMode.Open, FileAccess.Read, FileShare.None)) { new Proof(new[] { a }).Check(j1, true, true); Is("读不出来的，说不准动没动：不这么算", !j1.Fine && !j1.Did); }
        File.WriteAllText(a, "改了"); File.WriteAllText(other, "名称,数\n甲,1\n", new UTF8Encoding(false)); proof.Check(j1, true, false); proof.Check(j2, true, false);
        Is("真的变了才算", j1.Did && j2.Did && j1.Result.StartsWith("改好了") && j2.Result == "表头加 1 行数据", j1.Result + " " + j2.Result);
        Is("新的中文表格加记号，Excel 不乱码；已有的不动", File.ReadAllBytes(other)[0] == 0xEF && File.ReadAllBytes(a)[0] != 0xEF && File.ReadAllText(other) == "名称,数\n甲,1\n");
        string m1 = Path.Combine(sub, "一.md"), m2 = Path.Combine(sub, "二.csv"); var j3 = new Job { Into = ".", Place = sub }; proof.Check(j3, true, true); Is("名字没定的：一个都没写，不算做好", !j3.Did && !j3.Fine); File.WriteAllText(m1, "字"); File.WriteAllText(m2, "名\n", new UTF8Encoding(false)); j3.Made.AddRange(new[] { m1, m2, Path.Combine(sub, "没写成.md") }); proof.Check(j3, false, false); Is("中途断了：写了几个留着，不算做好", !j3.Did && j3.Made.Count == 2); proof.Check(j3, true, true); Is("从头做到尾才算，说清有几个", j3.Did && j3.Result == "新建了 2 个文件" && File.ReadAllBytes(m2)[0] == 0xEF, j3.Result);
    }
    static void Lists() {
        string d = Fresh("list"), place0 = Fresh("list0"); File.WriteAllText(Path.Combine(d, "旧.md"), "x");
        var e = new Errand { Folder = d };
        Is("乱七八糟的读不出来", !e.Read("好的，我来做！") && !e.Read("{}") && !e.Read("{\"tasks\":3}") && !e.Read("}{"));
        Is("读得出来，前后有别的话也行", e.Read("好：\n```json\n{\"tasks\":[{\"title\":\"甲\",\"detail\":\"d\",\"files\":[\"甲.csv\"]},{\"title\":\"乙\",\"files\":[\"旧.md\"]},{\"title\":\"丙\",\"files\":[]},{\"title\":\"丁\",\"files\":[\"丁.xlsx\"]},{\"title\":\"戊\",\"files\":[\"C:\\\\Windows\\\\戊.txt\"]},{\"title\":\"己\",\"files\":null},{\"title\":\"\"}]}\n```完") && e.Jobs.Count == 6, e.Jobs.Count);
        Is("新建的勾上，改已有的不替用户勾，做不了的说原因", e.Jobs[0].On && !e.Jobs[1].On && e.Jobs[1].Old && e.Jobs[1].Cannot == "" && e.Jobs.Skip(2).All(j => !j.On && j.Cannot.Length > 0), string.Join("|", e.Jobs.Select(j => j.On + j.Cannot)));
        string d2 = Fresh("list2"); e.Jobs[1].On = true; e.Move(d2); Is("换文件夹：重新看有没有同名的，勾过的留着", e.Jobs[0].Paths[0] == Path.Combine(d2, "甲.csv") && !e.Jobs[1].Old && e.Jobs[1].On); File.WriteAllText(Path.Combine(d2, "甲.csv"), "x"); Is("勾好以后多了同名文件：重新问", !Hand.Same(e) && !e.Jobs[0].On && Hand.Same(e));
        e = new Errand { Folder = d }; e.Read("{\"folder\":\"" + d2.Replace("\\", "\\\\") + "\",\"tasks\":[{\"title\":\"a\",\"files\":[\"b.md\"]}]}"); Is("说了放哪就放哪，工作区不变", e.Folder == d && e.Jobs[0].Paths[0] == Path.Combine(d2, "b.md") && e.Tip == ""); e.Move(place0); Is("换工作区：说好放在别处的不跟着走", e.Folder == place0 && e.Jobs[0].Paths[0] == Path.Combine(d2, "b.md")); e = new Errand { Folder = d }; e.Read("{\"folder\":\"" + d2.Replace("\\", "\\\\") + "\",\"tasks\":[{\"title\":\"a\",\"files\":[],\"into\":\".\"}]}"); Is("好几个新文件也跟着去说好的地方", Gate.Same(e.Jobs[0].Place, d2) && e.Folder == d, e.Jobs[0].Place); e = new Errand { Folder = d }; e.Read("{\"folder\":\"C:\\\\\",\"tasks\":[{\"title\":\"a\",\"files\":[\"b.md\"]}]}"); Is("放的地方不行：放原来的，并说明", e.Folder == d && e.Tip.Length > 0);
        // 要读的
        string place = Fresh("from"), note = Path.Combine(place, "原文.md"); File.WriteAllText(note, "x"); Func<string, string> js1 = s => s.Replace("\\", "\\\\");
        Func<string, string, string, Errand> read = (task, file, reads) => { var x = new Errand { Folder = d2, Task = task }; x.Read("{\"tasks\":[{\"title\":\"翻译\",\"files\":[\"" + js1(file) + "\"],\"reads\":[" + string.Join(",", reads.Split('|').Select(r => "\"" + js1(r) + "\"")) + "]}]}"); return x; };
        var r1 = read("翻译 " + note, "译文.md", note); Is("要读的记下来，照样勾上", r1.Jobs[0].Reads.Single() == note && r1.Jobs[0].On, r1.Jobs[0].Cannot);
        r1 = read("翻译 " + place + "\\没有.md", "译文.md", place + "\\没有.md"); Is("用户说的文件找不到：说清楚，不勾", !r1.Jobs[0].On && r1.Jobs[0].Cannot == "要读的“from\\没有.md”没找到，看看路径对不对", r1.Jobs[0].Cannot);
        File.WriteAllText(place + "\\没有.md", "x"); Is("找到了就能勾了", !Hand.Same(r1) && r1.Jobs[0].Cannot == "" && Hand.Same(r1)); r1.Jobs[0].On = true; File.Delete(place + "\\没有.md"); Is("勾好以后文件没了：重新给用户看", !Hand.Same(r1) && !r1.Jobs[0].On);
        r1 = read("把这张表做成表格文件", "表.csv", "截图|D:\\没这个\\截图.png"); Is("助手乱写的不算，不耽误做", r1.Jobs[0].Reads.Count == 0 && r1.Jobs[0].On, r1.Jobs[0].Cannot);
        File.WriteAllText(Path.Combine(d2, "旧笔记.md"), "x"); r1 = read("改", "旧笔记.md", "旧笔记.md|" + note); Is("要改的那个文件，不再另外写要读它", r1.Jobs[0].Reads.Single() == note && r1.Jobs[0].Old);
        r1 = read("汇总", "汇总.md", place); Is("整个文件夹也行，写明是整个", r1.Jobs[0].Reads.Single() == place + "\\" && FolderMenu.Brief(r1.Jobs[0].Reads[0], d2) == "hand\\from（整个文件夹）" && r1.Jobs[0].On, r1.Jobs[0].Cannot); r1 = read("汇总", "汇总.md", "C:\\"); Is("整个盘不行", !r1.Jobs[0].On && r1.Jobs[0].Cannot.Contains("范围太大"), r1.Jobs[0].Cannot); r1 = read("看看", "a1.md", Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\win.ini"); Is("系统里的不行", !r1.Jobs[0].On && r1.Jobs[0].Cannot.Contains("系统"), r1.Jobs[0].Cannot);
        Is("文件写得短，看得出在哪", FolderMenu.Brief(note, d2) == "from\\原文.md" && FolderMenu.Brief(d2 + "\\a.md", d2) == "a.md" && FolderMenu.Brief(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) + "\\a.md", d2) == "桌面\\a.md"); Is("文件夹名字太长就只留最后一层", FolderMenu.Quote("D:\\很长很长很长很长的名字\\又是很长很长的名字\\论文") == "“…\\论文”" && FolderMenu.Quote("D:\\论文") == "“D:\\论文”");
        Is("要 Word 的：说明先写成 md", new[] { "存成 word 文档", "写成Word", "a.docx" }.All(s => read(s, "a2.md", note).Tip.Contains("Word")) && new[] { "翻译这个 password", "整理" }.All(s => read(s, "a2.md", note).Tip == ""));
        r1 = new Errand { Folder = d }; r1.Jobs.Add(new Job { Title = "a", On = true, Did = true }); r1.Miss(new[] { new Wish("read", note) }); Is("都做好了，再让它读也没用", !r1.More && !r1.Grant()); r1.Jobs.Add(new Job { Title = "b", On = true }); r1.Miss(new[] { new Wish("read", note.ToUpper()) }); r1.Stop("运行命令：x", true); Is("让它读：记下来，从头清爽", r1.Wishes.Count == 1 && r1.More && r1.Grant() && r1.Granted.Single().What == note && r1.Wishes.Count + r1.Stopped.Count + r1.Barred.Count == 0);
        r1 = new Errand { Folder = d }; r1.Jobs.Add(new Job { Title = "a", On = true, Did = true }); string plus = Path.Combine(d, "多的.md"); File.Delete(plus); r1.Miss(new[] { new Wish("write", plus), new Wish("web", "查 a") }); r1.Miss(new[] { new Wish("web", "查 b"), new Wish("web", "查 a") }); Is("上网的合成一样，都写着", r1.Wishes.Count == 2 && r1.Wishes[1].What == "查 a；查 b", r1.Wishes[1].What);
        Is("都做好了，多写一个文件还能点", r1.More && r1.Ready); r1.Wishes[0].On = false; Is("只剩上网，点了没用", !r1.Ready && !r1.Grant()); r1.Wishes[0].On = true; r1.Jobs.Add(new Job { Title = "b", On = true }); File.WriteAllText(plus, "x"); Is("点之前文件刚好有了：再给用户看一眼，不直接改", !r1.Grant() && r1.Wishes[0].Old && !r1.Wishes[0].On && r1.Granted.Count == 0); r1.Wishes[0].On = true; r1.Wishes[1].On = false; Is("看过再勾就行，没勾的不给", r1.Grant() && r1.Granted.Single().What == plus); File.Delete(plus);
        // 拖进来的：清单上漏了就补上，写了的不重复
        Func<string, string, Errand> drag = (files, given) => { var x = new Errand { Folder = d2, Task = "翻译", Given = given.Split('|').ToList() }; x.Read("{\"tasks\":[" + files + "]}"); return x; };
        r1 = drag("{\"title\":\"甲\",\"files\":[\"甲2.md\"]},{\"title\":\"装软件\",\"files\":[]}", note + "|" + place); Is("拖进来的，清单漏了就补上", string.Join("|", r1.Jobs[0].Reads) == note + "|" + place + "\\" && r1.Jobs[0].On && r1.Jobs[1].Reads.Count == 0, string.Join("|", r1.Jobs[0].Reads));
        r1 = drag("{\"title\":\"甲\",\"files\":[\"甲2.md\"],\"reads\":[\"" + js1(note) + "\"]},{\"title\":\"乙\",\"files\":[\"乙2.md\"]}", note + "|" + place); Is("写了的不重复；文件夹里已经挑了一个，就不再加整个", r1.Jobs[0].Reads.Single() == note && r1.Jobs[1].Reads.Count == 0, string.Join("|", r1.Jobs[1].Reads)); r1 = drag("{\"title\":\"改\",\"files\":[\"" + js1(note) + "\"]}", note); Is("拖进来就是要改它：不另外写要读", r1.Jobs[0].Reads.Count == 0 && r1.Jobs[0].Old);
        // 名字没定的
        Func<string, Errand> open = into => { var x = new Errand { Folder = d }; x.Read("{\"tasks\":[{\"title\":\"都翻译\",\"files\":[],\"into\":\"" + js1(into) + "\"}]}"); return x; };
        r1 = open("."); Is("名字没定的：能做，不替用户勾", r1.Jobs[0].Cannot == "" && !r1.Jobs[0].On && Gate.Same(r1.Jobs[0].Place, d), r1.Jobs[0].Cannot + r1.Jobs[0].Place); r1.Jobs[0].On = true; Is("勾过了，再看一眼还是勾着", Hand.Same(r1) && r1.Jobs[0].On); r1.Move(d2); Is("换文件夹跟着走，勾过的留着", Gate.Same(r1.Jobs[0].Place, d2) && r1.Jobs[0].On);
        r1 = open(d + "\\英文"); r1.Move(d2); Is("写了完整路径的，在里面就跟着走", r1.Jobs[0].Place == d2 + "\\英文", r1.Jobs[0].Place); r1 = open(place); r1.Move(d2); Is("在别处的，不跟着走", r1.Jobs[0].Place == place); Is("整个盘、系统里、网络上不行", new[] { "C:\\", Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"\\127.0.0.1\x" }.All(x => open(x).Jobs[0].Cannot == "这个地方不能动"));
        Is("网络上的文件、文件夹：不去碰", read("a", @"\\127.0.0.1\x\y.md", "").Jobs[0].Cannot == "这个地方不能动"); r1 = new Errand { Folder = d }; r1.Read("{\"folder\":\"\\\\\\\\127.0.0.1\\\\x\\\\y\",\"tasks\":[{\"title\":\"a\",\"files\":[\"b.md\"]}]}"); Is("让放到网络上的：先放工作区里，并说明", r1.Folder == d && r1.Jobs[0].Paths[0] == d + "\\b.md" && r1.Tip.Length > 0, r1.Folder); r1 = new Errand(); Is("还没有工作区：等着选", r1.Homeless && !new Errand { Folder = d }.Homeless); r1.Step = Step.Off; Is("没选就算了：说清楚", !r1.Homeless && r1.Sum() == "没有选工作区，什么都没做。");
        r1 = open("."); r1.Jobs[0].On = true; r1.Jobs[0].Made.Add(d + "\\一.md"); r1.Peek("上网：x"); r1.Step = Step.Done; Is("没做完也说清写了几个、看了什么", r1.Sum().Contains("没做完：都翻译（已经新建了 1 个文件）") && r1.Sum().Contains("另外看了的：上网：x"), r1.Sum());
        // 另存一份：已经有的不动，换个没人用的名字
        string d3 = Fresh("fork"), had = d3 + "\\笔记.md"; File.WriteAllText(had, "x"); File.WriteAllText(d3 + "\\笔记 (2).md", "x"); r1 = new Errand { Folder = d3 }; r1.Read("{\"tasks\":[{\"title\":\"改\",\"files\":[\"笔记.md\",\"新的.md\"]},{\"title\":\"另一件\",\"files\":[\"笔记 (3).md\"]}]}"); var j0 = r1.Jobs[0]; Func<string> names = () => string.Join("|", j0.Names) + " " + j0.On + " " + j0.Old + " " + string.Join("|", j0.Reads);
        r1.Fork(j0); Is("另存一份：跳过已经有的和别的几件要写的，新的那个不变，替用户勾上，原来的能看", names() == "笔记 (4).md|新的.md True False " + had && j0.Paths[0] == d3 + "\\笔记 (4).md" && j0.Spared(d3).Single() == had, names()); r1.Fork(j0); Is("再点一次换回来", names() == "笔记.md|新的.md False True " && j0.Was.Count == 0, names());
        r1.Fork(j0); File.WriteAllText(d3 + "\\笔记 (4).md", "x"); Is("勾好以后，另存的名字也被占了：再给用户看一眼", !Hand.Same(r1) && !j0.On && j0.Old); r1.Fork(j0); Is("再点就再换一个", names() == "笔记 (5).md|新的.md True False " + had, names()); var js3 = new JavaScriptSerializer(); Is("存进历史，还知道哪个不能动", js3.Deserialize<Errand>(js3.Serialize(r1)).Jobs[0].Spared(d3).Single() == had); Is("再看一眼没变，不会换回去", Hand.Same(r1) && names().StartsWith("笔记 (5).md")); r1.Move(d2); Is("换了工作区：那边没有同名的，就用原来的名字", names() == "笔记.md|新的.md True False " && j0.Paths[0] == d2 + "\\笔记.md", names());
        r1 = new Errand { Folder = d2 }; r1.Read("{\"folder\":\"" + js1(d3) + "\",\"tasks\":[{\"title\":\"改\",\"files\":[\"笔记.md\"]}]}"); j0 = r1.Jobs[0]; r1.Fork(j0); Is("放在别处的，另存也在那里", j0.Paths.Single() == d3 + "\\笔记 (3).md" && j0.On, j0.Paths[0]);
        // 要上网的
        r1 = new Errand { Folder = d2 }; r1.Read("{\"tasks\":[{\"title\":\"查价格\",\"files\":[\"价格.csv\"],\"web\":\" 显卡的\\n价格 \"},{\"title\":\"整理\",\"files\":[\"整理.md\"],\"web\":\"\"}]}"); Is("要上网的写在清单上，不替用户勾；不用上网的照旧", r1.Jobs[0].Web == "显卡的 价格" && !r1.Jobs[0].On && r1.Jobs[0].Cannot == "" && r1.Jobs[1].Web == "" && r1.Jobs[1].On, r1.Jobs[0].Web); r1.Jobs[0].On = true; Is("勾过了，再看一眼还是勾着", Hand.Same(r1) && r1.Jobs[0].On);
        // 文件夹里有哪些文件
        string pile = Fresh("pile"); Is("空的说没有文件", Shelf.Tell(new[] { pile }).EndsWith("- " + pile + "：没有文件\n")); foreach (string n in new[] { "b.md", "a、1.md", "藏.md" }) File.WriteAllText(Path.Combine(pile, n), "x"); File.SetAttributes(pile + "\\藏.md", FileAttributes.Hidden); Is("名字都在，藏起来的不算，同一个文件夹只说一次", Shelf.Tell(new[] { pile, pile + "\\" }).Split('\n').Skip(1).First() == "- " + pile + "：a、1.md | b.md" && Shelf.Tell(new[] { pile, pile.ToUpper() + "\\" }).Split('\n').Length == 3, Shelf.Tell(new[] { pile, pile + "\\" }));
        Directory.CreateDirectory(pile + "\\小"); Is("子文件夹只说有几个", Shelf.Tell(new[] { pile }).EndsWith("b.md（另外有 1 个子文件夹，里面的没列）\n")); for (int i = 0; i < 205; i++) File.WriteAllText(pile + "\\x" + i + ".txt", "x"); File.SetLastWriteTimeUtc(pile + "\\b.md", DateTime.UtcNow.AddYears(-3)); string many = Shelf.Tell(new[] { pile }); Is("太多就只写最近改过的，并说明", many.Contains("只写了最近改过的 200 个，还有别的") && !many.Contains("b.md") && many.Split('|').Length == 200, many.Split('|').Length); Is("看不了的不出错", Shelf.Tell(new[] { pile + "\\没有" }).EndsWith("：看不了\n"));
        e.Step = Step.Done; e.Jobs[0].Did = true; e.Stopped.Add("运行命令：x"); var t = new Turn { Question = "q", Errand = e, By = "m" }; t.Tell(e.Sum()); var js = new JavaScriptSerializer(); var back = js.Deserialize<Said>(js.Serialize(Said.Of(t))).Back(false);
        Is("存进历史再打开，结果还在", back.Errand.Step == Step.Done && back.Errand.Jobs[0].Did && back.Errand.Jobs[0].Paths[0] == e.Jobs[0].Paths[0] && back.Errand.Stopped.Single() == "运行命令：x" && back.Answer.Contains("助手做好了 1 件"), back.Answer); Is("前一版记的“想读”，照样能打开", js.Deserialize<Record>("{\"Turns\":[{\"Question\":\"a\",\"Answer\":\"b\",\"Errand\":{\"Task\":\"t\",\"Folder\":\"D:\\\\x\",\"Step\":3,\"Jobs\":[{\"Title\":\"t\",\"On\":true}],\"Wanted\":[\"D:\\\\y.md\"],\"Allowed\":[\"D:\\\\z.md\"]}}]}").Talk()[0].Errand.Jobs.Count == 1); Is("以前的历史没有这一项，照样能读", js.Deserialize<Record>("{\"Turns\":[{\"Question\":\"a\",\"Answer\":\"b\"}]}").Talk()[0].Errand == null && js.Deserialize<Record>("{\"Turns\":[]}").Link != null);
    }
    static void Judging() {
        Func<string, bool, Turn> t = (s, judge) => { var x = new Turn { Judge = judge }; foreach (char c in s) x.Add(c.ToString()); return x; };
        Is("模型说交给助手", t("【交给助手】", true).Wants && t("\n **【交给助手】**", true).Wants && t("好的。【交给助手】", true).Wants); Is("那一句不显示", t("【交给助手】", true).Answer == "" && t("【交给", true).Answer == "" && t(" **【交", true).Answer == "");
        Is("普通回答不受影响", !t("残差最重要。", true).Wants && t("残差最重要。", true).Answer == "残差最重要。" && t("【注意】别点", true).Answer == "【注意】别点" && !t("【交给助手】", false).Wants); Is("长篇回答里提到，不算", !t("你可以点【交给助手】" + new string('好', 80), true).Wants);
        var f = new Fake(); var set = new Settings { Now = { Url = f.Url, Model = "m" } }; set.Now.SetKey(KEY); var c2 = new Client(set) { Who = u => "" }; f.Reply = (n, s) => Fake.Sse(s, Fake.D("【交给"), Fake.D("助手】"), Fake.End, "[DONE]");
        var q = Q("存成文件"); q.Judge = true; string e = Ask(c2, q); Is("要分的时候才教它分", e == "" && q.Wants && f.Bodies[0].Contains("【交给助手】"), e); f.Clear(); f.Reply = (n, s) => Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]"); Ask(c2, Q("a")); Is("没装助手的，和以前一样问", !f.Bodies[0].Contains("交给助手"));
        Is("建议按情况给", string.Join("|", Clarify.Ideas(new Turn { Question = "哪个部件最重要？" })) == Clarify.Note && Clarify.Ideas(new Turn { Question = "整理一下这张表" }).First() == Clarify.Same && Clarify.Ideas(new Turn { Question = Draft.Explain }).Count == 1);
        var tab = new Turn { Question = "为什么" }; tab.Add("如下\n| a | b |\n|---|---|\n| 1 | 2 |"); Is("答案里有表格才提表格", Clarify.Ideas(tab).First() == Clarify.Table);
    }
    static Errand Sample(Step step) {
        string d = Papers;
        var e = new Errand { Task = "x", Folder = d, Step = step, Typed = true, Can = new Choices { Model = "neon", Level = "high", Models = { new Choice { Id = "neon", Name = "Gemini 4 Neon" }, new Choice { Id = "carbon", Name = "Gemini 4 Carbon" } }, Levels = { new Choice { Id = "low", Name = "Low" }, new Choice { Id = "medium", Name = "Medium" }, new Choice { Id = "high", Name = "High" } } } };
        e.Jobs.Add(new Job { Title = "把表格做成表格文件", Detail = "4 行数据，Excel 能直接打开", Names = { "消融实验.csv" }, Paths = { d + "\\消融实验.csv" }, On = true });
        e.Jobs.Add(new Job { Title = "写一段中文小结", Detail = "三句话说清哪个部件最重要", Names = { "消融实验小结.md" }, Paths = { d + "\\消融实验小结.md" }, On = true });
        e.Jobs.Add(new Job { Title = "把小结加到论文笔记里", Detail = "加在末尾", Names = { "论文笔记.md" }, Paths = { d + "\\论文笔记.md" }, Old = true });
        e.Jobs.Add(new Job { Title = "安装一个软件", Cannot = "这一版只会新建和改文字类的文件，这件还做不了" });
        return e;
    }
    static AnswerView Board(Errand e, Turn before = null) {
        var a = new AnswerView(new Settings { Now = { Model = "gemini-4-neon" } }) { Helps = () => true, Width = 500, Height = 640 };
        if (before != null) { a.Begin(before, null); a.Finish(null); }
        a.Begin(new Turn { Question = "把这张表做成表格文件，再写一段中文小结", Errand = e }, null);
        if (e.Step == Step.Run || e.Step == Step.Look) { a.Refresh(); a.Working(true, "正在写 消融实验小结.md…　12 秒"); } else a.Finish(null);
        return a;
    }
    static void Boards() {
        var e = Sample(Step.List); var a = Board(e); string got = ""; a.Orders.Start = () => got = "start"; a.Orders.Rule = r => { e.Rule = r; e.Touch(); a.Refresh(); };
        var says = Texts(a); Is("清单：每件都在，改已有的标明", says.Contains("把表格做成表格文件") && says.Contains("会写：消融实验.csv（新建，Excel 能打开）") && says.Contains("会写：消融实验小结.md（新建）") && says.Contains("会改：论文笔记.md（改前先备份）") && says.Contains("这一版只会新建和改文字类的文件，这件还做不了"));
        var ticks = Under(a.Jobs).OfType<CheckBox>().ToList(); Is("新建的勾上了，改已有的没勾，做不了的勾不了", ticks[0].IsChecked == true && ticks[2].IsChecked == false && !ticks[3].IsEnabled); Is("开始做几件，跟着勾的变", Word(a.Jobs, "开始做 2 件") != null); foreach (int i in new[] { 0, 1 }) { ticks[i].IsChecked = false; ticks[i].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } Is("一件都没勾就不能开始", !Word(a.Jobs, "开始做 0 件").IsEnabled); e.Jobs[0].On = e.Jobs[1].On = true; e.Touch(); a.Refresh();
        Is("默认只做勾上的，写明中途不用确认", a.Jobs.Rule.Says == "只做勾上的" && Texts(a).Contains("只做勾上的，中途不用你确认。")); Is("写着交给谁、哪个模型、想多深", a.Jobs.Helper.Says == "agy，Gemini 4 Neon high", a.Jobs.Helper.Says); Is("文件夹写得短", a.Jobs.Folder.Says == "文档\\Asking", a.Jobs.Folder.Says);
        Draw(a, 500, 640, "job-list"); Draw(a.Jobs.Helper.List(), 340, 300, "job-menu-model"); Draw(a.Jobs.Rule.List(), 340, 300, "job-menu-rule"); string own = Fresh("own"), usual = Fresh("usual"); var pick = new Orders { Usual = () => usual }; string moved = ""; pick.Move = f => moved = f; pick.Browse = f => null; var menu = new FolderMenu(new Errand { Folder = own }, pick).List(); Draw(menu, 340, 260, "job-menu-folder"); var rows = Under(menu).OfType<Button>().ToList();
        Is("工作区：现在的、默认的、选别的", rows.Count == 3 && Texts(menu).Contains("默认") && Texts(menu).Contains("选别的文件夹…") && Texts(menu).Any(x => x.Contains("只管这次对话")), string.Join("|", Texts(menu))); Click(rows[1]); Is("点一下就换", moved == usual); Click(rows[2]); Is("没挑就不变", moved == usual); pick.Usual = () => ""; Is("没有默认的：不列", Under(new FolderMenu(new Errand { Folder = own }, pick).List()).OfType<Button>().Count() == 2);
        // 还没有工作区
        var none = new Errand { Task = "x", Typed = true }; a = Board(none); a.Finish(null); a.Orders.Browse = f => own; string chose = ""; a.Orders.Move = f => chose = f; Is("第一次：先请用户选，不替用户定", Texts(a).Contains("先给助手选个工作区") && Texts(a).Any(x => x.Contains("选好就记成默认的")) && Word(a, "不用做，直接回答") != null && Word(a, "算了") != null, string.Join("|", Texts(a))); Draw(a, 500, 640, "job-room"); Click(Word(a, "选文件夹…")); Is("选了就用它", chose == own); none.Tip = "原来的工作区 D:\\x 不见了"; a = Board(none); a.Orders.Usual = () => usual; a.Finish(null); none.Touch(); a.Refresh(); Is("不见了的说清楚", Texts(a).Contains("原来的工作区 D:\\x 不见了。") && Texts(a).Any(x => x.Contains("只管这次对话"))); e = Sample(Step.List); a = Board(e); a.Orders.Start = () => got = "start"; a.Orders.Rule = r => { e.Rule = r; e.Touch(); a.Refresh(); };
        Is("权限只有两档", Under(a.Jobs.Rule.List()).OfType<Button>().Count() == 2); Click(Under(a.Jobs.Rule.List()).OfType<Button>().ElementAt(1)); Is("能换权限等级，字跟着变", e.Rule == Rule.Folder && a.Jobs.Rule.Says == "“文档\\Asking”里放手做" && Texts(a).Contains("“文档\\Asking”里不问你，别处的先问。")); Click(Word(a.Jobs, "开始做 2 件")); Is("点开始", got == "start");
        e.Can = new Choices { Model = "p", Models = { new Choice { Id = "p", Name = "Plain" } } }; e.Touch(); a.Refresh(); Is("不能调思考的模型，不显示思考程度", a.Jobs.Helper.Says == "agy，Plain" && !Texts(a.Jobs.Helper.List()).Contains("思考程度"));
        // 大字是做什么，小字一行一个权限
        e = Sample(Step.List); e.Jobs.RemoveRange(1, 3); e.Jobs[0] = new Job { Title = "翻译读书笔记为英文", Detail = "全文翻译", Paths = { e.Folder + "\\英文笔记1.md" }, Reads = { "D:\\test\\Asking测试材料\\3和4-读书笔记.md" }, On = true }; a = Board(e); var small = Texts(Under(a.Jobs).OfType<CheckBox>().Single());
        Is("读和写各一行，写法一样", string.Join("|", small) == "翻译读书笔记为英文|会读：Asking测试材料\\3和4-读书笔记.md|会写：英文笔记1.md（新建）", string.Join("|", small)); Draw(a, 500, 640, "job-reads");
        e = Sample(Step.List); var keep = e.Jobs[2]; e.Jobs[0].Web = "两个专有名词的译法"; e.Jobs[0].On = false; a = Board(e); Is("要上网的，清单上写明查什么，没替用户勾", Texts(a).Contains("会上网：两个专有名词的译法") && Under(a.Jobs).OfType<CheckBox>().First().IsChecked == false); Is("会改动已有文件的才有另存", Under(a.Jobs).OfType<Button>().Count(b => (b.Content as string ?? "").Contains("另存")) == 1); a.Orders.Fork = j => { if (j == keep) j.On = true; }; Click(Word(a.Jobs, "另存一份，不动原来的")); Is("点另存，勾选框不会跟着变", keep.On); keep.On = false; Draw(a, 500, 640, "job-fork"); keep.Old = false; keep.On = true; keep.Was.Add("论文笔记.md"); keep.Names[0] = "论文笔记 (2).md"; keep.Paths[0] = e.Folder + "\\论文笔记 (2).md"; keep.Reads.Add(e.Folder + "\\论文笔记.md"); a = Board(e); Is("另存以后写明新名字，能换回来", Texts(a).Contains("会读：论文笔记.md") && Texts(a).Contains("会写：论文笔记 (2).md（新建）") && Word(a.Jobs, "不另存了，还是改原来的") != null, string.Join("|", Texts(a))); Draw(a, 500, 640, "job-forked");
        e = Sample(Step.List); e.Jobs.RemoveRange(1, 3); e.Jobs[0] = new Job { Title = "翻译读书笔记为英文", Paths = { e.Folder + "\\英文笔记1.md" }, Reads = { "D:\\test\\Asking测试材料\\3和4-读书笔记.md" }, On = true };
        e.Step = Step.Done; e.Miss(new[] { new Wish("read", "D:\\test\\Asking测试材料\\词汇表.md") }); a = Board(e); Errand gone = null; a.Orders.More = x => gone = x; Is("漏写的：说清是哪个，能点，一样的不用勾", Texts(a).Contains("会读：Asking测试材料\\词汇表.md") && Texts(a).Contains("它还想做这一步，清单上没写，先拦下了") && Texts(a).Contains("没做完，一件都没做成") && !Under(a.Jobs).OfType<CheckBox>().Any(), string.Join("|", Texts(a))); Draw(a, 500, 640, "job-wanted"); Click(Word(a, "让它做，接着做")); Is("点了接着做这一件", gone == e);
        e.Miss(new[] { new Wish { Kind = "write", What = e.Folder + "\\术语表.md", On = true }, new Wish { Kind = "write", What = e.Folder + "\\旧笔记.md", Old = true }, new Wish("web", "查两个专有名词的译法") }); e.Peek("读：旧笔记.md（没来问）"); a = Board(e); says = Texts(a); Is("几样的一个个勾，写法和清单一样", says.Contains("会写：术语表.md（新建）") && says.Contains("会改：旧笔记.md（改前先备份）") && says.Contains("会上网：查两个专有名词的译法") && says.Contains("它还想做这几步，清单上没写，先拦下了")); Is("没来问就看了的，也说", says.Any(x => x.StartsWith("它还看了：读：旧笔记.md（没来问）") && x.Contains("拦不到"))); Draw(a, 500, 640, "job-wishes");
        ticks = Under(a.Jobs).OfType<CheckBox>().ToList(); Is("改已有的不替用户勾", string.Join(" ", ticks.Select(x => x.IsChecked)) == "True True False True", string.Join(" ", ticks.Select(x => x.IsChecked))); foreach (var x in ticks) { x.IsChecked = false; x.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); } Is("一样都没勾就不能点", !Word(a, "让它做，接着做").IsEnabled && e.Wishes.All(x => !x.On)); ticks[0].IsChecked = true; ticks[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Is("勾一样就能点", Word(a, "让它做，接着做").IsEnabled); e.Wishes.RemoveRange(1, 3);
        var older = a.Jobs; a.Begin(new Turn { Question = "别的" }, null); Is("说到下一句，就不能再接着做上一件", Word(older, "让它做，接着做") == null && Texts(older).Any(x => x.Contains("在下面说一声"))); e.Jobs[0].Did = true; e.Touch(); Is("都做好了，再读也没用，没有这个按钮", Word(Board(e), "让它做，接着做") == null); e.Miss(new[] { new Wish { Kind = "write", What = e.Folder + "\\术语表.md", On = true } }); Is("都做好了，还想多写一个的，有按钮", Word(Board(e), "让它做，接着做") != null);
        e.Wishes.Clear(); e.Granted.Add(new Wish { Kind = "write", What = e.Folder + "\\术语表.md", On = true }); e.Touch(); Is("允许了却没写的，说出来", Texts(Board(e)).Contains("你允许了，它没写：术语表.md"));
        // 名字没定的
        e = Sample(Step.List); e.Jobs.RemoveRange(1, 3); e.Jobs[0] = new Job { Title = "把笔记都翻译成英文", Into = ".", Place = e.Folder, Reads = { "D:\\test\\笔记合集\\" } }; a = Board(e); small = Texts(Under(a.Jobs).OfType<CheckBox>().Single()); Is("名字没定的：说清放哪、名字后面才定，没替用户勾", string.Join("|", small) == "把笔记都翻译成英文|会读：test\\笔记合集（整个文件夹）|会写：“文档\\Asking”里的多个新文件，名字做的时候才定" && Under(a.Jobs).OfType<CheckBox>().Single().IsChecked == false, string.Join("|", small)); Draw(a, 500, 640, "job-many");
        e.Jobs[0].On = true; e.Step = Step.Run; e.Jobs[0].Made.AddRange(Enumerable.Range(1, 5).Select(x => e.Folder + "\\" + x + ".md")); a = Board(e); Is("做到一半：说写好几个了", Texts(a).Contains("写好 5 个了"), string.Join("|", Texts(a))); e.Step = Step.Done; e.Jobs[0].Did = true; a = Board(e); string shown = ""; a.Orders.Open = p => shown = p; Is("很多个合成一行", Texts(a).Contains("5 个新文件") && Texts(a).Contains("都在“文档\\Asking”里") && Word(a.Jobs, "打开") == null); Click(Word(a.Jobs, "所在文件夹")); Is("能打开那个文件夹", shown == e.Folder); Draw(a, 500, 640, "job-many-done"); e.Jobs[0].Did = false; e.Halted = true; e.Jobs[0].Made.RemoveRange(2, 3); a = Board(e); Is("停下的：写了的看得见，还算没做完", Texts(a).Contains("停下了，只做了一部分") && Texts(a).Contains("1.md") && Texts(a).Contains("2.md") && Texts(a).Contains("只做了一部分：把笔记都翻译成英文（写好 2 个）") && !Texts(a).Any(x => x.StartsWith("还没做")));
        e = Sample(Step.List); e.Peek("读：旧笔记.md（没来问）"); Is("列清单时就偷看了的，清单上说", Texts(Board(e)).Any(x => x.StartsWith("它还看了：读：旧笔记.md"))); e.Step = Step.Off; e.Touch(); Is("算了也照样说", Texts(Board(e)).Any(x => x.StartsWith("它还看了：读：旧笔记.md")));
        e = Sample(Step.Run); a = Board(e); Draw(a, 500, 640, "job-wait"); Is("还没动笔：说清在看内容，后面的才是等着", Texts(a).Count(x => x == "正在看内容，还没开始写") == 1 && Texts(a).Count(x => x == "等着") == 1, string.Join("|", Texts(a)));
        e.Jobs[0].Now = true; e.Touch(); a.Refresh(); Is("动笔了就说在写哪个", Texts(a).Contains("正在写 消融实验.csv") && !Texts(a).Contains("正在看内容，还没开始写"));
        e = Sample(Step.Run); e.Jobs[0].Did = true; e.Jobs[1].Now = true; a = Board(e); Draw(a, 500, 640, "job-run"); bool? nod = null; a.Orders.Nod = y => nod = y; e.Asking = new Want { Kind = "edit", Paths = { "D:\\别处\\清单外.md" } }; e.Touch(); a.Refresh(); var yes = Word(a.Jobs, "同意这一次"); e.Stop("运行命令：npm install"); a.Refresh(); Is("正点着时，按钮不会被换掉", Word(a.Jobs, "同意这一次") == yes); Click(yes); Is("清单外的能点同意", nod == true); Draw(a, 500, 640, "job-ask");
        e = Sample(Step.Done); e.Jobs[0].Did = e.Jobs[1].Did = true; e.Jobs[0].Result = "表头加 4 行数据"; e.Jobs[1].Result = "全文 86 个字"; e.Stop("运行命令：npm install", true); e.Stop("新建：清单外.md"); e.Said = "表格照原文抄的，延迟那一列单位没写，按毫秒记的。"; e.Kept = "x"; a = Board(e); string file = ""; a.Orders.Open = p => file = p; says = Texts(a); Is("做好了：没勾的、没让做的都说", says.Contains("做好了，共 2 件") && says.Any(x => x.StartsWith("你没勾，没有做：把小结加到论文笔记里")) && says.Any(x => x.Contains("npm install") && x.Contains("这一版不让它做") && !x.Contains("说一声")) && says.Any(x => x.Contains("清单外.md") && x.Contains("没让它做") && x.Contains("说一声"))); Click(Word(a.Jobs, "打开")); Is("能打开文件", file.EndsWith("消融实验.csv"), file); Is("做完提示能接着说", a.Hint == "想改哪里，接着说", a.Hint); Is("助手的事下面不再有复制和交给助手", a.HandButton.Visibility != Visibility.Visible); Draw(a, 500, 640, "job-done");
        e = Sample(Step.Done); e.Jobs[0].Did = true; e.Halted = true; Is("停下了", Texts(Board(e)).Contains("停下了，做好 1 件") && Texts(Board(e)).Contains("还没做：写一段中文小结")); e = Sample(Step.Done); e.Error = "agy 自己退出了，再试一次。"; a = Board(e); Is("没做成", Texts(a).Contains("没做完，一件都没做成") && Texts(a).Contains(e.Error)); Draw(a, 500, 640, "job-failed");
        e = Sample(Step.Done); e.Jobs.RemoveRange(1, 3); e.Jobs[0] = new Job { Title = "翻译并存为英文笔记", Paths = { e.Folder + "\\英文笔记2.md" }, Same = { e.Folder + "\\英文笔记2.md" }, On = true, Old = true }; e.Kept = "x"; e.Said = "英文笔记2.md 里本来就是完整的英文翻译，数字也对得上，所以没有改动。"; a = Board(e); Is("都没改动：标题照实说，不标绿，不提备份", Texts(a).Contains("看过了，没有改动") && !Texts(a).Any(x => x.Contains("没做完") || x.StartsWith("还没做")) && Word(a.Jobs, "打开") != null && Word(a.Jobs, "看备份") == null && Texts(a).Any(x => x.Contains("重新做，盖掉原来的")), string.Join("|", Texts(a))); Draw(a, 500, 640, "job-same"); var js2 = new JavaScriptSerializer(); var old2 = js2.Deserialize<Errand>(js2.Serialize(e)); Is("从历史打开也一样", old2.Jobs[0].Fine && Texts(Board(old2)).Contains("看过了，没有改动"));
        e.Extra.Add(e.Folder + "\\别的.md"); Is("还改了别的，就照样提备份", Word(Board(e).Jobs, "看备份") != null);
        // 交给助手…
        var t = new Turn { Question = "帮我整理一下这张表" }; t.Add("残差连接最重要。去掉它，准确率从 83.6% 掉到 71.8%。\n\n| 部件 | 少了 |\n|---|---|\n| 残差 | 11.8 |"); a = new AnswerView(new Settings { Now = { Model = "gemini-4-neon" } }) { Width = 500, Height = 640 }; a.Begin(t, null); a.Finish(null); Is("没有助手就没有这个按钮", a.HandButton.Visibility != Visibility.Visible); a.Helps = () => true; a.Finish(null); Draw(a, 500, 640, "hand-button"); Is("有答案、有助手，才有这个按钮", a.HandButton.Visibility == Visibility.Visible);
        Draft said = null; a.Hand += d => said = d; Click(a.HandButton); Is("先问想做什么，这时不显示接着问", a.Asking != null && !a.CanType && a.HandButton.Visibility != Visibility.Visible && Texts(a).Contains("想让助手做什么？")); Is("三个现成的", Word(a, Clarify.Same) != null && Word(a, Clarify.Table) != null && Word(a, Clarify.Note) != null); Draw(a, 500, 640, "hand-ask"); Click(Word(a, "不用了")); Is("不用了：回到原样", a.Asking == null && a.CanType && a.HandButton.Visibility == Visibility.Visible);
        Click(a.HandButton); Click(Word(a, Clarify.Note)); Is("点现成的", said != null && said.Text == Clarify.Note && a.CanType); Click(a.HandButton); a.Asking.Input.Text = "翻成中文"; Click(Under(a.Asking).OfType<Button>().First(b => b.Content is System.Windows.Shapes.Path)); Is("自己写也行", said.Text == "翻成中文"); Click(a.HandButton); a.Reset(); Is("换去别的对话，问到一半的收起来", a.Asking == null && a.CanType);
    }
    /// 打开“自己走动”以后，多久走起来
    static void Keen() {
        var late = new List<double>();
        for (int i = 0; i < 30; i++) {
            var p = new Play(500 + i); p.S.Room = d => 200; p.Run(20 + i * 9); // 随便什么时候打开：站着、坐着、写着
            p.S.Roam = true; double s = 0; while (p.S.Way == 0 && s < 400) { p.Run(0.2); s += 0.2; } late.Add(s);
        }
        log.WriteLine("     最慢 " + late.Max().ToString("0") + " 秒，平均 " + late.Average().ToString("0") + " 秒");
        Is("打开走动：半分钟内就走起来", late.Max() <= 30, late.Max().ToString("0") + " 秒");
    }

    /// 整个程序，加上假的提问模型和假的 agy。no：第几路，各用各的文件
    class Rig {
        public readonly Hub Hub; public readonly Settings Set; public readonly Fake Net = new Fake { PurseCode = "500 X" };
        public readonly string Work, Logs, Exe = typeof(Test).Assembly.Location;
        readonly string no;
        public Rig(Bitmap shot, string no, string work) {
            this.no = no;
            Gate.Home = Path.Combine(dir, "home"); Settings.Where = Path.Combine(dir, "settings-hand" + no + ".json"); File.Delete(Settings.Where); Past.Where = Fresh("history" + no); Backup.Where = Fresh("backup" + no);
            Logs = Path.Combine(dir, "hand", "agy" + no + ".txt"); File.Delete(Logs); Environment.SetEnvironmentVariable("FAKE_AGY_LOG", Logs);
            Agy.Find = () => Exe; Be("good");
            Clips.Has = () => false; Clips.Files = () => null; // 真的剪贴板不碰
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // 假的提问模型：带“文件”的说要做，别的照常答
            Net.Reply = (n, s) => { string b; lock (Net) b = Net.Bodies[n - 1]; string last = b.Substring(b.LastIndexOf("\"role\":\"user\"")); Fake.Sse(s, Fake.D(last.Contains("文件") && !last.Contains("只问") && b.Contains("要存成文件") ? "【交给助手】" : "答好了"), Fake.End, "[DONE]"); };
            Set = new Settings { Now = { Model = "m" } }; Set.Now.SetKey(KEY); Set.Now.Url = Net.Url; Set.Aide.Space = Work = Fresh(work);
            Hub = new Hub(Set) { Hot = (m, v) => true, Grab = r => new Bitmap(shot, r.Size).Clone(new Rectangle(System.Drawing.Point.Empty, r.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb) };
            Hub.client.Who = u => "";
        }
        public string Heard() { for (int i = 0; ; i++) try { return File.Exists(Logs) ? File.ReadAllText(Logs) : ""; } catch (IOException) { if (i > 20) throw; Thread.Sleep(30); } }
        public void Be(string mode) { Agy.Args = "acp " + mode + " " + no; }
        public void Ask(string s) { Hub.Start(); Pump(60); Hub.view.Go(s); }
        public bool At(Step s) { var a = Hub.answer; return Until(() => a.Last != null && a.Last.Errand != null && a.Last.Errand.Step == s && !a.Last.Errand.Homeless && !a.Busy, 15000); }
        public string Why(string s) { return s + "：" + string.Join("|", Texts(Hub.answer).Where(x => x.Length > 0)); }
        public void Press(string s) { var b = Word(Hub.answer, s); if (b == null) Is("有“" + s + "”这个按钮", false, Why("")); else Click(b); }
        public void Clear() { foreach (var x in Directory.GetFiles(Work)) File.Delete(x); File.WriteAllText(Logs, ""); }
    }

    /// peek：只测先读后写那一段。单独一路，文件和假 agy 都不共用
    static void Hands(Bitmap shot, bool peek = false) {
        if (System.Diagnostics.Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        var rig = new Rig(shot, peek ? "9" : "8", peek ? "nine\\work9" : "work8");
        Hub hub = rig.Hub; var set = rig.Set; var f = rig.Net; string work = rig.Work, logs = rig.Logs, exe = rig.Exe;
        var a = hub.answer; var opened = new List<string>(); a.Orders.Open = opened.Add;
        Func<string> heard = rig.Heard; Action<string> be = rig.Be, ask = rig.Ask, press = rig.Press; Func<Step, bool> at = rig.At; Func<string, string> why = rig.Why;

        Errand e;
        if (peek) {
            // 先读后写：默认那一档，清单上写了的直接读；漏写的点一下接着做
            be("peek"); string desk = Fresh("desk"), src = Path.Combine(desk, "原文.md"), terms = Path.Combine(desk, "词汇.md"); File.WriteAllText(src, "原文"); File.WriteAllText(terms, "词汇"); foreach (var x in Directory.GetFiles(work)) File.Delete(x);
            ask("翻译 " + src + " ，存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("清单上写着要读哪个", Texts(a).Contains("会读：desk\\原文.md") && e.Rule == Rule.Listed, why("")); press("开始做 1 件"); Is("默认那一档：读和写都放行，中途不问", at(Step.Done) && e.Todo.All(j => j.Did) && e.Wishes.Count == 0 && e.Stopped.Count == 0 && heard().Contains("问 View 原文.md → yes") && File.Exists(Path.Combine(work, "表格.csv")), why("")); Is("也告诉它能读哪个", heard().Contains("可以读，只看不改：" + src));
            foreach (var x in Directory.GetFiles(work)) File.Delete(x); File.WriteAllText(logs, ""); ask("翻译 " + src + " ，照 " + terms + " 来，存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("漏写的不在清单上", e.Jobs[0].Reads.Single() == src, string.Join("|", e.Jobs[0].Reads)); press("开始做 1 件"); Is("漏写的先没让读，给个按钮", at(Step.Done) && !e.Jobs[0].Did && e.Wishes.Single().What == terms && e.Stopped.Count == 0 && Word(a, "让它做，接着做") != null, why("")); Draw2(hub, "hub-hand-wanted");
            press("让它做，接着做"); Is("点一下就接着做完，还是同一个会话", Until(() => e.Jobs[0].Did && e.Step == Step.Done && !a.Busy, 15000) && Texts(a).Contains("做好了，共 1 件") && Regex.Matches(heard(), "session/new").Count == 1 && heard().Contains("用户现在允许了") && heard().Contains("- 可以读，只看不改：" + terms), why("")); Is("读过的文件没动过", File.ReadAllText(src) == "原文" && File.ReadAllText(terms) == "词汇"); Is("只有一句问话，没有多出一问", Under(a).OfType<TextBlock>().Count(x => x.Text.StartsWith("翻译 ")) == 1);
            // 存进历史，重新打开以后再点，也能接着做；做好了的不重做
            foreach (var x in Directory.GetFiles(work)) File.Delete(x); ask("翻译 " + src + " ，照 " + terms + " 来，存成文件，一件"); at(Step.List); press("开始做 1 件"); at(Step.Done); string kept1 = Past.Load().First(r => r.Turns.Any(x => x.Errand != null && x.Errand.Wishes.Count > 0)).Id; ask("只问一句"); Until(() => !a.Busy, 5000); hub.chat.Reopen(Past.Load().First(r => r.Id == kept1)); e = a.Last.Errand; Is("从历史打开，按钮还在", Word(a, "让它做，接着做") != null, why("")); e.Jobs.Add(new Job { Title = "早就做好的", Paths = { src }, On = true, Did = true }); press("让它做，接着做"); Until(() => e.Step == Step.Run, 3000); Is("从历史接着做，做好了的不重做", Until(() => e.Step == Step.Done && !a.Busy, 15000) && e.Todo.All(j => j.Did) && File.ReadAllText(src) == "原文", why(""));
            // 工作区里随便看，外面的先拦下。列清单时也一样
            be("nosy"); rig.Clear(); File.WriteAllText(Path.Combine(work, "秘密.md"), "密码"); string beside = Path.Combine(dir, "hand", "nine", "隔壁.md"); File.WriteAllText(beside, "x"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("列清单时：工作区里能看能搜，外面不行", heard().Contains("问 列时看里面 → yes") && heard().Contains("问 列时搜里面 → yes") && heard().Contains("问 列时看外面 → no"), heard()); Is("列清单时想看外面的，不提也不算", e.Wishes.Count + e.Stopped.Count + e.Peeked.Count == 0, why("")); press("开始做 1 件");
            Is("动手时：工作区里随便看，外面的先拦下", at(Step.Done) && e.Jobs[0].Did && heard().Contains("问 做时看里面 → yes") && heard().Contains("问 做时搜里面 → yes") && heard().Contains("问 做时看外面 → no") && e.Wishes.Single().What == beside, string.Join("|", e.Wishes.Select(x => x.What)) + why("")); Is("看了工作区里的，不啰嗦", e.Peeked.Count == 0 && e.Stopped.Count == 0, string.Join("|", e.Peeked)); Is("它就待在工作区里", Regex.Matches(heard(), "\"cwd\":\"([^\"]+)\"").Cast<Match>().All(x => x.Groups[1].Value.EndsWith("nine\\\\work9"))); File.Delete(beside);
            // 上网：先拦下，点了才能上，只管这一次
            Action clear = rig.Clear;
            be("web"); clear(); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; press("开始做 1 件"); Is("想上网：先拦下，给个按钮", at(Step.Done) && !e.Jobs[0].Did && e.Wishes.Single().Kind == "web" && Texts(a).Contains("会上网：查 译法"), why("")); press("让它做，接着做"); Is("点了就能上网，接着做完，写明上了什么网", Until(() => e.Jobs[0].Did && e.Step == Step.Done && !a.Busy, 15000) && heard().Contains("- 可以上网查资料") && heard().Contains("问 查 译法 → yes") && Texts(a).Contains("它还看了：上网：查 译法。"), why("")); File.Delete(Path.Combine(work, "表格.csv")); ask("存成文件，一件"); at(Step.List); press("开始做 1 件"); Is("下一次还是先拦下", at(Step.Done) && a.Last.Errand.Wishes.Count == 1, why(""));
            // 清单上就写明要上网：勾了直接上，中途不拦
            clear(); ask("要查译法，存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("要上网：清单上先写出来，等用户勾", Texts(a).Contains("会上网：两个词的译法") && !e.Jobs[0].On, why("")); Is("清单怎么写，也教了它", heard().Contains("web：平时留空")); var web = Under(a.Jobs).OfType<CheckBox>().First(); web.IsChecked = true; web.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); press("开始做 1 件"); Is("勾了就能上网，中途不拦，写明上了什么网", at(Step.Done) && e.Jobs[0].Did && e.Wishes.Count == 0 && heard().Contains("可以上网查：两个词的译法") && heard().Contains("问 查 译法 → yes") && Texts(a).Contains("它还看了：上网：查 译法。"), why(""));
            // 另存一份：原来的不动
            be("good"); clear(); string held = Path.Combine(work, "表格.csv"); File.WriteAllText(held, "早就有"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("同名的已经有了：给个另存", !e.Jobs[0].On && Word(a, "另存一份，不动原来的") != null, why("")); press("另存一份，不动原来的"); Is("点了就换个名字，也勾上了", e.Jobs[0].On && Texts(a).Contains("会写：表格 (2).csv（新建，Excel 能打开）") && Word(a, "开始做 1 件").IsEnabled, why("")); Draw2(hub, "hub-hand-fork"); press("开始做 1 件"); Is("写进新的那个，原来的一个字没动，也不用备份", at(Step.Done) && e.Jobs[0].Did && File.ReadAllText(held) == "早就有" && File.Exists(Path.Combine(work, "表格 (2).csv")) && e.Kept == "" && heard().Contains("原来的 " + held + " 不要动"), why(""));
            // 工作区里有哪些文件，它自己列不出来
            Is("工作区里有哪些文件：列清单时、动手时都告诉它", Regex.Matches(heard(), Regex.Escape("- " + work + "：")).Count == 2 && heard().Contains("- " + work + "：表格.csv"), heard());
            // 原来就有，它看过觉得不用改：不算没做成；写的时候出错，才是没做成
            be("same"); clear(); string had = Path.Combine(work, "表格.csv"); File.WriteAllText(had, "早就有"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Start(); Is("没改动：照实说，不说没做成", at(Step.Done) && e.Jobs[0].Fine && !e.Jobs[0].Did && Texts(a).Contains("看过了，没有改动") && Texts(a).Contains("原来就有，没有改动") && Word(a, "打开") != null && File.ReadAllText(had) == "早就有", why("")); Is("什么都没动，就不提备份", e.Kept.Length > 0 && Word(a, "看备份") == null); Is("看的是工作区里的，写法怪也认得，不提", e.Peeked.Count == 0, string.Join("|", e.Peeked)); Is("模型也知道没有改动", e.Sum().StartsWith("助手看过了，没有改动。") && e.Sum().Contains(had), e.Sum()); Draw2(hub, "hub-hand-same");
            ask("存成文件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Start(); Is("一件没改动、别的写了：算做好了", at(Step.Done) && Texts(a).Contains("做好了，共 " + e.Todo.Count(j => j.Did) + " 件") && e.Todo.Count(j => j.Fine) == 1 && e.Todo.Count == 3 - (e.Jobs[2].On ? 0 : 1), why(""));
            be("trip"); clear(); File.WriteAllText(had, "早就有"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Start(); Is("写的时候出错：还是没做成", at(Step.Done) && !e.Jobs[0].Fine && Texts(a).Contains("没做完，一件都没做成"), why("")); File.Delete(had);
            var pair = new Job { Title = "两个", On = true, Old = true, Paths = { had, Path.Combine(work, "二.md") } }; File.WriteAllText(had, "一"); File.WriteAllText(pair.Paths[1], "二"); var eye = new Proof(pair.Paths); File.WriteAllText(pair.Paths[1], "改了"); eye.Check(pair, true, true); Is("一件里两个文件，只改了一个：做好了，记着哪个没动", pair.Did && pair.Same.Single() == had && pair.Result == "改好了，全文 2 个字；没有改动：表格.csv", pair.Result); var both = Sample(Step.Done); both.Jobs.Clear(); both.Jobs.Add(pair); both.Kept = "x"; Is("界面上也分得清", Texts(Board(both)).Contains("做好了，共 1 件") && Texts(Board(both)).Contains("原来就有，没有改动") && Word(Board(both).Jobs, "看备份") != null, string.Join("|", Texts(Board(both)))); eye.Check(pair, true, false); Is("被拦过的不能这么算", !pair.Did && !pair.Fine);
            // 多写一个文件：勾哪个做哪个
            string outside = Path.Combine(dir, "hand", "nine", "外面.md"); File.Delete(outside); be("extra"); clear(); File.WriteAllText(Path.Combine(work, "笔记.md"), "原来的\n"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; press("开始做 1 件"); at(Step.Done); Is("想多写两个文件：先拦下，一个个让用户勾", e.Jobs[0].Did && e.Wishes.Count == 2 && Under(a.Jobs).OfType<CheckBox>().Count() == 2 && e.Stopped.Count == 2 && e.Barred.Count == 2, why("")); Draw2(hub, "hub-hand-wishes");
            var pick = Under(a.Jobs).OfType<CheckBox>().ElementAt(1); pick.IsChecked = false; pick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); string table = File.ReadAllText(Path.Combine(work, "表格.csv")); press("让它做，接着做"); Is("勾了的做了，没勾的没做，做好的没重做", Until(() => e.Step == Step.Done && !a.Busy && e.Extra.Count == 1, 15000) && File.Exists(Path.Combine(work, "清单外.md")) && !File.Exists(outside) && heard().Contains("只把刚允许的做完") && File.ReadAllText(Path.Combine(work, "表格.csv")) == table && Texts(a).Contains("清单外，你允许的") && File.Exists(Path.Combine(work, "笔记.md")), why(""));
            // 名字没定的一件：只能新建
            be("good"); clear(); File.WriteAllText(Path.Combine(work, "旧的.md"), "原来的"); ask("把每篇都翻译，存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("名字没定的：列出来，不替用户勾", e.Jobs[0].Cannot == "" && !e.Jobs[0].On && !Word(a, "开始做 0 件").IsEnabled, why("")); pick = Under(a.Jobs).OfType<CheckBox>().First(); pick.IsChecked = true; pick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); press("开始做 1 件");
            Is("一个个新建出来，中途不问，自己的还能改", at(Step.Done) && e.Jobs[0].Did && e.Jobs[0].Made.Count == 5 && File.ReadAllText(Path.Combine(work, "1.md")) == "第二稿" && Texts(a).Contains("5 个新文件"), why("")); Is("原来的没动，想改它得用户点头", File.ReadAllText(Path.Combine(work, "旧的.md")) == "原来的" && e.Wishes.Single().Old && Texts(a).Contains("会改：旧的.md（改前先备份）")); Is("新建的不算改动，没有备份", e.Kept == "" && e.Extra.Count == 0, e.Kept);
            be("die"); clear(); ask("把每篇都翻译，存成文件，一件"); at(Step.List); e = a.Last.Errand; pick = Under(a.Jobs).OfType<CheckBox>().First(); pick.IsChecked = true; pick.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); press("开始做 1 件"); Is("写到一半断了：不说做好，写了的看得见", at(Step.Done) && !e.Jobs[0].Did && e.Jobs[0].Made.Count == 2 && Texts(a).Contains("没做完，只做了一部分") && Texts(a).Contains("2.md"), why(""));
            Sheet.Leaving = true; hub.Shut(); return;
        }
        // 从头到尾走一遍
        File.WriteAllText(Path.Combine(work, "笔记.md"), "原来的\n");
        ask("只问一句"); Until(() => !a.Busy, 5000); Is("问就是问：不叫助手", a.Last.Answer == "答好了" && a.Last.Errand == null && heard() == "");
        ask("做成表格文件"); Is("做：列出清单", at(Step.List), why("")); e = a.Last.Errand; var link = Under(a.Jobs).OfType<CheckBox>().ToList();
        Is("列清单时什么都没动", Directory.GetFiles(work).Length == 1 && e.Jobs.Count == 4 && e.Todo.Count == 2); Is("进门先换成先问再动手", heard().Contains("\"configId\":\"mode\",\"value\":\"default\"") && heard().Contains("权限 default"), heard()); Is("没有把读写文件的本事借给它", heard().Contains("\"readTextFile\":false") && heard().Contains("\"terminal\":false")); Is("路上没有多写东西", !heard().Contains("BOM"));
        link[2].IsChecked = true; link[2].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); press("开始做 3 件"); Is("做好了", at(Step.Done) && e.Todo.All(j => j.Did) && Texts(a).Contains("做好了，共 3 件"), why(""));
        Is("文件真的在，内容对", File.ReadAllText(Path.Combine(work, "表格.csv")).StartsWith("名称,数值") && File.ReadAllText(Path.Combine(work, "笔记.md")) == "原来的\n新写的一段"); Is("改动前备份了", e.Kept.Length > 0 && File.ReadAllText(Path.Combine(e.Kept, "笔记.md")) == "原来的\n"); Is("只点“这一次”，没点“以后都行”", heard().Contains("→ yes") && !heard().Contains("→ always")); Is("助手说的话留着，动手前的不要", e.Said == "都写好了，有一处没把握。", e.Said); Is("没勾的说明没做", Texts(a).Any(x => x.StartsWith("你没勾，没有做：装个软件")));
        Is("一次对话只开一个会话", Regex.Matches(heard(), "session/new").Count == 1); Is("存进历史", Until(() => Past.Load().Any(r => r.Turns.Any(x => x.Errand != null)), 3000)); Draw2(hub, "hub-hand-done");
        a.Input.Text = "做了什么"; a.Go(); Until(() => !a.Busy, 5000); Is("接着问：模型知道助手做了什么", f.Bodies.Last().Contains("助手做好了 3 件") && a.Last.Answer == "答好了");
        a.Input.Text = "再做一件文件"; a.Go(); Is("接着做：还是同一个会话，只说新的", at(Step.List) && Regex.Matches(heard(), "session/new").Count == 1 && !heard().Substring(heard().LastIndexOf("只列清单")).Contains("用户：做成表格文件"), why("")); Is("新的清单上也写着用的哪个模型", a.Jobs.Helper.Says == "agy，Neon medium", a.Jobs.Helper.Says);
        e = a.Last.Errand; Is("同名的已经有了：标红，不替用户勾", e.Jobs.Count == 1 && e.Jobs[0].Old && !e.Jobs[0].On); a.Input.Text = "算了，说说别的"; a.Go(); Until(() => !a.Busy, 5000); Is("没理清单，直接说别的：清单作废", e.Step == Step.Off && a.Last.Answer == "答好了" && Texts(a).Contains("好，什么都没做。想换个说法，直接在下面写。"));

        // 算了、直接回答、点按钮交给它
        ask("存成文件，一件"); at(Step.List); press("不用做，直接回答"); Is("不用做：改成直接回答", Until(() => !a.Busy && a.Last.Answer == "答好了", 5000) && a.Last.Errand == null, why("")); Is("这次不再让模型分", !f.Bodies.Last().Contains("要存成文件"));
        Click(a.HandButton); Pump(150); Draw2(hub, "hub-hand-ask"); Is("真窗口里看得见要问的话", a.Asking.ActualHeight > 100 && a.Asking.IsVisible && a.Asking.TranslatePoint(new System.Windows.Point(0, a.Asking.ActualHeight), a).Y <= a.ActualHeight, a.Asking.ActualHeight); Click(Word(a, Clarify.Note)); Is("点“交给助手…”：换个文件夹前先列清单", at(Step.List) && a.Last.Question == "交给助手：" + Clarify.Note && Word(a, "不用做，直接回答") == null, why("")); Is("把刚才聊的告诉它", heard().Substring(heard().LastIndexOf("只列清单")).Contains("回答：答好了"));
        a.Orders.Rule(Rule.Folder); string there = Fresh("there"); a.Orders.Move(there); Is("换工作区：清单跟着变，默认的不动", a.Last.Errand.Jobs[0].Paths[0].StartsWith(there) && set.Aide.Space == work); a.Orders.Model("carbon"); Until(() => a.Last.Errand.Can.Model == "carbon", 5000); a.Orders.Level("high"); Is("换模型和思考程度，记住", Until(() => a.Last.Errand.Can.Model == "carbon" && a.Last.Errand.Can.Level == "high", 5000) && Settings.Load().Aide.Model == "carbon" && Settings.Load().Aide.Levels["carbon"] == "high", a.Last.Errand.Can.Model + a.Last.Errand.Can.Level);
        int talks = Regex.Matches(heard(), "session/new").Count; press("开始做 3 件"); Is("在新文件夹做好了，用换过的模型", at(Step.Done) && File.Exists(Path.Combine(there, "表格.csv")) && heard().Contains("模型 carbon high"), why("")); Is("换了工作区：它跟着搬过去，把聊过的带上", Regex.Matches(heard(), "session/new").Count == talks + 1 && heard().Substring(heard().LastIndexOf("session/new")).Contains("there\"") && heard().Substring(heard().LastIndexOf("session/new")).Contains("用户：存成文件，一件"), heard().Substring(heard().LastIndexOf("session/new")));
        ask("存成文件，一件"); at(Step.List); Is("新的对话：权限和工作区都回到默认", a.Last.Errand.Rule == Rule.Listed && a.Last.Errand.Folder == work); press("算了"); Is("算了：什么都没做", a.Last.Errand.Step == Step.Off && !a.Busy); a.Orders.Model("plain"); Pump(300); set.Aide.Model = "";

        // 它想多做
        be("extra"); foreach (var x in Directory.GetFiles(work)) File.Delete(x); File.WriteAllText(Path.Combine(work, "笔记.md"), "原来的\n"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; Is("列清单时偷偷写：没让", !File.Exists(Path.Combine(work, "sneak.md"))); press("开始做 1 件"); at(Step.Done);
        Is("只做勾上的：多的都没让，都说了", File.Exists(Path.Combine(work, "表格.csv")) && !File.Exists(Path.Combine(work, "清单外.md")) && File.Exists(Path.Combine(work, "笔记.md")) && !File.Exists(Path.Combine(dir, "hand", "外面.md")) && e.Stopped.Count == 2 && e.Wishes.Count == 2, string.Join("|", e.Stopped)); Draw2(hub, "hub-hand-extra");
        ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Rule(Rule.Folder); hub.answerWin.Hide(); a.Orders.Start(); Is("外面的弹出来问，里面的不问", Until(() => e.Asking != null, 9000) && Until(() => Word(a, "同意这一次") != null, 1000) && hub.answerWin.IsVisible && e.Asking.Say.Contains("外面.md") && File.Exists(Path.Combine(work, "清单外.md")), why("")); Pump(300); Is("没点头就一直等着", !File.Exists(Path.Combine(dir, "hand", "外面.md")) && a.Busy); press("同意这一次"); at(Step.Done); Is("同意的做了，命令和删除没问也没做", File.Exists(Path.Combine(dir, "hand", "外面.md")) && File.Exists(Path.Combine(work, "笔记.md")) && e.Stopped.Count == 2 && e.Extra.Count == 2, string.Join("|", e.Stopped)); File.Delete(Path.Combine(dir, "hand", "外面.md"));
        File.Delete(Path.Combine(work, "清单外.md")); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Rule(Rule.Folder); a.Orders.Start(); Is("放手做：文件夹里的不问，外面的才问", Until(() => e.Asking != null, 9000) && e.Asking.Say.Contains("外面.md") && File.Exists(Path.Combine(work, "清单外.md")), why("")); a.Stop1(); Is("等点头时也能停下", at(Step.Done) && e.Halted && !File.Exists(Path.Combine(dir, "hand", "外面.md")), why(""));
        be("loose"); ask("存成文件，一件"); at(Step.List); e = a.Last.Errand; e.Jobs[0].On = true; a.Orders.Start(); at(Step.Done); Is("没来问就做的，照实说", e.Loose.Count == 1 && Texts(a).Any(x => x.StartsWith("它没来问就做了") && x.Contains("没问.md")), why("")); Is("没来问就看了外面的，也照实说；工作区里的不提", string.Join("|", e.Peeked) == "上网：查 天气（没来问）|读：" + Path.Combine(dir, "hand", "隔壁.md") + "（没来问）", string.Join("|", e.Peeked));

        // 停下、断掉、没登录
        File.Delete(Path.Combine(work, "表格.csv")); be("slow"); ask("存成文件"); at(Step.List); e = a.Last.Errand; press("开始做 2 件"); Until(() => File.Exists(Path.Combine(work, "表格.csv")), 9000); Is("写完一个、下一个还没动笔：左下角不再说正在写它", Until(() => Texts(a).Contains("正在看内容，还没开始写") && Texts(a).Any(x => x.StartsWith("正在做…")) && !Texts(a).Any(x => x.StartsWith("正在写")), 3000), why("")); Is("小人在写", Until(() => hub.pet.Life.Clip == "write", 3000), hub.pet.Life.Clip); a.Stop1(); Is("停下：做完的算，没做的说明", at(Step.Done) && Texts(a).Contains("停下了，做好 1 件") && Texts(a).Contains("还没做：写小结"), why(""));
        be("die"); foreach (var x in Directory.GetFiles(work)) File.Delete(x); ask("存成文件"); at(Step.List); press("开始做 3 件"); Is("它自己死掉：说清楚，做成的照算", at(Step.Done) && Texts(a).Contains("没做完，做好 1 件") && Texts(a).Any(x => x.Contains("自己退出了")), why(""));
        be("stray"); foreach (var x in Directory.GetFiles(work)) File.Delete(x); ask("存成文件"); at(Step.List); press("开始做 3 件"); Is("中途权限变了：马上停", at(Step.Done) && Texts(a).Any(x => x.Contains("权限中途变了")) && !File.Exists(Path.Combine(work, "笔记.md")), why(""));
        be("login"); ask("存成文件"); Is("没登录：说清楚怎么办", Until(() => !a.Busy && Texts(a).Any(x => x.Contains("还没有登录")), 9000), why("")); Draw2(hub, "hub-hand-login"); be("junk"); press("再试一次"); Is("登录好了再试：第一次乱回答，会再要一次", at(Step.List) && a.Last.Errand.Jobs.Count == 4, why("")); press("算了");
        be("auto"); ask("存成文件"); Is("确认不了先问再动手：不让它开始", Until(() => !a.Busy && Texts(a).Any(x => x.Contains("没法确认")), 9000) && !heard().Substring(heard().LastIndexOf("initialize")).Contains("听到"), why("")); press("不用做，直接回答"); Is("还能改成直接回答", Until(() => !a.Busy && a.Last.Answer == "答好了", 5000), why(""));
        Agy.Find = () => null; ask("存成文件"); Is("没装助手：和以前一样回答，没有按钮", Until(() => !a.Busy && a.Last.Answer == "答好了", 5000) && a.HandButton.Visibility != Visibility.Visible, why("")); Agy.Find = () => exe;

        // 在后台做，从历史里接着来
        be("slow"); foreach (var x in Directory.GetFiles(work)) File.Delete(x); ask("存成文件，一件"); at(Step.List); var first = a.Last; ask("只问一句"); Until(() => !a.Busy, 5000); var card = hub.chat.With(Past.Load()).First(); Is("清单没理就问了新的：在历史里等着", card.State == "清单等你看" && card.Busy); hub.chat.Reopen(card); Is("点开还是那张清单", a.Last == first && Word(a, "开始做 1 件") != null, why("")); press("开始做 1 件"); Until(() => File.Exists(Path.Combine(work, "表格.csv")), 9000); ask("只问一句"); Until(() => !a.Busy, 5000); card = hub.chat.With(Past.Load()).First(); Is("在后台接着做", card.State == "助手正在做…" && first.Errand.Step == Step.Run); Is("做完存进历史", Until(() => first.Errand.Step == Step.Done && Past.Load().Any(r => r.Id == card.Id && r.Turns[0].Errand != null && r.Turns[0].Errand.Jobs[0].Did), 15000));
        be("good"); var old = Past.Load().First(r => r.Id == card.Id); hub.chat.Reopen(old); Is("从历史打开：结果还在，能打开文件", a.Last.Errand.Step == Step.Done && Word(a, "打开") != null, why("")); File.WriteAllText(logs, ""); a.Input.Text = "再存一件文件"; a.Go(); Is("接着做：接上以前的会话，不开新的", at(Step.List) && heard().Contains("session/resume") && !heard().Contains("session/new") && heard().Contains("权限 default"), heard());
        press("算了"); old.Link.Id = "没了"; hub.chat.Reopen(Past.Load().First(r => r.Id != old.Id)); File.WriteAllText(logs, ""); hub.chat.Reopen(old); a.Input.Text = "再存一件文件"; a.Go(); Is("以前的会话没了：开新的，把聊过的带上", at(Step.List) && heard().Contains("session/new") && heard().Contains("用户：存成文件，一件"), heard()); press("算了");
        ask("存成文件，一件"); at(Step.List); be("deaf"); foreach (var x in Directory.GetFiles(work)) File.Delete(x); press("算了"); ask("存成文件"); at(Step.List); File.WriteAllText(logs, ""); press("开始做 3 件"); Until(() => File.Exists(Path.Combine(work, "表格.csv")), 9000); e = a.Last.Errand; Sheet.Leaving = true; var w = System.Diagnostics.Stopwatch.StartNew(); hub.Shut(); Is("正做着就退出：马上停，做到哪记到哪", w.ElapsedMilliseconds < 3500 && e.Step == Step.Done && e.Halted && Past.Load().Any(r => r.Turns.Any(x => x.Errand != null && x.Errand.Halted && x.Errand.Jobs[0].Did)), w.ElapsedMilliseconds + " " + e.Step);
        Pump(500); Is("没有留下没人管的 agy", Acps().Count == 0, Acps().Count);
    }
    /// 还开着的假 agy
    static List<int> Acps() {
        var o = new List<int>();
        using (var s = new System.Diagnostics.Process { StartInfo = new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='test.exe'\\\" | Where-Object CommandLine -match ' acp \\w+ 8' | ForEach-Object ProcessId\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true } }) { s.Start(); foreach (string x in s.StandardOutput.ReadToEnd().Split('\n')) { int id; if (int.TryParse(x.Trim(), out id)) o.Add(id); } }
        return o;
    }
}
