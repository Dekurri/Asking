// 自测：假的接口、不出现在屏幕上的界面。结果写进 result.txt，返回值是没通过的条数。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

class Fake {
    readonly TcpListener l = new TcpListener(IPAddress.Loopback, 0); public readonly List<string> Heads = new List<string>(), Bodies = new List<string>();
    public Action<int, Stream> Reply; public string Url, Purse = "{}", PurseCode = "200 OK"; public readonly List<string> Gets = new List<string>(); // 查余额单独记，不算进提问
    public Fake() { l.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/v1"; new Thread(() => { while (true) { var c = l.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(x => Serve(c)); } }) { IsBackground = true }.Start(); }
    void Serve(TcpClient c) {
        try { using (c) { var s = c.GetStream(); var head = new List<byte>(); while (head.Count < 4 || !(head[head.Count - 1] == 10 && head[head.Count - 3] == 10)) { int b = s.ReadByte(); if (b < 0) return; head.Add((byte)b); }
            string h = Encoding.ASCII.GetString(head.ToArray()); if (h.StartsWith("GET ")) { lock (this) Gets.Add(h); Head(s, PurseCode, "application/json"); Raw(s, Purse); return; } int len = int.Parse(System.Text.RegularExpressions.Regex.Match(h, @"(?i)content-length: (\d+)").Groups[1].Value), at = 0; var body = new byte[len]; while (at < len) at += s.Read(body, at, len - at);
            int n; lock (this) { Heads.Add(h); Bodies.Add(Encoding.UTF8.GetString(body)); n = Bodies.Count; } Reply(n, s); s.Flush(); } } catch (IOException) { } catch (ObjectDisposedException) { }
    }
    public void Clear() { lock (this) { Heads.Clear(); Bodies.Clear(); } }
    public static void Raw(Stream s, string t) { var b = Encoding.UTF8.GetBytes(t); s.Write(b, 0, b.Length); s.Flush(); }
    public static void Head(Stream s, string code, string type) { Raw(s, "HTTP/1.1 " + code + "\r\nContent-Type: " + type + "\r\nConnection: close\r\n\r\n"); }
    public static void Sse(Stream s, params string[] d) { Head(s, "200 OK", "text/event-stream"); foreach (var x in d) Raw(s, x.StartsWith(":") ? x + "\n\n" : "data: " + x + "\n\n"); }
    public static string D(string t) { return "{\"choices\":[{\"index\":0,\"delta\":{\"content\":\"" + t + "\"}}]}"; }
    // Anthropic 格式的事件
    public static void Events(Stream s, params string[] d) { Head(s, "200 OK", "text/event-stream"); foreach (var x in d) Raw(s, "event: x\ndata: " + x + "\n\n"); }
    public static string Start(string type, string more = "") { return "{\"type\":\"content_block_start\",\"index\":0,\"content_block\":{\"type\":\"" + type + "\"" + (type == "text" ? ",\"text\":\"\"" : "") + more + "}}"; }
    public static string Delta(string type, string field) { return "{\"type\":\"content_block_delta\",\"index\":0,\"delta\":{\"type\":\"" + type + "\"," + field + "}}"; }
    public static string Text(string t) { return Delta("text_delta", "\"text\":\"" + t + "\""); }
    public const string Stop = "{\"type\":\"content_block_stop\",\"index\":0}", Hello = "{\"type\":\"message_start\",\"message\":{\"id\":\"m\",\"usage\":{\"input_tokens\":900,\"output_tokens\":1}}}", Ping = "{\"type\":\"ping\"}";
    public static string Over(string why) { return "{\"type\":\"message_delta\",\"delta\":{\"stop_reason\":\"" + why + "\"},\"usage\":{\"input_tokens\":2000,\"cache_read_input_tokens\":1000,\"output_tokens\":500}}\n\ndata: {\"type\":\"message_stop\"}"; }
    public const string End = "{\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"stop\"}]}";
    public const string Searched = "{\"choices\":[{\"index\":0,\"delta\":{\"annotations\":[{\"type\":\"url_citation\",\"url_citation\":{\"url\":\"https://example.com/a\",\"title\":\"第一篇\"}},{\"type\":\"url_citation\",\"url_citation\":{\"url\":\"javascript:alert(1)\",\"title\":\"坏的\"}},{\"type\":\"url_citation\",\"url_citation\":{\"url\":\"https://example.com/a\",\"title\":\"重复\"}}],\"server_tool_calls\":[{\"id\":\"keep-me\"}]},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":3000,\"completion_tokens\":500,\"prompt_cache_hit_tokens\":1000}}";
}

static partial class Test {
    static int bad, all; static StreamWriter log; const string KEY = "sk-test-0123456789"; static string dir;
    static void Is(string name, bool ok, object got = null) { all++; if (!ok) bad++; log.WriteLine((ok ? "ok   " : "FAIL ") + name + (ok || got == null ? "" : "   得到：" + got)); log.Flush(); }
    static void Part(string name, Action a) { log.WriteLine("— " + name); var w = Stopwatch.StartNew(); try { a(); } catch (Exception e) { Is(name + " 没跑完", false, (e is AggregateException ? e.InnerException : e).ToString()); } log.WriteLine("     用时 " + w.ElapsedMilliseconds / 100 / 10.0 + " 秒"); }
    static Turn Q(string s, int pics = 0) { var t = new Turn { Question = s, Whole = true }; for (int i = 0; i < pics; i++) t.Pictures.Add("data:image/png;base64,AAAA"); return t; }
    static string Ask(Client c, Turn t, bool web = true, List<string> says = null, CancellationToken k = default(CancellationToken)) { return Ask(c, new[] { t }, web, says, k); }
    static string Ask(Client c, Turn[] t, bool web = true, List<string> says = null, CancellationToken k = default(CancellationToken)) {
        try { Task.Run(() => c.Ask(t, web, s => { if (says != null) lock (says) says.Add(s); }, k)).Wait(); return ""; } catch (AggregateException e) { var x = e.InnerException; return x is UserError ? x.Message : x is OperationCanceledException ? "停了" : "意外：" + x; }
    }
    static string Throws(Action a) { try { a(); return ""; } catch (UserError e) { return e.Message; } }

