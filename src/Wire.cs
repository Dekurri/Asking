// 接口格式：发到哪里、怎么带 Key、怎么写问题、怎么读答案。一种格式一个类。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// 拼和拆 JSON
abstract class Json {
    public static Dictionary<string, object> Map(params object[] kv) {
        var d = new Dictionary<string, object>(); for (int i = 0; i < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d;
    }
    public static object Get(object o, string k) {
        var d = o as Dictionary<string, object>;
        object v;
        return d != null && d.TryGetValue(k, out v) ? v : null;
    }
    public static string Str(object o, string k) { return Get(o, k) as string ?? ""; }
    public static bool Yes(object o, string k) { object v = Get(o, k); return v is bool && (bool)v; }
    public static IEnumerable<object> Each(object o, string k) { return (Get(o, k) as ArrayList ?? new ArrayList()).Cast<object>(); }
    public static long Num(object o, string k) {
        object v = Get(o, k);
        try { return v == null ? 0 : Convert.ToInt64(v); } catch (Exception) { return 0; }
    }
    public static Dictionary<string, object> Parse(JavaScriptSerializer js, string s) {
        try {
            if (s.TrimStart().StartsWith("[")) return js.Deserialize<List<Dictionary<string, object>>>(s).FirstOrDefault(); // 谷歌报错时外面多包一层
            return js.Deserialize<Dictionary<string, object>>(s);
        } catch (Exception) { return null; }
    }
}

abstract class Wire : Json {
    protected string role = "";
    public Mind Mind = new Mind();
    /// 哪家的哪种格式。who：是不是哪家官方的
    public static Wire Of(Shop p, string who) {
        if (p.Format == "anthropic") return new Messages(who == "deepseek");
        if (p.Format == "gemini") return new Gemini();
        if (who == "openai" && !p.Url.Contains("/chat/completions")) return new Responses(); // 它家只有这种能联网搜索
        return new Completions(who == "deepseek");
    }
    /// 地址能不能用。不行就说哪里不对
    public static Uri Check(string url) {
        Uri to; url = (url ?? "").Trim().TrimEnd('/');
        if (url.Length == 0) throw new UserError("还没填接口地址。");
        if (!Uri.TryCreate(url, UriKind.Absolute, out to) || !(to.Scheme == "https" || to.Scheme == "http" && to.IsLoopback))
            throw new UserError("接口地址要以 https:// 开头。");
        return to;
    }
    /// 谷歌的模型名前面有时多一截
    public static string Bare(string model) { return model.StartsWith("models/") ? model.Substring(7) : model; }
    /// 去掉用户多写的尾巴，留下前面那段
    protected static string Root(string url, string tail) { return Regex.Replace(Check(url).AbsoluteUri.TrimEnd('/'), tail, ""); }

    /// 提问发到哪里
    public abstract Uri To(string url, string model);
    /// 去哪里问有哪些模型
    public abstract Uri Catalog(string url);
    public abstract void Sign(HttpRequestMessage req, string key);
    public abstract IEnumerable<Found> Read(object all);
    /// 有没有自带的联网搜索
    public virtual bool Searches { get { return true; } }

    public Dictionary<string, object> Body(IList<Turn> talk, Turn now, string say, bool search) {
        role = say;
        var ask = Start(now, search);
        Fill(ask, talk, now);
        Level(ask, now);
        return ask;
    }
    protected abstract Dictionary<string, object> Start(Turn now, bool search);
    /// 把聊过的写进去
    public abstract void Fill(Dictionary<string, object> ask, IList<Turn> talk, Turn now);
    /// 按 now.Level 写思考用哪一档
    public abstract void Level(Dictionary<string, object> ask, Turn now);
    /// 接口不认时能去掉的，不影响回答
    protected virtual string[] Extras { get { return new string[0]; } }
    /// 不给看思考过程的，就不要了
    public virtual bool Hush(Dictionary<string, object> ask) { return false; }
    public bool Drop(Dictionary<string, object> ask) { return Extras.Count(ask.Remove) > 0; }
    /// 收下一块，返回结束原因：stop、length、content_filter 等，没结束就是空的
    public abstract string Take(Dictionary<string, object> chunk, JavaScriptSerializer js, Turn t, string key, Action<string> status);
    /// 一次给完的
    public abstract string Whole(Dictionary<string, object> all, Turn t, string key, Action<string> status);
    /// 从收到的东西里找出引用了哪些网页。没答完也要列
    public virtual void Cite(Turn t) { }
    /// 好好答完了：留下追问时要原样带回去的
    public virtual void Keep(Turn t) { }
    /// 搜得久了，接口要歇一下：原样带回去，让它接着做
    public virtual bool Resume(Dictionary<string, object> ask, IList<Turn> talk, Turn now, string end) { return false; }

