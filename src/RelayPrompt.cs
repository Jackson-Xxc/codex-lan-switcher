using System;
using System.Drawing;
using System.Windows.Forms;

namespace CodexLanSwitcher
{
    internal enum RelayChoice { Cancel, SwitchOnly, Repair, Diagnostics }

    internal sealed class RelayPrompt : Form
    {
        readonly PillButton cancel=new PillButton(),alternative=new PillButton(),confirm=new PillButton();
        RelayChoice selected=RelayChoice.Cancel;

        private static void TextAt(Control parent,string text,int x,int y,int width,int height,Font font,Color color)
        {
            DialogControls.Caption(parent,new Label(),text,x,y,width,height,font,color);
        }

        private static void CheckItem(Control parent,int x,string label,CommandState state)
        {
            Color color=state==CommandState.NotRun?UiTheme.Muted:state==CommandState.Passed?UiTheme.GreenInk:UiTheme.Warning;
            string value;
            switch(state) {
                case CommandState.Passed:value=Lang.T("通过");break;
                case CommandState.Launch1920:value=Lang.T("错误 1920");break;
                case CommandState.Timeout:value=Lang.T("检测超时");break;
                case CommandState.NotInstalled:value=Lang.T("未找到程序");break;
                case CommandState.Policy:value=Lang.T("受策略限制");break;
                case CommandState.Unsupported:value=Lang.T("暂不支持");break;
                case CommandState.NotRun:value=Lang.T("未测试");break;
                default:value=Lang.T("未通过");break;
            }
            TextAt(parent,label,x,10,148,25,UiTheme.SmallFont,UiTheme.Muted);
            TextAt(parent,value,x,35,148,30,UiTheme.SectionFont,color);
        }

        RelayPrompt(RelayHealth check,bool running)
        {
            SuspendLayout();
            bool repair=check.CanRepair;
            Text=check.Current==CommandState.Launch1920?Lang.T("检测到 Windows 1920"):
                check.Current==CommandState.Failed?Lang.T("本机命令检测未通过"):Lang.T("本机命令检测未完成");
            AccessibleName=Text;
            BackColor=UiTheme.Canvas;ForeColor=UiTheme.Ink;Font=UiTheme.BodyFont;
            AutoScaleMode=AutoScaleMode.Dpi;
            ClientSize=new Size(578,383);
            StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.None;
            DoubleBuffered=true;ShowInTaskbar=false;
            var mark=new PictureBox {Image=AssetLoader.LoadPng("CodexLanSwitcher.AppIcon.png"),
                SizeMode=PictureBoxSizeMode.Zoom, Location=new Point(21,17),Size=new Size(35,35)};
            Controls.Add(mark);
            var heading=new Label();
            DialogControls.Caption(this,heading,Text,64,14,480,38,UiTheme.SectionFont,UiTheme.Ink);
            MouseEventHandler drag=delegate(object sender,MouseEventArgs e) {
                if(e.Button==MouseButtons.Left)NativeWindowStyle.BeginWindowDrag(Handle);
            };
            mark.MouseDown+=drag;heading.MouseDown+=drag;MouseDown+=drag;
            HandleCreated+=delegate{NativeWindowStyle.TryEnableRoundedCorners(Handle);};
            FormClosed+=delegate{if(mark.Image!=null){mark.Image.Dispose();mark.Image=null;}};

            var checks=DialogControls.Card(this,22,65,534,77,UiTheme.Surface,14);
            CheckItem(checks,16,Lang.T("当前沙箱"),check.Current);
            CheckItem(checks,192,Lang.T("系统 PowerShell"),check.SystemTest);
            CheckItem(checks,368,check.Preferred!=CommandState.NotRun?Lang.T("优先使用 MXC"):Lang.T("MXC 沙箱"),
                check.Preferred!=CommandState.NotRun?check.Preferred:check.Mxc);
            TextAt(this,check.Detail,24,149,528,43,UiTheme.BodyFont,UiTheme.Ink);
            string detail=repair?
                Lang.T("修复会备份配置、优先使用 MXC 并复测。可在「排查与修复」中恢复。\r\nMXC 的文件和网络隔离方式有所不同，仍受设备策略约束。"):
                Lang.T("暂时无法自动修复。可以打开「排查与修复」继续检查。\r\n选择「仅切换中转」会保留当前沙箱偏好。");
            var explanation=DialogControls.Card(this,22,193,534,71,UiTheme.Surface,12);
            TextAt(explanation,detail,14,6,506,59,UiTheme.BodyFont,UiTheme.Text);
            TextAt(this,running?
                Lang.T("切换会重启 Codex 并中断任务，必要时会结束残留进程。请先保存工作。"):
                Lang.T("切换后将自动打开 Codex。请新建对话使用新配置。"),24,273,530,36,
                UiTheme.SmallFont,running?UiTheme.Warning:UiTheme.Muted);

            DialogControls.ActionAt(this,cancel,Lang.T("取消"),22,321,94,40,0);
            DialogControls.ActionAt(this,alternative,repair?Lang.T("仅切换"):Lang.T("打开排查"),269,321,111,40,0);
            DialogControls.ActionAt(this,confirm,repair?Lang.T("一键修复并切换"):Lang.T("仅切换中转"),390,321,166,40,1);
            cancel.DialogResult=DialogResult.Cancel;
            alternative.Click+=delegate {selected=repair?RelayChoice.SwitchOnly:RelayChoice.Diagnostics;DialogResult=DialogResult.OK;};
            confirm.Click+=delegate {selected=repair?RelayChoice.Repair:RelayChoice.SwitchOnly;DialogResult=DialogResult.OK;};
            CancelButton=cancel;ActiveControl=cancel;
            ResumeLayout(false);
        }

        internal static RelayChoice Choose(Form owner,RelayHealth check,bool running)
        {
            if(check.Healthy) {
                string message=Lang.T("本机命令检测通过。当前沙箱已成功运行 Get-Location。\r\n\r\n");
                message+=running?
                    Lang.T("切换会中断正在进行的任务。请先保存工作，等任务完成。\r\n\r\n中转连接验证通过后，将关闭并重启 Codex。如果未能及时退出，切换器会结束其残留进程。"):
                    Lang.T("中转连接验证通过后，将切换配置并自动打开 Codex。");
                message+=Lang.T("\r\n\r\n请新建对话使用新配置，旧对话可能继续使用原连接。");
                return SwitcherNotice.Ask(owner,Lang.T("切换到局域网中转"),message,Lang.T("确认切换"))?
                    RelayChoice.SwitchOnly:RelayChoice.Cancel;
            }
            using(var prompt=new RelayPrompt(check,running))
                return prompt.ShowDialog(owner)==DialogResult.OK?prompt.selected:RelayChoice.Cancel;
        }
    }
}
