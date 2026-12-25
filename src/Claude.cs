// 和 Claude Code 说话。它有自己的一套说法（stream-json），这里翻译成 ACP，后面就和别的助手一样了。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

class Claude : Line {
    static readonly Regex own = new Regex("^(Skill|TodoWrite)$"); // 只是它自己记事、翻说明书
    readonly string folder;
    readonly HashSet<string> rung = new HashSet<string>();                          // 哪几步按过门铃
    readonly Dictionary<string, string> steps = new Dictionary<string, string>();   // 每一步用的什么工具
    List<object> models = new List<object>();
    string model = "", level = "", turn = "", fault = ""; // turn：正在说的是第几段；fault：连不上模型是为什么
    bool bell;                                            // 这一段话，门铃响过了
    int last;

    public Claude(Agent a, string folder) : base(a) { this.folder = folder; }
    /// 用户接的不一定是 Claude 的模型。别家的不一定看得了图，看不了也不会说，所以都先读成文字
    public override bool Eyes { get { return Theirs(model); } }
    static bool Theirs(string model) { return model.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0; }

    public override async Task<object> Ask(string method, object with, int quiet, CancellationToken stop) {
        switch (method) {
            case "initialize": return Map("agentCapabilities", Map("promptCapabilities", Map("image", true), "sessionCapabilities", Map("resume", Map()))); // 真的打开，要等知道接不接以前的
            case "session/new": case "session/resume": return await Open(Str(with, "sessionId"), quiet, stop).ConfigureAwait(false);
            case "session/set_config_option": return await Change(Str(with, "configId"), Str(with, "value"), quiet, stop).ConfigureAwait(false);
            case "session/prompt": return await Say((IEnumerable<object>)Get(with, "prompt"), quiet, stop).ConfigureAwait(false);
        }
        throw new Refused(-32601, "Not supported");
    }
    public override void Tell(string method, object with) { if (method == "session/cancel") Drop(Order(Map("subtype", "interrupt"), "")); }

    // ---- 打开 ----
    async Task<object> Open(string old, int quiet, CancellationToken stop) {
        Guid g;
        if (old.Length > 0 && !Guid.TryParse(old, out g)) throw new Refused(0, "No such session"); // 是从历史文件里读来的，要写进命令里，先看清楚
        string id = old.Length > 0 ? old : Guid.NewGuid().ToString();
        var how = who.Start(folder, (old.Length > 0 ? " --resume " : " --session-id ") + id);
        Run(how);
        object hi;
        // 门铃有两个：说每一段话时响一次，证明还在；每用一个工具响一次，都答“先问”
        try { hi = await Command(Map("subtype", "initialize", "hooks", Map("UserPromptSubmit", Bell("ring", 60), "PreToolUse", Bell("tool", 86400))), quiet, stop).ConfigureAwait(false); }
        catch (UserError) {
            if (Alive) throw;
            if (old.Length > 0) throw new Refused(0, "No such session"); // 接不上时它会直接退出
            throw new UserError(who.Name + " 打不开，可能版本太旧了。先更新它，确认它自己能用，再回来点“再试一次”。");
        }
        models = Each(hi, "models").ToList();
        await Learn(quiet, stop).ConfigureAwait(false);
        return Map("sessionId", id, "configOptions", Options());
    }
    static object Bell(string name, int wait) { return new object[] { Map("matcher", null, "hookCallbackIds", new[] { name }, "timeout", wait) }; }
    /// 它现在真的在用哪个模型、想多深。回答里还有用户的设置，不看
    async Task Learn(int quiet, CancellationToken stop) {
        object now = null;
        try { now = Get(await Command(Map("subtype", "get_settings"), quiet, stop).ConfigureAwait(false), "applied"); } catch (Refused) { } // 旧一点的版本不会答
        model = Str(now, "model");
        level = Str(now, "effort");
    }
    static Dictionary<string, object> Order(object what, string id) { return Map("type", "control_request", "request_id", id, "request", what); }
    Task<object> Command(object what, int quiet, CancellationToken stop) { string id = "asking-" + Interlocked.Increment(ref last); return Wait(id, Order(what, id), quiet, stop); }

