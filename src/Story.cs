// 小人的剧情：现在该演哪个动作、放哪一张。只管时间和状态，不碰窗口，方便自测。
using System;
using System.Collections.Generic;
using System.Linq;

enum Doing { Rest, Think, Look, Write } // Asking 在干什么：没事、在想、在上网查、在写答案
enum Pose { Stand, Sit, Lie }

class Story {
    class Shot { public string Clip; public int Frame, Ms; public bool Left; }
    /// 每个动作有几张
    public static readonly Dictionary<string, int> Clips = new Dictionary<string, int> {
        { "stand_read", 4 }, { "sit_read", 4 }, { "walk_right", 4 }, { "jump", 4 }, { "sleep", 4 }, { "think", 4 }, { "write", 4 },
        { "picked_up", 4 }, { "pet_happy", 6 }, { "wave_hello", 6 }, { "drink_tea", 6 }, { "doze_off", 6 }, { "peek_book", 4 }
    };
    public static Pose PoseOf(string clip) {
        return clip == "sleep" ? Pose.Lie : clip == "sit_read" || clip == "write" || clip == "drink_tea"
            || clip == "doze_off" ? Pose.Sit : Pose.Stand;
    }
    public const int Gone = 600000, Bed = 180000, Cycle = 680; // 电脑多久没人动就打瞌睡；夜里多久没理她就睡；走两步要多久（毫秒）
    public const double Speed = 56;                            // 走路每秒多少个界面单位，和迈的步子对得上，脚才不打滑

    readonly Random dice;
    readonly Queue<Shot> line = new Queue<Shot>();
    readonly Queue<Action> plot = new Queue<Action>();
    readonly List<long> rubs = new List<long>(), pokes = new List<long>();
    // sent：手动哄睡的；left：睡着后电脑很久没人动过
    Shot cur;
    long now, until = long.MinValue, touched, waved = long.MinValue / 2, tea, gap;
    double away;
    bool started, night, held, asleep, sent, nodded, left, greet, shy;
    Doing doing;

    bool roam, keen; // keen：刚打开走动，早点走给人看
    /// 允许自己走动
    public bool Roam { get { return roam; } set { if (value && !roam) { keen = true; plot.Clear(); } roam = value; } }
    public Func<int, double> Room = d => 0; // 往左（-1）或往右（1）还能走多远
    public string Clip { get { return cur == null ? "stand_read" : cur.Clip; } }
    public int Frame { get { return cur == null ? 1 : cur.Frame; } }
    public bool Left { get { return cur != null && cur.Left; } }
    /// 正在往哪边走
    public int Way { get { return Clip != "walk_right" ? 0 : Left ? -1 : 1; } }
    /// 刚才那一下换了什么。0：同一个动作里换一张；1：换了动作；2：换了姿势、转了身，或者起跳落地
    public int Change { get; private set; }
    /// 在忙或在跟人互动，别变淡
    public bool Lively {
        get { return doing != Doing.Rest || held || Clip == "jump" || Clip == "wave_hello" || Clip == "pet_happy" || Clip == "peek_book"; }
    }
    public bool Asleep { get { return asleep || sent; } }
    public Story(int seed) { dice = new Random(seed); }

