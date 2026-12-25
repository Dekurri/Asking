// 能接哪些助手：装在哪、怎么打开、怎么确认它会先问再动手。直接用用户自己装好、配好的：登录的还是填的 Key、用哪家的模型，这里不分也不碰。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

class Agent {
    public string Id = "", Name = "", Args = "";
    public string Mode = "";                         // “先问再动手”的那一档叫什么，打开后换过去。空的就是它没有这种档，靠 Bell
    public string Bell = "";                         // 门铃装好了，它会在报错栏里说这一句
    public string Hint = "";                         // 动手时要单独交代它的
    public string Looks = "";                        // 看文件要单独交代它的，列清单时也说
    public bool Routes;                              // 它把同一家的模型分成几条路，不通的那条它自己不会换，由 Asking 换
    public Func<string> Find = () => null;           // 装在哪。没装就是 null
    public Action<Agent, ProcessStartInfo> Ready = (a, p) => { };
    public Func<Agent, string, Line> Dial = (a, folder) => new Acp(a, folder); // 怎么和它说话
    /// 装了没有
    public bool Here { get { return Find() != null; } }

    /// Antigravity 的命令行版
    public static readonly Agent Agy = new Agent { Id = "agy", Name = "agy", Args = "acp", Mode = "default", Find = () => Seek("agy.exe", Path.Combine(Dir(Environment.SpecialFolder.LocalApplicationData), @"agy\bin")) };
    /// 用“只读”打开，再装上门铃：它读、写、运行命令、上网，每一步都先来问，由 Asking 按用户选的权限回答
    public static readonly Agent Dsh = new Agent {
        Id = "dsh", Name = "DeepSeek Harness", Args = "--profile acp", Bell = "asking-gate ready", Routes = true,
        Find = () => Seek("dsh.cmd", Path.Combine(Dir(Environment.SpecialFolder.ApplicationData), "npm")), Ready = Ring,
        Hint = "写、改、删文件的工具，第一次调用就带上 justification 和 sandbox_permissions：工作区里的填 workspace-write，别处的填 danger-full-access。运行命令的工具也一样，填 danger-full-access。不要先试不带的。\n"
    };
    /// 就是用户平时用的那个，设置也是。只有这次打开时多一条：每一步都先来问。项目文件夹里带的设置不用，那是别人写的
    public static readonly Agent Claude = new Agent {
        Id = "claude", Name = "Claude Code",
        Args = "-p --input-format stream-json --output-format stream-json --verbose --include-partial-messages --permission-prompt-tool stdio --permission-mode default --setting-sources user"
            + " --tools Read,Write,Edit,Bash,PowerShell,Glob,Grep,WebSearch,WebFetch,Skill,TodoWrite", // 再叫别的助手、定时做事：在 Asking 里用不上
        Find = () => Seek("claude.exe", Path.Combine(Dir(Environment.SpecialFolder.UserProfile), @".local\bin")) ?? Seek("claude.cmd", Path.Combine(Dir(Environment.SpecialFolder.ApplicationData), "npm")),
        Ready = Tame, Dial = (a, folder) => new Claude(a, folder)
    };
    /// 也是用户平时用的那个，设置也是。这次打开时多带的几条在 Codex.cs：每一步都先来问，用户勾了上网才让搜
    public static readonly Agent Codex = new Agent {
        Id = "codex", Name = "Codex", Args = "app-server",
        Find = () => Seek("codex.exe", Path.Combine(Dir(Environment.SpecialFolder.LocalApplicationData), @"Programs\OpenAI\Codex\bin")) ?? Seek("codex.cmd", Path.Combine(Dir(Environment.SpecialFolder.ApplicationData), "npm")) ?? Newest(Path.Combine(Dir(Environment.SpecialFolder.LocalApplicationData), @"OpenAI\Codex\bin"), "codex.exe"),
        Dial = (a, folder) => new Codex(a, folder),
        Looks = "你没有读文件的工具，看文件用命令，只能是这几种：Get-Content、Get-ChildItem、Select-String、rg。一条只看，路径写完整、加单引号，不用变量和括号，不接别的命令：这样写的不算动手，直接就能看，别的写法都会被拒绝。Get-Content 都带上 -Encoding UTF8，读出来是乱码再换成 -Encoding Default。\n",
        Hint = "写、改、删文件都用 apply_patch，路径写完整。没有这个工具的，把它当命令跑，整条命令只能是下面这样，外面不加别的。新建是 *** Add File: 路径，每行前面加 +；删除是 *** Delete File: 路径。\n"
            + "apply_patch <<'PATCH'\n*** Begin Patch\n*** Update File: D:\\文件夹\\名字.md\n@@\n-原来的一行\n+改成的一行\n*** End Patch\nPATCH\n"
    };
    public static readonly Agent[] All = { Agy, Dsh, Claude, Codex };
    public static bool Any { get { return All.Any(a => a.Here); } }
    /// 装了的。只有一家就没得选，各处都不显示
    public static List<Agent> Found { get { return All.Where(a => a.Here).ToList(); } }
    /// 以前只有 agy，没写是谁的就是它
    public static Agent Of(string id) { return All.FirstOrDefault(a => a.Id == id) ?? Agy; }
    /// 现在交给谁：上次选的那个；它不在了，就用装了的
    public static Agent Now(Aide set) { var a = Of(set.Who); return a.Here ? a : All.FirstOrDefault(x => x.Here) ?? a; }

