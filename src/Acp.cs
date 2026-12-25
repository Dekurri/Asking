// 和助手程序说话：一行一个 JSON，走它的标准输入输出。用的是通用的 ACP（Agent Client Protocol）；不会说这个的，翻译成这个，后面都一样。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

/// 助手说这件事不行
class Refused : Exception {
    public readonly long Code;
    public Refused(long code, string say) : base(say) { Code = code; }
}

/// 开着的一个助手程序。对外都是 ACP 的说法
abstract class Line : Json {
    protected readonly Agent who;
    readonly ManualResetEvent rang = new ManualResetEvent(false);
    readonly object door = new object();
    readonly Dictionary<string, TaskCompletionSource<object>> waiting = new Dictionary<string, TaskCompletionSource<object>>();
    Process p;
    Stream to;
    int heard, asking; // heard：上次听到动静是什么时候；asking：有几件事正等着用户点头
    bool dead;
    public Action<object> Update = u => { };                                          // 它在做什么。在后台线程里调用
    public Func<object, Task<string>> Permit = a => Task.FromResult<string>(null);    // 它要动手，先来问。返回选哪一项，null 就是不做了

    protected Line(Agent a) { who = a; }
    /// 说一句，等它回答。quiet：这么久（毫秒）一点动静都没有，就算断了；等用户点头的时间不算
    public abstract Task<object> Ask(string method, object with, int quiet, CancellationToken stop);
    /// 说一句，不用它回答
    public abstract void Tell(string method, object with);
    /// 它说了一句
    protected abstract void Take(Dictionary<string, object> m);
    /// 现在用的模型看不看得了图
    public virtual bool Eyes { get { return true; } }

    protected void Run(ProcessStartInfo how) {
        // 系统编码是 UTF-8 时，Windows 自带的写法会在最前面多写三个字节，助手就看不懂第一句
        var f = typeof(Console).GetField("_inputEncoding", BindingFlags.NonPublic | BindingFlags.Static);
        if (f != null) f.SetValue(null, new UTF8Encoding(false));
        Process now;
        try { now = Process.Start(how); }
        catch (System.ComponentModel.Win32Exception) { throw new UserError("打不开 " + who.Name + "，看看它还在不在、能不能自己打开。"); }
        lock (door) { p = now; to = now.StandardInput.BaseStream; dead = false; }
        now.ErrorDataReceived += (o, e) => { if (who.Bell.Length > 0 && e.Data != null && e.Data.Contains(who.Bell)) rang.Set(); }; // 别的不看，但要收走，不然它会堵住
        now.BeginErrorReadLine();
        new Thread(() => Listen(now)) { IsBackground = true, Name = who.Name }.Start();
    }
    /// 门铃装好了没有。它在另一条线上说，可能晚一点到
    public bool Rang { get { return rang.WaitOne(5000); } }
    public bool Alive { get { lock (door) return !dead; } }
    UserError Gone() { return new UserError(who.Name + " 自己退出了，再试一次。"); }