    // ---- 外面发生的事 ----
    /// 刚出现在桌面上。第一次会挥手
    public void Enter() {
        Cut();
        Awake();
        cur = null;
        held = false;
        touched = now;
        if (greet || !started) { started = true; greet = false; Wave(); } else if (shy) { shy = false; Peek(); }
    }
    /// 电脑睡醒了，打个招呼
    public void Hello() { greet = true; }
    public void Do(Doing d) {
        if (d == doing) return;
        var was = doing;
        doing = d;
        touched = now;
        pokes.Clear();
        shy = false;
        if (d == Doing.Rest) { Cut(); return; }
        // 想到了
        if (was == Doing.Rest) { Cut(); Up(); } else if (d == Doing.Write && Clip != "write") {
            line.Clear();
            if (!held) until = long.MinValue;
        }
        if (d == Doing.Write && Clip != "write" && !held) Put("think", 4, 650);
    }
    /// 答完了。true：答好了；false：出错了；null：被叫停
    public void End(bool? good) {
        if (doing == Doing.Rest) return;
        bool pen = Clip == "write";
        doing = Doing.Rest;
        touched = now;
        line.Clear();
        plot.Clear();
        if (held) return;
        if (good == true) { if (pen) Put("write", 4, 380); Jump(); Jump(); } else if (good == false) Peek();
    }
    public void Hold() { Cut(); Awake(); held = true; touched = now; }
    public void Drop() { if (!held) return; held = false; Cut(); touched = now; Put("jump", 1, 170, 4, 240); }
    /// 被摸头。摸太多次会害羞
    public void Rub() {
        touched = now;
        if (held || Clip == "pet_happy" || Clip == "peek_book" || line.Any(s => s.Clip == "pet_happy")) return;
        rubs.RemoveAll(t => now - t > 40000);
        rubs.Add(now);
        bool lie = Clip == "sleep";
        Cut();
        Awake();
        if (lie) Soft();
        if (rubs.Count > 3) { rubs.Clear(); Peek(); } else Put("pet_happy", 1, 160, 2, 240, 3, 280, 4, 420, 5, 240, 3, 260, 4, 420, 6, 380);
    }
    /// 被点了一下。连着点又不问问题，也会害羞
    public void Poke() {
        touched = now;
        if (doing != Doing.Rest) return; // 在忙的时候点，是收起或叫回答案
        pokes.RemoveAll(t => now - t > 20000);
        pokes.Add(now);
        if (pokes.Count > 2) { pokes.Clear(); shy = true; }
    }
    /// 有话要说：挥挥手。自己睡着的会起来，哄睡的不吵醒
    public void Call() {
        touched = now;
        if (held || doing != Doing.Rest || sent) return;
        if (!line.Any(s => s.Clip == "jump" || s.Clip == "peek_book")) { Cut(); Up(); } // 正高兴着、正不好意思，先演完
        Wave();
    }
    /// 鼠标停在身上：睡着了就轻轻醒，走着就站住。手动哄睡的不吵醒
    public void Near() { if (sent) return; touched = now; if (asleep) { Cut(); Awake(); Soft(); } }
    public void Halt() { if (Way != 0) { line.Clear(); until = long.MinValue; } }
    /// 哄睡，或者叫醒
    public void Nap() {
        bool was = Asleep, lie = Clip == "sleep";
        touched = now;
        Cut();
        Awake();
        if (!was) sent = true;
        else if (lie) Soft();
    }

    /// 往前走到 ms。away：电脑多久没人动（毫秒）；hour：现在几点。换了画面就返回 true
    public bool Step(long ms, double away, double hour) {
        now = ms; this.away = away; night = hour >= 22.5 || hour < 6; if (gap == 0) { tea = now; gap = dice.Next(45, 61) * 60000L; }
        if (doing == Doing.Rest && !held) {
            if (asleep && away >= Gone) left = true;
            if (asleep && !Sleepy()) { bool back = left; Cut(); if (back) { Up(); Wave(); } else { Awake(); Soft(); } touched = now; }
            if (greet) { greet = false; if (!sent && now - waved > 60000) { Cut(); Up(); Wave(); touched = now; } }
        }
        if (now < until) return false; for (int i = 0; line.Count == 0 && i < 50; i++) Plan();
        var was = cur;
        cur = line.Dequeue();
        until = now + cur.Ms;
        Change = was == null ? 0 : PoseOf(was.Clip) != PoseOf(cur.Clip) || was.Left != cur.Left || was.Clip != cur.Clip
            && (was.Clip == "jump" || cur.Clip == "jump") ? 2 : was.Clip != cur.Clip ? 1 : 0;
        return was == null || Change > 0 || was.Frame != cur.Frame;
    }

    // ---- 接下来演什么 ----
    void Put(string clip, params int[] f) {
        for (int i = 0; i < f.Length; i += 2) line.Enqueue(new Shot { Clip = clip, Frame = f[i], Ms = f[i + 1] });
    }
    int R(int a, int b) { return dice.Next(a, b); }
    void Cut() { line.Clear(); plot.Clear(); until = long.MinValue; }
    void Awake() { asleep = sent = nodded = left = false; }
    bool Sleepy() { return sent || away >= Gone || night && now - touched >= Bed; }

