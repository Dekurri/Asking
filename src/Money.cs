// 钱：这次大概花了多少，账户还剩多少，按用户选的货币显示。余额只认得官方写明能用同一个 Key 查的几家，别家就不查。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

static class Money {
    /// 1 美元算几元。取 DeepSeek 两份价目表之间的比例，只用来估算，显示时会写“约”
    public const double Rate = 8 / 1.2;
    public static string Show(double v, string coin, int digits) {
        return (v < 0 ? "-" : "") + (coin == "USD" ? "$" : "¥") + Math.Abs(v).ToString("N" + digits, CultureInfo.InvariantCulture);
    }

    // 官方的价，2026-12，每百万 token 多少美元。哪家；模型名里有什么；读；读缓存里的；写；读的超过多少千就涨价；涨价后读、写各乘几
    static readonly string[][] prices = new[] {
        "openai;^gpt-6\\.[23]-astra;8;0.4;40;272;2;1.5",
        "openai;^gpt-6-astra;10;1;50;272;2;1.5",
        "openai;^gpt-6\\.[12]-sol;2;0.1;10;272;2;1.5",
        "openai;^gpt-6-sol;2;0.2;10;272;2;1.5",
        "openai;^gpt-6\\.1-terra;1;0.05;5;272;2;1.5",
        "openai;^gpt-6-luna;0.1;0.01;0.5;272;2;1.5",
        "openai;^gpt-5\\.6-sol;5;0.5;30;272;2;1.5",
        "openai;^gpt-5\\.6-terra;2;0.2;12;272;2;1.5",
        "openai;^gpt-5\\.6-luna;0.2;0.02;1.2;272;2;1.5",
        "openai;^gpt-5\\.5(-2|$);5;0.5;30;272;2;1.5",
        "openai;^gpt-5\\.4(-2|$);2.5;0.25;15;272;2;1.5",
        "openai;^gpt-5\\.4-mini;0.75;0.075;4.5",
        "openai;^gpt-5\\.4-nano;0.2;0.02;1.25",
        "openai;^gpt-5\\.2(-2|$);1.75;0.175;14",
        "openai;^gpt-5\\.1(-2|$);1.25;0.125;10",
        "openai;^gpt-4\\.1(-2|$);2;0.5;8",
        "openai;^gpt-4\\.1-mini;0.4;0.1;1.6",
        "openai;^gpt-4o(-2|$);2.5;1.25;10",
        "openai;^gpt-4o-mini;0.15;0.075;0.6",

        "anthropic;opus-5-[56];4;0.2;20",
        "anthropic;opus-(5|4-[5-8]);5;0.5;25",
        "anthropic;sonnet-5;2;0.1;10",
        "anthropic;sonnet-4-[56];3;0.3;15",
        "anthropic;haiku-5-5;0.1;0.01;0.5;100;5;5",
        "anthropic;haiku-4-5;1;0.1;5",
        "anthropic;fable-5-2;8;0.2;40",
        "anthropic;fable-5-1;10;0.25;50",
        "anthropic;fable-5;10;1;50",

        "google;^gemini-4-carbon$;4;0.2;20",
        "google;^gemini-4-neon$;3;0.15;15",
        "google;^gemini-((4-)?helium|4-hydrogen)$;1.5;0.075;7.5",
        "google;^gemini-3\\.[68]-flash$;1.5;0.15;7.5",
        "google;^gemini-3\\.5-flash-lite$;0.3;0.03;2.5",
        "google;^gemini-3\\.1-flash-lite$;0.25;0.025;1.5",
        "google;^gemini-3\\.1-pro;2;0.2;12;200;2;1.5",
        "google;^gemini-3-flash;0.5;0.05;3",
        "google;^gemini-2\\.5-flash-lite$;0.1;0.01;0.4",
    }.Select(x => x.Split(';')).ToArray();
    /// 这一问大概花了多少。不是官方的、不知道价的，返回 null
    public static double? Price(string who, Turn t, string coin, DateTime utc) {
        bool usd = coin == "USD";
        if (who == "deepseek") { // 人民币和美元各有一份价，周一到周五 UTC 1–4 点、6–10 点是高峰，平时半价。后两个是旧名字，按同样的价算
            if (t.By != "deepseek-flash" && t.By != "deepseek-v4-flash" && t.By != "deepseek-v4-flash-vision-exp") return null;
            bool peak = utc.DayOfWeek != DayOfWeek.Saturday && utc.DayOfWeek != DayOfWeek.Sunday
                && (utc.Hour >= 1 && utc.Hour < 4 || utc.Hour >= 6 && utc.Hour < 10);
            return Sum(t, usd ? 0.3 : 2, usd ? 0.006 : 0.04, usd ? 1.2 : 8) * (peak ? 1 : 0.5);
        }
        var r = prices.FirstOrDefault(x => x[0] == who && Regex.IsMatch(t.By, x[1]));
        if (r == null) return null;
        var n = r.Skip(2).Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        double sum = n.Length > 3 && t.In > n[3] * 1000 ? Sum(t, n[0] * n[4], n[1] * n[4], n[2] * n[5]) : Sum(t, n[0], n[1], n[2]);
        if (who == "google" && Regex.IsMatch(t.By, @"3\.[68]-flash$") && utc.Year < 2027) sum /= 2; // 2026 年底前半价
        return usd ? sum : sum * Rate;
    }
    static double Sum(Turn t, double read, double hit, double write) { return ((t.In - t.Hit) * read + t.Hit * hit + t.Out * write) / 1e6; }

    /// 去哪里查。OpenAI 和 Anthropic 没有查余额的接口，中转站各写各的，都返回 null
    public static Uri Where(Uri api) {
        if (api.Scheme != "https") return null;
        switch (api.Host) {
            case "api.deepseek.com": return new Uri("https://api.deepseek.com/user/balance");
            // Kimi 和硅基流动：国内站是人民币，国际站是美元
            case "api.moonshot.cn": case "api.moonshot.ai": return new Uri("https://" + api.Host + "/v1/users/me/balance");
            case "api.siliconflow.cn": case "api.siliconflow.com": return new Uri("https://" + api.Host + "/v1/user/info");
        }
        return null;
    }
    static double Num(object v) { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
    /// 每种货币各有多少。看不懂就返回 null
    public static Dictionary<string, double> Read(Uri from, object all) {
        var o = new Dictionary<string, double>(); var list = Json.Get(all, "balance_infos") as ArrayList;
        if (list != null)
            foreach (object x in list) {
                string coin = Json.Get(x, "currency") as string;
                object v = Json.Get(x, "total_balance");
                if ((coin == "CNY" || coin == "USD") && v != null) o[coin] = Num(v);
            }
        else {
            object data = Json.Get(all, "data"), v = Json.Get(data, "available_balance") ?? Json.Get(data, "totalBalance"); // 前一个是 Kimi，后一个是硅基流动
            if (v != null) o[from.Host.EndsWith(".cn") ? "CNY" : "USD"] = Num(v);
        }
        return o.Count > 0 ? o : null;
    }
    /// tip：换算过的话，写上账户里的原数
    public static string Say(Dictionary<string, double> left, string coin, out string tip) {
        double sum = left.Sum(x => x.Key == coin ? x.Value : coin == "USD" ? x.Value / Rate : x.Value * Rate);
        bool about = left.Any(x => x.Key != coin && x.Value != 0);
        tip = about ? "账户里实际是 " + string.Join(" + ", left.Where(x => x.Value != 0).Select(x => Show(x.Value, x.Key, 2))) : null;
        return "账户还剩" + (about ? "约 " : " ") + Show(sum, coin, 2);
    }
}
