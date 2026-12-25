// 和 Codex 说话。走它给别的程序用的那个口子（app-server）：一行一个 JSON，说法是它自己的，这里翻译成 ACP，后面就和别的助手一样了。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

class Codex : Line {
    static readonly Regex own = new Regex("^(update_plan|tool_search|list_agent_models|list_mcp_resources|list_mcp_resource_templates)$"), // 只是它自己记事、翻工具清单
        acts = new Regex("^(commandExecution|fileChange|mcpToolCall|dynamicToolCall|collabAgentToolCall|imageView|imageGeneration)$"),
        cmd = new Regex(@"(?i)^\W*([^""']*[\\/])?cmd(\.exe)?\W");
    /// 按过门铃的一步：问的是什么，答应了没有
    class Ring { public string Tool = "", Command = "", Patch; public Want What; public bool Ok, Twice; } // Patch：当命令写的补丁；Twice：它的第二声响过了
    readonly string folder;
    readonly Doorbell bell;
    readonly Dictionary<string, Ring> rung = new Dictionary<string, Ring>();
    readonly Dictionary<string, List<object>> files = new Dictionary<string, List<object>>(); // 每一步真的要动哪些文件，它自己报的
    Dictionary<string, object> known = new Dictionary<string, object>();                      // 认得门铃的记号
    List<object> models = new List<object>();
    string model = "", level = "", shop = "", thread = "", turn = "", saying = ""; // shop：用的哪家；saying：正在说的那一段，在等它做完
    bool up, web, talked, ring;                                                    // up：打开了；web：让不让上网；talked：说过话了；ring：这一段话，门铃响过了
    int last, times, since;                                                        // times、since：连不上模型，试了几次、从什么时候开始

    public Codex(Agent a, string folder) : base(a) { this.folder = folder; bell = new Doorbell(Asked); }
    object Entry { get { return models.FirstOrDefault(m => Str(m, "model") == model || Str(m, "id") == model); } }
    /// 认不出来的模型，当它看不了图，先读成文字
    public override bool Eyes { get { return ((Get(Entry, "inputModalities") as ArrayList) ?? new ArrayList()).Contains("image"); } }

    public override async Task<object> Ask(string method, object with, int quiet, CancellationToken stop) {
        switch (method) {
            case "initialize": return Map("agentCapabilities", Map("promptCapabilities", Map("image", true), "sessionCapabilities", Map("resume", Map())));
            case "session/new": case "session/resume": return await Open(Str(with, "sessionId"), quiet, stop).ConfigureAwait(false);
            case "session/set_config_option": return await Change(Str(with, "configId"), Str(with, "value"), quiet, stop).ConfigureAwait(false);
            case "session/prompt": return await Say((IEnumerable<object>)Get(with, "prompt"), quiet, stop).ConfigureAwait(false);
        }
        throw new Refused(-32601, "Not supported");
    }
    public override void Tell(string method, object with) { if (method == "session/cancel" && turn.Length > 0) Drop(Order("turn/interrupt", Map("threadId", thread, "turnId", turn), Next())); }
    public override void Close(bool wait) { base.Close(wait); bell.Dispose(); }
    string Next() { return "asking-" + Interlocked.Increment(ref last); }
    static Dictionary<string, object> Order(string method, object with, string id) { return Map("id", id, "method", method, "params", with); }
    Task<object> Call(string method, object with, int quiet, CancellationToken stop) { string id = Next(); return Wait(id, Order(method, with, id), quiet, stop); }

