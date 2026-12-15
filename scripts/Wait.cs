using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[DataContract]
sealed class Hook {
    [DataMember] public string hook_event_name {get;set;}
    [DataMember] public string session_id {get;set;}
    [DataMember] public string turn_id {get;set;}
}

// The short-lived hook reads only event identifiers. A separate window owns
// the player and listens for its turn/session events, even during navigation.
static class Wait {
    const string Prefix = @"Local\CodexDouyinWait-";
    const string Office = @"Microsoft Office\root\Office16\ADDINS\Microsoft Power Query for Excel Integrated\bin";
    static readonly string Bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Office);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern bool SetDllDirectory(string dir);
    [StructLayout(LayoutKind.Sequential)]
    struct Startup {
        public int size;
        public IntPtr reserved, desktop, title;
        public int x,y,width,height,cols,rows,fill,flags;
        public short show, reservedSize;
        public IntPtr reservedData, input, output, error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Child { public IntPtr process, thread; public int pid, tid; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool CreateProcess(string app, StringBuilder line, IntPtr procSecurity, IntPtr threadSecurity,
        bool inherit, uint flags, IntPtr env, string cwd, ref Startup startup, out Child child);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    static string Key(string value) {
        using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "");
    }

    static int CodexPid(IntPtr hwnd) {
        int pid;
        if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out pid) == 0) return 0;
        try {
            using (var p = Process.GetProcessById(pid)) {
                // Recent desktop builds ship ChatGPT.exe inside the Codex package.
                if (String.Equals(p.ProcessName, "Codex", StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(p.ProcessName, "ChatGPT", StringComparison.OrdinalIgnoreCase)) return pid;
                return 0;
            }
        } catch { return 0; }
    }

    static EventWaitHandle Signal(string id) {
        return new EventWaitHandle(false, EventResetMode.ManualReset, Prefix + id);
    }

    static void End(string id) {
        EventWaitHandle handle;
        if (EventWaitHandle.TryOpenExisting(Prefix + id, out handle))
            using (handle) handle.Set();
    }

    static void Dispatch(Hook h, bool test) {
        if (h == null || String.IsNullOrEmpty(h.session_id)) return;
        string scope = test ? "test-" : "";
        string session = scope + "s-" + Key(h.session_id);
        if (h.hook_event_name == "SessionEnd") { End(session); return; }
        if (String.IsNullOrEmpty(h.turn_id)) return;
        string turn = scope + "t-" + Key(h.session_id + "\0" + h.turn_id);
        if (h.hook_event_name == "Stop" || h.hook_event_name == "Interrupt") { End(turn); return; }
        if (h.hook_event_name != "UserPromptSubmit") return;
        if (!test && File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paused"))) return;
        IntPtr owner = test ? IntPtr.Zero : GetForegroundWindow();
        int pid = test ? 0 : CodexPid(owner);
        if (!test && pid == 0) return;
        string ready = scope + "r-" + Guid.NewGuid().ToString("N");
        using (var stop = Signal(turn))
        using (var ended = Signal(session))
        using (var started = Signal(ready)) {
            // Do not inherit any Codex pipe. Keeping one open would delay the prompt until the window closes.
            string exe = Assembly.GetExecutingAssembly().Location;
            var line = new StringBuilder("\"" + exe + "\" " +
                String.Join(" ", test ? "probe" : "window", session, turn, ready, owner.ToInt64(), pid));
            var startup = new Startup { size=Marshal.SizeOf(typeof(Startup)) };
            Child child;
            if (!CreateProcess(exe, line, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero,
                AppDomain.CurrentDomain.BaseDirectory, ref startup, out child))
                throw new System.ComponentModel.Win32Exception();
            CloseHandle(child.thread);
            CloseHandle(child.process);
            if (!started.WaitOne(1400)) stop.Set();
            if (test) Console.WriteLine(child.pid);
        }
    }

    static void Host(string[] args) {
        bool test = args[0] == "probe";
        using (var session = EventWaitHandle.OpenExisting(Prefix + args[1]))
        using (var turn = EventWaitHandle.OpenExisting(Prefix + args[2]))
        using (var ready = EventWaitHandle.OpenExisting(Prefix + args[3]))
        using (var gate = new Mutex(false, Prefix + (test ? "test-player" : "player"))) {
            ready.Set();
            bool locked;
            try { locked = gate.WaitOne(400); } catch (AbandonedMutexException) { locked = true; }
            if (!locked) return;
            try {
                var signals = new WaitHandle[] {session, turn};
                if (test) { WaitHandle.WaitAny(signals, 10000); return; }
                var owner = new IntPtr(Int64.Parse(args[4]));
                int pid = Int32.Parse(args[5]);
                if (pid <= 0 || CodexPid(owner) != pid || GetForegroundWindow() != owner ||
                    session.WaitOne(0) || turn.WaitOne(0)) return;
                LoadRuntime();
                SetProcessDPIAware();
                Application.EnableVisualStyles();
                Play(session, turn, owner, pid);
            } finally { gate.ReleaseMutex(); }
        }
    }

    static void LoadRuntime() {
        if (!File.Exists(Path.Combine(Bin, "WebView2Loader.dll")) || !SetDllDirectory(Bin))
            throw new FileNotFoundException();
        AppDomain.CurrentDomain.AssemblyResolve += (sender, e) => {
            string name = new AssemblyName(e.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
            return Assembly.LoadFrom(Path.Combine(Bin, name + ".dll"));
        };
    }

    static void Play(EventWaitHandle session, EventWaitHandle turn, IntPtr owner, int pid) {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexDouyinWait");
        string paused = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "paused");
        Func<bool> ended = () => turn.WaitOne(0) || session.WaitOne(0) ||
            CodexPid(owner) != pid || File.Exists(paused);
        if (ended() || GetForegroundWindow() != owner) return;
        using (var window = new Player(folder, Screen.FromHandle(owner).WorkingArea, ended,
            handle => {
                if (GetForegroundWindow() == handle && CodexPid(owner) == pid)
                    SetForegroundWindow(owner);
            })) {
            if (!ended() && GetForegroundWindow() == owner) Application.Run(window);
        }
    }

    static void CheckRuntime() {
        Console.WriteLine(CoreWebView2Environment.GetAvailableBrowserVersionString(null));
        Console.WriteLine(typeof(WebView2).Assembly.FullName);
    }

    [STAThread] static int Main(string[] args) {
        try {
            if (args.Length == 1 && args[0] == "check") { LoadRuntime(); CheckRuntime(); return 0; }
            if (args.Length == 6 && (args[0] == "probe" || args[0] == "window")) { Host(args); return 0; }
            if (args.Length != 1 || (args[0] != "hook" && args[0] != "test")) return 1;
            var serializer = new DataContractJsonSerializer(typeof(Hook));
            using (var input = Console.OpenStandardInput())
                Dispatch((Hook)serializer.ReadObject(input), args[0] == "test");
            return 0;
        } catch (Exception error) {
            if (args.Length > 0 && (args[0] == "test" || args[0] == "check"))
                Console.Error.WriteLine(error.ToString());
            return 1;
        }
    }
}
