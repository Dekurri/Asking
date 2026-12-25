// 历史记录。一次对话一个文件，用 Windows 账号加密，放在程序旁边的 history 里。只存文字和框住的小图，不存整个屏幕。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

/// 存下来的一问一答
class Said {
    // Seen：当时附了图（以前的记录都附了，只看第一问的）；Shown：后面几问的，以前没有，就当没附
    public string Question = "", Answer = "", Note = "", By = "", From = ""; // By、From：哪个模型答的、那家叫什么
    public List<string> Pictures = new List<string>(); // 这一问的小图。第一问的存在 Record 里，和以前一样
    public List<Source> Sources = new List<Source>();
    public List<string> Words = new List<string>();
    public int ByPicture, Opened;
    public bool Seen = true, Shown;
    public Errand Errand; // 交给助手的事
    public Opening Opening; // 打开过的
    public List<Doc> Docs = new List<Doc>(); // 拖进来的文件，只记名字和在哪
    public static Said Of(Turn t) {
        bool had = t.Pictures.Count > 0 || t.Lost;
        return new Said {
            Question = t.Question, Answer = t.Answer, Note = t.Note, By = t.By, From = t.From, Sources = t.Sources, Words = t.Words, ByPicture = t.ByPicture,
            Opened = t.Opened, Seen = had, Shown = had, Errand = t.Errand, Opening = t.Opening, Docs = t.Docs, Pictures = t.Load == null ? t.Small : new List<string>() // 图还在后台准备，先不碰
        };
    }
    public Turn Back(bool lost, List<string> small = null) {
        var t = new Turn {
            Question = Question, Note = Note, By = By, From = From, Sources = Sources, Words = Words, ByPicture = ByPicture, Opened = Opened, Lost = lost, Errand = Errand, Opening = Opening,
            Docs = Docs.Select(d => new Doc { At = d.At, Small = d.Small, Folder = d.Folder }).ToList(),
            Small = small ?? new List<string>()
        };
        t.Add(Answer);
        return t;
    }
}

/// 一次对话
class Record {
    public string Id = ""; public long When; // 最后一次问答的时间，UTC
    public List<string> Pictures = new List<string>(); // 第一问的小图，data: 地址
    public List<Said> Turns = new List<Said>();
    public Link Link = new Link(); // 助手那边的会话
    public string Space = "";      // 这次对话的工作区。空的就是还没用过，用到时拿默认的
    [ScriptIgnore] public bool Busy; // 还在回答，没存下来
    [ScriptIgnore] public string State = "正在回答…"; // 没忙完的在做什么
    [ScriptIgnore] public DateTime Local { get { return new DateTime(When, DateTimeKind.Utc).ToLocalTime(); } }
    /// 找回对话。当时的图没有存，要告诉模型看不到了
    public List<Turn> Talk() {
        return Turns.Select((s, i) => i == 0 ? s.Back(s.Seen, Pictures) : s.Back(s.Shown, s.Pictures)).ToList();
    }
    /// 记下说过的。第一问的小图放在外面
    public void Keep(List<Said> said) {
        Turns = said;
        Pictures = said[0].Pictures;
        said[0].Pictures = new List<string>();
    }
    /// 列表里用的小图：最早的那张
    public IEnumerable<string> Faces { get { return Pictures.Concat(Turns.SelectMany(s => s.Pictures)); } }
    public bool Seen { get { return Turns[0].Seen || Turns.Any(s => s.Shown); } }
}

static class Past {
    public const int Most = 200; public static string Where = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "history");
    static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
    static string At(string id) { return Path.Combine(Where, id + ".dat"); }
    public static Func<string, bool> Using = id => false; // 哪次对话正开着
    static FileInfo[] Files() { var d = new DirectoryInfo(Where); return d.Exists ? d.GetFiles("*.dat") : new FileInfo[0]; }

    /// 给一次新的对话起个文件名
    public static string Name() { return DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6); }
    /// 存一次对话，追问后会再存一遍。存不了就返回 false
    public static bool Save(Record r) {
        try {
            if (r.Id.Length == 0) r.Id = Name();
            Directory.CreateDirectory(Where); string to = At(r.Id), part = to + ".part";
            // 写完整了才换上
            File.WriteAllBytes(
                part, ProtectedData.Protect(Encoding.UTF8.GetBytes(Js().Serialize(r)), null, DataProtectionScope.CurrentUser));
            File.Delete(to);
            File.Move(part, to);
            // 正开着的先不丢：备份没了，窗口里的“撤回这次”就用不了
            foreach (var f in Files().OrderByDescending(f => f.LastWriteTimeUtc).ThenByDescending(f => f.Name).Skip(Most).Where(f => !Using(Id(f)))) Drop(f);
            return true;
        } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; } catch (CryptographicException) { return false; }
    }
    static string Id(FileInfo f) { return Path.GetFileNameWithoutExtension(f.Name); }
    /// 读不了的是 null
    static Record Read(FileInfo f) {
        try {
            var r = Js().Deserialize<Record>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f.FullName), null, DataProtectionScope.CurrentUser)));
            if (r == null || r.Turns.Count == 0) return null;
            r.Id = Id(f);
            return r;
        } catch (Exception) { return null; }
    }
    /// 最近的在前。读不了的跳过
    public static List<Record> Load() { return Files().Select(Read).Where(r => r != null).OrderByDescending(r => r.When).ToList(); }
    /// 删一条，或者（null）全部，助手做事时留的备份一起删。全部删时，没有主的备份也删。没删干净就返回 false，那一条还留着，能再删一次
    public static bool Delete(Record r) {
        try {
            if (r != null) return Backup.Drop(Kept(r)) & Drop(new FileInfo(At(r.Id))); // 手里的和存着的都看：正在做的还没存
            bool all = true;
            foreach (var f in Files()) all &= Drop(f);
            return Backup.Drop(null) && all;
        } catch (IOException) { return false; } catch (UnauthorizedAccessException) { return false; }
    }
    static IEnumerable<string> Kept(Record r) { return r.Turns.Where(s => s.Errand != null).Select(s => s.Errand.Kept ?? ""); }
    /// 先删备份再删记录：反过来，备份删不掉时就没人记得它了
    static bool Drop(FileInfo f) {
        var r = Read(f);
        if (r != null && !Backup.Drop(Kept(r))) return false;
        f.Delete();
        return true;
    }
    public static string Day(DateTime t, DateTime now) {
        string at = " " + t.ToString("HH:mm");
        if (t.Date == now.Date) return "今天" + at;
        if (t.Date == now.Date.AddDays(-1)) return "昨天" + at;
        return t.ToString(t.Year == now.Year ? "M月d日" : "yyyy年M月d日") + at;
    }
}
