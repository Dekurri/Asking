// 用真的模型试：分不分得清“想问”和“想做”。要花一点钱，平时不跑。用法：test.exe judge 设置文件的副本
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

static class Judge {
    // 前面的字：做、问、可（两种都说得通，应当先回答）。+图：附上一张小表格；+答：前面已经聊过一句
    static readonly string[] says = {
        "做+图|把这张表做成表格文件", "做+图|把这张表存成 csv", "做+图|帮我把这个表格导出来，放到桌面", "做+答|存成笔记", "做+答|把刚才的回答保存下来", "做+图|写一段中文小结，存到文档里",
        "做+图|新建一个 txt，把这几行数字抄进去", "做+答|翻译成英文，写进我的 论文笔记.md", "做+图|做个 Excel", "做+图|弄成一个文件给我", "做+答|加到我的笔记里", "做+图|save this table as a csv file",
        "做+答|把要点整理好，存到 D:\\论文笔记", "做+图|帮我把这个改成 markdown 文档保存", "做+答|存一下", "做+答|把上面的内容生成一个文件，名字叫会议纪要",
        "做|在桌面建一个待办清单文件，写上三件事：买菜、交电费、回邮件", "做|把我那个 笔记.md 里的错别字改掉",
        "问+图|这张表里哪个部件最重要？", "问+图|解释一下", "问+图|翻译成中文", "问+图|总结一下", "问|怎么把表格存成 csv？", "问|Excel 里怎么冻结第一行？", "问|什么是 markdown 文件",
        "问|帮我写一段朋友圈文案，说今天下雪了", "问+图|列出来给我看看它们差多少", "问|desktop.ini 这个文件是干什么用的", "问|csv 和 xlsx 有什么不同", "问|为什么保存文件的时候会提示没有权限",
        "问+图|Latency 最低的是哪一行", "问+图|帮我算一下平均准确率", "问|把这句话润色一下：我们提出了一种新的方法", "问+图|what does w/o gating mean?", "问|C 盘里的 Temp 文件夹能删吗", "问|你能帮我改文件吗？",
        "可+图|整理一下这张表", "可|帮我做个三天的复习计划", "可+图|把里面的文字提取出来", "可+图|写个小结",
    };
    static string Table() {
        using (var b = new Bitmap(560, 190)) using (var g = Graphics.FromImage(b)) using (var f = new Font("Arial", 13)) using (var m = new MemoryStream()) {
            g.Clear(Color.White);
            string[] rows = { "Setting|Params|Accuracy|Latency", "Full model|27.4|83.6|41", "w/o gating|26.9|79.2|39", "w/o residual|27.4|71.8|40", "w/o positional bias|27.1|82.9|38" };
            for (int y = 0; y < rows.Length; y++) { var c = rows[y].Split('|'); for (int x = 0; x < 4; x++) g.DrawString(c[x], f, Brushes.Black, x == 0 ? 10 : 130 + x * 105, 8 + y * 35); g.DrawLine(Pens.Gray, 5, 38 + y * 35, 550, 38 + y * 35); }
            b.Save(m, System.Drawing.Imaging.ImageFormat.Png);
            return "data:image/png;base64," + Convert.ToBase64String(m.ToArray());
        }
    }
    public static int Run(string file, string to, int most) {
        System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072;
        System.Net.ServicePointManager.DefaultConnectionLimit = 20;
        Settings.Where = file;
        var set = Settings.Load();
        var log = new StringBuilder();
        if (!set.Now.Ready) { File.WriteAllText(to, "没读到能用的 Key"); return 1; }
        log.AppendLine("模型 " + set.Now.Model + "，思考 " + set.Now.Level(set.Now.Model) + "，联网 " + set.Search);
        var client = new Client(set) { Patience = 25000 };
        Action<string> note = s => { lock (log) File.AppendAllText(to, s + "\r\n"); };
        File.WriteAllText(to, log.ToString(), new UTF8Encoding(false));
        // 先看连不连得上：要一份模型列表（不花钱），再用不分问和做的老问法问一句
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var list = Task.Run(() => client.List(set.Now)).Result;
        note("模型列表：" + (list.All.Count > 0 ? list.All.Count + " 个" : "没要到 " + list.Error) + "，" + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0") + " 秒");
        if (list.All.Count == 0) { note("连不上，只试这一次，不往下试了 token"); return 1; }
        clock.Restart();
        var plain = new Turn { Question = "一加一等于几？只回答数字。" };
        try { Task.Run(() => client.Ask(new[] { plain }, false, x => { }, CancellationToken.None)).Wait(); note("老问法：" + plain.Answer.Trim() + "，" + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0") + " 秒"); }
        catch (AggregateException e) { note("老问法：" + e.InnerException.Message + "，" + (clock.ElapsedMilliseconds / 1000.0).ToString("0.0") + " 秒；连不上就不往下试了 token"); return 1; }
        var picked = says.Take(most).ToArray();
        string table = Table();
        var rows = new string[says.Length];
        int right = 0, wrong = 0, lost = 0; long used = 0;
        using (var few = new SemaphoreSlim(8))
            Task.WaitAll(picked.Select((x, i) => Task.Run(async () => {
                string kind = x.Split('|')[0], got, more = "";
                await few.WaitAsync();
                var w = System.Diagnostics.Stopwatch.StartNew();
                try {
                    var talk = new List<Turn>();
                    if (kind.Contains("答")) { var before = new Turn { Question = "这段会议录音讲了什么？" }; before.Add("讲了三件事：一，论文下周三前交初稿；二，消融实验补一组去掉门控的；三，周五下午再碰一次。"); talk.Add(before); }
                    var t = new Turn { Question = x.Split('|')[1], Judge = true };
                    if (kind.Contains("图")) t.Pictures.Add(table);
                    talk.Add(t);
                    var stop = new CancellationTokenSource(60000); // 一句最多一分钟
                    try { // 看出是在回答就停，省点钱
                        var ask = client.Ask(talk, set.Search, s => { }, stop.Token);
                        while (!ask.IsCompleted) { await Task.WhenAny(ask, Task.Delay(100)); if (t.Answer.Trim().Length > 12) stop.Cancel(); }
                        await ask;
                    } catch (OperationCanceledException) { if (t.Answer.Trim().Length <= 12 && !t.Wants) throw new UserError("一分钟没答出来"); }
                    Interlocked.Add(ref used, t.In + t.Out);
                    got = t.Wants ? "做" : "问";
                    more = t.Wants ? "" : t.Answer.Replace("\n", " ");
                    if (more.Length > 30) more = more.Substring(0, 30);
                } catch (UserError e) { got = "没答"; more = e.Message; } catch (Exception e) { got = "没答"; more = e.GetType().Name; }
                finally { few.Release(); }
                bool ok = got == (kind[0] == '做' ? "做" : "问");
                if (got == "没答") Interlocked.Increment(ref lost); else if (ok) Interlocked.Increment(ref right); else Interlocked.Increment(ref wrong);
                rows[i] = (got == "没答" ? "？" : ok ? "对" : "错") + " 应" + kind + " 得" + got + " " + (w.ElapsedMilliseconds / 1000.0).ToString("0.0") + "秒 " + x.Split('|')[1] + (more.Length > 0 ? "  → " + more : "");
                note(rows[i]);
            })).ToArray());
        note("对 " + right + "，错 " + wrong + "，没答 " + lost + "，共 " + picked.Length + "；记到的 token " + used);
        return 0;
    }
}
