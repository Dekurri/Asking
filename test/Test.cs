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
    public Action<int, Stream> Reply; public string Url;
    public Fake() { l.Start(); Url = "http://127.0.0.1:" + ((IPEndPoint)l.LocalEndpoint).Port + "/v1"; new Thread(() => { while (true) { var c = l.AcceptTcpClient(); ThreadPool.QueueUserWorkItem(x => Serve(c)); } }) { IsBackground = true }.Start(); }
    void Serve(TcpClient c) {
        try { using (c) { var s = c.GetStream(); var head = new List<byte>(); while (head.Count < 4 || !(head[head.Count - 1] == 10 && head[head.Count - 3] == 10)) { int b = s.ReadByte(); if (b < 0) return; head.Add((byte)b); }
            string h = Encoding.ASCII.GetString(head.ToArray()); int len = int.Parse(System.Text.RegularExpressions.Regex.Match(h, @"(?i)content-length: (\d+)").Groups[1].Value), at = 0; var body = new byte[len]; while (at < len) at += s.Read(body, at, len - at);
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

static class Test {
    static int bad, all; static StreamWriter log; const string KEY = "sk-test-0123456789"; static string dir;
    static void Is(string name, bool ok, object got = null) { all++; if (!ok) bad++; log.WriteLine((ok ? "ok   " : "FAIL ") + name + (ok || got == null ? "" : "   得到：" + got)); log.Flush(); }
    static void Part(string name, Action a) { log.WriteLine("— " + name); try { a(); } catch (Exception e) { Is(name + " 没跑完", false, (e is AggregateException ? e.InnerException : e).ToString()); } }
    static Turn Q(string s, int pics = 0) { var t = new Turn { Question = s, Whole = true }; for (int i = 0; i < pics; i++) t.Pictures.Add("data:image/png;base64,AAAA"); return t; }
    static string Ask(Client c, Turn t, bool web = true, List<string> says = null, CancellationToken k = default(CancellationToken)) { return Ask(c, new[] { t }, web, says, k); }
    static string Ask(Client c, Turn[] t, bool web = true, List<string> says = null, CancellationToken k = default(CancellationToken)) {
        try { Task.Run(() => c.Ask(t, web, s => { if (says != null) lock (says) says.Add(s); }, k)).Wait(); return ""; } catch (AggregateException e) { var x = e.InnerException; return x is UserError ? x.Message : x is OperationCanceledException ? "停了" : "意外：" + x; }
    }
    static string Throws(Action a) { try { a(); return ""; } catch (UserError e) { return e.Message; } }

    static void Api() {
        var f = new Fake(); var set = new Settings { Url = f.Url, Model = "deepseek-flash" }; set.SetKey(KEY); Is("Key 加密后能解开", set.GetKey() == KEY); Is("存的不是明文", !set.Lock.Contains(KEY) && !set.Lock.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(KEY))));
        var c = new Client(set) { DeepSeek = u => true }; var says = new List<string>();
        f.Reply = (n, s) => { Fake.Sse(s, ": keep-alive", Fake.D("答案"), "{\"choices\":[{\"index\":0,\"delta\":{},\"server_tool_event\":{\"type\":\"call_started\",\"call\":{\"action\":{\"queries\":[\"今天的新闻\"]}}}}]}", Fake.D("是 **42**"), Fake.Searched, "[DONE]"); };
        var t = Q("这是什么？", 2); string e = Ask(c, t, true, says); string b = f.Bodies[0], h = f.Heads[0];
        Is("正常问答", e == "" && t.Answer == "答案是 **42**", e + t.Answer); Is("地址对", h.StartsWith("POST /v1/chat/completions ")); Is("带上了 Key", h.Contains("Authorization: Bearer " + KEY)); Is("Key 不在正文里", !b.Contains(KEY));
        Is("模型名", b.Contains("\"model\":\"deepseek-flash\"")); Is("开了搜索", b.Contains("\"tools\":[{\"type\":\"deepseek_web_search\"}]")); Is("打开了思考", b.Contains("\"thinking\":{\"type\":\"enabled\"}")); Is("两张图都发了", b.Split(new[] { "\"type\":\"image_url\"" }, 0).Length == 3); Is("说明了哪张是整屏", b.Contains("第 1 张图是我现在的整个屏幕"));
        Is("搜索时会显示在查什么", says.Contains("正在上网查：今天的新闻"), string.Join("|", says)); Is("记下搜了什么", t.Looked == "搜了：今天的新闻", t.Looked); Is("网页去重，坏地址不要", t.Sources.Count == 1 && t.Sources[0].Url == "https://example.com/a" && t.Sources[0].Title == "第一篇", t.Sources.Count);
        Is("用量", t.In == 3000 && t.Out == 500 && t.Hit == 1000); Is("花费：高峰", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0)) == "本次约 $0.0012", c.Cost(t, new DateTime(2026, 12, 23, 2, 0, 0))); Is("花费：周末半价", c.Cost(t, new DateTime(2026, 12, 26, 2, 0, 0)) == "本次约 $0.0006", c.Cost(t, new DateTime(2026, 12, 26, 2, 0, 0)));
        f.Clear(); var t2 = Q("再说说"); e = Ask(c, new[] { t, t2 }, false); b = f.Bodies[0];
        Is("追问带着上文和图", e == "" && b.Contains("这是什么？") && b.Contains("data:image/png") && b.Contains("答案是 **42**")); Is("搜索记录原样带回", b.Contains("\"server_tool_calls\":[{\"id\":\"keep-me\"}]")); Is("关掉联网就不带搜索", !b.Contains("deepseek_web_search"));
        f.Clear(); f.Reply = (n, s) => { string call = "{\"choices\":[{\"index\":0,\"delta\":{},\"server_tool_event\":{\"type\":\"call_started\",\"call\":{\"kind\":\"KIND\",\"action\":{ACT}}}}]}";
            Fake.Sse(s, "{\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"让我\"}}]}", "{\"choices\":[{\"index\":0,\"delta\":{\"reasoning_content\":\"想想\"}}]}", call.Replace("KIND", "deep_image_search").Replace("ACT", "\"type\":\"search\",\"queries\":[]"), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"search\",\"queries\":[\"甲\",\"乙\"]"), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"open_page\",\"url\":\"https://example.com/x\""), call.Replace("KIND", "deep_search").Replace("ACT", "\"type\":\"find_in_page\",\"url\":\"https://example.com/x\",\"pattern\":\"名字\""), Fake.D("好"), Fake.End, "[DONE]"); };
        t = Q("深"); says.Clear(); e = Ask(c, t, true, says); Is("深度搜索每一步都看得到", e == "" && string.Join("|", says) == "正在想…|正在想…|正在用图搜…|正在上网查：甲、乙|正在看网页：example.com|正在网页里找：名字|正在写…", string.Join("|", says)); Is("思考不混进答案", t.Answer == "好" && t.Thought == "让我想想"); Is("写明上网做了什么", t.Looked == "搜了：甲、乙；用图搜了 1 次；打开了 1 个网页", t.Looked);
        f.Clear(); f.Reply = (n, s) => Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]"); Ask(c, new[] { t, Q("追") }); Is("追问时带回思考", f.Bodies[0].Contains("\"reasoning_content\":\"让我想想\"")); Ask(new Client(set), new[] { t, Q("追") }); Is("别家不带", !f.Bodies[1].Contains("reasoning_content"));
        f.Clear(); Ask(c, new[] { Q("失败的那次"), Q("再问") }, false); Is("没回答的那轮不带空回答", !f.Bodies[0].Contains("\"assistant\""));
        foreach (var x in new[] { "401 X|接口不认这个 Key（401）", "402 X|余额不够", "404 X|检查接口格式、地址和模型名", "413 X|图太大", "429 X|等一会儿", "500 X|接口那边出错了", "302 X|接口出错了（302）" }) { var a = x.Split('|'); f.Reply = (n, s) => { Fake.Head(s, a[0], "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"bad " + KEY + " here\"}}"); }; e = Ask(c, Q("a")); Is("出错 " + a[0].Substring(0, 3) + " 说人话，不露 Key", e.Contains(a[1]) && !e.Contains(KEY) && e.Contains("***"), e); }
        f.Clear(); f.Reply = (n, s) => { if (n == 1) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"no tools\"}}"); } else Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]"); };
        t = Q("a", 1); e = Ask(c, t); Is("不让搜索时改成直接问，并说明", e == "" && f.Bodies.Count == 2 && !f.Bodies[1].Contains("deepseek_web_search") && t.Note == "这次没能联网搜索。", e + t.Note);
        f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "nonsense"); }; e = Ask(c, Q("a", 1)); Is("看不了图的模型", f.Bodies.Count == 3 && e.Contains("可能看不了图"), e);
        var o = new Client(set); f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "200 OK", "application/json"); Fake.Raw(s, "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"一次给完\"},\"finish_reason\":\"stop\"}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5}}"); };
        t = Q("a"); e = Ask(o, t); Is("别家接口：不带 DeepSeek 专用的东西", e == "" && t.Answer == "一次给完" && !f.Bodies[0].Contains("deepseek_web_search") && !f.Bodies[0].Contains("thinking"), e); Is("别家只报用量", o.Cost(t) == "用了 15 个 token", o.Cost(t));
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("写到一半")); t = Q("a"); e = Ask(c, t); Is("断线时留下已写的", e == "" && t.Answer == "写到一半" && t.Note.Contains("断线"), e + t.Note);
        f.Reply = (n, s) => Fake.Sse(s); Is("一个字没有就断", Ask(c, Q("a")).Contains("断线"));
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("嗯"), "{\"error\":{\"message\":\"boom " + KEY + "\"},\"choices\":[]}"); e = Ask(c, Q("a")); Is("中途报错", e.Contains("中途出错") && !e.Contains(KEY), e);
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("长"), "{\"choices\":[{\"delta\":{},\"finish_reason\":\"length\"}]}"); t = Q("a"); Ask(c, t); Is("太长没写完", t.Note.Contains("继续"));
        f.Reply = (n, s) => Fake.Sse(s, "{\"choices\":[{\"delta\":{},\"finish_reason\":\"content_filter\"}]}"); Is("被服务商拦下", Ask(c, Q("a")).Contains("没让它回答"));
        f.Reply = (n, s) => { Fake.Sse(s, Fake.D("嗯")); Thread.Sleep(3000); }; c.Patience = 400; var w = Stopwatch.StartNew(); e = Ask(c, Q("a")); Is("一直没动静会放弃", e.Contains("太久没回应") && w.ElapsedMilliseconds < 2000, e + w.ElapsedMilliseconds); c.Patience = 90000;
        var k = new CancellationTokenSource(500); w.Restart(); t = Q("a"); e = Ask(c, t, true, null, k.Token); Is("能马上停下，已写的还在", e == "停了" && w.ElapsedMilliseconds < 1500 && t.Answer == "嗯", e + w.ElapsedMilliseconds);
        set.Url = "http://127.0.0.1:1"; Is("连不上", Ask(c, Q("a")).Contains("连不上接口"));
        Is("地址：空的", Throws(() => Client.Address("", false)).Contains("还没填")); Is("地址：没加密的拒绝", Throws(() => Client.Address("http://example.com", false)).Contains("https")); Is("地址：乱写的", Throws(() => Client.Address("deepseek", true)).Contains("https")); Is("地址：补全", Client.Address("https://api.deepseek.com/", false).AbsoluteUri == "https://api.deepseek.com/chat/completions"); Is("地址：已经是全的", Client.Address("https://a.com/v1/chat/completions", false).AbsoluteUri == "https://a.com/v1/chat/completions");
    }

    static void Anth() {
        var f = new Fake(); var set = new Settings { Format = "anthropic", Url = f.Url, Model = "deepseek-flash" }; set.SetKey(KEY); var c = new Client(set); var says = new List<string>();
        Action<int, Stream> full = (n, s) => Fake.Events(s, Fake.Hello, Fake.Ping, Fake.Start("thinking", ",\"thinking\":\"\",\"signature\":\"\""), Fake.Delta("thinking_delta", "\"thinking\":\"嗯\""), Fake.Delta("signature_delta", "\"signature\":\"SIG\""), Fake.Stop,
            Fake.Start("text"), Fake.Text("我查一下。"), Fake.Stop, Fake.Start("server_tool_use", ",\"id\":\"st1\",\"name\":\"web_search\",\"input\":{}"), Fake.Delta("input_json_delta", "\"partial_json\":\"{\\\"query\\\":\""), Fake.Delta("input_json_delta", "\"partial_json\":\"\\\"今天的新闻\\\"}\""), Fake.Stop,
            Fake.Start("web_search_tool_result", ",\"tool_use_id\":\"st1\",\"content\":[{\"type\":\"web_search_result\",\"url\":\"https://example.com/z\",\"title\":\"没引用的\",\"encrypted_content\":\"ENC\"}]"), Fake.Stop,
            Fake.Start("text"), Fake.Text("答案"), Fake.Stop, Fake.Start("text"), Fake.Text("是 **42**"), Fake.Delta("citations_delta", "\"citation\":{\"type\":\"web_search_result_location\",\"url\":\"https://example.com/a\",\"title\":\"第一篇\",\"encrypted_index\":\"IDX\"}"), Fake.Stop, Fake.Over("end_turn"));
        f.Reply = full; var t = Q("这是什么？", 2); string e = Ask(c, t, true, says), b = f.Bodies[0], h = f.Heads[0];
        Is("正常问答", e == "" && t.Answer == "我查一下。\n\n答案是 **42**", e + t.Answer); Is("地址对", h.StartsWith("POST /v1/messages ")); Is("Key 放对地方", h.Contains("x-api-key: " + KEY) && !h.Contains("Authorization") && !b.Contains(KEY)); Is("带版本号", h.Contains("anthropic-version: 2023-06-01"));
        Is("必填的都有", b.Contains("\"max_tokens\":32000") && b.Contains("\"system\":\"") && !b.Contains("\"role\":\"system\"") && !b.Contains("stream_options") && !b.Contains("\"thinking\"")); Is("图片格式对", b.Split(new[] { "{\"type\":\"image\",\"source\":{\"type\":\"base64\",\"media_type\":\"image/png\",\"data\":\"AAAA\"}}" }, 0).Length == 3); Is("开了搜索", b.Contains("\"type\":\"web_search_20250305\",\"name\":\"web_search\""));
        Is("显示在查什么", says.Contains("正在上网查：今天的新闻"), string.Join("|", says)); Is("只列引用的网页", t.Sources.Count == 1 && t.Sources[0].Url == "https://example.com/a"); Is("用量算上缓存", t.In == 3000 && t.Hit == 1000 && t.Out == 500, t.In + " " + t.Hit + " " + t.Out); Is("不认识的服务商只报用量", c.Cost(t) == "用了 3,500 个 token", c.Cost(t));
        f.Clear(); e = Ask(c, new[] { t, Q("再说说") }); b = f.Bodies[0]; Is("追问原样带回搜索和思考", e == "" && b.Contains("\"signature\":\"SIG\"") && b.Contains("\"input\":{\"query\":\"今天的新闻\"}") && b.Contains("ENC") && b.Contains("IDX") && b.Contains("\"thinking\":\"嗯\"") && !b.Contains("\"json\""), b);
        f.Clear(); f.Reply = (n, s) => { if (n == 1) { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{\"type\":\"error\",\"error\":{\"type\":\"invalid_request_error\",\"message\":\"no tools\"}}"); } else Fake.Events(s, Fake.Start("text"), Fake.Text("好"), Fake.Stop, Fake.Over("end_turn")); };
        var t2 = Q("再问"); e = Ask(c, new[] { t, t2 }); b = f.Bodies[1]; Is("不让搜索时改成直接问", e == "" && t2.Note == "这次没能联网搜索。" && !b.Contains("web_search") && !b.Contains("ENC") && b.Contains("答案是 **42**"), e + t2.Note);
        f.Clear(); f.Reply = (n, s) => { if (n == 1) Fake.Events(s, Fake.Start("text"), Fake.Text("先查"), Fake.Stop, Fake.Start("server_tool_use", ",\"id\":\"st2\",\"name\":\"web_search\",\"input\":{}"), Fake.Stop, Fake.Over("pause_turn")); else Fake.Events(s, Fake.Start("text"), Fake.Text("查完了"), Fake.Stop, Fake.Over("end_turn")); };
        t = Q("a"); e = Ask(c, t); Is("搜得久会接着做完", e == "" && f.Bodies.Count == 2 && f.Bodies[1].Contains("st2") && t.Answer == "先查\n\n查完了" && t.Blocks.Count == 3 && t.Note == "", e + t.Answer);
        f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("写到一半")); t = Q("a"); e = Ask(c, t); Is("断线留下已写的，追问只带文字", e == "" && t.Note.Contains("断线") && t.Blocks == null, e + t.Note);
        f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("长"), Fake.Stop, Fake.Over("max_tokens")); t = Q("a"); Ask(c, t); Is("太长没写完", t.Note.Contains("继续") && t.Blocks == null);
        f.Reply = (n, s) => Fake.Events(s, Fake.Over("refusal")); Is("不肯回答", Ask(c, Q("a")).Contains("没让它回答")); f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), "{\"type\":\"error\",\"error\":{\"type\":\"overloaded_error\",\"message\":\"busy " + KEY + "\"}}"); e = Ask(c, Q("a")); Is("中途报错，不露 Key", e.Contains("中途出错") && e.Contains("busy") && !e.Contains(KEY), e);
        f.Reply = (n, s) => { Fake.Head(s, "401 X", "application/json"); Fake.Raw(s, "{\"error\":{\"message\":\"" + KEY + "\"}}"); }; e = Ask(c, Q("a")); Is("Key 不对", e.Contains("不认这个 Key") && !e.Contains(KEY), e);
        f.Clear(); f.Reply = (n, s) => { Fake.Head(s, "400 X", "application/json"); Fake.Raw(s, "{}"); }; e = Ask(c, Q("a", 1)); Is("看不了图的模型", e.Contains("可能看不了图") && f.Bodies.Count == 3 && f.Bodies[2].Contains("\"max_tokens\":4096"), e + f.Bodies.Count);
        f.Reply = (n, s) => { Fake.Head(s, "200 OK", "application/json"); Fake.Raw(s, "{\"type\":\"message\",\"content\":[{\"type\":\"text\",\"text\":\"一次给完\"}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":10,\"output_tokens\":5}}"); }; t = Q("a"); e = Ask(c, t); Is("一次给完的也行", e == "" && t.Answer == "一次给完" && t.In == 10, e);
        f.Clear(); f.Reply = full; var own = new Client(set) { DeepSeek = u => true }; t = Q("a"); Ask(own, t); Is("DeepSeek：打开思考，用它自己的搜索，按它的价算钱", f.Bodies[0].Contains("\"thinking\":{\"type\":\"enabled\"}") && f.Bodies[0].Contains("{\"type\":\"deepseek_web_search\",\"name\":\"deepseek_web_search\"}") && !f.Bodies[0].Contains("web_search_20250305") && own.Cost(t).StartsWith("本次约 $"), own.Cost(t));
        Func<string, string> at = u => Client.Address(u, true).AbsoluteUri; Is("地址补全", at("https://api.deepseek.com/anthropic") == "https://api.deepseek.com/anthropic/v1/messages" && at("https://a.com/v1/") == "https://a.com/v1/messages" && at("https://a.com/v1/messages") == "https://a.com/v1/messages");
    }

    static List<PointF> Ring(float x, float y, float rx, float ry) { return Enumerable.Range(0, 40).Select(i => new PointF(x + rx * (float)Math.Cos(i * .155), y + ry * (float)Math.Sin(i * .155))).ToList(); }
    static List<PointF> Line(float x, float y, float x2, float y2) { return Enumerable.Range(0, 20).Select(i => new PointF(x + (x2 - x) * i / 19, y + (y2 - y) * i / 19)).ToList(); }
    static Bitmap Load(string data) { return new Bitmap(new MemoryStream(Convert.FromBase64String(data.Substring(data.IndexOf(',') + 1)))); }
    static void Pics(Bitmap shot) {
        var size = new System.Drawing.Size(1920, 1080); var ring = Ring(500, 500, 100, 60); Is("圈是合上的", Marks.Closed(ring)); Is("划线不算圈", !Marks.Closed(Line(100, 500, 400, 502))); Is("点一下不算", Marks.Tiny(Line(5, 5, 7, 7)));
        var r = Marks.Region(ring, size); Is("圈住的范围", r.Contains(400, 440) && r.Contains(599, 559) && r.Width < 230, r); r = Marks.Region(Line(100, 500, 400, 502), size); Is("划线指上面那行字", r.Top < 470 && r.Bottom > 500 && r.Bottom < 520, r);
        r = Marks.Region(Ring(1915, 1075, 60, 40), size); Is("贴边不越界", r.Right <= 1920 && r.Bottom <= 1080, r); Is("叠着的算一块", Marks.Regions(new[] { Ring(500, 500, 100, 60), Ring(560, 520, 100, 60), Ring(1500, 200, 50, 50) }, size).Count == 2);
        var marks = new List<IList<PointF>> { Ring(400, 300, 120, 60) }; var a = Pictures.Build(shot, marks, false); var b = Pictures.Build(shot, marks, true); Is("整屏加圈住的", a.Count == 2); Is("只发圈里的：没有整屏", b.Count == 1); Is("没圈就只有整屏", Pictures.Build(shot, new List<IList<PointF>>(), true).Count == 1);
        using (var whole = Load(a[0])) using (var crop = Load(b[0])) { Is("整屏大小", whole.Width == Math.Min(2560, shot.Width), whole.Width); Is("小块放大了", crop.Width > 400 && crop.Width < shot.Width, crop.Width); var p = whole.GetPixel(520, 300); Is("整屏上有笔迹", p.R > 230 && p.G < 130, p); bool ink = false; for (int x = 0; x < crop.Width; x += 2) for (int y = 0; y < crop.Height; y += 2) { var q = crop.GetPixel(x, y); if (q.R > 240 && Math.Abs(q.G - 92) < 12 && Math.Abs(q.B - 53) < 12) ink = true; } Is("小块上没有笔迹", !ink); }
        using (var flat = new Bitmap(800, 600)) Is("纯色画面认得出", Shot.Blank(flat)); Is("正常画面不误判", !Shot.Blank(shot)); File.WriteAllBytes(Path.Combine(dir, "number.png"), Convert.FromBase64String(Pictures.Number("4827").Split(',')[1]));
    }

    static void Draw(FrameworkElement v, double w, double h, string name) {
        var g = new Grid { Width = w, Height = h, Background = Look.B(0xFFB8BEC8) }; g.Children.Add(v); g.Measure(new System.Windows.Size(w, h)); g.Arrange(new Rect(0, 0, w, h)); g.UpdateLayout(); Pump(120); g.UpdateLayout();
        var t = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32); t.Render(g); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f); g.Children.Clear();
    }
    static void Pump(int ms) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
    static bool Until(Func<bool> ok, int ms) { var w = Stopwatch.StartNew(); while (!ok()) { if (w.ElapsedMilliseconds > ms) return false; Pump(30); } return true; }
    static void Pen(AskView v, IList<PointF> s, double k) { v.Down(new System.Windows.Point(s[0].X / k, s[0].Y / k)); foreach (var p in s.Skip(1)) v.Drag(new System.Windows.Point(p.X / k, p.Y / k)); v.Up(); }

    static void Ui(Bitmap shot) {
        var set = new Settings { Url = "https://api.deepseek.com" }; double k = shot.Width / 1280.0; string sent = null; bool left = false; var v = new AskView(shot, k, set); v.Send += q => sent = q; v.Cancel += () => left = true;
        Is("没圈：不显示小图和“只发圈里的”", v.Thumbs.Visibility == Visibility.Collapsed && v.Only.Visibility == Visibility.Collapsed); Draw(v, v.Width, v.Height, "ask-plain");
        v.Go(null); Is("空的不发", sent == null); Pen(v, Line(10, 10, 12, 12), k); Is("点一下不留笔迹", v.Strokes.Count == 0);
        Pen(v, Ring(420 * (float)k, 250 * (float)k, 150 * (float)k, 40 * (float)k), k); Pen(v, Line(700 * (float)k, 200 * (float)k, 1000 * (float)k, 202 * (float)k), k); v.Input.Text = "这一段是什么意思？"; Is("圈了：两块小图，开关出来", v.Strokes.Count == 2 && v.Thumbs.Children.Count == 2 && v.Only.Visibility == Visibility.Visible, v.Thumbs.Children.Count); Draw(v, v.Width, v.Height, "ask-marked");
        Is("撤销一笔", v.Undo() && v.Strokes.Count == 1 && v.Thumbs.Children.Count == 1); v.Undo(); Is("撤销完就收起", v.Only.Visibility == Visibility.Collapsed && !v.Undo());
        v.Go(null); Is("发送打的字", sent == "这一段是什么意思？"); v.Go("总结"); Is("常用问题带上打的字", sent == "总结：这一段是什么意思？"); v.Input.Text = ""; v.Go("总结"); Is("常用问题一点就发", sent == "总结"); v.Quit(); Is("退出", left);
        Is("别家接口：联网开关是灰的", !new AskView(shot, k, new Settings { Url = "https://a.com/v1" }).Web.IsEnabled);

        var a = new AnswerView(set) { Cost = t => "本次约 $0.0008" }; string more = null, clip = null, open = null; int stops = 0, retries = 0; a.Ask += q => more = q; a.Copied = x => clip = x; a.Open = u => open = u; a.Stop += () => stops++; a.Retry += () => retries++;
        var one = Q("w/o gating 比完整版低多少？"); a.Begin(one, null); a.Working(true, "正在上网查：gating mechanism ablation"); one.Add("完整版是 **84.6**，去掉"); a.Refresh(); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "answer-busy"); a.Input.Text = "还有呢"; a.Go(); Is("在回答时不能再问", more == null);
        one.Add("门控以后是 **79.2**，低了 5.4。\n\n## 为什么\n1. 门控负责挑出有用的部分\n2. 去掉后噪声也混进来了\n   - 尤其是长文本\n\n可以看 `model.gate`，或者[论文原文](https://example.com/p)：\n```\nx = gate(x) * x\nreturn x\n```\n**结论**：门控有用。"); one.Sources.Add(new Source { Title = "Gating mechanisms explained", Url = "https://example.com/1" }); one.Sources.Add(new Source { Title = "一篇标题特别特别特别特别特别特别特别特别特别特别特别特别特别特别特别长的文章", Url = "https://example.com/2" });
        one.Words.AddRange(new[] { "gating mechanism ablation", "gated attention accuracy drop" }); one.ByPicture = 1; one.Opened = 2;
        a.Finish(null); Is("答完了可以追问", !a.Busy); a.Go(); Is("追问发出去，输入框清空", more == "还有呢" && a.Input.Text == ""); Draw(new Border { Child = Sheet.Frame(Free(a)), Width = 544, Height = 684 }, 580, 700, "answer-done");
        var two = Q("那残差呢？"); a.Begin(two, null); a.Working(true, "正在看…"); a.Finish("连不上接口。检查一下网络和接口地址。"); Draw(new Border { Child = Sheet.Frame(Free(a)), Width = 544, Height = 684 }, 580, 700, "answer-error");
        Is("复制时去掉记号", Prose.Plain("## 标题\n**重点** 1*2*3") == "标题\n重点 1*2*3", Prose.Plain("## 标题\n**重点** 1*2*3"));

        var doc = new System.Windows.Documents.FlowDocument(); Prose.Fill(doc, "前面\n```\nx=1\n```\n后面", 14, null); string got = new System.Windows.Documents.TextRange(doc.ContentStart, doc.ContentEnd).Text; Is("代码前后的顺序不乱", got.IndexOf("前面") < got.IndexOf("x=1") && got.IndexOf("x=1") < got.IndexOf("后面"), got);
        string file = Settings.Where = Path.Combine(dir, "settings-test.json"); File.Delete(file); var f = new Fake(); set = new Settings(); Is("什么都不预填", set.Url == "" && set.Model == "" && !set.Ready); var c = new Client(set) { DeepSeek = u => true }; var d = new SetView(set) { Try = () => c.Try("data:image/png;base64,AAAA", "4827"), Hotkey = (m, vk) => vk != 0x79 }; Draw(Sheet.Frame(d), 640, 580, "settings-empty"); Free(d);
        Is("没地址不让存", d.Store() == "还没填接口地址。", d.Store()); d.Enter("https://a.com", "m", ""); Is("没 Key 不让存", d.Store() == "还没填 Key。", d.Store()); d.Enter("http://a.com", "m", "k"); Is("地址不对会说", d.Store().Contains("https")); d.Enter("https://api.deepseek.com", "deepseek-flash", KEY); Is("存下来", d.Store() == null && File.Exists(file)); Is("文件里没有明文 Key", !File.ReadAllText(file).Contains(KEY)); var back = Settings.Load(); Is("再打开还在", back.GetKey() == KEY && back.Model == "deepseek-flash" && back.Vk == 0x78);
        Is("填好就能问", back.Ready && !back.Anthropic); d.Enter("https://b.com", "m2", KEY); Is("换了一家要重新填 Key", d.Store().Contains("重新填") && d.KeyBox == "" && set.Url == "https://api.deepseek.com"); d.Enter("https://b.com", "m2", KEY); Is("再填一次就收", d.Store() == null && set.Url == "https://b.com");
        d.Anth.IsChecked = true; d.Enter("https://b.com/anthropic", "m2", KEY); Is("换格式不用重填 Key", d.Store() == null && Settings.Load().Anthropic && Settings.Load().Format == "anthropic"); d.Fill(); Is("再打开还是这个格式", d.Anth.IsChecked == true);
        File.WriteAllText(file, "{\"Url\":\"https://api.deepseek.com\",\"Model\":\"deepseek-flash\",\"Lock\":\"\",\"Size\":2}"); back = Settings.Load(); Is("上一版预填的会清掉，别的设置还在", back.Url == "" && back.Model == "" && back.Size == 2 && !back.Anthropic); set.Format = "openai"; set.Url = "https://api.deepseek.com"; set.Model = "deepseek-flash"; d.Fill();
        d.Pressed(Key.F10, ModifierKeys.Control); Is("快捷键被占用会说，不改", d.KeySaid.Contains("占用") && set.Vk == 0x78); d.Pressed(Key.A, ModifierKeys.Shift); Is("太普通的键不收", d.KeySaid.Contains("要带上")); d.Pressed(Key.Q, ModifierKeys.Alt); Is("换快捷键", set.Mod == 1 && set.Vk == 0x51 && Settings.Load().Vk == 0x51 && SetView.KeyName(1, 0x51) == "Alt + Q"); set.Mod = 2; set.Vk = 0x78; d.Fill(); 
        f.Reply = (n, s) => Fake.Sse(s, Fake.D("4827"), Fake.End, "[DONE]"); set.Url = f.Url; string said = Task.Run(d.Try).Result; Is("测试：能看图能搜索", said == "连上了，能看图，能搜索", said); f.Reply = (n, s) => Fake.Sse(s, Fake.D("看不到"), Fake.End, "[DONE]"); string no = ""; try { Task.Run(d.Try).Wait(); } catch (AggregateException e) { no = e.InnerException.Message; } Is("测试：看不了图会说", no.Contains("可能看不了图"), no);
        c.DeepSeek = u => false; set.Format = "anthropic"; f.Reply = (n, s) => Fake.Events(s, Fake.Start("text"), Fake.Text("4827"), Fake.Stop, Fake.Over("end_turn")); no = Task.Run(d.Try).Result; Is("测试：没试过的搜索不打包票", no.Contains("能看图") && no.Contains("实际问一次"), no);
        set.Url = "https://api.deepseek.com/anthropic"; d.Fill(); d.Tell(said, Look.Good); var fr = Sheet.Frame(d); Draw(fr, 640, 580, "settings"); File.Delete(file);
    }
    static T Free<T>(T e) where T : FrameworkElement { var b = e.Parent as Border; if (b != null) b.Child = null; return e; }

    /// 整个程序走一遍。只在没有桌面的后台会话里跑，屏幕上看不到
    static void Whole(Bitmap shot) {
        if (Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        Settings.Where = Path.Combine(dir, "settings-hub.json"); var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; var f = new Fake(); var set = new Settings { Model = "m" }; var hub = new Hub(set) { Grab = r => new Bitmap(shot, r.Size).Clone(new Rectangle(System.Drawing.Point.Empty, r.Size), System.Drawing.Imaging.PixelFormat.Format24bppRgb) }; hub.client.DeepSeek = u => true;
        hub.Open(); Is("启动后打开设置", hub.deskWin.IsVisible); hub.Start(); Is("没 Key 时不截图，回到设置", hub.ask == null && hub.desk.Said.Contains("接口填好"), hub.desk.Said);
        set.SetKey(KEY); set.Url = f.Url; hub.Start(); Pump(200); Is("截图后进入提问", hub.ask != null && hub.ask.IsVisible && !hub.deskWin.IsVisible); hub.view.Quit(); Pump(100); Is("退出后什么都没发", hub.ask == null && f.Bodies.Count == 0);
        f.Reply = (n, s) => { Fake.Sse(s, Fake.D("第一")); Thread.Sleep(n == 1 ? 1500 : 0); Fake.Raw(s, "data: " + Fake.D("次" + n) + "\n\ndata: " + Fake.Searched + "\n\ndata: [DONE]\n\n"); };
        hub.Start(); Pump(100); hub.view.Go("总结"); Is("答案窗口出来", hub.answerWin.IsVisible && hub.ask == null); Is("第一个字先出来", Until(() => hub.answer.Last.Answer == "第一", 1400), hub.answer.Last.Answer); Is("还在回答", hub.answer.Busy);
        hub.Start(); Pump(60); Is("再问时答案先收起", !hub.answerWin.IsVisible); hub.view.Go("解释一下"); Is("新问题答完", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "第一次2" && hub.answer.Last.Question == "解释一下", hub.answer.Last.Answer + hub.answer.Last.Note);
        Pump(1700); Is("旧回答没串进来", hub.answer.Last.Answer == "第一次2" && hub.answer.Last.Note == ""); Is("新问题不带旧的", !f.Bodies[1].Contains("总结"));
        hub.answer.Input.Text = "接着说"; hub.answer.Go(); Is("追问", Until(() => !hub.answer.Busy, 5000) && hub.answer.Last.Answer == "第一次3" && f.Bodies[2].Contains("解释一下") && f.Bodies[2].Contains("data:image/")); 
        f.Reply = (n, s) => { Fake.Head(s, "401 X", "application/json"); Fake.Raw(s, "{}"); }; hub.answer.Input.Text = "x"; hub.answer.Go(); Is("出错后不卡住", Until(() => !hub.answer.Busy, 5000)); hub.answerWin.Close(); Is("关窗口只是收起", !hub.answerWin.IsVisible); hub.OpenDesk(); hub.deskWin.Close(); hub.OpenDesk(); Is("还能再打开", hub.deskWin.IsVisible);
        var w = Stopwatch.StartNew(); int beats = 0; var beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) }; beat.Tick += delegate { beats++; }; f.Reply = (n, s) => { Fake.Head(s, "200 OK", "text/event-stream"); for (int i = 0; i < 300; i++) { Fake.Raw(s, "data: " + Fake.D("这是一段比较长的回答，看看会不会卡。\\n\\n") + "\n\n"); Thread.Sleep(5); } Fake.Raw(s, "data: [DONE]\n\n"); };
        beat.Start(); hub.answer.Input.Text = "长"; hub.answer.Go(); bool done = Until(() => !hub.answer.Busy, 20000); beat.Stop(); log.WriteLine("     长回答：" + w.ElapsedMilliseconds + " 毫秒，界面跳了 " + beats + " 下"); Is("长回答时界面不卡", done && beats > w.ElapsedMilliseconds / 100, beats);
        Sheet.Leaving = true; hub.Shut(); File.Delete(Settings.Where);
    }

    [STAThread] static int Main(string[] a) {
        dir = AppDomain.CurrentDomain.BaseDirectory; log = new StreamWriter(Path.Combine(dir, "result.txt"), false, new UTF8Encoding(false)); Native.SetProcessDPIAware(); SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using (var raw = new Bitmap(Path.Combine(dir, "screen.png"))) using (var shot = raw.Clone(new Rectangle(0, 0, raw.Width, raw.Height), System.Drawing.Imaging.PixelFormat.Format24bppRgb)) { Part("OpenAI 格式", Api); Part("Anthropic 格式", Anth); Part("图片", () => Pics(shot)); Part("界面", () => Ui(shot)); Part("整个程序", () => Whole(shot)); }
        log.WriteLine(bad == 0 ? "全部通过：" + all : "没通过：" + bad + " / " + all); log.Close(); return bad;
    }
}