    /// 聊过的，到这一问为止。没答上来的，只留问题
    protected static IEnumerable<Turn> Told(IList<Turn> talk, Turn now) { return talk.TakeWhile(t => t != now).Concat(new[] { now }); }
    /// 搜索和思考的记录，只能原样还给同一家的同一个模型，思考也没有中途开关过；不然就只带文字
    protected static bool Same(Turn t, Turn now) { return t.To == now.To && t.By == now.By && (t.Level == "off") == (now.Level == "off"); }

    public const string Fact = "Asking 的记录";
    /// 告诉模型每张图是什么
    static string Tell(Turn t) {
        int n = t.Pictures.Count - t.Pasted.Count - t.Paged.Count; // 屏幕上来的有几张，都在前面
        string pages = string.Join("", t.Paged.Select((s, i) => (i > 0 ? "；" : "") + "第 " + (n + t.Pasted.Count + i + 1) + " 张图是" + s)) + (t.Paged.Count > 0 ? "。" : "");
        return Shown(t, n) + pages;
    }
    /// 屏幕上来的，和贴进来的
    static string Shown(Turn t, int n) {
        string ink = t.Marked ? "橙色的线是我随手画的，圈的是重点。" : "", one = t.Pasted.Count > 0 ? "第 1 张图" : "图";
        string screen = n == 0 ? ink
            : !t.Whole ? one + "是我从屏幕上框选截下来的。" + ink
            : n == 1 ? one + "是我现在的整个屏幕。" + ink
            : t.Tiled ? "第 1 张图是我现在的整个屏幕；后面 " + (n - 1) + " 张是把同一个屏幕按从左到右、从上到下切成的小块，放大过，边上有点重叠，"
                + "小字以小块为准。小块里还是糊的字不要猜，直接说看不清，让我用鼠标圈出来再问。" + ink
            : "第 1 张图是我现在的整个屏幕；第 2 张图是我圈的地方，放大过。" + ink + "我问的多半是圈的地方。";
        if (t.Pasted.Count == 0) return screen;
        if (t.Pictures.Count == 1 && t.Pasted.Count == 1) return "图是我贴进来的。" + screen;
        var each = t.Pasted.Select((zoom, i) => "第 " + (n + i + 1) + " 张图是" + (zoom ? "把前一张里我圈的地方放大了" : "我贴进来的"));
        return screen + string.Join("；", each) + "。";
    }
    /// 模型回了什么。交给助手的、去打开的，它当时只回了一行；结果不是它说的，写在下一句前面，免得它不认
    protected static string Spoke(Turn t) { return t.Fact.Length > 0 ? t.Cue : t.Answer; }
    /// 问题的文字，前面是上一件事的结果、拖进来的文件，和附的图是什么
    protected static string Words(IList<Turn> talk, Turn t) {
        int at = talk.IndexOf(t);
        string files = string.Join("\n", t.Docs.Select(d => d.Tell(t.Judge))), fact = at > 0 ? talk[at - 1].Fact : "";
        return (fact.Length > 0 ? "（" + Fact + "，写的是上一件事在电脑上真实的结果：\n" + fact + "\n记录完。下面是我接着说的话。）\n\n" : "") + (files.Length > 0 ? files + "\n\n" : "") + (t.Pictures.Count > 0 ? "（" + Tell(t) + "）\n" + t.Question
            : t.Lost ? "（当时附了图，现在已经看不到了，只剩下面的文字。）\n" + t.Question : t.Question);
    }
    /// data:image/png;base64,…… 拆成类型和内容
    protected static string[] Split(string picture) {
        int a = picture.IndexOf(';'), b = picture.IndexOf(',');
        return new[] { picture.Substring(5, a - 5), picture.Substring(b + 1) };
    }

    /// 接口自己说的原因，截短，并去掉可能带出来的 Key
    public static string Clean(object e, string key) {
        string s = Regex.Replace(e as string ?? Str(e, "message"), "\\s+", " ").Trim(); if (key.Length > 0) s = s.Replace(key, "***");
        return s.Length == 0 ? "" : "：" + (s.Length > 90 ? s.Substring(0, 90) + "…" : s);
    }
    protected static void Failed(object chunk, string key) {
        if (Get(chunk, "error") != null) throw new UserError("接口中途出错了" + Clean(Get(chunk, "error"), key));
    }

