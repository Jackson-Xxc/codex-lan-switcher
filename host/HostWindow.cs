using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Codex LAN Host")]
[assembly: AssemblyDescription("Local management, usage statistics and device access")]
[assembly: AssemblyProduct("Codex LAN Host")]
[assembly: AssemblyVersion("2.8.2.0")]
[assembly: AssemblyFileVersion("2.8.2.0")]

namespace CodexLanSwitcher
{
    internal class HostState
    {
        public bool ok { get; set; }
        public bool running { get; set; }
        public string version { get; set; }
        public string panel_version { get; set; }
        public bool api { get; set; }
        public int relay { get; set; }
        public int dashboard { get; set; }
        public int models { get; set; }
        public bool usage { get; set; }
        public bool quota { get; set; }
        public string[] addresses { get; set; }
        public string lan { get; set; }
        public string error { get; set; }
    }

    internal static class HostProgram
    {
        [STAThread] static int Main(string[] args)
        {
            if(args.Length!=0) return 40;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new HostWindow());
            return 0;
        }

        internal static HostState Call(string command, string arg)
        {
            try {
                string root = AppDomain.CurrentDomain.BaseDirectory;
                if(!String.IsNullOrEmpty(arg) && (arg.Contains("\"") || arg.Contains("\r") || arg.Contains("\n")))
                    throw new ArgumentException();
                var start=new ProcessStartInfo(Path.Combine(root,@"runtime\python.exe"),
                    "-I -B host.py " + command + (String.IsNullOrEmpty(arg)?"":" \""+arg+"\"")) {
                    UseShellExecute=false, WorkingDirectory=root, RedirectStandardOutput=true,
                    StandardOutputEncoding=Encoding.UTF8, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden
                };
                start.EnvironmentVariables["CODEX_LAN_LANGUAGE"]=Lang.Code;
                using(var p=Process.Start(start)) {
                    if(!p.WaitForExit(52000))
                        return new HostState {error=Lang.T("后台响应较慢。请稍后点击「刷新状态」确认。")};
                    string text=p.StandardOutput.ReadToEnd();
                    var result=new JavaScriptSerializer().Deserialize<HostState>(text);
                    if(result!=null)return result;
                }
            } catch { }
            return new HostState {error=Lang.T("主机组件启动失败，请检查是否已完整解压，并确认目录有读写权限。")};
        }
    }

    internal sealed class HostWindow : Form
    {
        readonly Label status, subtitle, serviceInfo, usageInfo, lanHint, footer, serviceCaption;
        readonly PillButton refresh, admin, copy, view, quota, adapter, toggle, export, local, rotate, power;
        readonly List<PillButton> buttons = new List<PillButton>();
        HostState state = new HostState();
        string selected="";
        bool busy;

        Label TextAt(Control parent, string text, int x, int y, int w, int h, Font font, Color color)
        {
            var caption=new Label();
            DialogControls.Caption(parent,caption,text,x,y,w,h,font,color);
            return caption;
        }

        PillButton ActionAt(Control parent,string text,int x,int y,int w,int tone,EventHandler action)
        {
            var b=new PillButton();
            DialogControls.ActionAt(parent,b,text,x,y,w,38,tone);
            b.Click+=action;
            buttons.Add(b);
            return b;
        }

        void TitleButton(bool close)
        {
            var button = new SvgWindowButton("CodexLanSwitcher.Window"+(close?"Close":"Minimize")+".svg",close);
            button.SetBounds(close?738:696,5,38,30);
            button.AccessibleName=close?Lang.T("关闭控制台"):Lang.T("最小化");
            button.Click+=delegate { if(close)Close();else WindowState=FormWindowState.Minimized; };
            Controls.Add(button);
        }

        internal HostWindow()
        {
            SuspendLayout();
            Text=Lang.T("Codex 局域网中转主机");
            Font=UiTheme.BodyFont;
            AutoScaleMode=AutoScaleMode.Dpi;
            StartPosition=FormStartPosition.CenterScreen;
            ClientSize=new Size(780,670);
            FormBorderStyle=FormBorderStyle.None;
            BackColor=UiTheme.Canvas;
            MaximizeBox=false;
            DoubleBuffered=true;
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            var logo=new PictureBox {Image=AssetLoader.LoadPng("CodexLanSwitcher.AppIcon.png"),
                SizeMode=PictureBoxSizeMode.Zoom, Location=new Point(32,31), Size=new Size(54,54)};
            Controls.Add(logo);
            var title=TextAt(this,Lang.T("Codex 局域网中转主机"),99,24,470,42,UiTheme.TitleFont,UiTheme.Ink);
            subtitle=TextAt(this,Lang.T("正在检查端口和本地组件…"),102,64,448,24,UiTheme.SmallFont,UiTheme.Muted);
            status=TextAt(this,Lang.T("●  准备启动"),536,48,208,32,UiTheme.LabelFont,UiTheme.Mint);
            status.TextAlign=ContentAlignment.MiddleRight;
            MouseEventHandler drag=delegate(object sender, MouseEventArgs e) {
                if(e.Button==MouseButtons.Left) NativeWindowStyle.BeginWindowDrag(Handle);
            };
            foreach(Control c in new Control[]{this,logo,title,subtitle,status})c.MouseDown+=drag;
            TitleButton(true);TitleButton(false);
            buttons.Add(LanguageSwitch.Attach(this,delegate { Render(state); }));

            var upper=DialogControls.Card(this,32,103,716,215,UiTheme.Surface,18);
            serviceCaption=TextAt(upper,"LOCAL SERVICES",22,12,490,22,UiTheme.EyebrowFont,UiTheme.Blue);
            TextAt(upper,Lang.T("本机服务"),21,31,360,28,UiTheme.SectionFont,UiTheme.Ink);
            refresh=ActionAt(upper,Lang.T("刷新状态"),568,16,126,0,async delegate { await Run("status",""); });
            serviceInfo=TextAt(upper,Lang.T("正在启动中转…"),22,80,346,35,UiTheme.BodyFont,UiTheme.Text);
            usageInfo=TextAt(upper,Lang.T("正在连接统计库…"),22,142,346,35,UiTheme.BodyFont,UiTheme.Text);
            admin=ActionAt(upper,Lang.T("管理面板  ↗"),540,78,154,1,delegate { OpenPage(state.relay,"/management.html" + (String.IsNullOrEmpty(state.panel_version)?"":"?v="+Uri.EscapeDataString(state.panel_version))); });
            copy=ActionAt(upper,Lang.T("复制管理密码"),376,78,152,0,delegate { CopyAdmin(); });
            view=ActionAt(upper,Lang.T("用量统计  ↗"),540,140,154,2,delegate { OpenPage(state.dashboard,"/?lang="+Lang.Code); });
            quota=ActionAt(upper,Lang.T("开启额度查询"),376,140,152,0,async delegate {
                if(!state.quota && !SwitcherNotice.Ask(this,Lang.T("开启账号额度查询"),
                    Lang.T("每 5 分钟通过本机中转查询已接入的 Codex 账号额度。\r\n统计库只保存匿名额度窗口。可随时关闭，已采集的快照会保留。"),Lang.T("开启查询")))return;
                await Run("quota",state.quota?"off":"on");
            });

            var lower=DialogControls.Card(this,32,335,716,213,UiTheme.Surface,18);
            TextAt(lower,"LAN CONNECTION",22,12,322,22,UiTheme.EyebrowFont,UiTheme.Blue);
            TextAt(lower,Lang.T("设备接入"),21,31,318,28,UiTheme.SectionFont,UiTheme.Ink);
            lanHint=TextAt(lower,Lang.T("仅本机可用。选择可信的局域网地址后再开启共享。"),22,60,672,26,UiTheme.SmallFont,UiTheme.Muted);
            adapter=ActionAt(lower,Lang.T("选择网卡地址  ▾"),22,96,306,0,delegate { ChooseAdapter(); });
            toggle=ActionAt(lower,Lang.T("开启局域网"),341,96,164,1,async delegate {
                if(String.IsNullOrEmpty(state.lan)){
                    if(!SwitcherNotice.Ask(this,Lang.T("允许可信设备连接"),
                        Lang.T("将监听 ")+selected+":"+state.relay+Lang.T("，只接受持有客户端密钥的私网设备。\r\n使用明文 HTTP，请仅在受控网络内开启，勿转发到公网。\r\n本程序不改防火墙。仅在需要时放行可信设备，停止主机后共享会关闭。"),Lang.T("开启局域网")))return;
                    await Run("lan",selected);
                } else await Run("lan","off");
            });
            export=ActionAt(lower,Lang.T("导出局域网连接"),518,96,176,2,delegate { ExportFile(false); });
            local=ActionAt(lower,Lang.T("导出本机连接"),22,153,174,0,delegate { ExportFile(true); });
            rotate=ActionAt(lower,Lang.T("重置局域网密钥"),520,153,174,0,async delegate {
                if(SwitcherNotice.Ask(this,Lang.T("重置局域网密钥"),Lang.T("旧文件将无法建立新连接，已开始的请求可能继续。\r\n请重新导出文件并私下分发。本机密钥与管理密码保持不变。"),Lang.T("重置密钥")))
                    await Run("rotate","");
            });
            TextAt(lower,Lang.T("仅供当前主机上的切换器使用"),210,153,300,38,UiTheme.SmallFont,UiTheme.Muted);
            footer=TextAt(this,Lang.T("关闭控制台后，服务会继续运行。"),34,557,552,56,UiTheme.BodyFont,UiTheme.Muted);
            power=ActionAt(this,Lang.T("停止主机"),607,568,141,0,async delegate {
                if(!state.running || SwitcherNotice.Ask(this,Lang.T("停止当前中转主机"),Lang.T("正在进行的中转请求会中断。配置、账号授权和统计数据将保留。"),Lang.T("停止主机")))
                    await Run(state.running?"stop":"start","");
            });
            TextAt(this,"WINDOWS   /   HOST     2.8.2",34,624,310,18,UiTheme.EyebrowFont,UiTheme.Faint);
            var hint=TextAt(this,Lang.T("首次使用请复制管理密码，打开管理面板添加授权。"),305,621,439,27,UiTheme.SmallFont,UiTheme.Muted);
            hint.TextAlign=ContentAlignment.MiddleRight;
            Shown+=async delegate { await Run("start",""); };
            FormClosing+=delegate(object sender,FormClosingEventArgs e) { if(busy && e.CloseReason==CloseReason.UserClosing)e.Cancel=true; };
            FormClosed+=delegate { if(logo.Image!=null)logo.Image.Dispose(); };
            ResumeLayout(false);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWindowStyle.TryEnableRoundedCorners(Handle);
        }

        void ChooseAdapter()
        {
            var menu=new ContextMenuStrip {BackColor=UiTheme.Surface,ForeColor=UiTheme.Ink,ShowImageMargin=false,Font=UiTheme.BodyFont};
            foreach(var item in state.addresses??new string[0]) {
                string ip=item;
                menu.Items.Add(ip,null,delegate { selected=ip;Render(state); });
            }
            menu.Closed+=delegate { menu.Dispose(); };
            menu.Show(adapter,0,adapter.Height);
        }

        void OpenPage(int port,string path)
        {
            if(port<1024 || port>65535)return;
            try { Process.Start(new ProcessStartInfo("http://127.0.0.1:"+port+path){UseShellExecute=true}); }
            catch { SwitcherNotice.Tell(this,Lang.T("请手动打开浏览器"),"http://127.0.0.1:"+port+path); }
        }

        void CopyAdmin()
        {
            try {
                string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    @"CodexLanSwitcher\Host\private.json");
                var map=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
                Clipboard.SetText((string)map["admin_key"]);
                footer.Text=Lang.T("已复制管理密码，仅在本机面板粘贴。请勿转发，使用后清空剪贴板。");
            } catch { SwitcherNotice.Tell(this,Lang.T("复制未完成"),Lang.T("请检查剪贴板和实例目录权限，稍后重试。")); }
        }

        async void ExportFile(bool localOnly)
        {
            using(var save=new SaveFileDialog { Title=Lang.T("连接文件含密钥，请保存到私人目录"), Filter=Lang.T("连接文件 (*.json)|*.json"),
                InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                FileName=localOnly?"codex-local.json":"codex-lan.json",RestoreDirectory=true }) {
                if(save.ShowDialog(this)!=DialogResult.OK)return;
                if(File.Exists(save.FileName)) {
                    SwitcherNotice.Tell(this,Lang.T("请换一个文件名"),Lang.T("为了保留已有连接文件，请使用新的文件名。"));return;
                }
                await Run(localOnly?"local":"export",save.FileName);
            }
        }

        async Task Run(string cmd,string arg)
        {
            if(busy)return;
            busy=true;
            foreach(var b in buttons)b.Enabled=false;
            footer.Text=cmd=="start"?Lang.T("正在检查实例并连接后台服务…"):Lang.T("正在处理，请稍候…");
            var next=await Task.Run(()=>HostProgram.Call(cmd,arg));
            busy=false;
            if(IsDisposed || Disposing)return;
            if(next.ok && cmd!="local" && cmd!="export")state=next;
            Render(state);
            if(!next.ok) {
                footer.Text=next.error??Lang.T("操作失败，请刷新后重试。");
                footer.ForeColor=UiTheme.Warning;
            } else if(cmd=="local" || cmd=="export") {
                footer.Text=cmd=="local"?Lang.T("已导出本机连接。用本机切换器导入，请勿转发。"):Lang.T("已导出局域网连接。文件含密钥，请只交给获授权的设备。");
            } else if(cmd=="rotate")footer.Text=Lang.T("局域网密钥已重置。请重新导出连接文件。");
        }

        internal void Render(HostState data)
        {
            state=data;
            bool up=data.running, lan=!String.IsNullOrEmpty(data.lan);
            var ips=data.addresses??new string[0];
            if(lan)selected=data.lan;
            else if(Array.IndexOf(ips,selected)<0)selected=ips.Length>0?ips[0]:"";
            serviceCaption.Text=up && !String.IsNullOrEmpty(data.panel_version)
                ? "LOCAL SERVICES     /     CPAMC  v"+data.panel_version : "LOCAL SERVICES";
            status.Text=up?(lan?Lang.T("●  局域网已开启"):Lang.T("●  仅本机运行")):Lang.T("○  主机已停止");
            status.ForeColor=up?UiTheme.Mint:UiTheme.Muted;
            subtitle.Text=!up?Lang.T("启动后将恢复本实例的配置和用量数据。"):!data.api?Lang.T("中转接口需要检查，请打开管理面板。"):
                data.models==0?Lang.T("暂无可用模型。请在管理面板完成账号授权。"):Lang.T("已读取 ")+data.models+Lang.T(" 个模型。请按需导出连接文件。");
            serviceInfo.Text=up?Lang.T("中转接口     127.0.0.1:")+data.relay+"   /v1":Lang.T("中转接口     已停止");
            usageInfo.Text=up?Lang.T("用量统计     127.0.0.1:")+data.dashboard+"   "+(data.usage?Lang.T("采集中"):Lang.T("待检查")):Lang.T("用量统计     已停止");
            lanHint.Text=!up?Lang.T("启动主机后可选择当前设备的私有 IPv4 地址。"):lan?
                Lang.T("当前地址    http://")+selected+":"+data.relay+Lang.T("/v1     ·     连接文件含密钥，请私下发送。"):
                ips.Length==0?Lang.T("未发现可用的私有 IPv4 地址。可以先导出本机连接。"):Lang.T("仅本机可用。请确认下方地址属于受信任的网络。");
            adapter.Text=selected.Length>0?selected+"    ▾":Lang.T("无可用网卡");
            toggle.Text=lan?Lang.T("关闭局域网"):Lang.T("开启局域网");
            quota.Text=data.quota?Lang.T("关闭额度查询"):Lang.T("开启额度查询");
            power.Text=up?Lang.T("停止主机"):Lang.T("启动主机");
            foreach(var b in buttons){b.Enabled=up;b.AccessibleName=b.Text;}
            foreach(var b in buttons) if(b.Name=="languageButton")b.Enabled=true;
            power.Enabled=refresh.Enabled=true;
            adapter.Enabled=up && !lan && ips.Length>0;
            toggle.Enabled=up && (lan || selected.Length>0);
            export.Enabled=up && lan;
            footer.ForeColor=UiTheme.Muted;
            footer.Text=up?Lang.T("关闭控制台后，服务会继续运行。停止主机将同时关闭局域网接入。"):Lang.T("当前主机已停止。配置、授权和统计数据保留在本机。");
            Version runningVersion;
            if(up && Version.TryParse(data.version,out runningVersion) &&
                runningVersion.CompareTo(new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3)))<0) {
                footer.ForeColor=UiTheme.Warning;
                footer.Text=Lang.T("旧版服务仍在运行。请等请求结束，在此点击「停止主机」，再点「启动主机」加载新版管理面板。");
            }
        }
    }
}
