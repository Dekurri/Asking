// 设置、供应商和一问一答的内容。用 Windows 自带的 csc 编译，所以只能用 C# 5 的写法。
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// 可以直接给用户看的错误
class UserError : Exception {
    public readonly bool Theirs; // 是这家供应商的问题，换一家可能就好
    public bool Blind;           // 可能是因为模型看不了图
    public UserError(string m, bool theirs = false) : base(m) { Theirs = theirs; }
}

class Settings {
    public int Mod = 2, Vk = 0x78; // Ctrl+F9
    public bool Search = true, Whole = false, ShowThought = true; // Whole：默认带上整个屏幕；ShowThought：答案上面显示思考过程
    public bool Think = true; // 1.2.1 以前的“深度思考”开关，只用来认旧设置。现在每个模型各记各的
    public bool Pet = true, PetMoved = false, Walk = false; public double PetX, PetY, PetSize = 1; // 桌面小人：显不显示、拖到了哪、自己走不走动、放大到几倍
    public int Size = 1;
    public string Coin = "CNY"; // 金额用什么货币显示：CNY 或 USD
    public double Wide = 500, High = 640; public bool Tall; // 答案窗口多大；Tall：拉到和屏幕一样高
    public int Using;                           // 正在用哪家
    public Aide Aide = new Aide();              // 交给助手时用的
    public List<Quick> Quicks = Quick.Ready(); // 我的按钮
    public List<Shop> Shops = new List<Shop>(); // 存了哪几家供应商。最长，写在文件最后

