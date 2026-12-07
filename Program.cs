using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GitHubBreak
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }

    public static class NetTool
    {
        public static string[] ProbeOrder(string domain)
        {
            Dictionary<string, string[]> map = new Dictionary<string, string[]>();
            map["github.com"] = new string[] { "140.82.112.3", "140.82.113.3", "140.82.114.3", "140.82.121.3", "140.82.112.4", "140.82.113.4" };
            map["api.github.com"] = new string[] { "140.82.112.5", "140.82.112.6", "140.82.113.6", "140.82.114.6" };
            map["codeload.github.com"] = new string[] { "140.82.112.10", "140.82.113.10", "140.82.114.10" };
            map["gist.github.com"] = new string[] { "140.82.112.3", "140.82.113.3" };
            map["raw.githubusercontent.com"] = new string[] { "185.199.108.133", "185.199.109.133", "185.199.110.133" };
            map["objects.githubusercontent.com"] = new string[] { "185.199.108.133", "185.199.109.133", "185.199.110.133" };
            map["avatars.githubusercontent.com"] = new string[] { "185.199.108.133", "185.199.109.133", "185.199.110.133" };
            map["camo.githubusercontent.com"] = new string[] { "185.199.108.133", "185.199.109.133" };
            map["github.io"] = new string[] { "185.199.108.153", "185.199.109.153", "185.199.110.153", "185.199.111.153" };
            if (map.ContainsKey(domain)) return map[domain];
            return new string[0];
        }

        public static List<string> AllDomains()
        {
            List<string> l = new List<string>();
            l.Add("github.com"); l.Add("api.github.com"); l.Add("codeload.github.com");
            l.Add("gist.github.com"); l.Add("raw.githubusercontent.com");
            l.Add("objects.githubusercontent.com"); l.Add("avatars.githubusercontent.com");
            l.Add("camo.githubusercontent.com"); l.Add("github.io");
            return l;
        }

        public static string ProbeIp(string ip, out int ms)
        {
            ms = -1;
            try
            {
                TcpClient c = new TcpClient();
                Stopwatch sw = Stopwatch.StartNew();
                IAsyncResult ar = c.BeginConnect(ip, 443, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(2500, false);
                if (ok && c.Connected)
                {
                    sw.Stop(); ms = (int)sw.ElapsedMilliseconds;
                    c.EndConnect(ar); c.Close(); return ip;
                }
                c.Close();
            }
            catch { }
            return null;
        }

        public static string BestIp(string domain, out int ms)
        {
            ms = -1; string best = null; int bestMs = int.MaxValue;
            foreach (string ip in ProbeOrder(domain))
            {
                int m; string r = ProbeIp(ip, out m);
                if (r != null && m < bestMs) { best = r; bestMs = m; }
            }
            ms = bestMs == int.MaxValue ? -1 : bestMs;
            return best;
        }

        // 返回按延迟从小到大排好的可用 IP 队列
        public static List<string> ProbeRanked(string domain)
        {
            var res = new List<KeyValuePair<string, int>>();
            foreach (string ip in ProbeOrder(domain))
            {
                int ms;
                if (ProbeIp(ip, out ms) != null) res.Add(new KeyValuePair<string, int>(ip, ms));
            }
            res.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b) { return a.Value.CompareTo(b.Value); });
            var l = new List<string>();
            foreach (var x in res) l.Add(x.Key);
            return l;
        }

        // 真实 HTTPS 访问测试（走系统解析，即已写入的 hosts）
        public static bool TestHttps(string url, int timeoutMs, out string detail)
        {
            detail = "";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                req.ReadWriteTimeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    detail = ((int)resp.StatusCode) + " " + resp.StatusCode;
                    try { resp.GetResponseStream().Close(); } catch { }
                    return true;
                }
            }
            catch (WebException we)
            {
                HttpWebResponse r = we.Response as HttpWebResponse;
                if (r != null)
                {
                    detail = ((int)r.StatusCode) + " " + r.StatusCode;
                    try { r.Close(); } catch { }
                    return true; // 有 HTTP 响应就算网络已通
                }
                detail = we.InnerException != null ? we.InnerException.Message : we.Message;
                return false;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }

        public static bool PortAlive(string host, int port)
        {
            try
            {
                TcpClient c = new TcpClient();
                IAsyncResult ar = c.BeginConnect(host, port, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(3000, false) && c.Connected;
                c.Close(); return ok;
            }
            catch { return false; }
        }

        public static bool IsAdmin()
        {
            WindowsPrincipal p = new WindowsPrincipal(WindowsIdentity.GetCurrent());
            return p.IsInRole(WindowsBuiltInRole.Administrator);
        }

        public static string HostsPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers\\etc\\hosts"); }
        }

        public const string BeginMark = "# >>> GitHub Break Tool >>>";
        public const string EndMark = "# <<< GitHub Break Tool <<<";

        public static Dictionary<string, string> ReadBlock()
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            try
            {
                bool inBlock = false;
                foreach (string ln in File.ReadAllLines(HostsPath))
                {
                    string t = ln.Trim();
                    if (t == BeginMark) { inBlock = true; continue; }
                    if (t == EndMark) break;
                    if (!inBlock || t.StartsWith("#") || t.Length == 0) continue;
                    string[] sp = t.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (sp.Length >= 2) d[sp[1]] = sp[0];
                }
            }
            catch { }
            return d;
        }

        public static void RemoveBlock()
        {
            List<string> outLines = new List<string>();
            bool skip = false;
            foreach (string ln in File.ReadAllLines(HostsPath))
            {
                string t = ln.Trim();
                if (t == BeginMark) { skip = true; continue; }
                if (t == EndMark) { skip = false; continue; }
                if (!skip) outLines.Add(ln);
            }
            File.WriteAllLines(HostsPath, outLines.ToArray(), Encoding.UTF8);
        }

        public static void WriteBlock(Dictionary<string, string> mapping)
        {
            RemoveBlock();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(BeginMark);
            foreach (KeyValuePair<string, string> kv in mapping) sb.AppendLine(kv.Value + "  " + kv.Key);
            sb.AppendLine(EndMark);
            File.AppendAllText(HostsPath, sb.ToString(), Encoding.UTF8);
        }

        public static void FlushDns()
        {
            try
            {
                Process p = new Process();
                p.StartInfo.FileName = "ipconfig.exe";
                p.StartInfo.Arguments = "/flushdns";
                p.StartInfo.UseShellExecute = false;
                p.StartInfo.CreateNoWindow = true;
                p.Start(); p.WaitForExit(5000);
            }
            catch { }
        }

        // 常见本地代理端口（Clash / V2Ray / 其他）
        public static int[] CommonProxyPorts()
        {
            return new int[] { 7890, 7897, 7891, 7892, 7893, 10809, 10808, 1080, 2080, 8889, 10810, 20171 };
        }

        public static bool PortOpen(string host, int port)
        {
            try
            {
                TcpClient c = new TcpClient();
                IAsyncResult ar = c.BeginConnect(host, port, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(1000, false) && c.Connected;
                c.Close(); return ok;
            }
            catch { return false; }
        }

        // 读取系统 WinINET 代理，返回 "127.0.0.1:7890" 或 null
        public static string ReadSystemProxy()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (k == null) return null;
                    int en = Convert.ToInt32(k.GetValue("ProxyEnable", 0));
                    if (en != 1) return null;
                    string s = (string)k.GetValue("ProxyServer", "") as string;
                    if (string.IsNullOrWhiteSpace(s)) return null;
                    // 形如 http=127.0.0.1:7890;https=127.0.0.1:7890 或 127.0.0.1:7890
                    string pick = s;
                    int eq = s.IndexOf("https=", StringComparison.OrdinalIgnoreCase);
                    if (eq >= 0) pick = s.Substring(eq + 6);
                    else
                    {
                        eq = s.IndexOf("http=", StringComparison.OrdinalIgnoreCase);
                        if (eq >= 0) pick = s.Substring(eq + 5);
                    }
                    int semi = pick.IndexOf(';');
                    if (semi >= 0) pick = pick.Substring(0, semi);
                    return pick.Trim();
                }
            }
            catch { return null; }
        }

        // 经 HTTP 代理访问测试
        public static bool TestViaProxy(string url, string proxyHost, int proxyPort, int timeoutMs, out string detail)
        {
            detail = "";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Proxy = new WebProxy("http://" + proxyHost + ":" + proxyPort);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
                req.ReadWriteTimeout = timeoutMs;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    detail = ((int)resp.StatusCode) + " " + resp.StatusCode;
                    try { resp.GetResponseStream().Close(); } catch { }
                    return true;
                }
            }
            catch (WebException we)
            {
                HttpWebResponse r = we.Response as HttpWebResponse;
                if (r != null)
                {
                    detail = ((int)r.StatusCode) + " " + r.StatusCode;
                    try { r.Close(); } catch { }
                    return true;
                }
                detail = we.InnerException != null ? we.InnerException.Message : we.Message;
                return false;
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }
    }

    public static class Theme
    {
        public static bool Dark;
        public static Color Bg, Panel, Control, Text, Sub, Accent, Border, LogBg, White;

        public static void Load()
        {
            try
            {
                string f = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "theme.ini");
                if (File.Exists(f)) Dark = File.ReadAllText(f).Trim().ToLower() == "dark";
            }
            catch { }
            ApplyColors();
        }

        public static void Save()
        {
            try { File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "theme.ini"), Dark ? "dark" : "light"); }
            catch { }
        }

        public static void ApplyColors()
        {
            White = Color.White;
            if (Dark)
            {
                Bg = Color.FromArgb(30, 31, 34); Panel = Color.FromArgb(42, 44, 48); Control = Color.FromArgb(38, 40, 44);
                Text = Color.FromArgb(229, 230, 235); Sub = Color.FromArgb(156, 160, 168);
                Accent = Color.FromArgb(76, 141, 255); Border = Color.FromArgb(58, 61, 66); LogBg = Color.FromArgb(23, 24, 26);
            }
            else
            {
                Bg = Color.FromArgb(245, 246, 248); Panel = Color.FromArgb(255, 255, 255); Control = Color.FromArgb(255, 255, 255);
                Text = Color.FromArgb(31, 35, 41); Sub = Color.FromArgb(100, 106, 115);
                Accent = Color.FromArgb(37, 99, 235); Border = Color.FromArgb(220, 223, 229); LogBg = Color.FromArgb(255, 255, 255);
            }
        }
    }

    public static class ProgramFont
    {
        public static Font Base = new Font("Microsoft YaHei UI", 10.5F);
        public static Font Title = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold);
        public static Font Log = new Font("Consolas", 10F);
    }

    public class Form1 : Form
    {
        Panel panelHosts, panelMirror, panelGmail;
        Button btnSegHosts, btnSegMirror, btnSegGmail, btnTheme, btnAbout;
        TextBox logHosts;
        Button btnFix, btnRestore;
        Label stateLabel;
        TextBox inputUrl, outUrl;
        Button btnConvert, btnOpen;
        Label mirrorLabel;
        Button btnCheckGmail, btnOpenGmail;
        Label gmailStateLabel;
        TextBox gmailLog;

        bool busy;
        string activePanel = "hosts";

        static readonly string[] Mirrors = new string[] {
            "https://gh-proxy.com/", "https://ghfast.top/", "https://ghproxy.net/"
        };

        public Form1()
        {
            Theme.Load();
            Text = "GitHub / Gmail 通道工具";
            Width = 700; Height = 560;
            StartPosition = FormStartPosition.CenterScreen;
            Font = ProgramFont.Base;
            MinimumSize = new Size(640, 500);
            BackColor = Theme.Bg; ForeColor = Theme.Text;

            BuildTopBar();
            BuildSegBar();
            BuildHostsPanel();
            BuildMirrorPanel();
            BuildGmailPanel();

            SwitchPanel("hosts");
            ApplyTheme(this);
            StyleButton(btnFix, true); StyleButton(btnRestore, false);
            StyleButton(btnConvert, true); StyleButton(btnOpen, false);
            StyleButton(btnCheckGmail, true); StyleButton(btnOpenGmail, false);
            StyleButton(btnTheme, false); StyleButton(btnAbout, false);
            SwitchPanel(activePanel);

            Load += delegate
            {
                Thread t = new Thread((ThreadStart)delegate { CheckMirrors(); });
                t.IsBackground = true; t.Start();
            };
        }

        void BuildTopBar()
        {
            bar = new Panel();
            bar.Location = new Point(0, 0); bar.Size = new Size(ClientSize.Width, 46);
            bar.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            bar.BackColor = Theme.Bg;
            Controls.Add(bar);

            Label title = new Label();
            title.Text = "GitHub / Gmail 通道";
            title.Font = ProgramFont.Title; title.AutoSize = true;
            title.Location = new Point(16, 12); title.BackColor = Color.Transparent; title.ForeColor = Theme.Text;
            bar.Controls.Add(title);

            btnAbout = new Button();
            btnAbout.Width = 96; btnAbout.Height = 30;
            btnAbout.Location = new Point(bar.Width - 228, 8);
            btnAbout.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnAbout.UseVisualStyleBackColor = false; btnAbout.FlatStyle = FlatStyle.Flat;
            btnAbout.Text = "关于";
            btnAbout.Click += delegate
            {
                MessageBox.Show(
                    "GitHub / Gmail 通道工具  v1.2\r\n\r\n" +
                    "① 直连修复：后台测速优选 IP 写入 hosts，写完自动真实访问测试，不通就自动换 IP 重试，直到打通。\r\n" +
                    "② 下载加速：粘贴 GitHub 链接，自动套上当前可用镜像前缀并复制。\r\n" +
                    "③ Gmail 通道：检测本机直连与已有代理能否访问 Gmail，给出诊断结论。\r\n\r\n" +
                    "说明：GitHub 多为 DNS 污染，可改 hosts 直连；Gmail 在网络层被封锁，改 hosts 无效，必须经过可用代理。\r\n\r\n" +
                    "右上角可切换 暗色 / 浅色 主题，选择自动记忆。\r\n" +
                    "源码 Program.cs 与使用说明见程序所在目录。",
                    "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
            };
            bar.Controls.Add(btnAbout);

            btnTheme = new Button();
            btnTheme.Width = 104; btnTheme.Height = 30;
            btnTheme.Location = new Point(bar.Width - 120, 8);
            btnTheme.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnTheme.UseVisualStyleBackColor = false; btnTheme.FlatStyle = FlatStyle.Flat;
            btnTheme.Text = Theme.Dark ? "☀ 浅色" : "🌙 暗色";
            btnTheme.Click += delegate
            {
                Theme.Dark = !Theme.Dark; Theme.ApplyColors(); Theme.Save();
                BackColor = Theme.Bg;
                ApplyTheme(this);
                StyleButton(btnFix, true); StyleButton(btnRestore, false);
                StyleButton(btnConvert, true); StyleButton(btnOpen, false);
                StyleButton(btnCheckGmail, true); StyleButton(btnOpenGmail, false);
                StyleButton(btnTheme, false); StyleButton(btnAbout, false);
                SwitchPanel(activePanel);
                btnTheme.Text = Theme.Dark ? "☀ 浅色" : "🌙 暗色";
            };
            bar.Controls.Add(btnTheme);
        }

        Panel bar;

        void BuildSegBar()
        {
            seg = new Panel();
            seg.Location = new Point(0, 46); seg.Size = new Size(ClientSize.Width, 44);
            seg.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            seg.BackColor = Theme.Bg;
            Controls.Add(seg);

            btnSegHosts = MakeSeg("直连修复", 16);
            btnSegMirror = MakeSeg("下载加速", 140);
            btnSegGmail = MakeSeg("Gmail 通道", 264);
            btnSegHosts.Click += delegate { SwitchPanel("hosts"); };
            btnSegMirror.Click += delegate { SwitchPanel("mirror"); };
            btnSegGmail.Click += delegate { SwitchPanel("gmail"); };
            seg.Controls.Add(btnSegHosts); seg.Controls.Add(btnSegMirror); seg.Controls.Add(btnSegGmail);
        }

        Panel seg;

        Button MakeSeg(string text, int x)
        {
            Button b = new Button();
            b.Text = text; b.Width = 116; b.Height = 32; b.Location = new Point(x, 6);
            b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false;
            b.Cursor = Cursors.Hand; b.Font = ProgramFont.Base;
            return b;
        }

        void BuildHostsPanel()
        {
            panelHosts = new Panel();
            panelHosts.Bounds = new Rectangle(0, 90, ClientSize.Width, ClientSize.Height - 90);
            panelHosts.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelHosts.BackColor = Theme.Bg;
            Controls.Add(panelHosts);

            btnFix = MakePrimary("测速并修复直连", 12, 14, 160, 36);
            btnRestore = MakeSecondary("还原 hosts", 182, 14, 116, 36);
            panelHosts.Controls.Add(btnFix); panelHosts.Controls.Add(btnRestore);

            stateLabel = new Label();
            stateLabel.Tag = "sub"; stateLabel.AutoSize = true;
            stateLabel.Location = new Point(12, 58); stateLabel.BackColor = Color.Transparent;
            panelHosts.Controls.Add(stateLabel);

            logHosts = new TextBox();
            logHosts.Multiline = true; logHosts.ScrollBars = ScrollBars.Vertical;
            logHosts.Location = new Point(12, 86); logHosts.Width = 640; logHosts.Height = 386;
            logHosts.ReadOnly = true; logHosts.Font = ProgramFont.Log;
            logHosts.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelHosts.Controls.Add(logHosts);

            btnFix.Click += delegate { FixHosts(); };
            btnRestore.Click += delegate { RestoreHosts(); };
            SetState("就绪：点“测速并修复直连”，自动优选 IP 写入 hosts 并实测打通。");
        }

        void BuildMirrorPanel()
        {
            panelMirror = new Panel();
            panelMirror.Bounds = new Rectangle(0, 90, ClientSize.Width, ClientSize.Height - 90);
            panelMirror.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelMirror.BackColor = Theme.Bg;
            Controls.Add(panelMirror);

            Label tip = new Label();
            tip.Tag = "sub"; tip.Text = "粘贴 GitHub 链接（仓库 / raw 文件 / Release 下载 / clone 地址）：";
            tip.Location = new Point(12, 12); tip.AutoSize = true; tip.BackColor = Color.Transparent;
            panelMirror.Controls.Add(tip);

            inputUrl = new TextBox();
            inputUrl.Location = new Point(12, 38); inputUrl.Width = 640; inputUrl.Height = 28;
            inputUrl.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            panelMirror.Controls.Add(inputUrl);

            btnConvert = MakePrimary("转换并复制", 12, 78, 130, 36);
            btnOpen = MakeSecondary("浏览器打开", 152, 78, 110, 36);
            panelMirror.Controls.Add(btnConvert); panelMirror.Controls.Add(btnOpen);

            mirrorLabel = new Label();
            mirrorLabel.Tag = "sub"; mirrorLabel.AutoSize = true;
            mirrorLabel.Location = new Point(12, 122); mirrorLabel.BackColor = Color.Transparent;
            panelMirror.Controls.Add(mirrorLabel);

            Label res = new Label();
            res.Text = "加速结果："; res.Location = new Point(12, 150); res.AutoSize = true; res.BackColor = Color.Transparent;
            panelMirror.Controls.Add(res);

            outUrl = new TextBox();
            outUrl.Location = new Point(12, 176); outUrl.Width = 640; outUrl.Height = 70;
            outUrl.Multiline = true; outUrl.ReadOnly = true;
            outUrl.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelMirror.Controls.Add(outUrl);

            btnConvert.Click += delegate { ConvertUrl(); };
            btnOpen.Click += delegate { if (outUrl.Text.Length > 0) { try { Process.Start(outUrl.Text); } catch (Exception ex) { MessageBox.Show(ex.Message); } } };
        }

        void BuildGmailPanel()
        {
            panelGmail = new Panel();
            panelGmail.Bounds = new Rectangle(0, 90, ClientSize.Width, ClientSize.Height - 90);
            panelGmail.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelGmail.BackColor = Theme.Bg;
            Controls.Add(panelGmail);

            btnCheckGmail = MakePrimary("检测 Gmail 通道", 12, 14, 160, 36);
            btnOpenGmail = MakeSecondary("打开 Gmail", 182, 14, 116, 36);
            panelGmail.Controls.Add(btnCheckGmail); panelGmail.Controls.Add(btnOpenGmail);

            gmailStateLabel = new Label();
            gmailStateLabel.Tag = "sub"; gmailStateLabel.AutoSize = true;
            gmailStateLabel.Location = new Point(12, 58); gmailStateLabel.BackColor = Color.Transparent;
            panelGmail.Controls.Add(gmailStateLabel);

            gmailLog = new TextBox();
            gmailLog.Multiline = true; gmailLog.ScrollBars = ScrollBars.Vertical;
            gmailLog.Location = new Point(12, 86); gmailLog.Width = 640; gmailLog.Height = 386;
            gmailLog.ReadOnly = true; gmailLog.Font = ProgramFont.Log;
            gmailLog.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            panelGmail.Controls.Add(gmailLog);

            btnCheckGmail.Click += delegate { CheckGmail(); };
            btnOpenGmail.Click += delegate { try { Process.Start("https://mail.google.com"); } catch (Exception ex) { MessageBox.Show(ex.Message); } };
            SetGmailState("就绪：点“检测 Gmail 通道”，检查直连与本机代理能否访问 Gmail。");
        }

        Button MakePrimary(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text; b.Location = new Point(x, y); b.Width = w; b.Height = h;
            b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false; b.Cursor = Cursors.Hand;
            b.Font = ProgramFont.Base; b.Tag = "primary";
            return b;
        }

        Button MakeSecondary(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text; b.Location = new Point(x, y); b.Width = w; b.Height = h;
            b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false; b.Cursor = Cursors.Hand;
            b.Font = ProgramFont.Base; b.Tag = "secondary";
            return b;
        }

        void SwitchPanel(string which)
        {
            activePanel = which;
            panelHosts.Visible = which == "hosts";
            panelMirror.Visible = which == "mirror";
            panelGmail.Visible = which == "gmail";
            StyleSeg(btnSegHosts, which == "hosts");
            StyleSeg(btnSegMirror, which == "mirror");
            StyleSeg(btnSegGmail, which == "gmail");
        }

        void StyleButton(Button b, bool primary)
        {
            b.UseVisualStyleBackColor = false; b.Font = ProgramFont.Base;
            b.FlatAppearance.BorderSize = 1; b.Cursor = Cursors.Hand;
            if (primary) { b.BackColor = Theme.Accent; b.ForeColor = Theme.White; b.FlatAppearance.BorderColor = Theme.Accent; }
            else { b.BackColor = Theme.Panel; b.ForeColor = Theme.Text; b.FlatAppearance.BorderColor = Theme.Border; }
        }

        void StyleSeg(Button b, bool active)
        {
            b.UseVisualStyleBackColor = false;
            if (active) { b.BackColor = Theme.Accent; b.ForeColor = Theme.White; b.FlatAppearance.BorderColor = Theme.Accent; }
            else { b.BackColor = Theme.Panel; b.ForeColor = Theme.Sub; b.FlatAppearance.BorderColor = Theme.Border; }
            b.FlatAppearance.BorderSize = 1;
        }

        void ApplyTheme(Control root)
        {
            root.BackColor = Theme.Bg; root.ForeColor = Theme.Text;
            foreach (Control c in root.Controls)
            {
                StyleControl(c);
                ApplyTheme(c);
            }
        }

        void StyleControl(Control c)
        {
            if (c is Button)
            {
                Button b = (Button)c;
                if (b.Tag as string == "seg") return;
                StyleButton(b, b.Tag as string == "primary");
            }
            else if (c is TextBox)
            {
                TextBox t = (TextBox)c;
                t.BackColor = Theme.Control; t.ForeColor = Theme.Text;
                t.BorderStyle = BorderStyle.FixedSingle; t.Font = ProgramFont.Base;
            }
            else if (c is Label)
            {
                Label l = (Label)c;
                l.BackColor = Color.Transparent;
                l.ForeColor = l.Tag as string == "sub" ? Theme.Sub : Theme.Text;
                l.Font = ProgramFont.Base;
            }
            else if (c is Panel)
            {
                c.BackColor = Theme.Bg;
            }
        }

        void UI(Action a) { if (IsDisposed) return; if (InvokeRequired) BeginInvoke(a); else a(); }

        void SetState(string s) { UI(delegate { stateLabel.Text = s; }); }
        void AppendLog(string line) { UI(delegate { logHosts.AppendText(line + "\r\n"); }); }
        void SetBusy(bool b) { UI(delegate { btnFix.Enabled = !b; btnRestore.Enabled = !b; }); }

        void SetGmailState(string s) { UI(delegate { gmailStateLabel.Text = s; }); }
        void AppendGmailLog(string line) { UI(delegate { gmailLog.AppendText(line + "\r\n"); }); }
        void SetGmailBusy(bool b) { UI(delegate { btnCheckGmail.Enabled = !b; btnOpenGmail.Enabled = !b; }); }

        void FixHosts()
        {
            if (busy) return;
            busy = true; SetBusy(true);
            UI(delegate { logHosts.Clear(); btnFix.Text = "正在修复…"; });
            SetState("正在测速探测各域名…");

            Thread t = new Thread((ThreadStart)delegate
            {
                try
                {
                    if (!NetTool.IsAdmin())
                    {
                        SetState("需要管理员授权，正在提权…");
                        UI(delegate { Elevate(); });
                        return;
                    }

                    // 1. 各域名探测出按延迟排序的 IP 队列
                    var queues = new Dictionary<string, List<string>>();
                    foreach (string d in NetTool.AllDomains())
                    {
                        List<string> rank = NetTool.ProbeRanked(d);
                        queues[d] = rank;
                        if (rank.Count == 0) AppendLog(d + "  -> 无可用 IP");
                        else AppendLog(d + "  ->  " + rank[0]);
                    }

                    var baseMap = new Dictionary<string, string>();
                    foreach (string d in NetTool.AllDomains())
                        if (queues[d].Count > 0) baseMap[d] = queues[d][0];

                    if (baseMap.Count == 0)
                    {
                        SetState("没有探测到可用 IP。");
                        UI(delegate { MessageBox.Show("没有探测到可用 IP。"); });
                        return;
                    }

                    // 2. 主站 github.com 逐个 IP 轮换，写 hosts 后真实访问测试
                    List<string> mainQ = queues.ContainsKey("github.com") ? queues["github.com"] : new List<string>();
                    bool ok = false; string okDetail = "";

                    if (mainQ.Count == 0)
                    {
                        NetTool.WriteBlock(baseMap); NetTool.FlushDns();
                        string detail;
                        if (NetTool.TestHttps("https://github.com", 6000, out detail)) { ok = true; okDetail = detail; }
                    }

                    for (int i = 0; i < mainQ.Count && !ok; i++)
                    {
                        var map = new Dictionary<string, string>(baseMap);
                        map["github.com"] = mainQ[i];
                        NetTool.WriteBlock(map);
                        NetTool.FlushDns();
                        AppendLog("\r\n第 " + (i + 1) + " 组：github.com -> " + mainQ[i] + "，正在实测访问…");
                        string detail;
                        if (NetTool.TestHttps("https://github.com", 6000, out detail))
                        {
                            ok = true; okDetail = detail;
                            AppendLog("✔ 访问成功（" + detail + "）");
                        }
                        else
                        {
                            AppendLog("✘ 不通：" + detail);
                        }
                    }

                    if (ok)
                    {
                        SetState("✔ 直连成功，可正常打开 GitHub。");
                        AppendLog("\r\n已写入可用映射，刷新浏览器即可访问。");
                        AppendLog("（结果：" + okDetail + "）");
                        UI(delegate { MessageBox.Show("访问成功！GitHub 已可直连。", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                    }
                    else
                    {
                        AppendLog("\r\n所有直连 IP 均不通（可能被运营商重置封锁）。");
                        SetState("✘ 直连失败，请改用「下载加速」镜像。");
                        UI(delegate { MessageBox.Show("直连未能打通。请切换到「下载加速」，把链接粘贴进去走镜像访问。", "直连失败", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
                    }
                }
                catch (Exception ex)
                {
                    AppendLog("异常：" + ex.Message);
                    SetState("修复过程出错：" + ex.Message);
                }
                finally
                {
                    busy = false;
                    UI(delegate { SetBusy(false); btnFix.Text = "测速并修复直连"; });
                }
            });
            t.IsBackground = true; t.Start();
        }

        void RestoreHosts()
        {
            if (!NetTool.IsAdmin()) { Elevate(); return; }
            NetTool.RemoveBlock(); NetTool.FlushDns();
            UI(delegate { logHosts.Clear(); });
            AppendLog("已清除工具写入的 hosts 映射，DNS 已刷新。");
            SetState("已还原为原始 DNS 解析。");
        }

        void Elevate()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Application.ExecutablePath;
                psi.Verb = "runas";
                Process.Start(psi);
                Application.Exit();
            }
            catch (Exception ex) { MessageBox.Show("提权失败：" + ex.Message); }
        }

        void CheckMirrors()
        {
            List<string> parts = new List<string>();
            foreach (string m in Mirrors)
            {
                bool ok = NetTool.PortAlive(new Uri(m).Host, 443);
                parts.Add((ok ? "● " : "○ ") + new Uri(m).Host + (ok ? " 可用" : " 失效"));
            }
            UI(delegate { mirrorLabel.Text = string.Join("    ", parts.ToArray()); });        }

        string StripMirror(string url)
        {
            url = url.Trim();
            foreach (string m in Mirrors)
            {
                if (url.StartsWith(m, StringComparison.OrdinalIgnoreCase)) { url = url.Substring(m.Length); break; }
            }
            string[] prefixes = new string[] { "https://ghproxy.net/", "https://mirror.ghproxy.com/", "https://github.moeyy.xyz/" };
            foreach (string p in prefixes)
            {
                if (url.StartsWith(p, StringComparison.OrdinalIgnoreCase)) url = url.Substring(p.Length);
            }
            return url;
        }

        void ConvertUrl()
        {
            string raw = StripMirror(inputUrl.Text);
            if (raw.Length == 0) { MessageBox.Show("请先粘贴 GitHub 链接。"); return; }
            if (!raw.Contains("github.com") && !raw.Contains("githubusercontent.com"))
            { MessageBox.Show("链接里没识别到 GitHub 域名。"); return; }
            btnConvert.Enabled = false;
            Thread t = new Thread((ThreadStart)delegate
            {
                string best = null;
                foreach (string m in Mirrors)
                {
                    if (NetTool.PortAlive(new Uri(m).Host, 443)) { best = m; break; }
                }
                if (best == null) best = Mirrors[0];
                string result = best + raw;
                UI(delegate { outUrl.Text = result; Clipboard.SetText(result); btnConvert.Enabled = true; });
            });
            t.IsBackground = true; t.Start();
        }

        void CheckGmail()
        {
            if (busy) return;
            busy = true; SetGmailBusy(true);
            UI(delegate { gmailLog.Clear(); btnCheckGmail.Text = "正在检测…"; });
            SetGmailState("正在检测 Gmail 通道…");

            Thread t = new Thread((ThreadStart)delegate
            {
                try
                {
                    const string target = "https://mail.google.com";

                    // 1. 直连测试
                    string detail;
                    bool direct = NetTool.TestHttps(target, 6000, out detail);
                    AppendGmailLog("直连 mail.google.com：" + (direct ? "✔ 成功（" + detail + "）" : "✘ 不通（" + detail + "）"));

                    if (direct)
                    {
                        SetGmailState("✔ 直连即可访问 Gmail。");
                        UI(delegate { MessageBox.Show("直连即可访问 Gmail。", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                        return;
                    }

                    // 2. 收集候选代理：系统代理优先，其次本地监听端口
                    var proxies = new List<KeyValuePair<string, int>>();
                    string sys = NetTool.ReadSystemProxy();
                    if (sys != null)
                    {
                        string[] hp = sys.Split(':');
                        int port;
                        if (hp.Length == 2 && int.TryParse(hp[1], out port))
                        {
                            proxies.Add(new KeyValuePair<string, int>(hp[0], port));
                            AppendGmailLog("系统代理：" + sys);
                        }
                    }
                    var openPorts = new List<int>();
                    object locker = new object();
                    var pthreads = new List<Thread>();
                    foreach (int pt in NetTool.CommonProxyPorts())
                    {
                        int p = pt;
                        Thread th = new Thread((ThreadStart)delegate
                        {
                            if (NetTool.PortOpen("127.0.0.1", p)) { lock (locker) { openPorts.Add(p); } }
                        });
                        th.IsBackground = true; th.Start(); pthreads.Add(th);
                    }
                    foreach (Thread th in pthreads) th.Join(2000);
                    openPorts.Sort();
                    foreach (int pt in openPorts)
                    {
                        proxies.Add(new KeyValuePair<string, int>("127.0.0.1", pt));
                        AppendGmailLog("本地代理端口监听：127.0.0.1:" + pt);
                    }

                    if (proxies.Count == 0)
                    {
                        AppendGmailLog("\r\n未检测到可用代理。");
                        SetGmailState("✘ Gmail 直连被封锁，且未检测到代理，需先开启可用代理。");
                        UI(delegate { MessageBox.Show(
                            "Gmail 直连在网络层被封锁（和 GitHub 不同，改 hosts、换 IP 都无效）。\r\n请先开启可用代理（VPN / Clash / V2Ray 等），再回来检测。",
                            "无法访问 Gmail", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
                        return;
                    }

                    // 3. 经候选代理逐个测试
                    bool proxyOk = false; string okProxy = "", okDetail = "";
                    foreach (KeyValuePair<string, int> px in proxies)
                    {
                        AppendGmailLog("经代理 " + px.Key + ":" + px.Value + " 测试…");
                        string d;
                        if (NetTool.TestViaProxy(target, px.Key, px.Value, 6000, out d))
                        {
                            proxyOk = true; okProxy = px.Key + ":" + px.Value; okDetail = d; break;
                        }
                        AppendGmailLog("  ✘ 不通：" + d);
                    }

                    if (proxyOk)
                    {
                        SetGmailState("✔ 经代理 " + okProxy + " 可访问 Gmail。");
                        AppendGmailLog("✔ 代理可用（" + okDetail + "），可点“打开 Gmail”。");
                        UI(delegate { MessageBox.Show("代理可用，可访问 Gmail。", "成功", MessageBoxButtons.OK, MessageBoxIcon.Information); });
                    }
                    else
                    {
                        SetGmailState("✘ 检测到代理但连不通 Gmail，检查代理节点。");
                        AppendGmailLog("\r\n代理端口在监听，但经代理仍访问不了 Gmail，检查节点 / 线路是否可用。");
                        UI(delegate { MessageBox.Show("检测到代理端口，但经代理仍连不通 Gmail。请检查代理节点或线路是否可用。", "代理不通", MessageBoxButtons.OK, MessageBoxIcon.Warning); });
                    }
                }
                catch (Exception ex)
                {
                    AppendGmailLog("异常：" + ex.Message);
                    SetGmailState("检测出错：" + ex.Message);
                }
                finally
                {
                    busy = false;
                    UI(delegate { SetGmailBusy(false); btnCheckGmail.Text = "检测 Gmail 通道"; });
                }
            });
            t.IsBackground = true; t.Start();
        }
    }
}
