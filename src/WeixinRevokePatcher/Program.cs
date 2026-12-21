using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WeixinRevokePatcher
{
    internal static class Program
    {
        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--cli")
            {
                AttachConsole(-1);
                try
                {
                    StreamWriter stdout = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
                    stdout.AutoFlush = true;
                    Console.SetOut(stdout);
                    Console.SetError(stdout);
                }
                catch { }
                return Cli.Run(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }

    internal static class Patcher
    {
        // RevokeMsgPatcher v2.2「防撤回」在 Weixin.dll 里的替换态/原态特征（-1 = 通配）
        private static readonly int[] RmpFangPatched =
            { 0x48, 0x29, 0x86, -1, -1, -1, -1, 0x4C, 0x89, 0xAD, 0x08, 0x02, 0x00, 0x00, 0x4C, 0x8D, 0x05 };
        private static readonly int[] RmpDuokaiPatchedA =
            { 129, 255, 183, 0, 0, 0, 144, 233 };
        private static readonly int[] RmpDuokaiPatchedB =
            { 137, 199, 185, 2, 0, 0, 0, 232, -1, -1, -1, -1, 129, 255, 183, 0, 0, 0, 144, 233 };

        // 微信 4.1.8.28 官方原版 Weixin.dll 的 SHA256（Weixin.dll.bak 若等于它，说明是干净原版备份）
        public const string Official41828Sha256 =
            "b5a1d6c278ce0dc35282f8f5e682eb121c6d400ea9e44a819d47210dab8396f1";

        private const string Supported41828 = "4.1.8.28";
        private const string Supported42111 = "4.2.1.11";
        private const int BetterWxTimeoutMs = 120000;
        private const int BetterWxKillWaitMs = 10000;
        private const int MaxCapturedOutput = 1024 * 1024;

        public static bool IsOfficial41828Backup(string dllPath)
        {
            string bak = dllPath + ".bak";
            try
            {
                return File.Exists(bak) &&
                    string.Equals(Sha256(bak), Official41828Sha256, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static bool IsSupportedVersion(string dllPath, out string version)
        {
            try { version = FileVersionInfo.GetVersionInfo(dllPath).FileVersion; }
            catch { version = ""; }
            return version == Supported41828 || version == Supported42111;
        }

        private static void RequireSupportedVersion(string dllPath)
        {
            string version;
            if (!IsSupportedVersion(dllPath, out version))
                throw new Exception("不支持的微信版本：" + (string.IsNullOrEmpty(version) ? "无法读取版本" : version) + "。仅允许 4.1.8.28 或 4.2.1.11，已拒绝写入。");
        }

        private static FileSnapshot CaptureFile(string path, string directory)
        {
            FileSnapshot snapshot = new FileSnapshot();
            snapshot.Source = path;
            snapshot.Existed = File.Exists(path);
            if (!snapshot.Existed) return snapshot;
            snapshot.Hash = Sha256(path);
            snapshot.Backup = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".bak");
            File.Copy(path, snapshot.Backup, true);
            if (Sha256(snapshot.Backup) != snapshot.Hash)
                throw new Exception("无法校验事务快照：" + Path.GetFileName(path));
            return snapshot;
        }

        private static InstallSnapshot CaptureSnapshot(string dllPath)
        {
            string directory = Path.Combine(Path.GetTempPath(), "WeixinRevokePatcher-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                InstallSnapshot snapshot = new InstallSnapshot();
                snapshot.Directory = directory;
                snapshot.Dll = CaptureFile(dllPath, directory);
                snapshot.BetterBak = CaptureFile(dllPath + ".bak", directory);
                snapshot.RmpBak = CaptureFile(dllPath + ".rmp.bak", directory);
                return snapshot;
            }
            catch
            {
                TryDeleteDirectory(directory);
                throw;
            }
        }

        private static void RestoreFile(FileSnapshot snapshot)
        {
            if (snapshot.Existed)
            {
                File.Copy(snapshot.Backup, snapshot.Source, true);
                if (Sha256(snapshot.Source) != snapshot.Hash)
                    throw new Exception("回滚后校验失败：" + Path.GetFileName(snapshot.Source));
            }
            else if (File.Exists(snapshot.Source))
            {
                File.Delete(snapshot.Source);
            }
        }

        private static void Rollback(InstallSnapshot snapshot)
        {
            RestoreFile(snapshot.RmpBak);
            RestoreFile(snapshot.BetterBak);
            RestoreFile(snapshot.Dll);
        }

        private static void TryDeleteDirectory(string directory)
        {
            try { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            catch { }
        }

        public class State
        {
            public string DllPath = "";
            public string Version = "";
            public bool RmpFang;
            public bool RmpDuokai;
            public bool BetterWxBackup;
            public bool BetterWxEnabled;
            public string Text = "";
        }

        private class FileSnapshot
        {
            public string Source;
            public string Backup;
            public bool Existed;
            public string Hash;
        }

        private class InstallSnapshot
        {
            public string Directory;
            public FileSnapshot Dll;
            public FileSnapshot BetterBak;
            public FileSnapshot RmpBak;
        }

        public static string FindBetterWx()
        {
            string exe = Path.Combine(Application.StartupPath, "betterwx.exe");
            if (File.Exists(exe)) return exe;
            return null;
        }

        public static string RegistryInstallRoot()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Tencent\Weixin"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("InstallPath");
                        if (v is string && Directory.Exists((string)v)) return (string)v;
                    }
                }
            }
            catch { }
            return null;
        }

        public static string[] DefaultRoots()
        {
            List<string> list = new List<string>();
            string reg = RegistryInstallRoot();
            if (reg != null) list.Add(reg);
            list.Add(@"C:\Program Files\Tencent\Weixin");
            list.Add(@"C:\Program Files (x86)\Tencent\Weixin");
            list.Add(@"D:\Weixin");
            return list.ToArray();
        }

        private static bool IsVersionDirName(string name)
        {
            string[] parts = name.Split('.');
            if (parts.Length != 4) return false;
            foreach (string p in parts)
            {
                int n;
                if (!int.TryParse(p, out n)) return false;
            }
            return true;
        }

        /// <summary>把用户给的路径（文件 / 版本目录 / 安装根目录）解析成 Weixin.dll 的完整路径</summary>
        public static string ResolveDll(string input)
        {
            if (!string.IsNullOrEmpty(input))
            {
                if (File.Exists(input)) return Path.GetFullPath(input);
                if (Directory.Exists(input))
                {
                    string direct = Path.Combine(input, "Weixin.dll");
                    if (File.Exists(direct)) return Path.GetFullPath(direct);
                    string best = null;
                    long bestVer = -1;
                    foreach (string d in Directory.GetDirectories(input))
                    {
                        string n = Path.GetFileName(d);
                        if (!IsVersionDirName(n)) continue;
                        string f = Path.Combine(d, "Weixin.dll");
                        if (!File.Exists(f)) continue;
                        string[] p = n.Split('.');
                        long v = long.Parse(p[0]) * 1000000000L + long.Parse(p[1]) * 1000000L + long.Parse(p[2]) * 1000L + long.Parse(p[3]);
                        if (v > bestVer) { bestVer = v; best = f; }
                    }
                    if (best != null) return Path.GetFullPath(best);
                }
                return null;
            }
            foreach (string root in DefaultRoots())
            {
                string r = ResolveDll(root);
                if (r != null) return r;
            }
            return null;
        }

        public static bool IsWeChatRunning()
        {
            return Process.GetProcessesByName("Weixin").Length > 0;
        }

        public static void KillWeChat()
        {
            foreach (Process p in Process.GetProcessesByName("Weixin"))
            {
                try { p.Kill(); } catch { }
            }
            foreach (Process p in Process.GetProcessesByName("WeChatAppEx"))
            {
                try { p.Kill(); } catch { }
            }
            System.Threading.Thread.Sleep(1500);
        }

        private static int FindIndex(byte[] data, int[] pattern)
        {
            int m = pattern.Length;
            int limit = data.Length - m;
            for (int i = 0; i <= limit; i++)
            {
                bool ok = true;
                for (int j = 0; j < m; j++)
                {
                    if (pattern[j] >= 0 && data[i + j] != (byte)pattern[j]) { ok = false; break; }
                }
                if (ok) return i;
            }
            return -1;
        }

        public static string Sha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] h = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static State Detect(string dllPath)
        {
            State s = new State();
            s.DllPath = dllPath;
            if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
            {
                s.Text = "找不到 Weixin.dll";
                return s;
            }
            try { s.Version = FileVersionInfo.GetVersionInfo(dllPath).FileVersion; }
            catch { s.Version = "?"; }

            byte[] data = File.ReadAllBytes(dllPath);
            s.RmpFang = FindIndex(data, RmpFangPatched) >= 0;
            s.RmpDuokai = FindIndex(data, RmpDuokaiPatchedA) >= 0 || FindIndex(data, RmpDuokaiPatchedB) >= 0;
            s.BetterWxBackup = File.Exists(dllPath + ".bak");
            s.BetterWxEnabled = Contains(data, "已阻止 ") && s.BetterWxBackup;

            if (s.RmpFang || s.RmpDuokai)
            {
                string what = "";
                if (s.RmpFang) what += "防撤回 ";
                if (s.RmpDuokai) what += "多开";
                s.Text = "检测到 RevokeMsgPatcher 旧补丁（" + what.Trim() + "）";
            }
            else if (s.BetterWxEnabled)
            {
                s.Text = "已安装（防撤回：已启用，提示原位）";
            }
            else if (s.BetterWxBackup)
            {
                s.Text = "未启用（存在 BetterWX 备份）";
            }
            else
            {
                s.Text = "未安装";
            }
            return s;
        }

        private static bool Contains(byte[] data, string text)
        {
            byte[] pat = Encoding.UTF8.GetBytes(text);
            int m = pat.Length;
            for (int i = 0; i <= data.Length - m; i++)
            {
                if (data[i] != pat[0]) continue;
                bool ok = true;
                for (int j = 1; j < m; j++) { if (data[i + j] != pat[j]) { ok = false; break; } }
                if (ok) return true;
            }
            return false;
        }

        public class RunResult
        {
            public int ExitCode;
            public string Output = "";
            public bool TimedOut;
            public bool CouldNotConfirmExit;
        }

        public static RunResult RunBetterWx(string arguments)
        {
            string exe = FindBetterWx();
            if (exe == null) throw new Exception("同目录下找不到 betterwx.exe（请把它和本程序放在一起）");
            ProcessStartInfo psi = new ProcessStartInfo(exe, arguments);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            psi.WorkingDirectory = Path.GetDirectoryName(exe);
            RunResult r = new RunResult();
            using (Process p = Process.Start(psi))
            {
                StringBuilder output = new StringBuilder();
                Thread stdout = new Thread(delegate() { ReadOutput(p.StandardOutput, output); });
                Thread stderr = new Thread(delegate() { ReadOutput(p.StandardError, output); });
                stdout.IsBackground = true;
                stderr.IsBackground = true;
                stdout.Start();
                stderr.Start();
                if (!p.WaitForExit(BetterWxTimeoutMs))
                {
                    r.TimedOut = true;
                    try { p.Kill(); } catch { }
                    if (!p.WaitForExit(BetterWxKillWaitMs)) r.CouldNotConfirmExit = true;
                }
                stdout.Join(5000);
                stderr.Join(5000);
                if (stdout.IsAlive || stderr.IsAlive) r.CouldNotConfirmExit = true;
                if (!r.CouldNotConfirmExit && p.HasExited) r.ExitCode = p.ExitCode;
                else r.ExitCode = -1;
                r.Output = output.ToString().Trim();
            }
            return r;
        }

        private static void ReadOutput(StreamReader reader, StringBuilder output)
        {
            char[] buffer = new char[4096];
            int count;
            while ((count = reader.Read(buffer, 0, buffer.Length)) > 0)
            {
                lock (output)
                {
                    if (output.Length < MaxCapturedOutput)
                    {
                        int take = Math.Min(count, MaxCapturedOutput - output.Length);
                        output.Append(buffer, 0, take);
                    }
                }
            }
        }

        /// <summary>撤销 RevokeMsgPatcher 的字节修改，返回改了什么</summary>
        private static string RevertRmp(byte[] data)
        {
            string done = "";
            int i = FindIndex(data, RmpFangPatched);
            if (i >= 0) { data[i + 1] = 0x89; done += "防撤回 "; }
            int j = FindIndex(data, RmpDuokaiPatchedB);
            if (j >= 0) { data[j + 18] = 0x0F; data[j + 19] = 0x85; done += "多开 "; }
            else
            {
                int k = FindIndex(data, RmpDuokaiPatchedA);
                if (k >= 0) { data[k + 6] = 0x0F; data[k + 7] = 0x85; done += "多开 "; }
            }
            return done.Trim();
        }

        public static string Install(string dllPath, Action<string> log)
        {
            if (IsWeChatRunning()) throw new Exception("微信正在运行，请先退出微信再安装补丁。");
            RequireSupportedVersion(dllPath);
            InstallSnapshot snapshot = CaptureSnapshot(dllPath);
            try
            {
                if (IsOfficial41828Backup(dllPath) && !string.Equals(Sha256(dllPath), Official41828Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    File.Copy(dllPath + ".bak", dllPath, true);
                    log("检测到 4.1.8.28 官方原版备份，已恢复干净基线。");
                }

                byte[] data = File.ReadAllBytes(dllPath);
                string reverted = RevertRmp(data);
                if (reverted.Length > 0)
                {
                    string rmpBak = dllPath + ".rmp.bak";
                    if (!File.Exists(rmpBak)) File.Copy(dllPath, rmpBak, true);
                    File.WriteAllBytes(dllPath, data);
                    log("已撤销 RevokeMsgPatcher 旧补丁：" + reverted + "（原文件备份为 " + Path.GetFileName(rmpBak) + "）");
                }

                RunResult r = RunBetterWx("enable revoke \"" + dllPath + "\"");
                if (r.TimedOut || r.CouldNotConfirmExit)
                    throw new Exception("安装过程超时或无法确认子进程已退出，已停止写入。" + r.Output);
                log(r.Output);
                if (r.ExitCode != 0) throw new Exception("安装失败：" + r.Output);
                State s = Detect(dllPath);
                if (!s.BetterWxEnabled) throw new Exception("命令结束但未确认防撤回已启用。");
                TryDeleteDirectory(snapshot.Directory);
                return s.Text;
            }
            catch (Exception error)
            {
                try
                {
                    Rollback(snapshot);
                    log("安装失败，回滚成功：" + error.Message);
                }
                catch (Exception rollbackError)
                {
                    throw new Exception("安装失败，回滚失败：" + rollbackError.Message + "；事务快照保留在 " + snapshot.Directory + "。原错误：" + error.Message);
                }
                TryDeleteDirectory(snapshot.Directory);
                throw;
            }
        }

        public static string Restore(string dllPath, Action<string> log)
        {
            if (IsWeChatRunning()) throw new Exception("微信正在运行，请先退出微信再还原。");
            RequireSupportedVersion(dllPath);
            InstallSnapshot snapshot = CaptureSnapshot(dllPath);
            try
            {
                RunResult r = RunBetterWx("restore \"" + dllPath + "\"");
                if (r.TimedOut || r.CouldNotConfirmExit)
                    throw new Exception("还原过程超时或无法确认子进程已退出。" + r.Output);
                log(r.Output);
                if (r.ExitCode != 0) throw new Exception("还原失败：" + r.Output);
                State state = Detect(dllPath);
                if (!state.BetterWxBackup) throw new Exception("还原命令结束，但未确认备份仍存在。");
                TryDeleteDirectory(snapshot.Directory);
                return state.Text;
            }
            catch (Exception error)
            {
                try
                {
                    Rollback(snapshot);
                    log("还原失败，回滚成功：" + error.Message);
                }
                catch (Exception rollbackError)
                {
                    throw new Exception("还原失败，回滚失败：" + rollbackError.Message + "；事务快照保留在 " + snapshot.Directory + "。原错误：" + error.Message);
                }
                TryDeleteDirectory(snapshot.Directory);
                throw;
            }
        }
    }

    internal static class Cli
    {
        public static int Run(string[] args)
        {
            try
            {
                string cmd = args.Length > 1 ? args[1] : "status";
                string path = args.Length > 2 ? args[2] : null;
                string dll = Patcher.ResolveDll(path);
                if (dll == null) { Console.WriteLine("找不到 Weixin.dll，请传入路径"); return 2; }
                Console.WriteLine("目标：" + dll);
                if (cmd == "status" || cmd == "detect")
                {
                    Patcher.State s = Patcher.Detect(dll);
                    Console.WriteLine("版本：" + s.Version);
                    Console.WriteLine("状态：" + s.Text);
                    return 0;
                }
                if (cmd == "install")
                {
                    string text = Patcher.Install(dll, delegate(string line) { Console.WriteLine(line); });
                    Console.WriteLine("状态：" + text);
                    return 0;
                }
                if (cmd == "restore")
                {
                    string text = Patcher.Restore(dll, delegate(string line) { Console.WriteLine(line); });
                    Console.WriteLine("状态：" + text);
                    return 0;
                }
                Console.WriteLine("未知命令：" + cmd + "（可用：status / install / restore）");
                return 2;
            }
            catch (Exception ex)
            {
                Console.WriteLine("错误：" + ex.Message);
                return 1;
            }
        }
    }

    internal class MainForm : Form
    {
        private TextBox pathBox;
        private Label verLabel;
        private Label stateLabel;
        private TextBox logBox;
        private Button installBtn;
        private Button restoreBtn;
        private Button browseBtn;

        public MainForm()
        {
            Text = "微信防撤回补丁（撤回提示原位版） v1.2";
            ClientSize = new Size(600, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);

            Label l1 = new Label();
            l1.Text = "选择应用：";
            l1.Location = new Point(14, 16);
            l1.AutoSize = true;
            Controls.Add(l1);

            RadioButton rb = new RadioButton();
            rb.Text = "微信 4.0（Weixin.dll）";
            rb.Location = new Point(100, 14);
            rb.AutoSize = true;
            rb.Checked = true;
            Controls.Add(rb);

            Label l2 = new Label();
            l2.Text = "应用路径：";
            l2.Location = new Point(14, 52);
            l2.AutoSize = true;
            Controls.Add(l2);

            pathBox = new TextBox();
            pathBox.Location = new Point(100, 48);
            pathBox.Width = 400;
            Controls.Add(pathBox);

            browseBtn = new Button();
            browseBtn.Text = "…";
            browseBtn.Location = new Point(506, 46);
            browseBtn.Size = new Size(34, 26);
            browseBtn.Click += delegate { Browse(); };
            Controls.Add(browseBtn);

            Label l3 = new Label();
            l3.Text = "当前版本：";
            l3.Location = new Point(14, 88);
            l3.AutoSize = true;
            Controls.Add(l3);

            verLabel = new Label();
            verLabel.Location = new Point(100, 88);
            verLabel.AutoSize = true;
            verLabel.Text = "-";
            Controls.Add(verLabel);

            Label l4 = new Label();
            l4.Text = "补丁状态：";
            l4.Location = new Point(14, 118);
            l4.AutoSize = true;
            Controls.Add(l4);

            stateLabel = new Label();
            stateLabel.Location = new Point(100, 118);
            stateLabel.AutoSize = true;
            stateLabel.Text = "-";
            Controls.Add(stateLabel);

            installBtn = new Button();
            installBtn.Text = "安装补丁";
            installBtn.Location = new Point(356, 150);
            installBtn.Size = new Size(100, 32);
            installBtn.Click += delegate { DoInstall(); };
            Controls.Add(installBtn);

            restoreBtn = new Button();
            restoreBtn.Text = "备份还原";
            restoreBtn.Location = new Point(462, 150);
            restoreBtn.Size = new Size(80, 32);
            restoreBtn.Click += delegate { DoRestore(); };
            Controls.Add(restoreBtn);

            logBox = new TextBox();
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.ScrollBars = ScrollBars.Vertical;
            logBox.Location = new Point(14, 196);
            logBox.Size = new Size(572, 92);
            Controls.Add(logBox);

            LinkLabel link = new LinkLabel();
            link.Text = "BetterWX 项目（github.com/zetaloop/BetterWX）";
            link.Location = new Point(14, 298);
            link.AutoSize = true;
            link.Click += delegate
            {
                try { Process.Start("https://github.com/zetaloop/BetterWX"); } catch { }
            };
            Controls.Add(link);

            Label tip = new Label();
            tip.Text = "本工具 = 撤销 RevokeMsgPatcher 旧补丁 + 调用同目录 betterwx.exe 的「防撤回」（提示紧跟被撤回消息）";
            tip.Location = new Point(250, 298);
            tip.AutoSize = true;
            tip.ForeColor = Color.Gray;
            Controls.Add(tip);

            Load += delegate { AutoDetect(); };
        }

        private void Log(string line)
        {
            if (line == null) return;
            logBox.AppendText(line + Environment.NewLine);
        }

        private void AutoDetect()
        {
            string dll = Patcher.ResolveDll(null);
            if (dll == null)
            {
                Log("未自动找到微信目录，请手动选择 Weixin.dll");
                return;
            }
            pathBox.Text = dll;
            RefreshState();
        }

        private void RefreshState()
        {
            string dll = Patcher.ResolveDll(pathBox.Text.Trim());
            if (dll == null)
            {
                verLabel.Text = "-";
                stateLabel.Text = "找不到 Weixin.dll";
                return;
            }
            Patcher.State s = Patcher.Detect(dll);
            verLabel.Text = s.Version;
            stateLabel.Text = s.Text;
            installBtn.Enabled = true;
            restoreBtn.Enabled = s.BetterWxBackup || File.Exists(dll + ".rmp.bak");
        }

        private void Browse()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "Weixin.dll|Weixin.dll|所有文件|*.*";
                dlg.Title = "选择微信安装目录里的 Weixin.dll（版本号目录下）";
                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    pathBox.Text = dlg.FileName;
                    RefreshState();
                }
            }
        }

        private bool EnsureWeChatClosed()
        {
            if (!Patcher.IsWeChatRunning()) return true;
            DialogResult r = MessageBox.Show(this,
                "检测到微信正在运行。\n安装/还原补丁需要先退出微信，是否立即关闭微信并继续？",
                "微信正在运行", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (r != DialogResult.Yes) return false;
            Patcher.KillWeChat();
            return !Patcher.IsWeChatRunning();
        }

        private void DoInstall()
        {
            string dll = Patcher.ResolveDll(pathBox.Text.Trim());
            if (dll == null) { MessageBox.Show(this, "找不到 Weixin.dll，请先选择正确的路径。", "提示"); return; }
            if (Patcher.FindBetterWx() == null) { MessageBox.Show(this, "同目录下找不到 betterwx.exe，请把它和本程序放在同一个文件夹。", "提示"); return; }
            if (!EnsureWeChatClosed()) return;
            installBtn.Enabled = false;
            restoreBtn.Enabled = false;
            try
            {
                string text = Patcher.Install(dll, delegate(string line) { Log(line); });
                RefreshState();
                Log("完成：" + text);
                MessageBox.Show(this, "补丁已安装。\n\n" + text + "\n\n重新打开微信即可（请让对方撤回一条消息试试效果）。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
                MessageBox.Show(this, ex.Message, "失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshState();
            }
        }

        private void DoRestore()
        {
            string dll = Patcher.ResolveDll(pathBox.Text.Trim());
            if (dll == null) { MessageBox.Show(this, "找不到 Weixin.dll，请先选择正确的路径。", "提示"); return; }
            if (Patcher.FindBetterWx() == null) { MessageBox.Show(this, "同目录下找不到 betterwx.exe，请把它和本程序放在同一个文件夹。", "提示"); return; }
            if (!EnsureWeChatClosed()) return;
            installBtn.Enabled = false;
            restoreBtn.Enabled = false;
            try
            {
                string text = Patcher.Restore(dll, delegate(string line) { Log(line); });
                string rmpBak = dll + ".rmp.bak";
                if (File.Exists(rmpBak))
                {
                    DialogResult r = MessageBox.Show(this,
                        "检测到安装前的 RevokeMsgPatcher 旧补丁备份（Weixin.dll.rmp.bak）。\n是否一并恢复到那个旧补丁状态？\n\n选「否」= 保持为无补丁原版。",
                        "是否恢复旧补丁", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r == DialogResult.Yes)
                    {
                        File.Copy(rmpBak, dll, true);
                        Log("已恢复 RevokeMsgPatcher 旧补丁状态");
                    }
                }
                RefreshState();
                Log("完成：" + stateLabel.Text);
                MessageBox.Show(this, "已还原。\n\n" + stateLabel.Text, "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log("错误：" + ex.Message);
                MessageBox.Show(this, ex.Message, "失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                RefreshState();
            }
        }
    }
}