    // ---- 打开 ----
    async Task<object> Open(string old, int quiet, CancellationToken stop) {
        try {
            if (!up) {
                var how = who.Start(folder);
                bell.Hang(how);
                Run(how);
                await Call("initialize", Map("clientInfo", Map("name", "asking", "title", "Asking", "version", Boot.Version), "capabilities", Map("experimentalApi", true)), quiet, stop).ConfigureAwait(false);
                Send(Map("method", "initialized"));
                object by = await Call("account/read", Map(), quiet, stop).ConfigureAwait(false);
                if (Get(by, "account") == null && Yes(by, "requiresOpenaiAuth")) throw new Unreached(who);
                await Meet(quiet, stop).ConfigureAwait(false);
                models = Each(await Call("model/list", Map("limit", 100), quiet, stop).ConfigureAwait(false), "data").ToList();
                up = true;
            }
        }
        catch (Refused) { throw Old(); } // 有哪一句它听不懂
        catch (UserError) { if (Alive) throw; throw Old(); }
        await Enter(old, quiet, stop).ConfigureAwait(false);
        talked = old.Length > 0;
        return Map("sessionId", thread, "configOptions", Options());
    }
    UserError Old() { return new UserError(who.Name + " 打不开，可能版本太旧了。先更新它，确认它自己能用，再回来点“再试一次”。"); }
    /// 只在这次打开时带上的，不改它自己的设置
    Dictionary<string, object> Terms() {
        Func<int, object> hang = wait => new ArrayList { Map("hooks", new ArrayList { Map("type", "command", "command", bell.Command, "timeout", wait, "onFailure", "block") }) }; // 门铃坏了也不放行
        return Map("features.hooks", true, "hooks.UserPromptSubmit", hang(60), "hooks.PreToolUse", hang(86400),
            "allow_login_shell", false,                                                                // 不带用户给命令行写的开场白：慢，还会把“看文件”这几个命令换成别的
            "features.unified_exec_tty", false,                                                        // 带终端的命令，点过头以后还能接着往里敲字，不会再来问
            "features.multi_agent", false, "features.multi_agent_v2", false, "features.image_generation", false, // 再叫别的助手、画图：在 Asking 里用不上
            "web_search", web ? "live" : "disabled");                                                  // 搜索在它自己的服务器上做，不按门铃，所以用户允许了才开
    }
    /// 临时带上的门铃，它要先认得才会响。开一段不留底的对话，问出认它的记号，真的对话里带上
    async Task Meet(int quiet, CancellationToken stop) {
        object first = await Call("thread/start", Map("cwd", folder, "ephemeral", true, "config", Terms()), quiet, stop).ConfigureAwait(false);
        string id = Str(Get(first, "thread"), "id");
        known = (await Hooks(id, quiet, stop).ConfigureAwait(false)).ToDictionary(h => Str(h, "key"), h => (object)Map("trusted_hash", Str(h, "currentHash")));
        await Call("thread/unsubscribe", Map("threadId", id), quiet, stop).ConfigureAwait(false);
    }
    /// 这段对话里，哪几个门铃是我们的
    async Task<List<object>> Hooks(string id, int quiet, CancellationToken stop) {
        object got = await Call("hooks/list", Map("threadId", id), quiet, stop).ConfigureAwait(false);
        return Each(got, "data").SelectMany(x => Each(x, "hooks")).Where(h => Str(h, "source") == "sessionFlags" && Str(h, "command") == bell.Command && Yes(h, "enabled")).ToList();
    }
    /// 开一段对话，或者接上以前的。old 空的就是新开
    async Task Enter(string old, int quiet, CancellationToken stop) {
        Guid g;
        if (old.Length > 0 && !Guid.TryParse(old, out g)) throw new Refused(0, "No such session"); // 从历史文件里读来的，先看清楚
        var terms = Terms();
        terms["hooks.state"] = known;
        // 每一步都要点头，点了头的就真的能做：不用它自己的箱子，那个在 Windows 上要另外装，拦下了也说不清是为什么
        var with = Map("cwd", folder, "approvalPolicy", "untrusted", "approvalsReviewer", "user", "sandbox", "danger-full-access", "config", terms);
        if (old.Length > 0) { with["threadId"] = old; with["excludeTurns"] = true; }
        if (model.Length > 0) with["model"] = model;
        object now = await Call(old.Length > 0 ? "thread/resume" : "thread/start", with, quiet, stop).ConfigureAwait(false);
        thread = Str(Get(now, "thread"), "id");
        shop = Str(now, "modelProvider");
        if (model.Length == 0) { model = Str(now, "model"); level = Str(now, "reasoningEffort"); }
        if (level.Length == 0) level = Str(Entry, "defaultReasoningEffort");
        var ours = await Hooks(thread, quiet, stop).ConfigureAwait(false);
        var ready = ours.Where(h => Str(h, "trustStatus") == "trusted").Select(h => Str(h, "eventName")).ToList();
        if (Str(now, "approvalPolicy") == "untrusted" && Str(now, "approvalsReviewer") == "user" && ready.Contains("preToolUse") && ready.Contains("userPromptSubmit")) return;
        Halt();
        throw Mate.Unsure(who);
    }