    /// 上网的一步：搜词、用图搜、打开网页、在网页里找
    protected static void Step(object a, string kind, Turn t, Action<string> status) {
        string what = Str(a, "action"); if (what.Length == 0) what = Str(a, "type");
        if (what == "open_page") {
            t.Opened++;
            Uri u;
            status("正在看网页" + (Uri.TryCreate(Str(a, "url"), UriKind.Absolute, out u) ? "：" + u.Host : "…"));
            return;
        }
        if (what == "find_in_page") { status("正在网页里找：" + Short(Str(a, "pattern"))); return; }
        var q = Each(a, "queries").Select(x => x as string).Concat(new[] { Str(a, "query") }).Where(x => !string.IsNullOrEmpty(x)).Distinct().ToList();
        if (q.Count > 0) {
            foreach (string w in q) if (!t.Words.Contains(w)) t.Words.Add(w);
            status("正在上网查：" + Short(string.Join("、", q)));
        }
        else if (kind.Contains("image") || Get(a, "queries") != null) { t.ByPicture++; status("正在用图搜…"); }
        else status("正在上网查…");
    }
    static string Short(string s) { return s.Length > 40 ? s.Substring(0, 40) + "…" : s; }

    /// 答案引用了哪些网页；没标引用时，就列搜到的前几个
    protected static List<Source> Links(IEnumerable<object> cites, IEnumerable<object> found) {
        var o = new List<Source>();
        Action<object> add = x => {
            string url = Str(x, "url"), title = Regex.Replace(Str(x, "title"), "\\s+", " ").Trim(); Uri to;
            if (!Uri.TryCreate(url, UriKind.Absolute, out to) || to.Scheme != "https" && to.Scheme != "http" || o.Any(y => y.Url == url))
                return;
            o.Add(new Source { Url = url, Title = title.Length == 0 ? to.Host : title });
        };
        foreach (object x in cites) add(x);
        if (o.Count == 0) foreach (object x in found) if (o.Count < 5) add(x);
        return o.Take(8).ToList();
    }
}

/// OpenAI 兼容格式：/chat/completions。DeepSeek、Kimi、多数中转站都是这种
class Completions : Wire {
    readonly bool own; // 是 DeepSeek 自己的：这种格式没有统一的搜索和思考写法，只有它家的认得
    public Completions(bool own) { this.own = own; }
    const string Tail = @"/chat/completions$";
    public override Uri To(string url, string model) { return new Uri(Root(url, Tail) + "/chat/completions"); }
    public override Uri Catalog(string url) { return new Uri(Root(url, Tail) + "/models"); }
    public override void Sign(HttpRequestMessage req, string key) { req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key); }
    public override bool Searches { get { return own; } }
    protected override string[] Extras { get { return new[] { "stream_options", "thinking", "reasoning_effort" }; } }

