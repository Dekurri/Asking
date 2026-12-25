// Asking 自己动手的几样：挪文件、删进回收站、下载，还有撤回。不经过助手，也不运行命令。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

/// 做过的一步，好退回去。Kind：new 新建了 At；change 改了 At，原来的在 Was；move 从 Was 挪到了 At；drop 删了 At，它在回收站里是 Was；folder 建了文件夹 At；gone 助手删了 At，备份在 Was；room 助手删了文件夹 At
class Trace {
    public string Kind = "", At = "", Was = "", Mark = ""; // Mark：做完时的样子。后来变了，就是用户又动过
    public Trace() { }
    public Trace(string kind, string at, string was = "") { Kind = kind; At = at; Was = was; Mark = kind == "new" || kind == "change" ? Stamp(at) : ""; }
    /// 大小和改动时间
    public static string Stamp(string path) {
        try { var f = new FileInfo(path); return f.Exists ? f.Length + ":" + f.LastWriteTimeUtc.Ticks : ""; }
        catch (IOException) { return "?"; } catch (UnauthorizedAccessException) { return "?"; }
    }
}

/// 挪和删
static class Shift {
    /// 建文件夹，记下新建了哪几层
    public static void Room(string folder, List<Trace> trail) {
        var made = new List<string>();
        for (string d = folder; d != null && !Directory.Exists(d); d = Path.GetDirectoryName(d)) made.Insert(0, d);
        try { Directory.CreateDirectory(folder); }
        catch (IOException) { throw new UserError("建不了文件夹：" + folder); }
        catch (UnauthorizedAccessException) { throw new UserError("这个文件夹不让写：" + folder); }
        trail.AddRange(made.Select(d => new Trace("folder", d)));
    }
    /// 改名、移动。已经有同名的就不动，绝不盖掉。返回要跟用户说的一句，没有就是空的
    public static string Go(string from, string to, Action<string> at = null, CancellationToken stop = default(CancellationToken)) {
        string name = "“" + Path.GetFileName(from) + "”";
        if (!Gate.There(from)) throw new UserError(name + "不见了");
        if (Gate.There(to) && !Gate.Same(from, to)) throw new UserError("“" + Path.GetFileName(to) + "”已经有了，没有盖掉它");
        if (Gate.Across(from, to)) return Haul.Go(from, to, at ?? (s => { }), stop);
        try {
            if (!Directory.Exists(from)) File.Move(from, to);
            else if (!Gate.Same(from, to)) Directory.Move(from, to);
            else { string half = to + "~"; Directory.Move(from, half); Directory.Move(half, to); } // 文件夹只改大小写，要绕一下
        }
        catch (IOException) { throw new UserError(name + "动不了，可能正被别的软件打开着"); }
        catch (UnauthorizedAccessException) { throw new UserError(name + "没有权限动"); }
        return "";
    }
    /// 按清单一个个来。做成一个记一个，中途停了也知道到哪了
    public static void Do(Job j, string folder, List<Trace> trail, Action<string> at, CancellationToken stop) {
        foreach (var h in j.Hops.Where(h => !h.Did)) {
            stop.ThrowIfCancellationRequested();
            string why = Gate.Pinned(h.From, folder), name = "“" + Path.GetFileName(h.From) + "”"; // 列清单以后可能变了，再看一眼
            if (why.Length == 0 && j.Act == Act.Move) why = Gate.Lands(h.From, h.To, folder);
            if (why.Length > 0) throw new UserError(name + why);
            at(Path.GetFileName(h.From));
            if (j.Act == Act.Drop) trail.Add(new Trace("drop", h.From, Bin.Drop(h.From)));
            else {
                Room(Path.GetDirectoryName(h.To), trail);
                string say = Go(h.From, h.To, at, stop);
                if (say.Length > 0) j.Result += (j.Result.Length > 0 ? "；" : "") + say;
                trail.Add(new Trace("move", h.To, h.From));
            }
            h.Did = true;
        }
    }
}