    // ---- 能换的 ----
    static List<string> Depths(object m) { return Each(m, "supportedReasoningEfforts").Select(x => Str(x, "reasoningEffort")).Where(s => s.Length > 0).ToList(); }
    static object One(string value, string name) { return Map("value", value, "name", name); }
    ArrayList Options() {
        // 用户接的不是 OpenAI 的，它列的那些都用不了，只有现在这个
        var list = new ArrayList(models.Where(m => shop == "openai" && !Yes(m, "hidden") || m == Entry).Select(m => One(Str(m, "model"), Str(m, "displayName"))).ToArray());
        if (Entry == null) list.Insert(0, One(model, model));
        var o = new ArrayList { Map("id", "model", "category", "model", "currentValue", model, "options", list),
            Map("id", "web", "category", "web", "currentValue", web ? "on" : "off", "options", new ArrayList { One("on", "on"), One("off", "off") }) };
        var deep = Depths(Entry);
        if (deep.Count > 0) o.Add(Map("id", "effort", "category", "thought_level", "currentValue", level, "options", new ArrayList(deep.Select(s => One(s, s)).ToArray())));
        return o;
    }
    /// 模型和思考程度，下一段话带上就行；上网要把对话停一下再接上
    async Task<object> Change(string kind, string value, int quiet, CancellationToken stop) {
        if (kind == "model") {
            model = value;
            if (!Depths(Entry).Contains(level)) level = Str(Entry, "defaultReasoningEffort");
        }
        if (kind == "effort") level = value;
        if (kind == "web" && web != (value == "on")) {
            web = !web;
            await Call("thread/unsubscribe", Map("threadId", thread), quiet, stop).ConfigureAwait(false);
            await Enter(talked ? thread : "", quiet, stop).ConfigureAwait(false);
        }
        return Map("sessionId", thread, "configOptions", Options());
    }

    // ---- 说话 ----
    async Task<object> Say(IEnumerable<object> parts, int quiet, CancellationToken stop) {
        var all = new ArrayList(parts.Select(x => Str(x, "type") == "image" ? Map("type", "image", "url", "data:" + Str(x, "mimeType") + ";base64," + Str(x, "data")) : Map("type", "text", "text", Str(x, "text"))).ToArray());
        ring = false;
        turn = "";
        times = 0;
        saying = Next();
        var with = Map("threadId", thread, "input", all, "model", model);
        if (level.Length > 0) with["effort"] = level;
        talked = true;
        return await Wait(saying, Order("turn/start", with, saying), quiet, stop).ConfigureAwait(false);
    }
    protected override void Take(Dictionary<string, object> m) {
        if (!Alive) return; // 已经叫它走了，剩下的不听
        string method = Str(m, "method"), its = Str(m, "id");
        object id = Get(m, "id"), with = Get(m, "params"), bad = Get(m, "error");
        if (method.Length == 0) {
            if (its == saying && bad == null) turn = Str(Get(Get(m, "result"), "turn"), "id"); // 只是说开始了，等它做完
            else Got(its, Get(m, "result"), bad == null ? null : new Refused(0, Str(bad, "message")));
        }
        else if (id != null) Answer(id, method, with);
        else if (Str(with, "threadId") == thread) Hear(method, with);
    }
    void Hear(string method, object with) {
        object x = Get(with, "item");
        string kind = Str(x, "type"), its = Str(x, "id");
        bool acting = acts.IsMatch(kind);
        switch (method) {
            case "item/started":
                if (!acting && kind != "agentMessage" && kind != "reasoning") return;
                if (!ring) { Astray(); return; } // 模型开口了，这一段的门铃该响过了
                times = 0;
                if (kind == "fileChange") lock (rung) files[its] = Each(x, "changes").ToList();
                break;
            case "item/completed":
                if (kind == "agentMessage") Update(Map("sessionUpdate", "agent_message_chunk", "content", Map("type", "text", "text", Str(x, "text") + "\n")));
                if (kind == "webSearch") {
                    object what = Get(x, "action");
                    var raw = Str(what, "url").Length > 0 ? Map("url", Str(what, "url")) : Map("query", Str(x, "query"));
                    Update(Map("sessionUpdate", "tool_call", "toolCallId", its, "title", "web_search", "status", "completed", "rawInput", raw));
                }
                if (acting) Did(its, Str(x, "status"));
                break;
            case "item/commandExecution/terminalInteraction": if (Str(with, "stdin").Length > 0) Astray(); break; // 往命令里敲字，没有问过
            case "error": Again(Get(with, "error"), Yes(with, "willRetry")); break;
            case "turn/completed": Over(Get(with, "turn")); break;
        }
    }
    void Did(string id, string status) {
        Ring r;
        lock (rung) rung.TryGetValue(id, out r);
        if (status == "declined") status = "failed";
        if (status.Length == 0) status = "completed";
        if (r == null) { if (status == "completed") Astray(); return; } // 没按门铃就做了
        Update(Map("sessionUpdate", "tool_call_update", "toolCallId", id, "status", status));
    }