    public override IEnumerable<Found> Read(object all) {
        foreach (object x in Each(all, "data")) {
            string id = Str(x, "id");
            if (id.Length == 0) continue;
            var e = Get(x, "effort");
            var levels = Mind.Sort(Each(e, "supported_levels").OfType<string>());
            yield return new Found {
                Name = id, Idle = Mind.Idle(id),
                Mind = !own || levels.Count == 0 ? null : new Mind { Levels = new[] { "off" }.Concat(levels).ToList(), Usual = Str(e, "default_level") }
            };
        }
    }
    protected override Dictionary<string, object> Start(Turn now, bool search) {
        var ask = Map("model", now.By, "messages", null, "stream", true, "stream_options", Map("include_usage", true));
        if (search) ask["tools"] = new object[] { Map("type", "deepseek_web_search") };
        return ask;
    }
    public override void Level(Dictionary<string, object> ask, Turn now) {
        // DeepSeek 打开思考后，搜索也会变成能打开网页细看的那种
        if (own) ask["thinking"] = Map("type", now.Level == "off" ? "disabled" : "enabled");
        ask.Remove("reasoning_effort");
        if (now.Level == "off") { if (!own) ask["reasoning_effort"] = "none"; }
        else if (now.Level.Length > 0) ask["reasoning_effort"] = now.Level;
    }
    public override void Fill(Dictionary<string, object> ask, IList<Turn> talk, Turn now) {
        var o = new List<object> { Map("role", "system", "content", role) };
        foreach (var t in Told(talk, now)) {
            object say = Words(talk, t);
            if (t.Pictures.Count > 0) {
                var parts = new List<object> { Map("type", "text", "text", say) };
                parts.AddRange(t.Pictures.Select(p => Map("type", "image_url", "image_url", Map("url", p))));
                say = parts;
            }
            o.Add(Map("role", "user", "content", say));
            if (t == now || t.Answer.Length == 0) continue;
            var a = Map("role", "assistant", "content", Spoke(t));
            if (own && Same(t, now)) {
                if (t.Calls != null) a["server_tool_calls"] = t.Calls;
                if (t.Thought.Length > 0) a["reasoning_content"] = t.Thought;
            }
            o.Add(a);
        }
        ask["messages"] = o;
    }
    public override string Take(Dictionary<string, object> chunk, JavaScriptSerializer js, Turn t, string key, Action<string> status) {
        return Read(chunk, "delta", t, key, status);
    }
    public override string Whole(Dictionary<string, object> all, Turn t, string key, Action<string> status) { return Read(all, "message", t, key, status); }
    string Read(Dictionary<string, object> chunk, string part, Turn t, string key, Action<string> status) {
        Failed(chunk, key);
        var u = Get(chunk, "usage");
        if (u != null) { t.In = Num(u, "prompt_tokens"); t.Out = Num(u, "completion_tokens"); t.Hit = Math.Max(Num(u, "prompt_cache_hit_tokens"), Num(Get(u, "prompt_tokens_details"), "cached_tokens")); }
        object c = Each(chunk, "choices").FirstOrDefault(), d = Get(c, part);
        object ev = Get(c, "server_tool_event") ?? Get(chunk, "server_tool_event") ?? Get(d, "server_tool_event");
        if (ev != null && Str(ev, "type") == "call_started") {
            object call = Get(ev, "call"); Step(Get(call, "action"), Str(call, "kind"), t, status);
        }
        string th = Str(d, "reasoning_content");
        if (th.Length == 0) th = Str(d, "reasoning");
        if (th.Length > 0) { t.Mull(th); status("正在想…"); }
        string s = Str(d, "content"); if (s.Length > 0) { t.Add(s); status("正在写…"); }
        object calls = Get(d, "server_tool_calls"); if (calls != null) t.Calls = calls;
        if (calls != null || Get(d, "annotations") != null)
            t.Sources = Links(
                Each(d, "annotations").Select(a => Get(a, "url_citation")),
                Each(d, "server_tool_calls").SelectMany(x => Each(x, "calls")).SelectMany(x => Each(x, "sources")));
        return Str(c, "finish_reason");
    }
}

