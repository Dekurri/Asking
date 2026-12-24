// 和助手程序说话：一行一个 JSON，走它的标准输入输出。用的是通用的 ACP（Agent Client Protocol），换个助手也是这一套。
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

class Acp : Json {
    readonly Process p;
    readonly Stream to;
    readonly string who;
    readonly object door = new object();
    readonly Dictionary<long, TaskCompletionSource<object>> waiting = new Dictionary<long, TaskCompletionSource<object>>();
    long last;
    int heard, asking; // heard：上次听到动静是什么时候；asking：有几件事正等着用户点头
    bool dead;
    public Action<object> Update = u => { };                                          // 它在做什么。在后台线程里调用
    public Func<object, Task<string>> Permit = a => Task.FromResult<string>(null);    // 它要动手，先来问。返回选哪一项，null 就是不做了

    public Acp(string exe, string args, string folder, string who) {
        this.who = who;
        // 系统编码是 UTF-8 时，Windows 自带的写法会在最前面多写三个字节，助手就看不懂第一句
        var f = typeof(Console).GetField("_inputEncoding", BindingFlags.NonPublic | BindingFlags.Static);
        if (f != null) f.SetValue(null, new UTF8Encoding(false));
        try {
            p = Process.Start(new ProcessStartInfo(exe, args) {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
            });
        }
        catch (System.ComponentModel.Win32Exception) { throw new UserError("打不开 " + who + "，看看它还在不在、能不能自己打开。"); }
        to = p.StandardInput.BaseStream;
        p.ErrorDataReceived += delegate { }; // 不看，但要收走，不然它会堵住
        p.BeginErrorReadLine();
        new Thread(Listen) { IsBackground = true, Name = who }.Start();
    }
    public bool Alive { get { lock (door) return !dead; } }
    UserError Gone() { return new UserError(who + " 自己退出了，再试一次。"); }

    /// 说一句，等它回答。quiet：这么久（毫秒）一点动静都没有，就算断了；等用户点头的时间不算
    public async Task<object> Ask(string method, object with, int quiet, CancellationToken stop) {
        var done = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        long id;
        lock (door) {
            if (dead) throw Gone();
            id = ++last;
            waiting[id] = done;
        }
        heard = Environment.TickCount;
        try {
            Send(Map("jsonrpc", "2.0", "id", id, "method", method, "params", with));
            while (true) {
                await Task.WhenAny(done.Task, Task.Delay(500, stop)).ConfigureAwait(false);
                if (done.Task.IsCompleted) return await done.Task.ConfigureAwait(false);
                stop.ThrowIfCancellationRequested();
                if (Volatile.Read(ref asking) > 0) heard = Environment.TickCount;
                else if (unchecked(Environment.TickCount - Volatile.Read(ref heard)) > quiet) throw new UserError(who + " 太久没有动静，不等了。再试一次。");
            }
        }
        finally { lock (door) waiting.Remove(id); }
    }
    /// 说一句，不用它回答
    public void Tell(string method, object with) {
        try { Send(Map("jsonrpc", "2.0", "method", method, "params", with)); } catch (UserError) { }
    }
    void Send(object o) {
        var line = Encoding.UTF8.GetBytes(new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(o) + "\n");
        try { lock (to) { to.Write(line, 0, line.Length); to.Flush(); } }
        catch (IOException) { throw Gone(); } catch (ObjectDisposedException) { throw Gone(); }
    }
    void Listen() {
        try {
            var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            using (var r = new StreamReader(p.StandardOutput.BaseStream, new UTF8Encoding(false)))
                for (string line; (line = r.ReadLine()) != null;) {
                    Volatile.Write(ref heard, Environment.TickCount);
                    var m = Parse(js, line);
                    if (m != null) Take(m); // 看不懂的行跳过
                }
        }
        catch (IOException) { } catch (ObjectDisposedException) { }
        List<TaskCompletionSource<object>> left;
        lock (door) { dead = true; left = waiting.Values.ToList(); }
        foreach (var t in left) t.TrySetException(Gone());
    }
    void Take(Dictionary<string, object> m) {
        string method = Str(m, "method");
        object id = Get(m, "id"), with = Get(m, "params");
        if (method == "session/update") { Update(Get(with, "update")); return; }
        if (method == "session/request_permission") { Answer(id, with); return; }
        if (method.Length > 0) { // 别的都没答应过能做
            if (id != null) Reply(id, "error", Map("code", -32601, "message", "Not supported"));
            return;
        }
        TaskCompletionSource<object> t;
        lock (door) if (!waiting.TryGetValue(Num(m, "id"), out t)) return;
        object bad = Get(m, "error");
        if (bad != null) t.TrySetException(new Refused(Num(bad, "code"), Str(bad, "message")));
        else t.TrySetResult(Get(m, "result"));
    }
    async void Answer(object id, object with) {
        Interlocked.Increment(ref asking);
        string pick = null;
        try { pick = await Permit(with).ConfigureAwait(false); }
        catch (Exception) { } // 拿不准就是不行
        finally { Interlocked.Decrement(ref asking); Volatile.Write(ref heard, Environment.TickCount); }
        Reply(id, "result", Map("outcome", pick == null ? Map("outcome", "cancelled") : Map("outcome", "selected", "optionId", pick)));
    }
    void Reply(object id, string kind, object what) {
        try { Send(Map("jsonrpc", "2.0", "id", id, kind, what)); } catch (UserError) { }
    }
    /// 让它走。关上输入它自己会退，不退就结束掉。wait：等它走了再回来
    public void Close(bool wait) {
        try { to.Close(); } catch (IOException) { }
        Action end = () => {
            try { if (!p.WaitForExit(wait ? 800 : 4000)) { p.Kill(); p.WaitForExit(2000); } }
            catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
        };
        if (wait) end(); else Task.Run(end);
    }
}