    // ---- 出错 ----
    static object Why(object bad) { return Get(bad, "codexErrorInfo"); }
    /// 对方回的是几号错。没连上的是 0
    static long Code(object bad) { var d = Why(bad) as Dictionary<string, object>; return d == null ? 0 : d.Values.Select(v => Num(v, "httpStatusCode")).FirstOrDefault(); }
    static bool Locked(object bad) { return Why(bad) as string == "unauthorized" || Code(bad) == 401 || Code(bad) == 403; }
    static bool Lost(object bad) { var d = Why(bad) as Dictionary<string, object>; return d != null && Code(bad) == 0 && d.Keys.Any(k => Regex.IsMatch(k, "^(http|responseStream)")); }
    /// 连不上模型，它会一直试下去。Key 不对的，试多少次都一样；一直连不上的，也不用等
    void Again(object bad, bool more) {
        if (!more) return; // 不试了的，马上会说这一段完了
        if (times++ == 0) since = Environment.TickCount;
        if (!Locked(bad) && times < 6 && unchecked(Environment.TickCount - since) < 15000) return;
        Halt();
        Got(saying, null, Locked(bad) || Lost(bad) ? new Refused(-32000, "") : new Refused(0, Str(bad, "message")));
    }
    void Over(object t) {
        string how = Str(t, "status"), why = Why(Get(t, "error")) as string ?? "", says = Str(Get(t, "error"), "message");
        turn = "";
        if (how != "failed") Got(saying, Map("stopReason", how == "completed" ? "end_turn" : "cancelled"));
        else if (why == "contextWindowExceeded") Got(saying, Map("stopReason", "max_tokens"));
        else if (why == "usageLimitExceeded") Got(saying, null, new UserError(who.Name + " 的额度用完了" + Wire.Clean(says, "")));
        else Got(saying, null, Locked(Get(t, "error")) || Lost(Get(t, "error")) ? new Refused(-32000, "") : new Refused(0, says));
    }