/// OpenAI 自己的新格式：/responses。官方的联网搜索和思考档位都在这里
class Responses : Wire {
    const string Tail = @"/responses$";
    static string Home(string url) { string s = Root(url, Tail); return new Uri(s).AbsolutePath == "/" ? s + "/v1" : s; }
    public override Uri To(string url, string model) { return new Uri(Home(url) + "/responses"); }
    public override Uri Catalog(string url) { return new Uri(Home(url) + "/models"); }
    public override void Sign(HttpRequestMessage req, string key) { req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key); }
    protected override string[] Extras { get { return new[] { "reasoning", "include" }; } }
    public override IEnumerable<Found> Read(object all) {
        return Each(all, "data").OrderByDescending(x => Num(x, "created")).Select(x => Str(x, "id")).Where(x => x.Length > 0).Select(x => new Found { Name = x, Idle = Mind.Idle(x) }); // 新的在前
    }
    protected override Dictionary<string, object> Start(Turn now, bool search) {
        var ask = Map("model", now.By, "instructions", role, "input", null, "stream", true, "store", false); // store：不让它在那边存着
        if (search) {
            ask["tools"] = new object[] { Map("type", "web_search") };
            ask["include"] = new object[] { "web_search_call.action.sources" };
        }
        return ask;
    }
    public override void Level(Dictionary<string, object> ask, Turn now) {
        ask.Remove("reasoning");
        if (now.Level == "off") ask["reasoning"] = Map("effort", "none");
        else if (now.Level.Length > 0) ask["reasoning"] = Map("effort", now.Level, "summary", "auto");
    }
    /// 账号没有验证过的，看不了思考的摘要
    public override bool Hush(Dictionary<string, object> ask) { var r = Get(ask, "reasoning") as Dictionary<string, object>; return r != null && r.Remove("summary"); }
    public override void Fill(Dictionary<string, object> ask, IList<Turn> talk, Turn now) {
        var o = new List<object>();
        foreach (var t in Told(talk, now)) {
            var parts = new List<object> { Map("type", "input_text", "text", Words(talk, t)) };
            parts.AddRange(t.Pictures.Select(p => Map("type", "input_image", "image_url", p)));
            o.Add(Map("role", "user", "content", parts));
            if (t != now && t.Answer.Length > 0) o.Add(Map("role", "assistant", "content", Spoke(t)));
        }
        ask["input"] = o;
    }
    public override string Take(Dictionary<string, object> e, JavaScriptSerializer js, Turn t, string key, Action<string> status) {
        switch (Str(e, "type")) {
            case "response.output_text.delta": case "response.refusal.delta": t.Add(Str(e, "delta")); status("正在写…"); break;
            case "response.reasoning_summary_part.added": if (t.Thought.Length > 0) t.Mull("\n\n"); break;
            case "response.reasoning_summary_text.delta": t.Mull(Str(e, "delta")); status("正在想…"); break;
            case "response.web_search_call.searching": status("正在上网查…"); break;
            case "response.output_item.done": Item(Get(e, "item"), t, false, status); break;
            case "error": throw new UserError("接口中途出错了" + Clean(e, key));
            case "response.completed": case "response.incomplete": case "response.failed": return Over(Get(e, "response"), t, key);
        }
        return "";
    }
    public override string Whole(Dictionary<string, object> all, Turn t, string key, Action<string> status) {
        foreach (object x in Each(all, "output")) Item(x, t, true, status);
        return Over(all, t, key);
    }
    /// 做完的一样东西。fresh：文字还没一点点收过
    static void Item(object item, Turn t, bool fresh, Action<string> status) {
        switch (Str(item, "type")) {
            case "web_search_call": t.Raw.Add(Get(item, "action")); Step(Get(item, "action"), "", t, status); break;
            case "reasoning": if (fresh) foreach (object s in Each(item, "summary")) t.Mull((t.Thought.Length > 0 ? "\n\n" : "") + Str(s, "text")); break;
            case "message":
                foreach (object c in Each(item, "content")) {
                    if (fresh) t.Add(Str(c, "text"));
                    t.Raw.AddRange(Each(c, "annotations").Where(a => Str(a, "type") == "url_citation").ToList());
                }
                break;
        }
    }
    public override void Cite(Turn t) {
        var raw = t.Raw.Cast<object>().ToList();
        t.Sources = Links(raw.Where(x => Str(x, "type") == "url_citation"), raw.SelectMany(x => Each(x, "sources")));
    }
    static string Over(object res, Turn t, string key) {
        Failed(res, key);
        object u = Get(res, "usage");
        t.In = Num(u, "input_tokens");
        t.Out = Num(u, "output_tokens");
        t.Hit = Num(Get(u, "input_tokens_details"), "cached_tokens");
        string why = Str(Get(res, "incomplete_details"), "reason");
        return why == "max_output_tokens" ? "length" : why.Length > 0 ? why : "stop";
    }
}

