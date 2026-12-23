// 设置页最上面那块：存了哪几家供应商，添加、修改、删除。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

/// 平时是列表；添加或修改时换成一张表
class ShopView : StackPanel {
    readonly Settings set;
    TextBlock say;
    TextBox name, url, more;
    PasswordBox key;
    RadioButton anth;
    WrapPanel tags;
    UIElement entry;                      // 填模型名的格子
    Button test;
    Shop form;                            // 正在改哪家；null 就是列表
    List<string> models;                  // 表里填的模型
    string asked = "";                    // 提醒过换了哪家，Key 要重填
    public event Action<Shop, string> Use;
    public event Action Changed;          // 存了、删了
    public Func<Shop, System.Threading.Tasks.Task<Tested>> Try;

    public ShopView(Settings s) { set = s; Fill(); }
    /// 一家都没存时，直接就是填写的表
    public void Fill() { if (set.Shops.Count > 0) List(); else Edit(new Shop()); }
    /// 别处换了模型。正在填表就不打断
    public void Refresh() { if (form == null) List(); }
    public void Tell(string s, Brush c) { say.Text = s; say.Foreground = c; }
    public string Said { get { return say.Text; } }

    // ---- 列表 ----
    void List() {
        form = null;
        Children.Clear();
        var list = new StackPanel();
        foreach (var p in set.Shops) list.Children.Add(Card(p));
        var add = Look.Button("Chip", "＋ 添加一家", () => Edit(new Shop()));
        add.FontSize = 13;
        say = Look.Text("Key 都加密存在本机，只发给它自己那家。", 13, Look.Mute);
        say.Margin = new Thickness(12, 0, 0, 0);
        var line = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        line.Children.Add(add);
        line.Children.Add(say);
        list.Children.Add(line);
        var row = SetView.Field("供应商", list);
        var label = (FrameworkElement)row.Children[0];
        label.VerticalAlignment = VerticalAlignment.Top;
        label.Margin = new Thickness(0, 12, 14, 0);
        Children.Add(row);
    }
    /// 一家：名字和它的模型，点模型就换
    UIElement Card(Shop p) {
        bool on = p == set.Now;
        var title = Look.Text(p.Name, 14, Look.Ink);
        title.FontWeight = FontWeights.SemiBold;
        var state = Look.Text(p.Owes ? "余额不足" : on ? "正在用" : "", 13, p.Owes ? Look.Bad : Look.Mute);
        state.Margin = new Thickness(8, 0, 0, 0);
        var edit = Look.Button("Plain", "修改", () => Edit(p));
        edit.FontSize = 13;
        edit.Margin = new Thickness(0, 0, -6, 0);
        var names = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (string m in p.Models) {
            string word = m;
            var b = Look.Button(on && m == p.Model ? "Dark" : "Chip", new TextBlock { Text = m, MaxWidth = 300, TextTrimming = TextTrimming.CharacterEllipsis }, () => {
                if (Use != null) Use(p, word);
            });
            b.ToolTip = m; // 太长的看不全
            b.FontSize = 13;
            b.Margin = new Thickness(0, 0, 8, 5);
            names.Children.Add(b);
        }
        var all = new StackPanel();
        all.Children.Add(Look.Ends(Look.Row(title, state), edit));
        all.Children.Add(names);
        return new Border {
            Child = all, Background = Brushes.White, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1),
            BorderBrush = on ? Look.Ink : Look.Line, Padding = new Thickness(12, 7, 12, 5), Margin = new Thickness(0, 0, 0, 8)
        };
    }

    // ---- 添加和修改 ----
    public void Edit(Shop p) {
        form = p;
        asked = "";
        models = p.Models.ToList();
        Children.Clear();
        bool old = set.Shops.Contains(p), only = set.Shops.Count == (old ? 1 : 0);
        if (set.Shops.Count > 0) {
            var title = Look.Text(old ? "修改 " + p.Name : "添加一家", 14, Look.Ink);
            title.FontWeight = FontWeights.SemiBold;
            Children.Add(SetView.Field("", title));
        }
        name = SetView.Box();
        name.Text = p.Name;
        name.MaxLength = 20;
        url = SetView.Box();
        url.Text = p.Url;
        key = new PasswordBox { Style = Look.Get("Box"), FontSize = 14, Password = p.GetKey() };
        var open = SetView.Pick("format", "OpenAI 兼容", () => { });
        anth = SetView.Pick("format", "Anthropic 兼容", () => { });
        anth.IsChecked = p.Anthropic;
        open.IsChecked = !p.Anthropic;
        Children.Add(SetView.Field("名字", SetView.Hint(name, "自己认得就行，不填就按地址起")));
        Children.Add(SetView.Field("接口格式", Look.Row(open, anth)));
        Children.Add(SetView.Field("接口地址", SetView.Hint(url, "服务商给的 Base URL，https:// 开头")));
        Children.Add(SetView.Field("Key", key));
        tags = new WrapPanel();
        more = SetView.Box();
        more.Width = 270;
        more.PreviewKeyDown += (o, e) => {
            if (e.Key == Key.Enter) { e.Handled = true; Add(); }
            else if (e.Key == Key.Back && more.Text.Length == 0 && models.Count > 0) {
                e.Handled = true;
                models.RemoveAt(models.Count - 1);
                Tags();
            }
        };
        entry = SetView.Hint(more, "模型名，要选能看图的；按回车再加");
        Children.Add(SetView.Field("模型", tags));
        Tags();
        test = Look.Button("Dark", "保存并测试", Check);
        test.FontSize = 13;
        var line = Look.Row(test);
        if (set.Shops.Count > 0) {
            var back = Look.Button("Plain", "返回", Fill);
            back.FontSize = 13;
            back.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(back);
        }
        if (old && !only) {
            var del = Look.Sure("删掉这家", "真的删掉？", () => Cut(p));
            del.FontSize = 13;
            Children.Add(SetView.Field("", Look.Ends(line, del)));
        } else Children.Add(SetView.Field("", line));
        say = Look.Text("Key 会加密存在本机。", 13, Look.Mute);
        Children.Add(SetView.Field("", say));
    }
    async void Check() {
        var p = form;
        string bad = Store();
        if (bad != null) { Tell(bad, Look.Bad); return; }
        var mine = say;
        test.IsEnabled = false;
        Tell("存好了，正在测试…", Look.Mute);
        var r = new Tested();
        try { r = await Try(p); } catch (Exception e) { r.Text = "出错了：" + e.Message; }
        if (say != mine) return; // 等的时候走开了
        test.IsEnabled = true;
        Tell(r.Text, r.Good ? Look.Good : Look.Bad);
    }
    /// 填好的模型排成一排，最后是输入的地方
    void Tags() {
        tags.Children.Clear();
        foreach (string x in models) {
            string m = x;
            var cut = Look.Button("Plain", "×", () => { models.Remove(m); Tags(); more.Focus(); });
            cut.ToolTip = "去掉 " + m;
            tags.Children.Add(
                new Border {
                    Child = Look.Row(Look.Text(m, 13, Look.Ink), cut), Background = Brushes.White, BorderBrush = Look.Line,
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15), Padding = new Thickness(12, 2, 3, 2),
                    Margin = new Thickness(0, 2, 8, 6)
                });
        }
        tags.Children.Add(entry);
    }
    void Add() {
        string m = more.Text.Trim();
        if (m.Length > 0 && !models.Contains(m)) models.Add(m);
        more.Text = "";
        Tags();
        more.Focus();
    }
    void Cut(Shop p) {
        set.Drop(p);
        set.Save();
        Fill();
        if (Changed != null) Changed();
    }
    /// 存下来，有问题就说哪里不对
    public string Store() {
        var p = form;
        bool a = anth.IsChecked == true;
        string word = key.Password.Trim(), more1 = more.Text.Trim();
        Uri to;
        try { to = Client.Address(url.Text, a); } catch (UserError e) { return e.Message; }
        var all = models.ToList();
        if (more1.Length > 0 && !all.Contains(more1)) all.Add(more1); // 忘了按回车也算
        if (all.Count == 0) return "还没填模型名。";
        if (word.Length == 0 && !to.IsLoopback) return "还没填 Key。";
        string old = "";
        try { old = Client.Address(p.Url, p.Anthropic).Host; } catch (UserError) { }
        // 不把这家的 Key 发给别家
        if (old.Length > 0 && old != to.Host && asked != to.Host && word.Length > 0 && word == p.GetKey()) {
            asked = to.Host;
            key.Password = "";
            return "接口换了一家，Key 要重新填。";
        }
        try { p.SetKey(word); } catch (Exception) { return "Key 加密失败，没有保存。"; }
        p.Name = name.Text.Trim();
        if (p.Name == Shop.Call(p.Url)) p.Name = ""; // 本来就是按地址起的，地址变了就跟着变
        p.Format = a ? "anthropic" : "openai";
        p.Url = url.Text.Trim();
        p.Models = all;
        set.Keep(p);
        bool ok = set.Save();
        Edit(p); // 名字、标题这些跟着变
        if (Changed != null) Changed();
        return ok ? null : "存不了设置，看看程序所在的文件夹能不能写。";
    }
    // 自测用
    public void Enter(string u, string m, string k) { url.Text = u; models.Clear(); Tags(); more.Text = m; key.Password = k; }
    public string KeyBox { get { return key.Password; } }
    public RadioButton Anth { get { return anth; } }
    public bool Editing { get { return form != null; } }
    public string Named { get { return name.Text; } set { name.Text = value; } }
}
