// 每个模型不一样的地方：思考能选哪几档、怎么关，是不是用来聊天的。来自 2026-12 各家的官方文档。
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

/// 一个模型的思考能怎么调
class Mind {
    public List<string> Levels = new List<string>(); // 能选的，从低到高；空的就是由服务商决定
    public string Usual = "";                        // 不说的话，它自己用哪一档
    public string Off = "";                          // Anthropic 格式：关掉思考要写什么
    public bool Adaptive;                            // Anthropic 格式：要写明打开思考，才看得到思考过程

    static readonly string[] words = { "off", "minimal", "low", "medium", "high", "xhigh", "max" };
    static readonly string[] says = { "关", "极低", "低", "中", "高", "更高", "最高" };
    public static string Say(string level) { int i = System.Array.IndexOf(words, level); return i < 0 ? level : says[i]; }
    /// 按从低到高排好，不认识的不要
    public static List<string> Sort(IEnumerable<string> levels) { return words.Where(levels.Contains).ToList(); }

    // 哪家；模型名里有什么；能选哪几档；平时哪档；关掉怎么写。从上往下，先对上的算
    static readonly string[][] rules = new[] {
        "deepseek;;off low high max;high;",

        "google;^gemini-(4-)?helium;minimal low medium high xhigh;high;",
        "google;^gemini-4-(neon|hydrogen);low medium high xhigh;high;",
        "google;^gemini-(4-(carbon|argon)|3\\.[78]-flash);low medium high;medium;",
        "google;^gemini-3\\.(6-flash|5-flash$);minimal low medium high;medium;",
        "google;^gemini-3\\.[15]-flash-lite;minimal low medium high;minimal;",
        "google;^gemini-3\\.1-pro;low medium high;high;",
        "google;^gemini-3-flash;minimal low medium high;high;",
        "google;^gemini-3-pro;low high;high;",
        "google;^gemini-2\\.5-flash-lite;off low medium high;off;",
        "google;^gemini-([4-9]|\\d\\d);low medium high;;",

        "openai;-pro\\b|chat;;;",
        "openai;^gpt-6(\\.1-terra|-luna|-sol);off low medium high xhigh max;medium;",
        "openai;^gpt-([6-9]|\\d\\d);low medium high xhigh max;medium;",
        "openai;^gpt-5\\.6;off low medium high xhigh max;medium;",
        "openai;^gpt-5\\.5;off low medium high xhigh;medium;",
        "openai;^gpt-5\\.[24];off low medium high xhigh;off;",
        "openai;^gpt-5\\.1;off low medium high;off;",
        "openai;^gpt-5(-|$);minimal low medium high;medium;",
        "openai;^o\\d;low medium high;medium;",

        "anthropic;haiku-5-5;off low medium high xhigh max;medium;disabled",
        "anthropic;opus-5-[56]|sonnet-5-6;low medium high xhigh max;medium;",
        "anthropic;fable|mythos;low medium high xhigh max;high;",
        "anthropic;sonnet-5-5;off low medium high xhigh max;high;between_tools",
        "anthropic;(opus|sonnet)-4-6;off low medium high max;high;disabled",
        "anthropic;opus-(5|4-[78])|sonnet-5;off low medium high xhigh max;high;disabled",
    }.Select(x => x.Split(';')).ToArray();
    /// 列表里没写的，按名字认。认不出就当不能调
    public static Mind Of(string who, string model) {
        var r = rules.FirstOrDefault(x => x[0] == who && Regex.IsMatch(model, x[1]));
        if (r == null || r[2].Length == 0) return new Mind();
        return new Mind { Levels = r[2].Split(' ').ToList(), Usual = r[3], Off = r[4], Adaptive = who == "anthropic" };
    }

    static readonly Regex idle = new Regex(
        @"(?i)image|banana|imagen|veo|sora|dall-e|video|audio|realtime|live|speech|tts|whisper|transcri|translate|lyria|music|embed|rerank|moderation|robotics|computer-use|decision|search-api|deep-research|davinci|babbage|instruct|\baqa\b");
    /// 画图、语音这些，不能拿来聊天
    public static bool Idle(string model) { return idle.IsMatch(model); }
}

/// 服务商的列表里的一个模型
class Found { public string Name; public Mind Mind; public bool Idle; }
/// 问到的列表。两样都空着，就是这家没给列表
class Listing {
    public List<Found> All = new List<Found>();
    public string Error = "";
    public bool Stranger; // 不认这个 Key
}
