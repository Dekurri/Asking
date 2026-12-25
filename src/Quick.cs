// 我的按钮：点一下就发写好的那句话，还能配快捷键。这里是它的内容、输入框下面的那一排、设置里的那一行，和记组合键的框。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

/// 一个按钮
class Quick {
    public const int Most = 12; // 最多几个
    public string Name = "", Say = ""; // 按钮上的字；点了发的话
    public int Mod, Vk;                // 快捷键，Vk 是 0 就是没配
    [ScriptIgnore] public string Key { get { return Vk == 0 ? "" : SetView.KeyName(Mod, Vk); } }
    public bool Has(int mod, int vk) { return Vk != 0 && Vk == vk && Mod == mod; }
    /// 一开始就有的四个，和自己加的一样，能改能删
    public static List<Quick> Ready() {
        return new List<Quick> {
            new Quick { Name = "解释一下", Say = Draft.Explain }, new Quick { Name = "翻译", Say = Draft.Translate },
            new Quick { Name = "总结", Say = "总结" }, new Quick { Name = "怎么解决", Say = "怎么解决" }
        };
    }
}

/// 输入框下面的一排按钮，提问画面和答案窗口共用
class Chips : WrapPanel {
    public const double Gap = 12; // 间距用 4 的倍数：Windows 缩放成 125%、175% 也是整像素。不是整的，按钮会少一条边
    readonly Settings set;
    readonly Action<string> go;

    public Chips(Settings set, Action<string> go) {
        this.set = set;
        this.go = go;
        Fill();
    }
    /// 设置里的按钮变了，重新排
    public void Fill() {
        Children.Clear();
        foreach (var x in set.Quicks) {
            var q = x;
            var b = Look.Button("Chip", q.Name, () => go(q.Say));
            b.FontSize = 13;
            b.Margin = new Thickness(0, Gap, Gap, 0);
            b.ToolTip = q.Say + (q.Vk == 0 ? "" : "\n快捷键 " + q.Key);
            Children.Add(b);
        }
    }
    public bool On { set { Visibility = value && Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed; } }
}

/// 点一下，再按一个组合键，就记住它
class KeyBox : DockPanel {
    const string Daily = "ACFNOPSTVWXYZ"; // Ctrl 加这些字母，到处都在用，占了别的软件就用不了
    readonly TextBox box = SetView.Box();
    readonly TextBlock say;
    readonly bool spare;  // 可以不要快捷键
    readonly string done; // 收下以后说什么
    public int Mod, Vk;
    public Func<int, int, string> Take = (m, v) => ""; // 收不收这个组合键：不收就说为什么
    public Func<bool> Listening;                       // 是不是正等着按

    public KeyBox(bool spare, string hint, string done) {
        this.spare = spare;
        this.done = done;
        Listening = () => box.IsKeyboardFocused;
        box.Width = 130;
        box.IsReadOnly = true;
        box.Cursor = Cursors.Hand;
        box.PreviewKeyDown += (o, e) => { e.Handled = true; Pressed(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers); };
        say = Look.Text(hint, 12.5, Look.Mute);
        say.Margin = new Thickness(12, 0, 0, 0);
        Children.Add(box);
        Children.Add(say);
    }
    public string Said { get { return say.Text; } }
    public void Show(int mod, int vk) { Mod = mod; Vk = vk; box.Text = vk == 0 ? "" : SetView.KeyName(mod, vk); }
    public void Pressed(Key k, ModifierKeys mod) {
        if (
            k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift
            || k == Key.LWin || k == Key.RWin || k == Key.ImeProcessed || k == Key.None)
            return;
        if (spare && mod == ModifierKeys.None && (k == Key.Back || k == Key.Delete)) { Show(0, 0); say.Text = "不用快捷键"; return; }
        int m = (int)(mod & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)), v = KeyInterop.VirtualKeyFromKey(k);
        bool f = k >= Key.F1 && k <= Key.F24;
        if (!f && (m & 3) == 0) { say.Text = "要带上 Ctrl 或 Alt，或者用 F1–F12"; return; }
        if (m == 2 && Daily.IndexOf((char)v) >= 0 || m == 1 && k == Key.F4) { say.Text = SetView.KeyName(m, v) + " 平时就要用，换一个"; return; }
        Got(m, v);
    }
    /// 已经登记过的组合键，Windows 不会再给这个框，由 Hub 转过来
    public void Got(int m, int v) {
        string no = Take(m, v);
        if (no.Length > 0) { say.Text = SetView.KeyName(m, v) + " " + no; return; }
        Show(m, v);
        say.Text = done;
    }
}