    void Plan() {
        if (held) { Put("picked_up", 1, 180, 2, 170, 3, 180, 4, 170); return; }
        if (doing == Doing.Think) { Ponder(); return; }
        if (doing == Doing.Look) { Put("stand_read", 1, 420, 3, 460, 4, 520, 3, 420, 2, 150, 1, 380); return; }
        if (doing == Doing.Write) { Scribble(); return; }
        if (Sleepy()) { plot.Clear(); Drift(); return; } nodded = false; if (plot.Count == 0) Chapter(); plot.Dequeue()();
    }
    /// 困了：先坐下，点着头惊醒一次，再撑不住，最后趴下
    void Drift() {
        if (asleep) { Put("sleep", 1, 700, 2, 700, 3, 900, 4, 700); return; }
        if (PoseOf(Clip) == Pose.Stand) { Put("sit_read", 1, 1800, 2, 200, 1, 900); return; }
        if (!sent && !nodded) { nodded = true; Nod(); return; } Put("doze_off", 6, 700, 2, 900, 3, 2200); asleep = true;
    }
    /// 没事时的一小段：站着看书、想一想、溜达、坐下看书、喝茶、记笔记，再站起来
    void Chapter() {
        if (keen) { keen = false; Add(1, Read); Add(1, Stroll); Add(1, Read); return; }
        if (PoseOf(Clip) == Pose.Stand) {
            Add(R(1, 3), Read);
            if (Roam) Add(1, Stroll);
            Add(1, Read);
            if (dice.Next(2) == 0) { Add(1, Ponder); Add(1, Read); }
            if (Roam) { Add(1, Stroll); Add(1, Read); }
            if (now - touched > Gone && dice.Next(5) < 2) { Add(1, Peek); Add(1, Read); }
        }
        Add(R(3, 6), SitRead);
        if (now - tea >= gap) Add(1, Tea);
        Add(R(4, 8), Scribble);
        Add(R(2, 5), SitRead);
        if (now - touched > Gone * 2 && dice.Next(4) == 0) { Add(1, Nod); Add(1, SitRead); }
        Add(1, Read);
    }
    void Add(int n, Action a) { for (int i = 0; i < n; i++) plot.Enqueue(a); }
    void Read() { Book("stand_read"); } void SitRead() { Book("sit_read"); }
    /// 看书：大部分时间不动，隔几秒眨一下眼，翻一页
    void Book(string clip) { Put(clip, 1, R(1800, 3600), 2, 150, 1, R(1400, 3000), 3, 650, 4, R(1200, 2600), 2, 150, 4, R(500, 1200)); }
    void Ponder() { Put("think", 1, 720, 3, 820, 2, 160, 3, 520, 1, 460); }
    void Scribble() { Put("write", 1, 280, 2, 260, 1, 240, 2, 300, 3, 420, 2, 240, 4, 460); }
    void Wave() { waved = now; Put("wave_hello", 1, 200, 2, 180, 3, 200, 4, 180, 3, 200, 2, 180, 3, 200, 4, 180, 5, 200, 6, 320); }
    void Jump() { Put("jump", 1, 140, 2, 120, 3, 210, 4, 130); }
    void Peek() { Put("peek_book", 4, 380, 1, 900, 3, 700, 2, 1100, 4, 600); }
    void Tea() {
        tea = now;
        gap = R(45, 61) * 60000L;
        for (int i = 0; i < 2; i++) Put("drink_tea", 1, 700, 2, 1100, 3, 600, 4, 1000, 5, 1100, 6, 800);
    }
    void Nod() { Put("doze_off", 1, 1000, 6, 700, 2, 700, 3, 1500, 4, 750, 5, 450, 6, 700, 1, 900); }
    void Soft() { Put("doze_off", 5, 600, 6, 800, 1, 500); }
    /// 马上起来：趴着的先惊醒一下
    void Up() { bool lie = Clip == "sleep"; Awake(); if (lie) Put("doze_off", 4, 480, 5, 260); }
    void Stroll() {
        if (!Roam) return; // 开关已经关了，之前排好的散步就不走了
        double l = Room(-1), r = Room(1);
        int way = dice.NextDouble() * (l + r) < l ? -1 : 1,
            n = Math.Min(R(2, 6), (int)(Math.Max(0, way < 0 ? l : r) / (Speed * Cycle / 1000)));
        if (n < 1) return;
        for (int i = 0; i < n * 4; i++) line.Enqueue(new Shot { Clip = "walk_right", Frame = i % 4 + 1, Ms = Cycle / 4, Left = way < 0 });
    }
}