/// Anthropic 兼容格式：/v1/messages。答案是一块一块来的，有文字、思考、搜索、搜索结果
class Messages : Wire {
    readonly bool own; // 是 DeepSeek 自己的
    public Messages(bool own) { this.own = own; }
    static string Home(string url) { string s = Root(url, "/messages$"); return s.EndsWith("/v1") ? s : s + "/v1"; }
    public override Uri To(string url, string model) { return new Uri(Home(url) + "/messages"); }
    public override Uri Catalog(string url) { return new Uri(Home(url) + "/models?limit=1000"); }
    public override void Sign(HttpRequestMessage req, string key) {
        req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01"); // 各家都认的版本
        req.Headers.TryAddWithoutValidation("x-api-key", key);
    }
    protected override string[] Extras { get { return new[] { "thinking", "output_config" }; } }
    public override IEnumerable<Found> Read(object all) {
        foreach (object x in Each(all, "data")) {
            string id = Str(x, "id");
            if (id.Length == 0) continue;
            Mind mind = null;
            object can = Get(x, "capabilities"), effort = Get(can, "effort"), types = Get(Get(can, "thinking"), "types");
            Func<object, string, bool> has = (o, k) => Yes(Get(o, k), "supported");
            if (effort != null) {
                mind = new Mind { Adaptive = has(types, "adaptive"), Usual = Mind.Of("anthropic", id).Usual };
                mind.Levels = Mind.Sort(new[] { "low", "medium", "high", "xhigh", "max" }.Where(k => has(effort, k)));
                mind.Off = has(types, "disabled") ? "disabled" : has(types, "between_tools") ? "between_tools" : "";
                if (!mind.Adaptive || mind.Levels.Count == 0) mind.Off = "";
                if (mind.Off.Length > 0) mind.Levels.Insert(0, "off");
                if (!mind.Levels.Contains(mind.Usual)) mind.Usual = "";
            }
            yield return new Found { Name = id, Mind = mind, Idle = Mind.Idle(id) };
        }
    }
    protected override Dictionary<string, object> Start(Turn now, bool search) {
        bool deep = now.Level == "xhigh" || now.Level == "max"; // 想的也算在里面，要多留点
        var ask = Map("model", now.By, "messages", null, "stream", true, "system", role, "max_tokens", deep ? 64000 : 32000);
        if (search)
            ask["tools"] = new object[] {
                own ? Map("type", "deepseek_web_search", "name", "deepseek_web_search") : Map("type", "web_search_20250305", "name", "web_search", "max_uses", 5)
            };
        return ask;
    }
    public override void Level(Dictionary<string, object> ask, Turn now) {
        bool off = now.Level == "off";
        ask.Remove("thinking");
        ask.Remove("output_config");
        if (own) ask["thinking"] = Map("type", off ? "disabled" : "enabled");
        else if (off) ask["thinking"] = Map("type", Mind.Off);
        else if (Mind.Adaptive) ask["thinking"] = Map("type", "adaptive", "display", "summarized");
        if (!off && now.Level.Length > 0) ask["output_config"] = Map("effort", now.Level);
    }
    public override void Fill(Dictionary<string, object> ask, IList<Turn> talk, Turn now) {
        var o = new List<object>();
        foreach (var t in Told(talk, now)) {
            object say = Words(talk, t);
            if (t.Pictures.Count > 0) {
                var parts = new List<object> { Map("type", "text", "text", say) };
                foreach (string p in t.Pictures) {
                    var x = Split(p);
                    parts.Add(Map("type", "image", "source", Map("type", "base64", "media_type", x[0], "data", x[1])));
                }
                say = parts;
            }
            o.Add(Map("role", "user", "content", say));
            if (t != now && t.Answer.Length > 0)
                o.Add(Map("role", "assistant", "content", t.Blocks != null && Same(t, now) ? (object)t.Blocks : Spoke(t)));
        }
        ask["messages"] = o;
    }
    public override bool Resume(Dictionary<string, object> ask, IList<Turn> talk, Turn now, string end) {
        if (end != "pause_turn" || now.Raw.Count == 0) return false;
        Fill(ask, talk, now);
        ((List<object>)ask["messages"]).Add(Map("role", "assistant", "content", Kept(now.Raw)));
        return true;
    }
    public override void Keep(Turn t) { t.Blocks = Kept(t.Raw); }
    /// 空的文字块接口不收
    static ArrayList Kept(ArrayList raw) {
        return new ArrayList(raw.Cast<object>().Where(b => Str(b, "type") != "text" || Str(b, "text").Length > 0).ToList());
    }
    static void Used(object u, Turn t) {
        if (Get(u, "input_tokens") != null) {
            t.Hit = Num(u, "cache_read_input_tokens");
            t.In = Num(u, "input_tokens") + t.Hit + Num(u, "cache_creation_input_tokens");
        }
        if (Get(u, "output_tokens") != null) t.Out = Num(u, "output_tokens");
    }
    static void Begin(object block, Turn t, Action<string> status) {
        var b = block as Dictionary<string, object>; if (b == null) return; string kind = Str(b, "type");
        if (kind == "text") {
            // 搜索前后的话分开
            bool after = t.Raw.Count > 0 && Str(t.Raw[t.Raw.Count - 1], "type") != "text";
            if (after && t.Answer.Length > 0 && !t.Answer.EndsWith("\n")) t.Add("\n\n");
            if (Str(b, "text").Length > 0) t.Add(Str(b, "text"));
        } else if (kind == "server_tool_use") status("正在上网查…");
        else if (kind == "thinking") { t.Mull((t.Thought.Length > 0 ? "\n\n" : "") + Str(b, "thinking")); status("正在想…"); }
        t.Raw.Add(b);
    }
    public override string Whole(Dictionary<string, object> all, Turn t, string key, Action<string> status) {
        Failed(all, key);
        Used(Get(all, "usage"), t);
        foreach (object b in Each(all, "content")) Begin(b, t, status);
        return Over(Str(all, "stop_reason"));
    }
    public override string Take(Dictionary<string, object> e, JavaScriptSerializer js, Turn t, string key, Action<string> status) {
        // 块是一个接一个来的，最后一个就是正在写的
        Failed(e, key); object d = Get(e, "delta"); var b = t.Raw.Count == 0 ? null : t.Raw[t.Raw.Count - 1] as Dictionary<string, object>;
        switch (Str(e, "type")) {
            case "message_start": Used(Get(Get(e, "message"), "usage"), t); break;
            case "content_block_start": Begin(Get(e, "content_block"), t, status); break;
            case "content_block_delta":
                string s = Str(d, "text"); if (s.Length > 0) { t.Add(s); status("正在写…"); }
                if (b == null) break;
                switch (Str(d, "type")) {
                    case "text_delta": b["text"] = Str(b, "text") + s; break;
                    case "thinking_delta": b["thinking"] = Str(b, "thinking") + Str(d, "thinking"); t.Mull(Str(d, "thinking")); break;
                    case "signature_delta": b["signature"] = Str(b, "signature") + Str(d, "signature"); break;
                    case "input_json_delta": b["json"] = Str(b, "json") + Str(d, "partial_json"); break;
                    case "citations_delta": var list = Get(b, "citations") as ArrayList;
                    if (list == null) b["citations"] = list = new ArrayList();
                    list.Add(Get(d, "citation"));
                    break;
                }
                break;
            case "content_block_stop":
                if (b == null || Str(b, "type") != "server_tool_use") break;
                if (b.ContainsKey("json")) {
                    b["input"] = (object)Parse(js, Str(b, "json")) ?? new Dictionary<string, object>();
                    b.Remove("json");
                } else if (Get(b, "input") == null) b["input"] = new Dictionary<string, object>();
                Step(Get(b, "input"), Str(b, "kind"), t, status); break;
            case "message_delta": Used(Get(e, "usage"), t); return Over(Str(d, "stop_reason"));
        }
        return "";
    }
    public override void Cite(Turn t) {
        var raw = t.Raw.Cast<object>().ToList();
        t.Sources = Links(raw.SelectMany(b => Each(b, "citations")), raw.Where(b => Str(b, "type") == "web_search_tool_result").SelectMany(b => Each(b, "content")));
    }
    static string Over(string end) { return end == "end_turn" || end == "stop_sequence" ? "stop" : end == "refusal" ? "content_filter" : end; }
}

