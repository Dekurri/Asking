// 对话：提问、追问、停下、重来、交给助手，答完存进历史。换去问新的，旧的在后台做完。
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
    public Hand Hand;                   // 助手；没交给过就是 null
    public Rule Rule;                   // 权限等级
    public bool Failed;                 // 最后一次忙完时出了错
    readonly Stopwatch since = new Stopwatch();
    public Talk(Record r, bool search) { Kept = r; Turns = r.Talk(); Search = search; }
    public bool Busy { get { return Job != null; } }
    /// 清单列好了，等着用户勾；或者还没有工作区，等着用户选
    public bool Open { get { return !Busy && Last.Errand != null && (Last.Errand.Step == Step.List || Last.Errand.Homeless); } }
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
    public void Drop() { if (Busy) Job.Cancel(); Job = null; if (Hand != null) Hand.Close(false); }
    /// 助手的事到此为止，写成一段话留下
    public void Fold(Step end) {
        Last.Errand.Step = end;
        Last.Errand.Touch();
        Last.Tell(Last.Errand.Sum());
    }
    /// 还没忙完时，在历史列表里长什么样
    public Record Card() {
        var e = Last.Errand;
        Kept.Keep(Turns.Select(Said.Of).ToList());
        Kept.Busy = true;
        Kept.State = e == null ? "正在回答…" : e.Asking != null ? "等你点头" : e.Homeless ? "等你选工作区" : e.Step == Step.List ? "清单等你看" : "助手正在做…";
        return Kept;
    }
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
    public event Action<Talk> Ended;             // 有一个答完了、停下了或者出错了
    public event Action<Talk> Need;              // 助手有一步要用户点头
    public Func<bool> Helps = () => Agent.Any;   // 有没有助手可以交

    public Chat(Settings s, Client c, AnswerView a, Story figure) {
        set = s;
        client = c;
        answer = a;
        this.figure = figure;
        answer.Ask += d => Put(d, true);
        answer.Stop += () => { if (Busy) now.Job.Cancel(); };
        answer.Retry += Again;
        answer.Helps = () => Helps();
        answer.Hand += d => { if (now != null && !Busy) { Next(d, "交给助手：" + d.Text); Plan(d.Text, false); } };
        Past.Using = id => now != null && now.Kept.Id == id || live.Any(t => t.Kept.Id == id);
        var o = answer.Orders;
        o.Start = Do;
        o.More = More;
        o.Undo = Undo;
        o.Drop = () => { if (now.Open) Leave(now); };
        o.Just = Just;
        o.Nod = y => { if (now.Hand != null) now.Hand.Nod(y); };
        o.Rule = r => { now.Rule = r; set.Aide.Listed = r == Rule.Listed; set.Save(); Change(e => e.Rule = r); };
        o.Fork = j => Change(e => e.Fork(j));
        o.Move = Move;
        o.Show = Show;
        o.Usual = () => Gate.Room(set.Aide.Space) ? set.Aide.Space : "";
        o.Model = m => Switch(m, null);
        o.Level = l => Switch(null, l);
        paint.Tick += delegate { Paint(); };
    }
    public bool Any { get { return now != null; } }
    public bool Busy { get { return now != null && now.Busy; } }
    /// 窗口里的这次，助手正等用户点头
    public bool Asks { get { return Busy && now.Last.Errand != null && now.Last.Errand.Asking != null; } }
    /// 窗口里的是不是这次
    public bool Shows(Talk t) { return now != null && now.Kept.Id == t.Kept.Id; }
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
        return doing.StartsWith("正在写") || doing.StartsWith("正在做") ? Doing.Write
            : doing.StartsWith("正在想") || doing.StartsWith("正在看…") ? Doing.Think : Doing.Look;
    }

    /// 问一句。more：接着现在这次聊；不然就是新的一次
    public void Put(Draft d, bool more) {
        if (!more || now == null) {
            Part();
            now = new Talk(new Record { Id = Past.Name() }, set.Search) { Rule = set.Aide.Rule };
            answer.Reset();
        } else if (now.Open) Leave(now); // 没理清单，直接说了别的
        now.Search = d.Search ?? now.Search;
        Next(d, d.Text);
        Run();
    }
    void Next(Draft d, string say) {
        var t = new Turn { Question = say, Docs = d.Docs };
        now.Turns.Add(t);
        answer.Begin(t, d.Pics.SelectMany(Look.Crops));
        if (d.Pics.Count > 0) Show(t, d.Pics);
        if (d.Docs.Count == 0) return;
        var pics = t.Load;
        t.Load = () => { // 先读文件：读不了还能再试，图只能用一次
            foreach (var x in d.Docs) x.Load();
            if (pics != null) pics();
            foreach (var x in d.Docs) for (int i = 0; i < x.Pages.Count; i++) { t.Pictures.Add(x.Pages[i]); t.Paged.Add("“" + x.Name + "”的第 " + (i + 1) + " 页"); }
        };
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
    /// 刚才那句再来一遍
    public void Again() {
        if (now == null || Busy) return;
        answer.Wipe();
        var e = now.Last.Errand;
        if (e == null) Run(); else Plan(e.Task, e.Typed);
    }

    /// 忙一件事的结果。Lost：中途不等它了，什么都别管
    class End { public string Error; public bool Theirs, Halted, Lost; }
    /// 忙一件事：回答、列清单、动手，都从这里走。写着进度，能停下，窗口换走了也接着忙
    async Task<End> Work(Talk talk, string doing, Func<CancellationTokenSource, Task> work) {
        var end = new End();
        var mine = talk.Begin(doing);
        if (!live.Contains(talk)) live.Add(talk);
        if (talk == now) {
            answer.Working(true, doing);
            figure.Do(Doing.Think);
            paint.Start();
        }
        try { await work(mine); }
        catch (OperationCanceledException) { end.Halted = true; }
        catch (UserError e) { end.Error = e.Message; end.Theirs = e.Theirs; }
        catch (Exception e) { end.Error = "出错了：" + e.Message; }
        end.Lost = talk.Job != mine;
        if (!end.Lost) talk.Job = null;
        return end;
    }
    /// 忙完了：画出来，存进历史
    /// good：交给助手的，是不是都做成了
    void Settle(Talk talk, End end, bool good = true) {
        var t = talk.Last;
        bool front = talk == now;
        talk.Failed = end.Error != null;
        if (end.Halted) t.Note = Talk.Halted;
        if (!talk.Open) live.Remove(talk); // 清单还等着用户，先记着
        if (front) {
            paint.Stop();
            answer.Finish(end.Error, end.Theirs);
            figure.End(end.Error != null || !good ? false : end.Halted ? (bool?)null : true);
        } else if (end.Error != null) t.Note = (t.Answer.Length > 0 ? Talk.Cut : Talk.Missed) + end.Error; // 没有窗口可写，写进历史里
        Keep(talk);
        if (talk.Hand != null) { if (front) talk.Hand.Rest(); else if (!talk.Open) talk.Hand.Close(false); }
        if (Ended != null) Ended(talk);
    }
    async void Run() {
        var talk = now;
        var turns = talk.Turns.ToList();
        var t = talk.Last;
        t.Opens = !t.Just;
        t.Judge = t.Opens && Helps();
        t.Opening = null;
        t.Shop = set.Now; // 现在就定下来，准备图的时候用户可能又换了
        t.By = t.Shop.Model;
        t.Level = t.Shop.Level(t.By);
        var end = await Work(talk, t.Load != null || t.Pictures.Count > 0 ? "正在看…" : "正在想…", mine => Task.Run(() => {
            if (t.Load != null) { t.Load(); t.Load = null; }
            mine.Token.ThrowIfCancellationRequested();
            return client.Ask(turns, talk.Search, s => { if (talk.Job == mine) talk.Doing = s; }, mine.Token);
        }));
        if (t.Refused != null) { t.Shop.Refuse(t.By, t.Refused); set.Save(); answer.Pick.Refresh(); } // 接口说没有这一档，以后不列了
        if (end.Lost) return;
        if (end.Error == null && !end.Halted && t.Wants) { Plan(talk, t.Question, true); return; }
        if (end.Error == null && !end.Halted && t.Named != null) { Reveal(talk, t.Named); return; }
        Settle(talk, end);
        if (talk == now && end.Error == null) Purse(t);
    }

    // ---- 打开 ----
    /// 说的是“打开某某”：找到它，用平时的软件打开。拿不准的列出来等用户点
    async void Reveal(Talk talk, List<string> names) {
        var t = talk.Last;
        var had = talk.Turns.AsEnumerable().Reverse().SelectMany(Met).ToList();
        string space = Gate.Room(talk.Kept.Space) ? talk.Kept.Space : Gate.Room(set.Aide.Space) ? set.Aide.Space : "";
        var all = new List<Shown>();
        var end = await Work(talk, "正在找…", mine => Task.Run(() => { foreach (string n in names) all.Add(Finder.Look(n, had, space, t.Question, mine.Token)); }));
        if (end.Lost) return;
        if (end.Error == null && !end.Halted) {
            foreach (var x in all.Where(x => x.At.Length > 0)) Start(x, x.At);
            t.Opening = new Opening { All = all };
        }
        t.Tell(t.Opening == null ? "" : t.Opening.Say());
        Settle(talk, end, t.Opening == null || t.Opening.Good);
        if (talk == now && end.Error == null) Purse(t);
    }
    static void Start(Shown x, string path) {
        string bad = Finder.Start(path);
        x.At = bad.Length == 0 ? path : "";
        if (bad.Length > 0) x.Why = "“" + Finder.Title(path) + "”没打开：" + bad;
    }
    /// 这一句里做出来的、挪过去的、打开过的、用户给的。名字先在这里面找
    internal static IEnumerable<string> Met(Turn t) {
        var made = t.Errand == null ? new List<string>() : t.Errand.Todo.SelectMany(j => j.All.Concat(j.Hops.Where(h => h.Did).Select(h => h.To))).ToList();
        return made.Concat(t.Opening == null ? new List<string>() : t.Opening.All.Select(x => x.At)).Concat(t.Docs.Select(d => d.At)).Where(p => p.Length > 0).Select(p => p.TrimEnd('\\'));
    }
    /// 有好几个，用户点了一个
    void Show(Turn t, Shown x, string path) {
        Start(x, path);
        t.Tell(t.Opening.Say());
        answer.Redraw(t);
        if (now != null && !now.Busy && now.Turns.Contains(t)) Keep(now);
    }

    // ---- 交给助手 ----
    /// 先列清单，不动手。typed：用户打的就是这句话，不是点“交给助手…”来的
    void Plan(string task, bool typed) { Plan(now, task, typed); }
    async void Plan(Talk talk, string task, bool typed) {
        var t = talk.Last;
        string kept = talk.Kept.Space.Length > 0 ? talk.Kept.Space : set.Aide.Space, space = Gate.Room(kept) ? kept : "";
        var e = t.Errand = new Errand { Task = task, Typed = typed, Folder = space, Rule = talk.Rule, By = Agent.Now(set.Aide).Id, Given = t.Docs.Select(d => d.At).ToList(), Met = talk.Turns.Where(x => x != t).Reverse().SelectMany(Met).ToList(), Tip = space != kept ? "原来的工作区 " + kept + " 不见了" : "" };
        t.Tell("");
        if (talk == now) answer.Refresh();
        if (e.Homeless) { // 先等用户选，选好了接着列
            if (!live.Contains(talk)) live.Add(talk);
            Settle(talk, new End());
            return;
        }
        talk.Kept.Space = space; // 以后改了默认的，这次对话不跟着变
        if (talk.Hand == null) MakeHand(talk);
        var turns = talk.Turns.ToList();
        var end = await Work(talk, "正在看要做哪几件…", async mine => {
            talk.Hand.Doing = s => { if (talk.Job == mine) talk.Doing = s; };
            await Task.Run(() => { if (t.Load != null) { t.Load(); t.Load = null; } });
            await talk.Hand.Look(turns, e, mine.Token);
        });
        if (end.Lost) return;
        if (end.Error == null && !end.Halted) e.Step = Step.List;
        e.Touch();
        Settle(talk, end);
    }
    /// 选了工作区，只管这次对话。还没有默认的，第一次选的就当默认的
    void Move(string folder) {
        if (now == null || !now.Open) return;
        var e = now.Last.Errand;
        if (!Gate.Room(set.Aide.Space)) { set.Aide.Space = folder; set.Save(); }
        now.Kept.Space = folder;
        if (e.Homeless) Plan(e.Task, e.Typed); else Change(x => x.Move(folder));
    }
    void MakeHand(Talk talk) {
        talk.Hand = new Hand(set, talk.Kept.Link);
        talk.Hand.Need = () => { if (Need != null) Need(talk); };
        talk.Hand.See = See;
    }
    /// 助手自己看不了图：让提问的模型把图里的内容写成文字
    async Task<string> See(List<string> pictures, CancellationToken stop) {
        var t = new Turn { Question = "把这几张图里的内容完整写下来：文字和数字照原文抄，表格写成表格，不是文字的说清楚画了什么、在哪。一张一段，不要总结，不要评论。", Just = true, Pictures = pictures, Shop = set.Now };
        t.By = t.Shop.Model;
        t.Level = t.Shop.Level(t.By);
        await Task.Run(() => client.Ask(new List<Turn> { t }, false, s => { }, stop));
        return t.Answer;
    }
    /// 勾好了，动手
    void Do() {
        var talk = now;
        if (talk == null || !talk.Open) return;
        var e = talk.Last.Errand;
        if (e.Todo.Count == 0) return;
        if (!Hand.Same(e)) { e.Tip = "文件夹里刚刚有变化，再看一眼"; e.Touch(); answer.Refresh(); return; }
        Act(talk, e);
    }
    /// 清单上没写、先拦下的，用户让它做了：接着做没做完的
    void More(Errand e) {
        var talk = now;
        if (talk == null || talk.Busy || talk.Last.Errand != e || e.Step != Step.Done) return;
        if (!e.Grant()) { answer.Refresh(); return; } // 文件刚刚变了，再给用户看一眼
        if (talk.Hand == null) MakeHand(talk); // 从历史里打开的
        e.Rule = talk.Rule;
        Act(talk, e);
    }
    /// 做完了，用户说不对：一步步退回去
    async void Undo(Errand e) {
        var talk = now;
        int at = talk == null || talk.Busy ? -1 : talk.Turns.FindIndex(t => t.Errand == e);
        if (at < 0 || e.Undoing || e.Trail.Count == 0) return;
        var trail = e.Trail;
        e.Trail = new List<Trace>();
        e.Undoing = true;
        e.Touch();
        answer.Refresh();
        e.Stuck = await Task.Run(() => global::Undo.Run(trail, e.Kept.Length > 0 ? e.Kept : new Backup().Place));
        e.Undoing = false;
        e.Undone = true;
        e.Touch();
        talk.Turns[at].Tell(e.Sum());
        talk.Kept.Link.Told = Math.Min(talk.Kept.Link.Told, at); // 助手还以为文件是它做完的样子，下次重新告诉它
        if (talk == now) answer.Refresh();
        Keep(talk);
    }
    async void Act(Talk talk, Errand e) {
        e.Step = Step.Run;
        e.Tip = "";
        e.Touch();
        var turns = talk.Turns.ToList();
        var end = await Work(talk, "正在准备…", mine => {
            talk.Hand.Doing = s => { if (talk.Job == mine) talk.Doing = s; };
            return talk.Hand.Do(turns, e, mine.Token);
        });
        if (end.Lost) return;
        talk.Hand.Check(e, end.Error == null && !end.Halted);
        e.Halted = end.Halted;
        e.Error = end.Error ?? "";
        talk.Fold(Step.Done);
        Settle(talk, new End(), e.Todo.All(j => j.Did || j.Fine));
    }
    /// 不动手，让模型直接回答
    void Just() {
        if (now == null || Busy) return;
        live.Remove(now);
        now.Last.Errand = null;
        now.Last.Just = true;
        now.Kept.Link.Told = Math.Min(now.Kept.Link.Told, now.Turns.Count - 1); // 这句的回答助手还没听过
        answer.Wipe();
        Run();
    }
    /// 清单不要了
    void Leave(Talk talk) {
        talk.Fold(Step.Off);
        live.Remove(talk);
        if (talk == now) answer.Finish(null);
        Keep(talk);
    }
    void Change(Action<Errand> what) {
        if (now == null || now.Last.Errand == null) return;
        what(now.Last.Errand);
        now.Last.Errand.Touch();
        answer.Refresh();
    }
    async void Switch(string model, string level) {
        var talk = now;
        await talk.Hand.Change(model, level);
        if (talk == now) answer.Refresh();
    }
    /// 窗口里正摆着清单：换成这个助手来做
    public async void Swap(Agent to) {
        var talk = now;
        if (talk == null || !talk.Open || talk.Hand == null || Agent.Of(talk.Last.Errand.By) == to) return;
        var done = talk.Hand.Swap(to);
        answer.Refresh();
        await done;
        if (talk == now) answer.Refresh();
    }
    /// 窗口要换成别的对话了：这次的助手没事做，就让它走
    void Part() { if (now != null && !live.Contains(now) && now.Hand != null) now.Hand.Close(false); }

    /// 程序要退出了：还在忙的都停下，已经写出来的留进历史
    public void Shut() {
        paint.Stop();
        figure.End(null);
        foreach (var t in live) {
            var e = t.Last.Errand;
            if (t.Hand != null) t.Hand.Close(true);
            if (e != null && e.Step == Step.Run) { t.Hand.Check(e, false); e.Halted = true; t.Drop(); t.Fold(Step.Done); }
            else if (t.Open) t.Fold(Step.Off);
            else { t.Drop(); t.Last.Note = Talk.Halted; }
            Keep(t);
        }
        live.Clear();
        if (now != null && now.Hand != null) now.Hand.Close(true);
    }
    void Keep(Talk t) { if (!t.Save()) answer.Tell("历史没存上，看看程序所在的文件夹能不能写"); }
    /// 历史列表：没忙完的排在最前面
    public List<Record> With(List<Record> saved) {
        var busy = live.AsEnumerable().Reverse().Select(t => t.Card()).ToList();
        return busy.Concat(saved.Where(r => busy.All(b => b.Id != r.Id))).ToList();
    }
    /// 后台有一件在等用户点头的，换到它
    public void Waiting() {
        var t = live.FirstOrDefault(x => x.Last.Errand != null && x.Last.Errand.Asking != null);
        if (t != null && t != now) Reopen(t.Kept);
    }
    /// 打开以前的对话，还在后台回答的也行。正好是现在这次，就什么都不用做
    public void Reopen(Record r) {
        if (now != null && now.Kept.Id == r.Id) return;
        Part();
        now = live.FirstOrDefault(t => t.Kept.Id == r.Id) ?? new Talk(r, set.Search) { Rule = set.Aide.Rule };
        answer.Load(now.Turns, Busy);
        if (Busy) { Paint(); paint.Start(); } else { paint.Stop(); figure.End(null); }
    }
    /// 历史删掉了（null 是全部）。还在回答的就不等了；正好是现在这次，就把它也清掉，不然又会存回来。返回是不是
    public bool Forget(Record r) {
        foreach (var t in live.Where(t => r == null || t.Kept.Id == r.Id).ToList()) { t.Drop(); live.Remove(t); }
        if (now == null || r != null && r.Id != now.Kept.Id) return false;
        if (now.Hand != null) now.Hand.Close(false);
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