    public static string Where = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
    [ScriptIgnore] public string Trouble = ""; // 设置文件读不出来时，要告诉用户的话
    bool stuck;                                // 读不出来的文件还占着位置，没挪开之前不能存
    public static Settings Load() {
        if (!File.Exists(Where)) return new Settings();
        try { return Read(Text()); }
        catch (Exception) { // 不管是哪里坏了，都先把原来的留好
            var s = new Settings();
            string kept = Aside();
            s.stuck = kept == null;
            s.Trouble = s.stuck
                ? "settings.json 读不出来，也挪不开，可能正被别的软件打开着。关掉那个软件，再退出 Asking 重新打开。原来的内容没有动。"
                : "settings.json 读不出来，已经原样改名成 " + kept + "，里面的东西一样没少。要找回来：退出 Asking，把它改好，名字改回 settings.json，再打开。也可以直接在这里重新填。";
            return s;
        }
    }
    /// 正好被别的软件占着，就等一下再读。编码不对也算读不出来，不然中文会变成乱码存回去
    static string Text() {
        for (int i = 0; ; i++)
            try { return File.ReadAllText(Where, new UTF8Encoding(false, true)); }
            catch (IOException) { if (i == 4) throw; System.Threading.Thread.Sleep(100); }
    }
    static Settings Read(string text) {
        var js = new JavaScriptSerializer();
        var s = js.Deserialize<Settings>(text);
        if (s.Shops.Count == 0) { // 1.1.2 以前只能存一家，直接写在最外面
            var old = js.Deserialize<Shop>(text);
            bool ours = old.Lock.Length == 0 && old.Url == "https://api.deepseek.com"; // 第一版替用户预填的，不是用户自己填的
            if (old.Url.Length > 0 && !ours) s.Keep(old);
        }
        foreach (var p in s.Shops) {
            if (new object[] { p.Name, p.Format, p.Url, p.Lock, p.Models, p.Model, p.Facts }.Contains(null) || p.Facts.ContainsValue(null))
                throw new FormatException();
            p.Tidy();
            if (p.Name == Shop.Google) p.Name = Shop.Call(p.Url); // 1.2.0 还不认得谷歌，名字是一串网址
            if (!s.Think && p.Who == "deepseek") foreach (string m in p.Models) p.Choose(m, "off"); // 以前关掉了深度思考的，接着关
        }
        s.Think = true;
        if (s.Aide.Levels.ContainsValue(null) || s.Aide.Models.ContainsValue(null) || s.Aide.Model == null || s.Aide.Space == null || s.Aide.Who == null) throw new FormatException();
        if (s.Aide.Model.Length > 0) { if (!s.Aide.Models.ContainsKey(Agent.Agy.Id)) s.Aide.Models[Agent.Agy.Id] = s.Aide.Model; s.Aide.Model = ""; }
        if (!Gate.Fits(s.Aide.Space)) s.Aide.Space = "";
        if (s.Quicks.Any(q => q == null || q.Name == null || q.Say == null)) throw new FormatException();
        // 自己动手改的，可能写过头
        s.Size = Math.Max(0, Math.Min(2, s.Size));
        s.Wide = Math.Max(Sizer.Narrow - Sheet.Edge * 2, s.Wide);
        s.High = Math.Max(Sizer.Short - Sheet.Edge * 2, s.High);
        return s;
    }
    /// 读不出来的文件原样改个名字，返回新名字。改不了就是 null
    static string Aside() {
        string name = Path.GetFileNameWithoutExtension(Where) + "-读不出来-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".json";
        try { File.Move(Where, Path.Combine(Path.GetDirectoryName(Where), name)); return name; }
        catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
    public bool Save() {
        if (stuck && File.Exists(Where) && Aside() == null) return false;
        stuck = false;
        string text = Plain.Write(this), part = Where + ".part";
        bool ok = Put(() => { // 写完整了才换上，中途断电也不会只剩半个
            File.WriteAllText(part, text, new UTF8Encoding(false));
            if (File.Exists(Where)) File.Replace(part, Where, null); else File.Move(part, Where);
        }) || Put(() => File.WriteAllText(Where, text, new UTF8Encoding(false))); // 有的磁盘不让这样换，就直接写
        Put(() => File.Delete(part));
        return ok;
    }
    static bool Put(Action write) {
        try { write(); return true; }
        catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    readonly Shop none = new Shop();
    /// 正在用的这家。一家都没存时是个空的
    [ScriptIgnore] public Shop Now { get { return Shops.FirstOrDefault(p => p.Id == Using) ?? Shops.FirstOrDefault() ?? none; } }
    /// 存下这家。新的就加在最后，改过的已经在里面了
    public void Keep(Shop p) {
        p.Tidy();
        if (p.Model.Length > 0 && p.Models.Count == 0) p.Models.Add(p.Model);
        if (!p.Models.Contains(p.Model)) p.Model = p.Models.FirstOrDefault() ?? "";
        if (p.Name.Length == 0) p.Name = Shop.Call(p.Url);
        if (Shops.Contains(p)) return;
        p.Id = Shops.Select(q => q.Id).DefaultIfEmpty(0).Max() + 1;
        Shops.Add(p);
        if (Shops.Count == 1) Using = p.Id;
    }
    public void Use(Shop p, string model) { Using = p.Id; p.Model = model; }
    /// 删掉的正好在用，就换到第一家；编号会再用，要记清楚，免得以后新加的被当成正在用
    public void Drop(Shop p) { Shops.Remove(p); Using = Now.Id; }
    /// 这家用不了时，可以换成哪家。没有就是 null
    public Shop Other(Shop bad) { return Shops.FirstOrDefault(p => p != bad && p.Ready && !p.Owes); }
}

/// 交给助手时用的
class Aide {
    public string Space = "";                                                     // 默认的工作区。空的就是还没选，不替用户定
    public bool Listed;                                                           // 只做勾上的；平时在工作区里放手做
    public string Who = "";                                                       // 上次选了哪个助手
    public string Model = "";                                                     // 2.2.0 以前只有 agy，它用哪个模型记在这里
    public Dictionary<string, string> Models = new Dictionary<string, string>();  // 每个助手用哪个模型；没有的就用它自己定的
    public Dictionary<string, string> Levels = new Dictionary<string, string>();  // 每个模型想多深
    [ScriptIgnore] public Rule Rule { get { return Listed ? Rule.Listed : Rule.Folder; } }
}

/// 记下来的一个模型的事
class About {
    public Mind Mind;         // 服务商的列表里写的，思考能怎么调；没写就是 null，按名字认
    public string Level = ""; // 用户选了哪一档思考；空的就是没选过
    public bool? Sees;        // 测出来能不能看图；null 是还没测
}

/// 一家供应商：地址、Key，和勾上的几个模型
class Shop {
    public int Id;
    public string Name = "", Format = "openai", Url = "", Lock = ""; // Format：openai、anthropic 或 gemini
    public List<string> Models = new List<string>();
    public string Model = "";                                        // 上次用的是哪个模型
    public Dictionary<string, About> Facts = new Dictionary<string, About>();
    [ScriptIgnore] public bool Owes;                                 // 上次问的时候说余额不够

    /// 够不够去问：地址对、有模型名、有 Key（本机的接口可以没有）
    [ScriptIgnore] public bool Ready {
        get {
            try { return Model.Length > 0 && (Wire.Check(Url).IsLoopback || GetKey().Length > 0); }
            catch (UserError) { return false; }
        }
    }
    /// 是哪家官方的接口。中转站、本机的都是空的
    [ScriptIgnore] public string Who {
        get { Uri u; return Uri.TryCreate(Url.Trim(), UriKind.Absolute, out u) ? WhoIs(u) : ""; }
    }
    public static string WhoIs(Uri u) {
        switch (u.Host) {
            case "api.deepseek.com": return "deepseek";
            case "api.moonshot.cn": case "api.moonshot.ai": return "kimi";
            case "api.openai.com": return "openai";
            case "api.anthropic.com": return "anthropic";
            case Google: return "google";
        }
        return "";
    }
    /// 谷歌的 OpenAI 兼容地址不能联网搜索，换成它自己的格式，模型和 Key 都一样
    public void Tidy() {
        if (Who != "google" || Format != "openai") return;
        Format = "gemini";
        Url = "https://" + Google;
        Models = Models.Select(Wire.Bare).ToList();
        Model = Wire.Bare(Model);
    }

    // ---- 每个模型各记各的 ----
    About Fact(string model) {
        About a;
        if (!Facts.TryGetValue(model, out a)) Facts[model] = a = new About();
        return a;
    }
    public Mind Mind(string model) {
        About a;
        return Facts.TryGetValue(model, out a) && a.Mind != null ? a.Mind : global::Mind.Of(Who, model);
    }
    /// 现在用哪一档思考。没选过就是它平时的那档；这个模型不能调就是空的
    public string Level(string model) {
        About a;
        var mind = Mind(model);
        return Facts.TryGetValue(model, out a) && mind.Levels.Contains(a.Level) ? a.Level : mind.Usual;
    }
    public void Choose(string model, string level) { Fact(model).Level = level; }
    /// 接口说没有这一档：以后不再列出来
    public void Refuse(string model, string level) {
        var a = Fact(model);
        var m = Mind(model);
        a.Mind = new Mind { Levels = m.Levels.Where(x => x != level).ToList(), Usual = m.Usual == level ? "" : m.Usual, Off = m.Off, Adaptive = m.Adaptive };
        a.Level = "";
    }
    public void Learn(string model, Mind mind) { if (mind != null) Fact(model).Mind = mind; }
    public bool? Sees(string model) { About a; return Facts.TryGetValue(model, out a) ? a.Sees : null; }
    public void Saw(string model, bool? sees) { Fact(model).Sees = sees; }

    /// Key 用 Windows 账号加密，换个账号或换台电脑就解不开
    public void SetKey(string t) {
        if (t == GetKey()) return;
        Owes = false;
        Lock = t.Length == 0 ? ""
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(t), null, DataProtectionScope.CurrentUser));
    }
    public string GetKey() {
        try {
            return Lock.Length == 0 ? ""
                : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(Lock), null, DataProtectionScope.CurrentUser));
        }
        catch (Exception) { return ""; }
    }
    public const string Google = "generativelanguage.googleapis.com";
    /// 没起名字时，按地址叫一个
    public static string Call(string url) {
        Uri u;
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out u)) return "没起名字";
        switch (WhoIs(u)) {
            case "deepseek": return "DeepSeek";
            case "kimi": return "Kimi";
            case "openai": return "OpenAI";
            case "anthropic": return "Anthropic";
            case "google": return "Gemini";
        }
        return u.IsLoopback ? "本机" : Regex.Replace(u.Host, @"^(api|www)\.", "");
    }
}