/// 谷歌自己的格式：/v1beta/models/模型名:streamGenerateContent
class Gemini : Wire {
    static string Home(string url) { string s = Root(url, @"/models(/.*)?$"); return Regex.IsMatch(s, @"/v1(beta|alpha)?$") ? s : s + "/v1beta"; }
    public override Uri To(string url, string model) {
        return new Uri(Home(url) + "/models/" + Uri.EscapeDataString(Bare(model)) + ":streamGenerateContent?alt=sse");
    }
    public override Uri Catalog(string url) { return new Uri(Home(url) + "/models?pageSize=1000"); }
    public override void Sign(HttpRequestMessage req, string key) { req.Headers.TryAddWithoutValidation("x-goog-api-key", key); }
    protected override string[] Extras { get { return new[] { "generationConfig" }; } }
    // 做视频的、当智能体的；停用了、自动转给新型号的
    static readonly Regex other = new Regex(@"omni|^antigravity|customtools|^gemini-(4-argon|3\.[57]-flash|2\.5-(pro|flash))$");
    public override IEnumerable<Found> Read(object all) {
        return Each(all, "models").Select(x => {
            string id = Bare(Str(x, "name"));
            bool talks = Each(x, "supportedGenerationMethods").Contains("generateContent");
            return new Found { Name = id, Idle = !talks || Mind.Idle(id) || other.IsMatch(id) };
        }).Where(x => x.Name.Length > 0).OrderBy(x => x.Idle).ThenByDescending(x => Age(x.Name));
    }
    /// 它给的列表旧的在前，按版本号倒过来。没写版本号的是最新的
    static double Age(string id) {
        var m = Regex.Match(id, @"^gemini-(\d+(\.\d+)?)?");
        return !m.Success ? 0 : m.Groups[1].Length == 0 ? 99 : double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }
    protected override Dictionary<string, object> Start(Turn now, bool search) {
        var ask = Map("systemInstruction", Map("parts", new object[] { Map("text", role) }), "contents", null);
        if (search) ask["tools"] = new object[] { Map("google_search", new Dictionary<string, object>()) };
        return ask;
    }
    public override void Level(Dictionary<string, object> ask, Turn now) {
        ask.Remove("generationConfig");
        if (Mind.Levels.Count == 0) return;
        var how = Map("includeThoughts", now.Level != "off");
        if (now.By.Contains("gemini-2.")) { // 老的只认数量，数字是官方给的对照
            if (now.Level.Length > 0) how["thinkingBudget"] = now.Level == "off" ? 0 : now.Level == "low" ? 1024 : now.Level == "medium" ? 8192 : 24576;
        } else if (now.Level.Length > 0) how["thinkingLevel"] = now.Level;
        ask["generationConfig"] = Map("thinkingConfig", how);
    }
    public override void Fill(Dictionary<string, object> ask, IList<Turn> talk, Turn now) {
        var o = new List<object>();
        foreach (var t in Told(talk, now)) {
            var parts = new List<object> { Map("text", Words(talk, t)) };
            foreach (string p in t.Pictures) { var x = Split(p); parts.Add(Map("inlineData", Map("mimeType", x[0], "data", x[1]))); }
            o.Add(Map("role", "user", "parts", parts));
            if (t != now && t.Answer.Length > 0)
                o.Add(Map("role", "model", "parts", t.Blocks != null && Same(t, now) ? (object)t.Blocks : new object[] { Map("text", Spoke(t)) }));
        }
        ask["contents"] = o;
    }
    public override void Keep(Turn t) { t.Blocks = t.Raw.Count > 0 ? t.Raw : null; }
    public override string Whole(Dictionary<string, object> all, Turn t, string key, Action<string> status) { return Take(all, null, t, key, status); }
    public override string Take(Dictionary<string, object> chunk, JavaScriptSerializer js, Turn t, string key, Action<string> status) {
        Failed(chunk, key);
        object u = Get(chunk, "usageMetadata"), c = Each(chunk, "candidates").FirstOrDefault(), web = Get(c, "groundingMetadata");
        if (u != null) {
            t.In = Num(u, "promptTokenCount") + Num(u, "toolUsePromptTokenCount");
            t.Hit = Num(u, "cachedContentTokenCount");
            t.Out = Num(u, "candidatesTokenCount") + Num(u, "thoughtsTokenCount");
        }
        foreach (var p in Each(Get(c, "content"), "parts").OfType<Dictionary<string, object>>()) {
            string s = Str(p, "text");
            if (Yes(p, "thought")) { t.Mull(s); status("正在想…"); continue; }
            if (s.Length > 0) { t.Add(s); status("正在写…"); }
            Store(p, s, t);
        }
        if (web != null) {
            foreach (string w in Each(web, "webSearchQueries").OfType<string>()) if (w.Length > 0 && !t.Words.Contains(w)) t.Words.Add(w);
            // 给的是转一道的地址，名字是网站的域名：同一个网站只列一次
            var pages = Each(web, "groundingChunks").Select(x => Get(x, "web")).Select(x => (object)Map("url", Str(x, "uri"), "title", Str(x, "title"))).ToList();
            var used = Each(web, "groundingSupports").SelectMany(x => Each(x, "groundingChunkIndices")).Select(i => Convert.ToInt32(i)).Distinct().Where(i => i >= 0 && i < pages.Count);
            Func<IEnumerable<object>, IEnumerable<object>> once = l => l.GroupBy(x => Str(x, "title")).Select(g => g.First());
            var links = Links(once(used.Select(i => pages[i])), once(pages));
            if (links.Count > 0) t.Sources = links;
        }
        if (Str(Get(chunk, "promptFeedback"), "blockReason").Length > 0) return "content_filter";
        string end = Str(c, "finishReason");
        return end.Length == 0 ? "" : end == "MAX_TOKENS" ? "length"
            : Regex.IsMatch(end, "SAFETY|BLOCKLIST|PROHIBITED|SPII|RECITATION|ESCALATION") ? "content_filter" : "stop";
    }
    /// 记下它写的，追问时原样带回去。有签名的那块不能和别的并在一起
    static void Store(Dictionary<string, object> p, string s, Turn t) {
        var last = t.Raw.Count == 0 ? null : t.Raw[t.Raw.Count - 1] as Dictionary<string, object>;
        bool signed = Get(p, "thoughtSignature") != null;
        if (!signed && s.Length == 0) return;
        if (!signed && last != null && !last.ContainsKey("thoughtSignature")) last["text"] = Str(last, "text") + s; else t.Raw.Add(p);
    }
}
