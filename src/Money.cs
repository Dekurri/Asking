// 钱：查账户还剩多少，按用户选的货币显示。只认得官方写明能用同一个 Key 查的几家，别家就不查。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

static class Money {
    /// 1 美元算几元。取 DeepSeek 两份价目表之间的比例，只用来估算，显示时会写“约”
    public const double Rate = 8 / 1.2;
    public static string Show(double v, string coin, int digits) {
        return (v < 0 ? "-" : "") + (coin == "USD" ? "$" : "¥") + Math.Abs(v).ToString("N" + digits, CultureInfo.InvariantCulture);
    }

    /// 去哪里查。OpenAI 和 Anthropic 没有查余额的接口，中转站各写各的，都返回 null
    public static Uri Where(Uri api) {
        if (api.Scheme != "https") return null;
        switch (api.Host) {
            case "api.deepseek.com": return new Uri("https://api.deepseek.com/user/balance");
            // Kimi：国内站是人民币，国际站是美元
            case "api.moonshot.cn": case "api.moonshot.ai": return new Uri("https://" + api.Host + "/v1/users/me/balance");
        }
        return null;
    }
    static object Get(object o, string k) {
        var d = o as Dictionary<string, object>;
        object v;
        return d != null && d.TryGetValue(k, out v) ? v : null;
    }
    static double Num(object v) { return Convert.ToDouble(v, CultureInfo.InvariantCulture); }
    /// 每种货币各有多少。看不懂就返回 null
    public static Dictionary<string, double> Read(Uri from, object all) {
        var o = new Dictionary<string, double>(); var list = Get(all, "balance_infos") as ArrayList;
        if (list != null)
            foreach (object x in list) {
                string coin = Get(x, "currency") as string;
                object v = Get(x, "total_balance");
                if ((coin == "CNY" || coin == "USD") && v != null) o[coin] = Num(v);
            }
        else {
            object v = Get(Get(all, "data"), "available_balance");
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
