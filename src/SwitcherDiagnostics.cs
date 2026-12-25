using System;
using System.Drawing;
using System.Windows.Forms;
using CodexLanSwitcher;

internal sealed partial class ClientCheck
{
    readonly Label preference=new Label(), empty=new Label(), hint=new Label();
    readonly PillButton back=new PillButton();
    readonly BusySpinner progress=new BusySpinner();
    void LayoutIntegrated()
    {
        SuspendLayout();
        Text=Lang.T("排查与修复 · Codex 局域网中转切换器");
        Font=UiTheme.BodyFont;BackColor=UiTheme.Canvas;ForeColor=UiTheme.Ink;
        ShowInTaskbar=false;FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;
        StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.Dpi;
        ClientSize=new Size(974,674);
        var logo=new PictureBox {Image=AssetLoader.LoadPng("CodexLanSwitcher.AppIcon.png"),
            SizeMode=PictureBoxSizeMode.Zoom,Location=new Point(25,20),Size=new Size(44,44)};
        Controls.Add(logo);
        DialogControls.Caption(this,head,Lang.T("排查与修复"),82,10,500,38,UiTheme.TitleFont,UiTheme.Ink);
        DialogControls.Caption(this,info,Lang.T("在本机测试 Windows 命令，检查会话并找回图片。"),84,47,650,22,UiTheme.SmallFont,UiTheme.Muted);
        DialogControls.ActionAt(this,back,Lang.T("返回切换器"),827,22,121,38,0);
        back.DialogResult=DialogResult.Cancel;CancelButton=back;
        MouseEventHandler drag=delegate(object sender,MouseEventArgs e){
            if(e.Button==MouseButtons.Left && (sender!=this || e.Y<80))NativeWindowStyle.BeginWindowDrag(Handle);
        };
        head.MouseDown+=drag;info.MouseDown+=drag;logo.MouseDown+=drag;MouseDown+=drag;
        HandleCreated+=delegate{NativeWindowStyle.TryEnableRoundedCorners(Handle);};
        FormClosed+=delegate{if(logo.Image!=null){logo.Image.Dispose();logo.Image=null;}};

        var health=DialogControls.Card(this,24,83,926,85,UiTheme.Surface,16);
        DialogControls.Caption(health,new Label(),Lang.T("Windows 命令"),20,13,137,28,UiTheme.SectionFont,UiTheme.Ink);
        DialogControls.Caption(health,new Label(),Lang.T("1920 排查"),157,15,98,24,UiTheme.LabelFont,UiTheme.GreenInk);
        DialogControls.Caption(health,preference,"",21,43,382,27,UiTheme.SmallFont,UiTheme.Muted);
        DialogControls.ActionAt(health,probe,Lang.T("系统对照测试"),450,22,136,41,0);
        DialogControls.ActionAt(health,mxc,Lang.T("测试 MXC 沙箱"),598,22,144,41,1);
        DialogControls.ActionAt(health,setting,Lang.T("优先使用 MXC"),754,22,152,41,2);
        probe.AccessibleDescription=Lang.T("用系统 PowerShell 运行一次 Get-Location");
        mxc.AccessibleDescription=Lang.T("在本机 MXC 沙箱内运行一次 Get-Location，不更改用户设置");

        DialogControls.Caption(this,new Label(),Lang.T("近 7 天会话"),26,186,99,36,UiTheme.LabelFont,UiTheme.Muted);
        sessions.SetBounds(125,184,435,40);sessions.AccessibleName=Lang.T("本机会话，按最近更新时间排序");Controls.Add(sessions);
        DialogControls.ActionAt(this,check,Lang.T("检查所选"),572,184,116,40,1);
        DialogControls.ActionAt(this,refresh,Lang.T("刷新列表"),700,184,108,40,0);
        DialogControls.ActionAt(this,selectHome,Lang.T("选择主目录"),820,184,130,40,0);

        var left=DialogControls.Card(this,24,240,520,381,UiTheme.Surface,16);
        DialogControls.Caption(left,title,Lang.T("排查摘要"),18,12,200,34,UiTheme.SectionFont,UiTheme.Ink);
        DialogControls.ActionAt(left,copy,Lang.T("复制脱敏摘要"),373,12,130,32,0);
        var report=DialogControls.Card(left,16,55,488,309,UiTheme.InputSurface,12);
        summary.Multiline=true;summary.ReadOnly=true;summary.ScrollBars=ScrollBars.None;
        summary.Font=UiTheme.BodyFont;summary.ForeColor=UiTheme.Text;summary.BackColor=UiTheme.InputSurface;
        summary.BorderStyle=BorderStyle.None;summary.AccessibleName=Lang.T("本机排查结果");
        summary.SetBounds(13,12,454,286);report.Controls.Add(summary);
        summary.Rail.SetBounds(469,11,10,286);report.Controls.Add(summary.Rail);

        var right=DialogControls.Card(this,558,240,392,381,UiTheme.Surface,16);
        DialogControls.Caption(right,imageHint,Lang.T("图片找回"),18,12,107,34,UiTheme.SectionFont,UiTheme.Ink);
        DialogControls.Caption(right,hint,"",121,12,109,34,UiTheme.SmallFont,UiTheme.Muted);
        DialogControls.ActionAt(right,save,Lang.T("导出所选 PNG"),238,12,138,32,2);
        var list=DialogControls.Card(right,16,55,360,103,UiTheme.InputSurface,11);
        photos.SetBounds(3,3,354,97);photos.AccessibleName=Lang.T("可导出的 PNG");list.Controls.Add(photos);
        var display=DialogControls.Card(right,16,169,360,195,UiTheme.InputSurface,11);
        view.SizeMode=PictureBoxSizeMode.Zoom;view.BackColor=UiTheme.InputSurface;
        view.SetBounds(8,7,344,181);display.Controls.Add(view);
        DialogControls.Caption(display,empty,Lang.T("选择会话并检查后，可在这里预览图片。"),10,65,340,60,UiTheme.BodyFont,UiTheme.Muted);
        empty.TextAlign=ContentAlignment.MiddleCenter;empty.BringToFront();
        progress.SetBounds(26,640,18,18);progress.Visible=false;Controls.Add(progress);
        DialogControls.Caption(this,note,Lang.T("仅在本机检查。未保存的图片请先导出，再重启 Codex。"),26,631,919,34,UiTheme.SmallFont,UiTheme.Muted);
        progress.BringToFront();setting.Enabled=false;
        ResumeLayout(false);
    }
    void RenderState()
    {
        if(IsDisposed)return;
        progress.Visible=busy;progress.Active=busy;
        note.Left=busy?54:26;note.Width=ClientSize.Width-note.Left-24;
        back.Enabled=!writing;
        copy.Enabled=!busy&&(original.Length>0 || probeResult.Length>0 || mxcResult.Length>0);
        probe.Enabled=!busy;
        mxc.Enabled=!busy&&MxcSetting.Active(home);
        check.Enabled=!busy&&sessions.SelectedItem!=null;
        save.Enabled=!busy&&photos.SelectedItem!=null&&view.Image!=null;
        hint.Text=photos.Items.Count==0?"":photos.Items.Count+Lang.T(" 张 PNG");
        empty.Visible=view.Image==null;
        view.Visible=view.Image!=null;
        summary.SyncRail();
        empty.Text=busy?Lang.T("正在检查…"):original.Length==0?Lang.T("选好会话后，点击「检查所选」。"):Lang.T("本次检查没有可预览的 PNG。");
        if (busy) {setting.Enabled=false; return;}
        string pref=MxcSetting.PreferenceLabel(home);
        preference.Text=pref+(MxcSetting.Active(home)?"":Lang.T("（仅检查其他目录）"));
        bool configured=pref==Lang.T("沙箱偏好  ·  优先使用 MXC");
        setting.Text=undoMode?Lang.T("恢复原设置"):configured?Lang.T("已设为优先"):Lang.T("优先使用 MXC");
        setting.AccessibleName=setting.Text;
        setting.Enabled=undoMode||(!configured&&canApply&&MxcSetting.Active(home));
    }
}