    // ---- 能换的 ----
    static string Bare(string s) { return Regex.Replace(s, @"(?i)\[1m\]$", ""); } // 名字后面带不带它，都是同一个模型
    static string Real(object m) { return Bare(Str(m, "resolvedModel").Length > 0 ? Str(m, "resolvedModel") : Str(m, "value")); }
    static string Title(object m) {
        string name = Str(m, "displayName"), full = Str(m, "description").Split('·')[0].Trim();
        return full.StartsWith(name + " ") && full.Length < 30 ? full : Bare(name); // “Opus”后面补上是第几代
    }
    ArrayList Options() {
        // “默认”那一项就是下面的某一个。用户接的是别家的，那些没换掉的 Claude 模型用不了
        var all = models.Where(m => Str(m, "value") != "default" && (model.Length == 0 || Theirs(model) || !Theirs(Real(m)))).GroupBy(Real).Select(x => x.First()).ToList();
        object now = all.FirstOrDefault(m => Real(m) == Bare(model)), rough = now ?? models.FirstOrDefault();
        var list = new ArrayList(all.Select(m => Map("value", Str(m, "value"), "name", Title(m))).ToArray());
        if (now == null && model.Length > 0) list.Insert(0, Map("value", model, "name", Bare(model)));
        var o = new ArrayList { Map("id", "model", "category", "model", "currentValue", now == null ? model : Str(now, "value"), "options", list) };
        var deep = ((Get(rough, "supportedEffortLevels") as ArrayList) ?? new ArrayList()).OfType<string>().ToList();
        if (deep.Count > 0) o.Add(Map("id", "effort", "category", "thought_level", "currentValue", level, "options", new ArrayList(deep.Select(s => Map("value", s, "name", s)).ToArray())));
        return o;
    }
    async Task<object> Change(string kind, string value, int quiet, CancellationToken stop) {
        await Command(kind == "model" ? Map("subtype", "set_model", "model", value) : Map("subtype", "apply_flag_settings", "settings", Map("effortLevel", value)), quiet, stop).ConfigureAwait(false);
        await Learn(quiet, stop).ConfigureAwait(false);
        return Map("configOptions", Options());
    }