    // ---- 门铃 ----
    const string yes = "yes", no = "no";
    public static string No(string why) {
        string s = new JavaScriptSerializer().Serialize(Map("hookSpecificOutput", Map("hookEventName", "PreToolUse", "permissionDecision", "deny", "permissionDecisionReason", why)));
        return Regex.Replace(s, @"[^\x20-\x7e]", x => "\\u" + ((int)x.Value[0]).ToString("x4")); // 中间隔着命令行，中文会变乱码
    }
    /// 门铃响了：说的是什么。返回空的就是让它做
    async Task<string> Asked(object m) {
        string its = Str(m, "tool_use_id"), tool = Str(m, "tool_name"), at = Str(m, "cwd");
        if (!Alive) return No("Asking 已经关掉它了");
        if (Str(m, "hook_event_name") == "UserPromptSubmit") { ring = true; return ""; }
        object raw = Get(m, "tool_input");
        string line = tool == "Bash" ? Str(raw, "command") : "", patch = Typed(line);
        var call = patch != null ? Plainer("apply_patch", Map("command", patch), at) : Plainer(tool, raw, at);
        call["toolCallId"] = its;
        var r = new Ring { Tool = tool, Command = line, Patch = patch, What = Want.Of(call, folder) };
        lock (rung) {
            rung[its] = r;
            // 当命令写的补丁，Codex 认出来以后会再按一次。刚点过头的就是它，不问第二遍
            var first = tool != "apply_patch" ? null : rung.Values.FirstOrDefault(x => x.Ok && !x.Twice && x.Patch == Even(Str(raw, "command")) && x.What.Paths.SequenceEqual(r.What.Paths));
            if (first != null) { first.Twice = r.Ok = true; return ""; }
        }
        if (own.IsMatch(tool)) { r.Ok = true; return ""; }
        if (patch == null && line.Contains("*** Begin Patch")) return No("改文件的命令不能这样写，这样做不成。" + who.Hint); // 别的写法在 Windows 上都跑不通，不拿去问用户
        var step = new Dictionary<string, object>(call);
        step["sessionUpdate"] = "tool_call";
        step["status"] = "in_progress";
        Update(step);
        string pick = await Nod(Map("toolCall", call, "options", new ArrayList { Map("optionId", yes, "kind", "allow_once"), Map("optionId", no, "kind", "reject_once") })).ConfigureAwait(false);
        r.Ok = pick == yes;
        if (r.Ok) return "";
        Update(Map("sessionUpdate", "tool_call_update", "toolCallId", its, "status", "failed"));
        return No(tool != "Bash" || patch != null ? "用户没有同意这一步。不要换个办法再做，做下一件。" : "没有同意这条命令。要是只想看文件、找文件，就按说好的写法单独看；别的不要换个办法再做，做下一件。");
    }
    static string Even(string s) { return s.Replace("\r\n", "\n").Trim(); }
    static readonly Regex typed = new Regex(@"^\s*apply_patch[ \t]*<<[ \t]*(['""]?)(\w+)\1[ \t]*\n([\s\S]*?)\n\2\s*$");
    /// 有些模型在 Codex 里没有改文件的工具，只能当命令写。Codex 只认这一种写法，会照改文件来做，不真的去跑。不是这种就是 null
    static string Typed(string line) {
        var m = typed.Match(line.Replace("\r\n", "\n"));
        return m.Success ? Even(m.Groups[3].Value) : null;
    }
    /// 换成别家也有的说法
    Dictionary<string, object> Plainer(string tool, object raw, string at) {
        Func<string, string> full = p => { try { return Path.Combine(at.Length > 0 ? at : folder, p); } catch (ArgumentException) { return p; } };
        if (tool == "Bash") {
            string line = Str(raw, "command");
            var look = Glance.Of(line, at.Length > 0 ? at : folder);
            if (look != null) return look;
            return Map("title", "bash", "rawInput", Map("command", at.Length > 0 && !Gate.Same(at, folder) ? "cd '" + at + "'; " + line : line)); // 不在工作区里跑的，说清楚在哪
        }
        if (tool == "apply_patch") return Map("title", tool, "rawInput", Map("input", Want.Patch.Replace(Str(raw, "command"), x => "*** " + (x.Groups[2].Success ? "Move to" : x.Groups[1].Value + " File") + ": " + full(x.Groups[3].Value))));
        if (tool == "view_image") return Map("kind", "read", "title", "", "rawInput", Map("look", true), "locations", new ArrayList { Map("path", full(Str(raw, "path"))) });
        return Map("title", tool, "rawInput", raw);
    }
    static string Letters(string s) { return new string(s.Where(char.IsLetterOrDigit).ToArray()); }
    /// 它动手前自己也会再问一遍。门铃那里点过头的才行，而且要对得上：真的要跑、要动的，就是刚才问的那些
    void Answer(object id, string method, object with) {
        string its = Str(with, "itemId");
        object say = null;
        Ring r;
        List<object> real;
        lock (rung) { rung.TryGetValue(its, out r); files.TryGetValue(its, out real); }
        switch (method) {
            case "item/commandExecution/requestApproval": case "item/fileChange/requestApproval":
                if (r == null) { Astray(); return; } // 门铃没响就来问，说明门铃坏了
                bool ok = r.Ok && (method.Contains("fileChange") ? Same(r.What, real) : Same(r, with));
                say = Map("decision", ok ? "accept" : "decline");
                break;
            case "mcpServer/elicitation/request":
                object about = Get(with, "_meta");
                string name = Letters("mcp" + Str(with, "serverName") + Str(about, "tool_name"));
                lock (rung) ok = Str(about, "codex_approval_kind") == "mcp_tool_call" && rung.Values.Any(x => x.Ok && Letters(x.Tool) == name);
                say = Map("action", ok ? "accept" : "decline", "content", ok ? Map() : null);
                break;
            case "item/permissions/requestApproval": say = Map("permissions", Map(), "scope", "turn"); break; // 不给它一次要一大片
            case "item/tool/requestUserInput": say = Map("answers", Map()); break;
        }
        Drop(say != null ? Map("id", id, "result", say) : Map("id", id, "error", Map("code", -32601, "message", "Not supported")));
    }
    static bool Same(Ring r, object with) {
        string kind = Str(with, "kind"), real = Str(with, "command");
        if (r.Patch != null || kind.Length > 0 && kind != "command" || !Letters(real).Contains(Letters(r.Command))) return false;
        return r.What.Kind == "execute" || !cmd.IsMatch(real); // 按“只是看看”放行的，换成 cmd 来跑，读法就不一样了
    }
    static bool Same(Want asked, List<object> real) {
        if (real == null || real.Count == 0) return false;
        bool clears = real.Any(x => Str(Get(x, "kind"), "type") == "delete" || Str(Get(x, "kind"), "move_path").Length > 0);
        var all = real.Select(x => Str(x, "path")).Concat(real.Select(x => Str(Get(x, "kind"), "move_path"))).Where(p => p.Length > 0);
        return (!clears || asked.Kind == "delete") && all.All(p => asked.Paths.Any(q => q.Length > 0 && Gate.Same(p, q)));
    }
    /// 门铃没响：不知道它会不会先问，不能再让它往下做
    void Astray() { Halt(); Got(saying, null, Mate.Unsure(who)); }
}

