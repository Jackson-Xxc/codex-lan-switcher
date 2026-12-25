using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

[assembly: AssemblyTitle("Codex LAN Switcher")]
[assembly: AssemblyDescription("Test Windows commands, repair error 1920 and recover PNG files")]
[assembly: AssemblyCompany("Community Tool")]
[assembly: AssemblyProduct("Codex LAN Switcher")]
[assembly: AssemblyVersion("2.8.2.0")]
[assembly: AssemblyFileVersion("2.8.2.0")]

namespace CodexLanSwitcher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length == 2 && string.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                return RunSelfTest(args[1]);
            }

            if (args.Length == 2 && (args[0]=="--check-connection" || args[0]=="--probe-connection"))
                return Connection.Check(args[1],args[0]=="--probe-connection");
            if (args.Length != 0 && (args.Length!=2 || args[0]!="--connect"))return 40;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                MessageBox.Show(Lang.T("发生未处理错误：\r\n") + SafeMessage(e.Exception), Lang.T("Codex 中转切换器"),
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            Application.Run(new MainForm { InitialConnection=args.Length==2?args[1]:null });
            return 0;
        }

        private static int RunSelfTest(string targetDirectory)
        {
            try
            {
                if(Directory.Exists(targetDirectory) || File.Exists(targetDirectory))return 39;
                Directory.CreateDirectory(targetDirectory);
                string configPath = Path.Combine(targetDirectory, "config.toml");
                string original = "model = \"gpt-5.4\"\r\nmodel_reasoning_effort = \"high\"\r\nservice_tier = \"priority\"\r\n\r\n[features]\r\nweb_search = true\r\n";
                File.WriteAllText(configPath, original, new UTF8Encoding(false));

                CodexModeManager manager = new CodexModeManager(targetDirectory);
                string catalog = NetworkTester.PrepareCatalog(
                    "{\"models\":[{\"slug\":\"sample-catalog-model\",\"visibility\":\"list\",\"supported_in_api\":false}]}");
                OperationResult relay = manager.SwitchToRelay(
                    "http://127.0.0.1:8317/v1", "self-test-only", catalog, false);
                if (!relay.Success || manager.GetStatus().Provider != "cliproxyapi")
                {
                    return 11;
                }

                string relayConfig = File.ReadAllText(configPath, Encoding.UTF8);
                string catalogPath = TomlEditor.GetTopLevelValue(relayConfig, "model_catalog_json");
                if (!File.Exists(catalogPath) ||
                    !File.ReadAllText(catalogPath).Contains("\"supported_in_api\":false"))
                {
                    return 18;
                }
                if (relayConfig.IndexOf("wire_api = \"responses\"", StringComparison.Ordinal) < 0 ||
                    relayConfig.IndexOf("stream_max_retries = 0", StringComparison.Ordinal) < 0 ||
                    TomlEditor.GetTopLevelValue(relayConfig, "model") != "gpt-5.4" ||
                    TomlEditor.GetTopLevelValue(relayConfig, "model_reasoning_effort") != "high" ||
                    TomlEditor.GetTopLevelValue(relayConfig, "service_tier") != "priority")
                {
                    return 12;
                }

                if (!relayConfig.Contains("[mcp_servers.lan_images]") || !File.Exists(TomlEditor.GetTableValue(relayConfig,"mcp_servers.lan_images","command"))) return 19;
                System.Threading.Thread.Sleep(15);
                if (!manager.SwitchToRelay("http://127.0.0.1:8317/v1","self-test-only",catalog,false).Success) return 20;
                if (Regex.Matches(File.ReadAllText(configPath), @"\[mcp_servers\.lan_images\]").Count!=1) return 21;
                OperationResult account = manager.SwitchToAccount(false);
                if (!account.Success)
                {
                    return 13;
                }
                string restored = File.ReadAllText(configPath, Encoding.UTF8);
                if (restored.Contains("[mcp_servers.lan_images]") || manager.GetStatus().Provider != "openai" ||
                    TomlEditor.GetTopLevelValue(restored, "model_catalog_json") != string.Empty ||
                    TomlEditor.GetTopLevelValue(restored, "model") != "gpt-5.4" ||
                    TomlEditor.GetTopLevelValue(restored, "model_reasoning_effort") != "high" ||
                    TomlEditor.GetTopLevelValue(restored, "service_tier") != "priority" ||
                    TomlEditor.GetTableValue(restored, "model_providers.cliproxyapi", "base_url") !=
                        "http://127.0.0.1:8317/v1")
                {
                    return 14;
                }

                string missingHome = Path.Combine(targetDirectory, "missing-config-case");
                Directory.CreateDirectory(missingHome);
                CodexModeManager missingManager = new CodexModeManager(missingHome);
                if (!missingManager.SwitchToRelay(
                        "http://127.0.0.1:8317/v1", "self-test-only", catalog, false).Success)
                {
                    return 15;
                }
                if (!missingManager.SwitchToAccount(false).Success ||
                    !File.Exists(Path.Combine(missingHome, "config.toml")) ||
                    missingManager.GetStatus().Provider != "openai" ||
                    missingManager.GetStatus().BaseUrl != "http://127.0.0.1:8317/v1")
                {
                    return 16;
                }

                string legacyHome = Path.Combine(targetDirectory, "legacy-broken-account-case");
                Directory.CreateDirectory(legacyHome);
                string legacyConfigPath = Path.Combine(legacyHome, "config.toml");
                File.WriteAllText(legacyConfigPath,
                    "model_provider = \"openai\"\r\nmodel = \"gpt-5.6-sol\"\r\n",
                    new UTF8Encoding(false));
                CodexModeManager legacyManager = new CodexModeManager(legacyHome);
                if (!legacyManager.SwitchToAccount(false).Success ||
                    legacyManager.GetStatus().Provider != "openai" ||
                    legacyManager.GetStatus().BaseUrl != "http://127.0.0.1:8317/v1")
                {
                    return 17;
                }

                return 0;
            }
            catch
            {
                return 99;
            }
        }

        internal static string SafeMessage(Exception exception)
        {
            if (exception == null)
            {
                return Lang.T("未知错误");
            }
            return Regex.Replace(exception.Message, @"(?i)Bearer\s+[^\s,;]+|(?<![a-zA-Z0-9])[a-f0-9]{64}(?![a-zA-Z0-9])", Lang.T("[已隐藏]"));
        }
    }

    internal sealed partial class MainForm : Form, IRelayHost
    {
        private readonly CodexModeManager manager;
        private readonly TextBox baseUrlBox;
        private readonly TextBox keyBox;
        private readonly TextBox statusBox;
        private readonly PillButton relayButton;
        private readonly PillButton accountButton;
        private readonly PillButton refreshButton;
        private readonly PillButton diagnosticsButton;
        private readonly Label mxcLabel;
        private readonly PillButton showKeyButton;
        private readonly ModeBadge modeBadge;
        private readonly BusySpinner busySpinner;
        private readonly Label busyLabel;
        private readonly Label codexStateLabel;
        private readonly Label syncLabel;
        private readonly DarkLogScrollBar logScrollBar;
        private bool keyVisible;
        private readonly PillButton languageButton;

        internal MainForm() : this(null) { }

        internal MainForm(IRelayHost platform)
        {
            manager = new CodexModeManager();
            relayHost = platform ?? this;
            commandProbe = new LocalCommandProbe(manager.HomeDirectory);
            FormClosing += delegate(object sender, FormClosingEventArgs e) {
                if (relayCommitting && e.CloseReason == CloseReason.UserClosing) e.Cancel=true;
            };

            SuspendLayout();
            Text = Lang.T("Codex 局域网中转切换器");
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(780, 696);
            BackColor = UiTheme.Canvas;
            Font = UiTheme.BodyFont;
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            DoubleBuffered = true;
            Opacity = 0;
            Padding = new Padding(0);

            try
            {
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch
            {
                // The window still works when Windows cannot extract the packaged icon.
            }

            PictureBox logo = new PictureBox();
            logo.Location = new Point(32, 32);
            logo.Size = new Size(54, 54);
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.BackColor = Color.Transparent;
            logo.Image = AssetLoader.LoadPng("CodexLanSwitcher.AppIcon.png");
            Controls.Add(logo);

            Label title = NewLabel(Lang.T("Codex 局域网中转切换器"), UiTheme.TitleFont, UiTheme.Ink);
            title.Location = new Point(100, 30);
            Controls.Add(title);

            Label description = NewLabel(Lang.T("切换中转时自动检测 Windows 命令，支持一键修复"), UiTheme.SmallFont, UiTheme.Muted);
            description.Location = new Point(102, 65);
            Controls.Add(description);

            modeBadge = new ModeBadge();
            modeBadge.Location = new Point(594, 53);
            modeBadge.Size = new Size(154, 36);
            Controls.Add(modeBadge);

            SvgWindowButton minimizeButton = CreateWindowButton(
                "CodexLanSwitcher.WindowMinimize.svg", new Point(696, 5), false);
            minimizeButton.AccessibleName = Lang.T("最小化");
            minimizeButton.Click += delegate { WindowState = FormWindowState.Minimized; };
            Controls.Add(minimizeButton);

            SvgWindowButton closeButton = CreateWindowButton(
                "CodexLanSwitcher.WindowClose.svg", new Point(738, 5), true);
            closeButton.AccessibleName = Lang.T("关闭");
            closeButton.Click += delegate { Close(); };
            Controls.Add(closeButton);
            languageButton = LanguageSwitch.Attach(this, delegate {
                bool pending = syncLabel.Text == Lang.T("已导入，等待确认");
                RefreshStatus(true);
                if (pending) ShowImportedDetails();
            });

            RoundedPanel settings = new RoundedPanel();
            settings.Location = new Point(32, 100);
            settings.Size = new Size(716, 236);
            settings.BackColor = UiTheme.Surface;
            settings.BorderColor = Color.Transparent;
            settings.Radius = 18;
            Controls.Add(settings);

            Label eyebrow = NewLabel("LAN CLIENT", UiTheme.EyebrowFont, UiTheme.Blue);
            eyebrow.Location = new Point(22, 18);
            settings.Controls.Add(eyebrow);

            Label settingsTitle = NewLabel(Lang.T("连接设置"), UiTheme.SectionFont, UiTheme.Ink);
            settingsTitle.Location = new Point(21, 37);
            settings.Controls.Add(settingsTitle);

            Label baseUrlLabel = NewLabel(Lang.T("中转地址"), UiTheme.LabelFont, UiTheme.Ink);
            baseUrlLabel.Location = new Point(24, 75);
            settings.Controls.Add(baseUrlLabel);

            RoundedPanel baseUrlHost = CreateInputHost(new Point(22, 99), new Size(672, 42));
            settings.Controls.Add(baseUrlHost);

            baseUrlBox = CreateInput("", false);
            baseUrlBox.Location = new Point(14, 10);
            baseUrlBox.Size = new Size(644, 24);
            baseUrlBox.TabIndex = 0;
            baseUrlHost.Controls.Add(baseUrlBox);
            CenterInputVertically(baseUrlBox, baseUrlHost);

            Label keyLabel = NewLabel(Lang.T("中转密钥"), UiTheme.LabelFont, UiTheme.Ink);
            keyLabel.Location = new Point(24, 151);
            settings.Controls.Add(keyLabel);

            Label keyHint = NewLabel(Lang.T("已保存时可留空"), UiTheme.TinyFont, UiTheme.Faint);
            keyHint.Location = new Point(110, 153);
            settings.Controls.Add(keyHint);

            RoundedPanel keyHost = CreateInputHost(new Point(22, 175), new Size(568, 42));
            settings.Controls.Add(keyHost);

            keyBox = CreateInput(string.Empty, true);
            keyBox.Location = new Point(14, 10);
            keyBox.Size = new Size(540, 24);
            keyBox.TabIndex = 1;
            keyHost.Controls.Add(keyBox);
            CenterInputVertically(keyBox, keyHost);

            showKeyButton = new PillButton();
            showKeyButton.Text = Lang.T("显示");
            showKeyButton.Location = new Point(604, 175);
            showKeyButton.Size = new Size(90, 42);
            showKeyButton.NormalBackColor = UiTheme.Soft;
            showKeyButton.HoverBackColor = UiTheme.SoftHover;
            showKeyButton.PressedBackColor = UiTheme.SoftPressed;
            showKeyButton.DisabledBackColor = UiTheme.Disabled;
            showKeyButton.ForeColor = UiTheme.Ink;
            showKeyButton.BorderColor = Color.Transparent;
            showKeyButton.Radius = 12;
            showKeyButton.Font = UiTheme.LabelFont;
            showKeyButton.TabIndex = 2;
            showKeyButton.Click += delegate
            {
                keyVisible = !keyVisible;
                keyBox.UseSystemPasswordChar = !keyVisible;
                showKeyButton.Text = keyVisible ? Lang.T("隐藏") : Lang.T("显示");
            };
            settings.Controls.Add(showKeyButton);
            AddImport(settings);

            relayButton = CreateActionButton(Lang.T("使用局域网中转"), new Point(32, 358), new Size(228, 48),
                UiTheme.Blue, Color.FromArgb(78, 142, 255), Color.White, Color.Transparent);
            relayButton.TabIndex = 3;
            relayButton.Click += RelayButtonClick;
            Controls.Add(relayButton);

            accountButton = CreateActionButton(Lang.T("切换至个人账号"), new Point(276, 358), new Size(228, 48),
                UiTheme.Secondary, UiTheme.SecondaryHover, Color.White, Color.Transparent);
            accountButton.TabIndex = 4;
            accountButton.Click += AccountButtonClick;
            Controls.Add(accountButton);

            diagnosticsButton = CreateActionButton(Lang.T("排查与修复"), new Point(520, 358), new Size(228, 48),
                UiTheme.GreenSoft, Color.FromArgb(22, 71, 60), UiTheme.GreenInk, Color.FromArgb(32, 85, 72));
            diagnosticsButton.Name = "diagnosticsButton";
            diagnosticsButton.AccessibleDescription = Lang.T("排查 Windows 1920、测试 MXC 沙箱、找回会话里的 PNG");
            diagnosticsButton.TabIndex = 5;
            diagnosticsButton.Click += OpenDiagnostics;
            Controls.Add(diagnosticsButton);

            RoundedPanel statusCard = new RoundedPanel();
            statusCard.Location = new Point(32, 426);
            statusCard.Size = new Size(716, 220);
            statusCard.BackColor = UiTheme.Surface;
            statusCard.BorderColor = Color.Transparent;
            statusCard.Radius = 18;
            Controls.Add(statusCard);

            Label statusTitle = NewLabel(Lang.T("当前状态"), UiTheme.SectionFont, UiTheme.Ink);
            statusTitle.Location = new Point(22, 17);
            statusCard.Controls.Add(statusTitle);

            syncLabel = NewLabel(Lang.T("刚刚刷新"), UiTheme.TinyFont, UiTheme.Faint);
            syncLabel.AutoSize = false;
            syncLabel.TextAlign = ContentAlignment.MiddleRight;
            syncLabel.Location = new Point(415, 18);
            syncLabel.Size = new Size(168, 22);
            statusCard.Controls.Add(syncLabel);

            refreshButton = CreateActionButton(Lang.T("刷新状态"), new Point(596, 12), new Size(98, 34),
                UiTheme.Soft, UiTheme.SoftHover, UiTheme.Ink, Color.Transparent);
            refreshButton.Radius = 10;
            refreshButton.Font = UiTheme.LabelFont;
            refreshButton.TabIndex = 6;
            refreshButton.Click += delegate { RefreshStatus(); };
            statusCard.Controls.Add(refreshButton);

            mxcLabel = NewLabel("", UiTheme.SmallFont, UiTheme.Muted);
            mxcLabel.AutoSize = false;
            mxcLabel.TextAlign = ContentAlignment.MiddleRight;
            mxcLabel.SetBounds(396, 48, 298, 21);
            statusCard.Controls.Add(mxcLabel);

            busySpinner = new BusySpinner();
            busySpinner.Location = new Point(22, 51);
            busySpinner.Size = new Size(18, 18);
            busySpinner.Visible = false;
            statusCard.Controls.Add(busySpinner);

            busyLabel = NewLabel(Lang.T("正在连接并验证中转站…"), UiTheme.SmallFont, UiTheme.Blue);
            busyLabel.Location = new Point(48, 50);
            busyLabel.Visible = false;
            statusCard.Controls.Add(busyLabel);

            codexStateLabel = NewLabel(Lang.T("正在检测 Codex…"), UiTheme.SmallFont, UiTheme.Faint);
            codexStateLabel.Location = new Point(22, 50);
            statusCard.Controls.Add(codexStateLabel);

            RoundedPanel statusHost = CreateInputHost(new Point(22, 76), new Size(672, 124));
            statusHost.BackColor = UiTheme.StatusSurface;
            statusHost.BorderColor = Color.Transparent;
            statusCard.Controls.Add(statusHost);

            statusBox = new TextBox();
            statusBox.Location = new Point(14, 11);
            statusBox.Size = new Size(624, 102);
            statusBox.Multiline = true;
            statusBox.ReadOnly = true;
            statusBox.ScrollBars = ScrollBars.None;
            statusBox.BackColor = UiTheme.StatusSurface;
            statusBox.ForeColor = UiTheme.Text;
            statusBox.BorderStyle = BorderStyle.None;
            statusBox.Font = UiTheme.StatusFont;
            statusBox.TabStop = false;
            statusHost.Controls.Add(statusBox);

            logScrollBar = new DarkLogScrollBar();
            logScrollBar.Location = new Point(651, 11);
            logScrollBar.Size = new Size(8, 102);
            logScrollBar.Visible = false;
            logScrollBar.ValueChanged += delegate
            {
                int currentLine = TextBoxScroll.GetFirstVisibleLine(statusBox);
                TextBoxScroll.ScrollLines(statusBox, logScrollBar.Value - currentLine);
            };
            statusHost.Controls.Add(logScrollBar);
            statusBox.MouseWheel += delegate { BeginInvoke(new MethodInvoker(UpdateLogScrollBar)); };
            statusBox.KeyUp += delegate { UpdateLogScrollBar(); };
            statusBox.MouseUp += delegate { UpdateLogScrollBar(); };

            Label footer = NewLabel(Lang.T("切换中转前自动检测命令。找回图片请点「排查与修复」。"), UiTheme.SmallFont, UiTheme.Muted);
            footer.Location = new Point(33, 665);
            Controls.Add(footer);

            var openImages = new LinkLabel {
                Text = Lang.T("打开生图文件夹"), AutoSize = true, Location = new Point(518, 665),
                Font = UiTheme.SmallFont, LinkColor = UiTheme.GreenInk, ActiveLinkColor = UiTheme.Mint,
                VisitedLinkColor = UiTheme.GreenInk, BackColor = Color.Transparent
            };
            openImages.LinkClicked += delegate {
                try {
                    Directory.CreateDirectory(manager.ImageDirectory);
                    Process.Start(new ProcessStartInfo(manager.ImageDirectory) { UseShellExecute = true });
                } catch (Exception ex) {
                    SwitcherNotice.Tell(this,Lang.T("无法打开生图文件夹"),Program.SafeMessage(ex));
                }
            };
            Controls.Add(openImages);

            Label version = NewLabel("V 2.8.2", UiTheme.EyebrowFont, UiTheme.Faint);
            version.AutoSize = false;
            version.TextAlign = ContentAlignment.MiddleRight;
            version.Location = new Point(674, 663);
            version.Size = new Size(74, 20);
            Controls.Add(version);

            MouseDown += DragWindow;
            logo.MouseDown += DragWindow;
            title.MouseDown += DragWindow;
            description.MouseDown += DragWindow;
            modeBadge.MouseDown += DragWindow;

            Shown += delegate
            {
                RefreshStatus();
                if(InitialConnection!=null)ImportConnection(InitialConnection);
                StartEntranceAnimation();
            };
            ResumeLayout(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWindowStyle.TryEnableRoundedCorners(Handle);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                const int DropShadow = 0x00020000;
                CreateParams parameters = base.CreateParams;
                parameters.ClassStyle |= DropShadow;
                return parameters;
            }
        }

        private void DragWindow(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && e.Y < 96)
            {
                NativeWindowStyle.BeginWindowDrag(Handle);
            }
        }

        private void StartEntranceAnimation()
        {
            DateTime started = DateTime.UtcNow;
            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
            timer.Interval = 15;
            timer.Tick += delegate
            {
                double elapsed = (DateTime.UtcNow - started).TotalMilliseconds;
                double progress = Math.Min(1.0, elapsed / 180.0);
                double eased = 1.0 - Math.Pow(1.0 - progress, 3.0);
                Opacity = eased;
                if (progress >= 1.0)
                {
                    timer.Stop();
                    timer.Dispose();
                }
            };
            timer.Start();
        }

        private static Label NewLabel(string text, Font font, Color color)
        {
            Label label = new Label();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.BackColor = Color.Transparent;
            label.AutoSize = true;
            return label;
        }

        private static RoundedPanel CreateInputHost(Point location, Size size)
        {
            RoundedPanel panel = new RoundedPanel();
            panel.Location = location;
            panel.Size = size;
            panel.BackColor = UiTheme.InputSurface;
            panel.BorderColor = Color.Transparent;
            panel.Radius = 12;
            return panel;
        }

        private static TextBox CreateInput(string text, bool password)
        {
            TextBox input = new TextBox();
            input.Text = text;
            input.BorderStyle = BorderStyle.None;
            input.BackColor = UiTheme.InputSurface;
            input.ForeColor = UiTheme.Ink;
            input.Font = UiTheme.InputFont;
            input.UseSystemPasswordChar = password;
            return input;
        }

        private static void CenterInputVertically(TextBox input, Control host)
        {
            EventHandler center = delegate
            {
                input.Top = Math.Max(0, (host.ClientSize.Height - input.Height) / 2);
            };
            host.Resize += center;
            center(host, EventArgs.Empty);
        }

        private static PillButton CreateActionButton(string text, Point location, Size size,
            Color normal, Color hover, Color foreColor, Color border)
        {
            PillButton button = new PillButton();
            button.Text = text;
            button.Location = location;
            button.Size = size;
            button.NormalBackColor = normal;
            button.HoverBackColor = hover;
            button.PressedBackColor = UiTheme.Blend(normal, Color.Black, 0.12f);
            button.DisabledBackColor = UiTheme.Disabled;
            button.ForeColor = foreColor;
            button.BorderColor = border;
            button.Radius = 14;
            button.Font = UiTheme.ButtonFont;
            return button;
        }

        private static SvgWindowButton CreateWindowButton(string resourceName, Point location, bool close)
        {
            SvgWindowButton button = new SvgWindowButton(resourceName, close);
            button.Location = location;
            button.Size = new Size(38, 30);
            return button;
        }

        private void OpenDiagnostics(object sender, EventArgs e)
        {
            // Keep any unfinished connection form intact. Diagnostics needs neither an
            // authenticated connection nor a restart and never receives the key field.
            if (!diagnosticsButton.Enabled || busySpinner.Active) return;
            if (keyVisible) {
                keyVisible = false;
                keyBox.UseSystemPasswordChar = true;
                showKeyButton.Text = Lang.T("显示");
            }
            using (var dialog = new ClientCheck()) {
                dialog.ShowDialog(this);
            }
            RefreshMxcLabel();
        }

        private void RefreshMxcLabel()
        {
            mxcLabel.Text = MxcSetting.PreferenceLabel(manager.HomeDirectory);
        }

        private void AccountButtonClick(object sender, EventArgs e)
        {
            CodexAppSession codexSession = ConfirmCodexRestart(Lang.T("切换至个人账号"));
            if (codexSession == null)
            {
                return;
            }

            StartOperationLog(Lang.T("正在切换至个人账号…"));
            AppendOperationLog(Lang.T("开始切换个人账号配置。"));

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                OperationResult result;
                OperationResult launchResult = null;
                try
                {
                    OperationResult closeResult = CloseCodexForSwitch(codexSession);
                    if (closeResult.Success)
                    {
                        SetOperationStage(Lang.T("正在恢复个人账号配置…"));
                        AppendOperationLog(Lang.T("正在恢复个人账号配置…"));
                        Stopwatch writeTimer = Stopwatch.StartNew();
                        result = manager.SwitchToAccount(false);
                        AppendOperationLog((result.Success ? Lang.T("[完成] ") : Lang.T("[失败] ")) + result.Message +
                            Lang.T("（") + writeTimer.ElapsedMilliseconds + Lang.T(" ms）"));
                    }
                    else
                    {
                        result = OperationResult.Fail(Lang.T("未修改配置：") + closeResult.Message);
                    }

                    if (closeResult.Success && (result.Success || codexSession.WasRunning))
                    {
                        launchResult = LaunchCodexWithLog(codexSession);
                    }
                }
                catch (Exception exception)
                {
                    result = OperationResult.Fail(Lang.T("未修改配置：") + Program.SafeMessage(exception));
                    AppendOperationLog(Lang.T("[失败] ") + result.Message);
                }

                if (IsDisposed || Disposing)
                {
                    return;
                }

                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        try
                        {
                            ClearKeyInput();
                            if (result.Success)
                            {
                                RefreshStatus();
                                ShowSuccessfulSwitch(Lang.T("已切换至个人账号"), launchResult);
                            }
                            else
                            {
                                AppendOperationLog(Lang.T("切换已停止，当前配置未改变。"));
                                SwitcherNotice.Tell(this,Lang.T("恢复失败"),result.Message);
                            }
                        }
                        finally
                        {
                            SetBusy(false, string.Empty);
                        }
                    }));
                }
                catch (InvalidOperationException)
                {
                    // The window was closed while the background operation was finishing.
                }
            });
        }

        private CodexAppSession ConfirmCodexRestart(string title)
        {
            CodexAppSession session = CodexAppController.Capture();
            string message = session.WasRunning
                ? Lang.T("切换会中断正在进行的任务。请先保存工作，等任务完成。\r\n\r\n确认后将关闭 Codex，切换配置，再重新打开。如果 Codex 未能及时退出，切换器会结束其残留进程。")
                : Lang.T("确认后将切换配置，并自动打开这台电脑上的 Codex。");
            message += Lang.T("\r\n\r\n请新建对话使用新配置，旧对话可能继续使用原连接。");
            return SwitcherNotice.Ask(this,title,message,Lang.T("确认切换")) ? session : null;
        }

        private OperationResult CloseCodexForSwitch(CodexAppSession session)
        {
            if (session == null || !session.WasRunning)
            {
                AppendOperationLog(Lang.T("[跳过] Codex 当前未运行，无需关闭。"));
                return OperationResult.Ok(Lang.T("Codex 当前未运行。"));
            }

            SetOperationStage(Lang.T("正在正常关闭 Codex…"));
            AppendOperationLog(Lang.T("正在请求 Codex 主窗口正常退出…"));
            Stopwatch closeTimer = Stopwatch.StartNew();
            OperationResult gracefulResult = CodexAppController.CloseGracefully(session, 4000);
            if (!gracefulResult.Success)
            {
                AppendOperationLog(Lang.T("[提示] 正常退出未及时完成，正在自动清理 Codex 残留进程…"));
                SetOperationStage(Lang.T("正在清理 Codex 残留进程…"));
                OperationResult forcedResult = CodexAppController.CloseForced(session, 5000);
                AppendOperationLog((forcedResult.Success ? Lang.T("[完成] ") : Lang.T("[失败] ")) + forcedResult.Message +
                    Lang.T("（") + closeTimer.ElapsedMilliseconds + Lang.T(" ms）"));
                return forcedResult;
            }

            AppendOperationLog(Lang.T("[完成] Codex 主窗口已退出（") + closeTimer.ElapsedMilliseconds + Lang.T(" ms）"));
            SetOperationStage(Lang.T("正在清理 Codex 后台进程…"));
            OperationResult cleanupResult = CodexAppController.CloseForced(session, 3000);
            AppendOperationLog((cleanupResult.Success ? Lang.T("[完成] ") : Lang.T("[失败] ")) +
                (cleanupResult.Success ? Lang.T("Codex 后台进程已全部退出。") : cleanupResult.Message));
            return cleanupResult.Success
                ? OperationResult.Ok(Lang.T("Codex 已关闭。"))
                : cleanupResult;
        }

        private OperationResult LaunchCodexWithLog(CodexAppSession session)
        {
            SetOperationStage(Lang.T("正在重新打开 Codex…"));
            AppendOperationLog(Lang.T("正在启动这台电脑安装的 Codex…"));
            Stopwatch launchTimer = Stopwatch.StartNew();
            OperationResult result = CodexAppController.Launch(session);
            AppendOperationLog((result.Success ? Lang.T("[完成] ") : Lang.T("[失败] ")) + result.Message +
                Lang.T("（") + launchTimer.ElapsedMilliseconds + Lang.T(" ms）"));
            return result;
        }

        private void StartOperationLog(string stage)
        {
            SetBusy(true, stage);
            statusBox.Clear();
            UpdateLogScrollBar();
            syncLabel.Text = Lang.T("执行日志  ·  ") + DateTime.Now.ToString("HH:mm:ss");
        }

        private void SetOperationStage(string stage)
        {
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(SetOperationStage), stage);
                }
                catch (InvalidOperationException)
                {
                    // The window was closed while an operation was running.
                }
                return;
            }

            busyLabel.Text = stage;
            syncLabel.Text = Lang.T("执行中  ·  ") + DateTime.Now.ToString("HH:mm:ss");
        }

        private void AppendOperationLog(string message)
        {
            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(new Action<string>(AppendOperationLog), message);
                }
                catch (InvalidOperationException)
                {
                    // The window was closed while an operation was running.
                }
                return;
            }

            string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
            if (statusBox.TextLength > 0)
            {
                statusBox.AppendText(Environment.NewLine);
            }
            statusBox.AppendText(line);
            statusBox.SelectionStart = statusBox.TextLength;
            statusBox.SelectionLength = 0;
            statusBox.ScrollToCaret();
            UpdateLogScrollBar();
        }

        private void UpdateLogScrollBar()
        {
            if (!statusBox.IsHandleCreated)
            {
                return;
            }

            int totalLines = TextBoxScroll.LineCount(statusBox);
            int visibleLines = Math.Max(1, statusBox.ClientSize.Height / TextBoxScroll.LineHeight(statusBox));
            int firstVisibleLine = TextBoxScroll.GetFirstVisibleLine(statusBox);
            logScrollBar.SetMetrics(totalLines, visibleLines, firstVisibleLine);
        }

        private void ShowSuccessfulSwitch(string action, OperationResult launchResult)
        {
            syncLabel.Text = Lang.T("切换完成  ·  ") + DateTime.Now.ToString("HH:mm:ss");
            if (launchResult != null && launchResult.Success)
            {
                codexStateLabel.Text = "●  " + action + Lang.T("，Codex 已自动打开");
                codexStateLabel.ForeColor = UiTheme.GreenInk;
                return;
            }

            codexStateLabel.Text = "○  " + action + Lang.T("，请手动打开 Codex");
            codexStateLabel.ForeColor = UiTheme.Faint;
            SwitcherNotice.Tell(this,Lang.T("Codex 启动失败"),Lang.T("配置已经切换，但未能自动打开 Codex。\r\n") +
                (launchResult == null ? Lang.T("未获得启动结果。") : launchResult.Message) +
                Lang.T("\r\n请从开始菜单手动打开 Codex。"));
        }

        private void ClearKeyInput()
        {
            keyBox.Clear();
            keyVisible = false;
            keyBox.UseSystemPasswordChar = true;
            showKeyButton.Text = Lang.T("显示");
        }

        private void SetBusy(bool busy, string message)
        {
            languageButton.Enabled = !busy;
            relayButton.Enabled = !busy;
            accountButton.Enabled = !busy;
            refreshButton.Enabled = !busy;
            diagnosticsButton.Enabled = !busy;
            mxcLabel.Visible = !busy;
            showKeyButton.Enabled = !busy;
            importButton.Enabled = !busy;
            baseUrlBox.Enabled = !busy;
            keyBox.Enabled = !busy;
            busySpinner.Visible = busy;
            busySpinner.Active = busy;
            busyLabel.Text = message;
            busyLabel.Visible = busy;
            codexStateLabel.Visible = !busy;
            UseWaitCursor = false;
        }

        private void RefreshStatus() { RefreshStatus(false); }

        private void RefreshStatus(bool keepInput)
        {
            RefreshMxcLabel();
            bool codexRunning = CodexAppController.IsRunning();
            codexStateLabel.Text = codexRunning ? Lang.T("●  Codex 正在运行") : Lang.T("○  Codex 未运行");
            codexStateLabel.ForeColor = codexRunning ? UiTheme.GreenInk : UiTheme.Faint;
            try
            {
                CodexStatus status = manager.GetStatus();
                bool relayMode = string.Equals(status.Provider, "cliproxyapi", StringComparison.OrdinalIgnoreCase);
                modeBadge.SetMode(relayMode);

                if (!keepInput && !string.IsNullOrWhiteSpace(status.BaseUrl))
                {
                    baseUrlBox.Text = status.BaseUrl;
                }

                StringBuilder text = new StringBuilder();
                text.AppendLine(Lang.T("模式        ") + (relayMode ? Lang.T("局域网中转") : Lang.T("个人账号 / 官方直连")));
                text.AppendLine("Provider    " + status.Provider);
                text.AppendLine(Lang.T("中转密钥    ") + (status.HasRelayKey ? Lang.T("已保存") : Lang.T("未保存")));
                text.AppendLine(Lang.T("账号凭据    ") + (status.HasAuthFile ? Lang.T("存在（工具不会修改）") : Lang.T("未检测到")));
                text.AppendLine(Lang.T("账号快照    ") + (status.HasAccountSnapshot ? Lang.T("存在") : Lang.T("暂无")));
                text.Append(Lang.T("配置文件    ") + status.ConfigPath);
                statusBox.Text = text.ToString();
                UpdateLogScrollBar();
                syncLabel.Text = Lang.T("刚刚刷新  ·  ") + DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception exception)
            {
                statusBox.Text = Lang.T("读取状态失败：") + Program.SafeMessage(exception);
                UpdateLogScrollBar();
                syncLabel.Text = Lang.T("刷新失败");
            }
        }
    }

    internal sealed class CodexModeManager
    {
        private const string RelayProvider = "cliproxyapi";
        private const string RelayEnvironmentVariable = "CLIPROXY_API_KEY";
        private const string DefaultRelayBaseUrl = "http://127.0.0.1:8317/v1";
        private readonly string codexHome;
        private readonly string configPath;
        private readonly string authPath;
        private readonly string backupDirectory;
        private readonly string accountSnapshotPath;
        private readonly string accountMissingMarkerPath;

        internal CodexModeManager()
            : this(ResolveCodexHome())
        {
        }

        private static string ResolveCodexHome()
        {
            string configured = Environment.GetEnvironmentVariable("CODEX_HOME");
            return string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex")
                : Environment.ExpandEnvironmentVariables(configured);
        }

        private string RelayCatalogPath
        {
            get { return Path.Combine(codexHome, "cliproxyapi-models.json").Replace('\\', '/'); }
        }

        internal CodexModeManager(string home)
        {
            if (string.IsNullOrWhiteSpace(home))
            {
                throw new ArgumentException(Lang.T("Codex 配置目录不能为空。"), "home");
            }
            codexHome = Path.GetFullPath(home);
            configPath = Path.Combine(codexHome, "config.toml");
            authPath = Path.Combine(codexHome, "auth.json");
            backupDirectory = Path.Combine(codexHome, "mode-switch-backups");
            accountSnapshotPath = Path.Combine(codexHome, "config.toml.account-mode-snapshot");
            accountMissingMarkerPath = Path.Combine(codexHome, "config.toml.account-mode-was-missing");
        }

        internal string GetSavedRelayKey()
        {
            string key = Environment.GetEnvironmentVariable(RelayEnvironmentVariable, EnvironmentVariableTarget.User);
            if (string.IsNullOrWhiteSpace(key))
            {
                key = Environment.GetEnvironmentVariable(RelayEnvironmentVariable, EnvironmentVariableTarget.Process);
            }
            return key;
        }

        internal CodexStatus GetStatus()
        {
            string text = File.Exists(configPath) ? File.ReadAllText(configPath, Encoding.UTF8) : string.Empty;
            string provider = TomlEditor.GetTopLevelValue(text, "model_provider");
            if (string.IsNullOrWhiteSpace(provider))
            {
                provider = "openai";
            }

            string baseUrl = TomlEditor.GetTableValue(text, "model_providers.cliproxyapi", "base_url");
            return new CodexStatus
            {
                Provider = provider,
                BaseUrl = baseUrl,
                HasRelayKey = !string.IsNullOrWhiteSpace(GetSavedRelayKey()),
                HasAuthFile = File.Exists(authPath),
                ConfigPath = configPath,
                HasAccountSnapshot = File.Exists(accountSnapshotPath) || File.Exists(accountMissingMarkerPath)
            };
        }

        internal static void StoreRelayKey(string relayKey)
        {
            string old=Environment.GetEnvironmentVariable(RelayEnvironmentVariable,EnvironmentVariableTarget.Process);
            Environment.SetEnvironmentVariable(RelayEnvironmentVariable,relayKey,EnvironmentVariableTarget.Process);
            try {
                Environment.SetEnvironmentVariable(RelayEnvironmentVariable,relayKey,EnvironmentVariableTarget.User);
            } catch {
                Environment.SetEnvironmentVariable(RelayEnvironmentVariable,old,EnvironmentVariableTarget.Process);
                throw;
            }
        }

        internal OperationResult SwitchToRelay(string rawBaseUrl, string relayKey, string catalog, bool updateEnvironment)
        {
            return SwitchRelayCore(rawBaseUrl,relayKey,catalog,updateEnvironment ? new Action<string>(StoreRelayKey) : null,null,false);
        }

        internal OperationResult SwitchRelayCore(string rawBaseUrl,string relayKey,string catalog,Action<string> saveKey,
            RelayHealth check,bool repair)
        {
            RelayFile configFile=null,catalogFile=null;
            bool savingKey=false;
            try
            {
                string baseUrl = NormalizeBaseUrl(rawBaseUrl);
                if (string.IsNullOrWhiteSpace(relayKey))
                {
                    return OperationResult.Fail(Lang.T("中转密钥不能为空。"));
                }

                Directory.CreateDirectory(codexHome);
                string currentText = File.Exists(configPath)
                    ? File.ReadAllText(configPath, Encoding.UTF8)
                    : string.Empty;
                string currentProvider = TomlEditor.GetTopLevelValue(currentText, "model_provider");
                bool alreadyRelay = string.Equals(currentProvider, RelayProvider, StringComparison.OrdinalIgnoreCase);
                if (repair && check==null) return OperationResult.Fail(Lang.T("需要先完成本机检测。"));
                if (check!=null) check.RequireUnchanged(repair);

                bool carryMxc;
                currentText = MxcSetting.ModeBaseline(codexHome, currentText, out carryMxc);
                BackupCurrentConfig("before-relay");
                if (!alreadyRelay)
                {
                    CaptureAccountSnapshot(carryMxc ? currentText : null);
                }

                string updated = currentText;
                updated = TomlEditor.SetTopLevelValue(updated, "model_provider", Quote(RelayProvider));
                if (catalog != null)
                {
                    catalogFile=new RelayFile(RelayCatalogPath,catalog);
                    updated = TomlEditor.SetTopLevelValue(updated, "model_catalog_json", Quote(RelayCatalogPath));
                }
                else
                {
                    updated = RemoveRelayCatalog(updated);
                }

                updated = TomlEditor.SetTable(updated, "model_providers.cliproxyapi",
                    BuildRelayProviderTable(baseUrl));
                updated = WithImages(updated, baseUrl);
                string target = MxcSetting.ForMode(codexHome,updated,carryMxc || repair);
                configFile=new RelayFile(configPath,target);
                if (check!=null) check.RequireUnchanged(repair);
                if(catalogFile!=null)catalogFile.Apply();
                configFile.Apply();
                if (check!=null) check.RecordWrite(target);
                if (saveKey!=null) {savingKey=true;saveKey(relayKey);}

                return OperationResult.Ok(catalog == null
                    ? Lang.T("已启用中转生图。此服务未提供 Codex 模型目录，使用客户端默认列表。")
                    : Lang.T("已启用中转生图并同步模型列表。图片保存在 Codex 主目录的 generated_images/LAN。"));
            }
            catch (Exception exception)
            {
                if((configFile!=null && configFile.Applied) || (catalogFile!=null && catalogFile.Applied)) {
                    bool restored=(configFile==null || configFile.Restore()) &&
                        (catalogFile==null || catalogFile.Restore());
                    string reason=savingKey?Lang.T("Windows 未能保存中转密钥。"):Lang.T("切换文件写入或核验失败。");
                    return OperationResult.Fail(reason+(restored?Lang.T("已恢复切换前的配置及模型目录。"):
                        Lang.T("文件有新改动或无法安全恢复，请核对配置和备份。")));
                }
                return OperationResult.Fail(Lang.T("未切换配置。") + Program.SafeMessage(exception));
            }
        }

        internal OperationResult ValidateRelay(string rawBaseUrl, string relayKey, out string catalog)
        {
            catalog = null;
            try
            {
                string baseUrl = NormalizeBaseUrl(rawBaseUrl);
                if (string.IsNullOrWhiteSpace(relayKey))
                {
                    return OperationResult.Fail(Lang.T("中转密钥不能为空。"));
                }
                catalog = NetworkTester.FetchCatalog(baseUrl, relayKey);
                return OperationResult.Ok(Lang.T("中转站连接正常。"));
            }
            catch (WebException exception)
            {
                return OperationResult.Fail(NetworkTester.Explain(exception));
            }
            catch (Exception exception)
            {
                return OperationResult.Fail(Program.SafeMessage(exception));
            }
        }

        private string RemoveRelayCatalog(string text)
        {
            string path = TomlEditor.GetTopLevelValue(text, "model_catalog_json");
            return string.Equals(path, RelayCatalogPath, StringComparison.OrdinalIgnoreCase)
                ? TomlEditor.RemoveTopLevelValue(text, "model_catalog_json")
                : text;
        }

        internal OperationResult SwitchToAccount(bool updateEnvironment)
        {
            try
            {
                Directory.CreateDirectory(codexHome);
                string currentText = File.Exists(configPath)
                    ? File.ReadAllText(configPath, Encoding.UTF8)
                    : string.Empty;
                string currentProvider = TomlEditor.GetTopLevelValue(currentText, "model_provider");
                bool relayMode = string.Equals(currentProvider, RelayProvider, StringComparison.OrdinalIgnoreCase);
                bool carryMxc;
                currentText = MxcSetting.ModeBaseline(codexHome, currentText, out carryMxc);
                List<string> relayTable = TomlEditor.GetTableBody(currentText,
                    "model_providers.cliproxyapi");
                if (relayTable.Count == 0)
                {
                    relayTable = BuildRelayProviderTable(DefaultRelayBaseUrl);
                }

                if (relayMode)
                {
                    BackupCurrentConfig("before-account-restore");
                    string restored;
                    if (File.Exists(accountSnapshotPath))
                    {
                        restored = File.ReadAllText(accountSnapshotPath, Encoding.UTF8);
                    }
                    else if (File.Exists(accountMissingMarkerPath))
                    {
                        restored = string.Empty;
                    }
                    else
                    {
                        restored = TomlEditor.RemoveTopLevelValue(currentText, "model_provider");
                    }
                    restored = TomlEditor.SetTopLevelValue(restored, "model_provider", Quote("openai"));
                    restored = TomlEditor.SetTable(restored, "model_providers.cliproxyapi", relayTable);
                    restored = WithoutImages(RemoveRelayCatalog(restored));
                    WriteConfig(MxcSetting.ForMode(codexHome, restored, carryMxc));
                }
                else
                {
                    string repaired = TomlEditor.SetTopLevelValue(RemoveRelayCatalog(currentText), "model_provider", Quote("openai"));
                    repaired = TomlEditor.SetTable(repaired, "model_providers.cliproxyapi", relayTable);
                    repaired = WithoutImages(repaired);
                    if (!string.Equals(currentText, repaired, StringComparison.Ordinal))
                    {
                        BackupCurrentConfig("before-provider-repair");
                        WriteConfig(MxcSetting.ForMode(codexHome, repaired, carryMxc));
                    }
                }

                if (updateEnvironment)
                {
                    Environment.SetEnvironmentVariable(RelayEnvironmentVariable, null, EnvironmentVariableTarget.User);
                    Environment.SetEnvironmentVariable(RelayEnvironmentVariable, null, EnvironmentVariableTarget.Process);
                }

                if (!relayMode)
                {
                    return OperationResult.Ok(Lang.T("当前已是自己的账号模式；中转定义已保留并完成检查。账号凭据未被修改。"));
                }
                return OperationResult.Ok(Lang.T("已恢复自己的账号配置；中转定义和密钥已保留，账号凭据未被修改。"));
            }
            catch (Exception exception)
            {
                return OperationResult.Fail(Lang.T("恢复失败：") + Program.SafeMessage(exception));
            }
        }

        internal string HomeDirectory { get { return codexHome; } }
        internal string ImageDirectory { get { return Path.Combine(codexHome, "generated_images", "LAN"); } }
        private const string ImagesTable = "mcp_servers.lan_images";
        private const string ImagesMarker = "# managed by CodexLanSwitcher LAN images";
        private static string WithoutImages(string text)
        {
            if (TomlEditor.GetTableBody(text, ImagesTable).Contains(ImagesMarker))
                return TomlEditor.RemoveTable(text, ImagesTable);
            return text;
        }
        private string WithImages(string text, string baseUrl)
        {
            var previous = TomlEditor.GetTableBody(text, ImagesTable);
            if (previous.Count > 0 && !previous.Contains(ImagesMarker))
                throw new InvalidOperationException(Lang.T("已有其他 lan_images 工具，请先检查同名配置。"));
            string folder = Path.Combine(codexHome, "lan-image-tools");
            Directory.CreateDirectory(folder);
            byte[] bytes;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("CodexLanSwitcher.LanImages.exe"))
            using (var memory = new MemoryStream()) {
                stream.CopyTo(memory);
                bytes = memory.ToArray();
            }
            string file;
            using(var hash = System.Security.Cryptography.SHA256.Create())
                file = Path.Combine(folder, "LanImages-" + BitConverter.ToString(hash.ComputeHash(bytes),0,8).Replace("-","") + ".exe");
            if (!File.Exists(file)) {
                string temp = file + Guid.NewGuid().ToString("N") + ".tmp";
                try { File.WriteAllBytes(temp, bytes); File.Move(temp, file); }
                finally { if (File.Exists(temp)) File.Delete(temp); }
            }
            if (!System.Linq.Enumerable.SequenceEqual(File.ReadAllBytes(file),bytes))
                throw new IOException(Lang.T("生图工具文件校验失败，请检查安全软件提示。"));
            string output = ImageDirectory;
            return TomlEditor.SetTable(text, ImagesTable, new List<string>{
                ImagesMarker,
                "command = " + Quote(file.Replace('\\','/')),
                "args = [" + Quote(baseUrl) + ", " + Quote(output.Replace('\\','/')) + "]",
                "env_vars = [\"CLIPROXY_API_KEY\"]",
                "startup_timeout_sec = 20",
                "tool_timeout_sec = 540",
                "enabled = true"
            });
        }

        private void CaptureAccountSnapshot(string baseline)
        {
            if (File.Exists(configPath))
            {
                if (baseline != null) WriteAtomic(accountSnapshotPath, baseline);
                else File.Copy(configPath, accountSnapshotPath, true);
                if (File.Exists(accountMissingMarkerPath))
                {
                    File.Delete(accountMissingMarkerPath);
                }
            }
            else
            {
                File.WriteAllText(accountMissingMarkerPath, "The config file did not exist before relay mode.",
                    new UTF8Encoding(false));
                if (File.Exists(accountSnapshotPath))
                {
                    File.Delete(accountSnapshotPath);
                }
            }
        }

        private void BackupCurrentConfig(string label)
        {
            if (!File.Exists(configPath))
            {
                return;
            }
            Directory.CreateDirectory(backupDirectory);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            string destination = Path.Combine(backupDirectory, "config." + stamp + "." + label + ".toml");
            File.Copy(configPath, destination, false);
        }

        private void WriteConfig(string text)
        {
            Directory.CreateDirectory(codexHome);
            WriteAtomic(configPath, text);
        }

        private static void WriteAtomic(string path, string text)
        {
            string temporary = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, text, new UTF8Encoding(false));
                if (File.Exists(path))
                {
                    File.Replace(temporary, path, null);
                }
                else
                {
                    File.Move(temporary, path);
                }
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        internal static string NormalizeBaseUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException(Lang.T("中转地址不能为空。"));
            }
            string normalized = value.Trim().TrimEnd('/');
            Uri uri;
            if (!Uri.TryCreate(normalized, UriKind.Absolute, out uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                throw new InvalidOperationException(Lang.T("中转地址必须是完整的 http:// 或 https:// 地址。"));
            }
            if (!string.Equals(uri.AbsolutePath.TrimEnd('/'), "/v1", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(Lang.T("中转地址必须以 /v1 结尾，例如 http://127.0.0.1:8317/v1。"));
            }
            if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new InvalidOperationException(Lang.T("中转地址不能包含用户名、查询参数或片段。"));
            }
            if (normalized.IndexOfAny(new char[] { '\r', '\n', '\t', '\\', '"', ' ' }) >= 0)
                throw new InvalidOperationException(Lang.T("中转地址格式不正确。"));
            return uri.GetLeftPart(UriPartial.Authority) + "/v1";
        }

        private static List<string> BuildRelayProviderTable(string baseUrl)
        {
            List<string> tableBody = new List<string>();
            tableBody.Add("name = " + Quote("CLIProxyAPI LAN"));
            tableBody.Add("base_url = " + Quote(baseUrl));
            tableBody.Add("env_key = " + Quote(RelayEnvironmentVariable));
            tableBody.Add("wire_api = " + Quote("responses"));
            tableBody.Add("request_max_retries = 4");
            tableBody.Add("stream_max_retries = 0");
            tableBody.Add("stream_idle_timeout_ms = 300000");
            tableBody.Add("supports_websockets = false");
            return tableBody;
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }
    }

    internal static class NetworkTester
    {
        internal static string FetchCatalog(string baseUrl, string relayKey)
        {
            // CLIProxyAPI uses client_version to select the Codex catalog format.
            string url = baseUrl.TrimEnd('/') + "/models?client_version=0.177.1";
            return PrepareCatalog(SendGet(url, relayKey));
        }

        internal static string PrepareCatalog(string json)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer { MaxJsonLength = 8388608 };
            Dictionary<string, object> response = serializer.DeserializeObject(json) as Dictionary<string, object>;
            object value;
            if (response == null || !response.TryGetValue("models", out value))
            {
                if (response != null && response.TryGetValue("data",out value) && value is object[] && ((object[])value).Length>0)
                {
                    return null;
                }
                throw new InvalidDataException(Lang.T("中转返回的模型列表格式无效。"));
            }
            object[] models = value as object[];
            if (models == null || models.Length == 0)
            {
                throw new InvalidDataException(Lang.T("中转没有返回可用模型，请检查主机账号状态。"));
            }
            foreach (object entry in models)
            {
                Dictionary<string, object> model = entry as Dictionary<string, object>;
                if (model == null || !model.ContainsKey("slug") || String.IsNullOrWhiteSpace(model["slug"] as string))
                {
                    throw new InvalidDataException(Lang.T("中转模型目录缺少模型标识。"));
                }
            }
            return serializer.Serialize(response);
        }

        private static string SendGet(string url, string relayKey)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Timeout = 6000;
            request.ReadWriteTimeout = 6000;
            request.AllowAutoRedirect = false;
            request.KeepAlive = false;
            request.Proxy = null;
            request.UserAgent = "Codex-LAN-Switcher/2.8.2";
            if (!string.IsNullOrEmpty(relayKey))
            {
                request.Headers[HttpRequestHeader.Authorization] = "Bearer " + relayKey;
            }
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            {
                if ((int)response.StatusCode < 200 || (int)response.StatusCode >= 300)
                {
                    throw new WebException("HTTP " + (int)response.StatusCode, null,
                        WebExceptionStatus.ProtocolError, response);
                }
                using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
        }

        internal static string Explain(WebException exception)
        {
            HttpWebResponse response = exception.Response as HttpWebResponse;
            if (response != null)
            {
                int code = (int)response.StatusCode;
                response.Close();
                if (code == 401)
                {
                    return Lang.T("连接到了中转站，但密钥不正确（HTTP 401）。请向管理员核对客户端密钥。");
                }
                if (code == 503)
                {
                    return Lang.T("连接到了中转站，但服务暂时不可用（HTTP 503）。请确认主机上的中转服务、账号状态和上游连接 均正常。");
                }
                return Lang.T("中转站返回 HTTP ") + code + Lang.T("，配置尚未修改。");
            }

            if (exception.Status == WebExceptionStatus.Timeout)
            {
                return Lang.T("连接中转站超时。请确认两台电脑在同一局域网、主机服务正在运行，并检查主机 IP。");
            }
            if (exception.Status == WebExceptionStatus.ConnectFailure ||
                exception.Status == WebExceptionStatus.NameResolutionFailure)
            {
                return Lang.T("无法连接中转站。请确认地址、同一局域网、主机服务和防火墙设置。");
            }
            return Lang.T("中转连接检测失败：") + Program.SafeMessage(exception);
        }
    }

    internal static class TomlEditor
    {
        internal static string GetTopLevelValue(string text, string key)
        {
            string[] lines = SplitLines(text);
            Regex matcher = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=\\s*(.+?)\\s*$",
                RegexOptions.IgnoreCase);
            for (int index = 0; index < lines.Length; index++)
            {
                if (IsTableHeader(lines[index]))
                {
                    break;
                }
                Match match = matcher.Match(lines[index]);
                if (match.Success)
                {
                    return Unquote(match.Groups[1].Value);
                }
            }
            return string.Empty;
        }

        internal static string GetTableValue(string text, string tableName, string key)
        {
            string[] lines = SplitLines(text);
            string wantedHeader = "[" + tableName + "]";
            bool inside = false;
            Regex matcher = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=\\s*(.+?)\\s*$",
                RegexOptions.IgnoreCase);
            for (int index = 0; index < lines.Length; index++)
            {
                string trimmed = lines[index].Trim();
                if (IsTableHeader(lines[index]))
                {
                    inside = string.Equals(trimmed, wantedHeader, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inside)
                {
                    Match match = matcher.Match(lines[index]);
                    if (match.Success)
                    {
                        return Unquote(match.Groups[1].Value);
                    }
                }
            }
            return string.Empty;
        }

        internal static string SetTopLevelValue(string text, string key, string tomlValue)
        {
            string newline = DetectNewline(text);
            List<string> lines = new List<string>(SplitLines(text));
            Regex matcher = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=", RegexOptions.IgnoreCase);
            int firstHeader = FindFirstHeader(lines);
            for (int index = 0; index < firstHeader; index++)
            {
                if (matcher.IsMatch(lines[index]))
                {
                    lines[index] = key + " = " + tomlValue;
                    return JoinLines(lines, newline);
                }
            }

            int insertion = firstHeader;
            while (insertion > 0 && string.IsNullOrWhiteSpace(lines[insertion - 1]))
            {
                insertion--;
            }
            lines.Insert(insertion, key + " = " + tomlValue);
            if (insertion + 1 < lines.Count && IsTableHeader(lines[insertion + 1]))
            {
                lines.Insert(insertion + 1, string.Empty);
            }
            return JoinLines(lines, newline);
        }

        internal static string RemoveTopLevelValue(string text, string key)
        {
            string newline = DetectNewline(text);
            List<string> lines = new List<string>(SplitLines(text));
            Regex matcher = new Regex("^\\s*" + Regex.Escape(key) + "\\s*=", RegexOptions.IgnoreCase);
            int firstHeader = FindFirstHeader(lines);
            for (int index = firstHeader - 1; index >= 0; index--)
            {
                if (matcher.IsMatch(lines[index]))
                {
                    lines.RemoveAt(index);
                }
            }
            return JoinLines(lines, newline);
        }

        internal static List<string> GetTableBody(string text, string tableName)
        {
            string[] lines = SplitLines(text);
            string wantedHeader = "[" + tableName + "]";
            List<string> body = new List<string>();
            bool inside = false;
            for (int index = 0; index < lines.Length; index++)
            {
                string trimmed = lines[index].Trim();
                if (IsTableHeader(lines[index]))
                {
                    if (inside)
                    {
                        break;
                    }
                    inside = string.Equals(trimmed, wantedHeader, StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inside && !string.IsNullOrWhiteSpace(lines[index]))
                {
                    body.Add(lines[index]);
                }
            }
            return body;
        }

        internal static string SetTable(string text, string tableName, IList<string> body)
        {
            string without = RemoveTable(text, tableName);
            string newline = DetectNewline(without);
            List<string> lines = new List<string>(SplitLines(without));
            while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[lines.Count - 1]))
            {
                lines.RemoveAt(lines.Count - 1);
            }
            if (lines.Count > 0)
            {
                lines.Add(string.Empty);
            }
            lines.Add("[" + tableName + "]");
            for (int index = 0; index < body.Count; index++)
            {
                lines.Add(body[index]);
            }
            lines.Add(string.Empty);
            return JoinLines(lines, newline);
        }

        internal static string RemoveTable(string text, string tableName)
        {
            string newline = DetectNewline(text);
            List<string> lines = new List<string>(SplitLines(text));
            string wantedHeader = "[" + tableName + "]";
            for (int index = lines.Count - 1; index >= 0; index--)
            {
                if (!string.Equals(lines[index].Trim(), wantedHeader, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                int end = index + 1;
                while (end < lines.Count && !IsTableHeader(lines[end]))
                {
                    end++;
                }
                lines.RemoveRange(index, end - index);
                while (index > 0 && index < lines.Count &&
                       string.IsNullOrWhiteSpace(lines[index - 1]) && string.IsNullOrWhiteSpace(lines[index]))
                {
                    lines.RemoveAt(index);
                }
            }
            return JoinLines(lines, newline);
        }

        private static int FindFirstHeader(IList<string> lines)
        {
            for (int index = 0; index < lines.Count; index++)
            {
                if (IsTableHeader(lines[index]))
                {
                    return index;
                }
            }
            return lines.Count;
        }

        private static bool IsTableHeader(string line)
        {
            string trimmed = line.Trim();
            return (trimmed.StartsWith("[") && trimmed.EndsWith("]"));
        }

        private static string[] SplitLines(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return new string[0];
            }
            return Regex.Split(text, "\\r\\n|\\n|\\r");
        }

        private static string DetectNewline(string text)
        {
            if (text != null && text.IndexOf("\r\n", StringComparison.Ordinal) >= 0)
            {
                return "\r\n";
            }
            if (text != null && text.IndexOf('\n') >= 0)
            {
                return "\n";
            }
            return Environment.NewLine;
        }

        private static string JoinLines(IList<string> lines, string newline)
        {
            return string.Join(newline, new List<string>(lines).ToArray());
        }

        private static string Unquote(string value)
        {
            string result = value.Trim();
            int comment = FindUnquotedComment(result);
            if (comment >= 0)
            {
                result = result.Substring(0, comment).TrimEnd();
            }
            if (result.Length >= 2 && result[0] == '"' && result[result.Length - 1] == '"')
            {
                result = result.Substring(1, result.Length - 2);
                result = result.Replace("\\\"", "\"").Replace("\\\\", "\\");
            }
            return result;
        }

        private static int FindUnquotedComment(string value)
        {
            bool quoted = false;
            bool escaped = false;
            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (escaped)
                {
                    escaped = false;
                    continue;
                }
                if (character == '\\' && quoted)
                {
                    escaped = true;
                    continue;
                }
                if (character == '"')
                {
                    quoted = !quoted;
                }
                else if (character == '#' && !quoted)
                {
                    return index;
                }
            }
            return -1;
        }
    }

    internal sealed class CodexAppSession
    {
        internal bool WasRunning { get; set; }
        internal List<int> ProcessIds { get; private set; }
        internal List<int> WindowProcessIds { get; private set; }
        internal string ExecutablePath { get; set; }
        internal string AppUserModelId { get; set; }

        internal CodexAppSession()
        {
            ProcessIds = new List<int>();
            WindowProcessIds = new List<int>();
        }
    }

    internal static class CodexAppController
    {
        private const string FallbackAppUserModelId = "OpenAI.Codex_2p2nqsd0c76g0!App";

        internal static CodexAppSession Capture()
        {
            CodexAppSession session = new CodexAppSession();
            Process[] processes = new Process[0];
            try
            {
                processes = Process.GetProcesses();
                for (int index = 0; index < processes.Length; index++)
                {
                    Process process = processes[index];
                    string executablePath = TryGetExecutablePath(process);
                    if (!IsCodexDesktopProcess(process, executablePath))
                    {
                        continue;
                    }

                    session.ProcessIds.Add(process.Id);
                    if (TryHasMainWindow(process))
                    {
                        session.WindowProcessIds.Add(process.Id);
                    }
                    if (string.IsNullOrWhiteSpace(session.ExecutablePath) && !string.IsNullOrWhiteSpace(executablePath))
                    {
                        session.ExecutablePath = executablePath;
                        session.AppUserModelId = TryBuildAppUserModelId(executablePath);
                    }
                }
            }
            catch
            {
                // A process can disappear while Windows is being queried. Treat it as not running.
            }
            finally
            {
                for (int index = 0; index < processes.Length; index++)
                {
                    processes[index].Dispose();
                }
            }

            session.WasRunning = session.ProcessIds.Count > 0;
            return session;
        }

        internal static bool IsRunning()
        {
            return Capture().WasRunning;
        }

        internal static OperationResult CloseGracefully(CodexAppSession session, int timeoutMilliseconds)
        {
            if (session == null || !session.WasRunning)
            {
                return OperationResult.Ok(Lang.T("Codex 当前未运行。"));
            }

            if (session.WindowProcessIds.Count == 0)
            {
                return OperationResult.Fail(
                    Lang.T("检测到 Codex 后台进程，但没有找到可正常关闭的主窗口。"));
            }

            for (int index = 0; index < session.WindowProcessIds.Count; index++)
            {
                Process process = TryGetProcess(session.WindowProcessIds[index]);
                if (process == null)
                {
                    continue;
                }

                using (process)
                {
                    try
                    {
                        if (!process.HasExited && !process.CloseMainWindow())
                        {
                            return OperationResult.Fail(
                                Lang.T("检测到 Codex，但 Windows 无法向它发送正常关闭请求。"));
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // It exited between detection and the close request.
                    }
                    catch (Exception exception)
                    {
                        return OperationResult.Fail(Lang.T("无法正常关闭 Codex：") + Program.SafeMessage(exception));
                    }
                }
            }

            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeoutMilliseconds)
            {
                bool anyRunning = false;
                for (int index = 0; index < session.WindowProcessIds.Count; index++)
                {
                    if (IsProcessRunning(session.WindowProcessIds[index]))
                    {
                        anyRunning = true;
                        break;
                    }
                }

                if (!anyRunning)
                {
                    return OperationResult.Ok(Lang.T("Codex 已正常退出。"));
                }
                System.Threading.Thread.Sleep(100);
            }

            return OperationResult.Fail(
                Lang.T("等待 Codex 主窗口正常退出超过 ") +
                Math.Max(1, (int)Math.Ceiling(timeoutMilliseconds / 1000.0)).ToString(CultureInfo.InvariantCulture) +
                Lang.T(" 秒。"));
        }

        internal static OperationResult CloseForced(CodexAppSession session, int timeoutMilliseconds)
        {
            if (session == null || !session.WasRunning)
            {
                return OperationResult.Ok(Lang.T("Codex 当前未运行。"));
            }

            for (int index = 0; index < session.ProcessIds.Count; index++)
            {
                Process process = TryGetProcess(session.ProcessIds[index]);
                if (process == null)
                {
                    continue;
                }

                using (process)
                {
                    try
                    {
                        string currentPath = TryGetExecutablePath(process);
                        if (!process.HasExited && IsCodexDesktopProcess(process, currentPath))
                        {
                            process.Kill();
                        }
                    }
                    catch (InvalidOperationException)
                    {
                        // It exited between detection and the forced close.
                    }
                    catch (Exception exception)
                    {
                        return OperationResult.Fail(Lang.T("强制关闭 Codex 失败：") + Program.SafeMessage(exception));
                    }
                }
            }

            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeoutMilliseconds)
            {
                bool anyRunning = false;
                for (int index = 0; index < session.ProcessIds.Count; index++)
                {
                    if (IsProcessRunning(session.ProcessIds[index]))
                    {
                        anyRunning = true;
                        break;
                    }
                }
                if (!anyRunning)
                {
                    return OperationResult.Ok(Lang.T("Codex 已强制关闭。"));
                }
                System.Threading.Thread.Sleep(100);
            }

            return OperationResult.Fail(Lang.T("强制关闭后仍检测到 Codex 进程，请手动关闭后重试。"));
        }

        internal static OperationResult Launch(CodexAppSession session)
        {
            try
            {
                string appUserModelId = session == null ? null : session.AppUserModelId;
                if (string.IsNullOrWhiteSpace(appUserModelId))
                {
                    appUserModelId = FindInstalledAppUserModelId();
                }

                if (!string.IsNullOrWhiteSpace(appUserModelId))
                {
                    ProcessStartInfo startInfo = new ProcessStartInfo();
                    startInfo.FileName = "explorer.exe";
                    startInfo.Arguments = "shell:AppsFolder\\" + appUserModelId;
                    startInfo.UseShellExecute = true;
                    Process.Start(startInfo);
                    WaitBrieflyForStartup();
                    return OperationResult.Ok(Lang.T("已发送 Codex 启动请求。"));
                }

                string executablePath = session == null ? null : session.ExecutablePath;
                if (!string.IsNullOrWhiteSpace(executablePath) && File.Exists(executablePath))
                {
                    ProcessStartInfo startInfo = new ProcessStartInfo();
                    startInfo.FileName = executablePath;
                    startInfo.UseShellExecute = true;
                    Process.Start(startInfo);
                    WaitBrieflyForStartup();
                    return OperationResult.Ok(Lang.T("已启动 Codex。"));
                }

                return OperationResult.Fail(Lang.T("没有在这台电脑的开始菜单或安装目录中找到 Codex。"));
            }
            catch (Exception exception)
            {
                return OperationResult.Fail(Program.SafeMessage(exception));
            }
        }

        private static Process TryGetProcess(int processId)
        {
            try
            {
                return Process.GetProcessById(processId);
            }
            catch
            {
                return null;
            }
        }

        private static bool IsProcessRunning(int processId)
        {
            Process process = TryGetProcess(processId);
            if (process == null)
            {
                return false;
            }

            using (process)
            {
                try
                {
                    return !process.HasExited;
                }
                catch
                {
                    return false;
                }
            }
        }

        private static string TryGetExecutablePath(Process process)
        {
            try
            {
                return process.MainModule == null ? null : process.MainModule.FileName;
            }
            catch
            {
                return null;
            }
        }

        private static bool TryHasMainWindow(Process process)
        {
            try
            {
                return process.MainWindowHandle != IntPtr.Zero;
            }
            catch
            {
                return false;
            }
        }

        private static bool IsCodexDesktopProcess(Process process, string executablePath)
        {
            if (!string.IsNullOrWhiteSpace(executablePath) &&
                executablePath.IndexOf("\\WindowsApps\\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) >= 0 &&
                string.Equals(Path.GetFileName(executablePath), "ChatGPT.exe", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            try
            {
                string name = process.ProcessName;
                string title = process.MainWindowTitle;
                bool plausibleName = string.Equals(name, "Codex", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "ChatGPT", StringComparison.OrdinalIgnoreCase);
                return plausibleName && process.MainWindowHandle != IntPtr.Zero &&
                    title.IndexOf("Codex", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch
            {
                return false;
            }
        }

        private static string TryBuildAppUserModelId(string executablePath)
        {
            const string marker = "\\WindowsApps\\";
            int markerIndex = executablePath.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex < 0)
            {
                return null;
            }

            int packageStart = markerIndex + marker.Length;
            int packageEnd = executablePath.IndexOf('\\', packageStart);
            if (packageEnd <= packageStart)
            {
                return null;
            }

            string packageFullName = executablePath.Substring(packageStart, packageEnd - packageStart);
            int nameEnd = packageFullName.IndexOf('_');
            int publisherStart = packageFullName.LastIndexOf("__", StringComparison.Ordinal);
            if (nameEnd <= 0 || publisherStart < 0 || publisherStart + 2 >= packageFullName.Length)
            {
                return null;
            }

            string packageName = packageFullName.Substring(0, nameEnd);
            string publisherId = packageFullName.Substring(publisherStart + 2);
            return packageName + "_" + publisherId + "!App";
        }

        private static string FindInstalledAppUserModelId()
        {
            string discovered = TryFindAppUserModelIdWithPowerShell();
            return string.IsNullOrWhiteSpace(discovered) ? FallbackAppUserModelId : discovered;
        }

        private static string TryFindAppUserModelIdWithPowerShell()
        {
            try
            {
                string command = "$item=Get-StartApps | Where-Object {$_.AppID -like 'OpenAI.Codex_*!App'} | Select-Object -First 1; if($item){$item.AppID}";
                ProcessStartInfo startInfo = new ProcessStartInfo();
                startInfo.FileName = "powershell.exe";
                startInfo.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + command + "\"";
                startInfo.UseShellExecute = false;
                startInfo.CreateNoWindow = true;
                startInfo.RedirectStandardOutput = true;
                startInfo.RedirectStandardError = true;

                using (Process process = Process.Start(startInfo))
                {
                    string output = process.StandardOutput.ReadToEnd();
                    process.WaitForExit();
                    if (process.ExitCode == 0)
                    {
                        string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                        if (lines.Length > 0)
                        {
                            return lines[lines.Length - 1].Trim();
                        }
                    }
                }
            }
            catch
            {
                // The stable official package identity below remains a fallback.
            }
            return null;
        }

        private static void WaitBrieflyForStartup()
        {
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < 2000)
            {
                if (IsRunning())
                {
                    return;
                }
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    internal sealed class OperationResult
    {
        internal bool Success { get; private set; }
        internal string Message { get; private set; }

        internal static OperationResult Ok(string message)
        {
            return new OperationResult { Success = true, Message = message };
        }

        internal static OperationResult Fail(string message)
        {
            return new OperationResult { Success = false, Message = message };
        }
    }

    internal sealed class CodexStatus
    {
        internal string Provider { get; set; }
        internal string BaseUrl { get; set; }
        internal bool HasRelayKey { get; set; }
        internal bool HasAuthFile { get; set; }
        internal string ConfigPath { get; set; }
        internal bool HasAccountSnapshot { get; set; }
    }
}
