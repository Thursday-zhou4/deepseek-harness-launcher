// DeepSeek Harness tray application (C# WinForms, v2)
// Replaces the PowerShell tray: a win-exe has no console by nature, menus
// behave like a real WinForms app, and positioning is fully controllable.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DshTray
{
    internal static class Native
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lp);
        [DllImport("user32.dll")] public static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool f);
        [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
        [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
        [DllImport("shcore.dll")] public static extern int SetProcessDpiAwareness(int value);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CreateProcess(string app, string cmdline, IntPtr pa, IntPtr ta, bool inherit,
            uint flags, IntPtr env, string cwd, ref STARTUPINFO si, out PROCESS_INFORMATION pi);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct STARTUPINFO
        {
            public int cb;
            public string lpReserved, lpDesktop, lpTitle;
            public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
            public short wShowWindow, cbReserved2;
            public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess, hThread;
            public int dwProcessId, dwThreadId;
        }

        public static void SetDpi()
        {
            try { SetProcessDpiAwareness(2); }
            catch { }
        }

        /// <summary>Spawns a child with CREATE_NO_WINDOW: no console window is ever created.</summary>
        public static int StartNoWindow(string app, string args, string cwd)
        {
            STARTUPINFO si = new STARTUPINFO();
            si.cb = Marshal.SizeOf(typeof(STARTUPINFO));
            si.dwFlags = 0x00000001; // STARTF_USESHOWWINDOW
            si.wShowWindow = 0;      // SW_HIDE
            PROCESS_INFORMATION pi;
            bool ok = CreateProcess(null, "\"" + app + "\" " + args, IntPtr.Zero, IntPtr.Zero, false,
                0x08000000 /* CREATE_NO_WINDOW */, IntPtr.Zero, cwd, ref si, out pi);
            if (!ok) return 0;
            if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
            return pi.dwProcessId;
        }

        /// <summary>Finds a visible browser window whose title contains the given text.</summary>
        public static IntPtr FindByTitle(string part, int excludePid)
        {
            IntPtr found = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (found != IntPtr.Zero) return true;
                if (!IsWindowVisible(h)) return true;
                uint wp = 0;
                GetWindowThreadProcessId(h, out wp);
                if ((int)wp == excludePid) return true;
                StringBuilder cls = new StringBuilder(256);
                GetClassName(h, cls, 256);
                string c = cls.ToString();
                if (c != "Chrome_WidgetWin_1" && c != "MozillaWindowClass") return true;
                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, 512);
                if (sb.ToString().IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0) found = h;
                return true;
            }, IntPtr.Zero);
            return found;
        }

        /// <summary>Restores (if minimized) and brings a window to the foreground.</summary>
        public static bool FocusWindow(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            if (IsIconic(h)) ShowWindow(h, 9); // SW_RESTORE
            uint fgProc = 0;
            uint fgTid = GetWindowThreadProcessId(GetForegroundWindow(), out fgProc);
            uint ourTid = GetCurrentThreadId();
            bool attached = false;
            if (fgTid != 0 && fgTid != ourTid)
            {
                AttachThreadInput(ourTid, fgTid, true);
                attached = true;
            }
            BringWindowToTop(h);
            bool ok = SetForegroundWindow(h);
            if (!ok)
            {
                keybd_event(0x12, 0, 0, UIntPtr.Zero);
                keybd_event(0x12, 0, 2, UIntPtr.Zero); // KEYEVENTF_KEYUP
                ok = SetForegroundWindow(h);
            }
            if (attached) AttachThreadInput(ourTid, fgTid, false);
            return ok;
        }

        /// <summary>Sends WM_CLOSE to every visible window whose title contains the text.</summary>
        public static void CloseWindowsByTitle(string part, int excludePid)
        {
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (!IsWindowVisible(h)) return true;
                uint wp = 0;
                GetWindowThreadProcessId(h, out wp);
                if ((int)wp == excludePid) return true;
                StringBuilder sb = new StringBuilder(512);
                GetWindowText(h, sb, 512);
                if (sb.ToString().IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
                    PostMessage(h, 0x0010 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        // ---- low-level mouse hook (to force-close the menu on outside clicks) ----

        public delegate IntPtr LowLevelMouseProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData, flags, time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelMouseProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        /// <summary>Marks a window as WS_EX_TOOLWINDOW: no taskbar button, no Alt-Tab entry.</summary>
        public static void SetToolWindow(IntPtr hWnd)
        {
            try
            {
                int ex = GetWindowLong(hWnd, -20 /* GWL_EXSTYLE */);
                SetWindowLong(hWnd, -20, ex | 0x80 /* WS_EX_TOOLWINDOW */);
            }
            catch { }
        }
    }

    internal static class Program
    {
        internal static readonly string UserHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static readonly string LogPath = Path.Combine(UserHome, ".dsh", "launcher.log");
        internal static readonly string IcoPath = Path.Combine(UserHome, ".dsh", "assets", "dsh-whale.ico");
        const string Url = "http://127.0.0.1:3080";
        const int Port = 3080;

        static int startedPid;
        static string appShortcut;
        static NotifyIcon icon;
        static ContextMenuStrip menu;
        static Form ownerForm;
        static IntPtr mouseHook;
        static Native.LowLevelMouseProc hookProc;
        static System.Windows.Forms.Timer menuWatch;
        /// <summary>Installs a global low-level mouse hook: while the menu is open,
        /// any button-down outside the menu closes it immediately. Runs on the UI
        /// thread (the hook is delivered to the installing thread's message loop).</summary>
        static void InstallMenuCloseHook()
        {
            try
            {
                hookProc = delegate(int nCode, IntPtr wParam, IntPtr lParam)
                {
                    try
                    {
                        if (nCode >= 0 && menu != null && menu.Visible && !menu.IsDisposed)
                        {
                            uint msg = (uint)wParam.ToInt64();
                            if (msg == 0x0201 || msg == 0x0204 || msg == 0x0207 || msg == 0x00A1)
                            {
                                Native.MSLLHOOKSTRUCT hs =
                                    (Native.MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(Native.MSLLHOOKSTRUCT));
                                Point pt = new Point(hs.pt.x, hs.pt.y);
                                if (!menu.Bounds.Contains(pt))
                                {
                                    Log("v2: menu closed by outside click");
                                    menu.Close();
                                }
                            }
                        }
                    }
                    catch { }
                    return Native.CallNextHookEx(mouseHook, nCode, wParam, lParam);
                };
                mouseHook = Native.SetWindowsHookEx(14 /* WH_MOUSE_LL */, hookProc, IntPtr.Zero, 0);
                Log("v2: mouse hook installed " + (mouseHook != IntPtr.Zero ? "ok" : "FAILED"));
            }
            catch (Exception ex) { Log("v2: hook install error " + ex.Message); }
        }

        // ---------- self-install & first-run setup (single-file distribution) ----------

        static string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "DeepSeek Harness");
            }
        }

        static string InstallPath
        {
            get { return Path.Combine(InstallDir, "DeepSeekHarness.exe"); }
        }

        /// <summary>If launched from anywhere else (e.g. Downloads), copies itself to
        /// %LOCALAPPDATA%\DeepSeek Harness and relaunches from there. Returns true when
        /// the caller should exit (a relaunch happened).</summary>
        static bool SelfInstall()
        {
            try
            {
                string me = Path.GetFullPath(Application.ExecutablePath);
                string installed = Path.GetFullPath(InstallPath);
                if (string.Equals(me, installed, StringComparison.OrdinalIgnoreCase))
                    return false; // already the installed copy
                Directory.CreateDirectory(InstallDir);
                try { File.Copy(me, installed, true); }
                catch { /* installed copy is running (locked) - just relaunch it */ }
                Process.Start(installed);
                Log("v2: self-installed to " + installed);
                return true;
            }
            catch (Exception ex)
            {
                Log("v2: self-install failed " + ex.Message);
                return false;
            }
        }

        static byte[] ReadEmbedded(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        static void ExtractResourceToFile(string name, string path)
        {
            byte[] buf = ReadEmbedded(name);
            if (buf != null) File.WriteAllBytes(path, buf);
        }

        /// <summary>Creates the desktop shortcut with the whale icon (only if missing).</summary>
        static void CreateDesktopShortcut(string iconPath)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string lnkPath = Path.Combine(desktop, "DeepSeek Harness.lnk");
                if (File.Exists(lnkPath)) return;

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                object shell = Activator.CreateInstance(shellType);
                object shortcut = shellType.InvokeMember("CreateShortcut",
                    BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = shortcut.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut,
                    new object[] { Application.ExecutablePath });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut,
                    new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut,
                    new object[] { iconPath + ",0" });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut,
                    new object[] { "DeepSeek Harness" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
                Marshal.ReleaseComObject(shortcut);
                Marshal.ReleaseComObject(shell);
                Log("v2: desktop shortcut created");
            }
            catch (Exception ex) { Log("v2: shortcut creation failed " + ex.Message); }
        }

        /// <summary>Extracts the whale icon next to the user profile and creates the
        /// desktop shortcut. Safe to call on every launch.</summary>
        static void FirstRunSetup()
        {
            try
            {
                string assets = Path.Combine(UserHome, ".dsh", "assets");
                Directory.CreateDirectory(assets);
                string icoFile = Path.Combine(assets, "dsh-whale.ico");
                if (!File.Exists(icoFile))
                {
                    try { ExtractResourceToFile("DshTray.whale.ico", icoFile); }
                    catch { }
                }
                if (File.Exists(icoFile)) CreateDesktopShortcut(icoFile);
            }
            catch (Exception ex) { Log("v2: first-run setup failed " + ex.Message); }
        }

        static bool NpxAvailable()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("where.exe", "npx")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(5000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        [STAThread]
        static void Main()
        {
            try { Native.SetDpi(); } catch { }
            // Single-file distribution: when run from a non-installed location,
            // copy ourselves to %LOCALAPPDATA%\DeepSeek Harness and relaunch.
            if (SelfInstall()) return;
            bool createdNew;
            using (Mutex m = new Mutex(true, "DSH-Tray-Whale-3080", out createdNew))
            {
                if (!createdNew)
                {
                    Log("v2: already resident - opening page only");
                    OpenHarness();
                    return;
                }
                Log("v2: starting");
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    FirstRunSetup();
                    int status = RunSplash();
                    if (status == -1)
                    {
                        try
                        {
                            MessageBox.Show("运行 DeepSeek Harness 需要 Node.js（含 npx）。" +
                                "请到 https://nodejs.org 下载并安装 LTS 版本，安装完成后重新双击运行。",
                                "DeepSeek Harness", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        catch { }
                        return;
                    }
                    if (status == 0)
                    {
                        try
                        {
                            MessageBox.Show("DeepSeek Harness 启动超时：120 秒内端口 3080 未就绪。" +
                                "请检查网络（首次启动需下载依赖），或运行 npx @deepseek-ai/dsh web 查看报错。",
                                "DeepSeek Harness", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        catch { }
                    }
                    SetupTray();
                    Application.Run(new HiddenForm());
                    Log("v2: message loop ended");
                }
                catch (Exception ex)
                {
                    Log("v2: fatal " + ex);
                    try { MessageBox.Show("DeepSeek Harness 出错：" + ex.Message, "DeepSeek Harness"); } catch { }
                }
                finally
                {
                    try { m.ReleaseMutex(); } catch { }
                }
            }
        }

        internal static void Log(string msg)
        {
            try
            {
                File.AppendAllText(LogPath,
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine,
                    Encoding.UTF8);
            }
            catch { }
        }

        // ---------- service state ----------

        static bool IsListening()
        {
            try
            {
                return System.Net.NetworkInformation.IPGlobalProperties
                    .GetIPGlobalProperties().GetActiveTcpListeners()
                    .Any(e => e.Port == Port);
            }
            catch { return false; }
        }

        static int StartDsh()
        {
            string cmdPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "System32", "cmd.exe");
            string log = Path.Combine(UserHome, ".dsh", "dsh-web.log");
            string args = "/c npx --yes @deepseek-ai/dsh web >> \"" + log + "\" 2>&1";
            return Native.StartNoWindow(cmdPath, args, UserHome);
        }

        static int FindListenerPid()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netstat.exe", "-ano")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    StandardOutputEncoding = Encoding.Default
                };
                using (Process p = Process.Start(psi))
                {
                    string outp = p.StandardOutput.ReadToEnd();
                    p.WaitForExit();
                    foreach (string raw in outp.Split('\n'))
                    {
                        string t = raw.Trim();
                        if (t.StartsWith("TCP", StringComparison.OrdinalIgnoreCase) &&
                            t.IndexOf(":" + Port, StringComparison.Ordinal) >= 0 &&
                            t.EndsWith("LISTENING", StringComparison.OrdinalIgnoreCase))
                        {
                            string[] parts = t.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            int pid;
                            if (parts.Length >= 5 && int.TryParse(parts[parts.Length - 1], out pid) && pid > 0)
                                return pid;
                        }
                    }
                }
            }
            catch (Exception ex) { Log("v2: netstat failed " + ex.Message); }
            return 0;
        }

        static Dictionary<int, int> GetParentMap()
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT ProcessId, ParentProcessId FROM Win32_Process"))
                {
                    foreach (ManagementObject obj in s.Get())
                    {
                        try { map[(int)(uint)obj["ProcessId"]] = (int)(uint)obj["ParentProcessId"]; }
                        catch { }
                    }
                }
            }
            catch { }
            return map;
        }

        static void KillTree(int root)
        {
            if (root <= 0) return;
            try
            {
                Dictionary<int, int> parents = GetParentMap();
                HashSet<int> victims = new HashSet<int>();
                Stack<int> stack = new Stack<int>();
                stack.Push(root);
                while (stack.Count > 0)
                {
                    int id = stack.Pop();
                    if (!victims.Add(id)) continue;
                    foreach (KeyValuePair<int, int> kv in parents)
                        if (kv.Value == id) stack.Push(kv.Key);
                }
                foreach (int id in victims)
                {
                    try { Process.GetProcessById(id).Kill(); }
                    catch { }
                }
            }
            catch (Exception ex) { Log("v2: kill error " + ex.Message); }
        }

        // ---------- open / focus the harness window ----------

        static string FindAppShortcut()
        {
            if (appShortcut != null) return appShortcut;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] roots =
            {
                Path.Combine(local, "Google", "Chrome", "User Data"),
                Path.Combine(local, "Microsoft", "Edge", "User Data")
            };
            foreach (string root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    string hit = Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories)
                        .FirstOrDefault(f => Path.GetFileName(f).IndexOf("DeepSeek Harness", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (hit != null) { appShortcut = hit; return hit; }
                }
                catch { }
            }
            return null;
        }

        static void OpenHarness()
        {
            try
            {
                IntPtr hwnd = Native.FindByTitle("DeepSeek Harness", Process.GetCurrentProcess().Id);
                if (Native.FocusWindow(hwnd))
                {
                    Log("v2: focused existing window");
                    return;
                }
            }
            catch (Exception ex) { Log("v2: find window failed " + ex.Message); }

            string lnk = FindAppShortcut();
            if (!string.IsNullOrEmpty(lnk))
            {
                try { Process.Start(lnk); Log("v2: launched installed app"); return; }
                catch (Exception ex) { Log("v2: app launch failed " + ex.Message); }
            }
            try { Process.Start(Url); Log("v2: opened url (fallback)"); }
            catch (Exception ex) { Log("v2: url open failed " + ex.Message); }
        }

        // ---------- splash ----------

        /// <summary>Returns 1 = ready, 0 = timeout, -1 = Node.js/npx missing.</summary>
        static int RunSplash()
        {
            bool alreadyUp = IsListening();
            if (alreadyUp) Log("v2: service already listening - adopting");
            else
            {
                if (!NpxAvailable())
                {
                    Log("v2: Node.js/npx not found - aborting");
                    return -1;
                }
                Log("v2: service not listening - starting DSH");
                startedPid = StartDsh();
                Log("v2: started DSH hidden, cmd pid " + startedPid);
            }

            bool ready = false;
            using (SplashForm splash = new SplashForm())
            {
                splash.Show();
                splash.SetStatus(alreadyUp ? "服务已就绪，正在打开页面..." : "正在后台启动服务，首次启动可能较慢...");
                long total = alreadyUp ? 900 : 120000;
                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < total)
                {
                    Application.DoEvents();
                    splash.SetProgress(Math.Min(90.0, sw.ElapsedMilliseconds * 90.0 / total));
                    if (IsListening()) { ready = true; break; }
                    Thread.Sleep(100);
                }
                if (!ready) ready = IsListening();

                if (ready)
                {
                    splash.SetStatus("启动完成，正在打开页面...");
                    double p = splash.GetProgress();
                    while (p < 100)
                    {
                        p = Math.Min(100, p + 3);
                        splash.SetProgress(p);
                        Application.DoEvents();
                        Thread.Sleep(40);
                    }
                    Application.DoEvents();
                    Thread.Sleep(350);
                    splash.Close();
                    OpenHarness();
                    Log("v2: service ready");
                }
                else
                {
                    splash.Close();
                    Log("v2: startup timed out");
                }
            }
            return ready ? 1 : 0;
        }

        // ---------- tray ----------

        static Icon LoadEmbeddedIcon()
        {
            try
            {
                byte[] buf = ReadEmbedded("DshTray.whale.ico");
                if (buf != null)
                {
                    using (MemoryStream ms = new MemoryStream(buf)) return new Icon(ms);
                }
            }
            catch { }
            try { return new Icon(IcoPath); } catch { return null; }
        }

        static void SetupTray()
        {
            // Invisible owner for the context menu: a 1x1 window parked far
            // offscreen. It is a NORMAL (non-layered) window so it CAN be
            // activated - that is what makes the dropdown dismiss on outside
            // clicks (zero-opacity windows break activation and dropdowns).
            ownerForm = new Form
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-32000, -32000),
                Size = new Size(1, 1)
            };
            ownerForm.Show();

            icon = new NotifyIcon
            {
                Icon = LoadEmbeddedIcon(),
                Text = "DeepSeek Harness",
                Visible = true
            };

            menu = new ContextMenuStrip { RenderMode = ToolStripRenderMode.System };
            ToolStripMenuItem exit = new ToolStripMenuItem("退出");
            exit.Click += delegate { ExitApp(); };
            menu.Items.Add(exit);
            IntPtr tmp = menu.Handle; // complete layout now, so the first right-click measures correctly
            menu.PerformLayout();
            Native.SetToolWindow(menu.Handle); // keep the dropdown out of the taskbar / Alt-Tab

            icon.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    try { menu.Close(); } catch { }
                    Log("v2: left-click");
                    OpenHarness();
                }
                else if (e.Button == MouseButtons.Right)
                {
                    Log("v2: right-click");
                    ShowTrayMenu();
                }
            };

            // Force-close the menu on clicks anywhere outside it (belt and braces):
            // 1) a global low-level mouse hook, 2) a 100ms key-state watchdog.
            InstallMenuCloseHook();
            menuWatch = new System.Windows.Forms.Timer { Interval = 100 };
            menuWatch.Tick += delegate
            {
                try
                {
                    if (menu != null && menu.Visible && !menu.IsDisposed)
                    {
                        bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0 ||
                                    (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
                        if (down && !menu.Bounds.Contains(Control.MousePosition))
                        {
                            Log("v2: menu closed by watchdog");
                            menu.Close();
                        }
                    }
                }
                catch { }
            };
            menuWatch.Start();

            Log("v2: tray resident");
        }

        /// <summary>WeChat-style: menu opens above the cursor, hugging its right side.
        /// The dropdown is owned by a 1x1 form parked at (-32000,-32000), which keeps
        /// it out of the taskbar and restores outside-click dismissal. Show(Control,
        /// Point) converts the point from the owner's client coordinates, so the
        /// owner's fixed offscreen offset is compensated here.</summary>
        static void ShowTrayMenu()
        {
            try
            {
                Size sz = menu.GetPreferredSize(Size.Empty);
                int w = Math.Max(sz.Width, TextRenderer.MeasureText("退出", menu.Font).Width + 30);
                int h = sz.Height > 0 ? sz.Height : 30;
                Point cur = Control.MousePosition;
                Screen scr = Screen.FromPoint(cur);
                int x = cur.X - w + 6;
                int y = cur.Y - h - 6;
                if (x < scr.WorkingArea.Left + 4) x = scr.WorkingArea.Left + 4;
                if (y < scr.WorkingArea.Top + 4) y = scr.WorkingArea.Top + 4;
                if (x + w > scr.WorkingArea.Right - 4) x = scr.WorkingArea.Right - w - 4;

                Log("v2: menu at " + x + "," + y + " cursor " + cur.X + "," + cur.Y + " size " + w + "x" + h);
                menu.Show(ownerForm, new Point(x + 32000, y + 32000));
                Native.SetToolWindow(menu.Handle); // re-apply in case the handle was recreated
            }
            catch (Exception ex) { Log("v2: menu error " + ex.Message); }
        }

        static void ExitApp()
        {
            Log("v2: exit requested");
            try
            {
                int lp = FindListenerPid();
                if (lp > 0) { Log("v2: killing listener tree " + lp); KillTree(lp); }
                else if (startedPid > 0) { Log("v2: killing started tree " + startedPid); KillTree(startedPid); }
            }
            catch (Exception ex) { Log("v2: exit error " + ex.Message); }
            try
            {
                // close the Harness browser/app windows as well
                Native.CloseWindowsByTitle("DeepSeek Harness", Process.GetCurrentProcess().Id);
                Log("v2: harness windows closed");
            }
            catch (Exception ex) { Log("v2: close windows error " + ex.Message); }
            try { icon.Visible = false; icon.Dispose(); } catch { }
            try { if (ownerForm != null && !ownerForm.IsDisposed) ownerForm.Dispose(); } catch { }
            try { if (menuWatch != null) { menuWatch.Stop(); menuWatch.Dispose(); } } catch { }
            try { if (mouseHook != IntPtr.Zero) { Native.UnhookWindowsHookEx(mouseHook); mouseHook = IntPtr.Zero; } } catch { }
            Log("v2: exiting");
            Application.Exit();
        }
    }

    /// <summary>Invisible form that hosts the message loop (never visible to the user).</summary>
    internal sealed class HiddenForm : Form
    {
        public HiddenForm()
        {
            ShowInTaskbar = false;
            Opacity = 0;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-32000, -32000);
            Size = new Size(1, 1);
        }
    }

    /// <summary>Modern flat card splash with a custom-painted DeepSeek-blue progress bar.</summary>
    internal sealed class SplashForm : Form
    {
        readonly Label status;
        readonly ProgressPanel bar;
        bool dragging;
        Point dragOff;

        public SplashForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(420, 128);
            Text = "DeepSeek Harness";

            PictureBox pic = new PictureBox
            {
                Size = new Size(40, 40),
                Location = new Point(24, 24),
                SizeMode = PictureBoxSizeMode.StretchImage,
                BackColor = Color.Transparent
            };
            // Use the embedded 256px whale render so the logo stays crisp at 40px
            // instead of looking like a blurry QR-code when stretched from the 32px icon frame.
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("DshTray.preview.png"))
                {
                    if (s != null) pic.Image = new Bitmap(s);
                }
            }
            catch { }
            if (pic.Image == null)
            {
                try { pic.Image = new Icon(Program.IcoPath).ToBitmap(); } catch { }
            }

            Label title = new Label
            {
                Text = "DeepSeek Harness",
                AutoSize = true,
                Location = new Point(84, 20),
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = ColorTranslator.FromHtml("#1F2329"),
                BackColor = Color.Transparent
            };

            status = new Label
            {
                Text = "正在检查服务状态...",
                AutoSize = true,
                Location = new Point(85, 50),
                Font = new Font("Segoe UI", 9F),
                ForeColor = ColorTranslator.FromHtml("#6B7280"),
                BackColor = Color.Transparent
            };

            bar = new ProgressPanel { Bounds = new Rectangle(24, 96, 372, 8) };

            Controls.AddRange(new Control[] { pic, title, status, bar });
            Region = RoundedRegion(ClientRectangle, 14);

            foreach (Control c in new Control[] { this, pic, title, status, bar })
            {
                c.MouseDown += OnDragDown;
                c.MouseMove += OnDragMove;
                c.MouseUp += OnDragUp;
            }
        }

        void OnDragDown(object s, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) { dragging = true; dragOff = e.Location; }
        }

        void OnDragMove(object s, MouseEventArgs e)
        {
            if (dragging) Location = new Point(Left + e.X - dragOff.X, Top + e.Y - dragOff.Y);
        }

        void OnDragUp(object s, MouseEventArgs e)
        {
            dragging = false;
        }

        public void SetStatus(string t) { status.Text = t; }
        public double GetProgress() { return bar.Value; }
        public void SetProgress(double p)
        {
            if (p < 0) p = 0;
            if (p > 100) p = 100;
            bar.Value = p;
            bar.Invalidate();
        }

        static Region RoundedRegion(Rectangle r, int rad)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                int d = rad * 2;
                path.AddArc(r.Left, r.Top, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return new Region(path);
            }
        }
    }

    /// <summary>Flat 8px rounded progress bar in DeepSeek style.</summary>
    internal sealed class ProgressPanel : Panel
    {
        public double Value;

        public ProgressPanel()
        {
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = Width, h = Height;
            int r = Math.Min(4, h / 2);

            using (GraphicsPath track = RoundRect(0, 0, w, h, r))
            using (SolidBrush tb = new SolidBrush(ColorTranslator.FromHtml("#EDEFF3")))
                g.FillPath(tb, track);

            int fw = (int)Math.Min(w, Math.Max(0, Value / 100.0 * w));
            if (fw >= 2 * r)
            {
                using (GraphicsPath fill = RoundRect(0, 0, fw, h, r))
                using (SolidBrush fb = new SolidBrush(ColorTranslator.FromHtml("#4D6BFE")))
                    g.FillPath(fb, fill);
            }
        }

        static GraphicsPath RoundRect(int x, int y, int w, int h, int r)
        {
            GraphicsPath path = new GraphicsPath();
            int d = r * 2;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