    // ---- 说话 ----
    async Task<object> Say(IEnumerable<object> parts, int quiet, CancellationToken stop) {
        var all = parts.Select(x => Str(x, "type") == "image" ? Map("type", "image", "source", Map("type", "base64", "media_type", Str(x, "mimeType"), "data", Str(x, "data"))) : Map("type", "text", "text", Str(x, "text"))).ToList();
        all.Add(Map("type", "text", "text", "（说完了）")); // 最后一段里写着“@文件名”，它会自己把文件读进去，不来问。所以最后一段不放别的
        bell = false;
        fault = "";
        turn = "turn-" + Interlocked.Increment(ref last);
        return await Wait(turn, Map("type", "user", "message", Map("role", "user", "content", all), "parent_tool_use_id", null, "session_id", ""), quiet, stop).ConfigureAwait(false);
    }
    protected override void Take(Dictionary<string, object> m) {
        if (!Alive) return; // 已经叫它走了，剩下的不听
        switch (Str(m, "type")) {
            case "control_response":
                object r = Get(m, "response");
                Got(Str(r, "request_id"), Get(r, "response"), Str(r, "subtype") == "success" ? null : new Refused(0, Str(r, "error")));
                break;
            case "control_request": Asked(Str(m, "request_id"), Get(m, "request")); break;
            case "stream_event": Sure(); break;
            case "assistant": if (Str(m, "error").Length > 0) fault = Str(m, "error"); else if (Sure()) Spoke(m); break; // 带 error 的是它自己报的错，不是模型说的话
            case "user": foreach (object x in Each(Get(m, "message"), "content")) if (Str(x, "type") == "tool_result") Did(Str(x, "tool_use_id"), Yes(x, "is_error")); break;
            case "system": if (Str(m, "subtype") == "api_retry") Again(Num(m, "error_status"), Num(m, "attempt")); break;
            case "result": Over(m); break;
        }
    }
    void Spoke(object m) {
        foreach (object x in Each(Get(m, "message"), "content")) {
            string kind = Str(x, "type"), id = Str(x, "id");
            if (kind == "text") Update(Map("sessionUpdate", "agent_message_chunk", "content", Map("type", "text", "text", Str(x, "text"))));
            if (kind == "thinking") Update(Map("sessionUpdate", "agent_thought_chunk"));
            if (kind != "tool_use") continue;
            lock (steps) steps[id] = Str(x, "name");
            Update(Map("sessionUpdate", "tool_call", "toolCallId", id, "title", Str(x, "name"), "status", "in_progress", "rawInput", Get(x, "input")));
        }
    }
    void Did(string id, bool failed) {
        string tool;
        lock (steps) if (!steps.TryGetValue(id, out tool)) return;
        bool asked;
        lock (rung) asked = rung.Contains(id);
        Update(Map("sessionUpdate", "tool_call_update", "toolCallId", id, "status", failed ? "failed" : "completed"));
        if (!failed && !asked && !own.IsMatch(tool)) Astray();
    }
    /// 连不上模型，它要再试。Key 不对的，试多少次都一样；一直连不上的，也不用等它试完
    void Again(long code, long times) {
        if (code != 401 && code != 403 && (code != 0 || times < 5)) return;
        Halt();
        Got(turn, null, new Refused(-32000, ""));
    }
    void Over(object m) {
        string why = Str(m, "stop_reason"), how = Str(m, "subtype"), says = Str(m, "result");
        if (says.Length == 0) says = string.Join("；", ((Get(m, "errors") as ArrayList) ?? new ArrayList()).OfType<string>());
        if (how == "error_max_turns") why = "max_turn_requests"; else if (why != "refusal" && (Yes(m, "is_error") || how != "success")) { Got(turn, null, new Refused(fault.StartsWith("authentication") || fault.StartsWith("oauth") ? -32000 : 0, says)); return; }
        Got(turn, Map("stopReason", why));
    }

    // ---- 门铃 ----
    /// 它来问。没答应过的一概不行
    async void Asked(string id, object what) {
        string kind = Str(what, "subtype"), bellId = Str(what, "callback_id"), tool = Str(what, "tool_name");
        object with = Get(what, "input"), say = null;
        if (kind == "hook_callback" && bellId == "ring") { bell = true; say = Map(); }
        else if (kind == "hook_callback" && bellId == "tool") {
            lock (rung) rung.Add(Str(with, "tool_use_id"));
            say = own.IsMatch(Str(with, "tool_name")) ? Map() : Map("hookSpecificOutput", Map("hookEventName", "PreToolUse", "permissionDecision", "ask"));
        }
        else if (kind == "can_use_tool") {
            const string yes = "yes", no = "no";
            string pick = own.IsMatch(tool) ? yes : await Nod(Map("toolCall", Map("toolCallId", Str(what, "tool_use_id"), "title", tool, "rawInput", with),
                "options", new ArrayList { Map("optionId", yes, "kind", "allow_once"), Map("optionId", no, "kind", "reject_once") })).ConfigureAwait(false);
            say = pick == yes ? Map("behavior", "allow", "updatedInput", with) : Map("behavior", "deny", "message", "用户没有同意这一步。不要换个办法再做，做下一件。", "interrupt", pick == null);
        }
        Drop(Map("type", "control_response", "response", say != null ? Map("subtype", "success", "request_id", id, "response", say) : Map("subtype", "error", "request_id", id, "error", "Not supported")));
    }
    /// 模型开口了，这一段的门铃该响过了
    bool Sure() { if (!bell) Astray(); return bell; }
    /// 门铃没响：不知道它会不会先问，不能再让它往下做
    void Astray() { Halt(); Got(turn, null, Mate.Unsure(who)); }
}
