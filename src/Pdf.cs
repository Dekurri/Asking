// PDF：读出字、画成图，用 Windows 自带的；存 PDF 用系统里的 Edge，在后台打印，不碰用户的浏览记录。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage.Streams;

static class Pdf {
    const long Most = 200000000;

    // ---- 画成图 ----
    static Task<R> Wait<R>(IAsyncOperation<R> op) {
        var t = new TaskCompletionSource<R>();
        op.Completed = (x, how) => { if (how == AsyncStatus.Completed) t.SetResult(x.GetResults()); else t.SetException(x.ErrorCode ?? new IOException()); };
        return t.Task;
    }
    static Task Wait(IAsyncAction op) {
        var t = new TaskCompletionSource<int>();
        op.Completed = (x, how) => { if (how == AsyncStatus.Completed) t.SetResult(0); else t.SetException(x.ErrorCode ?? new IOException()); };
        return t.Task;
    }
    static async Task<List<byte[]>> Draw(string path, int most, int wide, int[] pages) {
        var all = new List<byte[]>();
        using (var mem = new InMemoryRandomAccessStream()) {
            var w = new DataWriter(mem);
            w.WriteBytes(Bytes(path));
            await Wait(w.StoreAsync()).ConfigureAwait(false);
            w.DetachStream();
            mem.Seek(0);
            var doc = await Wait(PdfDocument.LoadFromStreamAsync(mem)).ConfigureAwait(false);
            pages[0] = (int)doc.PageCount;
            for (uint i = 0; i < doc.PageCount && i < most; i++)
                using (var page = doc.GetPage(i))
                using (var o = new InMemoryRandomAccessStream()) {
                    await Wait(page.RenderToStreamAsync(o, new PdfPageRenderOptions { DestinationWidth = (uint)wide })).ConfigureAwait(false);
                    var b = new byte[o.Size];
                    var r = new DataReader(o.GetInputStreamAt(0));
                    await Wait(r.LoadAsync((uint)o.Size)).ConfigureAwait(false);
                    r.ReadBytes(b);
                    all.Add(b);
                }
        }
        return all;
    }
    static byte[] Bytes(string path) {
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) {
            if (f.Length > Most) throw new UserError("“" + Path.GetFileName(path) + "”太大了，读不了。");
            var b = new byte[f.Length];
            for (int n = 0, got; n < b.Length && (got = f.Read(b, n, b.Length - n)) > 0;) n += got;
            return b;
        }
    }
    /// 前几页的图（png），还有一共几页。most 是 0 就只数页数
    public static List<byte[]> Pages(string path, int most, int wide, out int count) {
        var pages = new int[1];
        string name = "“" + Path.GetFileName(path) + "”";
        try {
            var all = Task.Run(() => Draw(path, most, wide, pages)).Result; // 放到别的线程上，在界面上等也不会卡死
            count = pages[0];
            return all;
        }
        catch (AggregateException e) {
            var x = e.Flatten().InnerException;
            if (x is UserError) throw x;
            if (x is IOException || x is UnauthorizedAccessException) throw new UserError(name + "打不开，可能挪走了，或者正被别的软件占着。");
            throw new UserError(name + (x.HResult == unchecked((int)0x8007052B) ? "加了密码，读不了。先去掉密码，另存一份。" : "打不开，可能坏了，或者加了密码。"));
        }
    }

    // ---- 读字：Windows 搜索用的那个零件 ----
    [StructLayout(LayoutKind.Sequential)] struct Prop { public Guid Set; public int Kind; public IntPtr Id; }
    [StructLayout(LayoutKind.Sequential)] struct Piece { public int Id, Break, Flags, Locale; public Prop Attr; public int Source, Start, Length; }
    [ComImport, Guid("89BCB740-6119-101A-BCB7-00DD010655AF"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IFilter {
        [PreserveSig] int Init(int flags, int n, IntPtr attrs, out int found);
        [PreserveSig] int GetChunk(out Piece c);
        [PreserveSig] int GetText(ref int n, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] char[] buffer);
        [PreserveSig] int GetValue(out IntPtr v);
        [PreserveSig] int BindRegion(IntPtr a, ref Guid g, out IntPtr o);
    }
    [ComImport, Guid("00000109-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPersistStream {
        void GetClassID(out Guid g);
        [PreserveSig] int IsDirty();
        [PreserveSig] int Load(IStream s);
        [PreserveSig] int Save(IStream s, bool clear);
        [PreserveSig] int GetSizeMax(out long n);
    }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHCreateStreamOnFileEx(string path, int mode, int attr, bool create, IntPtr like, out IStream s);
    static readonly Guid reader = new Guid("6C337B26-3E38-4F98-813B-FBA18BAB64F5"); // Windows 自带的 PDF 读字零件

    /// 一页一段。读不出来就是空的，那多半是扫描的
    public static List<string> Words(string path) {
        var all = new List<string>();
        Exception bad = null;
        var t = new Thread(() => { try { Words(path, all); } catch (Exception e) { bad = e; } }); // 这个零件要在自己的线程上用
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        if (!t.Join(120000)) throw new UserError("“" + Path.GetFileName(path) + "”读了两分钟还没读完，不等了。");
        if (bad != null && all.Count == 0 && !(bad is COMException || bad is InvalidCastException)) throw bad;
        return all;
    }
    static void Words(string path, List<string> all) {
        IStream s = null;
        object o = null;
        try {
            if (SHCreateStreamOnFileEx(path, 0x20, 0, false, IntPtr.Zero, out s) != 0) throw new IOException();
            o = Activator.CreateInstance(Type.GetTypeFromCLSID(reader));
            int found;
            if (((IPersistStream)o).Load(s) != 0) return;
            var f = (IFilter)o;
            if (f.Init(1 | 2 | 4 | 8, 0, IntPtr.Zero, out found) != 0) return;
            Piece c;
            while (f.GetChunk(out c) == 0) {
                if ((c.Flags & 1) == 0) continue;
                var text = new StringBuilder();
                while (true) {
                    var b = new char[4096];
                    int n = b.Length, r = f.GetText(ref n, b);
                    if (r < 0) break;
                    text.Append(b, 0, n);
                    if (r == 0x41709) break; // 这一段的最后一截
                }
                all.Add(text.ToString().Replace("\r\n", "\n").Replace('\r', '\n').Trim('\0', '\n', ' '));
            }
        }
        finally {
            if (o != null) Marshal.FinalReleaseComObject(o);
            if (s != null) Marshal.FinalReleaseComObject(s);
        }
    }

    // ---- 存 ----
    static string Edge { get { return new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles }.Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Edge\Application\msedge.exe")).FirstOrDefault(File.Exists); } }
    /// 把一张只有字的网页存成 PDF。room：放临时东西的文件夹，用完就删
    public static void Save(string html, string to, string room) {
        string edge = Edge;
        if (edge == null) throw new UserError("没找到 Edge 浏览器，存不了 PDF");
        string own = Path.Combine(room, "edge-" + Guid.NewGuid().ToString("N").Substring(0, 8)), page = Path.Combine(own, "a.html"), made = Path.Combine(own, "a.pdf");
        Directory.CreateDirectory(own);
        try {
            File.WriteAllText(page, html, new UTF8Encoding(true));
            var how = new ProcessStartInfo(edge, "--headless=new --disable-gpu --no-first-run --no-default-browser-check --disable-extensions --disable-sync --disable-background-networking --disable-component-update --user-data-dir=\"" + Path.Combine(own, "me")
                + "\" --no-pdf-header-footer --print-to-pdf=\"" + made + "\" \"" + new Uri(page).AbsoluteUri + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            using (var p = Process.Start(how)) {
                p.ErrorDataReceived += delegate { };
                p.OutputDataReceived += delegate { };
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();
                if (!p.WaitForExit(60000)) { try { p.Kill(); } catch (InvalidOperationException) { } throw new UserError("Edge 一分钟还没存好 PDF，不等了"); }
            }
            if (!File.Exists(made) || new FileInfo(made).Length < 100) throw new UserError("Edge 没存出 PDF 来");
            File.Copy(made, to, true);
        }
        finally { Office.Wipe(own); }
    }
}
