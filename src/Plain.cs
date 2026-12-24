// 把设置写成人能看懂的样子：一项一行，按层次缩进，和默认一样的不写。
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class Plain {
    const int Row = 90; // 一串名字不超过这么长，就写在一行里
    const string Line = "\r\n";

    public static string Write(object o) { return Any(o, "") + Line; }

    static string Any(object v, string pad) {
        if (Simple(v)) return Word(v);
        string deep = pad + "  ";
        var map = v as IDictionary;
        if (map != null) return Wrap("{", map.Keys.Cast<object>().Select(k => Word(k) + ": " + Any(map[k], deep)), "}", pad);
        var list = v as IEnumerable;
        if (list == null) return Wrap("{", Changed(v).Select(x => Word(x.Key) + ": " + Any(x.Value, deep)), "}", pad);
        var items = list.Cast<object>().ToList();
        string row = "[" + string.Join(", ", items.Where(Simple).Select(Word)) + "]";
        return items.All(Simple) && row.Length <= Row ? row : Wrap("[", items.Select(x => Any(x, deep)), "]", pad);
    }
    static string Wrap(string open, IEnumerable<string> rows, string shut, string pad) {
        var all = rows.ToList();
        return all.Count == 0 ? open + shut : open + Line + string.Join("," + Line, all.Select(x => pad + "  " + x)) + Line + pad + shut;
    }
    /// 和刚建出来时不一样的那几项，按代码里写的顺序
    static IEnumerable<KeyValuePair<string, object>> Changed(object o) {
        object fresh = Activator.CreateInstance(o.GetType());
        foreach (var f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance)) {
            if (f.IsDefined(typeof(ScriptIgnoreAttribute), false)) continue;
            object now = Neat(f.GetValue(o)), old = Neat(f.GetValue(fresh));
            var many = now as ICollection;
            if (many != null && many.Count == 0 && old != null || Equals(now, old)) continue;
            if (old != null && !Simple(now) && !(now is IEnumerable) && !Changed(now).Any()) continue;
            yield return new KeyValuePair<string, object>(f.Name, now);
        }
    }
    /// 位置和大小留两位小数就够
    static object Neat(object v) { return v is double ? Math.Round((double)v, 2) : v; }
    static bool Simple(object v) { return v == null || v is string || v.GetType().IsPrimitive; }
    /// 自带的写法会把 & ' < > 写成 \u0026 这样，换回来才看得懂
    static string Word(object v) {
        return Regex.Replace(new JavaScriptSerializer().Serialize(v), @"\\(\\|u0026|u0027|u003c|u003e)",
            m => m.Value.Length == 2 ? m.Value : ((char)Convert.ToInt32(m.Value.Substring(2), 16)).ToString());
    }
}
