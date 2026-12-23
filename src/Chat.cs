// 一次对话：提问、追问、停下、重来，答完存进历史。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

/// 第一次问、接着问、再试一次，走的都是同一条路
class Chat {
    readonly Settings set;
    readonly Client client;
    readonly AnswerView answer;
    readonly Story figure;
    readonly List<Turn> talk = new List<Turn>();
    readonly Stopwatch since = new Stopwatch();
    readonly DispatcherTimer paint = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(70) };
    Record now;                  // 正在聊的这次，存成历史里的哪一条
    CancellationTokenSource job; // 正在回答；null 就是没有
    bool think, search;
    volatile string doing = "";  // 正在做什么，写给用户看

    public Chat(Settings s, Client c, AnswerView a, Story figure) {
        set = s;
        client = c;
        answer = a;
        this.figure = figure;
        answer.Ask += d => Put(d, true);
        answer.Stop += () => { if (job != null) job.Cancel(); };
        answer.Retry += Again;
        paint.Tick += delegate {
            int secs = (int)since.Elapsed.TotalSeconds;
            answer.Refresh();
            if (answer.Busy) answer.Working(true, doing + (secs < 3 ? "" : "　" + secs + " 秒"));
            if (job != null) figure.Do(Now(doing));
        };
    }
    public bool Any { get { return talk.Count > 0; } }
    /// 这次对话现在用的开关
    public bool Think { get { return think; } }
    public bool Search { get { return search; } }
    /// 界面上写的进度，对应小人在演什么
    public static Doing Now(string doing) {
        return doing.StartsWith("正在写") ? Doing.Write
            : doing.StartsWith("正在想") || doing.StartsWith("正在看…") ? Doing.Think : Doing.Look;
    }

    /// 问一句。more：接着现在这次聊；不然就是新的一次
    public void Put(Draft d, bool more) {
        if (!more || now == null) {
            Cut();
            talk.Clear();
            now = new Record();
            answer.Reset();
            think = set.Think;
            search = set.Search;
        }
        think = d.Think ?? think;
        search = d.Search ?? search;
        var t = new Turn { Question = d.Text };
        talk.Add(t);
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
    public void Again() { answer.Wipe(); Run(); }
    async void Run() {
        if (job != null) job.Cancel();
        var mine = job = new CancellationTokenSource();
        var turns = talk.ToList();
        var t = turns[turns.Count - 1];
        string error = null;
        bool theirs = false;
        t.Deep = think;
        t.Shop = set.Now; // 现在就定下来，准备图的时候用户可能又换了
        t.By = t.Shop.Model;
        doing = t.Load != null || t.Pictures.Count > 0 ? "正在看…" : "正在想…";
        answer.Working(true, doing);
        figure.Do(Doing.Think);
        since.Restart();
        paint.Start();
        try {
            await Task.Run(() => {
                if (t.Load != null) { t.Load(); t.Load = null; }
                mine.Token.ThrowIfCancellationRequested();
                return client.Ask(turns, search, s => { if (job == mine) doing = s; }, mine.Token);
            });
        }
        catch (OperationCanceledException) { t.Note = "停下了。"; }
        catch (UserError e) { error = e.Message; theirs = e.Theirs; }
        catch (Exception e) { error = "出错了：" + e.Message; }
        if (job != mine) return;
        paint.Stop();
        job = null;
        answer.Finish(error, theirs);
        figure.End(error != null ? false : t.Note == "停下了。" ? (bool?)null : true);
        Keep();
        if (error == null) Purse(t);
    }
    /// 还在回答时要换别的：停下，已经写出来的留进历史
    public void Cut() {
        figure.End(null);
        if (job == null) return;
        job.Cancel();
        job = null;
        paint.Stop();
        talk[talk.Count - 1].Note = "停下了。";
        Keep();
    }
    /// 存进历史。没有回答的不存
    void Keep() {
        if (now == null) return;
        var said = talk.Where(t => t.Answer.Length > 0).Select(Said.Of).ToList();
        if (said.Count == 0) return;
        now.Keep(said);
        now.When = DateTime.UtcNow.Ticks;
        if (!Past.Save(now)) answer.Tell("历史没存上，看看程序所在的文件夹能不能写");
    }
    /// 打开以前的对话。正好是现在这次，就什么都不用做
    public void Reopen(Record r) {
        if (now != null && now.Id == r.Id) return;
        Cut();
        now = r;
        talk.Clear();
        talk.AddRange(r.Talk());
        search = set.Search;
        think = set.Think;
        answer.Load(talk);
    }
    /// 历史删掉了（null 是全部）。正好是现在这次，就把它也清掉，不然接着问又会存回来。返回是不是
    public bool Forget(Record r) {
        if (now == null || r != null && r.Id != now.Id) return false;
        if (job != null) { job.Cancel(); job = null; paint.Stop(); }
        figure.End(null);
        now = null;
        talk.Clear();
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