class Source { public string Title, Url; }

/// 一问一答
class Turn {
    public const string Mark = "【交给助手】", Show = "【替用户打开】"; // 模型只回这一句，就是用户想让助手动手；后面跟着名字，就是想打开它
    public string Question = "";
    public bool Judge, Opens, Just;                    // Judge：让模型顺便分清是想问还是想做；Opens：听出想打开什么；Just：用户说了直接回答，不用分
    public Errand Errand;                              // 交给助手的事；null 就是普通的问答
    public Opening Opening;                            // Asking 自己去打开的；null 就是没有
    public List<string> Pictures = new List<string>(); // data: 地址，按发送顺序
    public List<Doc> Docs = new List<Doc>();           // 拖进来的文件和文件夹
    public bool Whole;                                 // 第一张是整个屏幕
    public bool Tiled, Marked, Lost;                   // Tiled：后面几张是整屏切成的小块；Marked：圈了重点；Lost：从历史里找回来的，当时的图已经没有了
    public Action Load;                                // 图还没准备好时，发送前先做这个
    public List<string> Small = new List<string>();    // 存进历史的小图
    public List<bool> Pasted = new List<bool>();       // 最后几张是用户贴的，一张对一个；true 是把前一张里圈的地方放大了
    public List<string> Paged = new List<string>();    // 再往后是扫描的 PDF，一张一页，这里写着是哪份的第几页
    public List<Source> Sources = new List<Source>();
    public object Calls;                               // OpenAI 格式：接口要求原样带回去的搜索记录
    public ArrayList Raw = new ArrayList(), Blocks;    // 正在收的内容块；完整答完后，追问时原样带回去的（Anthropic 和 Gemini 格式）
    public Shop Shop;                                  // 问的哪家；null 就是正在用的那家
    public string By = "", From = "";                  // 哪个模型答的、那家叫什么
    public Uri To;                                     // 发到了哪里
    public string Level;                               // 用哪一档思考；null 就按这个模型记着的，空的就是由它自己定
    public string Refused;                             // 接口说没有的那一档
    public int Rests;                                  // 搜得久，接口歇了几次
    public string Note = "", Thought = "";              // Thought：思考的内容。DeepSeek 追问时要带回去
    public int Took; int start; bool mulling;          // Took：想了多久，毫秒
    public void Mull(string s) { Thought += s; mulling = true; }
    public List<string> Words = new List<string>();    // 搜过的词
    public int ByPicture, Opened;                      // 用图搜了几次、打开了几个网页
    /// 上网做了什么，写给用户看
    public string Looked { get {
        var o = new List<string>();
        if (Words.Count > 0) o.Add("搜了：" + string.Join("、", Words));
        if (ByPicture > 0) o.Add("用图搜了 " + ByPicture + " 次");
        if (Opened > 0) o.Add("打开了 " + Opened + " 个网页");
        return string.Join("；", o);
    } }
    public long In, Hit, Out;
    readonly StringBuilder text = new StringBuilder();
    string Full { get { lock (text) return text.ToString(); } }
    public string Answer { get { return Judge || Opens ? Hide(Full) : Full; } }
    /// 想让助手动手
    public bool Wants { get { string s = Bare(Full); return Judge && (s.StartsWith(Mark, StringComparison.Ordinal) || s.Length < 60 && s.Contains(Mark)); } }
    /// 想打开什么：名字，或者完整路径。null 就是没想打开
    public List<string> Named { get {
        string s = Bare(Full);
        if (!Opens || !(s.StartsWith(Show, StringComparison.Ordinal) || s.Length < 120 && s.Contains(Show))) return null;
        return s.Substring(s.IndexOf(Show, StringComparison.Ordinal)).Split('\n').Select(x => x.Trim(' ', '\r', '*', '`')).Where(x => x.StartsWith(Show, StringComparison.Ordinal))
            .SelectMany(x => x.Substring(Show.Length).Replace(Show, "|").Split('|', '｜')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().Take(5).DefaultIfEmpty("").ToList();
    } }
    static string Bare(string s) { return s.TrimStart(' ', '\r', '\n', '*', '`', '#', '>'); }
    /// 那一句不是写给用户看的。刚写出半截时也先不显示
    string Hide(string s) {
        string b = Bare(s);
        foreach (string m in new[] { Judge ? Mark : "", Opens ? Show : "" }.Where(m => m.Length > 0)) {
            if (b.StartsWith(m, StringComparison.Ordinal) || b.Length > 0 && b.Length < m.Length && m.StartsWith(b, StringComparison.Ordinal)) return "";
            s = s.Replace(m, "");
        }
        return s;
    }
    /// 真的做过的事，Asking 记下来的。普通的回答是空的
    public string Fact { get { return Opening != null ? Opening.Tell() : Errand != null && Errand.Step >= Step.Done ? Answer : ""; } }
    /// 有记录的，模型当时回的就是这一行
    public string Cue { get { return Opening != null ? Show + string.Join("|", Opening.All.Select(x => x.Name)) : Mark; } }
    public void Add(string s) {
        if (mulling) { mulling = false; Took = unchecked(Environment.TickCount - start); }
        lock (text) text.Append(s);
    }
    /// 换成这段话，回答时收到的别的东西都不要了。花了多少还留着
    public void Tell(string s) {
        lock (text) { text.Clear(); text.Append(s); }
        Sources = new List<Source>();
        Calls = Blocks = null;
        Raw = new ArrayList();
        Note = Thought = "";
        Judge = Opens = false;
    }
    public void Clear() {
        lock (text) text.Clear();
        Sources = new List<Source>();
        Calls = Blocks = null;
        Raw = new ArrayList();
        Note = Thought = "";
        Words = new List<string>();
        ByPicture = Opened = Rests = 0;
        In = Hit = Out = 0;
        Took = 0;
        mulling = false;
        start = Environment.TickCount;
    }
}
