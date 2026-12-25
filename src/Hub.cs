// 管窗口：提问画面、答案、设置，什么时候打开、放在哪。快捷键也在这里。
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using GdiBitmap = System.Drawing.Bitmap;

class Hub {
    public readonly Client client;
    public readonly AnswerView answer;
    public readonly PastView past = new PastView();
    public readonly SetView desk;
    public readonly Tray tray;
    public readonly Pet pet;
    public readonly Bubble bubble;
    public readonly Chat chat;
    public Sheet answerWin, deskWin;
    public Sizer sizer; // 答案窗口的大小
    public Window ask, big; // big：点开的大图
    public AskView view;
    public MarkView mark;
    public Func<System.Drawing.Rectangle, GdiBitmap> Grab = Shot.Take;
    public Func<int, int, int, bool> Hot; // 登记快捷键：编号、组合键；组合键是 0 就是不要了。自测时换掉
    public Func<bool> Front;               // 正在答案窗口里，自测时换掉
    const int Main = 1, Trial = 2, Own = 10; // 编号：提问的；试一下有没有被占的；从 Own 起，我的按钮一个一个
    int armed;    // 给几个按钮登记过
    readonly Settings set;
    readonly double scale;
    readonly Grid pages = new Grid();
    readonly HwndSource hook;
    bool unseen;  // 答完时窗口收着，用户还没看到
    int listing;  // 第几次读历史，只认最后一次
    /// 小人要说的一句。Of：说的是哪次对话；Old：已经说过了
    class Word { public Talk Of; public string Head, More; public bool Good, Stay, Old, Plain; } // Plain：普通回答，不是助手的事
    Word word;    // null 就是没话说
    public double Scale { get { return scale; } }

    public Hub(Settings s) {
        set = s;
        using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96.0;
        hook = new HwndSource(new HwndSourceParameters("Asking") { Width = 0, Height = 0, WindowStyle = 0 });
        hook.AddHook((IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) => {
            if (m == 0x312) { done = true; Heard(w, l); }
            return IntPtr.Zero;
        });
        Hot = Register;
        Front = () => answerWin != null && answerWin.IsActive;
        client = new Client(s);
        answer = new AnswerView(s) { Cost = t => client.Cost(t), Open = Browse, Copied = Copy };
        desk = new SetView(s) { Hotkey = Change };
        desk.Quicks.Free = (m, v) => { bool ok = Hot(Trial, m, v); Hot(Trial, 0, 0); return ok; };
        desk.Quicks.Changed = () => { if (view != null) view.Renew(); answer.Renew(); return Arm(); };
        desk.Shops.Ask = p => client.List(p);
        desk.Shops.Try = (p, m) => client.Test(p, m, Pictures.Number("4827"), "4827");
        desk.Shops.Use += Use;
        desk.Shops.Changed += Named;
        tray = new Tray(s, scale, hook.Handle);
        pet = tray.Pet;
        bubble = new Bubble(pet);
        chat = new Chat(s, client, answer, pet.Life);

        chat.Ended += t => {
            if (chat.Shows(t)) unseen = !answer.IsVisible;
            if (past.IsVisible) List();
            Tell(t);
        };
        chat.Need += Nod;
        answer.Orders.Open = p => Launch(p, null);
        answer.Orders.Near = p => Launch("explorer.exe", "/select,\"" + p + "\"");
        answer.Orders.Browse = f => Folder(f, answerWin);
        answer.Orders.Calls = () => set.Pet;
        answer.Orders.Swap = a => { Hire(a); chat.Swap(a); };
        desk.Browse = f => Folder(f, deskWin);
        desk.Hire += Hire;
        answer.IsVisibleChanged += delegate {
            if (!answer.IsVisible) return;
            unseen = false;
            if (word != null && chat.Shows(word.Of)) Hush();
        };
        answer.New += Start;
        answer.More += More;
        answer.Pick.Use += Use;
        answer.Pick.Think += Think;
        answer.Pick.Hire += a => answer.Orders.Swap(a); // 清单正摆在眼前，就连它一起换
        answer.Pick.Manage += OpenDesk;
        answer.Swap += p => { Use(p, p.Model); chat.Again(); };
        answer.Big += p => Enlarge(p, answerWin, () => { answer.Field.Redraw(); answer.Input.Focus(); });
        answer.Close += () => answerWin.Hide();
        answer.Old += ShowPast;
        past.Back += () => Page(false);
        past.Close += () => answerWin.Hide();
        past.Open += r => { chat.Reopen(r); Page(false); };
        past.Gone += Forget;
        pages.Children.Add(answer);
        pages.Children.Add(past);
        Page(false);
        desk.Pet += ShowPet;
        desk.Close += () => deskWin.Hide();
        desk.Quit += Leave;

        pet.Tapped += Tap;
        pet.Fed += Feed;
        pet.Offered += on => { if (on) bubble.Say("给我看看？", "松手就行", false, 0); else Speak(); };
        bubble.Tapped += () => { if (word != null) Hear(); };
        bubble.Faded += () => { if (word != null && word.Plain) word = null; else if (word != null) word.Old = true; }; // 普通回答说过就算，历史里有
        tray.CanLast = () => chat.Any;
        tray.Ask += Start;
        tray.Last += ShowAnswer;
        tray.Past += ShowPast;
        tray.Desk += OpenDesk;
        tray.Quit += Leave;
        tray.Switched += () => { ShowPet(); desk.Fill(); };
    }
    /// 接口填好了就安静待着，看得到小人就够了；boot：开机自己启动的
    public void Open(bool boot) {
        tray.Open();
        bool ok = Hot(Main, set.Mod, set.Vk);
        string mine = Arm();
        ShowPet();
        if (!ok || mine.Length > 0 || !set.Now.Ready || !boot && !set.Pet) OpenDesk();
        string say = set.Trouble + (ok ? "" : "快捷键 " + SetView.KeyName(set.Mod, set.Vk) + " 被别的软件占用了，在下面换一个。") + mine;
        if (say.Length > 0) desk.Tell(say, Look.Bad);
    }
    public void Shut() {
        chat.Shut();
        bubble.Close();
        tray.Dispose();
        hook.Dispose();
    }
    static void Leave() { Sheet.Leaving = true; Application.Current.Shutdown(); }