/// 门铃。Codex 每用一个工具就跑一下 asking-bell，它把要做什么从一条管道递进来，等到回答才放手。答不上来的一律算不行
class Doorbell : IDisposable {
    static readonly UTF8Encoding utf8 = new UTF8Encoding(false);
    readonly string pipe = "asking-" + Guid.NewGuid().ToString("N");
    readonly Func<object, Task<string>> ask;
    readonly object door = new object();
    NamedPipeServerStream waiting;
    bool over;
    readonly string path;
    /// Codex 要跑的那句
    public readonly string Command;

    public Doorbell(Func<object, Task<string>> ask) {
        this.ask = ask;
        path = Agent.Put(Agent.Codex, "asking-bell.cmd", "@\"%ASKING_EXE%\" bell\r\n");
        Command = Regex.IsMatch(path, @"^[A-Za-z]:[\w\\.-]+$") ? path : "asking-bell"; // 它用 PowerShell 或者 cmd 来跑，加了引号的两边认法不一样。路径里有空格的，就只写名字，靠 PATH 找
        Listen();
    }
    /// 让 asking-bell 找得到 Asking
    public void Hang(ProcessStartInfo p) {
        p.EnvironmentVariables["ASKING_EXE"] = typeof(Doorbell).Assembly.Location;
        p.EnvironmentVariables["ASKING_BELL"] = pipe;
        p.EnvironmentVariables["PATH"] = Path.GetDirectoryName(path) + ";" + p.EnvironmentVariables["PATH"];
    }
    void Listen() {
        lock (door) {
            if (over) return;
            var s = waiting = new NamedPipeServerStream(pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            s.BeginWaitForConnection(x => {
                try { s.EndWaitForConnection(x); } catch (ObjectDisposedException) { return; } catch (IOException) { s.Dispose(); Listen(); return; }
                Listen(); // 可能同时来几个
                Talk(s);
            }, null);
        }
    }
    async void Talk(NamedPipeServerStream s) {
        try {
            using (s) {
                string line = await new StreamReader(s, utf8).ReadLineAsync().ConfigureAwait(false);
                var m = line == null ? null : Json.Parse(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }, line);
                if (m == null) return;
                string back = await ask(m).ConfigureAwait(false);
                var b = utf8.GetBytes((back.Length > 0 ? back : "ok") + "\n");
                await s.WriteAsync(b, 0, b.Length).ConfigureAwait(false);
                s.WaitForPipeDrain();
            }
        }
        catch (IOException) { } catch (ObjectDisposedException) { } // 它不等了
    }
    public void Dispose() { lock (door) { over = true; if (waiting != null) waiting.Dispose(); } }

    /// asking-bell 跑的就是这里。什么都不说就是行
    public static int Ring() {
        string says = null;
        try {
            string what = new StreamReader(Console.OpenStandardInput(), utf8).ReadToEnd().Replace("\r", " ").Replace("\n", " ");
            using (var s = new NamedPipeClientStream(".", Environment.GetEnvironmentVariable("ASKING_BELL") ?? "asking-none", PipeDirection.InOut)) {
                s.Connect(5000);
                var b = utf8.GetBytes(what + "\n");
                s.Write(b, 0, b.Length);
                s.Flush();
                says = new StreamReader(s, utf8).ReadLine();
            }
        }
        catch (IOException) { } catch (TimeoutException) { } catch (UnauthorizedAccessException) { }
        var to = utf8.GetBytes(says == null ? Codex.No("Asking 没有回答") : says == "ok" ? "" : says);
        using (var o = Console.OpenStandardOutput()) o.Write(to, 0, to.Length);
        return 0;
    }
}