    /// 记下在等哪一句的回答，说出去，等着
    protected async Task<object> Wait(string id, object say, int quiet, CancellationToken stop) {
        var done = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (door) {
            if (dead) throw Gone();
            waiting[id] = done;
        }
        heard = Environment.TickCount;
        try {
            Send(say);
            while (true) {
                await Task.WhenAny(done.Task, Task.Delay(500, stop)).ConfigureAwait(false);
                if (done.Task.IsCompleted) return await done.Task.ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                if (Volatile.Read(ref asking) > 0) heard = Environment.TickCount;
                else if (unchecked(Environment.TickCount - Volatile.Read(ref heard)) > quiet) throw new UserError(who.Name + " 太久没有动静，不等了。再试一次。");
            }
        }
        finally { lock (door) waiting.Remove(id); }
    }
    /// 等的那一句有回答了。bad：不行，为什么
    protected void Got(string id, object what, Exception bad = null) {
        TaskCompletionSource<object> t;
        lock (door) if (!waiting.TryGetValue(id, out t)) return;
        if (bad != null) t.TrySetException(bad); else t.TrySetResult(what);
    }
    /// 说出去就行，不管它收没收到
    protected void Drop(object o) { try { Send(o); } catch (UserError) { } }
    protected void Send(object o) {
        var line = Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o) + "\n");
        try { lock (to) { to.Write(line, 0, line.Length); to.Flush(); } }
        catch (IOException) { throw Gone(); } catch (ObjectDisposedException) { throw Gone(); }
    }
    void Listen(Process mine) {
        try {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            using (var r = new StreamReader(mine.StandardOutput.BaseStream, new UTF8Encoding(false)))
                for (string line; (line = r.ReadLine()) != null;) {
                    Volatile.Write(ref heard, Environment.TickCount);
                    var m = Parse(js, line);
                    if (m != null) Take(m); // 看不懂的行跳过
                }
        }
        catch (IOException) { } catch (ObjectDisposedException) { }
        List<TaskCompletionSource<object>> left;
        lock (door) {
            if (p != mine) return; // 已经换了一个开着
            dead = true;
            left = waiting.Values.ToList();
        }
        foreach (var t in left) t.TrySetException(Gone());
    }
    /// 去问行不行。等的时候不算它没动静
    protected async Task<string> Nod(object with) {
        Interlocked.Increment(ref asking);
        try { return await Permit(with).ConfigureAwait(false); }
        catch (Exception) { return null; } // 拿不准就是不行
        finally { Interlocked.Decrement(ref asking); Volatile.Write(ref heard, Environment.TickCount); }
    }
    /// 让它走。关上输入它自己会退，不退就结束掉。wait：等它走了再回来
    public virtual void Close(bool wait) {
        var mine = p;
        if (mine == null) return;
        try { to.Close(); } catch (IOException) { }
        Action end = () => {
            try { if (!mine.WaitForExit(wait ? 800 : 4000)) { Fell(mine); if (!mine.WaitForExit(2000)) mine.Kill(); } }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        };
        if (wait) end(); else Task.Run(end);
    }
    /// 马上结束，一步都不让它再做
    protected void Halt() {
        var mine = p;
        lock (door) dead = true;
        try { Fell(mine); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
    }
    /// 连它自己打开的那几个一起结束：靠 .cmd 打开的，外面还套着一层
    static void Fell(Process p) {
        using (var t = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/PID " + p.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true })) t.WaitForExit(3000);
    }
}

/// 本来就说 ACP 的
class Acp : Line {
    long last;
    public Acp(Agent a, string folder) : base(a) { Run(a.Start(folder)); }
    public override Task<object> Ask(string method, object with, int quiet, CancellationToken stop) {
        long id = Interlocked.Increment(ref last);
        return Wait(id.ToString(), Map("jsonrpc", "2.0", "id", id, "method", method, "params", with), quiet, stop);
    }
    public override void Tell(string method, object with) { Drop(Map("jsonrpc", "2.0", "method", method, "params", with)); }
    protected override void Take(Dictionary<string, object> m) {
        string method = Str(m, "method");
        object id = Get(m, "id"), with = Get(m, "params"), bad = Get(m, "error");
        if (method == "session/update") Update(Get(with, "update"));
        else if (method == "session/request_permission") Answer(id, with);
        else if (method.Length > 0) { if (id != null) Drop(Map("jsonrpc", "2.0", "id", id, "error", Map("code", -32601, "message", "Not supported"))); } // 别的都没答应过能做
        else Got(Num(m, "id").ToString(), Get(m, "result"), bad == null ? null : new Refused(Num(bad, "code"), Str(bad, "message")));
    }
    async void Answer(object id, object with) {
        string pick = await Nod(with).ConfigureAwait(false);
        Drop(Map("jsonrpc", "2.0", "id", id, "result", Map("outcome", pick == null ? Map("outcome", "cancelled") : Map("outcome", "selected", "optionId", pick))));
    }
}
