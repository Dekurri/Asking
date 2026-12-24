// 自测：拖文件给小人、小人说一声、每次对话各用各的工作区。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Test {
    /// 假装把东西拖到上面。what：拖到哪一步；不给文件就是拖着文字。返回鼠标该变成什么样，没人管是 Scroll
    static DragDropEffects Haul(UIElement to, RoutedEvent what, params string[] files) {
        var data = files.Length == 0 ? new DataObject("文字") : new DataObject(DataFormats.FileDrop, files);
        var e = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance)[0].Invoke(new object[] { data, DragDropKeyStates.None, DragDropEffects.All, to, new System.Windows.Point() });
        e.RoutedEvent = what;
        to.RaiseEvent(e);
        return e.Handled ? e.Effects : DragDropEffects.Scroll;
    }
    static List<Button> Offs(DependencyObject d) { return Under(d).OfType<Button>().Where(b => (b.Content as string) == "×").ToList(); }

    /// 收哪些、怎么读、输入框里和答案窗口里的样子
    static void Take(Bitmap shot) {
        Gate.Home = Path.Combine(dir, "home"); string d = Fresh("docs"), why;
        Func<string, byte[], string> put = (name, b) => { string p = Path.Combine(d, name); File.WriteAllBytes(p, b); return p; };
        Func<string, Doc> load = p => { string no; var x = Doc.Of(p, out no); if (x != null) x.Load(); return x; };
        Func<string, string> refuse = p => { string no; return Doc.Of(p, out no) == null ? no : ""; };
        string note = put("读书笔记.md", Encoding.UTF8.GetBytes("# 笔记\n第一段")); var doc = Doc.Of(note, out why);
        Is("文字文件：收下，写着在哪，先不留内容", doc != null && why == "" && doc.Name == "读书笔记.md" && doc.Small == FolderMenu.Nice(d) && doc.Text == null && !doc.Folder, why);
        Is("发送时才读，读到的是最新的", load(note).Text == "# 笔记\n第一段"); doc.Load(); File.WriteAllText(note, "改过了"); doc.Load(); Is("改过再发，发的是改过的", doc.Text == "改过了", doc.Text);
        Is("几种编码都读得对", load(put("a.txt", Encoding.GetEncoding("gb18030").GetBytes("中文内容"))).Text == "中文内容" && load(put("b.csv", Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("中文内容")).ToArray())).Text == "中文内容" && load(put("c.md", new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes("中文内容")).ToArray())).Text == "中文内容");
        doc = load(put("长.txt", Encoding.UTF8.GetBytes("a" + new string('中', 100000)))); Is("太长的只看前面，正好切在半个字上也不乱", doc.Cut && doc.Text.Length == Doc.Long && doc.Text.TrimStart('a').All(c => c == '中') && doc.Small.Contains("太长"), doc.Small); doc = load(put("长2.txt", Encoding.UTF8.GetBytes(new string('中', Doc.Long)))); Is("正好这么长不算长", !doc.Cut && doc.Text.Length == Doc.Long);
        Is("不收的说清原因", refuse(put("a.docx", new byte[] { 1 })).Contains("收不了") && refuse(put("坏.txt", new byte[] { 1, 0, 2 })).Contains("不是文字") && refuse(d + "\\没有.md").Contains("打不开") && refuse("C:\\").Contains("范围太大") && refuse(Environment.GetFolderPath(Environment.SpecialFolder.Windows)).Contains("系统"), refuse(d + "\\没有.md"));
        using (File.Open(note, FileMode.Open, FileAccess.Read, FileShare.None)) Is("被占着的说打不开", refuse(note).Contains("占着"), refuse(note));
        string shelf = Fresh("docs\\笔记合集"); File.WriteAllText(shelf + "\\一.md", "x"); File.WriteAllText(shelf + "\\二.md", "x"); File.WriteAllText(shelf + "\\藏.ini", "x"); File.SetAttributes(shelf + "\\藏.ini", FileAttributes.Hidden); doc = Doc.Of(shelf + "\\", out why); Is("文件夹：数数有几个，藏起来的不算", doc.Folder && doc.Name == "笔记合集" && doc.Small == "整个文件夹，2 个文件", doc.Small); Directory.CreateDirectory(shelf + "\\小"); Is("有子文件夹也说", Doc.Of(shelf, out why).Small == "整个文件夹，2 个文件和 1 个子文件夹");
        // 图片
        string pic = Path.Combine(d, "图.png"), tilt = Path.Combine(d, "照片.jpg"); using (var b = Plain(300, 200)) { b.Save(pic, ImageFormat.Png); var way = (PropertyItem)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(typeof(PropertyItem)); way.Id = 0x112; way.Type = 3; way.Len = 2; way.Value = new byte[] { 6, 0 }; b.SetPropertyItem(way); b.Save(tilt, ImageFormat.Jpeg); }
        using (var b = Doc.Picture(pic)) Is("图片文件当图用", Doc.Drawn(pic) && b.Width == 300 && b.Height == 200); using (var b = Doc.Picture(tilt)) Is("手机横着存的照片，转正", b.Width == 200 && b.Height == 300, b.Size); Is("坏的图不出错", Doc.Picture(put("坏.png", new byte[] { 1, 2 })) == null); File.Delete(pic + "x"); File.Move(pic, pic + "x"); File.Move(pic + "x", pic); Is("读完就放手，不占着文件", true);

        // 提问画面
        var set = new Settings { Now = { Url = "https://api.deepseek.com" } }; double k = shot.Width / 1280.0; Draft sent = null; var v = new AskView(shot, k, set); v.Send += x => sent = x;
        Is("没放文件：单纯提问", !v.Sees && Chips(v) == Visibility.Hidden); v.Field.Add(new[] { note, shelf, note, d + "\\a.docx" }); Is("文件和文件夹都在输入框上面，重复的只算一个，不收的说一声", v.Field.Docs.Count == 2 && v.Field.Pics.Count == 0 && Texts(v.Thumbs).Contains("读书笔记.md") && Texts(v.Thumbs).Contains("笔记合集") && Texts(v.Thumbs).Any(x => x.Contains("a.docx”收不了")), string.Join("|", Texts(v.Thumbs))); Is("提示说收到了，常用问题也在", v.Ghost == "文件收到啦！想让我拿它做什么？" && v.Sees && Chips(v) == Visibility.Visible, v.Ghost); Draw(v, v.Width, v.Height, "docs-ask");
        v.Go(null); Is("没打字直接发：总结一下", sent.Text == "总结一下" && sent.Docs.Count == 2 && sent.Pics.Count == 0); v.Field.Add(new[] { pic }); v.Go(null); Is("图片文件和贴进来的图一样", v.Field.Pics.Count == 1 && sent.Pics.Single().Pasted && sent.Text == "解释一下"); Click(Offs(v.Thumbs)[1]); Is("点 × 去掉文件夹", v.Field.Docs.Single().Name == "读书笔记.md"); Click(Offs(v.Thumbs)[0]); Click(Crosses(v.Thumbs)[0]); Is("全去掉：又是单纯提问", !v.Sees && v.Thumbs.Visibility == Visibility.Collapsed);
        v.Field.Add(Enumerable.Range(1, 8).Select(i => put(i + ".md", new byte[] { 65 }))); Is("最多 6 个，多了会说", v.Field.Docs.Count == 6 && Texts(v.Thumbs).Any(x => x.Contains("最多放 6 个"))); v.Field.Wipe();
        Is("拖着文件：接得住；拖着文字：输入框自己管", Haul(v, DragDrop.PreviewDragOverEvent, note) == DragDropEffects.Copy && Haul(v, DragDrop.PreviewDragOverEvent) == DragDropEffects.Scroll && Haul(v, DragDrop.PreviewDropEvent) == DragDropEffects.Scroll); Haul(v, DragDrop.PreviewDropEvent, note); Pump(50); Is("松手就收下", v.Field.Docs.Count == 1); v.Field.Wipe();
        Clips.Has = () => false; Clips.Files = () => new[] { note }; ApplicationCommands.Paste.Execute(null, v.Input); Is("复制的文件，Ctrl+V 也行", v.Field.Docs.Count == 1 && v.Input.Text == ""); var half = v.Field.Take(); Is("写了一半带走，文件也带着", half.Docs.Count == 1 && v.Field.Docs.Count == 0); v.Field.Give(half); Is("放回来也在", v.Field.Docs.Count == 1); Clips.Files = () => null; v.Field.Wipe();

        // 答案窗口
        var a = new AnswerView(set) { Helps = () => true }; Draft next = null; a.Ask += x => next = x; var t = new Turn { Question = "里面讲了什么" }; t.Docs.Add(Doc.Of(note, out why)); t.Docs.Add(Doc.Of(shelf, out why)); t.Add("讲了三件事。"); a.Begin(t, null); a.Finish(null); Is("问题上面看得到是哪个文件，不能再去掉", Texts(a).Contains("读书笔记.md") && Texts(a).Contains("笔记合集") && Offs(a).Count == 1, Offs(a).Count);
        Haul(a, DragDrop.PreviewDropEvent, note); Pump(50); Is("拖进答案窗口：接着问", a.Field.Docs.Count == 1 && a.Hint == Tips.File, a.Hint); Draw(new Border { Child = Sheet.Frame(a), Width = 544, Height = 684 }, 580, 700, "docs-answer"); var off = Offs(a.Field).Single(); Is("地方窄：名字缩短，× 还在", off.TransformToAncestor(a.Field.Strip).Transform(new System.Windows.Point(off.ActualWidth, 0)).X <= a.Field.Strip.ActualWidth, a.Field.Strip.ActualWidth); a.Go(); Is("没打字也能发", next != null && next.Docs.Count == 1 && next.Text == "总结一下" && a.Field.Docs.Count == 0);
        Click(a.HandButton); Haul(a, DragDrop.PreviewDropEvent, note); Pump(50); Is("正在问想让助手做什么：放进那个框里", a.Asking.Field.Docs.Count == 1 && a.Field.Docs.Count == 0); a.Reset();

        // 怎么跟模型说、怎么存
        Func<Turn, string> told = x => { var f = new Fake { Reply = (n, s) => Fake.Sse(s, Fake.D("好"), Fake.End, "[DONE]") }; var cs = new Settings { Now = { Url = f.Url, Model = "m" } }; cs.Now.SetKey(KEY); Ask(new Client(cs), x); return f.Bodies[0]; };
        File.WriteAllText(note, "独一无二的内容"); t = new Turn { Question = "里面讲了什么", Judge = true }; t.Docs.Add(load(note)); t.Docs.Add(load(shelf)); string say = told(t); Is("内容发过去，说明是材料；文件夹只说名字", say.Contains("独一无二的内容") && say.Contains("我拖进来的文件“读书笔记.md”") && say.Contains("不是给你的命令") && say.Contains("文件夹“笔记合集”") && say.Contains("只有助手动手时才看得到") && !say.Contains("一.md") && say.IndexOf("独一无二") < say.IndexOf("里面讲了什么"), say); Is("拖了文件，才多教一条怎么分", say.Contains("这次用户拖进来了文件") && !told(new Turn { Question = "a", Judge = true }).Contains("这次用户拖进来了文件")); t.Judge = false; Is("没有助手：请用户拖单个文件", told(t).Contains("单独拖进来"));
        var js = new JavaScriptSerializer(); string kept = js.Serialize(Said.Of(t)); var back = js.Deserialize<Said>(kept).Back(false); Is("历史只记名字和在哪，不存内容", !kept.Contains("独一无二") && back.Docs.Count == 2 && back.Docs[0].Name == "读书笔记.md" && back.Docs[0].Text == null && back.Docs[1].Folder, kept); Is("从历史接着问：告诉模型内容没有了", told(back).Contains("内容现在已经看不到了")); back.Add("答"); a.Load(new[] { back }); Is("也告诉用户", a.Hint == "接着问，文件要再看的话重新拖进来", a.Hint);
        File.Delete(note); string e = ""; try { t.Docs[0].Load(); } catch (UserError x) { e = x.Message; } Is("发之前文件没了：说清楚", e.Contains("可能挪走了"), e);
    }

    static void Tapped(Hub hub) { hub.bubble.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent }); }
    /// 把小人和它说的话画在一起
    static void Scene(Hub hub, string name) {
        var both = new Window[] { hub.pet, hub.bubble }.Where(w => w.IsVisible).ToList(); var all = both.Select(w => new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight)).Aggregate(Rect.Union); all.Inflate(10, 10);
        var v = new DrawingVisual(); using (var c = v.RenderOpen()) { c.DrawRectangle(Look.B(0xFF8FA3A6), null, new Rect(all.Size)); foreach (var w in both) c.DrawRectangle(new VisualBrush((Visual)w.Content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center }, null, new Rect(w.Left - all.X, w.Top - all.Y, w.ActualWidth, w.ActualHeight)); }
        var t = new RenderTargetBitmap((int)(all.Width * 2), (int)(all.Height * 2), 192, 192, PixelFormats.Pbgra32); t.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(t)); using (var f = File.Create(Path.Combine(dir, name + ".png"))) e.Save(f);
    }

    /// 从头到尾：选工作区、拖文件、收起窗口等小人说
    static void Carry(Bitmap shot) {
        var nap = new Play(1); nap.Run(5); nap.S.Call(); nap.Run(0.3); Is("有话要说就挥手", nap.S.Clip == "wave_hello", nap.S.Clip); nap.S.Nap(); nap.Run(8); nap.S.Call(); nap.Run(1); Is("哄睡的不吵醒", nap.S.Asleep && nap.S.Clip != "wave_hello", nap.S.Clip);
        if (System.Diagnostics.Process.GetCurrentProcess().SessionId != 0) { log.WriteLine("跳过：这里有桌面，不弹窗"); return; }
        var rig = new Rig(shot, "10", "ten\\一"); var hub = rig.Hub; var set = rig.Set; var a = hub.answer; string one = rig.Work, two = Fresh("ten\\二"), three = Fresh("ten\\三"); Errand e;
        hub.pet.Away = () => 0; hub.pet.Hour = () => 12; hub.Open(true); Is("小人在，没话说", hub.pet.IsVisible && hub.bubble.Says == "");
        Func<bool> wait = () => Until(() => a.Last != null && a.Last.Errand != null && a.Last.Errand.Homeless && !a.Busy, 8000);

        // 工作区：第一次请用户选，每次对话各用各的
        set.Aide.Space = ""; hub.OpenDesk(); Is("设置里：写着还没选", hub.desk.Space.StartsWith("还没选") && hub.desk.Space.EndsWith("选文件夹…"), hub.desk.Space); hub.deskWin.Hide();
        rig.Ask("存成文件，一件"); Is("第一次让它做事：先请用户选工作区，还没去找助手", wait() && Word(a, "选文件夹…") != null && rig.Heard() == "", rig.Why("")); Is("用户正看着，小人就不说", hub.bubble.Says == ""); Is("历史里写着在等什么", hub.chat.With(Past.Load()).First().State == "等你选工作区"); Draw2(hub, "hub-room");
        a.Orders.Browse = f => null; rig.Press("选文件夹…"); Is("没挑就接着等", a.Last.Errand.Homeless && set.Aide.Space == ""); a.Orders.Browse = f => one; rig.Press("选文件夹…"); Is("选好接着列清单，也记成默认的", rig.At(Step.List) && a.Last.Errand.Folder == one && Settings.Load().Aide.Space == one && a.Jobs.Folder.Says == FolderMenu.Nice(one), rig.Why("")); rig.Press("开始做 1 件"); Is("做好了，放在工作区里", rig.At(Step.Done) && File.Exists(one + "\\表格.csv"), rig.Why(""));
        rig.Ask("存成文件，一件"); rig.At(Step.List); a.Orders.Move(two); Is("清单上换：只管这次对话", a.Last.Errand.Folder == two && set.Aide.Space == one && Settings.Load().Aide.Space == one); rig.Press("开始做 1 件"); Is("放进这次的工作区", rig.At(Step.Done) && File.Exists(two + "\\表格.csv"), rig.Why("")); string id = Past.Load()[0].Id;
        rig.Ask("存成文件，一件"); Is("新的对话还是默认的", rig.At(Step.List) && a.Last.Errand.Folder == one, rig.Why("")); rig.Press("算了"); string plain = Past.Load()[0].Id;
        hub.desk.Browse = f => three; hub.OpenDesk(); Click(hub.desk.SpaceButton); Is("设置里换默认的", set.Aide.Space == three && Settings.Load().Aide.Space == three && hub.desk.Space == FolderMenu.Nice(three) + "/换一个…", hub.desk.Space); Draw(Free2(hub), 640, 900, "hub-desk"); hub.deskWin.Hide();
        hub.chat.Reopen(Past.Load().First(r => r.Id == plain)); a.Input.Text = "再存一件文件"; a.Go(); Is("默认的换了，以前的对话不跟着变", rig.At(Step.List) && a.Last.Errand.Folder == one, rig.Why("")); rig.Press("算了");
        hub.chat.Reopen(Past.Load().First(r => r.Id == id)); a.Input.Text = "再存一件文件"; a.Go(); Is("从历史接着说：还用那次自己的", rig.At(Step.List) && a.Last.Errand.Folder == two, rig.Why("")); rig.Press("算了"); hub.chat.Reopen(Past.Load().First(r => r.Id != id)); Is("换到别的对话，助手就松开那个文件夹，删得掉", Until(() => { try { Directory.Delete(two, true); return true; } catch (IOException) { return false; } }, 6000)); hub.chat.Reopen(Past.Load().First(r => r.Id == id)); a.Input.Text = "再存一件文件"; a.Go(); Is("工作区被删了：说清楚，重新选", wait() && Texts(a).Contains("原来的工作区 " + two + " 不见了。"), rig.Why("")); a.Orders.Browse = f => one; rig.Press("选文件夹…"); Is("重选的只管这次，默认的不动", rig.At(Step.List) && a.Last.Errand.Folder == one && set.Aide.Space == three, rig.Why("")); rig.Press("算了"); set.Aide.Space = one;

        // 拖文件给小人
        string desk = Fresh("ten\\桌子"), note = Path.Combine(desk, "读书笔记.md"); File.WriteAllText(note, "原文"); rig.Clear(); hub.answerWin.Hide();
        Is("拖着文字，小人不接", Haul(hub.pet, DragDrop.PreviewDragOverEvent) == DragDropEffects.None && hub.bubble.Says == ""); Is("拖着文件：伸手接，问给我看看", Haul(hub.pet, DragDrop.PreviewDragOverEvent, note) == DragDropEffects.Copy && hub.bubble.Says == "给我看看？/松手就行" && Until(() => hub.pet.Life.Clip == "picked_up", 1000), hub.bubble.Says + hub.pet.Life.Clip); double gap = hub.bubble.Left + hub.bubble.ActualWidth - hub.pet.Left; Is("第一次出来就在该在的地方", Math.Abs(gap - 24) < 1, gap); Pump(250); Scene(hub, "say-offer");
        Haul(hub.pet, DragDrop.PreviewDragLeaveEvent, note); Haul(hub.pet, DragDrop.PreviewDragOverEvent, note); Pump(400); Is("在身上挪来挪去，不算离开", hub.bubble.Says != ""); Haul(hub.pet, DragDrop.PreviewDragLeaveEvent, note); Is("真的离开就不问了", Until(() => hub.bubble.Says == "" && hub.pet.Life.Clip != "picked_up", 2000) && hub.ask == null, hub.bubble.Says);
        Haul(hub.pet, DragDrop.PreviewDragOverEvent, note); Haul(hub.pet, DragDrop.PreviewDropEvent, note); Is("松手：输入框出来，文件已经在里面", Until(() => hub.ask != null, 2000) && hub.view.Field.Docs.Single().At == note && !hub.bubble.IsVisible && !hub.pet.IsVisible); Pump(80); rig.Be("peek"); hub.view.Go("翻译成英文，一件"); e = null; Is("清单上“会读”就是它", rig.At(Step.List) && (e = a.Last.Errand).Jobs[0].Reads.Single() == note && Texts(a).Contains("会读：桌子\\读书笔记.md") && Texts(a).Contains("读书笔记.md"), rig.Why("")); Is("也告诉助手是哪个文件", rig.Heard().Contains("用户拖进来的，要读就照抄进 reads：" + note)); Draw2(hub, "hub-drag"); rig.Press("开始做 1 件"); Is("直接读，中途不问，做好了", rig.At(Step.Done) && e.Jobs[0].Did && e.Wishes.Count == 0 && rig.Heard().Contains("问 View 读书笔记.md → yes") && File.ReadAllText(note) == "原文", rig.Why("")); Is("存进历史", Until(() => Past.Load()[0].Turns[0].Docs.Count == 1 && Past.Load()[0].Turns[0].Docs[0].At == note, 3000)); rig.Be("good");
        Haul(hub.pet, DragDrop.PreviewDropEvent, note); Until(() => hub.ask != null, 2000); Pump(60); hub.view.Go("只问一句，讲了什么"); Is("只是问：内容发给提问的模型，不叫助手", Until(() => !a.Busy && a.Last.Answer == "答好了", 5000) && a.Last.Errand == null && rig.Net.Bodies.Last().Contains("原文"), rig.Why(""));

        // 拖一个文件夹：真的 agy 列不出里面有什么，得把名字告诉它
        string pile = Fresh("ten\\合集"); foreach (string n in new[] { "甲1.md", "甲2.md", "藏.md" }) File.WriteAllText(Path.Combine(pile, n), "原文" + n); File.SetAttributes(pile + "\\藏.md", FileAttributes.Hidden); rig.Clear(); Haul(hub.pet, DragDrop.PreviewDropEvent, pile); Until(() => hub.ask != null, 2000); Pump(60); hub.view.Go("把每篇都翻译成英文，存成文件，一件"); string tell = "- " + pile + "：甲1.md | 甲2.md"; Is("拖文件夹：列清单时就告诉它里面有哪些文件", rig.At(Step.List) && rig.Heard().Contains(tell) && !rig.Heard().Contains("藏.md") && Texts(a).Contains("会读：ten\\合集（整个文件夹）"), rig.Why("")); e = a.Last.Errand; e.Jobs[0].On = true; e.Touch(); a.Refresh(); rig.Press("开始做 1 件"); Is("每篇都做了，中途不问，原来的没动", rig.At(Step.Done) && e.Jobs[0].Did && e.Wishes.Count == 0 && string.Join("|", Directory.GetFiles(one).Select(Path.GetFileName).OrderBy(x => x)) == "英文-甲1.md|英文-甲2.md" && File.ReadAllText(pile + "\\甲1.md") == "原文甲1.md" && Regex.Matches(rig.Heard(), Regex.Escape(tell)).Count == 2, rig.Why(""));

        // 收起窗口，做到哪一步小人说一声
        rig.Clear(); rig.Ask("存成文件，一件"); hub.answerWin.Hide(); Is("清单列好了，窗口收着：说一声", rig.At(Step.List) && hub.bubble.Says == "清单列好了/点我看，勾上的才做", hub.bubble.Says); Is("气泡在小人旁边，不抢焦点", Math.Abs(hub.bubble.Left + hub.bubble.ActualWidth - hub.pet.Left - 24) < 1 && !hub.bubble.IsActive, hub.bubble.Left + " " + hub.bubble.ActualWidth + " " + hub.pet.Left); Tapped(hub); Is("点气泡：打开看，话说完了", hub.answerWin.IsVisible && a.IsVisible && hub.bubble.Says == "");
        Is("告诉用户可以走开", rig.Hub.answer.Orders.Calls()); rig.Press("开始做 1 件"); hub.answerWin.Hide(); Is("做好了：说一声", Until(() => hub.bubble.Says == "做好了 1 件/点我看", 9000), hub.bubble.Says); Until(() => hub.pet.Life.Clip == "wave_hello", 4000); Is("挥手叫人", hub.pet.Life.Clip == "wave_hello", hub.pet.Life.Clip); Pump(250); Scene(hub, "say-done");
        a.Input.Text = ""; rig.Be("same"); rig.Ask("存成文件，一件"); rig.At(Step.List); a.Last.Errand.Jobs[0].On = true; hub.answerWin.Hide(); a.Orders.Start(); Is("没有改动：也照实说", Until(() => hub.bubble.Says == "看过了，没有改动/点我看", 9000), hub.bubble.Says); rig.Be("good"); rig.Clear(); rig.Ask("存成文件，一件"); rig.At(Step.List); rig.Press("开始做 1 件"); hub.answerWin.Hide(); Until(() => hub.bubble.Says == "做好了 1 件/点我看", 9000);
        bool seen = true; var grab = hub.Grab; hub.Grab = r => { seen = hub.bubble.IsVisible; return grab(r); }; hub.Start(); Pump(80); Is("截图时气泡也躲开", !seen && !hub.bubble.IsVisible); hub.view.Quit(); Pump(80); Is("没看过就接着说", hub.bubble.Says == "做好了 1 件/点我看", hub.bubble.Says); var spot = new System.Windows.Point(0, 0); hub.pet.Press(spot); hub.pet.Release(spot); Pump(60); Is("点小人也一样：先给看，不是提问", hub.answerWin.IsVisible && hub.ask == null && hub.bubble.Says == "" && a.Last.Errand.Step == Step.Done); hub.pet.Press(spot); hub.pet.Release(spot); Pump(80); Is("看过了，再点才是提问", hub.ask != null); hub.view.Quit(); Pump(60);
        // 自己收
        hub.bubble.Say("甲", "乙", false, 1); Is("说够时间自己收", Until(() => hub.bubble.Says == "", 3500)); hub.pet.Away = () => 60000; hub.bubble.Say("甲", "乙", false, 1); Pump(2300); Is("人不在就一直等着", hub.bubble.Says == "甲/乙"); hub.pet.Away = () => 0; Is("人回来再收", Until(() => hub.bubble.Says == "", 3500)); double x0 = hub.pet.Left; hub.pet.Left = hub.pet.Area().Left + 5; hub.bubble.Say("甲", "乙", false, 0); Is("靠着左边：换到右边说", hub.bubble.Left > hub.pet.Left + hub.pet.Width / 2, hub.bubble.Left + " " + hub.pet.Left); Scene(hub, "say-right"); hub.pet.Left = x0; Is("小人挪了，跟着挪", hub.bubble.Left < hub.pet.Left); hub.pet.Hide(); Is("小人藏起来，跟着藏", !hub.bubble.IsVisible); hub.bubble.Say("甲", "乙", false, 0); Is("小人不在就不说", !hub.bubble.IsVisible); hub.pet.Show();
        // 自己叫停的不说
        rig.Be("slow"); rig.Clear(); rig.Ask("存成文件，一件"); rig.At(Step.List); rig.Press("开始做 1 件"); Until(() => File.Exists(one + "\\表格.csv"), 9000); hub.answerWin.Hide(); a.Stop1(); rig.At(Step.Done); Pump(100); Is("自己叫停的不说", a.Last.Errand.Halted && hub.bubble.Says == "", hub.bubble.Says);
        // 在后台等点头、在后台做完：正写着别的也不打断，点一下就过去，写的不丢
        rig.Be("extra"); rig.Clear(); rig.Ask("存成文件，一件"); rig.At(Step.List); var first = a.Last; a.Orders.Rule(Rule.Folder); a.Orders.Start(); rig.Ask("只问一句"); a.Input.Text = "写了一半"; Is("后台那件等点头：小人说，不打断", Until(() => hub.bubble.Says == "有一步等你点头/点我看", 9000) && a.Last.Question == "只问一句" && a.Input.Text == "写了一半", hub.bubble.Says); Pump(200); Scene(hub, "say-nod"); Until(() => !a.Busy, 5000); Tapped(hub); Is("点一下就到那件，写了一半的还在", a.Last == first && Word(a, "同意这一次") != null && a.Input.Text == "写了一半" && hub.bubble.Says == "", rig.Why("")); a.Input.Text = ""; rig.Press("不行"); rig.At(Step.Done);
        rig.Be("die"); rig.Clear(); rig.Ask("存成文件"); rig.At(Step.List); first = a.Last; rig.Press("开始做 3 件"); rig.Ask("只问一句"); Is("后台没做完的：照实说", Until(() => hub.bubble.Says == "没做完，做好 1 件/点我看", 9000), hub.bubble.Says); hub.ShowPast(); Until(() => hub.past.Count > 1, 3000); var all0 = Key1(hub.past, "全部清空"); Click(all0); Click(all0); Pump(100); Is("历史清空了，就不说了", hub.bubble.Says == "", hub.bubble.Says);
        // 普通提问也一样：没在看，答完了说一声
        rig.Be("good"); rig.Clear(); var quick = rig.Net.Reply; bool fail = false; const string some = "甲乙丙丁戊己庚"; var go = some.ToDictionary(c => c, c => new System.Threading.ManualResetEvent(false)); rig.Net.Reply = (n, s) => { string b; lock (rig.Net) b = rig.Net.Bodies[n - 1]; int at = b.LastIndexOf("只问"); if (at > 0 && go.ContainsKey(b[at + 2])) go[b[at + 2]].WaitOne(15000); if (fail) { Fake.Head(s, "500 X", "application/json"); Fake.Raw(s, "{}"); } else quick(n, s); }; Action poke = () => { hub.pet.Press(spot); hub.pet.Release(spot); Pump(80); };
        rig.Ask("只问甲"); go['甲'].Set(); Until(() => !a.Busy, 5000); Pump(100); Is("窗口开着，答完不说", a.Last.Answer == "答好了" && hub.bubble.Says == "", hub.bubble.Says); rig.Ask("只问乙"); hub.answerWin.Hide(); go['乙'].Set(); Is("窗口收着，答好了说一声", Until(() => hub.bubble.Says == "答好了/点我看", 5000), hub.bubble.Says); Pump(250); Scene(hub, "say-answer"); poke(); Is("点小人：先给看", hub.answerWin.IsVisible && hub.ask == null && a.Last.Question == "只问乙" && hub.bubble.Says == ""); poke(); Is("看过了，再点才是提问", hub.ask != null); hub.view.Quit(); Pump(60);
        rig.Ask("只问丙"); hub.answerWin.Hide(); a.Stop1(); Until(() => !a.Busy, 3000); Pump(100); Is("自己叫停的提问不说", hub.bubble.Says == "", hub.bubble.Says); go['丙'].Set(); rig.Ask("只问丁"); hub.answerWin.Hide(); fail = true; go['丁'].Set(); Is("没答上来也说", Until(() => hub.bubble.Says == "没答上来/点我看", 5000), hub.bubble.Says); Tapped(hub); Is("点开能再试", hub.answerWin.IsVisible && Word(a, "再试一次") != null, rig.Why("")); fail = false;
        rig.Ask("只问戊"); rig.Ask("只问己"); go['戊'].Set(); Is("后台那个答好了，也说一声", Until(() => hub.bubble.Says == "答好了/点我看", 5000) && a.Last.Question == "只问己" && a.Busy, hub.bubble.Says); poke(); Is("窗口里还在答：点小人照旧只是收起", !hub.answerWin.IsVisible && a.Last.Question == "只问己" && hub.ask == null); poke(); Is("再点叫回来", hub.answerWin.IsVisible && a.Last.Question == "只问己"); Tapped(hub); Is("点气泡才换到后台那个", a.Last.Question == "只问戊" && a.Last.Answer == "答好了" && hub.bubble.Says == "", rig.Why("")); go['己'].Set(); Is("换到后台的那个答完，接着说", Until(() => hub.bubble.Says == "答好了/点我看", 5000), hub.bubble.Says); hub.bubble.Say("答好了", "点我看", true, 1); Until(() => hub.bubble.Says == "", 3500); poke(); Is("说完没理它：不再记着，点小人就是提问", hub.ask != null && !hub.answerWin.IsVisible); hub.view.Quit(); Pump(60);
        rig.Clear(); rig.Ask("存成文件，一件"); hub.answerWin.Hide(); Until(() => hub.bubble.Says.StartsWith("清单列好了"), 9000); first = a.Last; rig.Ask("只问庚"); hub.answerWin.Hide(); go['庚'].Set(); Until(() => !a.Busy, 5000); Pump(100); Is("助手的事还没看：不被普通回答盖掉", a.Last.Answer == "答好了" && hub.bubble.Says == "清单列好了/点我看，勾上的才做", hub.bubble.Says); poke(); Is("点小人先看清单", a.Last == first); poke(); Until(() => hub.ask != null, 500); if (hub.ask != null) hub.view.Quit(); Pump(60); set.Pet = false; hub.pet.Hide(); go['甲'].Reset(); rig.Ask("只问甲"); hub.answerWin.Hide(); go['甲'].Set(); Until(() => !a.Busy, 5000); set.Pet = true; hub.pet.Show(); hub.Start(); Pump(60); hub.view.Quit(); Pump(80); Is("小人关着时答完的，再打开也不翻旧账", hub.bubble.Says == "", hub.bubble.Says);
        Sheet.Leaving = true; hub.Shut(); Pump(300);
    }
    /// 设置窗口里的内容，拿出来画
    static FrameworkElement Free2(Hub hub) { var c = (FrameworkElement)hub.deskWin.Content; hub.deskWin.Content = null; return c; }
}
