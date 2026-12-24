// 设置页。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Media;

/// 设置页的内容
class SetView : StackPanel {
    readonly Settings set;
    readonly TextBlock keySay;
    readonly TextBox hot;
    public readonly ShopView Shops;
    readonly RadioButton[] size = new RadioButton[3], coin = new RadioButton[2];
    readonly CheckBox web, only, show, pet, walk, boot;
    readonly TextBlock bootSay, space = Look.Text("", 13.5, Look.Ink);
    readonly Grid spaceRow;
    readonly Button pickSpace;
    bool filling;
    public Func<int, int, bool> Hotkey = (m, v) => true;
    public Func<string, string> Browse = f => null; // 让用户挑一个文件夹，null 就是没挑
    public event Action Close, Quit, Pet;

    public static Grid Field(string name, UIElement e) {
        var g = new Grid { Margin = new Thickness(0, 0, 0, 11), MinHeight = 34 };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var t = Look.Text(name, 13, Look.Mute);
        t.HorizontalAlignment = HorizontalAlignment.Right;
        t.Margin = new Thickness(0, 0, 14, 0);
        g.Children.Add(t);
        g.Children.Add(Look.At(e, 0, 1));
        return g;
    }
    /// 空着的时候，框里显示一句提示
    public static Grid Hint(TextBox box, string s) {
        var g = new Grid();
        var t = Look.Text(s, 13.5, Look.B(0xFF9A9EA8));
        t.IsHitTestVisible = false;
        t.Margin = new Thickness(14, 0, 0, 0);
        box.TextChanged += delegate { t.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
        t.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        g.Children.Add(box);
        g.Children.Add(t);
        return g;
    }
    public static TextBox Box() { return new TextBox { Style = Look.Get("Box"), FontSize = 14 }; }
    public static RadioButton Pick(string group, string s, Action f) {
        var r = new RadioButton {
            Style = Look.Get("Pick"), GroupName = group, Content = s, FontSize = 13, Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        r.Checked += delegate { f(); };
        return r;
    }

    public SetView(Settings s) {
        set = s; Margin = new Thickness(20, 16, 30, 18); Width = 530;
        var cross = Look.Button("Plain", "×", () => { if (Close != null) Close(); });
        cross.FontSize = 20;
        var title = Look.Text("设置", 17, Look.Ink);
        title.FontWeight = FontWeights.Bold;
        var ver = Look.Text(Boot.Version, 12.5, Look.Mute);
        ver.Margin = new Thickness(10, 4, 0, 0);
        var head = Look.Ends(Look.Row(title, ver), cross);
        head.Margin = new Thickness(10, 0, -10, 14);
        Children.Add(head);
        Shops = new ShopView(s);
        Children.Add(Shops);
        hot = Box();
        hot.Width = 130;
        hot.IsReadOnly = true;
        hot.Cursor = Cursors.Hand;
        Children.Add(new Border { Height = 1, Background = Look.Line, Margin = new Thickness(10, 5, 0, 16) });
        keySay = Look.Text("点一下，再按新的组合键", 12.5, Look.Mute);
        keySay.Margin = new Thickness(12, 0, 0, 0);
        Children.Add(Field("快捷键", Look.Row(hot, keySay)));
        hot.PreviewKeyDown += (o, e) => { e.Handled = true; Pressed(e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers); };
        web = Look.Switch("联网搜索", true);
        web.Margin = new Thickness(0, 0, 26, 0);
        only = Look.Switch("带上整个屏幕", false);
        web.Click += delegate { set.Search = web.IsChecked == true; set.Save(); };
        only.Click += delegate { set.Whole = only.IsChecked == true; set.Save(); };
        Children.Add(Field("默认打开", Look.Row(web, only)));
        space.TextWrapping = TextWrapping.NoWrap;
        space.TextTrimming = TextTrimming.CharacterEllipsis;
        space.MaxWidth = 250;
        pickSpace = Look.Button("Chip", "", () => { string to = Browse(set.Aide.Space); if (to == null) return; set.Aide.Space = to; set.Save(); Where(); });
        pickSpace.FontSize = 12.5;
        pickSpace.Margin = new Thickness(12, 0, 0, 0);
        spaceRow = Field("工作区", Look.Row(space, pickSpace));
        Children.Add(spaceRow);
        show = Look.Switch("", true);
        show.Margin = new Thickness(-7, 0, 12, 0);
        show.Click += delegate { set.ShowThought = show.IsChecked == true; set.Save(); };
        Children.Add(Field("思考过程", Look.Row(show, Look.Text("显示在答案上面，点一下展开或收起", 12.5, Look.Mute))));
        pet = Look.Switch("", true);
        pet.Margin = new Thickness(-7, 0, 12, 0);
        pet.Click += delegate { set.Pet = pet.IsChecked == true; walk.IsEnabled = set.Pet; set.Save(); if (Pet != null) Pet(); };
        walk = Look.Switch("自己走动", false);
        walk.Margin = new Thickness(24, 0, 0, 0);
        walk.Click += delegate { set.Walk = walk.IsChecked == true; set.Save(); if (Pet != null) Pet(); };
        Children.Add(Field("桌面小人", Look.Row(pet, Look.Text("点一下提问，右键出菜单", 12.5, Look.Mute), walk)));
        boot = Look.Switch("", false);
        boot.Margin = new Thickness(-7, 0, 12, 0);
        bootSay = Look.Text("", 12.5, Look.Mute);
        boot.Click += delegate {
            bool want = boot.IsChecked == true;
            bootSay.Text = Boot.Set(want) ? BootSays : "没改成，可能被安全软件拦下了";
            boot.IsChecked = Boot.On;
        };
        Children.Add(Field("开机启动", Look.Row(boot, bootSay)));
        for (int i = 0; i < 3; i++) {
            int n = i;
            size[i] = Pick("size", new[] { "小", "中", "大" }[i], () => { if (filling) return; set.Size = n; set.Save(); });
        }
        for (int i = 0; i < 2; i++) {
            string c = new[] { "CNY", "USD" }
            [i];
            coin[i] = Pick("coin", new[] { "人民币", "美元" }[i], () => { if (filling) return; set.Coin = c; set.Save(); });
        }
        var money = Look.Text("金额显示", 13, Look.Mute);
        money.Margin = new Thickness(18, 0, 14, 0);
        Children.Add(Field("文字大小", Look.Row(Look.Row(size), money, Look.Row(coin))));
        var quit = Look.Button("Plain", "退出程序", () => { if (Quit != null) Quit(); });
        quit.FontSize = 12.5;
        quit.Margin = new Thickness(0, 0, -6, 0);
        var foot = Look.Text("关掉这个窗口后，程序还在右下角。", 12.5, Look.Mute);
        foot.Margin = new Thickness(10, 0, 0, 0);
        Children.Add(Look.Ends(foot, quit));
        Fill();
    }
    public void Tell(string s, Brush c) { Shops.Tell(s, c); }
    public string Said { get { return Shops.Said; } }
    /// 换了供应商或模型
    public void Switched() { Shops.Refresh(); }
    public void Fill() {
        filling = true;
        Shops.Start();
        hot.Text = KeyName(set.Mod, set.Vk);
        web.IsChecked = set.Search;
        only.IsChecked = set.Whole;
        show.IsChecked = set.ShowThought;
        pet.IsChecked = set.Pet;
        walk.IsChecked = set.Walk;
        walk.IsEnabled = set.Pet;
        boot.IsChecked = Boot.On;
        bootSay.Text = BootSays;
        Where();
        size[Math.Max(0, Math.Min(2, set.Size))].IsChecked = true;
        coin[set.Coin == "USD" ? 1 : 0].IsChecked = true;
        filling = false;
    }
    /// 助手默认的工作区。没装助手就用不上，不显示
    void Where() {
        string now = set.Aide.Space;
        spaceRow.Visibility = Agy.Here ? Visibility.Visible : Visibility.Collapsed;
        space.Text = now.Length > 0 ? FolderMenu.Nice(now) : "还没选，第一次让助手做事时会问你";
        space.Foreground = now.Length > 0 ? Look.Ink : Look.Mute;
        space.FontSize = now.Length > 0 ? 13.5 : 12.5;
        space.ToolTip = (now.Length > 0 ? now + "。" : "") + "助手在这个文件夹里随便看，做好的文件也放这里。改了只管以后新的对话。";
        pickSpace.Content = now.Length > 0 ? "换一个…" : "选文件夹…";
    }
    const string BootSays = "登录 Windows 后自己打开，安静待在右下角";
    public CheckBox BootBox { get { return boot; } }
    public CheckBox WalkBox { get { return walk; } }
    // 自测用
    public string Space { get { return spaceRow.Visibility == Visibility.Visible ? space.Text + "/" + pickSpace.Content : ""; } }
    public Button SpaceButton { get { return pickSpace; } }
    public CheckBox ShowBox { get { return show; } }
    public RadioButton[] Coin { get { return coin; } }
    public void Pressed(Key k, ModifierKeys mod) {
        if (
            k == Key.LeftCtrl || k == Key.RightCtrl || k == Key.LeftAlt || k == Key.RightAlt || k == Key.LeftShift || k == Key.RightShift
            || k == Key.LWin || k == Key.RWin || k == Key.ImeProcessed || k == Key.None)
            return;
        int m = (int)(mod & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift)), v = KeyInterop.VirtualKeyFromKey(k);
        bool f = k >= Key.F1 && k <= Key.F24;
        if (!f && (m & 3) == 0) { keySay.Text = "要带上 Ctrl 或 Alt，或者用 F1–F12"; return; }
        if (!Hotkey(m, v)) { keySay.Text = KeyName(m, v) + " 被别的软件占用了，换一个"; return; }
        set.Mod = m; set.Vk = v; set.Save(); hot.Text = KeyName(m, v); keySay.Text = "换好了";
    }
    public string KeySaid { get { return keySay.Text; } }
    public static string KeyName(int mod, int vk) {
        string k = KeyInterop.KeyFromVirtualKey(vk).ToString(); if (Regex.IsMatch(k, @"^D\d$")) k = k.Substring(1);
        return ((mod & 2) != 0 ? "Ctrl + " : "") + ((mod & 1) != 0 ? "Alt + " : "") + ((mod & 4) != 0 ? "Shift + " : "") + k;
    }
}