/// 把文件夹搬到另一个盘。先整个复制过去，对过数目和大小，再删原来的。在那之前出了错、叫停了，原来的一点没动
static class Haul {
    delegate uint Tick(long all, long done, long part, long sent, uint stream, uint why, IntPtr from, IntPtr to, IntPtr data);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CopyFileEx(string from, string to, Tick tick, IntPtr data, IntPtr halt, uint how);

    /// 里面有什么。文件记着大小和改动时间，都是相对的路径
    class Load { public List<string> Folders = new List<string>(); public Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); public long Size; }
    static Load Look(string top, bool times) {
        var all = new Load();
        var left = new Stack<string>(new[] { "" });
        while (left.Count > 0) {
            string at = left.Pop();
            foreach (var x in new DirectoryInfo(Path.Combine(top, at)).EnumerateFileSystemInfos()) {
                string name = Path.Combine(at, x.Name);
                if ((x.Attributes & FileAttributes.ReparsePoint) != 0) throw new UserError("里面的“" + name + "”是指向别处的链接，或者只在网盘上，搬不了");
                var f = x as FileInfo;
                if (f == null) { all.Folders.Add(name); left.Push(name); continue; }
                all.Files[name] = f.Length + (times ? ":" + f.LastWriteTimeUtc.Ticks : "");
                all.Size += f.Length;
            }
        }
        return all;
    }
    static bool Same(Load a, Load b) { string s; return a.Files.Count == b.Files.Count && a.Folders.Count == b.Folders.Count && a.Files.All(x => b.Files.TryGetValue(x.Key, out s) && s == x.Value); }

    /// 返回要跟用户说的一句，没有就是空的
    public static string Go(string from, string to, Action<string> at, CancellationToken stop) {
        string name = "“" + Path.GetFileName(from) + "”", half = Gate.Free(to + ".没搬完\\", new string[0]), old = Gate.Free(from + ".搬走了\\", new string[0]);
        bool safe = false; // 复制好的那份对过了，原来的也让开了
        try {
            var was = Look(from, true);
            Space(to, was.Size);
            Copy(from, half, was, Path.GetFileName(from), at, stop);
            stop.ThrowIfCancellationRequested();
            if (!Same(was, Look(from, true))) throw new UserError(name + "搬的时候里面又变了，没有搬");
            if (!Same(Look(from, false), Look(half, false))) throw new UserError(name + "复制过去的对不上，没有搬");
            try { Directory.Move(from, old); }
            catch (IOException) { throw new UserError(name + "里面有东西正被别的软件打开着，没有搬"); }
            catch (UnauthorizedAccessException) { throw new UserError(name + "里面有东西正被别的软件打开着，没有搬"); }
            try { Directory.Move(half, to); } catch (Exception) { Directory.Move(old, from); throw; }
            safe = true;
        }
        catch (PathTooLongException) { throw new UserError(name + "里面有的名字太长，搬不过去"); }
        catch (IOException) { throw new UserError(name + "搬不过去，可能盘拔掉了，或者里面有东西正被别的软件打开着"); }
        catch (UnauthorizedAccessException) { throw new UserError(name + "里面有没权限动的，没有搬"); }
        finally { if (!safe) Sweep(half); }
        return Sweep(old) ? "" : name + "搬过去了，原来的没删干净，剩在 " + old;
    }
    static void Space(string to, long size) {
        try { if (size > new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace) throw new UserError("要搬去的盘空间不够，要 " + Fetch.Size(size)); }
        catch (ArgumentException) { } // 网络上的文件夹，看不了还剩多少
    }
    static void Copy(string from, string to, Load what, string name, Action<string> at, CancellationToken stop) {
        long done = 0;
        int told = Environment.TickCount - 1000;
        Tick tick = (all, sent, part, k, stream, why, a, b, data) => {
            if (unchecked(Environment.TickCount - told) > 300) { told = Environment.TickCount; at(name + "，" + Fetch.Size(done + sent) + "，共 " + Fetch.Size(what.Size)); }
            return stop.IsCancellationRequested ? 1u : 0u;
        };
        Directory.CreateDirectory(to);
        foreach (string d in what.Folders) Directory.CreateDirectory(Path.Combine(to, d)); // 外层的排在前面
        foreach (string f in what.Files.Keys) {
            stop.ThrowIfCancellationRequested();
            if (!CopyFileEx(Path.Combine(from, f), Path.Combine(to, f), tick, IntPtr.Zero, IntPtr.Zero, 1)) { // 1：已经有了就不盖
                int bad = Marshal.GetLastWin32Error();
                stop.ThrowIfCancellationRequested();
                throw new UserError("里面的“" + f + "”" + (bad == 112 ? "复制不过去，要搬去的盘满了" : bad == 32 || bad == 33 ? "正被别的软件打开着" : bad == 5 ? "不让看，或者不让写" : "复制不过去（" + bad + "）") + "，没有搬");
            }
            done += new FileInfo(Path.Combine(to, f)).Length;
        }
        GC.KeepAlive(tick);
        // 文件夹的日期和“隐藏”这类记号也带过去，里面的先来
        foreach (string d in new[] { "" }.Concat(what.Folders).Reverse()) {
            var a = new DirectoryInfo(Path.Combine(from, d));
            var b = new DirectoryInfo(Path.Combine(to, d));
            try { b.LastWriteTimeUtc = a.LastWriteTimeUtc; b.CreationTimeUtc = a.CreationTimeUtc; b.Attributes = a.Attributes; } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
    /// 整个删掉。只读的也删，被占着的多试几下。删干净了返回 true
    static bool Sweep(string folder) {
        for (int i = 0; Directory.Exists(folder) && i < 6; i++) {
            if (i > 0) Thread.Sleep(200);
            try {
                var top = new DirectoryInfo(folder);
                foreach (var x in new FileSystemInfo[] { top }.Concat(top.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))) if ((x.Attributes & FileAttributes.ReadOnly) != 0) x.Attributes &= ~FileAttributes.ReadOnly;
                Directory.Delete(folder, true);
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return !Directory.Exists(folder);
    }
}

/// 回收站
static class Bin {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Op { public IntPtr Window; public int Do; public string From, To; public ushort How; public bool Halted; public IntPtr Names; public string Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperation(ref Op o);

    /// 放进回收站，返回它在里面的位置。放不进去就不删
    public static string Drop(string path) {
        string name = "“" + Path.GetFileName(path) + "”", root = Path.GetPathRoot(path);
        try { if (new DriveInfo(root).DriveType != DriveType.Fixed) throw new UserError(name + "所在的盘没有回收站，删了就找不回来，没有删"); }
        catch (ArgumentException) { throw new UserError(name + "所在的盘认不出来，没有删"); }
        var since = DateTime.UtcNow.AddSeconds(-3);
        int bad = 0;
        bool halted = false;
        var t = new Thread(() => {
            // 3：删除。0x40 放进回收站，0x10 不用再问，0x4 不弹进度，0x4000 放不进去、要彻底删掉时 Windows 会先问
            var o = new Op { Do = 3, From = path + "\0\0", How = 0x40 | 0x10 | 0x4 | 0x4000 };
            bad = SHFileOperation(ref o);
            halted = o.Halted;
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (bad != 0 || halted || Gate.There(path)) throw new UserError(name + "删不了，可能正被别的软件打开着");
        return Find(path, since);
    }
    /// 刚放进去的那个。回收站里一样东西两个文件：$I 记着原来在哪，$R 是内容
    static string Find(string path, DateTime since) {
        try {
            var d = new DirectoryInfo(Path.Combine(Path.GetPathRoot(path), "$Recycle.Bin", WindowsIdentity.GetCurrent().User.Value));
            foreach (var f in d.EnumerateFiles("$I*").Where(f => f.CreationTimeUtc >= since).OrderByDescending(f => f.CreationTimeUtc)) { // 以前删的不去看
                var b = File.ReadAllBytes(f.FullName);
                if (b.Length < 28 || BitConverter.ToInt64(b, 0) != 2) continue;
                int n = BitConverter.ToInt32(b, 24);
                if (n < 1 || 28 + n * 2 > b.Length || !Gate.Same(Encoding.Unicode.GetString(b, 28, (n - 1) * 2), path)) continue;
                string real = Path.Combine(d.FullName, "$R" + f.Name.Substring(2));
                if (File.Exists(real) || Directory.Exists(real)) return real;
            }
        }
        catch (IOException) { } catch (UnauthorizedAccessException) { }
        return "";
    }
    /// 拿回来，放回原处
    public static void Back(string real, string path) {
        string name = "“" + Path.GetFileName(path) + "”";
        if (real.Length == 0 || !File.Exists(real) && !Directory.Exists(real)) throw new UserError(name + "在回收站里找不到了");
        if (Gate.There(path)) throw new UserError("原来的位置又有了" + name + "，没有盖掉它");
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            if (Directory.Exists(real)) Directory.Move(real, path); else File.Move(real, path);
            File.Delete(Path.Combine(Path.GetDirectoryName(real), "$I" + Path.GetFileName(real).Substring(2)));
        }
        catch (IOException) { throw new UserError(name + "从回收站拿不回来"); }
        catch (UnauthorizedAccessException) { throw new UserError(name + "从回收站拿不回来"); }
    }
}

/// 撤回：从最后一步往前，一步步退
static class Undo {
    /// kept：备份文件夹。返回退不回去的，和为什么
    public static List<string> Run(List<Trace> trail, string kept) {
        var stuck = new List<string>();
        foreach (var t in trail.AsEnumerable().Reverse())
            try { Back(t, kept); }
            catch (UserError e) { stuck.Add(e.Message); }
            catch (IOException) { stuck.Add("“" + Path.GetFileName(t.At) + "”动不了，可能正被别的软件打开着"); }
            catch (UnauthorizedAccessException) { stuck.Add("“" + Path.GetFileName(t.At) + "”没有权限动"); }
        return stuck;
    }
    static void Back(Trace t, string kept) {
        string name = "“" + Path.GetFileName(t.At) + "”";
        bool own = t.Kind == "new" || t.Kind == "change";
        if (own && !File.Exists(t.At)) { if (t.Kind == "new") return; throw new UserError(name + "不见了，原来的还在备份里"); }
        if (own && Trace.Stamp(t.At) != t.Mark) throw new UserError(name + "你后来又改过，没有动它");
        switch (t.Kind) {
            case "new": t.Was = Bin.Drop(t.At); break; // 新做的也不彻底删，后悔了还能去回收站拿
            case "change":
                if (!File.Exists(t.Was)) throw new UserError(name + "的备份不见了");
                Directory.CreateDirectory(kept);
                string old = Gate.Free(Path.Combine(kept, "撤回前的 " + Path.GetFileName(t.At)), new string[0]);
                File.Copy(t.At, old);
                File.Copy(t.Was, t.At, true);
                break;
            case "move":
                Shift.Room(Path.GetDirectoryName(t.Was), new List<Trace>());
                string say = Shift.Go(t.At, t.Was);
                if (say.Length > 0) throw new UserError(say);
                break;
            case "drop": Bin.Back(t.Was, t.At); break;
            case "gone":
                if (Gate.There(t.At)) throw new UserError("原来的位置又有了" + name + "，没有盖掉它");
                if (!File.Exists(t.Was)) throw new UserError(name + "的备份不见了");
                Directory.CreateDirectory(Path.GetDirectoryName(t.At));
                File.Copy(t.Was, t.At);
                break;
            case "room": Directory.CreateDirectory(t.At); break;
            case "folder": if (Directory.Exists(t.At) && !Directory.EnumerateFileSystemEntries(t.At).Any()) Directory.Delete(t.At); break;
        }
    }
}

/// 下载。只保存，不打开
static class Fetch {
    public static bool Home; // 自测用：让它能连本机
    /// 看着像不像一个能下载的地址
    public static Uri Look(string link) {
        Uri u;
        return Uri.TryCreate(link.Trim(), UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") && u.UserInfo.Length == 0 ? u : null;
    }
    public static string Host(string link) { var u = Look(link); return u == null ? "" : Regex.Replace(u.Host, @"^www\.", ""); }

    /// 存成 want；want 是空的，就放进 folder，名字按网站给的。返回存在哪
    public static string Save(string link, string want, string folder, List<Trace> trail, Action<string> at, CancellationToken stop) {
        var u = Look(link);
        if (u == null) throw new UserError("地址不对：" + link);
        for (int hop = 0; hop < 10; hop++) {
            if (Private(u)) throw new UserError("这个地址是你家里或公司内部的，不下载");
            stop.ThrowIfCancellationRequested();
            var ask = (HttpWebRequest)WebRequest.Create(u);
            ask.AllowAutoRedirect = false;
            ask.UserAgent = "Mozilla/5.0 (compatible; Asking)";
            ask.Accept = "*/*";
            ask.Timeout = 30000;
            ask.ReadWriteTimeout = 60000;
            using (stop.Register(ask.Abort)) {
                try {
                    using (var got = (HttpWebResponse)ask.GetResponse()) {
                        int code = (int)got.StatusCode;
                        if (code >= 300 && code < 400) {
                            var to = got.Headers["Location"] == null ? null : Look(new Uri(u, got.Headers["Location"]).AbsoluteUri);
                            if (to == null || u.Scheme == "https" && to.Scheme == "http") throw new UserError("这个地址跳到了不安全的地方，没有下载");
                            u = to;
                            continue;
                        }
                        return Keep(got, u, want, folder, trail, at, stop);
                    }
                }
                catch (WebException e) {
                    stop.ThrowIfCancellationRequested();
                    var bad = e.Response as HttpWebResponse;
                    int code = bad == null ? 0 : (int)bad.StatusCode;
                    if (bad != null) bad.Close();
                    throw new UserError(code == 404 || code == 410 ? "这个地址上没有文件（" + code + "）" : code == 401 || code == 403 ? "网站不让直接下载，可能要先登录（" + code + "）"
                        : code > 0 ? "网站出错了（" + code + "）" : "连不上 " + u.Host + "，看看网络和代理");
                }
                catch (UriFormatException) { throw new UserError("这个地址跳到了认不出来的地方，没有下载"); }
            }
        }
        throw new UserError("这个地址一直在跳转，没有下载");
    }
    static string Keep(HttpWebResponse got, Uri u, string want, string folder, List<Trace> trail, Action<string> at, CancellationToken stop) {
        string name = want.Length > 0 ? Path.GetFileName(want) : Name(got.Headers["Content-Disposition"], u);
        if ((got.ContentType ?? "").StartsWith("text/html", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(name, @"(?i)\.html?$"))
            throw new UserError("这个地址打开是网页，不是文件");
        string to = Gate.Free(want.Length > 0 ? want : Path.Combine(folder, name), new string[0]), half = to + ".没下完";
        Shift.Room(Path.GetDirectoryName(to), trail);
        long all = got.ContentLength, n = 0;
        try {
            if (all > 0 && all > new DriveInfo(Path.GetPathRoot(to)).AvailableFreeSpace) throw new UserError("磁盘空间不够，要 " + Size(all));
        }
        catch (ArgumentException) { } // 网络上的文件夹，看不了还剩多少
        try {
            using (var from = got.GetResponseStream())
            using (var f = new FileStream(half, FileMode.Create, FileAccess.Write)) {
                var b = new byte[81920];
                int told = Environment.TickCount - 1000;
                for (int k; (k = from.Read(b, 0, b.Length)) > 0;) {
                    stop.ThrowIfCancellationRequested();
                    f.Write(b, 0, k);
                    n += k;
                    if (unchecked(Environment.TickCount - told) < 300) continue;
                    told = Environment.TickCount;
                    at(name + "，" + Size(n) + (all > 0 ? "，共 " + Size(all) : ""));
                }
            }
            if (all > 0 && n != all) throw new UserError("没下完整就断了");
            if (n == 0) throw new UserError("下来的是空文件");
            File.Move(half, to);
        }
        catch (IOException) { stop.ThrowIfCancellationRequested(); throw new UserError("下载中途断了，或者存不下来"); }
        catch (UnauthorizedAccessException) { throw new UserError("这个文件夹不让写：" + Path.GetDirectoryName(to)); }
        finally { try { File.Delete(half); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        Label(to);
        trail.Add(new Trace("new", to));
        return to;
    }
    /// 网站给的名字：先看它明说的，再看地址最后一段。去掉路径和不能用的字
    public static string Name(string says, Uri u) {
        var star = Regex.Match(says ?? "", @"(?i)filename\*\s*=\s*UTF-8''([^;\s]+)");
        var plain = Regex.Match(says ?? "", "(?i)filename\\s*=\\s*(\"([^\"]+)\"|([^;\\s]+))");
        string s = star.Success ? Uri.UnescapeDataString(star.Groups[1].Value) : plain.Success ? plain.Groups[2].Value + plain.Groups[3].Value : Uri.UnescapeDataString(u.AbsolutePath);
        s = Regex.Replace(s.Substring(s.LastIndexOfAny(new[] { '/', '\\' }) + 1), "[\\x00-\\x1f<>:\"|?*\u202a-\u202e\u2066-\u2069]", "_").Trim(' ', '.');
        if (s.Length > 120) { string end = Path.GetExtension(s); s = s.Substring(0, 100) + (end.Length < 12 ? end : ""); }
        return s.Length == 0 || Regex.IsMatch(s, @"(?i)^(con|prn|aux|nul|com\d|lpt\d)(\.|$)") ? "下载的文件" + (s.Length == 0 ? "" : "_" + s) : s;
    }
    public static string Size(long n) { return n < 1024 ? n + " 字节" : n < 1 << 20 ? n / 1024 + " KB" : n < 1L << 30 ? (n / 1048576.0).ToString("0.#") + " MB" : (n / 1073741824.0).ToString("0.##") + " GB"; }

    /// 本机、家里和公司内部的地址。网页里的话可能会骗助手去碰它们
    static bool Private(Uri u) {
        if (Home) return false;
        IPAddress ip;
        if (u.IsLoopback || !u.Host.Contains(".") && !u.Host.Contains(":")) return true;
        if (IPAddress.TryParse(u.Host.Trim('[', ']'), out ip)) return Near(ip);
        var proxy = WebRequest.DefaultWebProxy;
        if (proxy != null && !proxy.IsBypassed(u)) return false; // 走代理的，名字由代理去查，这里查到的不算数
        try { return Dns.GetHostAddresses(u.Host).Any(Near); } catch (System.Net.Sockets.SocketException) { return false; }
    }
    static bool Near(IPAddress ip) {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        if (b.Length == 16) return IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC || b.All(x => x == 0);
        return b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] == 169 && b[1] == 254 || b[0] == 172 && (b[1] & 0xF0) == 16 || b[0] == 192 && b[1] == 168;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr safe, uint how, uint flags, IntPtr like);
    /// 和浏览器一样记上“从网上来的”，打开程序时 Windows 会先提醒
    static void Label(string path) {
        using (var h = CreateFile(path + ":Zone.Identifier", 0x40000000, 0, IntPtr.Zero, 2, 0, IntPtr.Zero)) {
            if (h.IsInvalid) return; // U 盘之类的记不了
            var b = Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=3\r\n");
            using (var f = new FileStream(h, FileAccess.Write)) f.Write(b, 0, b.Length);
        }
    }
}