    static void Api() {
        var f = new Fake(); var set = new Settings { Now = { Url = f.Url, Model = "deepseek-flash" }, Coin = "USD" }; set.Now.SetKey(KEY); Is("Key 加密后能解开", set.Now.GetKey() == KEY); Is("存的不是明文", !set.Now.Lock.Contains(KEY) && !set.Now.Lock.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(KEY))));
        var c = new Client(set) { Who = u => "deepseek" }; var says = new List<string>();
        f.Reply = (n, s) => { Fake.Sse(s, ": keep-alive", Fake.D("答案"), "{\"choices\":[{\"index\":0,\"delta\":{},\"server_tool_event\":{\"type\":\"call_started\",\"call\":{\"action\":{\"queries\":[\"今天的新闻\"]}}}}]}", Fake.D("是 **42**"), Fake.Searched, "[DONE]"); };
        var t = Q("这是什么？", 2); string e = Ask(c, t, true, says); string b = f.Bodies[0], h = f.Heads[0];
        Is("正常问答", e == "" && t.Answer == "答案是 **42**", e + t.Answer); Is("地址对", h.StartsWith("POST /v1/chat/completions ")); Is("带上了 Key", h.Contains("Authorization: Bearer " + KEY)); Is("Key 不在正文里", !b.Contains(KEY));
        Is("模型名", b.Contains("\"model\":\"deepseek-flash\"")); Is("开了搜索", b.Contains("\"tools\":[{\"type\":\"deepseek_web_search\"}]")); Is("打开了思考", b.Contains("\"thinking\":{\"type\":\"enabled\"}")); Is("两张图都发了", b.Split(new[] { "\"type\":\"image_url\"" }, 0).Length == 3); Is("说明了哪张是整屏", b.Contains("第 1 张图是我现在的整个屏幕"));
        Is("搜索时会显示在查什么", says.Contains("正在上网查：今天的新闻"), string.Join("|", says)); Is("记下搜了什么", t.Looked == "搜了：今天的新闻", t.Looked); Is("网页去重，坏地址不要", t.Sources.Count == 1 && t.Sources[0].Url == "https://example.com/a" && t.Sources[0].Title == "第一篇", t.Sources.Count);
        Is("用量", t.In == 3000 && t.Out == 500 && t.Hit == 1000); Is("花费：高峰", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0)) == "本次约 $0.0012", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0))); set.Coin = "CNY"; Is("花费：人民币按官方的人民币价", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0)) == "本次约 ¥0.0080" && c.Cost(t, new DateTime(2026, 12, 26, 2, 0, 0)) == "本次约 ¥0.0040", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0))); set.Coin = "USD"; Is("花费：周末半价", c.Cost(t, new DateTime(2026, 12, 26, 2, 0, 0)) == "本次约 $0.0006", c.Cost(t, new DateTime(2026, 12, 26, 2, 0, 0)));
        f.Clear(); var t2 = Q("再说说"); e = Ask(c, new[] { t, t2 }, false); b = f.Bodies[0];
        Is("追问带着上文和图", e == "" && b.Contains("这是什么？") && b.Contains("data:image/png") && b.Contains("答案是 **42**")); Is("搜索记录原样带回", b.Contains("\"server_tool_calls\":[{\"id\":\"keep-me\"}]")); Is("关掉联网就不带搜索", !b.Contains("deepseek_web_search"));
        f.Clear(); f.Reply = (n, s) => { string call = "{\"choices\":[{\"index\":0,\"delta\":{},\"server_tool_event\":{\"type\":\"call_started\",\"call\":{\"kind\":\"KIND\",\"action\":{ACT}}}}]}";
            Fake.Sse(s, "{\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"让我\"}}]}", "{\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"想想\"}}]}", call.Replace("KIND", "deep_image_search").Replace("ACT", "\"type\":\"search\",\"queries\":[]"), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"search\",\"queries\":[\"甲\",\"乙\"]"), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"open_page\",\"url\":\"https://example.com/x\""), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"find_in_page\",\"url\":\"https://example.com/x\",\"pattern\":\"名字\""), Fake.D("好"), Fake.End, "[DONE]"); };
        t = Q("深"); says.Clear(); e = Ask(c, t, true, says); Is("深度搜索每一步都看得到", e == "" && string.Join("|", says) == "正在想…|正在想…|正在用图搜…|正在上网查：甲、乙|正在看网页：example.com|正在网页里找：名字|正在写…", string.Join("|", says)); Is("思考不混进答案", t.Answer == "好" && t.Thought == "让我想想"); Is("写明上网做了什么", t.Looked == "搜了：甲、乙；用图搜了 1 次；打开了 1 个网页", t.Looked);
        f.Clear(); f.Reply = (n, s) => Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]"); Ask(c, new[] { t, Q("追") }); Is("追问时带回思考", f.Bodies[0].Contains("\"reasoning_content\":\"让我想想\"")); Ask(new Client(set), new[] { t, Q("追") }); Is("别家不带", !f.Bodies[1].Contains("reasoning_content"));
        f.Clear(); var deep = Q("快点"); deep.Level = "off"; Ask(c, deep); Is("能关掉思考", f.Bodies[0].Contains("\"thinking\":{\"type\":\"disabled\"}") && !f.Bodies[0].Contains("reasoning_effort")); f.Clear(); deep.Level = "max"; Ask(c, deep); Is("能选想多深", f.Bodies[0].Contains("\"thinking\":{\"type\":\"enabled\"}") && f.Bodies[0].Contains("\"reasoning_effort\":\"max\""));
        f.Clear(); deep = Q("追"); deep.Level = "off"; Ask(c, new[] { t, deep }); b = f.Bodies[0]; Is("中途关了思考：只带文字", !b.Contains("reasoning_content") && !b.Contains("server_tool_calls") && b.Contains("\"content\":\"好\""));
        f.Clear(); var lost = new Said { Question = "旧问题", Answer = "旧答案" }.Back(true); Ask(c, new[] { lost, Q("追") }); Is("历史里接着问：说明图看不到了", f.Bodies[0].Contains("现在已经看不到了") && f.Bodies[0].Contains("旧问题") && f.Bodies[0].Contains("旧答案") && !f.Bodies[0].Contains("image_url"));
        f.Clear(); Ask(c, new[] { Q("失败的那次"), Q("再问") }, false); Is("没回答的那轮不带空回答", !f.Bodies[0].Contains("\"assistant\""));
        foreach (var x in new[] { "401 X|接口不认这个 Key（401）", "402 X|余额不够", "404 X|检查接口格式、地址和模型名", "413 X|图太大", "429 X|等一会儿", "500 X|接口那边出错了", "302 X|接口出错了（302）" }) { var a = x.Split('|'); f.Reply = (n, s) => { Fake.Head(s, a[0], "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"bad " + KEY + " here\"}}"); }; e = Ask(c, Q("a")); Is("出错 " + a[0].Substring(0, 3) + " 说人话，不露 Key", e.Contains(a[1]) && !e.Contains(KEY) && e.Contains("***"), e); }
        f.Clear(); f.Reply = (n, s) => { if (n == 1) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"no tools\"}}"); } else Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]"); };
        t = Q("a", 1); e = Ask(c, t); Is("不让搜索时改成直接问，并说明", e == "" && f.Bodies.Count == 2 && !f.Bodies[1].Contains("deepseek_web_search") && t.Note == "这次没能联网搜索。", e + t.Note);
        f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "nonsense"); }; e = Ask(c, Q("a", 1)); Is("看不了图的模型", f.Bodies.Count == 3 && e.Contains("可能看不了图"), e);
        var past = Q("前面", 1); f.Reply = (n, s) => Fake.Sse(s, Fake.D("答过"), Fake.End, "[DONE]"); Ask(c, past); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "nonsense"); }; f.Clear(); e = Ask(c, new[] { past, Q("追") }); Is("前面的图答上来过：不再咬定看不了图", e.Contains("可能是聊得太长") && !e.Contains("这个模型可能看不了图"), e);
        foreach (var x in new[] { "This model's maximum context length is 1048576 tokens. However, you requested 1050000 tokens", "Your input exceeds the context window of this model.", "Invalid request: Your request exceeded model token limit: 262144", "Range of input length should be [1, 129024]", "Prompt exceeds max length", "The input token count (1200000) exceeds the maximum number of tokens allowed (1048576).", "输入内容过长" }) {
            string say = x; f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + say + "\"}}"); }; e = Ask(c, new[] { past, Q("追") }); Is("聊得太长：说对原因，不白试", f.Bodies.Count == 1 && e == "这段聊得太长，模型装不下了。点“新问题”重新开始。", f.Bodies.Count + e);
        }
        e = Ask(c, Q("a", 1)); Is("第一问就太长", e.Contains("这次问的内容太长"), e); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"no\",\"code\":\"context_length_exceeded\"}}"); }; e = Ask(c, new[] { past, Q("追") }); Is("只给了代号也认得", e.Contains("聊得太长，模型"), e);
        foreach (var x in new[] { "image exceeds 5 MB maximum", "max_tokens: 32000 > 8192, which is the maximum allowed number of output tokens" }) { string say = x; f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + say + "\"}}"); }; e = Ask(c, Q("a", 1)); Is("别的毛病不说成太长", !e.Contains("太长") && e.Contains(say.Substring(0, 20)), e); }
        var o = new Client(set); f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "200 OK", "application/json"); Fake.Raw(s, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"一次给完\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5}}"); };
        t = Q("a"); e = Ask(o, t); Is("别家接口：不带 DeepSeek 专用的东西", e == "" && t.Answer == "一次给完" && !f.Bodies[0].Contains("deepseek_web_search") && !f.Bodies[0].Contains("thinking"), e); Is("别家只报用量", o.Cost(t) == "用了 15 个 token", o.Cost(t));
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("写到一半")); t = Q("a"); e = Ask(c, t); Is("断线时留下已写的", e == "" && t.Answer == "写到一半" && t.Note.Contains("断线"), e + t.Note);
        f.Reply = (n, s) => Fake.Sse(s); Is("一个字没有就断", Ask(c, Q("a")).Contains("断线"));
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("嗯"), "{\"error\":{\"message\":\"boom " + KEY + "\"},\"choices\":[]}"); e = Ask(c, Q("a")); Is("中途报错", e.Contains("中途出错") && !e.Contains(KEY), e);
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("长"), "{\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}]}"); t = Q("a"); Ask(c, t); Is("太长没写完", t.Note.Contains("继续"));
        f.Reply = (n, s) => Fake.Sse(s, "{\"choices\":[{\"delta\":{},\"finish_reason\":\"content_filter\"}]}"); Is("被服务商拦下", Ask(c, Q("a")).Contains("没让它回答"));
        f.Reply = (n, s) => { Fake.Sse(s, Fake.D("嗯")); Thread.Sleep(3000); }; c.Patience = 400; var w = Stopwatch.StartNew(); e = Ask(c, Q("a")); Is("一直没动静会放弃", e.Contains("太久没回应") && w.ElapsedMilliseconds < 2000, e + w.ElapsedMilliseconds); c.Patience = 90000;
        var k = new CancellationTokenSource(500); w.Restart(); t = Q("a"); e = Ask(c, t, true, null, k.Token); Is("能马上停下，已写的还在", e == "停了" && w.ElapsedMilliseconds < 1500 && t.Answer == "嗯", e + w.ElapsedMilliseconds);
        set.Now.Url = "http://127.0.0.1:1"; Is("连不上", Ask(c, Q("a")).Contains("连不上接口"));
        Is("地址：空的", Throws(() => Wire.Check("")).Contains("还没填")); Is("地址：没加密的拒绝", Throws(() => Wire.Check("http://example.com")).Contains("https")); Is("地址：乱写的", Throws(() => Wire.Check("deepseek")).Contains("https")); Is("地址：补全", new Completions(false).To("https://api.deepseek.com/", "m").AbsoluteUri == "https://api.deepseek.com/chat/completions"); Is("地址：已经是全的", new Completions(false).To("https://a.com/v1/chat/completions", "m").AbsoluteUri == "https://a.com/v1/chat/completions");
    }

    static void Anth() {
        var f = new Fake(); var set = new Settings { Now = { Format = "anthropic", Url = f.Url, Model = "deepseek-flash" } }; set.Now.SetKey(KEY); var c = new Client(set); var says = new List<string>();
        Action<int, Stream> full = (n, s) => Fake.Events(s, Fake.Hello, Fake.Ping, Fake.Start("thinking", ",\"thinking\":\"\",\"signature\":\"\""), Fake.Delta("thinking_delta", "\"thinking\":\"嗯\""), Fake.Delta("signature_delta", "\"signature\":\"SIG\""), Fake.Stop,
            Fake.Start("text"), Fake.Text("我查一下。"), Fake.Stop, Fake.Start("server_tool_use", ",\"id\":\"st1\",\"name\":\"web_search\",\"input\":{}"), Fake.Delta("input_json_delta", "\"partial_json\":\"{\\\"query\\\":\""), Fake.Delta("input_json_delta", "\"partial_json\":\"\\\"今天的新闻\\\"}\""), Fake.Stop,
            Fake.Start("web_search_tool_result", ",\"tool_use_id\":\"st1\",\"content\":[{\"type\":\"web_search_result\",\"url\":\"https://example.com/z\",\"title\":\"没引用的\",\"encrypted_content\":\"ENC\"}]"), Fake.Stop,
            Fake.Start("text"), Fake.Text("答案"), Fake.Stop, Fake.Start("text"), Fake.Text("是 **42**"), Fake.Delta("citations_delta", "\"citation\":{\"type\":\"web_search_result_location\",\"url\":\"https://example.com/a\",\"title\":\"第一篇\",\"encrypted_index\":\"IDX\"}"), Fake.Stop, Fake.Over("end_turn"));
        f.Reply = full; var t = Q("这是什么？", 2); string e = Ask(c, t, true, says), b = f.Bodies[0], h = f.Heads[0];
        Is("正常问答", e == "" && t.Answer == "我查一下。\n\n答案是 **42**", e + t.Answer); Is("收下思考的内容", t.Thought == "嗯", t.Thought); Is("地址对", h.StartsWith("POST /v1/messages ")); Is("Key 放对地方", h.Contains("x-api-key: " + KEY) && !h.Contains("Authorization") && !b.Contains(KEY)); Is("带版本号", h.Contains("anthropic-version: 2023-06-01"));
        Is("必填的都有", b.Contains("\"max_tokens\":32000") && b.Contains("\"system\":\"") && !b.Contains("\"role\":\"system\"") && !b.Contains("stream_options") && !b.Contains("\"thinking\"")); Is("图片格式对", b.Split(new[] { "{\"type\":\"image\",\"source\":{\"type\":\"base64\",\"media_type\":\"image/png\",\"data\":\"AAAA\"}}" }, 0).Length == 3); Is("开了搜索", b.Contains("\"type\":\"web_search_20250305\",\"name\":\"web_search\""));
        Is("显示在查什么", says.Contains("正在上网查：今天的新闻"), string.Join("|", says)); Is("只列引用的网页", t.Sources.Count == 1 && t.Sources[0].Url == "https://example.com/a"); Is("用量算上缓存", t.In == 3000 && t.Hit == 1000 && t.Out == 500, t.In + " " + t.Hit + " " + t.Out); Is("不认识的服务商只报用量", c.Cost(t) == "用了 3,500 个 token", c.Cost(t));
        f.Clear(); e = Ask(c, new[] { t, Q("再说说") }); b = f.Bodies[0]; Is("追问原样带回搜索和思考", e == "" && b.Contains("\"signature\":\"SIG\"") && b.Contains("\"input\":{\"query\":\"今天的新闻\"}") && b.Contains("ENC") && b.Contains("IDX") && b.Contains("\"thinking\":\"嗯\"") && !b.Contains("\"json\""), b);
        f.Clear(); f.Reply = (n, s) => { if (n == 1) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"no tools\"}}"); } else Fake.Events(s, Fake.Start("text"), Fake.Text("好"), Fake.Stop, Fake.Over("end_turn")); };
        var t2 = Q("再问"); e = Ask(c, new[] { t, t2 }); b = f.Bodies[1]; Is("不让搜索时改成直接问", e == "" && t2.Note == "这次没能联网搜索。" && !b.Contains("web_search") && !b.Contains("ENC") && b.Contains("答案是 **42**"), e + t2.Note);
        f.Clear(); f.Reply = (n, s) => { if (n == 1) Fake.Events(s, Fake.Start("text"), Fake.Text("先查"), Fake.Stop, Fake.Start("server_tool_use", ",\"id\":\"st2\",\"name\":\"web_search\",\"input\":{}"), Fake.Stop, Fake.Over("pause_turn")); else Fake.Events(s, Fake.Start("text"), Fake.Text("查完了"), Fake.Stop, Fake.Over("end_turn")); };
        t = Q("a"); e = Ask(c, t); Is("搜得久会接着做完", e == "" && f.Bodies.Count == 2 && f.Bodies[1].Contains("st2") && t.Answer == "先查\n\n查完了" && t.Blocks.Count == 3 && t.Note == "", e + t.Answer);
        f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("写到一半")); t = Q("a"); e = Ask(c, t); Is("断线留下已写的，追问只带文字", e == "" && t.Note.Contains("断线") && t.Blocks == null, e + t.Note);
        f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("长"), Fake.Stop, Fake.Over("max_tokens")); t = Q("a"); Ask(c, t); Is("太长没写完", t.Note.Contains("继续") && t.Blocks == null);
        f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("长"), Fake.Stop, Fake.Over("model_context_window_exceeded")); t = Q("a"); Ask(c, t); Is("写到装不下：不劝继续", t.Note.Contains("新问题") && !t.Note.Contains("继续"), t.Note); f.Reply = (n, s) => Fake.Events(s, Fake.Over("model_context_window_exceeded")); e = Ask(c, Q("a")); Is("一个字没写就装不下", e.Contains("新问题"), e);
        var old = Q("前面", 1); f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("答过"), Fake.Stop, Fake.Over("end_turn")); Ask(c, old); Action<Stream> no = s => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"type\":\"invalid_request_error\",\"message\":\"input length and `max_tokens` exceed context limit: 190000 + 32000 > 200000\"}}"); };
        f.Clear(); f.Reply = (n, s) => { if (n == 1) no(s); else Fake.Events(s, Fake.Start("text"), Fake.Text("好"), Fake.Stop, Fake.Over("end_turn")); }; t = Q("追"); e = Ask(c, new[] { old, t }); Is("快装不下：少留点给回答，搜索还在", e == "" && f.Bodies.Count == 2 && f.Bodies[1].Contains("\"max_tokens\":4096") && f.Bodies[1].Contains("web_search"), e + f.Bodies.Count);
        f.Clear(); f.Reply = (n, s) => no(s); e = Ask(c, new[] { old, Q("追") }); Is("真装不下：说清楚", f.Bodies.Count == 2 && e.Contains("聊得太长，模型"), f.Bodies.Count + e);
        f.Reply = (n, s) => Fake.Events(s, Fake.Over("refusal")); Is("不肯回答", Ask(c, Q("a")).Contains("没让它回答")); f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), "{\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"busy " + KEY + "\"}}"); e = Ask(c, Q("a")); Is("中途报错，不露 Key", e.Contains("中途出错") && e.Contains("busy") && !e.Contains(KEY), e);
        f.Reply = (n, s) => { Fake.Head(s, "401 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + KEY + "\"}}"); }; e = Ask(c, Q("a")); Is("Key 不对", e.Contains("不认这个 Key") && !e.Contains(KEY), e);
        f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{}"); }; e = Ask(c, Q("a", 1)); Is("看不了图的模型", e.Contains("可能看不了图") && f.Bodies.Count == 3 && f.Bodies[2].Contains("\"max_tokens\":4096"), e + f.Bodies.Count);
        f.Reply = (n, s) => { Fake.Head(s, "200 OK", "application/json"); Fake.Raw(s, "{\"type\":\"message\",\"content\":[{\"type\":\"text\",\"text\":\"一次给完\"}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":10,\"output_tokens\":5}}"); }; t = Q("a"); e = Ask(c, t); Is("一次给完的也行", e == "" && t.Answer == "一次给完" && t.In == 10, e);
        f.Clear(); f.Reply = full; var own = new Client(set) { Who = u => "deepseek" }; t = Q("a"); Ask(own, t); Is("DeepSeek：打开思考，用它自己的搜索，按它的价算钱", f.Bodies[0].Contains("\"thinking\":{\"type\":\"enabled\"}") && f.Bodies[0].Contains("{\"type\":\"deepseek_web_search\",\"name\":\"deepseek_web_search\"}") && !f.Bodies[0].Contains("web_search_20250305") && own.Cost(t).StartsWith("本次约 ¥"), own.Cost(t));
        f.Clear(); var off = Q("追"); off.Level = "off"; Ask(own, new[] { t, off }); Is("DeepSeek：关掉思考", f.Bodies[0].Contains("\"thinking\":{\"type\":\"disabled\"}") && !f.Bodies[0].Contains("SIG")); f.Clear(); Ask(c, Q("a")); Is("别家不带思考开关", !f.Bodies[0].Contains("\"thinking\""));
        Func<string, string> at = u => new Messages(false).To(u, "m").AbsoluteUri; Is("地址补全", at("https://api.deepseek.com/anthropic") == "https://api.deepseek.com/anthropic/v1/messages" && at("https://a.com/v1/") == "https://a.com/v1/messages" && at("https://a.com/v1/messages") == "https://a.com/v1/messages");
    }

    static void Purse() {
        var f = new Fake(); var set = new Settings { Now = { Url = f.Url, Model = "m" } }; set.Now.SetKey(KEY); var c = new Client(set); Func<Dictionary<string, double>> left = () => Task.Run(() => c.Left()).Result; string tip;
        Is("不认识的接口不查余额", left() == null && f.Gets.Count == 0); c.Purse = u => new Uri(new Uri(f.Url), "/user/balance");
        f.Purse = "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"1110.50\",\"granted_balance\":\"10.00\",\"topped_up_balance\":\"1100.50\"}]}"; var m = left();
        Is("DeepSeek 余额", m != null && m["CNY"] == 1110.5 && f.Gets[0].StartsWith("GET /user/balance ") && f.Gets[0].Contains("Authorization: Bearer " + KEY)); Is("同一种货币：原数", Money.Say(m, "CNY", out tip) == "账户还剩 ¥1,110.50" && tip == null); Is("另一种货币：写约，能看原数", Money.Say(m, "USD", out tip) == "账户还剩约 $166.58" && tip == "账户里实际是 ¥1,110.50", Money.Say(m, "USD", out tip) + tip);
        f.Purse = "{\"balance_infos\":[{\"currency\":\"USD\",\"total_balance\":\"3.00\"},{\"currency\":\"CNY\",\"total_balance\":\"0.00\"}]}"; Is("空着的那种货币不影响", Money.Say(left(), "USD", out tip) == "账户还剩 $3.00" && tip == null && Money.Say(left(), "CNY", out tip) == "账户还剩约 ¥20.00", Money.Say(left(), "CNY", out tip));
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); var kimi = js.DeserializeObject("{\"code\":0,\"data\":{\"available_balance\":49.58894,\"voucher_balance\":46.58893,\"cash_balance\":3.00001},\"status\":true}"); Is("Kimi：国内站人民币，国际站美元", Money.Read(new Uri("https://api.moonshot.cn/x"), kimi)["CNY"] == 49.58894 && Money.Read(new Uri("https://api.moonshot.ai/x"), kimi)["USD"] == 49.58894); 
        var flow = js.DeserializeObject("{\"code\":20000,\"message\":\"OK\",\"status\":true,\"data\":{\"id\":\"userid\",\"balance\":\"0.88\",\"status\":\"normal\",\"chargeBalance\":\"88.00\",\"totalBalance\":\"88.88\"}}"); Is("硅基流动：算总数，国内站人民币，国际站美元", Money.Read(new Uri("https://api.siliconflow.cn/x"), flow)["CNY"] == 88.88 && Money.Read(new Uri("https://api.siliconflow.com/x"), flow)["USD"] == 88.88);
        Is("欠费是负数", Money.Say(new Dictionary<string, double> { { "CNY", -1.5 } }, "CNY", out tip) == "账户还剩 -¥1.50");
        foreach (string bad in new[] { "", "nonsense", "{}", "[]", "{\"balance_infos\":[]}", "{\"code\":30014,\"data\":null,\"message\":\"Token is invalid.\"}", "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"x\"}]}" }) { f.Purse = bad; Is("看不懂就不显示：" + bad, left() == null); } f.PurseCode = "401 X"; f.Purse = "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"1\"}]}"; Is("被拒绝就不显示", left() == null);
        Func<string, bool, string> where = (u, a) => { var w = Money.Where(Wire.Check(u)); return w == null ? "" : w.AbsoluteUri; }; Is("两种格式都查 DeepSeek 官方", where("https://api.deepseek.com", false) == "https://api.deepseek.com/user/balance" && where("https://api.deepseek.com/anthropic", true) == "https://api.deepseek.com/user/balance"); Is("Kimi 按网站查", where("https://api.moonshot.cn/v1", false) == "https://api.moonshot.cn/v1/users/me/balance" && where("https://api.moonshot.ai/anthropic", true) == "https://api.moonshot.ai/v1/users/me/balance"); Is("硅基流动按网站查", where("https://api.siliconflow.cn/v1", false) == "https://api.siliconflow.cn/v1/user/info" && where("https://api.siliconflow.com/v1", false) == "https://api.siliconflow.com/v1/user/info");
        Is("Key 不发给别家：OpenAI、Anthropic、中转站、长得像的都不查", new[] { "https://api.openai.com/v1", "https://api.anthropic.com", "https://relay.example.com/v1", "https://api.deepseek.com.example.com", "https://api.siliconflow.cn.example.com", "https://example.com/api.deepseek.com" }.All(u => where(u, false) == ""));
    }

    static List<PointF> Ring(float x, float y, float rx, float ry) { return Enumerable.Range(0, 40).Select(i => new PointF(x + rx * (float)Math.Cos(i * .155), y + ry * (float)Math.Sin(i * .155))).ToList(); }
    static List<PointF> Line(float x, float y, float x2, float y2) { return Enumerable.Range(0, 20).Select(i => new PointF(x + (x2 - x) * i / 19, y + (y2 - y) * i / 19)).ToList(); }
    static Bitmap Load(string data) { return new Bitmap(new MemoryStream(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1)))); }
    static void Pics(Bitmap shot) {
        var size = new System.Drawing.Size(1920, 1080); Is("点一下不算画", Marks.Tiny(Line(5, 5, 7, 7)) && !Marks.Tiny(Line(5, 5, 60, 7))); Is("从哪个角拖都一样", Marks.Box(new PointF(300, 200), new PointF(100, 50), size) == new Rectangle(100, 50, 200, 150) && Marks.Box(new PointF(100, 200), new PointF(300, 50), size) == new Rectangle(100, 50, 200, 150));
        var r = Marks.Box(new PointF(1800, 1000), new PointF(5000, 5000), size); Is("贴边不越界", r == new Rectangle(1800, 1000, 120, 80), r); Is("太小不算框", Marks.Small(new Rectangle(0, 0, 200, 5)) && !Marks.Small(new Rectangle(0, 0, 20, 20)));
        Func<Bitmap, bool> inked = b => { for (int x = 0; x < b.Width; x++) for (int y = 0; y < b.Height; y++) { var q = b.GetPixel(x, y); if (q.R > 240 && Math.Abs(q.G - 92) < 12 && Math.Abs(q.B - 53) < 12) return true; } return false; }; var box = new Rectangle(240, 200, 320, 200); var none = new List<IList<PointF>>();
        var marks = new List<IList<PointF>> { Ring(400, 300, 120, 60) }; Is("没框也没带整屏：不发图", Pictures.Build(shot, null, none, false).Count == 0); var cut = Pictures.Build(shot, null, marks, true); Is("只带整屏：加上切开的小块", cut.Count == 1 + Pictures.Tiles(shot.Size).Count && cut.Count == 7, cut.Count); using (var over = Load(cut[0])) using (var tile = Load(cut[1])) Is("整屏缩小，小块放大，圈的线都在", over.Width == 1300 && tile.Width == 1300 && inked(tile), over.Size + " " + tile.Size);
        foreach (var z in new[] { new System.Drawing.Size(1920, 1080), new System.Drawing.Size(2560, 1440), new System.Drawing.Size(3840, 2160), new System.Drawing.Size(5120, 1440), new System.Drawing.Size(1080, 1920), new System.Drawing.Size(2560, 1600) }) { var t = Pictures.Tiles(z); bool full = true; for (int y = 0; y < z.Height; y += 7) for (int x = 0; x < z.Width; x += 7) if (!t.Any(q => q.Contains(x, y))) full = false; Is("切块盖满屏幕 " + z.Width + "×" + z.Height, full && t.Count > 1 && t.Count <= 6 && t.All(q => new Rectangle(System.Drawing.Point.Empty, z).Contains(q)), t.Count); } Is("小屏幕不切", Pictures.Tiles(new System.Drawing.Size(1280, 800)).Count == 0); var a = Pictures.Build(shot, box, marks, true); var c = Pictures.Build(shot, box, marks, false); Is("框了：只发框里的；带整屏就是两张", c.Count == 1 && a.Count == 2);
        using (var whole = Load(a[0])) using (var crop = Load(c[0])) using (var clean = Load(Pictures.Build(shot, box, none, false)[0])) { Is("整屏大小", whole.Width == Math.Min(2560, shot.Width), whole.Width); Is("小块放大了", crop.Width == 640 && crop.Height == 400, crop.Size); Is("圈的线跟着框里的图一起发", inked(crop)); Is("没圈就是干净的图", !inked(clean)); var p = whole.GetPixel(520, 300); Is("整屏上有圈的线", p.R > 230 && p.G < 130, p); }
        var near = Marks.Around(marks, size); Is("整屏上圈的地方会单独放大，留点边", near != null && near.Value.Left == 240 && near.Value.Right >= 559 && near.Value.Right <= 561 && near.Value.Top > 190 && near.Value.Top < 205, near); Is("没圈、或者圈了大半个屏幕，就不用另外放大", Marks.Around(none, size) == null && Marks.Around(new List<IList<PointF>> { Ring(960, 540, 900, 500) }, size) == null);
        using (var flat = new Bitmap(800, 600)) Is("纯色画面认得出", Shot.Blank(flat)); Is("正常画面不误判", !Shot.Blank(shot)); File.WriteAllBytes(Path.Combine(dir, "number.png"), Convert.FromBase64String(Pictures.Number("4827").Split(',')[1]));
    }

    static IEnumerable<DependencyObject> Under(DependencyObject d) { foreach (var x in LogicalTreeHelper.GetChildren(d).OfType<DependencyObject>()) { yield return x; foreach (var y in Under(x)) yield return y; } }
    static Button Key1(DependencyObject d, string say) { return Under(d).OfType<Button>().First(b => (b.Content as string) == say); }
    static void Click(Button b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }

    static void Store(Bitmap shot) {
        Past.Where = Path.Combine(dir, "history-test"); if (Directory.Exists(Past.Where)) Directory.Delete(Past.Where, true); Is("没有记录时是空的", Past.Load().Count == 0);
        var small = Pictures.Small(shot, new Rectangle(240, 200, 320, 200), new List<IList<PointF>> { Ring(400, 300, 120, 60) }); Is("没框就不存图", Pictures.Small(shot, null, new List<IList<PointF>>()).Count == 0); using (var b = Load(small[0])) Is("只存框住的小图", small.Count == 1 && b.Width <= 640 && b.Width < shot.Width / 2, b.Size);
        var t = Q("机密问题", 1); t.Add("机密答案"); t.Sources.Add(new Source { Title = "网页", Url = "https://example.com/1" }); t.Words.Add("词"); t.Opened = 2; t.Note = "注"; t.Thought = "思考过程"; var r = new Record { When = DateTime.UtcNow.Ticks, Pictures = small, Turns = new List<Said> { Said.Of(t) } };
        Is("存下来", Past.Save(r) && Directory.GetFiles(Past.Where).Length == 1); var raw = File.ReadAllBytes(Directory.GetFiles(Past.Where)[0]); string text = Encoding.UTF8.GetString(raw); Is("文件是加密的", !text.Contains("机密") && !text.Contains("example.com") && !text.Contains("Question") && !text.Contains("base64"));
        var back = Past.Load(); var u = back[0].Talk()[0]; Is("读回来一样", back.Count == 1 && back[0].Id == r.Id && u.Question == "机密问题" && u.Answer == "机密答案" && u.Note == "注" && u.Sources[0].Url == "https://example.com/1" && u.Looked == t.Looked && back[0].Pictures[0] == small[0]); Is("整个屏幕和思考过程都没存", u.Lost && u.Pictures.Count == 0 && u.Thought == "");
        r.Turns.Add(new Said { Question = "追问", Answer = "再答" }); Past.Save(r); back = Past.Load(); Is("追问存在同一条里", back.Count == 1 && back[0].Turns.Count == 2 && !back[0].Talk()[1].Lost);
        File.WriteAllText(Path.Combine(Past.Where, "bad.dat"), "xx"); Is("坏文件跳过", Past.Load().Count == 1); File.Delete(Path.Combine(Past.Where, "bad.dat"));
        var w = Stopwatch.StartNew(); for (int i = 0; i < 205; i++) Past.Save(new Record { When = DateTime.UtcNow.Ticks, Pictures = small, Turns = new List<Said> { new Said { Question = "第 " + i, Answer = "答" } } }); long save = w.ElapsedMilliseconds; w.Restart(); back = Past.Load(); log.WriteLine("     存 205 条 " + save + " 毫秒，读 " + w.ElapsedMilliseconds + " 毫秒，每条 " + raw.Length / 1024 + " KB");
        Is("最多留 200 条，丢最旧的", back.Count == 200 && back[0].Turns[0].Question == "第 204" && back[199].Turns[0].Question == "第 5", back.Count + back[0].Turns[0].Question);
        Is("删一条", Past.Delete(back[3]) && Past.Load().Count == 199 && Past.Load().All(x => x.Id != back[3].Id)); Is("全部清空", Past.Delete(null) && Directory.GetFiles(Past.Where).Length == 0);
        string keep = Past.Where; Past.Where = Path.Combine(dir, "result.txt"); Is("存不了时不出错", !Past.Save(new Record())); Past.Where = keep;
        var plain = Said.Of(Q("单纯提问")); Is("单纯提问的，找回来不说有图", !plain.Seen && !new Record { Turns = new List<Said> { plain } }.Talk()[0].Lost && new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Said>("{\"Question\":\"旧的\"}").Seen);
        var now = new DateTime(2026, 12, 23, 15, 0, 0); Is("时间写法", Past.Day(now.AddHours(-1), now) == "今天 14:00" && Past.Day(now.AddDays(-1), now) == "昨天 15:00" && Past.Day(now.AddDays(-9), now) == "12月14日 15:00" && Past.Day(now.AddYears(-1), now).StartsWith("2025年"));

        var v = new PastView(); Record open = null, gone = null; int wiped = 0, backs = 0; v.Open += x => open = x; v.Gone += x => { gone = x; if (x == null) wiped++; }; v.Back += () => backs++; Draw(new Border { Child = Sheet.Frame(v), Width = 544, Height = 684 }, 580, 700, "past-empty");
        var many = new List<Record> { r, new Record { When = now.Ticks, Turns = new List<Said> { new Said { Question = "这个报错怎么解决？一个特别特别特别特别特别特别特别特别特别特别特别特别长的问题", Answer = "答" } } }, new Record { When = now.AddDays(-20).Ticks, Pictures = small, Turns = new List<Said> { new Said { Question = "总结", Answer = "答" } } } };
        many[0].Busy = true; v.Fill(many, true); Is("还在回答的写明白", Texts(v).Any(x => x.StartsWith("正在回答…"))); Draw(new Border { Child = Sheet.Frame(Free(v)), Width = 544, Height = 684 }, 580, 700, "past-busy"); many[0].Busy = false; v.Fill(many, true); Is("列出三条", v.Count == 3 && !Texts(v).Any(x => x.StartsWith("正在回答…"))); Draw(new Border { Child = Sheet.Frame(Free(v)), Width = 544, Height = 684 }, 580, 700, "past"); Click(Under(v).OfType<Button>().First(b => b.Content is DockPanel)); Is("点一条就打开", open == r); open = null;
        var del = Under(v).OfType<Button>().Where(b => (b.Content as string) == "×").ElementAt(1); Click(del); Is("删之前先问一下", gone == null && (string)del.Content == "删掉？" && v.Count == 3, del.Content); Click(del); Is("再点才删", gone == r && v.Count == 2); Is("点删除不会把它打开", open == null);
        var clear = Key1(v, "全部清空"); Click(clear); Is("清空前先问一下", wiped == 0 && (string)clear.Content == "真的全部清空？"); clear.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.MouseLeaveEvent }); Is("移开就当没点过", (string)clear.Content == "全部清空"); Click(clear); Click(clear); Is("再点才清空", wiped == 1); Click(Key1(v, "‹ 返回")); Is("能返回", backs == 1);
        var a = new AnswerView(new Settings()); a.Load(r.Talk()); Is("旧对话打开了，说明看不到图", a.Last.Answer == "再答" && a.Hint.Contains("看不到当时的图") && !a.Busy); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "past-open"); a.Reset(); var ask1 = Q("新的"); a.Begin(ask1, null); Is("新问题带了图：提示记得图", a.Hint.Contains("刚才那张图")); a.Reset(); a.Begin(new Turn { Question = "聊天" }, null); Is("单纯提问：提示里不提图", a.Hint == "接着问，我听着呢", a.Hint);
    }

    /// 用假时钟演剧情。记下每次换到哪个动作
    class Play {
        public readonly Story S; public long T = 1000; public double Away, Hour = 15; public readonly List<string> Seen = new List<string>(); public readonly List<string> Jumps = new List<string>(); public readonly Dictionary<string, long> Spent = new Dictionary<string, long>(); string was;
        public Play(int seed) { S = new Story(seed); S.Step(T, 0, Hour); S.Enter(); }
        public Play Run(double seconds) {
            for (long end = T + (long)(seconds * 1000); T < end; T += 30) { S.Step(T, Away, Hour); string c = S.Clip; if (c != was) { if (was != null && (Story.PoseOf(was) == Pose.Lie && c != "doze_off" && c != "picked_up" || Story.PoseOf(c) == Pose.Lie && was != "doze_off")) Jumps.Add(was + ">" + c); Seen.Add(c); was = c; } long n; Spent.TryGetValue(c, out n); Spent[c] = n + 30; } return this;
        }
        public string Path { get { return string.Join(" ", Seen); } } public Play Clear() { Seen.Clear(); was = null; return this; }
    }
    static void Tale() {
        var p = new Play(1); p.Run(8); Is("刚打开：挥手，再看书", p.Path == "wave_hello stand_read", p.Path);
        p.Clear().Run(3600); Is("没事时：站着看书、坐下看书、写笔记、想一想都有", new[] { "stand_read", "sit_read", "write", "think" }.All(p.Seen.Contains), p.Path); Is("默认不走，也不睡", !p.Seen.Contains("walk_right") && !p.Seen.Contains("sleep")); Is("大部分时间安静看书", p.Spent["stand_read"] + p.Spent["sit_read"] > 3600 * 1000 * 0.6, p.Spent["stand_read"] + p.Spent["sit_read"]);
        log.WriteLine("     一小时里：" + string.Join("，", p.Spent.OrderByDescending(x => x.Value).Select(x => x.Key + " " + x.Value / 1000 + " 秒")) + "；换动作 " + p.Seen.Count + " 次"); p.Run(1800); Is("一个多小时里喝过茶", p.Seen.Contains("drink_tea")); Is("很久没理她：会偷瞄", p.Seen.Contains("peek_book"));
        foreach (var way in new[] { new[] { Doing.Think, Doing.Write }, new[] { Doing.Think, Doing.Look, Doing.Write } }) { p = new Play(2); p.Run(30).Clear(); foreach (var d in way) { p.S.Do(d); p.Run(6); } p.S.End(true); p.Run(4); log.WriteLine("     提问：" + p.Path); Is("提问：想，写，答完跳一下，回去看书", p.Seen.First() == "think" && p.Path.EndsWith("think write jump stand_read"), p.Path); }
        p = new Play(3); p.Run(30); p.S.Do(Doing.Think); p.Run(3); p.S.End(false); p.Clear().Run(6); Is("出错：举书挡脸", p.Path.EndsWith("peek_book stand_read"), p.Path); p.S.Do(Doing.Think); p.Run(3); p.S.End(null); p.Clear().Run(5); Is("叫停：直接回去看书", p.Path.EndsWith("stand_read") && !p.Seen.Contains("jump"), p.Path); p.S.End(true); p.Clear().Run(3); Is("没在忙时不会乱跳", !p.Seen.Contains("jump"));
        p = new Play(4); p.Run(60).Clear(); p.Away = Story.Gone; p.Run(60); log.WriteLine("     人走了：" + p.Path); Is("电脑没人动：坐着打瞌睡，再趴下", p.Path.EndsWith("doze_off sleep") && p.S.Asleep, p.Path); p.Clear().Run(600); Is("一直睡", p.Path == "sleep", p.Path); p.Away = 0; p.Clear().Run(8); Is("人回来：惊醒，挥手，看书", p.Path == "doze_off wave_hello stand_read", p.Path);
        p = new Play(5) { Hour = 23 }; p.Run(100); Is("夜里刚打开先不睡", !p.S.Asleep); p.Run(200); Is("夜里没人理就睡，哪怕电脑在用", p.S.Clip == "sleep"); p.S.Do(Doing.Think); p.Clear().Run(2); Is("夜里提问：惊醒了就去想", p.Path == "doze_off think", p.Path); p.S.End(true); p.Run(300); Is("答完又睡了", p.S.Clip == "sleep"); p.S.Near(); p.Clear().Run(5); Is("鼠标停在身上：轻轻醒", p.Path == "doze_off sit_read", p.Path); p.Run(300); p.Hour = 7; p.Clear().Run(4); Is("天亮了自己醒", p.Seen[0] == "doze_off" && !p.S.Asleep, p.Path);
        p = new Play(6); p.Run(20); p.S.Nap(); p.Run(15); Is("手动哄睡", p.S.Clip == "sleep" && p.S.Asleep, p.S.Clip); p.S.Near(); p.Run(900); Is("手动哄睡的，路过不吵醒", p.S.Clip == "sleep"); p.S.Nap(); p.Clear().Run(4); Is("再点叫醒", p.Seen[0] == "doze_off" && !p.S.Asleep, p.Path); p.S.Nap(); p.S.Nap(); p.Clear().Run(5); Is("还没睡着就叫醒，不演惊醒", !p.Seen.Contains("doze_off") && !p.S.Asleep, p.Path);
        p = new Play(7); p.Run(60).Clear(); p.S.Rub(); p.Run(1); p.S.Rub(); p.Run(6); Is("摸头：开心一下就好，不重来", p.Seen.Count(x => x == "pet_happy") == 1 && p.Seen[0] == "pet_happy", p.Path); for (int i = 0; i < 4; i++) { p.S.Rub(); p.Run(4); } Is("一直摸：害羞", p.Seen.Contains("peek_book"), p.Path); p.Run(60); for (int i = 0; i < 3; i++) p.S.Poke(); p.S.Enter(); p.Clear().Run(6); Is("连着点又不问：害羞", p.Seen[0] == "peek_book", p.Path); p.S.Poke(); p.S.Enter(); p.Clear().Run(2); Is("平常点一下不会", p.Path == "stand_read", p.Path);
        p.S.Hold(); p.Clear().Run(5); Is("拎着就一直晃", p.Path == "picked_up", p.Path); p.S.Do(Doing.Think); p.Run(1); Is("拎着时先不管别的", p.Path == "picked_up", p.Path); p.S.Drop(); p.Clear().Run(3); Is("松手落地，再接着想", p.Path == "jump think", p.Path); p.S.End(null);
        p.Run(120).Clear(); p.S.Hello(); p.Run(5); Is("电脑睡醒：挥手", p.Seen[0] == "wave_hello" || p.Seen[1] == "wave_hello", p.Path); p.S.Hello(); p.Clear().Run(5); Is("刚挥过就不再挥", !p.Seen.Contains("wave_hello"), p.Path);
        p = new Play(8); double x0 = 0, far = 0; int ways = 0; p.S.Roam = true; p.S.Room = d => 300 - d * x0; for (int i = 0; i < 60000; i++) { p.Run(0.03); if (p.S.Way != 0) { x0 += p.S.Way * Story.Speed * 0.03; ways |= p.S.Way > 0 ? 1 : 2; } far = Math.Max(far, Math.Abs(x0)); } Is("打开走动：左右都走，不走远", p.Seen.Contains("walk_right") && ways == 3 && far < 310, far + " " + ways); Until2(p, () => p.S.Way != 0); p.S.Halt(); p.Run(0.1); Is("鼠标靠近就站住", p.S.Way == 0); p.S.Room = d => 0; p.Clear().Run(900); Is("没地方就不走", !p.Seen.Contains("walk_right"));
        var late = new List<string>();
        for (int i = 0; i < 40; i++) { // 开一会儿再关：一半等它走起来才关，一半随便什么时候关
            var q = new Play(300 + i);
            q.S.Room = d => 200;
            q.S.Roam = true;
            if (i % 2 == 0) Until2(q, () => q.S.Way != 0); else q.Run(i * 3);
            q.S.Roam = false;
            q.S.Halt();
            q.Run(0.1);
            q.Clear().Run(600);
            if (q.Seen.Contains("walk_right")) late.Add((300 + i).ToString());
        }
        Is("关掉走动：之前排好的也不走了", late.Count == 0, late.Count + " 次又走了：" + string.Join(" ", late));
        var odd = new List<string>(); for (int seed = 0; seed < 40; seed++) { var q = new Play(seed + 100) { Hour = seed % 3 == 0 ? 23 : 12 }; q.S.Roam = seed % 2 == 0; q.S.Room = d => 200; var dice = new Random(seed); for (int i = 0; i < 300; i++) { switch (dice.Next(14)) { case 0: q.S.Rub(); break; case 1: q.S.Hold(); break; case 2: q.S.Drop(); break; case 3: q.S.Do(Doing.Think); break; case 4: q.S.Do(Doing.Write); break; case 5: q.S.End(true); break; case 6: q.S.End(false); break; case 7: q.S.Nap(); break; case 8: q.S.Near(); break; case 9: q.Away = q.Away > 0 ? 0 : Story.Gone; break; case 10: q.S.Hello(); break; case 11: q.S.Poke(); break; case 12: q.S.Halt(); break; case 13: q.S.Do(Doing.Look); break; } q.Run(dice.Next(1, 25)); } odd.AddRange(q.Jumps); } Is("随便折腾一万多次：没有趴着突然站起来的", odd.Count == 0, odd.Count + " " + string.Join(" ", odd.Distinct()));
        Is("进度对得上动作", Chat.Now("正在想…") == Doing.Think && Chat.Now("正在看…") == Doing.Think && Chat.Now("正在写…") == Doing.Write && Chat.Now("正在上网查：天气") == Doing.Look && Chat.Now("正在看网页：a.com") == Doing.Look && Chat.Now("正在用图搜…") == Doing.Look);
        var got = typeof(Pet).Assembly.GetManifestResourceNames().Where(x => x.StartsWith("pet/")).ToList(); if (got.Count > 0) Is("动作图一张不少", got.Count == 60 && Story.Clips.All(c => Enumerable.Range(1, c.Value).All(i => got.Contains("pet/" + c.Key + "_" + i + ".png"))), got.Count); else log.WriteLine("     没有动作图，用替代图");
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr a, IntPtr b);
    static void Until2(Play p, Func<bool> ok) { for (int i = 0; i < 100000 && !ok(); i++) p.Run(0.03); }
    static void Figure() {
        var p = new Pet(1) { Left = 100, Top = 100, Away = () => 0, Hour = () => 12 }; int tap = 0, drop = 0; p.Tapped += () => tap++; p.Dropped += () => drop++; Func<double, double, System.Windows.Point> at = (x, y) => new System.Windows.Point(x, y); long t = 1000; Action<int> run = ms => { for (long end = t + ms; t < end; t += 25) p.Step(t); }; run(100);
        p.Press(at(10, 10)); run(50); p.Release(at(12, 11)); Is("点一下，手抖一点也算", tap == 1 && drop == 0 && p.Left == 100);
        p.Press(at(10, 10)); p.Drag(at(60, 40)); run(500); Is("拖着时是拎起来的样子", p.Life.Clip == "picked_up", p.Life.Clip); p.Release(at(60, 40)); Is("拖动不算点", drop == 1 && tap == 1 && p.Left == 150 && p.Top == 130, tap + " " + p.Left); run(100); Is("松手后落地", p.Life.Clip == "jump", p.Life.Clip);
        run(3000); p.Wake(); long far = 1000000; for (int i = 0; i < 20; i++) p.Step(far + i * 100); Is("闲着变淡", Math.Abs(p.Shade - Pet.Faint) < 0.01, p.Shade); p.Wake(); Is("碰到就变清楚", p.Shade == 1); t = far + 3000;
        Action<double, int> sweep = (y, n) => { for (int i = 0; i < n; i++) for (int x = 0; x <= 40; x += 8) { p.Rub(at(i % 2 == 0 ? 30 + x : 70 - x, y), t); t += 15; } }; sweep(20, 1); run(50); Is("鼠标路过不算摸头", p.Life.Clip != "pet_happy"); t += 2000; sweep(90, 6); run(50); Is("扫脚不算", p.Life.Clip != "pet_happy"); t += 2000; sweep(20, 5); run(50); Is("在头上来回扫：摸头", p.Life.Clip == "pet_happy" && p.Shade == 1, p.Life.Clip);
        run(6000); p.Life.Do(Doing.Write); double low = 1; for (int i = 0; i < 60; i++) { run(25); low = Math.Min(low, p.Squash); } Is("换姿势时蹲一下，之后恢复", low < 0.9 && p.Squash == 1, low + " " + p.Squash); p.Life.End(null);
        p.Put(at(500, 300)); p.Area = () => new Rect(0, 0, 1920, 1040); p.Life.Roam = true; double min = 500, max = 500, step = 0; for (int i = 0; i < 40000; i++) { double was = p.Left; run(25); step = Math.Max(step, Math.Abs(p.Left - was)); min = Math.Min(min, p.Left); max = Math.Max(max, p.Left); } Is("散步：在附近，走得平滑，上下不动", max - min > 60 && min >= 500 - Pet.Far && max <= 500 + Pet.Far && step < 3 && p.Top == 300, min + "~" + max + " 一步 " + step);
        p.Put(at(1920 - Pet.Side, 300)); for (int i = 0; i < 40000; i++) { run(25); max = Math.Max(max, p.Left); } Is("散步不出屏幕", max <= 1920 - Pet.Side + 0.01, max); p.Life.Roam = false;
        var two = new[] { new Rect(0, 0, 1920, 1040), new Rect(1920, 0, 1280, 1000) }; Func<double, double, System.Windows.Point> fit = (x, y) => Pet.Fit(new Rect(x, y, 68, 84), two);
        Is("不出屏幕", fit(-50, 5000) == at(0, 956) && fit(500, 300) == at(500, 300)); Is("副屏也能放", fit(2500, 300) == at(2500, 300) && fit(9000, 300) == at(3132, 300)); Sizes(); Film();
    }
    static void Sizes() {
        var land = new Rect(0, 0, 1920, 1040); var p = new Pet(1) { Away = () => 0, Hour = () => 12, Keep = r => Pet.Fit(r, new[] { land }), Area = () => land }; int saved = 0; p.Sized += () => saved++; long t = 1000; Action<int> run = ms => { for (long end = t + ms; t < end; t += 25) p.Step(t); }; run(100);
        Func<double> x = () => p.Left + p.Width / 2, y = () => p.Top + p.Height * Pet.Foot; p.Put(new System.Windows.Point(500, 300)); double x0 = x(), y0 = y(); Func<bool> still = () => Math.Abs(x() - x0) < 0.01 && Math.Abs(y() - y0) < 0.01;
        p.Wheel(false, 120); Is("没按 Ctrl 滚轮不理", p.Zoom == 1 && p.Width == Pet.Side); p.Wheel(true, 120); Is("Ctrl 滚一格大一成，脚不动", p.Zoom == 1.1 && Math.Abs(p.Width - Pet.Side * 1.1) < 0.01 && still(), p.Zoom + " " + p.Width); Is("还在滚就先不存", saved == 0); run(600); Is("停下来存一次", saved == 1, saved);
        for (int i = 0; i < 30; i++) p.Wheel(true, 120); Is("最大两倍，脚不动", p.Zoom == Pet.Large && p.Height == Pet.Side * 2 && still(), p.Zoom); for (int i = 0; i < 40; i++) p.Wheel(true, -120); Is("最小七成，脚不动", p.Zoom == Pet.Small && still(), p.Zoom); for (int i = 0; i < 3; i++) p.Wheel(true, 120); Is("能正好滚回原来大小", p.Zoom == 1, p.Zoom); for (int i = 0; i < 40; i++) p.Wheel(true, 3); Is("触摸板一点点滚也算", p.Zoom == 1.1, p.Zoom); p.Resize(1); run(600); Is("恢复原来大小", p.Zoom == 1 && p.Width == Pet.Side && still());
        p.Put(new System.Windows.Point(1920 - Pet.Side, 1040 - Pet.Side)); p.Resize(2); Is("在角落变大：不出屏幕", p.Left + p.Width <= 1920.01 && p.Top + p.Height <= 1040.01, p.Left + "," + p.Top); run(600); p.Resize(1); Is("变回来还站在原处", Math.Abs(p.Left - (1920 - Pet.Side)) < 0.01 && Math.Abs(p.Top - (1040 - Pet.Side)) < 0.01, p.Left + "," + p.Top);
        p.Press(new System.Windows.Point(0, 0)); p.Wheel(true, 120); Is("按着的时候不变大小", p.Zoom == 1); p.Release(new System.Windows.Point(0, 0)); run(3000);
        p.Put(new System.Windows.Point(800, 300)); p.Resize(2); run(600); p.Life.Roam = true; double nest = p.Nest, min = 9999, max = 0, step = 0; for (int i = 0; i < 40000; i++) { double was = p.Left; run(25); step = Math.Max(step, Math.Abs(p.Left - was)); min = Math.Min(min, p.Left); max = Math.Max(max, p.Left); } Is("变大了走得也快一倍，还在附近", max - min > 60 && min >= nest - Pet.Far - 0.01 && max <= nest + Pet.Far + 0.01 && step > Story.Speed * 0.04 && step < 6, min + "~" + max + " 一步 " + step);
        Is("存坏了的大小也能用", new Pet(1, double.NaN).Zoom == 1 && new Pet(1, 0).Zoom == 1 && new Pet(1, 99).Zoom == 2 && new Pet(1, 0.1).Zoom == 0.7);
        var line = new StackPanel { Orientation = Orientation.Horizontal, Background = Look.B(0xFFB8BEC8) }; foreach (double z in new[] { 0.7, 1, 1.5, 2 }) foreach (bool nap in new[] { false, true }) { // 并排画出来，看清不清楚、脚齐不齐
            var q = new Pet(1) { Away = () => 0, Hour = () => 12 }; long k = 1000; for (int i = 0; i < 80; i++) q.Step(k += 25); q.Resize(z); if (nap) q.Life.Nap(); for (int i = 0; i < 400; i++) q.Step(k += 25); int n = (int)Math.Ceiling(Pet.Side * z); var g = (Grid)q.Content; g.Width = g.Height = n; q.Content = null; g.Measure(new System.Windows.Size(n, n)); g.Arrange(new Rect(0, 0, n, n)); g.UpdateLayout(); var b = new RenderTargetBitmap(n, n, 96, 96, PixelFormats.Pbgra32); b.Render(g); line.Children.Add(new System.Windows.Controls.Image { Source = b, Width = n, Height = n, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 220 - n * Pet.Foot, 0, 0) });
        } Draw(line, 1140, 240, "pet-size");
    }
    /// 把几段剧情一格一格画出来，看衔接
    static void Film() {
        var all = new StackPanel { Background = Look.B(0xFFB8BEC8) }; Action<Action<Pet, Action<int>>, int, int> row = (go, n, every) => {
            var p = new Pet(1) { Away = () => 0, Hour = () => 12 }; long t = 1000; Action<int> run = ms => { for (int i = 0; i < ms / 25; i++) p.Step(t += 25); }; run(1000); go(p, run); var line = new WrapPanel { Width = 16 * Pet.Side };
            for (int i = 0; i < n; i++) { run(every); var g = (Grid)p.Content; g.Width = g.Height = Pet.Side; p.Content = null; g.Measure(new System.Windows.Size(Pet.Side, Pet.Side)); g.Arrange(new Rect(0, 0, Pet.Side, Pet.Side)); g.UpdateLayout(); var b = new RenderTargetBitmap((int)Pet.Side, (int)Pet.Side, 96, 96, PixelFormats.Pbgra32); b.Render(g); p.Content = g; line.Children.Add(new System.Windows.Controls.Image { Source = b, Width = Pet.Side, Height = Pet.Side }); } all.Children.Add(line);
        };
        row((p, run) => p.Life.Enter(), 16, 150); row((p, run) => p.Life.Do(Doing.Write), 16, 100); row((p, run) => { p.Life.Do(Doing.Write); run(3000); p.Life.End(true); }, 16, 125);
        row((p, run) => p.Life.Nap(), 32, 350); Draw(all, 16 * Pet.Side, 5 * Pet.Side, "pet");
    }
    /// 把窗口里的内容拿出来画
    static FrameworkElement Free1(Window w) { var c = (FrameworkElement)w.Content; w.Content = null; c.Width = w.Width; c.Height = w.Height; return c; }

    static void Draw(FrameworkElement v, double w, double h, string name) {
        var g = new Grid { Width = w, Height = h, Background = Look.B(0xFFB8BEC8) }; g.Children.Add(v); g.Measure(new System.Windows.Size(w, h)); g.Arrange(new Rect(0, 0, w, h)); g.UpdateLayout(); Pump(120); g.UpdateLayout();
        var t = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32); t.Render(g); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f); g.Children.Clear();
    }
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    static bool Until(Func<bool> ok, int ms) { var w = Stopwatch.StartNew(); while (!ok()) { if (w.ElapsedMilliseconds > ms) return false; Pump(30); } return true; }
    static Visibility Chips(AskView v) { return ((FrameworkElement)Key1(v, "总结").Parent).Visibility; }
    static void Click2(CheckBox b) { b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); }
    static void Frame(AskView v, double x, double y, double x2, double y2, double k) { v.Down(new System.Windows.Point(x, y)); v.Drag(new System.Windows.Point((x + x2) / 2, (y + y2) / 2)); v.Drag(new System.Windows.Point(x2, y2)); v.Up(); }
    static void Pen(AskView v, IList<PointF> s, double k) { v.Down(new System.Windows.Point(s[0].X / k, s[0].Y / k)); foreach (var p in s.Skip(1)) v.Drag(new System.Windows.Point(p.X / k, p.Y / k)); v.Up(); }

    static void Ui(Bitmap shot) {
        var set = new Settings { Now = { Url = "https://api.deepseek.com" } }; double k = shot.Width / 1280.0; string sent = null; bool left = false; var v = new AskView(shot, k, set); v.Send += q => sent = q.Text; v.Cancel += () => left = true;
        Is("没框：是单纯提问，没有小图和常用问题", !v.Sees && v.Box == null && v.Thumbs.Visibility == Visibility.Collapsed && Chips(v) == Visibility.Hidden); Draw(v, v.Width, v.Height, "ask-plain");
        v.Go(null); Is("没框又没打字：不发", sent == null); Frame(v, 10, 10, 14, 13, k); Is("点一下不算框", v.Box == null);
        Frame(v, 60, 130, 580, 300, k); Is("拖出一个框", v.Box != null && v.Sees && Chips(v) == Visibility.Visible && v.Thumbs.Children.Count == 1 && Math.Abs(v.Box.Value.Width - 520 * k) <= 2, v.Box); Draw(v, v.Width, v.Height, "ask-boxed");
        v.Go(null); Is("框完不打字直接发", sent == "解释一下", sent); sent = null; Pen(v, Ring(200 * (float)k, 210 * (float)k, 130 * (float)k, 20 * (float)k), k); Pen(v, Line(400 * (float)k, 200 * (float)k, 2000 * (float)k, 202 * (float)k), k); Is("框里画是圈重点，画出去就贴着边", v.Strokes.Count == 2 && v.Strokes[1].Max(p => p.X) < v.Box.Value.Right); v.Input.Text = "这一段是什么意思？"; Draw(v, v.Width, v.Height, "ask-marked");
        var was = v.Box; Frame(v, 900, 40, 903, 42, k); Is("在外面点一下，框和圈都还在", v.Box == was && v.Strokes.Count == 2); Is("撤销一笔", v.Undo() && v.Strokes.Count == 1 && v.Box != null); Frame(v, 700, 400, 1000, 200, k); Is("在外面重新拖：换个地方，原来的圈清掉", v.Box != was && v.Box != null && v.Strokes.Count == 0); Is("再撤销就取消框选", v.Undo() && v.Box == null && !v.Sees && !v.Undo());
        v.All.IsChecked = true; Click2(v.All); Is("点“整个屏幕”：没框也能看屏幕", v.Sees && v.Box == null && v.Thumbs.Children.Count == 1);
        Pen(v, Ring(900 * (float)k, 300 * (float)k, 90 * (float)k, 40 * (float)k), k); Is("带上整个屏幕：不用框，直接圈", v.Strokes.Count == 1 && v.Box == null && v.Part != null && v.Thumbs.Children.Count == 1, v.Strokes.Count); v.Input.Text = ""; Draw(v, v.Width, v.Height, "ask-whole"); Is("撤销后还是看整个屏幕", v.Undo() && v.Strokes.Count == 0 && v.Sees && !v.Undo());
        Pen(v, Ring(900 * (float)k, 300 * (float)k, 90 * (float)k, 40 * (float)k), k); v.All.IsChecked = false; Click2(v.All); Is("再点就不带了，圈的线一起清掉", !v.Sees && v.Strokes.Count == 0 && v.Part == null); Frame(v, 60, 130, 580, 300, k); v.All.IsChecked = true; Click2(v.All); Is("框了再点整个屏幕：框就不要了", v.Box == null && v.Sees); v.All.IsChecked = false; Click2(v.All);
        Tips.Start = 0; var h = new AskView(shot, k, set); Is("第一次打开先说能直接打字", h.Ghost.Contains("直接打字"), h.Ghost); h.Tip(true); Is("过一会儿换一句，教怎么框", h.Ghost.Contains("按住鼠标拖个框"), h.Ghost); Is("下次打开换一句开头", new AskView(shot, k, set).Ghost.Contains("拖个框")); Frame(h, 60, 130, 580, 300, k); Is("框好了：说能直接发", h.Ghost.Contains("直接按回车"), h.Ghost); h.Tip(true); Is("再教怎么圈", h.Ghost.Contains("在框里按住鼠标圈一圈"), h.Ghost); Pen(h, Ring(200 * (float)k, 210 * (float)k, 60 * (float)k, 20 * (float)k), k); Is("圈了：说收到", h.Ghost.Contains("重点收到"), h.Ghost);
        Is("能调思考才提，管不了就不提", Tips.For(false, false, false, true, true).Any(x => x.Contains("思考调低")) && !Tips.For(false, false, false, null, false).Any(x => x.Contains("思考") || x.Contains("联网"))); var every = new[] { true, false }.SelectMany(b => new[] { true, false }.SelectMany(w => new[] { true, false }.SelectMany(m => new[] { true, false }.SelectMany(o => Tips.For(b, w, m, o, o, m != o))))).Distinct().ToList(); Is("每句都放得下", every.All(x => x.Length <= 26), string.Join("|", every.Where(x => x.Length > 26))); v.Input.Text = "这一段是什么意思？";
        var low = new AskView(shot, k, set); Draw(low, low.Width, low.Height, "ask-low0"); Frame(low, 300, low.Height - 160, 900, low.Height - 60, k); Is("输入框压住框的地方时，挪到上面", low.Panel.VerticalAlignment == VerticalAlignment.Top); Draw(low, low.Width, low.Height, "ask-low"); Is("可以默认带上整个屏幕", new AskView(shot, k, new Settings { Whole = true }).Sees);
        v.Go(null); Is("发送打的字", sent == "这一段是什么意思？"); v.Go("总结"); Is("常用问题带上打的字", sent == "总结：这一段是什么意思？"); v.Input.Text = ""; v.Go("总结"); Is("常用问题一点就发", sent == "总结"); Click(Key1(v, "×")); Is("点 × 退出", left); left = false; v.Quit(); Is("退出", left);
        Is("别家接口：联网的开关是灰的", !new AskView(shot, k, new Settings { Now = { Url = "https://a.com/v1" } }).Web.IsEnabled); Is("能搜索的几家：开关能用", new[] { "https://api.deepseek.com|openai", "https://api.openai.com/v1|openai", "https://generativelanguage.googleapis.com|gemini", "https://api.anthropic.com|anthropic" }.All(x => new AskView(shot, k, new Settings { Now = { Url = x.Split('|')[0], Format = x.Split('|')[1] } }).Web.IsEnabled));

        var a = new AnswerView(set) { Cost = t => "本次约 $0.0008" }; string more = null, clip = null, open = null; int stops = 0, retries = 0; a.Ask += q => more = q.Text; a.Copied = x => clip = x; a.Open = u => open = u; a.Stop += () => stops++; a.Retry += () => retries++;
        var one = Q("w/o gating 比完整版低多少？"); a.Begin(one, null); a.Working(true, "正在上网查：gating mechanism ablation"); one.Add("完整版是 **84.6**，去掉"); a.Refresh(); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "answer-busy"); a.Input.Text = "还有呢"; a.Go(); Is("在回答时不能再问", more == null);
        one.Add("门控以后是 **79.2**，低了 5.4。\n\n## 为什么\n1. 门控负责挑出有用的部分\n2. 去掉后噪声也混进来了\n   - 尤其是长文本\n\n可以看 `model.gate`，或者[论文原文](https://example.com/p)：\n```\nx = gate(x) * x\nreturn x\n```\n**结论**：门控有用。"); one.Sources.Add(new Source { Title = "Gating mechanisms explained", Url = "https://example.com/1" }); one.Sources.Add(new Source { Title = "一篇标题特别特别特别特别特别特别特别特别特别特别特别特别特别特别特别长的文章", Url = "https://example.com/2" });
        one.Words.AddRange(new[] { "gating mechanism ablation", "gated attention accuracy drop" }); one.ByPicture = 1; one.Opened = 2;
        a.Finish(null); a.Left("账户还剩约 ¥1,032.10", "账户里实际是 $154.82"); Is("余额接在花费后面", a.Told == "本次约 $0.0008　账户还剩约 ¥1,032.10", a.Told); Is("答完了可以追问", !a.Busy); a.Go(); Is("追问发出去，输入框清空", more == "还有呢" && a.Input.Text == ""); Draw(new Border { Child = Sheet.Frame(Free(a)), Width = 544, Height = 684 }, 580, 700, "answer-done");
        var two = Q("那残差呢？"); a.Begin(two, null); a.Working(true, "正在看…"); a.Finish("连不上接口。检查一下网络和接口地址。"); Draw(new Border { Child = Sheet.Frame(Free(a)), Width = 544, Height = 684 }, 580, 700, "answer-error");
        Is("复制时去掉记号", Prose.Plain("## 标题\n**重点** 1*2*3") == "标题\n重点 1*2*3", Prose.Plain("## 标题\n**重点** 1*2*3"));
        foreach (var x in new[] { "写进了 [清单.md](file:///D:/a/清单.md)，看看|写进了 清单.md，看看", "[a (1).md](file:///D:/x/a%20(1).md)。|a (1).md。", "[b.csv](D:\\x\\b.csv) 好了|b.csv 好了", "见 [官网](https://a.com/b)|见 [官网](https://a.com/b)" })
            Is("电脑里的文件只留名字，网页地址留着：" + x.Split('|')[1], Prose.Plain(x.Split('|')[0]) == x.Split('|')[1], Prose.Plain(x.Split('|')[0]));

        var mv = new AnswerView(set); var think = Q("想一想"); think.Clear(); mv.Begin(think, null); mv.Working(true, "正在想…"); mv.Refresh(); Is("还没有思考内容时不显示", !mv.Minds); string lots = string.Join("\n", Enumerable.Range(1, 30).Select(x => "第 " + x + " 步：先看表头，再比两行的数字。")); think.Mull(lots); mv.Refresh(); Is("想的时候展开", mv.Flow == lots && mv.Head == "思考过程　▾", mv.Head); Draw(new Border { Child = Sheet.Frame(mv), Width = 544, Height = 684 }, 580, 700, "think-live");
        Thread.Sleep(1100); think.Add("去掉门控后低了 **5.4**。"); mv.Refresh(); Is("开始回答就收起，写想了多久", mv.Flow == null && mv.Minds && mv.Head == "想了 1 秒　▸", mv.Head); mv.Finish(null); Draw(new Border { Child = Sheet.Frame(Free(mv)), Width = 544, Height = 684 }, 580, 700, "think-shut"); Click(mv.HeadButton); Is("点一下展开，看得到全部", mv.Flow == lots); think.Add("补一句"); mv.Refresh(); Is("自己展开的不会再收", mv.Flow != null); Draw(new Border { Child = Sheet.Frame(Free(mv)), Width = 544, Height = 684 }, 580, 700, "think-open"); Click(mv.HeadButton); Is("再点收起", mv.Flow == null);
        var early = Q("停"); early.Clear(); mv.Begin(early, null); mv.Working(true, ""); early.Mull("想到一半"); mv.Refresh(); Click(mv.HeadButton); mv.Refresh(); Is("想的时候也能自己收起", mv.Flow == null && mv.Minds); early.Note = "停下了。"; mv.Finish(null); Is("没想完就停：不写时间", mv.Head == "思考过程　▸", mv.Head); mv.Wipe(); Is("再试一次时清掉旧的思考", !mv.Minds); set.ShowThought = false; early.Mull("又想"); mv.Refresh(); Is("设置里关了就不显示", !mv.Minds); set.ShowThought = true;

        var doc = new System.Windows.Documents.FlowDocument(); Prose.Fill(doc, "前面\n```\nx=1\n```\n后面", 14, null); string got = new System.Windows.Documents.TextRange(doc.ContentStart, doc.ContentEnd).Text; Is("代码前后的顺序不乱", got.IndexOf("前面") < got.IndexOf("x=1") && got.IndexOf("x=1") < got.IndexOf("后面"), got);
        string file = Settings.Where = Path.Combine(dir, "settings-test.json"); File.Delete(file); var f = new Fake(); set = new Settings(); Is("什么都不预填", set.Now.Url == "" && set.Now.Model == "" && !set.Now.Ready); var c = new Client(set) { Who = u => "deepseek" }; var d = new SetView(set) { Hotkey = (m, vk) => vk != 0x79 }; Boot.Name = "Asking-test"; try { Boot.Set(false); d.Fill(); int told = 0; d.Pet += () => told++; Is("自己走动默认关", d.WalkBox.IsChecked == false && d.WalkBox.IsEnabled); d.WalkBox.IsChecked = true; Click2(d.WalkBox); Is("打开走动：存下来，马上生效", Settings.Load().Walk && told == 1); d.WalkBox.IsChecked = false; Click2(d.WalkBox); Is("开机启动默认关", d.BootBox.IsChecked == false && !Boot.On); d.BootBox.IsChecked = true; Click2(d.BootBox); Is("打开就记上，带安静参数", Boot.On && d.BootBox.IsChecked == true && ((string)Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", "Asking-test", "")).EndsWith("test.exe\" -quiet")); d.BootBox.IsChecked = false; Click2(d.BootBox); Is("关掉就删干净", !Boot.On && Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", "Asking-test", null) == null); } finally { Boot.Set(false); } Is("版本号", Boot.Version == "2.0.0", Boot.Version); Draw(Sheet.Frame(d), 640, 780, "settings-empty"); Free(d); Is("第一次打开：先选哪家", Word(d, "Gemini") != null && Word(d, "其他") != null && Word(d, "保存并测试") == null); Click(Word(d, "其他"));
        Is("没地址不让存", d.Shops.Store() == "还没填接口地址。", d.Shops.Store()); d.Shops.Enter("https://a.com", "m", ""); Is("没 Key 不让存", d.Shops.Store() == "还没填 Key。", d.Shops.Store()); d.Shops.Enter("http://a.com", "m", "k"); Is("地址不对会说", d.Shops.Store().Contains("https")); d.Shops.Enter("https://api.deepseek.com", "deepseek-flash", KEY); Is("存下来", d.Shops.Store() == null && File.Exists(file)); Is("文件里没有明文 Key", !File.ReadAllText(file).Contains(KEY)); var back = Settings.Load(); Is("再打开还在", back.Now.GetKey() == KEY && back.Now.Model == "deepseek-flash" && back.Vk == 0x78);
        Is("默认显示思考过程", back.ShowThought && d.ShowBox.IsChecked == true); d.ShowBox.IsChecked = false; Click2(d.ShowBox); Is("关掉显示会记住", !set.ShowThought && !Settings.Load().ShowThought); set.ShowThought = true;
        Is("默认人民币，能换成美元", back.Coin == "CNY" && d.Coin[0].IsChecked == true); d.Coin[1].IsChecked = true; Is("换了货币会记住", set.Coin == "USD" && Settings.Load().Coin == "USD"); d.Fill(); Is("再打开还是美元", d.Coin[1].IsChecked == true);
        Is("填好就能问", back.Now.Ready && back.Now.Format == "openai"); d.Shops.Edit(set.Now); d.Shops.Enter("https://b.com", "m2", KEY); Is("换了一家要重新填 Key", d.Shops.Store().Contains("重新填") && d.Shops.KeyBox == "" && set.Now.Url == "https://api.deepseek.com"); d.Shops.Enter("https://b.com", "m2", KEY); Is("再填一次就收", d.Shops.Store() == null && set.Now.Url == "https://b.com");
        Is("地址不是认得的几家：能改格式", Under(d.Shops).OfType<RadioButton>().Count(b => b.GroupName == "format") == 3); Under(d.Shops).OfType<RadioButton>().First(b => (string)b.Content == "Anthropic 兼容").IsChecked = true; d.Shops.Enter("https://b.com/anthropic", "m2", KEY); Is("换格式不用重填 Key", d.Shops.Store() == null && Settings.Load().Now.Format == "anthropic"); d.Fill(); d.Shops.Edit(set.Now); Is("再打开还是这个格式", Under(d.Shops).OfType<RadioButton>().First(b => (string)b.Content == "Anthropic 兼容").IsChecked == true);
        File.WriteAllText(file, "{\"Url\":\"https://api.deepseek.com\",\"Model\":\"deepseek-flash\",\"Lock\":\"\",\"Size\":2}"); back = Settings.Load(); Is("上一版预填的会清掉，别的设置还在", back.Now.Url == "" && back.Now.Model == "" && back.Size == 2 && back.Now.Format == "openai"); set.Now.Format = "openai"; set.Now.Url = "https://api.deepseek.com"; set.Now.Model = "deepseek-flash"; d.Fill();
        d.Pressed(Key.F10, ModifierKeys.Control); Is("快捷键被占用会说，不改", d.KeySaid.Contains("占用") && set.Vk == 0x78); d.Pressed(Key.A, ModifierKeys.Shift); Is("太普通的键不收", d.KeySaid.Contains("要带上")); d.Pressed(Key.Q, ModifierKeys.Alt); Is("换快捷键", set.Mod == 1 && set.Vk == 0x51 && Settings.Load().Vk == 0x51 && SetView.KeyName(1, 0x51) == "Alt + Q"); set.Mod = 2; set.Vk = 0x78; d.Fill(); 
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("4827"), Fake.End, "[DONE]"); set.Now.Url = f.Url; Func<Tested> trial = () => Task.Run(() => c.Test(set.Now, "m", "data:image/png;base64,AAAA", "4827")).Result; var r1 = trial(); Is("测试：看得到图", r1.Sees == true && r1.Error == "" && !f.Bodies[0].Contains("web_search") && f.Bodies[0].Contains("\"model\":\"m\"")); f.Reply = (n, s) => Fake.Sse(s, Fake.D("看不到"), Fake.End, "[DONE]"); Is("测试：说看不到，就是看不了图", trial().Sees == false);
        Action<Stream> no = s => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"image input is not supported\"}}"); }; f.Reply = (n, s) => { if (f.Bodies[n - 1].Contains("image_url")) no(s); else Fake.Sse(s, Fake.D("2"), Fake.End, "[DONE]"); }; r1 = trial(); Is("测试：不收图但能答字，是看不了图，不是用不了", r1.Sees == false && r1.Error == "", r1.Error); f.Reply = (n, s) => no(s); r1 = trial(); Is("测试：什么都不收，说用不了的原因", r1.Sees == null && r1.Error.Contains("not supported"), r1.Error);
        set.Now.Format = "anthropic"; set.Now.Url = "https://api.deepseek.com/anthropic"; d.Fill(); d.Tell("连上了，能看图。", Look.Good); var fr = Sheet.Frame(d); Draw(fr, 640, 780, "settings"); File.Delete(file);
    }

    // ---- 换供应商和模型 ----
    static Shop Seller(string name, string url, params string[] models) { var p = new Shop { Name = name, Url = url, Models = models.ToList(), Model = models[0] }; p.SetKey(KEY + "-" + models[0]); return p; }
    static Button Word(DependencyObject d, string say) { return Under(d).OfType<Button>().FirstOrDefault(b => (b.Content as string) == say || b.Content is DependencyObject && Under((DependencyObject)b.Content).OfType<TextBlock>().Any(t => t.Text == say) || b.Content is TextBlock && ((TextBlock)b.Content).Text == say); }
    static void Swap(Bitmap shot) {
        // 存和取
        string file = Settings.Where = Path.Combine(dir, "settings-swap.json"); File.Delete(file); var plain = new Shop(); plain.SetKey(KEY); string locked = plain.Lock;
        File.WriteAllText(file, "{\"Format\":\"openai\",\"Url\":\"https://api.deepseek.com\",\"Model\":\"deepseek-flash\",\"Lock\":\"" + locked + "\",\"Vk\":121,\"Size\":2,\"Anthropic\":false,\"Ready\":true}"); var set = Settings.Load(); Is("1.1.2 的设置：自动变成第一家，不用重填", set.Shops.Count == 1 && set.Now.Name == "DeepSeek" && set.Now.Model == "deepseek-flash" && set.Now.Models.Single() == "deepseek-flash" && set.Now.GetKey() == KEY && set.Now.Ready && set.Vk == 121 && set.Size == 2);
        var kimi = Seller("Kimi", "https://api.moonshot.cn/v1", "kimi-latest", "kimi-thinking"); set.Keep(kimi); Is("加一家：还用原来那家", set.Shops.Count == 2 && set.Now.Name == "DeepSeek" && kimi.Id != set.Now.Id); set.Use(kimi, "kimi-thinking"); set.Save(); var back = Settings.Load(); Is("再打开：两家都在，记得选的是谁", back.Shops.Count == 2 && back.Now.Name == "Kimi" && back.Now.Model == "kimi-thinking" && back.Now.GetKey() == KEY + "-kimi-latest" && back.Shops[0].GetKey() == KEY); Is("Key 各自加密，没有明文", !File.ReadAllText(file).Contains(KEY)); Is("名字按地址起", Shop.Call("https://api.moonshot.ai/v1") == "Kimi" && Shop.Call("https://api.relay.com/v1") == "relay.com" && Shop.Call("http://127.0.0.1:8000/v1") == "本机");
        Is("能换成哪家：不选自己和欠费的", set.Other(kimi) == set.Shops[0]); set.Shops[0].Owes = true; Is("别家都欠费：没得换", set.Other(kimi) == null); set.Shops[0].Owes = false;

        set.Drop(kimi); set.Keep(Seller("新来的", "https://n.com/v1", "n")); Is("删掉正在用的再加一家：不会被当成正在用", set.Now.Name == "DeepSeek" && set.Shops.Count == 2);

        // 发给谁、带什么
        var f1 = new Fake(); var f2 = new Fake(); f1.Reply = (n, s) => Fake.Sse(s, "{\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"想过\"}}]}", Fake.D("甲答"), Fake.Searched, "[DONE]"); f2.Reply = (n, s) => Fake.Sse(s, Fake.D("乙答"), Fake.End, "[DONE]"); set = new Settings(); var a1 = Seller("甲", f1.Url, "m1", "m1b"); var b1 = Seller("乙", f2.Url, "m2"); set.Keep(a1); set.Keep(b1); var c = new Client(set) { Who = u => u.Port == new Uri(f1.Url).Port ? "deepseek" : "" };
        var t = Q("第一句"); string e = Ask(c, t); Is("问正在用的那家", e == "" && t.By == "m1" && t.From == "甲" && f1.Bodies.Count == 1 && f2.Bodies.Count == 0 && f1.Heads[0].Contains(KEY + "-m1")); set.Use(b1, "m2"); var t2 = Q("第二句"); e = Ask(c, new[] { t, t2 }); Is("换了家：前面聊的带过去，那家的思考和搜索记录不带", e == "" && t2.Answer == "乙答" && f2.Bodies[0].Contains("第一句") && f2.Bodies[0].Contains("甲答") && !f2.Bodies[0].Contains("想过") && !f2.Bodies[0].Contains("keep-me")); Is("每家只收到自己的 Key", f2.Heads[0].Contains(KEY + "-m2") && !f2.Heads[0].Contains(KEY + "-m1") && !f2.Bodies[0].Contains(KEY));
        set.Use(a1, "m1b"); f1.Clear(); Ask(c, new[] { t, Q("第三句") }); Is("同一家换模型：也只带文字", f1.Bodies[0].Contains("\"model\":\"m1b\"") && !f1.Bodies[0].Contains("想过")); set.Use(a1, "m1"); f1.Clear(); Ask(c, new[] { t, Q("第四句") }); Is("换回来：记录又能用上", f1.Bodies[0].Contains("想过")); set.Use(b1, "m2"); Is("花费按答的那家算", c.Cost(t) == "用了 3,500 个 token"); t.By = "deepseek-flash"; Is("已经换走了，也按原来那家的价", c.Cost(t).StartsWith("本次")); c.Purse = u => new Uri(u, "/user/balance"); f1.Purse = "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"5\"}]}"; Is("余额查答的那家", Task.Run(() => c.Left(a1)).Result["CNY"] == 5 && f1.Gets[0].Contains(KEY + "-m1") && f2.Gets.Count == 0);

        // 没钱了
        foreach (var x in new[] { "402 X|Insufficient Balance", "429 X|You exceeded your current quota, please check your plan", "400 X|Your credit balance is too low to access the API", "403 X|账户余额不足", "400 X|Access denied, please make sure your account is in good standing. Arrearage" }) { var y = x.Split('|'); b1.Owes = false; f2.Clear(); f2.Reply = (n, s) => { Fake.Head(s, y[0], "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + y[1] + "\"}}"); }; UserError why = null; try { Task.Run(() => c.Ask(new[] { Q("a", 1) }, true, s => { }, CancellationToken.None)).Wait(); } catch (AggregateException z) { why = z.InnerException as UserError; } Is("欠费认得出：" + y[1], why != null && why.Theirs && why.Message.StartsWith("乙 余额不够了") && b1.Owes && f2.Bodies.Count == 1, why == null ? "" : why.Message); }
        foreach (var x in new[] { "429 X|Rate limit reached|True|False", "401 X|bad key|True|False", "400 X|image exceeds 5 MB maximum|False|False" }) { var y = x.Split('|'); b1.Owes = false; f2.Reply = (n, s) => { Fake.Head(s, y[0], "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + y[1] + "\"}}"); }; UserError why = null; try { Task.Run(() => c.Ask(new[] { Q("a") }, false, s => { }, CancellationToken.None)).Wait(); } catch (AggregateException z) { why = z.InnerException as UserError; } Is("别的毛病不说成欠费：" + y[1], why.Theirs.ToString() == y[2] && b1.Owes.ToString() == y[3], why.Message); }
        // 谷歌：报错外面多包一层，Key 不对用 400
        Func<string, string, string, UserError> google = (code, status, say) => { b1.Owes = false; f2.Clear(); f2.Reply = (n, s) => { Fake.Head(s, code + " X", "application/json; charset=UTF-8"); Fake.Raw(s, "[{\n  \"error\": {\n    \"code\": " + code + ",\n    \"message\": \"" + say + "\",\n    \"status\": \"" + status + "\"\n  }\n}\n]"); }; try { Task.Run(() => c.Ask(new[] { Q("a", 1) }, true, s => { }, CancellationToken.None)).Wait(); } catch (AggregateException z) { return z.InnerException as UserError; } return new UserError("没报错"); };
        foreach (string x in new[] { "Please pass a valid API key", "API key not valid. Please pass a valid API key.", "Missing or invalid Authorization header.", "API key expired. Please renew the API key." }) { var why = google("400", "INVALID_ARGUMENT", x); Is("谷歌：Key 不对说得出来", why.Theirs && why.Message.StartsWith("乙 不认这个 Key（400）") && why.Message.Contains(x.Substring(0, 20)) && !b1.Owes && f2.Bodies.Count == 1, why.Message); }
        var g = google("400", "FAILED_PRECONDITION", "User location is not supported for the API use."); Is("谷歌：地区不支持说得出来", g.Theirs && g.Message.StartsWith("乙 不支持你现在所在的地区（400）"), g.Message);
        g = google("429", "RESOURCE_EXHAUSTED", "You exceeded your current quota, please check your plan and billing details."); Is("谷歌：额度到了不说成欠费", g.Theirs && !b1.Owes && g.Message.Contains("问得太快或额度不够（429）") && g.Message.Contains("exceeded"), g.Message);
        g = google("402", "PAYMENT_REQUIRED", "Prepay credits depleted"); Is("谷歌：真没钱了说余额不够", b1.Owes && g.Message.StartsWith("乙 余额不够了（402）"), g.Message);
        g = google("404", "NOT_FOUND", "models/x is not found"); Is("谷歌：模型名不对，带上它说的原因", g.Theirs && g.Message.Contains("模型名（404）：models/x"), g.Message);
        g = google("400", "INVALID_ARGUMENT", "Unable to process input image"); Is("谷歌：真看不了图还是照旧说", !g.Theirs && g.Message.Contains("可能看不了图（400）：Unable"), g.Message);
        g = google("400", "INVALID_ARGUMENT", "The input token count (1200000) exceeds the maximum number of tokens allowed (1048576)."); Is("谷歌：太长说得出来", g.Message.Contains("太长"), g.Message);
        b1.Owes = false; f2.Reply = (n, s) => { Fake.Head(s, "403 X", "application/json"); Fake.Raw(s, "{\"error\":{\"code\":\"unsupported_country_region_territory\",\"message\":\"Country, region, or territory not supported\"}}"); }; Is("别家的地区不支持也认得", Ask(c, Q("a")).StartsWith("乙 不支持你现在所在的地区（403）"));
        Is("谷歌自动叫 Gemini", Shop.Call("https://generativelanguage.googleapis.com/v1beta/openai/") == "Gemini"); string mine = Settings.Where; Settings.Where = Path.Combine(dir, "settings-google.json"); var named = new Settings(); named.Keep(new Shop { Name = "generativelanguage.googleapis.com", Url = "https://generativelanguage.googleapis.com/v1beta/openai", Model = "g" }); named.Keep(new Shop { Name = "我的谷歌", Url = "https://generativelanguage.googleapis.com/v1beta/openai", Model = "g" }); named.Save(); named = Settings.Load(); Is("1.2.0 存的那串网址改叫 Gemini，自己起的不动", named.Shops[0].Name == "Gemini" && named.Shops[1].Name == "我的谷歌"); File.Delete(Settings.Where); Settings.Where = mine;
        b1.Owes = true; f2.Reply = (n, s) => Fake.Sse(s, Fake.D("4827"), Fake.End, "[DONE]"); Ask(c, Q("a")); Is("能答了：欠费的记号自己去掉", !b1.Owes); 

        // 菜单
        set = new Settings(); set.Keep(Seller("DeepSeek", "https://api.deepseek.com", "deepseek-flash")); var pick = new Pick(set, 130); Is("只存一个也显示名字，带着思考程度", pick.Says == "deepseek-flash high", pick.Says); set.Keep(Seller("Kimi", "https://api.moonshot.cn/v1", "kimi-latest", "kimi-thinking")); set.Keep(Seller("一个名字特别长的中转站", "https://relay.example.com", "some-very-long-provider/some-very-long-model-name-2026-12")); set.Shops[0].Owes = true; Shop chose = null; string which = null; int manage = 0; pick.Use += (p, m) => { chose = p; which = m; }; pick.Manage += () => manage++;
        var menu = pick.List(); Is("按供应商列出来，写着谁欠费", Under(menu).OfType<TextBlock>().Any(x => x.Text == "Kimi") && Under(menu).OfType<TextBlock>().Count(x => x.Text == "余额不足") == 1 && Under(menu).OfType<TextBlock>().Count(x => x.Text == " ✓") == 1); Click(Word(menu, "kimi-thinking")); Is("点一下就换", chose == set.Shops[1] && which == "kimi-thinking"); Click(Word(menu, "管理供应商")); Is("能去设置里管理", manage == 1); Draw(pick.List(), 340, 420, "swap-menu");

        // 设置
        var d = new SetView(set); var v = d.Shops; Shop to = null; string model = null; v.Use += (p, m) => { to = p; model = m; }; Is("存了就先看列表", !v.Editing); Draw(Sheet.Frame(d), 640, 900, "swap-list"); Free(d); Click(Word(v, "kimi-latest")); Is("点模型名就换", to == set.Shops[1] && model == "kimi-latest");
        Click(Under(v).OfType<Button>().Where(b => (b.Content as string) == "修改").ElementAt(1)); Is("修改：带出这家的内容", v.Editing && v.Named == "Kimi" && v.KeyBox == KEY + "-kimi-latest" && Word(v, "删掉这家") != null); Draw(Sheet.Frame(d), 640, 900, "swap-edit"); Free(d); Tap(v, "kimi-latest"); v.Named = "月之暗面"; Is("去掉一个模型，改名", v.Store() == null && set.Shops[1].Models.Single() == "kimi-thinking" && set.Shops[1].Model == "kimi-thinking" && set.Shops[1].Name == "月之暗面" && set.Shops[1].GetKey() == KEY + "-kimi-latest");
        Click(Word(v, "返回")); Click(Word(v, "＋ 添加一家")); Is("添加：先选哪家", v.Editing && v.Named == "" && v.KeyBox == "" && Word(v, "删掉这家") == null && Word(v, "保存并测试") == null); Click(Word(v, "OpenAI")); v.Enter("https://api.openai.com/v1", "gpt", KEY); int changed = 0; v.Changed += () => changed++; Is("加好了，名字按地址起，不抢着用", v.Store() == null && set.Shops.Count == 4 && set.Shops[3].Name == "OpenAI" && set.Now.Name == "DeepSeek" && changed == 1 && v.Named == "OpenAI"); var del = Word(v, "删掉这家"); Click(del); Is("删之前先问", set.Shops.Count == 4 && (string)del.Content == "真的删掉？"); Click(del); Is("删掉，回到列表", set.Shops.Count == 3 && !v.Editing && Settings.Load().Shops.Count == 3);
        v.Edit(set.Shops[0]); Click(Word(v, "删掉这家")); Click(Word(v, "真的删掉？")); Is("删掉正在用的：换到下一家", set.Now == set.Shops[0] && set.Now.Name == "月之暗面" && set.Now.Ready); v.Edit(set.Shops[0]); v.Enter("https://b.com", "m", KEY + "-kimi-latest"); Is("改了地址：原来的 Key 不发给别家", v.Store().Contains("重新填") && set.Now.Url == "https://api.moonshot.cn/v1");
        set.Shops.RemoveAt(1); v.Edit(set.Shops[0]); Is("只剩一家：不能删", Word(v, "删掉这家") == null);

        // 开关跟着供应商走
        set = new Settings(); var ds = Seller("DeepSeek", "https://api.deepseek.com", "deepseek-flash"); var other = Seller("别家", "https://a.com/v1", "x"); set.Keep(ds); set.Keep(other); double k = shot.Width / 1280.0; Draft sent = null; var w = new AskView(shot, k, set); w.Send += q => sent = q; w.Web.IsChecked = false; set.Use(other, "x"); w.Switch(); Is("换到不能联网的：开关变灰，名字变了", !w.Web.IsEnabled && w.Pick.Says == "x"); w.Go("总结"); Is("发的时候还记得用户关了联网", sent.Search == false); set.Use(ds, "deepseek-flash"); w.Switch(); Is("换回来：开关恢复成原来的样子", w.Web.IsChecked == false && w.Web.IsEnabled); Frame(w, 60, 130, 580, 300, k); Draw(w, w.Width, w.Height, "swap-ask");

        // 答案窗口
        var a = new AnswerView(set); Shop swap = null; int again = 0; a.Swap += p => swap = p; a.Retry += () => again++; var one = new Turn { Question = "w/o gating 低多少？", By = "deepseek-flash", From = "DeepSeek", Shop = ds }; one.Add("低了 4.4。"); a.Begin(one, null); a.Finish(null); Is("第一句不写谁答的", a.From == ""); var two = new Turn { Question = "为什么？", By = "deepseek-flash", From = "DeepSeek", Shop = ds }; a.Begin(two, null); a.Finish("DeepSeek 余额不够了（402）。去充值，或者换一家接着用。", true); Is("没答上来不写", a.From == ""); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "swap-owes"); Click(Word(a, "换成 别家 再试")); Is("能换一家再试", swap == other); Click(Word(a, "再试一次")); Is("也能不换再试", again == 1);
        a.Wipe(); two.By = "x"; two.From = "别家"; two.Add("因为门控挑出有用的部分。"); a.Finish(null); Is("换了模型：写一句换成了谁", a.From == "换成 x 回答", a.From); Draw(new Border { Child = Sheet.Frame(Free(a)), Width = 544, Height = 684 }, 580, 700, "swap-done"); a.Finish("聊得太长", false); Is("不是供应商的问题就不劝换", Word(a, "换成 别家 再试") == null && Word(a, "再试一次") != null); var saved = Said.Of(two).Back(false); Is("历史里也记得谁答的", saved.By == "x" && saved.From == "别家");
        File.Delete(file);
    }

    /// 列表里打勾、去勾
    static CheckBox Row(ShopView v, string m) { return Under(v).OfType<CheckBox>().FirstOrDefault(b => b.Content is TextBlock && ((TextBlock)b.Content).Text == m); }
    static void Tap(ShopView v, string m) { var b = Row(v, m); b.IsChecked = b.IsChecked != true; Click2(b); }
    static string[] Names(ShopView v) { return Under(v).OfType<CheckBox>().Where(b => b.Content is TextBlock).Select(b => ((TextBlock)b.Content).Text).ToArray(); }
    static List<string> Lit(FrameworkElement menu) { return Under(menu).OfType<Button>().Where(b => b.Content is string && b.Style == Look.Get("Dark")).Select(b => (string)b.Content).ToList(); }

    // ---- 三家自己的格式、思考程度、模型列表 ----
    static void Kinds() {
        // 谷歌自己的格式
        var f = new Fake(); var set = new Settings { Now = { Format = "gemini", Url = f.Url.Replace("/v1", ""), Model = "gemini-4-neon", Name = "Gemini" } }; set.Now.SetKey(KEY); var c = new Client(set) { Who = u => "google" }; set.Now.Learn("gemini-4-neon", Mind.Of("google", "gemini-4-neon"));
        Func<string, string> g = parts => "{\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[" + parts + "]}}]}"; string found = "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"\",\"thoughtSignature\":\"SIGN\"}]},\"finishReason\":\"STOP\",\"groundingMetadata\":{\"webSearchQueries\":[\"今天的新闻\",\"news\"],\"groundingChunks\":[{\"web\":{\"uri\":\"https://vertexaisearch.cloud.google.com/a\",\"title\":\"unused.com\"}},{\"web\":{\"uri\":\"https://vertexaisearch.cloud.google.com/b\",\"title\":\"bbc.com\"}},{\"web\":{\"uri\":\"https://vertexaisearch.cloud.google.com/c\",\"title\":\"bbc.com\"}}],\"groundingSupports\":[{\"groundingChunkIndices\":[1,2]}]}}],\"usageMetadata\":{\"promptTokenCount\":1000,\"toolUsePromptTokenCount\":200,\"candidatesTokenCount\":100,\"thoughtsTokenCount\":400}}";
        f.Reply = (n, s) => Fake.Sse(s, g("{\"text\":\"先看看\",\"thought\":true}"), g("{\"text\":\"答案\"}"), g("{\"text\":\"是 **42**\"}"), found); var t = Q("这是什么？", 2); string e = Ask(c, t); string b = f.Bodies[0], h = f.Heads[0];
        Is("谷歌：正常问答，思考分开", e == "" && t.Answer == "答案是 **42**" && t.Thought == "先看看", e + t.Answer + t.Thought); Is("谷歌：地址和 Key 放对地方", h.StartsWith("POST /v1beta/models/gemini-4-neon:streamGenerateContent?alt=sse ") && h.Contains("x-goog-api-key: " + KEY) && !h.Contains("Authorization") && !b.Contains(KEY), h);
        Is("谷歌：图、搜索、思考程度都带上", b.Split(new[] { "{\"inlineData\":{\"mimeType\":\"image/png\",\"data\":\"AAAA\"}}" }, 0).Length == 3 && b.Contains("\"tools\":[{\"google_search\":{}}]") && b.Contains("\"thinkingConfig\":{\"includeThoughts\":true,\"thinkingLevel\":\"high\"}") && b.Contains("\"systemInstruction\""), b);
        Is("谷歌：只列答案用到的网页，同一个网站列一次", t.Sources.Count == 1 && t.Sources[0].Title == "bbc.com" && t.Looked == "搜了：今天的新闻、news", t.Sources.Count + t.Looked); set.Coin = "USD"; Is("谷歌：用量和价钱，写明不含搜索费", t.In == 1200 && t.Out == 500 && c.Cost(t) == "本次约 $0.0111，不含搜索费", c.Cost(t));
        f.Clear(); Ask(c, new[] { t, Q("追") }, false); b = f.Bodies[0]; Is("谷歌：追问原样带回签名，不带思考", b.Contains("\"role\":\"model\"") && b.Contains("答案是 **42**") && b.Contains("SIGN") && !b.Contains("先看看") && !b.Contains("google_search"), b);
        f.Clear(); f.Reply = (n, s) => { if (f.Bodies[n - 1].Contains("thinkingLevel\":\"xhigh")) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "[{\"error\":{\"code\":400,\"message\":\"Thinking level XHIGH is not supported for this model.\",\"status\":\"INVALID_ARGUMENT\"}}]"); } else Fake.Sse(s, g("{\"text\":\"好\"}"), "{\"candidates\":[{\"finishReason\":\"STOP\"}]}"); }; t = Q("a"); t.Level = "xhigh"; e = Ask(c, t); Is("没有这一档：换平时的再问，说清楚，搜索还在", e == "" && t.Answer == "好" && t.Refused == "xhigh" && t.Note.Contains("没有 xhigh 这一档") && f.Bodies.Count == 2 && f.Bodies[1].Contains("google_search") && f.Bodies[1].Contains("includeThoughts"), e + t.Note + f.Bodies.Count);
        set.Now.Choose("gemini-4-neon", "xhigh"); set.Now.Refuse("gemini-4-neon", "xhigh"); Is("以后不再列这一档", string.Join(" ", set.Now.Mind("gemini-4-neon").Levels) == "low medium high" && set.Now.Level("gemini-4-neon") == "high");
        f.Reply = (n, s) => Fake.Sse(s, "{\"promptFeedback\":{\"blockReason\":\"SAFETY\"}}"); Is("谷歌：被拦下说清楚", Ask(c, Q("a")).Contains("没让它回答")); f.Reply = (n, s) => Fake.Sse(s, g("{\"text\":\"长\"}"), "{\"candidates\":[{\"finishReason\":\"MAX_TOKENS\"}]}"); t = Q("a"); Ask(c, t); Is("谷歌：没写完会说", t.Note.Contains("继续")); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"code\":400,\"message\":\"API key not valid. Please pass a valid API key.\",\"status\":\"INVALID_ARGUMENT\"}}"); }; f.Clear(); e = Ask(c, Q("a", 1)); Is("谷歌：Key 不对", e.StartsWith("Gemini 不认这个 Key") && f.Bodies.Count == 1, e);
        Func<string, string> at = u => new Gemini().To(u, "models/gemini-4-neon").AbsoluteUri; string right = "https://generativelanguage.googleapis.com/v1beta/models/gemini-4-neon:streamGenerateContent?alt=sse"; Is("谷歌：地址怎么填都补得对", at("https://generativelanguage.googleapis.com") == right && at("https://generativelanguage.googleapis.com/v1beta/") == right && at("https://generativelanguage.googleapis.com/v1beta/models") == right, at("https://generativelanguage.googleapis.com/v1beta/models"));
        var old = new Turn { Question = "a", By = "gemini-2.5-flash-lite", Level = "off", Shop = new Shop { Format = "gemini", Url = f.Url, Model = "gemini-2.5-flash-lite" } }; old.Shop.Learn(old.By, Mind.Of("google", old.By)); f.Clear(); f.Reply = (n, s) => Fake.Sse(s, g("{\"text\":\"好\"}"), "{\"candidates\":[{\"finishReason\":\"STOP\"}]}"); Ask(c, old); Is("谷歌：老模型用数量来关", f.Bodies[0].Contains("\"thinkingBudget\":0") && !f.Bodies[0].Contains("thinkingLevel"), f.Bodies[0]);

        // OpenAI 自己的格式
        f = new Fake(); set = new Settings { Now = { Url = f.Url, Model = "gpt-6.3-astra", Name = "OpenAI" }, Coin = "USD" }; set.Now.SetKey(KEY); set.Now.Learn("gpt-6.3-astra", Mind.Of("openai", "gpt-6.3-astra")); c = new Client(set) { Who = u => "openai" }; var says = new List<string>();
        f.Reply = (n, s) => Fake.Events(s, "{\"type\":\"response.created\",\"response\":{}}", "{\"type\":\"response.reasoning_summary_part.added\"}", "{\"type\":\"response.reasoning_summary_text.delta\",\"delta\":\"先想\"}", "{\"type\":\"response.web_search_call.searching\"}", "{\"type\":\"response.output_item.done\",\"item\":{\"type\":\"web_search_call\",\"action\":{\"type\":\"search\",\"query\":\"新闻\",\"queries\":[\"新闻\"],\"sources\":[{\"type\":\"url\",\"url\":\"https://example.com/none\"}]}}}", "{\"type\":\"response.output_text.delta\",\"delta\":\"答\"}", "{\"type\":\"response.output_text.delta\",\"delta\":\"案\"}", "{\"type\":\"response.output_item.done\",\"item\":{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"答案\",\"annotations\":[{\"type\":\"url_citation\",\"url\":\"https://example.com/a\",\"title\":\"第一篇\"}]}]}}", "{\"type\":\"response.completed\",\"response\":{\"status\":\"completed\",\"error\":null,\"incomplete_details\":null,\"usage\":{\"input_tokens\":2000,\"input_tokens_details\":{\"cached_tokens\":1000},\"output_tokens\":500}}}");
        t = Q("这是什么？", 1); e = Ask(c, t, true, says); b = f.Bodies[0]; Is("OpenAI：正常问答，思考分开，不重复", e == "" && t.Answer == "答案" && t.Thought == "先想", e + t.Answer + t.Thought); Is("OpenAI：地址、Key、不留底", f.Heads[0].StartsWith("POST /v1/responses ") && f.Heads[0].Contains("Bearer " + KEY) && b.Contains("\"store\":false"), f.Heads[0]);
        Is("OpenAI：图、搜索、思考程度都带上", b.Contains("{\"type\":\"input_image\",\"image_url\":\"data:image/png;base64,AAAA\"}") && b.Contains("\"tools\":[{\"type\":\"web_search\"}]") && b.Contains("\"reasoning\":{\"effort\":\"medium\",\"summary\":\"auto\"}"), b); Is("OpenAI：搜了什么、引用了哪页", t.Looked == "搜了：新闻" && t.Sources.Single().Title == "第一篇" && says.Contains("正在上网查：新闻"), t.Looked + t.Sources.Count); Is("OpenAI：价钱，缓存的便宜", c.Cost(t) == "本次约 $0.0284，不含搜索费", c.Cost(t));
        f.Clear(); Ask(c, new[] { t, Q("追") }, false); Is("OpenAI：追问带着上文", f.Bodies[0].Contains("{\"role\":\"assistant\",\"content\":\"答案\"}") && !f.Bodies[0].Contains("web_search") && !f.Bodies[0].Contains("\"include\""), f.Bodies[0]);
        f.Clear(); f.Reply = (n, s) => { if (f.Bodies[n - 1].Contains("\"summary\"")) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"Your organization must be verified to generate reasoning summaries.\",\"param\":\"reasoning.summary\",\"code\":\"unsupported_value\"}}"); } else { Fake.Head(s, "200 OK", "application/json"); Fake.Raw(s, "{\"output\":[{\"type\":\"message\",\"content\":[{\"type\":\"output_text\",\"text\":\"一次给完\"}]}],\"usage\":{\"input_tokens\":10,\"output_tokens\":5}}"); } }; t = Q("a"); e = Ask(c, t); Is("OpenAI：不给看思考的账号，照样能答，档位不变", e == "" && t.Answer == "一次给完" && t.Refused == null && f.Bodies[1].Contains("\"reasoning\":{\"effort\":\"medium\"}") && f.Bodies[1].Contains("web_search"), e + t.Answer);
        f.Reply = (n, s) => Fake.Events(s, "{\"type\":\"response.output_text.delta\",\"delta\":\"长\"}", "{\"type\":\"response.incomplete\",\"response\":{\"incomplete_details\":{\"reason\":\"max_output_tokens\"}}}"); t = Q("a"); Ask(c, t); Is("OpenAI：没写完会说", t.Note.Contains("继续"), t.Note); f.Reply = (n, s) => Fake.Events(s, "{\"type\":\"response.failed\",\"response\":{\"error\":{\"message\":\"boom " + KEY + "\"}}}"); e = Ask(c, Q("a")); Is("OpenAI：中途出错，不露 Key", e.Contains("中途出错") && e.Contains("boom") && !e.Contains(KEY), e);
        Is("OpenAI：写了完整的老地址就按老的来", Wire.Of(new Shop { Url = "https://api.openai.com/v1/chat/completions" }, "openai") is Completions && Wire.Of(new Shop { Url = "https://api.openai.com/v1" }, "openai") is Responses && new Responses().To("https://api.openai.com", "m").AbsoluteUri == "https://api.openai.com/v1/responses");

        // Anthropic 官方：思考程度。模型名拆开写
        string opus = "x-opus-5-6", haiku = "x-haiku-5-5"; f = new Fake(); set = new Settings { Now = { Format = "anthropic", Url = f.Url, Model = opus } }; set.Now.SetKey(KEY); c = new Client(set) { Who = u => "anthropic" }; foreach (string m in new[] { opus, haiku }) set.Now.Learn(m, Mind.Of("anthropic", m)); f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("好"), Fake.Stop, Fake.Over("end_turn"));
        Ask(c, Q("a")); b = f.Bodies[0]; Is("Anthropic：平时的档位，看得到思考", b.Contains("\"thinking\":{\"type\":\"adaptive\",\"display\":\"summarized\"}") && b.Contains("\"output_config\":{\"effort\":\"medium\"}") && b.Contains("\"max_tokens\":32000"), b); f.Clear(); t = Q("a"); t.Level = "max"; Ask(c, t); Is("Anthropic：想得深就多留点长度", f.Bodies[0].Contains("\"effort\":\"max\"") && f.Bodies[0].Contains("\"max_tokens\":64000")); f.Clear(); set.Now.Model = haiku; t = Q("a"); t.Level = "off"; Ask(c, t); Is("Anthropic：能关的关得掉", f.Bodies[0].Contains("\"thinking\":{\"type\":\"disabled\"}") && !f.Bodies[0].Contains("effort"));
        set.Now.Model = opus; var past = Q("前"); past.Add("答"); past.To = new Messages(false).To(f.Url, opus); past.By = opus; past.Level = "medium"; past.Blocks = new System.Collections.ArrayList { Json.Map("type", "thinking", "signature", "OLD") }; f.Clear(); f.Reply = (n, s) => { if (f.Bodies[n - 1].Contains("OLD")) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"messages.1.content.0: Invalid `signature` in `thinking` block\"}}"); } else Fake.Events(s, Fake.Start("text"), Fake.Text("好"), Fake.Stop, Fake.Over("end_turn")); }; t = Q("追"); e = Ask(c, new[] { past, t }); Is("旧的思考记录不认：去掉记录，档位和搜索都不动", e == "" && t.Refused == null && f.Bodies.Count == 2 && f.Bodies[1].Contains("web_search") && f.Bodies[1].Contains("effort"), e + f.Bodies.Count);

        // 每家每个模型有哪几档
        foreach (var x in new[] { "google|gemini-4-neon|low medium high xhigh|high", "google|gemini-4-carbon|low medium high|medium", "google|gemini-helium|minimal low medium high xhigh|high", "google|gemini-3.6-flash|minimal low medium high|medium", "google|gemini-flash-latest||", "openai|gpt-6.3-astra|low medium high xhigh max|medium", "openai|gpt-6-sol|off low medium high xhigh max|medium", "openai|gpt-5.4|off low medium high xhigh|off", "openai|gpt-4o||", "openai|gpt-5.5-pro||", "anthropic|x-opus-5-6|low medium high xhigh max|medium", "anthropic|x-sonnet-5-5|off low medium high xhigh max|high", "anthropic|x-opus-4-6|off low medium high max|high", "anthropic|x-haiku-4-5||", "deepseek|deepseek-flash|off low high max|high", "kimi|kimi-latest||", "|gemini-4-neon||" }) { var a = x.Split('|'); var m = Mind.Of(a[0], a[1]); Is("档位：" + a[1] + (a[0] == "" ? "（中转站）" : ""), string.Join(" ", m.Levels) == a[2] && m.Usual == a[3], string.Join(" ", m.Levels) + "|" + m.Usual); }

        // 每个模型各记各的
        string file = Settings.Where = Path.Combine(dir, "settings-level.json"); File.Delete(file); set = new Settings(); var gem = Seller("Gemini", "https://generativelanguage.googleapis.com", "gemini-helium", "gemini-4-neon"); gem.Format = "gemini"; set.Keep(gem); var ds = Seller("DeepSeek", "https://api.deepseek.com", "deepseek-flash"); set.Keep(ds); var p1 = new Pick(set, 210); p1.Use += (p, m) => { set.Use(p, m); set.Save(); p1.Refresh(); }; p1.Think += l => { set.Now.Choose(set.Now.Model, l); set.Save(); p1.Refresh(); };
        Is("没选过：显示它平时的档位", p1.Says == "gemini-helium high", p1.Says); var menu = p1.List(); Is("菜单里列出这个模型的档位，现在这档是黑的", Lit(menu).Single() == "high" && Word(menu, "minimal") != null && Word(menu, "max") == null && Under(menu).OfType<TextBlock>().Any(x => x.Text.Contains("minimal 接近关掉"))); Draw(p1.List(), 340, 380, "level-menu"); Click(Word(menu, "minimal")); Is("helium 调成 minimal", p1.Says == "gemini-helium minimal", p1.Says);
        Click(Word(p1.List(), "gemini-4-neon")); Is("换到 neon：是 neon 自己的档位", p1.Says == "gemini-4-neon high", p1.Says); Click(Word(p1.List(), "medium")); Is("neon 调成 medium", p1.Says == "gemini-4-neon medium"); Click(Word(p1.List(), "gemini-helium")); Is("换回 helium：还是 minimal", p1.Says == "gemini-helium minimal", p1.Says); Click(Word(p1.List(), "deepseek-flash")); Is("换到别家：不受影响", p1.Says == "deepseek-flash high", p1.Says); Click(Word(p1.List(), "gemini-4-neon")); Is("再换回 neon：还是 medium", p1.Says == "gemini-4-neon medium", p1.Says);
        var again = Settings.Load(); Is("关掉程序再打开：各记各的都在", again.Now.Level("gemini-4-neon") == "medium" && again.Now.Level("gemini-helium") == "minimal" && again.Shops[1].Level("deepseek-flash") == "high" && new Pick(again, 210).Says == "gemini-4-neon medium"); var v = new ShopView(again); v.Edit(again.Now); Tap(v, "gemini-helium"); Is("不勾 helium", v.Store() == null && again.Now.Models.Single() == "gemini-4-neon"); v.Enter(again.Now.Url, "gemini-helium", KEY + "-gemini-helium"); Is("再勾上：还是 minimal", v.Store() == null && again.Now.Level("gemini-helium") == "minimal" && again.Now.Models.Count == 2, again.Now.Level("gemini-helium"));
        ds.Learn("deepseek-flash", new Mind()); set.Use(ds, "deepseek-flash"); p1.Refresh(); Is("调不了的：只写名字，菜单里说明", p1.Says == "deepseek-flash" && Under(p1.List()).OfType<TextBlock>().Any(x => x.Text.Contains("由服务商决定")));

        // 旧设置
        File.WriteAllText(file, "{\"Using\":2,\"Think\":false,\"Shops\":[{\"Id\":1,\"Name\":\"DeepSeek\",\"Format\":\"openai\",\"Url\":\"https://api.deepseek.com\",\"Models\":[\"deepseek-flash\"],\"Model\":\"deepseek-flash\"},{\"Id\":2,\"Name\":\"Gemini\",\"Format\":\"openai\",\"Url\":\"https://generativelanguage.googleapis.com/v1beta/openai/\",\"Models\":[\"gemini-4-neon\",\"models/gemini-helium\"],\"Model\":\"models/gemini-helium\"}]}"); set = Settings.Load(); Is("1.2.1 关掉了深度思考的：DeepSeek 接着关，别家不动", set.Shops[0].Level("deepseek-flash") == "off" && set.Shops[1].Level("gemini-4-neon") == "high"); Is("1.2.1 存的 Gemini：自动换成谷歌自己的格式，能联网搜索了", set.Now.Format == "gemini" && set.Now.Url == "https://generativelanguage.googleapis.com" && set.Now.Model == "gemini-helium" && set.Now.Models.Contains("gemini-helium") && new Client(set).CanSearch); set.Shops[0].Choose("deepseek-flash", "max"); set.Save(); Is("改过以后不会又被关掉", Settings.Load().Shops[0].Level("deepseek-flash") == "max");

        // 问有哪些模型
        f = new Fake(); Func<string, string, string, Listing> list = (who, format, json) => { f.Purse = json; f.Gets.Clear(); var p = new Shop { Url = format == "gemini" ? f.Url.Replace("/v1", "") : f.Url, Format = format, Name = "甲" }; p.SetKey(KEY); return Task.Run(() => new Client(new Settings()) { Who = u => who }.List(p)).Result; };
        var got = list("google", "gemini", "{\"models\":[{\"name\":\"models/gemini-4-neon\",\"supportedGenerationMethods\":[\"generateContent\"]},{\"name\":\"models/gemini-embedding-2\",\"supportedGenerationMethods\":[\"embedContent\"]},{\"name\":\"models/gemini-nano-banana-3\",\"supportedGenerationMethods\":[\"generateContent\"]}]}"); Is("谷歌的列表：分得出用不上的", string.Join(" ", got.All.Select(x => x.Name + (x.Idle ? "-" : ""))) == "gemini-4-neon gemini-embedding-2- gemini-nano-banana-3-" && f.Gets[0].StartsWith("GET /v1beta/models?pageSize=1000 ") && f.Gets[0].Contains("x-goog-api-key: " + KEY), f.Gets[0]);
        Func<string, string> can = n => "{\"name\":\"models/" + n + "\",\"supportedGenerationMethods\":[\"generateContent\"]}"; got = list("google", "gemini", "{\"models\":[" + string.Join(",", new[] { "gemma-4-31b-it", "gemini-flash-latest", "gemini-2.5-pro", "gemini-3.5-flash", "gemini-omni-1.2-flash", "gemini-3.6-flash", "gemini-3.8-flash", "gemini-4-argon", "gemini-4-neon", "gemini-helium", "antigravity-preview-latest" }.Select(can)) + "]}"); Is("谷歌的列表：新的在前，停用的、做视频的收起来", string.Join(" ", got.All.Where(x => !x.Idle).Select(x => x.Name)) == "gemini-flash-latest gemini-helium gemini-4-neon gemini-3.8-flash gemini-3.6-flash gemma-4-31b-it", string.Join(" ", got.All.Where(x => !x.Idle).Select(x => x.Name))); Is("4-helium 和 helium 是同一个", Mind.Of("google", "gemini-4-helium").Levels.Count == 5 && Mind.Of("google", "gemini-3.5-flash").Usual == "medium" && Mind.Of("google", "gemini-3.5-flash-lite").Usual == "minimal");
        got = list("openai", "openai", "{\"data\":[{\"id\":\"gpt-5.4\",\"created\":10},{\"id\":\"gpt-6-sol\",\"created\":30},{\"id\":\"gpt-5.6-sol\",\"created\":20}]}"); Is("OpenAI 的列表：新的在前", string.Join(" ", got.All.Select(x => x.Name)) == "gpt-6-sol gpt-5.6-sol gpt-5.4");
        got = list("deepseek", "anthropic", "{\"data\":[{\"id\":\"deepseek-flash\",\"effort\":{\"supported_levels\":[\"low\",\"high\",\"max\"],\"default_level\":\"high\"}},{\"id\":\"new-one\"}]}"); Is("DeepSeek 的列表：档位听它的，两种格式同一份", string.Join(" ", got.All[0].Mind.Levels) == "off low high max" && got.All[0].Mind.Usual == "high" && got.All[1].Mind == null && f.Gets[0].StartsWith("GET /models ") && f.Gets[0].Contains("Authorization: Bearer " + KEY), f.Gets[0]);
        got = list("anthropic", "anthropic", "{\"data\":[{\"id\":\"x-opus-5-6\",\"capabilities\":{\"effort\":{\"supported\":true,\"low\":{\"supported\":true},\"medium\":{\"supported\":true},\"high\":{\"supported\":true},\"xhigh\":{\"supported\":false},\"max\":{\"supported\":true}},\"thinking\":{\"types\":{\"adaptive\":{\"supported\":true},\"disabled\":{\"supported\":false},\"between_tools\":{\"supported\":true}}}}}]}"); Is("Anthropic 的列表：档位和怎么关都听它的", string.Join(" ", got.All[0].Mind.Levels) == "off low medium high max" && got.All[0].Mind.Off == "between_tools" && got.All[0].Mind.Usual == "medium" && f.Gets[0].StartsWith("GET /v1/models?limit=1000 ") && f.Gets[0].Contains("x-api-key: " + KEY));
        got = list("", "openai", "nonsense"); Is("看不懂就当没给列表", got.All.Count == 0 && got.Error == "" && !got.Stranger); f.PurseCode = "404 X"; Is("没有列表的中转站：不算错", list("", "openai", "{}").Error == ""); f.PurseCode = "401 X"; got = list("openai", "openai", "{\"error\":{\"message\":\"Incorrect API key provided\"}}"); Is("Key 不对：马上说", got.Stranger && got.Error == "甲 不认这个 Key，看看有没有复制全。", got.Error); f.PurseCode = "400 X"; Is("谷歌用 400 说 Key 不对也认得", list("google", "gemini", "{\"error\":{\"message\":\"API key not valid.\"}}").Stranger);

        // 添加一家：选、填 Key、挑、测
        File.Delete(file); set = new Settings(); set.Keep(Seller("DeepSeek", "https://api.deepseek.com", "deepseek-flash")); var d = new SetView(set); v = d.Shops; var asked = new List<Shop>(); var tried = new List<string>(); int changed = 0; v.Changed += () => changed++; TaskCompletionSource<Listing> wait = null; v.Ask = p => { asked.Add(p); wait = new TaskCompletionSource<Listing>(); return wait.Task; }; Func<string[], Listing> make = names => new Listing { All = names.Select(n => new Found { Name = n, Idle = Mind.Idle(n) }).ToList() };
        v.Try = (p, m) => { tried.Add(m); return Task.FromResult(m == "gemini-3.8-flash" ? new Tested { Error = "Gemini 那边出错了（500），等一会儿再试。" } : new Tested { Sees = m != "gemini-4-carbon" }); }; Click(Word(v, "＋ 添加一家")); Click(Word(v, "Gemini")); Is("选了 Gemini：地址填好，只要 Key", v.At == "https://generativelanguage.googleapis.com" && v.Named == "Gemini" && !v.Choosing && Word(v, "改名字和地址") != null && Under(v).OfType<TextBox>().Count(x => x.IsEnabled) <= 1); Draw(Sheet.Frame(d), 640, 900, "add-key"); Free(d);
        v.Enter(v.At, null, KEY); Is("填好 Key 自己去问列表，不用按", Until(() => asked.Count == 1, 3000) && asked[0].GetKey() == KEY && asked[0].Format == "gemini" && v.About.Contains("正在看") && !v.Choosing, asked.Count + v.About); Is("还在问的时候不让存", v.Store().Contains("等一下"), v.Store()); wait.SetResult(new Listing { Stranger = true, Error = "Gemini 不认这个 Key，看看有没有复制全。" }); Pump(50); Is("Key 不对：说清楚，不让存", v.About.Contains("不认这个 Key") && !v.Choosing && v.Store().Contains("换一个对的")); Draw(Sheet.Frame(d), 640, 900, "add-wrong"); Free(d);
        v.Enter(v.At, null, KEY + "x"); Until(() => asked.Count == 2, 3000); wait.SetResult(make(new[] { "gemini-4-neon", "gemini-4-carbon", "gemini-helium", "gemini-3.8-flash", "gemini-3.6-flash", "gemini-embedding-2", "gemini-nano-banana-3" })); Pump(50); Is("列出来了，用不上的收着", v.Choosing && string.Join(" ", Names(v)) == "gemini-4-neon gemini-4-carbon gemini-helium gemini-3.8-flash gemini-3.6-flash" && Word(v, "还有 2 个画图、语音等用不上的") != null, string.Join(" ", Names(v))); Click(Word(v, "还有 2 个画图、语音等用不上的")); Is("点开能看到", Names(v).Length == 7); Click(Word(v, "收起用不上的")); Is("一个没勾不让存", v.Store() == "至少勾一个模型。", v.Store());
        v.Find.Text = "NEON"; Is("能搜", Names(v).Single() == "gemini-4-neon"); v.Find.Text = ""; Tap(v, "gemini-4-neon"); Tap(v, "gemini-4-carbon"); Tap(v, "gemini-3.8-flash"); Is("写着勾了几个", v.Counted.StartsWith("勾了 3 个"), v.Counted); Click(Word(v, "保存并测试")); Pump(80); var made = set.Shops[1]; Is("存下来，只测勾上的", made.Name == "Gemini" && made.Format == "gemini" && string.Join(" ", made.Models) == "gemini-4-neon gemini-4-carbon gemini-3.8-flash" && string.Join(" ", tried) == string.Join(" ", made.Models) && changed >= 2, string.Join(" ", tried)); Is("每个写着能不能看图", made.Sees("gemini-4-neon") == true && made.Sees("gemini-4-carbon") == false && made.Sees("gemini-3.8-flash") == null && Word(v, "能看图") != null && Word(v, "看不了图") != null && Word(v, "没连上") != null); Is("有问题的说是哪个、为什么", v.Said.Contains("gemini-4-carbon 看不了图") && v.Said.Contains("gemini-3.8-flash：Gemini 那边出错了"), v.Said); Draw(Sheet.Frame(d), 640, 900, "add-tested"); Free(d);
        tried.Clear(); Click(Word(v, "保存并测试")); Pump(80); Is("再按一次：测过的不重测，没连上的再试", string.Join(" ", tried) == "gemini-3.8-flash", string.Join(" ", tried)); tried.Clear(); Click(Word(v, "看不了图")); Pump(80); Is("点结果能重测", string.Join(" ", tried) == "gemini-4-carbon"); Is("不抢着用，菜单里能选到", set.Now.Name == "DeepSeek" && Under(new Pick(set, 210).List()).OfType<TextBlock>().Any(x => x.Text == "gemini-4-carbon") && Under(new Pick(set, 210).List()).OfType<TextBlock>().Any(x => x.Text == "看不了图") && Settings.Load().Shops[1].Sees("gemini-4-carbon") == false); Draw(new Pick(set, 210).List(), 340, 420, "add-menu");
        int before = asked.Count; Click(Word(v, "返回")); Click(Under(v).OfType<Button>().Where(b1 => (b1.Content as string) == "修改").ElementAt(1)); Pump(30); Is("修改：不用重选哪家，自己再问一次列表，勾着的都在", asked.Count == before + 1 && Word(v, "Kimi") == null && Names(v).Length == 3 && Under(v).OfType<CheckBox>().Count(x => x.IsChecked == true) == 3, asked.Count + " " + Names(v).Length); wait.SetResult(make(new[] { "gemini-4-neon", "gemini-4-carbon", "gemini-helium", "gemini-3.8-flash" })); Pump(30); Is("以后随时能加", Names(v).Length == 4 && !Row(v, "gemini-helium").IsChecked.Value); Draw(Sheet.Frame(d), 640, 900, "add-edit"); Free(d);
        // 换一家时 Key 不跟过去；没给列表的自己填
        Click(Word(v, "返回")); Click(Word(v, "＋ 添加一家")); Click(Word(v, "Gemini")); v.Enter(v.At, null, KEY); Click(Word(v, "OpenAI")); Is("换选一家：刚填的 Key 清掉，不发给别家", v.KeyBox == "" && v.At == "https://api.openai.com/v1"); before = asked.Count; Pump(700); Is("也没有拿去问", asked.Count == before); Click(Word(v, "其他")); v.Enter("https://relay.example.com/v1", null, KEY); Until(() => asked.Count == before + 1, 3000); wait.SetResult(new Listing()); Pump(30); Is("中转站没给列表：自己填", v.Choosing && Names(v).Length == 0 && Under(v).OfType<TextBlock>().Any(x => x.Text.Contains("没给列表"))); v.Find.Text = "big/model-1"; var press = new KeyEventArgs(Keyboard.PrimaryDevice, new Quiet(), 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent }; v.Find.RaiseEvent(press); Is("按回车加上，已经勾好", Names(v).Single() == "big/model-1" && Row(v, "big/model-1").IsChecked == true && v.Find.Text == ""); Is("能存，名字按地址起", v.Store() == null && set.Shops[2].Name == "relay.example.com" && set.Shops[2].Models.Single() == "big/model-1", set.Shops.Last().Name); Draw(Sheet.Frame(d), 640, 900, "add-other"); Free(d); File.Delete(file);

        // 价
        Func<string, string, long, string, DateTime, double> price = (who, m, reads, coin, when) => Math.Round(Money.Price(who, new Turn { By = m, In = reads, Out = 1000000 }, coin, when) ?? -1, 4); var day = new DateTime(2026, 12, 25); Is("价：几家对得上官网", price("google", "gemini-4-carbon", 1000000, "USD", day) == 24 && price("openai", "gpt-6-luna", 100000, "USD", day) == 0.51 && price("anthropic", "x-opus-5-6", 1000000, "USD", day) == 24 && price("anthropic", "x-sonnet-5-6", 1000000, "USD", day) == 12, price("openai", "gpt-6-luna", 100000, "USD", day)); Is("价：特别长的贵一些", price("openai", "gpt-6.3-astra", 1000000, "USD", day) == 76); Is("价：谷歌年底前的半价到期自己恢复", price("google", "gemini-3.8-flash", 1000000, "USD", day) == 4.5 && price("google", "gemini-3.8-flash", 1000000, "USD", new DateTime(2027, 1, 2)) == 9); Is("价：不是官方的、不认识的不猜", price("", "gemini-4-neon", 1, "USD", day) == -1 && price("google", "gemini-9", 1, "USD", day) == -1 && price("deepseek", "deepseek-v4-pro", 1, "CNY", day) == -1); Is("价：换算成人民币", price("google", "gemini-4-neon", 1000000, "CNY", day) == 120);
    }
    class Quiet : PresentationSource { protected override CompositionTarget GetCompositionTargetCore() { return null; } public override Visual RootVisual { get; set; } public override bool IsDisposed { get { return false; } } }

    // ---- 贴图 ----
    static Bitmap Plain(int w, int h) { var b = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb); using (var g = Graphics.FromImage(b)) { g.Clear(System.Drawing.Color.White); g.FillRectangle(System.Drawing.Brushes.SteelBlue, w / 8, h / 8, w / 3, h / 3); } return b; }
    /// 假装剪贴板里有这张图，按一次粘贴。真的剪贴板从头到尾不碰
    static void Stick(TextBox to, Bitmap b) { Clips.Has = () => b != null; Clips.Files = () => null; Clips.Read = () => b; ApplicationCommands.Paste.Execute(null, to); }
    static List<Button> Faces(Panel strip) { return strip.Children.OfType<Grid>().Select(g => (Button)g.Children[0]).ToList(); }
    static List<Button> Crosses(Panel strip) { return strip.Children.OfType<Grid>().Select(g => (Button)g.Children[1]).ToList(); }
    static void Circle(MarkView m, double x, double y, double r) { var s = Ring((float)x, (float)y, (float)r, (float)r / 2); m.Down(new System.Windows.Point(s[0].X, s[0].Y)); foreach (var p in s.Skip(1)) m.Drag(new System.Windows.Point(p.X, p.Y)); m.Up(); }
    static bool Orange(Bitmap b) { for (int x = 0; x < b.Width; x++) for (int y = 0; y < b.Height; y++) { var q = b.GetPixel(x, y); if (q.R > 230 && q.G > 60 && q.G < 130 && q.B < 100) return true; } return false; }

    static void Paste(Bitmap shot) {
        // 一张图：发什么、存什么
        var small = new Pic(Plain(400, 300)); Is("贴的小图：发一张，放大过", small.Build().Count == 1 && !small.Zooms && small.Small().Count == 1 && small.Pasted && !small.Whole); using (var b = Load(small.Build()[0])) Is("没圈就是干净的图", b.Width == 800 && !Orange(b), b.Size); small.Strokes.Add(Ring(200, 150, 60, 40)); using (var b = Load(small.Build()[0])) Is("圈的线跟着贴的图一起发", Orange(b)); using (var b = Load(small.Small()[0])) Is("存的小图也带着线", Orange(b) && b.Width == 400, b.Size);
        var large = new Pic(Plain(3000, 2000)); Is("贴的大图没圈：只发一张", large.Build().Count == 1 && !large.Zooms); large.Strokes.Add(Ring(600, 500, 200, 100)); var two = large.Build(); Is("贴的大图圈了：圈的地方另外放大一张", large.Zooms && two.Count == 2); using (var b = Load(two[0])) Is("大图缩到 2560", b.Width == 2560, b.Size); using (var b = Load(two[1])) Is("放大的只是圈的那块", b.Width < 1400 && Orange(b), b.Size); using (var b = Load(large.Small()[0])) Is("存进历史的缩到 640", b.Width == 640, b.Size);
        using (var clear = new Bitmap(20, 20)) using (var flat = Clips.Flat(clear)) Is("透明的图垫成白的", flat.GetPixel(5, 5).ToArgb() == System.Drawing.Color.White.ToArgb());
        using (var pale = new Bitmap(30, 20)) using (var m = new MemoryStream()) { // 剪贴板里可能放着什么。只做一份样子，不放进真的剪贴板
            pale.Save(m, System.Drawing.Imaging.ImageFormat.Png); var d = new System.Windows.Forms.DataObject(); Is("空的不算图", !Clips.Shows(d)); d.SetData(System.Windows.Forms.DataFormats.Bitmap, Plain(300, 200)); Is("截图工具放的图认得出", Clips.Shows(d)); using (var b = Clips.Pick(d)) Is("拿得到，大小对", b.Width == 300 && b.Height == 200, b.Size); d.SetData("PNG", false, m); using (var b = Clips.Pick(d)) Is("有 PNG 就用 PNG，透明的变白", b.Width == 30 && b.GetPixel(3, 3).R == 255, b.Size); d.SetData(System.Windows.Forms.DataFormats.UnicodeText, "表格"); Is("又有字又有图：当文字贴", !Clips.Shows(d)); var broken = new System.Windows.Forms.DataObject(); broken.SetData("PNG", false, new MemoryStream(new byte[] { 1, 2, 3 })); Is("坏的图不出错", Clips.Pick(broken) == null); }
        // 怎么跟模型说
        Func<Turn, string> told = t => { var f = new Fake { Reply = (n, s) => Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]") }; var cs = new Settings { Now = { Url = f.Url, Model = "m" } }; cs.Now.SetKey(KEY); Ask(new Client(cs), t); return f.Bodies[0]; };
        var q = new Turn { Question = "问" }; q.Pictures.Add("data:image/png;base64,AAAA"); q.Pasted.Add(false); Is("只贴一张：说是贴进来的", told(q).Contains("图是我贴进来的。") && !told(q).Contains("屏幕上框选"));
        q = new Turn { Question = "问", Marked = true }; for (int i = 0; i < 4; i++) q.Pictures.Add("data:image/png;base64,AAAA"); q.Pasted.AddRange(new[] { false, true, false }); string say = told(q); Is("截图和贴图一起：每张都说清楚", say.Contains("第 1 张图是我从屏幕上框选截下来的") && say.Contains("第 2 张图是我贴进来的") && say.Contains("第 3 张图是把前一张里我圈的地方放大了") && say.Contains("第 4 张图是我贴进来的") && say.Contains("圈的是重点"));

        // 提问画面
        var set = new Settings { Now = { Url = "https://api.deepseek.com" } }; double k = shot.Width / 1280.0; Draft sent = null; var v = new AskView(shot, k, set); v.Send += d => sent = d; Pic opened = null; v.Big += p => opened = p;
        Clips.Has = () => false; int read = 0; Clips.Read = () => { read++; return null; }; v.Input.Text = "字"; v.Tip(true); Is("不粘贴就不看剪贴板", read == 0); v.Input.Text = "";
        Stick(v.Input, Plain(300, 200)); Is("粘贴图片：出现小图，能发", v.Thumbs.Children.Count == 1 && v.Thumbs.IsVisible == v.IsVisible && v.Thumbs.Visibility == Visibility.Visible && v.Sees && v.Box == null && Chips(v) == Visibility.Visible && v.Input.Text == ""); Is("贴了图：小提示说收到", v.Ghost.Contains("图收到啦"), v.Ghost); Draw(v, v.Width, v.Height, "paste-ask");
        v.Go(null); Is("只有贴的图、没打字：解释一下", sent.Text == "解释一下" && sent.Pics.Count == 1 && sent.Pics[0].Pasted);
        Frame(v, 60, 130, 580, 300, k); Stick(v.Input, Plain(900, 200)); Is("框的和贴的能一起，框的在前面", v.Thumbs.Children.Count == 3); v.Go("总结"); Is("一起发", sent.Text == "总结" && sent.Pics.Count == 3 && !sent.Pics[0].Pasted && sent.Pics[1].Pasted); Click(Faces(v.Thumbs)[0]); Is("点小图：打开屏幕上框的那张", opened != null && !opened.Pasted && opened.Area == v.Box.Value);
        var mv = new MarkView(opened, 1280, 720, k); Is("框的那块放大了，放得下", mv.Sheet.Width <= 1160.5 && mv.Sheet.Height <= 590.5 && mv.Sheet.Width > opened.Area.Width / k, mv.Sheet); Circle(mv, 300, 150, 80); Draw(mv, 1280, 720, "paste-big"); v.Redraw(); Is("大图上圈的，屏幕上也有", v.Strokes.Count == 1 && v.Strokes[0].All(p => v.Box.Value.Contains((int)p.X, (int)p.Y)), v.Strokes.Count); Is("撤销一笔", mv.Undo() && v.Strokes.Count == 0 && !mv.Undo()); Circle(mv, 300, 150, 80); mv.Down(new System.Windows.Point(20, 20)); mv.Drag(new System.Windows.Point(9000, 9000)); mv.Up(); Is("画出图外就贴着边", v.Strokes.Count == 2 && v.Strokes[1].Max(p => p.X) < v.Box.Value.Right); mv.Down(new System.Windows.Point(5, 5)); mv.Up(); Is("在图上点一下不算画", v.Strokes.Count == 2); v.Redraw(); Draw(v, v.Width, v.Height, "paste-both");
        bool gone = false; mv.Done += () => gone = true; mv.Leave(); Is("关掉大图，圈的留着", gone && v.Strokes.Count == 2); Click(Crosses(v.Thumbs)[1]); Is("点 × 去掉贴的一张", v.Thumbs.Children.Count == 2 && v.Field.Pics.Count == 1 && v.Box != null); Click(Crosses(v.Thumbs)[0]); Is("点 × 去掉框的：框和圈都没了", v.Box == null && v.Strokes.Count == 0 && v.Thumbs.Children.Count == 1 && v.Sees);
        v.All.IsChecked = true; Click2(v.All); Is("整个屏幕也有小图", v.Thumbs.Children.Count == 2); Click(Crosses(v.Thumbs)[0]); Is("去掉它就是关掉“整个屏幕”", v.All.IsChecked == false && v.Thumbs.Children.Count == 1); Click(Crosses(v.Thumbs)[0]); Is("全去掉：又是单纯提问", !v.Sees && v.Thumbs.Visibility == Visibility.Collapsed && Chips(v) == Visibility.Hidden);
        for (int i = 0; i < 8; i++) Stick(v.Input, Plain(200, 200)); Is("最多贴 6 张，多了会说", v.Field.Pics.Count == 6 && v.Thumbs.Children.OfType<TextBlock>().Any(t => t.Text.Contains("6 张"))); Stick(v.Input, null); Is("剪贴板里不是图就不管", v.Field.Pics.Count == 6); v.Field.Wipe();
        using (var uhd = Plain(3840, 2160)) { var w = Stopwatch.StartNew(); for (int i = 0; i < 5; i++) Look.Face(new Pic(uhd, null, new List<IList<PointF>>()), new Rectangle(0, 0, 3840, 2160), 300); log.WriteLine("     4K 整屏缩成小图：" + w.ElapsedMilliseconds / 5 + " 毫秒一次"); }
        var rest = new AskView(shot, k, set, null, new Draft { Text = "写了一半", Search = false }); Is("接着问：写了一半的带过来，开关和上次一样", rest.Input.Text == "写了一半" && rest.Web.IsChecked == false); Is("提示说的是回到答案", Under(rest).OfType<TextBlock>().Any(t => t.Text.Contains("Esc 回到答案")) && Under(v).OfType<TextBlock>().Any(t => t.Text.Contains("Esc 退出")));
        var low = new AskView(shot, k, set); Draw(low, low.Width, low.Height, "ask-low0"); Frame(low, 300, low.Height - 330, 900, low.Height - 215, k); bool before = low.Panel.VerticalAlignment == VerticalAlignment.Bottom; for (int i = 0; i < 6; i++) Stick(low.Input, Plain(900, 200)); Is("小图撑高了输入框，也不压住框的地方", low.Panel.VerticalAlignment == VerticalAlignment.Top || low.Panel.ActualHeight < 215 - Math.Min(70, low.Height / 12), before + " " + low.Panel.ActualHeight); low.Field.Wipe();

        // 答案窗口
        var a = new AnswerView(set); Draft next = null; int more = 0; a.Ask += d => next = d; a.More += () => more++; var one = new Turn { Question = "看看这两张" }; one.Add("好的，左边是旧的，右边是新的。"); a.Begin(one, new[] { Look.Source(shot), Look.Source(shot) }); a.Finish(null); Stick(a.Input, Plain(300, 200)); Stick(a.Input, Plain(700, 200)); Is("追问也能贴图", a.Field.Pics.Count == 2 && a.Hint.Contains("图收到啦"), a.Hint); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "paste-answer");
        Click(Crosses(a.Field.Strip)[0]); a.Go(); Is("追问没打字也能发，发完清空", next.Text == "解释一下" && next.Pics.Count == 1 && a.Field.Pics.Count == 0 && a.Field.Strip.Visibility == Visibility.Collapsed); Is("发完提示变回来", a.Hint.Contains("刚才那张图"), a.Hint); Click(a.Snap); Is("截图按钮", more == 1 && a.Snap.IsEnabled); a.Working(true, "正在写"); Is("还在写的时候按不了", !a.Snap.IsEnabled && (string)a.Snap.ToolTip == "等它写完再截"); a.Working(false, "");

        // 历史：每一问存自己的图，旧文件照样能开
        var t1 = Q("一", 1); t1.Add("答"); t1.Small.Add("甲"); var t2 = Q("二"); t2.Add("答"); var t3 = Q("三", 2); t3.Add("答"); t3.Small.AddRange(new[] { "乙", "丙" }); var r = new Record { When = 1 }; r.Keep(new[] { t1, t2, t3 }.Select(Said.Of).ToList()); Past.Where = Path.Combine(dir, "history-paste"); try { Past.Save(r); var back = Past.Load()[0]; var talk = back.Talk(); Is("每一问找回自己的图", talk[0].Small.Single() == "甲" && talk[1].Small.Count == 0 && string.Join("", talk[2].Small) == "乙丙" && back.Faces.First() == "甲"); Is("哪几问附过图也记得", talk[0].Lost && !talk[1].Lost && talk[2].Lost); back.Keep(talk.Select(Said.Of).ToList()); Past.Save(back); Is("接着问再存一遍，图不会丢", Past.Load()[0].Faces.Count() == 3 && Past.Load()[0].Talk()[2].Lost); } finally { Directory.Delete(Past.Where, true); }
        var old = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Record>("{\"When\":5,\"Pictures\":[\"甲\"],\"Turns\":[{\"Question\":\"旧\",\"Answer\":\"答\"},{\"Question\":\"旧追问\",\"Answer\":\"答\"}]}").Talk(); Is("上一版的历史照样能开", old[0].Small.Single() == "甲" && old[0].Lost && !old[1].Lost && old[1].Small.Count == 0);
    }
    static T Free<T>(T e) where T : FrameworkElement { var b = e.Parent as Border; if (b != null) b.Child = null; return e; }

    /// 整个程序走一遍。只在没有桌面的后台会话里跑，屏幕上看不到
    static void Whole(Bitmap shot) {
        if (Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        Settings.Where = Path.Combine(dir, "settings-hub.json"); Past.Where = Path.Combine(dir, "history-hub"); if (Directory.Exists(Past.Where)) Directory.Delete(Past.Where, true); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var f = new Fake(); var set = new Settings { Now = { Model = "m" } }; bool seen = true; Func<bool> figure = null; var hub = new Hub(set) { Grab = r => { seen = figure(); return new Bitmap(shot, r.Size).Clone(new Rectangle(System.Drawing.Point.Empty, r.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb); } }; figure = () => hub.pet.IsVisible; hub.pet.Away = () => 0; hub.pet.Hour = () => 12; hub.client.Who = u => "deepseek"; hub.client.Purse = u => new Uri(new Uri(f.Url), "/user/balance"); f.PurseCode = "500 X";
        hub.Open(true); Is("没填接口：打开设置", hub.deskWin.IsVisible); var area = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea; Is("小人在右下角", hub.pet.IsVisible && hub.pet.Left + hub.pet.Width > area.Width * 0.8 / hub.Scale && hub.pet.Top + hub.pet.Height <= area.Bottom / hub.Scale, hub.pet.Left + "," + hub.pet.Top); hub.Start(); Is("没 Key 时不截图，回到设置", hub.ask == null && hub.desk.Said.Contains("接口填好"), hub.desk.Said);
        set.Now.SetKey(KEY); set.Now.Url = f.Url; hub.Start(); Pump(200); Is("截图后进入提问", hub.ask != null && hub.ask.IsVisible && !hub.deskWin.IsVisible); Is("截图时小人不在画面里", !seen && !hub.pet.IsVisible); hub.view.Quit(); Pump(100); Is("退出后小人回来", hub.pet.IsVisible); Is("退出后什么都没发", hub.ask == null && f.Bodies.Count == 0);
        f.Reply = (n, s) => { Fake.Sse(s, Fake.D("第一")); Thread.Sleep(n == 1 ? 1500 : 0); Fake.Raw(s, "data: " + Fake.D("次" + n) + "\n\ndata: " + Fake.Searched + "\n\ndata: [DONE]\n\n"); };
        var spot = new System.Windows.Point(0, 0); hub.pet.Press(spot); hub.pet.Release(spot); Pump(100); Is("点一下小人就提问", hub.ask != null); Click(Key1(hub.view, "×")); Pump(60); Is("点 × 退出，什么都没发，小人回来", hub.ask == null && f.Bodies.Count == 0 && hub.pet.IsVisible);
        { var pet = hub.pet; IntPtr h = new System.Windows.Interop.WindowInteropHelper(pet).Handle; double x0 = pet.Left + pet.Width / 2, y0 = pet.Top + pet.Height * Pet.Foot; hub.tray.Names(); Func<string> says = () => hub.tray.Menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Select(i => i.Text).First(i => i.Contains("大小")); Is("菜单里写着怎么调", says().Contains("Ctrl"), says());
            SendMessage(h, 0x20A, new IntPtr(-120 << 16), IntPtr.Zero); Pump(50); Is("真的滚轮消息：没按 Ctrl 不变", pet.Zoom == 1); for (int i = 0; i < 3; i++) SendMessage(h, 0x20A, new IntPtr((-120 << 16) | 8), IntPtr.Zero); Pump(50); Is("真的滚轮消息：窗口跟着变小，脚不动", pet.Zoom == 0.7 && Math.Abs(pet.ActualWidth - Pet.Side * 0.7) < 1 && Math.Abs(pet.Width - Pet.Side * 0.7) < 1 && Math.Abs(pet.Left + pet.Width / 2 - x0) < 1.5 && Math.Abs(pet.Top + pet.Height * Pet.Foot - y0) < 1.5, pet.Zoom + " " + pet.ActualWidth + " " + pet.Left + "," + pet.Top);
            Is("大小存下来", Until(() => Settings.Load().PetSize == 0.7, 3000), Settings.Load().PetSize); hub.tray.Names(); Is("菜单里能恢复", says().Contains("70%"), says()); hub.tray.Menu.Items.Cast<System.Windows.Forms.ToolStripItem>().First(i => i.Text.Contains("大小")).PerformClick(); Is("点了就恢复，也存下来", pet.Zoom == 1 && Math.Abs(pet.ActualWidth - Pet.Side) < 1 && Until(() => Settings.Load().PetSize == 1, 3000), pet.ActualWidth); }
        hub.pet.Press(spot); hub.pet.Release(spot); Pump(100); hub.view.Go("总结"); hub.answerWin.Hide(); Is("还在回答", hub.answer.Busy || Until(() => hub.answer.Busy, 500)); Is("小人在想，再开始写", hub.pet.Life.Lively && Until(() => hub.pet.Life.Clip == "write", 1400), hub.pet.Life.Clip); hub.pet.Press(spot); hub.pet.Release(spot); Is("还在写又收起来了：点一下是叫回答案", hub.answerWin.IsVisible && hub.ask == null); Until(() => !hub.answer.Busy, 5000); Is("答完小人跳一下", Until(() => hub.pet.Life.Clip == "jump", 1500), hub.pet.Life.Clip); Past.Delete(null); f.Clear(); hub.Start(); Pump(100);
        Frame(hub.view, 200, 150, 500, 350, 1); Pen(hub.view, Ring(300, 250, 60, 40), 1); hub.view.Go(null); Is("答案窗口出来", hub.answerWin.IsVisible && hub.ask == null); Is("第一个字先出来", Until(() => hub.answer.Last.Answer == "第一", 1400), hub.answer.Last.Answer); Is("还在回答", hub.answer.Busy);
        hub.Start(); Pump(60); Is("再问时答案先收起", !hub.answerWin.IsVisible); hub.view.All.IsChecked = true; set.Now.Facts["m"] = new About { Mind = Mind.Of("deepseek", "m"), Level = "off" }; hub.view.Go("解释一下"); Is("新问题答完", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "第一次2" && hub.answer.Last.Question == "解释一下", hub.answer.Last.Answer + hub.answer.Last.Note);
        Is("问了新的，旧的在后台答完，存进历史", Until(() => Past.Load().Count == 2, 5000) && Past.Load()[0].Turns[0].Answer == "第一次1" && Past.Load()[0].Turns[0].Note == "" && Past.Load()[0].Pictures.Count == 1, Past.Load().Count); Is("旧回答没串进来", hub.answer.Last.Answer == "第一次2" && hub.answer.Last.Note == ""); Is("框里圈了重点会说明，只发一张", f.Bodies[0].Contains("圈的是重点") && f.Bodies[0].Split(new[] { "data:image/" }, 0).Length == 2 && !f.Bodies[0].Contains("整个屏幕，")); Is("新问题不带旧的", !f.Bodies[1].Contains("圈的是重点") && f.Bodies[1].Contains("图是我现在的整个屏幕")); Is("思考程度按这个模型记着的来", f.Bodies[0].Contains("\"type\":\"enabled\"") && f.Bodies[1].Contains("\"type\":\"disabled\"")); set.Now.Facts.Clear();
        hub.answer.Input.Text = "接着说"; hub.answer.Go(); Is("追问", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "第一次3" && f.Bodies[2].Contains("解释一下") && f.Bodies[2].Contains("data:image/")); 
        Is("后台那个答好了，小人说一声", hub.bubble.Says == "答好了/点我看", hub.bubble.Says); hub.pet.Press(spot); hub.pet.Release(spot); Pump(60); Is("点小人先看它", hub.answer.Last.Answer == "第一次1" && hub.bubble.Says == "" && hub.ask == null); hub.chat.Reopen(Past.Load().First(r => r.Turns.Last().Question == "接着说")); hub.pet.Press(spot); hub.pet.Release(spot); Pump(60); Is("有答案时点一下是问新的，答案先收起", !hub.answerWin.IsVisible && hub.ask != null); Click(Key1(hub.view, "×")); Pump(60); Is("退出后答案还在", hub.answerWin.IsVisible && hub.answer.Last.Question == "接着说");
        var kept = Past.Load(); Is("追问存进同一条，没框就没有图", kept.Count == 2 && kept[0].Turns.Count == 2 && kept[0].Turns[1].Question == "接着说" && kept[0].Pictures.Count == 0);
        hub.ShowPast(); Is("历史列出来", Until(() => hub.past.Count == 2, 3000) && hub.past.IsVisible && !hub.answer.IsVisible); Click(Under(hub.past).OfType<Button>().Where(b => b.Content is DockPanel).ElementAt(1)); Is("打开旧的一条", hub.answer.IsVisible && hub.answer.Last.Question == "解释一下" && hub.answer.Last.Answer == "第一次1");
        f.Clear(); hub.answer.Input.Text = "旧的接着问"; hub.answer.Go(); Is("旧的能接着问，只带文字", Until(() => !hub.answer.Busy, 5000) && f.Bodies[0].Contains("现在已经看不到了") && f.Bodies[0].Contains("旧的接着问") && !f.Bodies[0].Contains("data:image")); kept = Past.Load(); Is("接着问的存回原来那条，图还在", kept.Count == 2 && kept[0].Turns.Count == 2 && kept[0].Turns[0].Question == "解释一下" && kept[0].Pictures.Count == 1);
        hub.ShowPast(); Until(() => hub.past.Count == 2, 3000); var bin = Under(hub.past).OfType<Button>().Where(b => (b.Content as string) == "×" && b.ToolTip as string == "删掉这一条").First(); Click(bin); Click(bin); Is("删掉正开着的那条：答案也清掉", Until(() => hub.past.Count == 1, 3000) && Past.Load().Count == 1 && hub.answer.Last == null, hub.past.Count + " " + Past.Load().Count + " " + (hub.answer.Last == null ? "空" : hub.answer.Last.Question) + " " + bin.Content);
        hub.Start(); Pump(60); hub.view.Go("总结"); Until(() => !hub.answer.Busy, 5000); Is("新问题回到答案页", hub.answer.IsVisible && !hub.past.IsVisible && Past.Load().Count == 2); hub.ShowPast(); Until(() => hub.past.Count == 2, 3000); var all0 = Key1(hub.past, "全部清空"); Click(all0); Click(all0); Is("全部清空后什么都不剩", Until(() => hub.past.Count == 0, 3000) && Directory.GetFiles(Past.Where).Length == 0);
        hub.Start(); Pump(60); hub.view.Go("总结"); Until(() => !hub.answer.Busy, 5000); Is("单纯提问：不带图，也不说有图", !f.Bodies[f.Bodies.Count - 1].Contains("data:image") && !f.Bodies[f.Bodies.Count - 1].Contains("图是我") && hub.answer.Hint == "接着问，我听着呢", hub.answer.Hint); set.Pet = false; hub.OpenDesk(); hub.Start(); Pump(60); hub.view.Quit(); Pump(60); Is("关掉小人就一直不出现", !hub.pet.IsVisible); set.Pet = true; hub.Start(); Pump(60); hub.view.Quit(); Pump(60); Is("再打开就回来", hub.pet.IsVisible);
        Pump(200); Is("查不到余额时只写花费", hub.answer.Told == "用了 3,500 个 token", hub.answer.Told); f.PurseCode = "200 OK"; f.Purse = "{\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"32.10\"}]}"; hub.answer.Input.Text = "钱"; hub.answer.Go(); Is("答完显示还剩多少", Until(() => hub.answer.Told == "用了 3,500 个 token　账户还剩 ¥32.10", 5000), hub.answer.Told);
        int gets = f.Gets.Count; f.Reply = (n, s) => { Fake.Head(s, "401 X", "application/json"); Fake.Raw(s, "{}"); }; hub.answer.Input.Text = "x"; hub.answer.Go(); Is("出错后不卡住", Until(() => !hub.answer.Busy, 5000)); Is("出错时小人举书挡脸", Until(() => hub.pet.Life.Clip == "peek_book", 1500), hub.pet.Life.Clip); Pump(100); Is("出错时不查余额", f.Gets.Count == gets); hub.answerWin.Close(); Is("关窗口只是收起", !hub.answerWin.IsVisible); hub.OpenDesk(); hub.deskWin.Close(); hub.OpenDesk(); Is("还能再打开", hub.deskWin.IsVisible);
        var w = Stopwatch.StartNew(); int beats = 0; var beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) }; beat.Tick += delegate { beats++; }; f.Reply = (n, s) => { Fake.Head(s, "200 OK", "text/event-stream"); for (int i = 0; i < 300; i++) { Fake.Raw(s, "data: " + Fake.D("这是一段比较长的回答，看看会不会卡。\\n\\n") + "\n\n"); Thread.Sleep(5); } Fake.Raw(s, "data: [DONE]\n\n"); };
        beat.Start(); hub.answer.Input.Text = "长"; hub.answer.Go(); bool done = Until(() => !hub.answer.Busy, 20000); beat.Stop(); log.WriteLine("     长回答：" + w.ElapsedMilliseconds + " 毫秒，界面跳了 " + beats + " 下"); Is("长回答时界面不卡", done && beats > w.ElapsedMilliseconds / 100, beats);
        f.Clear(); f.Reply = (n, r) => { Fake.Head(r, "200 OK", "text/event-stream"); Fake.Raw(r, "data: " + Fake.D("好") + "\n\ndata: [DONE]\n\n"); }; hub.Start(); Pump(100); var last = hub.view; string first = last.Ghost; Is("提示过几秒自己换一句", Until(() => last.Ghost != first, 7500), first); last.All.IsChecked = true; Click2(last.All); Pen(last, Ring(300, 250, 60, 40), 1); last.Go(null); string after = last.Ghost;
        Is("整屏上直接圈：发整屏和放大的重点", Until(() => !hub.answer.Busy, 5000) && f.Bodies.Count == 1 && f.Bodies[0].Split(new[] { "data:image/" }, 0).Length == 3 && f.Bodies[0].Contains("第 2 张图是我圈的地方") && f.Bodies[0].Contains("圈的是重点"), f.Bodies.Count); Is("历史只留圈的那一块", Past.Load()[0].Pictures.Count == 1); Pump(6500); Is("关掉提问后提示不再换", last.Ghost == after, last.Ghost);
        hub.deskWin.Hide(); hub.Hot = (m, v) => false; hub.Open(true); Is("快捷键被占用：开机启动也要弹出来说", hub.deskWin.IsVisible && hub.desk.Said.Contains("被别的软件占用"), hub.desk.Said); hub.deskWin.Hide(); hub.Hot = (m, v) => true; hub.Open(false); Is("填好了再打开：不弹设置，小人在", !hub.deskWin.IsVisible && hub.pet.IsVisible); set.Pet = false; hub.Open(true); Is("小人关着，开机启动也不弹", !hub.deskWin.IsVisible); hub.Open(false); Is("小人关着，自己打开就弹设置，免得以为没反应", hub.deskWin.IsVisible); set.Pet = true;
        f.Clear(); hub.Start(); Pump(100); hub.view.All.IsChecked = true; Click2(hub.view.All); hub.view.Go(null); int tiles = Pictures.Tiles(System.Windows.Forms.Screen.PrimaryScreen.Bounds.Size).Count; Is("整屏没圈：说明后面是切开的", Until(() => !hub.answer.Busy, 5000) && f.Bodies[0].Split(new[] { "data:image/" }, 0).Length == 2 + tiles && f.Bodies[0].Contains("切成的小块") == tiles > 0, tiles);
        // 接着问，再截一张
        f.Clear(); hub.answer.Input.Text = "那这个呢"; string was = hub.answer.Last.Question; double left = hub.answerWin.Left = 33; Click(hub.answer.Snap); Pump(100); Is("答案里点截图：答案收起来，定住屏幕", hub.ask != null && !hub.answerWin.IsVisible && hub.view.Input.Text == "那这个呢"); Stick(hub.view.Input, Plain(300, 200)); hub.view.Quit(); Pump(80); Is("退出就回到答案，什么都没发，写的和贴的都还在", hub.ask == null && hub.answerWin.IsVisible && f.Bodies.Count == 0 && hub.answer.Input.Text == "那这个呢" && hub.answer.Field.Pics.Count == 1 && hub.answer.Last.Question == was);
        Click(hub.answer.Snap); Pump(100); Is("再截一次，贴的图也跟过去", hub.view.Field.Pics.Count == 1 && hub.answer.Field.Pics.Count == 0); Frame(hub.view, 200, 150, 500, 350, 1); Click(Faces(hub.view.Thumbs)[0]); Pump(100); Is("点小图：盖住屏幕看大图", hub.big != null && hub.big.IsVisible && hub.big.Owner == hub.ask && !hub.pet.IsVisible); Circle(hub.mark, 200, 100, 60); hub.Start(); Is("看大图时按快捷键不会乱", hub.big != null); hub.mark.Leave(); Pump(80); Is("关掉大图：圈的留在框里", hub.big == null && hub.ask != null && hub.view.Strokes.Count == 1 && !hub.pet.IsVisible);
        hub.view.Web.IsChecked = false; hub.view.Go(null); Is("接着同一次对话问", Until(() => !hub.answer.Busy, 5000) && f.Bodies.Count == 1 && f.Bodies[0].Contains("那这个呢") && f.Bodies[0].Contains("切成的小块") == tiles > 0 && f.Bodies[0].Contains("第 1 张图是我从屏幕上框选截下来的") && f.Bodies[0].Contains("第 2 张图是我贴进来的") && hub.answer.Last.Question == "那这个呢", f.Bodies.Count); Is("答案窗口留在原来的地方", hub.answerWin.IsVisible && hub.answerWin.Left == left, hub.answerWin.Left); var both = Past.Load()[0]; Is("存在同一条历史里，图也存了", both.Turns.Count == 2 && both.Turns[1].Pictures.Count == 2 && both.Pictures.Count == 0);
        Click(hub.answer.Snap); Pump(80); Is("开关记得上次的选择", hub.view.Web.IsChecked == false); hub.ask.Close(); Pump(150); Is("Alt+F4 也是回到答案", hub.ask == null && hub.answerWin.IsVisible); Stick(hub.answer.Input, Plain(500, 300)); Click(Faces(hub.answer.Field.Strip)[0]); Pump(100); Is("答案窗口里贴的图也能点开", hub.big != null && hub.big.Owner == hub.answerWin); Circle(hub.mark, 200, 100, 60); hub.big.Close(); Pump(80); Is("圈的留着，小人回来", hub.big == null && hub.answer.Field.Pics[0].Strokes.Count == 1 && hub.pet.IsVisible); f.Clear(); hub.answer.Go(); Is("贴图追问发出去", Until(() => !hub.answer.Busy, 5000) && f.Bodies[0].Contains("图是我贴进来的") && f.Bodies[0].Contains("圈的是重点") && hub.answer.Last.Question == "解释一下");
        hub.ShowPast(); Until(() => hub.past.Count > 0, 3000); Click(Under(hub.past).OfType<Button>().Where(b => b.Content is DockPanel).Last()); f.Clear(); Click(hub.answer.Snap); Pump(80); Frame(hub.view, 200, 150, 500, 350, 1); hub.view.Go("总结"); Is("从历史里打开的也能再截图接着问", Until(() => !hub.answer.Busy, 5000) && f.Bodies.Count == 1 && f.Bodies[0].Contains("data:image") && hub.answer.Hint.Contains("刚才那张图"), hub.answer.Hint);
        // 换供应商
        var g = new Fake(); var pa = Seller("甲", f.Url, "m1"); var pb = Seller("乙", g.Url, "m2", "m3"); set.Shops.Clear(); set.Keep(pa); set.Keep(pb); set.Using = pa.Id; hub.OpenDesk(); hub.deskWin.Hide(); f.Clear(); f.Reply = (n, s) => { if (n == 1) Fake.Sse(s, Fake.D("甲答"), Fake.End, "[DONE]"); else { Fake.Head(s, "402 X", "application/json"); Fake.Raw(s, "{}"); } }; g.Reply = (n, s) => { Fake.Sse(s, Fake.D("乙")); Thread.Sleep(n == 2 ? 600 : 0); Fake.Raw(s, "data: " + Fake.D("答") + "\n\ndata: " + Fake.End + "\n\ndata: [DONE]\n\n"); };
        hub.Start(); Pump(80); hub.view.Go("总结"); hub.answer.Pick.Refresh(); Until(() => !hub.answer.Busy, 5000); hub.answer.Input.Text = "再说"; hub.answer.Go(); Is("欠费：说清楚，给一个换家的按钮", Until(() => !hub.answer.Busy, 5000) && Word(hub.answer, "换成 乙 再试") != null && pa.Owes); Click(Word(hub.answer, "换成 乙 再试")); Is("换家再试：同一句重新问，前面的带着", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "乙答" && g.Bodies.Count == 1 && g.Bodies[0].Contains("甲答") && g.Bodies[0].Contains("再说") && hub.answer.From == "换成 m2 回答", hub.answer.Last.Answer + hub.answer.From); Is("两处名字都变了，也存下来了", hub.answer.Pick.Says == "m2" && set.Now == pb && Settings.Load().Now.Name == "乙"); Is("历史里只有一条", Past.Load()[0].Turns.Count == 2 && Past.Load()[0].Turns[1].By == "m2");
        hub.answer.Input.Text = "慢慢说"; hub.answer.Go(); Until(() => hub.answer.Last.Answer == "乙", 3000); hub.Use(pb, "m3"); Is("写到一半换模型：这句不受影响", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "乙答" && hub.answer.Last.By == "m2" && hub.answer.Pick.Says == "m3"); hub.answer.Input.Text = "下一句"; hub.answer.Go(); Until(() => !hub.answer.Busy, 5000); Is("下一句才用新的", g.Bodies.Last().Contains("\"model\":\"m3\"") && hub.answer.Last.By == "m3");
        hub.Start(); Pump(80); hub.view.Pick.Open = true; Pump(60); Is("提问画面里能点开菜单", hub.view.Pick.Open); hub.view.Pick.Open = false; hub.Use(pa, "m1"); Is("在提问画面里换", hub.view.Pick.Says == "m1" && hub.answer.Pick.Says == "m1"); hub.OpenDesk(); Is("从提问画面打开设置：盖在上面", hub.deskWin.IsVisible && hub.deskWin.Topmost && hub.ask != null); hub.view.Quit(); Pump(60); Is("退出提问后设置不再抢在最前", !hub.deskWin.Topmost); hub.deskWin.Hide();
        Sheet.Leaving = true; hub.Shut(); File.Delete(Settings.Where); Directory.Delete(Past.Where, true);
    }

    static List<string> Texts(DependencyObject d) { return Under(d).OfType<TextBlock>().Select(t => t.Text).ToList(); }
    static List<Button> Cards(Hub hub) { return Under(hub.past).OfType<Button>().Where(b => b.Content is DockPanel).ToList(); }

    /// 回答到一半：点小人只收起或叫回答案；去问新的，旧的在后台答完。每一问分两截回答，什么时候给由测试定
    static void Behind(Bitmap shot) {
        if (Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        Settings.Where = Path.Combine(dir, "settings-behind.json");
        Past.Where = Path.Combine(dir, "history-behind");
        if (Directory.Exists(Past.Where)) Directory.Delete(Past.Where, true);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var f = new Fake { PurseCode = "500 X" };
        const string Names = "甲乙丙丁戊己庚";
        var one = Names.ToDictionary(c => c, c => new ManualResetEvent(false));
        var two = Names.ToDictionary(c => c, c => new ManualResetEvent(false));
        f.Reply = (n, s) => {
            string body;
            lock (f) body = f.Bodies[n - 1];
            char c = Names.OrderByDescending(x => body.LastIndexOf("问" + x)).First();
            one[c].WaitOne(20000);
            if (c == '丙') { Fake.Head(s, "500 X", "application/json"); Fake.Raw(s, "{}"); return; }
            Fake.Sse(s, Fake.D(c + "一"));
            two[c].WaitOne(20000);
            Fake.Raw(s, "data: " + Fake.D("二") + "\n\ndata: " + Fake.End + "\n\ndata: [DONE]\n\n");
        };
        var set = new Settings { Now = { Model = "m" } };
        set.Now.SetKey(KEY);
        set.Now.Url = f.Url;
        var hub = new Hub(set) {
            Hot = (m, v) => true,
            Grab = r => new Bitmap(shot, r.Size).Clone(new Rectangle(System.Drawing.Point.Empty, r.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb)
        };
        hub.pet.Away = () => 0;
        hub.pet.Hour = () => 12;
        hub.client.Purse = u => new Uri(new Uri(f.Url), "/user/balance");
        var spot = new System.Windows.Point(0, 0);
        Action tap = () => { hub.pet.Press(spot); hub.pet.Release(spot); Pump(60); };
        Action<string> ask = q => { hub.Start(); Pump(60); hub.view.Go(q); Pump(60); };
        Func<string, Said> find = q => Past.Load().SelectMany(r => r.Turns).FirstOrDefault(t => t.Question == q);
        Func<int> busy = () => Texts(hub.past).Count(t => t.StartsWith("正在回答…"));
        hub.Open(true);

        ask("问甲");
        tap();
        Is("还在想：点一下只收起，不提问", hub.answer.Busy && !hub.answerWin.IsVisible && hub.ask == null);
        tap();
        Is("再点一下叫回来，还是那一问", hub.answerWin.IsVisible && hub.ask == null && hub.answer.Last.Question == "问甲" && f.Bodies.Count == 1);
        hub.ShowPast();
        Is("历史里看得到它正在回答", Until(() => hub.past.Count == 1 && busy() == 1, 3000), hub.past.Count);
        tap();
        Is("停在历史页时也是收起", !hub.answerWin.IsVisible && hub.ask == null);
        tap();
        Is("叫回来的是答案", hub.answer.IsVisible && !hub.past.IsVisible);

        ask("问乙");
        Is("还在想就去问新的：两个一起跑", Until(() => f.Bodies.Count == 2, 3000) && hub.answer.Last.Question == "问乙" && hub.answer.Busy);
        hub.ShowPast();
        Is("两个都在历史最上面，新的在前", Until(() => busy() == 2, 3000) && Texts(Cards(hub)[0]).Contains("问乙") && Past.Load().Count == 0, busy());
        Click(Cards(hub)[1]);
        Is("点开后台那个：接着看它回答", hub.answer.IsVisible && hub.answer.Busy && hub.answer.Last.Question == "问甲" && !hub.answer.Snap.IsEnabled);
        one['甲'].Set();
        Is("它写的字出来了，小人跟着写", Until(() => hub.answer.Last.Answer == "甲一", 3000) && Until(() => hub.pet.Life.Clip == "write", 3000), hub.pet.Life.Clip);
        one['乙'].Set();
        two['乙'].Set();
        Is("换到后台的答完就存好", Until(() => find("问乙") != null, 5000) && find("问乙").Answer == "乙一二" && find("问乙").Note == "");
        Is("窗口里的不受影响，也没串", hub.answer.Busy && hub.answer.Last.Question == "问甲" && hub.answer.Last.Answer == "甲一" && hub.pet.Life.Lively);

        tap();
        two['甲'].Set();
        Is("收着的时候答完了", Until(() => !hub.answer.Busy, 5000) && !hub.answerWin.IsVisible && find("问甲").Answer == "甲一二");
        tap();
        Is("还没看过：点一下先给看", hub.answerWin.IsVisible && hub.ask == null && hub.answer.Last.Answer == "甲一二");
        tap();
        Is("看过了：点一下才是提问", hub.ask != null);
        hub.view.Quit();
        Pump(60);

        hub.answer.Input.Text = "问庚";
        hub.answer.Go();
        hub.ShowPast();
        Is("追问时，历史里那一条不会变成两条", Until(() => busy() == 1, 3000) && hub.past.Count == 2 && Texts(Cards(hub)[0]).Contains("问甲"), hub.past.Count);
        ask("问丙");
        one['庚'].Set();
        two['庚'].Set();
        Is("追问也在后台答完，存回原来那条", Until(() => find("问庚") != null, 5000) && find("问庚").Answer == "庚一二" && Past.Load().Count == 2 && Past.Load()[0].Turns.Count == 2);

        ask("问丁");
        one['丙'].Set();
        Is("后台出错了：历史里留着，写明原因", Until(() => find("问丙") != null, 5000) && find("问丙").Note.StartsWith("没答上来：") && find("问丙").Answer == "", find("问丙") == null ? "没有" : find("问丙").Note);
        Is("不打扰窗口里的", hub.answer.Busy && hub.answer.Last.Question == "问丁" && Word(hub.answer, "再试一次") == null);
        hub.ShowPast();
        Until(() => hub.past.Count == 4, 3000);
        Click(Cards(hub)[1]);
        Is("点开能看到原因", hub.answer.Last.Question == "问丙" && !hub.answer.Busy && Texts(hub.answer).Any(t => t.StartsWith("没答上来：")));
        Draw2(hub, "behind-missed");
        hub.ShowPast();
        Until(() => hub.past.Count == 4, 3000);
        var bin = Under(hub.past).OfType<Button>().First(b => b.ToolTip as string == "删掉这一条");
        Click(bin);
        Click(bin);
        one['丁'].Set();
        two['丁'].Set();
        Pump(500);
        Is("删掉正在回答的：不会答完又冒出来", find("问丁") == null && Past.Load().Count == 3, Past.Load().Count);

        ask("问戊");
        one['戊'].Set();
        Until(() => hub.answer.Last.Answer == "戊一", 3000);
        ask("问己");
        hub.ShowPast();
        Is("历史页开着", Until(() => busy() == 2, 3000), busy());
        Sheet.Leaving = true;
        hub.Shut();
        Is("退出程序：后台写了一半的也留下", find("问戊") != null && find("问戊").Answer == "戊一" && find("问戊").Note == "停下了。" && find("问己") == null);
        two['戊'].Set();
        one['己'].Set();
        two['己'].Set();
        Pump(200);
        File.Delete(Settings.Where);
        Directory.Delete(Past.Where, true);
    }
    /// 把答案窗口里的样子画下来
    static void Draw2(Hub hub, string name) {
        var c = (FrameworkElement)hub.answerWin.Content;
        c.UpdateLayout();
        var t = new RenderTargetBitmap((int)(c.ActualWidth * 1.5), (int)(c.ActualHeight * 1.5), 144, 144, PixelFormats.Pbgra32);
        t.Render(c);
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(t));
        using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f);
    }

    /// 设置文件：看得懂、只写改过的、坏了不丢东西
    static void Kept() {
        string home = Path.Combine(dir, "settings-kept");
        if (Directory.Exists(home)) Directory.Delete(home, true);
        Directory.CreateDirectory(home);
        string file = Settings.Where = Path.Combine(home, "settings.json");
        Func<string> text = () => File.ReadAllText(file, Encoding.UTF8);
        Func<string[]> rest = () => Directory.GetFiles(home).Where(x => x != file).ToArray();

        var set = Settings.Load();
        Is("第一次打开，没有文件：不算坏", set.Trouble == "" && set.Shops.Count == 0 && rest().Length == 0);
        Is("什么都没改：是空的", set.Save() && text() == "{}\r\n", text());
        set.Size = 2;
        set.Search = false;
        set.Wide = 612.34567;
        set.Save();
        Is("一项一行，只写改过的", text() == "{\r\n  \"Search\": false,\r\n  \"Size\": 2,\r\n  \"Wide\": 612.35\r\n}\r\n", text());
        set.Size = 1;
        set.Search = true;
        set.Wide = 500;
        set.Save();
        Is("改回默认就不写了", text() == "{}\r\n", text());

        var a = new Shop { Name = "甲 & 'x' <\\u0026> \"引号\"", Url = "https://a.com/v1?x=1&y=2", Model = "m1", Models = { "m1", "m2" } };
        a.SetKey(KEY);
        a.Learn("m1", new Mind { Levels = { "low", "high" }, Usual = "high" });
        a.Learn("m2", new Mind());
        a.Choose("m1", "low");
        a.Saw("m1", true);
        a.Saw("m2", false);
        a.Owes = true;
        var b = new Shop { Url = "https://api.anthropic.com", Format = "anthropic", Model = "一个名字特别长的模型0", Models = Enumerable.Range(0, 12).Select(i => "一个名字特别长的模型" + i).ToList() };
        set.Keep(a);
        set.Keep(b);
        set.Use(b, "一个名字特别长的模型3");
        set.Pet = false; set.Walk = true; set.PetMoved = true; set.PetX = -120.5; set.PetY = 33; set.PetSize = 1.7;
        set.Mod = 1; set.Vk = 0x51; set.Whole = true; set.ShowThought = false; set.Coin = "USD"; set.High = 700; set.Tall = true;
        set.Save();
        string first = text();
        File.Copy(file, Path.Combine(dir, "settings-look.txt"), true);
        Is("短的写一行，长的拆开；网址看得懂", first.Contains("\"Models\": [\"m1\", \"m2\"]") && first.Contains("\r\n        \"一个名字特别长的模型3\",\r\n") && first.Contains("?x=1&y=2") && first.Contains("甲 & 'x' <"), first);
        Is("没有明文 Key，不该存的没存", !first.Contains(KEY) && !first.Contains("Owes") && !first.Contains("Trouble") && !first.Contains("Think\""), first);
        var back = Settings.Load();
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        Is("每一项读回来都一样", js.Serialize(back) == js.Serialize(set), js.Serialize(back) + " 应该是 " + js.Serialize(set));
        Is("Key 解得开；不能调思考的还是不能调", back.Shops[0].GetKey() == KEY && back.Shops[0].Mind("m2").Levels.Count == 0 && back.Now.Name == "Anthropic");
        back.Save();
        Is("再存一遍一个字不变", text() == first);
        File.WriteAllText(file, js.Serialize(set), new UTF8Encoding(false));
        back = Settings.Load();
        back.Save();
        Is("以前挤成一行的：照样读，存一次就变整齐", back.Trouble == "" && text() == first, text());
        File.WriteAllText(file, first, new UTF8Encoding(true));
        Is("记事本改过、带了标记的也能读", Settings.Load().Shops.Count == 2);
        Is("没留下别的文件", rest().Length == 0, string.Join(" ", rest()));

        File.WriteAllText(file, "{\"Size\":9,\"Wide\":-5,\"High\":0}");
        back = Settings.Load();
        Is("数字写过头：拉回能用的范围", back.Trouble == "" && back.Size == 2 && back.Wide > 300 && back.High > 250, back.Size + " " + back.Wide + " " + back.High);

        // 各种改坏了的样子：原样留一份，再从头来
        var gbk = Encoding.GetEncoding(936);
        var broken = new Dictionary<string, byte[]> {
            { "少了半截", Encoding.UTF8.GetBytes(first.Substring(0, first.Length / 2)) },
            { "多个逗号", Encoding.UTF8.GetBytes("{\r\n  \"Size\": 2,\r\n}") },
            { "类型不对", Encoding.UTF8.GetBytes("{\"Size\":\"大\"}") },
            { "供应商是空的", Encoding.UTF8.GetBytes("{\"Shops\":[null]}") },
            { "地址是空的", Encoding.UTF8.GetBytes("{\"Shops\":[{\"Id\":1,\"Url\":null}]}") },
            { "整个是空的", new byte[0] },
            { "编码不对", gbk.GetBytes(first) }
        };
        foreach (var x in broken) {
            File.WriteAllBytes(file, x.Value);
            back = Settings.Load();
            var kept = rest();
            bool same = kept.Length == 1 && File.ReadAllBytes(kept[0]).SequenceEqual(x.Value);
            Is("改坏了（" + x.Key + "）：原样留着，说清楚叫什么", same && back.Trouble.Contains(Path.GetFileName(kept[0])) && back.Shops.Count == 0, kept.Length + back.Trouble);
            back.Size = 0;
            Is("　之后照常能存，留的那份不动", back.Save() && Settings.Load().Size == 0 && Settings.Load().Trouble == "" && rest().Length == 1 && File.ReadAllBytes(rest()[0]).SequenceEqual(x.Value));
            foreach (string k in rest()) File.Delete(k);
        }

        File.WriteAllText(file, first, new UTF8Encoding(false));
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) {
            back = Settings.Load();
            Is("被别的软件占着：说清楚，不存，不盖掉", back.Trouble.Contains("挪不开") && !back.Save());
        }
        Is("　原来的一个字没动", text() == first && rest().Length == 0, string.Join(" ", rest()));
        Is("　放开以后再存：先把原来的留好", back.Save() && rest().Length == 1 && File.ReadAllText(rest()[0]) == first);
        foreach (string k in rest()) File.Delete(k);
        File.WriteAllText(file, first, new UTF8Encoding(false));
        var hold = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Task.Run(() => { Thread.Sleep(150); hold.Dispose(); });
        back = Settings.Load();
        Is("只占了一小会儿：等一下就读到了", back.Trouble == "" && back.Shops.Count == 2);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        Is("文件只读：说存不了，不留半截文件", !back.Save() && rest().Length == 0 && text() == first, string.Join(" ", rest()));
        File.SetAttributes(file, FileAttributes.Normal);
        Directory.Delete(home, true);
    }

    /// 答案窗口拉大拉小：八个方向、最小、记住、一下拉满再变回来
    static void Size(Bitmap shot) {
        if (Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        Settings.Where = Path.Combine(dir, "settings-size.json");
        Past.Where = Path.Combine(dir, "history-size");
        if (Directory.Exists(Past.Where)) Directory.Delete(Past.Where, true);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var f = new Fake { PurseCode = "500 X" };
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("答"), Fake.End, "[DONE]");
        var set = new Settings { Now = { Model = "m" } };
        set.Now.SetKey(KEY);
        set.Now.Url = f.Url;
        Func<Settings, Hub> open = s => {
            var x = new Hub(s) {
                Hot = (m, v) => true,
                Grab = r => new Bitmap(shot, r.Size).Clone(new Rectangle(System.Drawing.Point.Empty, r.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb)
            };
            x.client.Purse = u => new Uri(new Uri(f.Url), "/user/balance");
            x.Open(true);
            x.ShowPast();
            Pump(150);
            return x;
        };
        var hub = open(set);
        var w = hub.answerWin;
        var mouse = new System.Windows.Point(500, 300);
        hub.sizer.Mouse = () => mouse;
        // 真的在屏幕上占了哪里
        Func<Rect> real = () => {
            var p = w.PointToScreen(new System.Windows.Point(0, 0));
            return new Rect(p.X / hub.Scale, p.Y / hub.Scale, w.ActualWidth, w.ActualHeight);
        };
        Func<Rect, Rect, bool> same = (a, b) =>
            Math.Abs(a.Left - b.Left) < 1.5 && Math.Abs(a.Top - b.Top) < 1.5 && Math.Abs(a.Right - b.Right) < 1.5 && Math.Abs(a.Bottom - b.Bottom) < 1.5;
        Action<int, int, double, double> pull = (x, y, dx, dy) => {
            var g = hub.sizer.Grips.First(t => (Vector)t.Tag == new Vector(x, y));
            g.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0, 0));
            for (int i = 0; i < 2; i++) { // 分两下拖，看会不会越拖越偏
                mouse.Offset(dx / 2, dy / 2);
                g.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(dx / 2, dy / 2));
                Pump(20);
            }
            g.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(dx, dy, false));
            Pump(30);
        };
        var bad8 = new List<string>();
        foreach (var x in new[] { -1, 0, 1 }) foreach (var y in new[] { -1, 0, 1 }) {
            if (x == 0 && y == 0) continue;
            var r = real();
            pull(x, y, x * 40, y * -30);
            var want = new Rect(new System.Windows.Point(r.Left + (x < 0 ? -40 : 0), r.Top + (y < 0 ? 30 : 0)), new System.Windows.Point(r.Right + (x > 0 ? 40 : 0), r.Bottom - (y > 0 ? 30 : 0)));
            if (!same(real(), want)) bad8.Add(x + "," + y + "：" + real() + " 应该是 " + want);
            pull(x, y, x * -40, y * 30);
            if (!same(real(), r)) bad8.Add(x + "," + y + " 拉回去：" + real() + " 应该是 " + r);
        }
        Is("八个方向都能拉，对面不动", bad8.Count == 0, string.Join("；", bad8));
        var old = real();
        pull(-1, -1, 3000, 3000);
        Is("太小就停住，右下角不动", same(real(), new Rect(old.Right - Sizer.Narrow, old.Bottom - Sizer.Short, Sizer.Narrow, Sizer.Short)), real());
        pull(-1, -1, Sizer.Narrow - 620, Sizer.Short - 560);
        Is("大小存下来", Math.Abs(Settings.Load().Wide - (620 - Sheet.Edge * 2)) < 1.5 && Math.Abs(Settings.Load().High - (560 - Sheet.Edge * 2)) < 1.5 && !Settings.Load().Tall, Settings.Load().Wide + " " + Settings.Load().High);

        hub.past.UpdateLayout();
        Func<double, double, object> hit = (x, y) => w.InputHitTest(new System.Windows.Point(x, y));
        Func<object, Edge2> what = o => new Edge2(o);
        double e0 = Sheet.Edge, W = w.ActualWidth, H = w.ActualHeight;
        Is("边和角都抓得到，里外都行", new[] { hit(e0 - 3, H / 2), hit(e0 + 1, H / 2), hit(W - e0 + 3, H / 2), hit(W / 2, e0 - 3), hit(W / 2, H - e0 + 3) }.All(o => what(o).Side != null && (what(o).Side.Value.X == 0 || what(o).Side.Value.Y == 0))
            && what(hit(e0 + 4, e0 + 4)).Side == new Vector(-1, -1) && what(hit(W - e0 - 12, H - e0 - 12)).Side == new Vector(1, 1) && what(hit(W - e0 - 4, e0 + 4)).Side == new Vector(1, -1));
        var cross = Key1(hub.past, "×");
        var mid = cross.TranslatePoint(new System.Windows.Point(cross.ActualWidth / 2, cross.ActualHeight / 2), w);
        Is("没挡住 × 和里面的字", what(hit(mid.X, mid.Y)).Side == null && what(hit(W / 2, H / 2)).Side == null);

        var work = System.Windows.Forms.Screen.PrimaryScreen.WorkingArea;
        double top = work.Top / hub.Scale, low = work.Bottom / hub.Scale;
        Func<bool> full = () => Math.Abs(real().Top + Sheet.Edge - Sizer.Gap - top) < 1.5 && Math.Abs(real().Bottom - Sheet.Edge + Sizer.Gap - low) < 1.5;
        old = real();
        hub.sizer.Full();
        Pump(60);
        Is("一下拉到和屏幕一样高，宽窄不变", full() && Math.Abs(real().Width - old.Width) < 1.5 && Math.Abs(real().Left - old.Left) < 1.5 && Settings.Load().Tall, real() + " 屏幕 " + work);
        hub.sizer.Full();
        Pump(60);
        Is("再来一下变回来", same(real(), old) && !Settings.Load().Tall, real() + " 应该是 " + old);
        hub.sizer.Full();
        pull(-1, 0, -50, 0);
        Is("拉满时只拉宽：还是满的", full() && Math.Abs(real().Width - old.Width - 50) < 1.5 && Settings.Load().Tall && Math.Abs(Settings.Load().High - (560 - Sheet.Edge * 2)) < 1.5, real());
        hub.Start();
        Pump(80);
        hub.view.Go("问");
        Until(() => !hub.answer.Busy, 5000);
        Is("问新的也还是满的", full() && hub.answer.IsVisible, real());
        pull(0, 1, 0, -100);
        Is("自己拉矮了就不算满，按拉的记", !full() && !Settings.Load().Tall && Math.Abs(Settings.Load().High + Sheet.Edge * 2 - real().Height) < 1.5, real());

        // 先看那个位置点到的是什么，再在它上面按一下，第 n 下
        var nth = typeof(MouseButtonEventArgs).GetField("_count", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Action<double, double, int> press = (x, y, n) => {
            var e = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
            nth.SetValue(e, n);
            ((UIElement)hit(x, y)).RaiseEvent(e);
            Pump(60);
        };
        press(w.ActualWidth / 2, Sheet.Edge + 20, 1);
        Is("只点一下没反应", !full(), real());
        press(w.ActualWidth / 2, Sheet.Edge + 20, 2);
        Is("双击顶上空白处：拉满", full(), real());
        press(w.ActualWidth / 2, w.ActualHeight / 2, 2);
        Is("双击别处没反应", full(), real());
        var again = open(Settings.Load());
        w = again.answerWin;
        Is("关掉程序再打开，还是满的", full(), real());
        again.sizer.Full();
        Pump(60);
        Is("还能变回原来的高矮", !full() && Math.Abs(real().Height - Settings.Load().High - Sheet.Edge * 2) < 1.5 && real().Top >= top - 1.5, real());
        foreach (string x in Directory.GetFiles(dir, "settings-size-*.json")) File.Delete(x); // 上次没跑完剩下的
        File.WriteAllText(Settings.Where, "{\"Size\": 2,}");
        var lost = open(Settings.Load());
        string kept = Directory.GetFiles(dir, "settings-size-*.json").SingleOrDefault() ?? "没有";
        Is("设置文件坏了：一打开就在设置里说", lost.deskWin.IsVisible && lost.desk.Said.Contains(Path.GetFileName(kept)), lost.desk.Said);
        Draw(Free1(lost.deskWin), 640, 780, "settings-broken");
        File.Delete(kept);
        Sheet.Leaving = true;
        lost.Shut();
        again.Shut();
        hub.Shut();
        File.Delete(Settings.Where);
        if (Directory.Exists(Past.Where)) Directory.Delete(Past.Where, true);
    }
    /// 点到的是不是能拉的边。Side：哪一边，null 就不是
    class Edge2 {
        public readonly Vector? Side;
        public Edge2(object o) {
            for (var d = o as DependencyObject; d != null && Side == null; d = VisualTreeHelper.GetParent(d))
                if (d is System.Windows.Controls.Primitives.Thumb && ((FrameworkElement)d).Tag is Vector) Side = (Vector)((FrameworkElement)d).Tag;
        }
    }

    [STAThread] static int Main(string[] a) {
        if (a.Length > 0 && a[0] == "acp") return new FakeAgy(a[1]).Run();
        if (a.Length > 2 && a[0] == "judge") return Judge.Run(a[1], a[2], a.Length > 3 ? int.Parse(a[3]) : 1000);
        Agy.Find = () => null; Clips.Has = () => false; Clips.Files = () => null; // 不管这台电脑上有没有装、剪贴板里有什么，都不碰真的
        dir = AppDomain.CurrentDomain.BaseDirectory; string half = a.Length > 0 ? a[0] : ""; var others = new Dictionary<string, Process>(); if (half == "") foreach (string x in new[] { "2", "3", "4", "5", "6", "7", "8", "9", "10" }) others[x] = Process.Start(new ProcessStartInfo(typeof(Test).Assembly.Location, x) { UseShellExecute = false }); /* 分几路同时跑，互相不共用文件 */
        log = new StreamWriter(Path.Combine(dir, "result" + half + ".txt"), false, new UTF8Encoding(false)); Native.SetProcessDPIAware(); SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using (var raw = new Bitmap(Path.Combine(dir, "screen.png"))) using (var shot = raw.Clone(new Rectangle(0, 0, raw.Width, raw.Height), System.Drawing.Imaging.PixelFormat.Format24bppRgb)) if (half == "2") Part("整个程序", () => Whole(shot)); else if (half == "3") Part("后台回答", () => Behind(shot)); else if (half == "6") Part("拉窗口", () => Size(shot)); else if (half == "7") { Part("把关", Gates); Part("清单", Lists); Part("分问和做", Judging); Part("交给助手的界面", Boards); Part("走动开关", Keen); } else if (half == "8") Part("交给助手", () => Hands(shot)); else if (half == "9") Part("先读后写", () => Hands(shot, true)); else if (half == "10") Part("拖文件和说一声", () => Carry(shot)); else if (half == "4") { Part("界面", () => Ui(shot)); Part("贴图", () => Paste(shot)); Part("收文件", () => Take(shot)); } else if (half == "5") { Part("换模型", () => Swap(shot)); Part("三家的格式和模型列表", Kinds); } else { Part("OpenAI 格式", Api); Part("Anthropic 格式", Anth); Part("余额", Purse); Part("图片", () => Pics(shot)); Part("历史", () => Store(shot)); Part("设置文件", Kept); Part("剧情", Tale); Part("小人", Figure); }
        if (half != "") { log.WriteLine("=" + bad + "/" + all); log.Close(); return bad; } foreach (var o in others) { o.Value.WaitForExit(); string f2 = Path.Combine(dir, "result" + o.Key + ".txt"); var rest = File.ReadAllLines(f2); File.Delete(f2); foreach (var x in rest) if (x.StartsWith("=")) { bad += int.Parse(x.Substring(1).Split('/')[0]); all += int.Parse(x.Split('/')[1]); } else log.WriteLine(x); if (!rest.Any(x => x.StartsWith("="))) Is("第 " + o.Key + " 路没跑完", false); }
        log.WriteLine(bad == 0 ? "全部通过：" + all : "没通过：" + bad + " / " + all); log.Close(); return bad;
    }
}