    static string Dir(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
    /// 先看它平时装的地方，再看 PATH。Asking 开着的时候才装的，自己的 PATH 里还没有，所以也看系统里现在记着的
    static string Seek(string file, string usual) {
        var all = new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine }.SelectMany(t => (Environment.GetEnvironmentVariable("PATH", t) ?? "").Split(';'));
        return new[] { usual }.Concat(all.Distinct(StringComparer.OrdinalIgnoreCase).Where(d => !shop.IsMatch(d))).Select(d => At(d, file)).FirstOrDefault(p => p != null);
    }
    /// 桌面版自带的那份：每更新一次换一个文件夹，用最新的
    static string Newest(string folder, string file) {
        try { return !Directory.Exists(folder) ? null : new DirectoryInfo(folder).GetDirectories().OrderByDescending(d => d.LastWriteTimeUtc).Select(d => At(d.FullName, file)).FirstOrDefault(p => p != null); }
        catch (IOException) { return null; } catch (UnauthorizedAccessException) { return null; }
    }
    static readonly Regex shop = new Regex(@"(?i)\\Microsoft\\WindowsApps\\?""?\s*$"); // 应用商店装的在这里占名字：叫 claude.exe 的是聊天软件，不是 Claude Code
    static string At(string folder, string file) {
        try { string p = Path.Combine(Environment.ExpandEnvironmentVariables(folder.Trim().Trim('"')), file); return Path.IsPathRooted(p) && File.Exists(p) ? p : null; }
        catch (ArgumentException) { return null; }
    }
    /// 怎么打开它
    public ProcessStartInfo Start(string folder, string more = "") {
        string exe = Find();
        if (exe == null) throw new UserError("没找到 " + Name + "，可能卸载了或者换了地方。");
        var p = new ProcessStartInfo(exe, Args + more) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        Ready(this, p);
        if (!Path.GetExtension(exe).Equals(".cmd", StringComparison.OrdinalIgnoreCase)) return p;
        p.FileName = Path.Combine(Environment.SystemDirectory, "cmd.exe"); // .cmd 要靠它才打得开
        p.Arguments = "/d /s /c \"\"" + exe + "\" " + p.Arguments + "\"";
        return p;
    }

    // ---- DeepSeek Harness 的门铃 ----
    /// 只在这次打开时带上，不改它自己的设置。它自己设成“都不用问”时，来问的会被它直接拒绝，不会放行
    static void Ring(Agent a, ProcessStartInfo p) {
        Put(a, "gate.mjs", gate);
        p.EnvironmentVariables["DSH_PERMISSION_MODE"] = "read-only";
        p.Arguments += " --patch \"" + Put(a, "gate.yml", rows) + "\"";
    }
    /// 打开时要带上的文件，放在临时文件夹里。返回完整路径
    public static string Put(Agent a, string name, string text) {
        string to = Path.Combine(Path.GetTempPath(), "Asking-gate"), path = Path.Combine(to, name);
        try {
            Directory.CreateDirectory(to);
            if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text, new UTF8Encoding(false));
        }
        catch (IOException) { throw new UserError("临时文件夹写不了，" + a.Name + " 就没有打开：" + to); }
        catch (UnauthorizedAccessException) { throw new UserError("临时文件夹写不了，" + a.Name + " 就没有打开：" + to); }
        return path;
    }
    const string rows = @"# Asking 打开 DeepSeek Harness 时临时带上的，见旁边的 gate.mjs
- insert:
    - id: asking-gate
      name: ./gate.mjs
# 自己装插件、再叫别的助手：在 Asking 里用不上，叫来的也看不住
- id: tool-plugin-manager
  disabled: true
- id: tool-subagent
  disabled: true
- id: tool-subagent-fork
  disabled: true
- id: tool-subagent-control
  disabled: true
";
    const string gate = @"// Asking 的门铃：DeepSeek Harness 每用一个工具，先来问 Asking
export const name = 'asking-gate'
export const inject = ['tools', 'approval']

// 只是它自己记事、翻说明书，或者看点过头的命令跑到哪了
const own = new Set(['todo_write', 'skill', 'get_goal', 'create_goal', 'update_goal', 'job_list', 'job_output', 'job_kill'])

export function apply(ctx) {
  ctx.on('tools/pre-execute', async (exec, next) => {
    const said = await next()
    return said.kind === 'allow' && !own.has(exec.name) ? { kind: 'ask', reason: exec.name } : said
  }, { prepend: true })
  process.stderr.write('asking-gate ready\n')
}
";

    // ---- Claude Code ----
    /// 它的门铃装在说话的那条线上，见 Claude.cs。这里只管让每一步都看得到：不留在后台跑，不另外记笔记，翻说明书时不顺带跑命令
    static void Tame(Agent a, ProcessStartInfo p) {
        p.EnvironmentVariables["CLAUDE_CODE_DISABLE_BACKGROUND_TASKS"] = "1";
        p.EnvironmentVariables.Remove("CLAUDECODE"); // Asking 自己要是从 Claude Code 里打开的，它会以为是套着开
        p.Arguments += " --settings \"" + Put(a, "claude.json", "{\"autoMemoryEnabled\":false,\"disableSkillShellExecution\":true}") + "\"";
    }
}