/// 设置里的“我的按钮”：平时一排按钮，点一个就能改、能删
class QuickView : StackPanel {
    readonly Settings set;
    Quick form; // 正在加或改哪个；null 就是列表
    TextBox name, word;
    TextBlock say;
    public KeyBox Key { get; private set; }            // 填写时才有
    public Func<int, int, bool> Free = (m, v) => true; // 这个组合键没被别的软件占着
    public Func<string> Changed = () => "";            // 存了、删了：快捷键重新登记，没登记上就说是哪个

    public QuickView(Settings s) { set = s; List("", true); }
    public void Start() { List("", true); }
    public string Said { get { return say.Text; } }

    void List(string told, bool ok) {
        form = null;
        Key = null;
        Children.Clear();
        say = Look.Text(told, 12.5, ok ? Look.Mute : Look.Bad);
        var add = Look.Button("Chip", "＋ 加一个", () => Edit(new Quick()));
        add.FontSize = 13;
        if (set.Quicks.Count == 0 && told.Length == 0) {
            say.Text = "常用的话存成按钮，还能配快捷键，框完直接发";
            say.Margin = new Thickness(12, 0, 0, 0);
            var line = new DockPanel();
            line.Children.Add(add);
            line.Children.Add(say);
            Children.Add(SetView.Field("我的按钮", line));
            return;
        }
        var row = new WrapPanel();
        foreach (var x in set.Quicks) {
            var q = x;
            var key = Look.Text(q.Key, 12, Look.Mute);
            key.Margin = new Thickness(q.Vk == 0 ? 0 : 7, 0, 0, 0);
            var b = Look.Button("Chip", Look.Row(Look.Text(q.Name, 13, Look.Ink), key), () => Edit(q));
            b.ToolTip = q.Say + "\n点一下修改";
            b.Margin = new Thickness(0, 0, Chips.Gap, Chips.Gap);
            row.Children.Add(b);
        }
        add.Margin = new Thickness(0, 0, Chips.Gap, Chips.Gap);
        if (set.Quicks.Count < Quick.Most) row.Children.Add(add);
        if (told.Length == 0) say.Text = "点一个就能改字、配快捷键，也能删";
        var all = new StackPanel();
        all.Children.Add(row);
        all.Children.Add(say);
        var field = SetView.Field("我的按钮", all);
        High(field, 5);
        Children.Add(field);
    }
    /// 标题靠上
    static void High(Grid field, double down) {
        var t = (FrameworkElement)field.Children[0];
        t.VerticalAlignment = VerticalAlignment.Top;
        t.Margin = new Thickness(0, down, 14, 0);
    }
    static UIElement Line(string label, UIElement e) {
        var t = Look.Text(label, 13, Look.Mute);
        t.Width = 54;
        var d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        d.Children.Add(t);
        d.Children.Add(e);
        return d;
    }
    public void Edit(Quick q) {
        form = q;
        bool old = set.Quicks.Contains(q);
        Children.Clear();
        name = SetView.Box();
        name.MaxLength = 8;
        name.Text = q.Name;
        word = SetView.Box();
        word.MaxLength = 500;
        word.Text = q.Say;
        word.ToolTip = "太长看不全时，按左右方向键";
        Key = new KeyBox(true, "可以不配。点一下，再按组合键", "可以用，保存后生效；按退格键去掉") { Take = Judge };
        Key.Show(q.Mod, q.Vk);

        var title = Look.Text(old ? "修改“" + q.Name + "”" : "加一个按钮", 14, Look.Ink);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(0, 0, 0, 9);
        var all = new StackPanel();
        all.Children.Add(title);
        var rest = Quick.Ready().Where(r => set.Quicks.All(x => x.Name != r.Name)).ToList(); // 删掉过的，点一下就能找回来
        if (!old && rest.Count > 0) {
            var ready = new WrapPanel();
            foreach (var x in rest) {
                var r = x;
                var b = Look.Button("Chip", r.Name, () => { name.Text = r.Name; word.Text = r.Say; });
                b.FontSize = 13;
                b.Margin = new Thickness(0, 0, 8, 0);
                ready.Children.Add(b);
            }
            all.Children.Add(Line("现成的", ready));
        }
        all.Children.Add(Line("名字", SetView.Hint(name, "写在按钮上，最多 8 个字")));
        all.Children.Add(Line("发的话", SetView.Hint(word, "比如：润色一下，口气自然点")));
        all.Children.Add(Line("快捷键", Key));

        var save = Look.Button("Dark", "保存", () => { string bad = Store(); if (bad != null) { say.Text = bad; say.Foreground = Look.Bad; } });
        save.FontSize = 13;
        var back = Look.Button("Plain", "返回", Start);
        back.FontSize = 13;
        back.Margin = new Thickness(8, 0, 0, 0);
        UIElement foot = Look.Row(save, back);
        if (old) {
            var del = Look.Sure("删掉", "真的删掉？", () => { set.Quicks.Remove(q); Keep("删掉了。"); });
            del.FontSize = 13;
            foot = Look.Ends(foot, del);
        }
        all.Children.Add(foot);
        say = Look.Text("放了图、文件，或者框住了东西，它就在输入框下面，点一下就发。", 12.5, Look.Mute);
        say.Margin = new Thickness(0, 8, 0, 0);
        all.Children.Add(say);
        var field = SetView.Field("我的按钮", new Border {
            Child = all, Background = Brushes.White, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = Look.Line, Padding = new Thickness(12, 10, 12, 10)
        });
        High(field, 12);
        Children.Add(field);
        name.Focus();
    }
    /// 这个组合键能不能给它用
    string Judge(int m, int v) {
        if (set.Mod == m && set.Vk == v) return "是提问用的，换一个";
        var q = set.Quicks.FirstOrDefault(x => x != form && x.Has(m, v));
        if (q != null) return "“" + q.Name + "”在用，换一个";
        return form.Has(m, v) || Free(m, v) ? "" : "被别的软件占用了，换一个";
    }
    /// 存下来，有问题就说哪里不对
    public string Store() {
        var q = form;
        string n = name.Text.Trim(), s = word.Text.Trim();
        if (n.Length == 0) return "起个名字，写在按钮上。";
        if (s.Length == 0) return "写上点了要发的话。";
        if (set.Quicks.Any(x => x != q && x.Name == n)) return "已经有一个叫“" + n + "”的了，换个名字。";
        q.Name = n;
        q.Say = s;
        q.Mod = Key.Mod;
        q.Vk = Key.Vk;
        if (!set.Quicks.Contains(q)) set.Quicks.Add(q);
        Keep(q.Vk == 0 ? "存好了，它就在输入框下面，点一下就发。" : "存好了。按 " + q.Key + "，框完松手就发。");
        return null;
    }
    void Keep(string told) {
        bool ok = set.Save();
        string bad = (ok ? "" : "存不了设置，看看程序所在的文件夹能不能写。") + Changed();
        List(bad.Length > 0 ? bad : told, bad.Length == 0);
    }
    // 自测用
    public bool Editing { get { return form != null; } }
    public void Enter(string n, string s) { name.Text = n; word.Text = s; }
    public string Filled { get { return name.Text + "/" + word.Text; } }
}
