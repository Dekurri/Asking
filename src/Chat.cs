// 对话：提问、追问、停下、重来，答完存进历史。换去问新的，旧的在后台答完。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

/// 一次对话：说过的话、存成历史里的哪一条、是不是正在回答
class Talk {
    public const string Halted = "停下了。", Missed = "没答上来：", Cut = "没答完：";
    public readonly List<Turn> Turns;
    public readonly Record Kept;
    public bool Search;                 // 这次对话要不要联网
    public CancellationTokenSource Job; // 正在回答；null 就是没有
    public volatile string Doing = "";  // 正在做什么，写给用户看
    readonly Stopwatch since = new Stopwatch();
    public Talk(Record r, bool search) { Kept = r; Turns = r.Talk(); Search = search; }
    public bool Busy { get { return Job != null; } }
    public Turn Last { get { return Turns[Turns.Count - 1]; } }
    /// 进度，久了带上秒数
    public string Say { get { int secs = (int)since.Elapsed.TotalSeconds; return Doing + (secs < 3 ? "" : "　" + secs + " 秒"); } }
    public CancellationTokenSource Begin(string doing) {
        if (Busy) Job.Cancel();
        Doing = doing;
        since.Restart();
        return Job = new CancellationTokenSource();
    }
    /// 不等它了
    public void Drop() { if (Busy) Job.Cancel(); Job = null; }
    /// 还在回答时，在历史列表里长什么样
    public Record Card() { Kept.Keep(Turns.Select(Said.Of).ToList()); Kept.Busy = true; return Kept; }
    /// 存进历史。没有回答的不存，除非是在后台出的错，不然就不声不响地没了。存不了就返回 false
    public bool Save() {
        Kept.Busy = false;
        var said = Turns.Where(t => t.Answer.Length > 0 || t.Note.StartsWith(Missed)).Select(Said.Of).ToList();
        if (said.Count == 0) return true;
        Kept.Keep(said);
        Kept.When = DateTime.UtcNow.Ticks;
        return Past.Save(Kept);
    }
}

/// 窗口里的这次对话。第一次问、接着问、再试一次，走的都是同一条路
class Chat {
    readonly Settings set;
    readonly Client client;
    readonly AnswerView answer;
    readonly Story figure;
    readonly DispatcherTimer paint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
    readonly List<Talk> live = new List<Talk>(); // 正在回答的，窗口里的和后台的都算
    Talk now;                                    // 窗口里的这次；null 就是还没有
    public event Action<bool> Ended;             // 有一个答完了、停下了或者出错了。true：窗口里的这次

    public Chat(Settings s, Client c, AnswerView a, Story figure) {
        set = s;
        client = c;
        answer = a;
        this.figure = figure;
        answer.Ask += d => Put(d, true);
        answer.Stop += () => { if (Busy) now.Job.Cancel(); };
        answer.Retry += Again;
        paint.Tick += delegate { Paint(); };
    }
    public bool Any { get { return now != null; } }
    public bool Busy { get { return now != null && now.Busy; } }
    /// 这次对话要不要联网
    public bool Search { get { return now == null ? set.Search : now.Search; } }
    void Paint() {
        answer.Refresh();
        if (!Busy) return;
        answer.Working(true, now.Say);
        figure.Do(Now(now.Doing));
    }
    /// 界面上写的进度，对应小人在演什么
    public static Doing Now(string doing) {
        return doing.StartsWith("正在写") ? Doing.Write
            : doing.StartsWith("正在想") || doing.StartsWith("正在看…") ? Doing.Think : Doing.Look;
    }