    // ---- 快捷键 ----
    /// 同一个编号先去掉原来的。程序退出、窗口没了，Windows 自己会全部去掉
    bool Register(int id, int mod, int vk) {
        Native.UnregisterHotKey(hook.Handle, id);
        return vk == 0 || Native.RegisterHotKey(hook.Handle, id, (uint)mod | 0x4000, (uint)vk);
    }
    /// 换提问的快捷键。新的不行，就还用原来的
    bool Change(int mod, int vk) {
        if (Hot(Main, mod, vk)) return true;
        Hot(Main, set.Mod, set.Vk);
        return false;
    }
    /// 我的按钮，快捷键全部重新登记。返回没登记上的是哪几个
    string Arm() {
        while (armed > 0) Hot(Own + --armed, 0, 0);
        var bad = new System.Collections.Generic.List<string>();
        foreach (var q in set.Quicks) {
            if (q.Vk != 0 && !Hot(Own + armed, q.Mod, q.Vk)) bad.Add("“" + q.Name + "”的 " + q.Key);
            armed++;
        }
        return bad.Count == 0 ? "" : "我的按钮里，" + string.Join("、", bad) + " 被别的软件占用了，点开它换一个。";
    }
    /// 按了快捷键。设置里正等着按组合键的话，这一下是按给它的，不提问
    public void Heard(IntPtr id, IntPtr keys) {
        int n = (int)id.ToInt64(), k = (int)keys.ToInt64();
        var box = desk.Listening;
        if (box != null) box.Got(k & 7, k >> 16 & 0xFFFF);
        else if (n == Main) Start();
        else if (n >= Own && n - Own < set.Quicks.Count) Press(set.Quicks[n - Own]);
    }
    /// 按了一个按钮的快捷键。正在答案窗口里、又放好了图或文件，就直接发；不然截屏，框完再发
    void Press(Quick q) {
        if (!Front() || !answer.Use(q)) Shoot(false, null, q);
    }
    static void Browse(string url) {
        Uri to;
        if (!Uri.TryCreate(url, UriKind.Absolute, out to) || to.Scheme != "https" && to.Scheme != "http") return;
        try { Process.Start(new ProcessStartInfo(to.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { }
    }
    /// 打开做好的文件，或者它在的文件夹
    static void Launch(string what, string with) {
        try { Process.Start(new ProcessStartInfo(what, with ?? "") { UseShellExecute = true }); }
        catch (Exception) { MessageBox.Show("打不开，可能已经挪走了：" + what, "Asking"); }
    }
    /// 让用户挑个文件夹当工作区。太大的、系统的不让选。over：盖在哪个窗口上面
    static string Folder(string from, Window over) {
        using (var d = new Forms.FolderBrowserDialog { SelectedPath = from, Description = "选一个文件夹当工作区：助手在里面随便看，做好的文件也放这里。" }) {
            if (d.ShowDialog(new Owner { Handle = new WindowInteropHelper(over).Handle }) != Forms.DialogResult.OK) return null;
            if (Gate.Fits(d.SelectedPath)) return d.SelectedPath;
            MessageBox.Show(over, "这里范围太大，或者是系统和软件用的地方。换一个小一点的文件夹。", "Asking");
            return null;
        }
    }
    class Owner : Forms.IWin32Window { public IntPtr Handle { get; set; } }
    /// 助手有一步清单里没有，要用户点头：把窗口叫出来。正截着屏、正写着字就不打断，让小人说一声
    void Nod(Talk t) {
        bool front = chat.Shows(t), typing = answer.Busy || answer.Field.Text.Length > 0 || answer.Field.Pics.Count + answer.Field.Docs.Count > 0;
        if (ask != null || big != null || !front && typing) {
            if (!front && typing) answer.Tell("后台那件事在等你点头，去“历史”里点开它");
            Tell(t);
            return;
        }
        if (!front) chat.Waiting();
        Bring();
    }
    void Bring() {
        if (answerWin == null) Place(Forms.Screen.PrimaryScreen.Bounds, System.Drawing.Rectangle.Empty);
        ShowAnswer();
    }

    // ---- 小人说一声 ----
    /// 答完了，或者助手的事到了哪一步。用户正看着就不用说；自己叫停的也不用说
    void Tell(Talk t) {
        var e = t.Last.Errand;
        if (e == null && !set.Pet) return; // 小人关着，攒着的旧话以后再说就怪了
        if (chat.Shows(t) && answer.IsVisible || t.Last.Note == Talk.Halted || e != null && (e.Step == Step.Off || e.Halted)) return;
        if (word != null && word.Of != t && !word.Plain && (e == null || word.Of.Last.Errand != null && word.Of.Last.Errand.Asking != null)) return; // 助手的事还没看，别被普通回答盖掉；正卡着等用户的，谁都不能盖
        var w = new Word { Of = t, More = "点我看", Plain = e == null };
        int did = e == null ? 0 : e.Todo.Count(j => j.Did), fine = e == null ? 0 : e.Todo.Count(j => j.Fine);
        if (t.Last.Opening != null) w.Head = t.Last.Opening.All.All(x => x.At.Length > 0) ? "打开了" : t.Last.Opening.Good ? "要打开哪个，点一下" : "没打开";
        else if (e == null) { w.Head = !t.Failed ? "答好了" : t.Last.Answer.Length > 0 ? "没答完" : "没答上来"; w.Good = !t.Failed; }
        else if (e.Asking != null) { w.Head = "有一步等你点头"; w.Stay = true; }
        else if (e.Homeless) { w.Head = "先给我选个工作区"; w.More = "点我选"; }
        else if (e.Step == Step.List) { w.Head = "清单列好了"; w.More = "点我看，勾上的才做"; }
        else if (e.Step != Step.Done) w.Head = "清单没列出来";
        else if (did + fine == e.Todo.Count) { w.Head = did > 0 ? "做好了 " + did + " 件" : "看过了，没有改动"; w.Good = did > 0; }
        else w.Head = "没做完" + (did > 0 ? "，做好 " + did + " 件" : "");
        word = w;
        pet.Wake();
        pet.Life.Call();
        Speak();
    }
    /// 有没说完的就说；小人藏着的时候，等它出来再说
    void Speak() {
        if (word == null || word.Old) bubble.Hide(); else bubble.Say(word.Head, word.More, word.Good, word.Stay ? 0 : Bubble.Brief);
    }
    void Hush() { word = null; bubble.Hide(); }
    /// 点了气泡或小人：打开说的那次对话。正写着的字带过去，别弄丢了
    void Hear() {
        var t = word.Of;
        Hush();
        if (!chat.Shows(t)) { var rest = answer.Field.Take(); chat.Reopen(t.Kept); answer.Field.Give(rest); }
        Bring();
    }
    static void Copy(string t) {
        try { Forms.Clipboard.SetDataObject(t.Replace("\n", "\r\n"), true, 5, 60); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }
    void ShowPet() { tray.Show(ask != null || big != null); Speak(); }
    /// 答案窗口开着，里面有一次对话：小人接着它聊。要问新的，点窗口里的“新问题”，或者先关掉窗口
    bool Going { get { return chat.Any && answerWin != null && answerWin.IsVisible; } }
    /// 点一下小人：有话要说，先给看；还在回答，就只把答案收起来或叫回来；答完了还没看，先给看；没这些事才是提问
    void Tap() {
        if (word != null && !(word.Plain && chat.Busy)) Hear(); // 窗口里正答着：点小人还是收起、叫回，要看后台那个就点气泡
        else if (chat.Busy && answerWin.IsVisible) answerWin.Hide();
        else if (chat.Busy || unseen && chat.Any) ShowAnswer();
        else if (Going) { Page(false); More(); }
        else Start();
    }
    /// 文件拖给了小人。答案窗口开着，就放进它的输入框，还在回答也能先放着；不然截屏问新的
    void Feed(string[] files) {
        if (!Going) { Shoot(false, files); return; }
        ShowAnswer();
        answer.Here.Add(files);
        answerWin.Activate();
        Native.Front(new WindowInteropHelper(answerWin).Handle);
        answer.Here.Input.Focus();
    }

    // ---- 换供应商和模型 ----
    /// 在哪里换都走这里，几个窗口一起变。正在写的答案不受影响，下一句才用新的
    public void Use(Shop p, string model) { set.Use(p, model); set.Save(); Named(); }
    /// 正在用的模型想多深
    public void Think(string level) { set.Now.Choose(set.Now.Model, level); set.Save(); Named(); }
    /// 以后要动手时交给谁。设置里、模型菜单里、清单下面，选的是同一个
    public void Hire(Agent a) { set.Aide.Who = a.Id; set.Save(); desk.Hired(); }
    void Named() {
        answer.Pick.Refresh();
        if (view != null) view.Switch();
        desk.Switched();
    }

    // ---- 设置和历史 ----
    public void OpenDesk() {
        if (deskWin == null)
            MakeDesk();
        desk.Fill();
        deskWin.Topmost = ask != null; // 从提问画面里打开的，要盖在它上面
        deskWin.Show();
        deskWin.Activate();
    }
    /// 存的供应商多了会变高：超过屏幕就能滚，底下露不出来就往上挪
    void MakeDesk() {
        var area = SystemParameters.WorkArea;
        var scroll = Look.Scroll();
        scroll.Content = desk;
        scroll.MaxHeight = area.Height - Sheet.Edge * 2;
        deskWin = new Sheet(scroll, "Asking 设置") {
            SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        deskWin.SizeChanged += delegate {
            double low = area.Bottom - deskWin.ActualHeight;
            if (deskWin.Left < area.Right && deskWin.Left >= area.Left && deskWin.Top > low) deskWin.Top = Math.Max(area.Top, low);
        };
    }
    /// 小窗里显示哪一页：历史，还是答案
    void Page(bool old) {
        past.Visibility = old ? Visibility.Visible : Visibility.Collapsed;
        answer.Visibility = old ? Visibility.Collapsed : Visibility.Visible;
    }
    public void ShowPast() {
        if (answerWin == null) Place(Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds, System.Drawing.Rectangle.Empty);
        past.Tell("");
        past.Fill(null, chat.Any);
        Raise(true);
        List();
    }
    async void List() {
        int mine = ++listing;
        var all = await Task.Run(() => Past.Load());
        if (mine == listing) past.Fill(chat.With(all), chat.Any);
    }
    void Forget(Record r) {
        if (word != null && (r == null || word.Of.Kept.Id == r.Id)) Hush();
        bool mine = chat.Forget(r), ok = Past.Delete(r);
        if (r == null || mine || !ok) ShowPast();
        past.Tell(ok ? "" : "没删干净：可能有备份正被别的软件打开着，关掉它再删一次。");
    }

    // ---- 提问 ----
    /// 新的问题。还在回答的那个不停，在后台答完
    public void Start() { Shoot(false); }
    /// 再截一张图，接着现在这次聊
    public void More() { if (!answer.Busy) Shoot(true); }
    /// 截屏，进入框选和提问。只截鼠标所在的那块屏幕。files：拖给小人的文件；quick：按了哪个按钮的快捷键
    void Shoot(bool more, string[] files = null, Quick quick = null) {
        if (big != null) { big.Activate(); return; }
        if (ask != null) { ask.Activate(); if (files != null) view.Field.Add(files); if (quick != null) view.Use(quick); return; }
        if (!set.Now.Ready) { OpenDesk(); desk.Tell("先把接口填好，再来问。", Look.Bad); return; }
        var before = Native.GetForegroundWindow();
        if (before == hook.Handle && tray.Front != IntPtr.Zero) before = tray.Front;
        bool had = answerWin != null && answerWin.IsVisible;
        var r = Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
        var shot = Take(r);
        if (shot == null) { if (had) answerWin.Show(); ShowPet(); return; }

        // 接着问：写了一半的一起带过去，开关和这次对话现在用的一样
        Draft rest = null;
        if (more) { rest = answer.Field.Take(); rest.Search = chat.Search; }
        var mine = view = new AskView(shot, scale, set, client, rest, quick);
        if (files != null) mine.Field.Add(files);
        var win = ask = Cover(r, mine);
        Action close = () => {
            ask = null;
            view = null;
            if (deskWin != null) deskWin.Topmost = false;
            win.Close();
            ShowPet();
            if (!more && before != IntPtr.Zero) Native.SetForegroundWindow(before);
        };
        mine.Cancel += () => {
            if (more) answer.Field.Give(mine.Field.Take()); else mine.Field.Wipe();
            close();
            shot.Dispose();
            if (had) answerWin.Show();
            if (more) { answerWin.Activate(); answer.Here.Input.Focus(); }
            if (chat.Asks) Bring(); // 刚才在截屏，没打断
        };
        mine.Send += d => {
            var box = mine.Part;
            close();
            chat.Put(d, more);
            if (!more) Place(r, box ?? System.Drawing.Rectangle.Empty); // 接着问就留在原来的地方
            ShowAnswer();
            if (more) answerWin.Activate();
        };
        mine.Big += p => Enlarge(p, win, mine.Redraw);
        mine.Pick.Use += Use;
        mine.Pick.Think += Think;
        mine.Pick.Hire += Hire;
        mine.Pick.Manage += OpenDesk;
        // Alt+F4 和 Esc 一样
        win.Closing += (o, e) => { if (ask == win) { e.Cancel = true; win.Dispatcher.BeginInvoke(new Action(mine.Quit)); } };
        win.Show();
        win.Activate();
        Native.Front(new WindowInteropHelper(win).Handle);
        mine.Input.Focus();
    }
    /// 把一张小图放大，在上面圈重点。from：从哪个窗口点开的；done：关掉以后
    void Enlarge(Pic p, Window from, Action done) {
        if (big != null) return;
        var r = Forms.Screen.FromHandle(new WindowInteropHelper(from).Handle).Bounds;
        var mine = mark = new MarkView(p, r.Width / scale, r.Height / scale, scale);
        var win = big = Cover(r, mine);
        win.Owner = from;
        mine.Done += win.Close;
        win.Closed += delegate {
            big = null;
            mark = null;
            ShowPet();
            from.Activate();
            done();
        };
        ShowPet();
        win.Show();
        win.Activate();
    }
    /// 先把自己的窗口都藏起来再截。锁屏时截不了，返回 null
    GdiBitmap Take(System.Drawing.Rectangle r) {
        if (answerWin != null) answerWin.Hide();
        if (deskWin != null) deskWin.Hide();
        pet.Hide(); // 气泡跟着它一起躲
        Native.DwmFlush();
        Native.DwmFlush();
        try { return Grab(r); } catch (System.ComponentModel.Win32Exception) { return null; }
    }
    /// 盖住整块屏幕的窗口
    Window Cover(System.Drawing.Rectangle r, UIElement content) {
        var w = new Window {
            Title = "Asking", Content = content, Background = Brushes.Black, Topmost = true, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, WindowStartupLocation = WindowStartupLocation.Manual,
            Left = r.X / scale, Top = r.Y / scale, Width = r.Width / scale, Height = r.Height / scale
        };
        w.SourceInitialized += delegate {
            Native.SetWindowPos(new WindowInteropHelper(w).Handle, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x14);
        };
        return w;
    }

    // ---- 答案窗口 ----
    const double Rim = Sheet.Edge * 2;
    /// 答案放右边；框的地方在右边时就放左边，不挡住
    void Place(System.Drawing.Rectangle screen, System.Drawing.Rectangle area) {
        if (answerWin == null) MakeAnswer();
        double w = screen.Width / scale, h = screen.Height / scale, wide = Math.Min(set.Wide + Rim, w), high = Math.Min(set.High + Rim, h);
        bool right = area.IsEmpty || area.X + area.Width / 2 < screen.Width / 2;
        sizer.Put(new Rect(
            screen.X / scale + (right ? w - wide - 14 : 14), screen.Y / scale + Math.Max(0, (h - high) / 2 - 10), wide, high));
    }
    void MakeAnswer() {
        answerWin = new Sheet(pages, "Asking") {
            Topmost = true, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual
        };
        sizer = new Sizer(answerWin, scale, set.Tall);
        sizer.Done += () => {
            set.Tall = sizer.Tall;
            set.Wide = answerWin.Width - Rim;
            if (!set.Tall) set.High = answerWin.Height - Rim;
            set.Save();
        };
    }
    void ShowAnswer() { if (answerWin != null) Raise(false); }
    void Raise(bool old) {
        Page(old);
        answerWin.Show();
        answerWin.Topmost = false;
        answerWin.Topmost = true;
    }
}