    /// 问一句。more：接着现在这次聊；不然就是新的一次
    public void Put(Draft d, bool more) {
        if (!more || now == null) {
            now = new Talk(new Record { Id = Past.Name() }, set.Search);
            answer.Reset();
        }
        now.Search = d.Search ?? now.Search;
        var t = new Turn { Question = d.Text };
        now.Turns.Add(t);
        answer.Begin(t, d.Pics.SelectMany(Look.Crops));
        if (d.Pics.Count > 0) Show(t, d.Pics);
        Run();
    }
    /// 图要放大、压缩，放到后台，发送前再做。屏幕上来的在前，贴的在后
    static void Show(Turn t, List<Pic> pics) {
        var screen = pics.FirstOrDefault(p => !p.Pasted);
        t.Whole = screen != null && screen.Whole;
        t.Tiled = t.Whole && screen.Part == null;
        t.Marked = pics.Any(p => p.Strokes.Count > 0);
        t.Load = () => {
            foreach (var p in pics.OrderBy(p => p.Pasted))
                using (p.Shot) {
                    t.Small.AddRange(p.Small());
                    t.Pictures.AddRange(p.Build());
                    if (p.Pasted) t.Pasted.Add(false);
                    if (p.Zooms) t.Pasted.Add(true);
                }
        };
    }
    /// 刚才那句再问一遍
    public void Again() { if (now == null) return; answer.Wipe(); Run(); }
    async void Run() {
        var talk = now;
        var turns = talk.Turns.ToList();
        var t = talk.Last;
        string error = null;
        bool theirs = false;
        t.Shop = set.Now; // 现在就定下来，准备图的时候用户可能又换了
        t.By = t.Shop.Model;
        t.Level = t.Shop.Level(t.By);
        var mine = talk.Begin(t.Load != null || t.Pictures.Count > 0 ? "正在看…" : "正在想…");
        if (!live.Contains(talk)) live.Add(talk);
        answer.Working(true, talk.Doing);
        figure.Do(Doing.Think);
        paint.Start();
        try {
            await Task.Run(() => {
                if (t.Load != null) { t.Load(); t.Load = null; }
                mine.Token.ThrowIfCancellationRequested();
                return client.Ask(turns, talk.Search, s => { if (talk.Job == mine) talk.Doing = s; }, mine.Token);
            });
        }
        catch (OperationCanceledException) { t.Note = Talk.Halted; }
        catch (UserError e) { error = e.Message; theirs = e.Theirs; }
        catch (Exception e) { error = "出错了：" + e.Message; }
        if (t.Refused != null) { t.Shop.Refuse(t.By, t.Refused); set.Save(); answer.Pick.Refresh(); } // 接口说没有这一档，以后不列了
        if (talk.Job != mine) return;
        talk.Job = null;
        live.Remove(talk);
        bool front = talk == now;
        if (front) {
            paint.Stop();
            answer.Finish(error, theirs);
            figure.End(error != null ? false : t.Note == Talk.Halted ? (bool?)null : true);
        } else if (error != null) t.Note = (t.Answer.Length > 0 ? Talk.Cut : Talk.Missed) + error; // 没有窗口可写，写进历史里
        Keep(talk);
        if (front && error == null) Purse(t);
        if (Ended != null) Ended(front);
    }
    /// 程序要退出了：还在回答的都停下，已经写出来的留进历史
    public void Shut() {
        paint.Stop();
        figure.End(null);
        foreach (var t in live) { t.Drop(); t.Last.Note = Talk.Halted; Keep(t); }
        live.Clear();
    }
    void Keep(Talk t) { if (!t.Save()) answer.Tell("历史没存上，看看程序所在的文件夹能不能写"); }
    /// 历史列表：正在回答的排在最前面
    public List<Record> With(List<Record> saved) {
        var busy = live.AsEnumerable().Reverse().Select(t => t.Card()).ToList();
        return busy.Concat(saved.Where(r => busy.All(b => b.Id != r.Id))).ToList();
    }
    /// 打开以前的对话，还在后台回答的也行。正好是现在这次，就什么都不用做
    public void Reopen(Record r) {
        if (now != null && now.Kept.Id == r.Id) return;
        now = live.FirstOrDefault(t => t.Kept.Id == r.Id) ?? new Talk(r, set.Search);
        answer.Load(now.Turns, Busy);
        if (Busy) { Paint(); paint.Start(); } else { paint.Stop(); figure.End(null); }
    }
    /// 历史删掉了（null 是全部）。还在回答的就不等了；正好是现在这次，就把它也清掉，不然又会存回来。返回是不是
    public bool Forget(Record r) {
        foreach (var t in live.Where(t => r == null || t.Kept.Id == r.Id).ToList()) { t.Drop(); live.Remove(t); }
        if (now == null || r != null && r.Id != now.Kept.Id) return false;
        now = null;
        paint.Stop();
        figure.End(null);
        answer.Reset();
        return true;
    }
    /// 答完了，看看账户还剩多少。查到时已经在问别的，就不写了
    async void Purse(Turn t) {
        var left = await Task.Run(() => client.Left(t.Shop));
        if (left == null || answer.Busy || answer.Last != t) return;
        string tip, say = Money.Say(left, set.Coin, out tip);
        answer.Left(say, tip);
    }
}
