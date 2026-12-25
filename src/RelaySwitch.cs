using System;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CodexLanSwitcher
{
    // Keep the Windows desktop boundary separate from detection and file handling.
    // No restart, credential persistence, or MXC change is allowed before consent.
    internal interface IRelayHost
    {
        CommandState Probe(ProbeKind kind);
        CodexAppSession Capture();
        OperationResult Stop(CodexAppSession session);
        OperationResult Launch(CodexAppSession session);
        void SaveKey(string key);
    }

    internal sealed partial class MainForm
    {
        private readonly IRelayHost relayHost;
        private readonly LocalCommandProbe commandProbe;
        private bool relayCommitting;

        CommandState IRelayHost.Probe(ProbeKind kind) {return commandProbe.Run(kind);}
        CodexAppSession IRelayHost.Capture() {return CodexAppController.Capture();}
        OperationResult IRelayHost.Stop(CodexAppSession session) {return CloseCodexForSwitch(session);}
        OperationResult IRelayHost.Launch(CodexAppSession session) {return LaunchCodexWithLog(session);}
        void IRelayHost.SaveKey(string key) {CodexModeManager.StoreRelayKey(key);}

        private sealed class RelayOutcome
        {
            internal OperationResult Change, Launch;
            internal string Warning;
        }

        private RelayOutcome CommitRelay(CodexAppSession session,string url,string key,string catalog,
            RelayHealth check,bool repair)
        {
            var done=new RelayOutcome();
            bool stopped=false;
            try {
                check.RequireUnchanged(repair);
                var close=relayHost.Stop(session);
                if(!close.Success) {done.Change=close;return done;}
                stopped=true;
                SetOperationStage(repair?Lang.T("正在备份并启用 MXC…"):Lang.T("正在写入中转配置…"));
                done.Change=manager.SwitchRelayCore(url,key,catalog,relayHost.SaveKey,check,repair);
                AppendOperationLog(done.Change.Message);
                if(repair && done.Change.Success) {
                    SetOperationStage(Lang.T("正在用新配置复测命令…"));
                    AppendOperationLog(Lang.T("已写入 MXC 偏好，正在复测 Get-Location…"));
                    done.Warning=check.VerifyRepair(relayHost.Probe);
                    AppendOperationLog(done.Warning??Lang.T("已用新配置通过命令复测。"));
                }
            } catch(Exception ex) {
                done.Change=OperationResult.Fail(Program.SafeMessage(ex));
                if(repair && check.Written)done.Warning=check.UndoRepair(Lang.T("修复未完整完成"));
            } finally {
                if(stopped && (session.WasRunning || (done.Change!=null && done.Change.Success))) {
                    try {done.Launch=relayHost.Launch(session);}
                    catch {done.Launch=OperationResult.Fail(Lang.T("请从开始菜单手动启动 Codex。"));}
                }
            }
            return done;
        }

        private async void RelayButtonClick(object sender,EventArgs e)
        {
            if(!relayButton.Enabled || busySpinner.Active)return;
            bool showDiagnostics=false, validated=false;
            if(keyVisible) {
                keyVisible=false;
                keyBox.UseSystemPasswordChar=true;
                showKeyButton.Text=Lang.T("显示");
            }
            string key=keyBox.Text;
            if(String.IsNullOrWhiteSpace(key)) {
                try {
                    string saved=manager.GetStatus().BaseUrl;
                    string requested=baseUrlBox.Text.Trim().TrimEnd('/');
                    if(!String.IsNullOrWhiteSpace(saved) &&
                        String.Equals(saved.Trim().TrimEnd('/'),requested,StringComparison.OrdinalIgnoreCase))
                        key=manager.GetSavedRelayKey();
                } catch { }
            }
            if(String.IsNullOrWhiteSpace(key)) {
                SwitcherNotice.Tell(this,Lang.T("需要中转密钥"),Lang.T("首次连接或更换地址时，请输入该中转的客户端密钥。\r\n密钥不会写入 EXE 或 config.toml。"));
                return;
            }
            string url;
            try {url=CodexModeManager.NormalizeBaseUrl(baseUrlBox.Text);}
            catch(Exception ex){SwitcherNotice.Tell(this,Lang.T("请检查中转地址"),Program.SafeMessage(ex));return;}

            StartOperationLog(Lang.T("正在自动检测 Windows 命令…"));
            AppendOperationLog(Lang.T("开始检测本机命令，不读取聊天正文或图片。"));
            try {
                var health=await Task.Run(()=>RelayHealth.Inspect(manager.HomeDirectory,relayHost.Probe,SetOperationStage));
                if(Disposing||IsDisposed)return;
                AppendOperationLog(health.Detail);
                if(health.Blocked) {
                    SwitcherNotice.Tell(this,Lang.T("已停止切换"),health.Detail+Lang.T("\r\n\r\n未关闭 Codex，未写入设置。"));
                    return;
                }
                var session=relayHost.Capture();
                SetOperationStage(Lang.T("检测结束，等待确认…"));
                RelayChoice choice=RelayPrompt.Choose(this,health,session.WasRunning);
                if(choice==RelayChoice.Cancel || choice==RelayChoice.Diagnostics) {
                    showDiagnostics=choice==RelayChoice.Diagnostics;
                    AppendOperationLog(Lang.T("已取消切换，未关闭 Codex，未写入设置。"));
                    return;
                }
                bool repair=choice==RelayChoice.Repair;
                health.RequireUnchanged(repair);
                SetOperationStage(Lang.T("正在验证中转地址和密钥…"));
                AppendOperationLog(Lang.T("正在验证中转连接。验证成功后才会关闭 Codex。"));
                string catalog=null;
                validated=true;
                var validation=await Task.Run(()=>manager.ValidateRelay(url,key,out catalog));
                if(Disposing||IsDisposed)return;
                AppendOperationLog(validation.Message);
                if(!validation.Success) {
                    SwitcherNotice.Tell(this,Lang.T("中转连接失败"),validation.Message+Lang.T("\r\n\r\n未关闭 Codex，未更改配置或沙箱偏好。"));
                    return;
                }
                if(catalog!=null) {
                    SetOperationStage(Lang.T("正在核对 Codex 模型列表…"));
                    string catalogError=await Task.Run(()=>commandProbe.CheckCatalog(catalog));
                    if(Disposing||IsDisposed)return;
                    if(catalogError!=null) {
                        AppendOperationLog(catalogError);
                        SwitcherNotice.Tell(this,Lang.T("模型列表检查失败"),catalogError+Lang.T("\r\n\r\n未关闭 Codex，未更改配置或沙箱偏好。"));
                        return;
                    }
                }
                health.RequireUnchanged(repair);
                // Block closing the switcher only while the confirmed change is being committed.
                relayCommitting=true;
                RelayOutcome result=await Task.Run(()=>CommitRelay(session,url,key,catalog,health,repair));
                relayCommitting=false;
                if(Disposing||IsDisposed)return;
                if(!result.Change.Success) {
                    string text=result.Change.Message;
                    if(!String.IsNullOrEmpty(result.Warning))text+="\r\n\r\n"+result.Warning;
                    if(result.Launch!=null && !result.Launch.Success)text+=Lang.T("\r\n请手动打开 Codex。");
                    SwitcherNotice.Tell(this,Lang.T("切换未完成"),text);
                    return;
                }
                RefreshStatus();
                string status=repair && result.Warning==null?Lang.T("已切换中转，MXC 命令复测通过"):Lang.T("中转及生图已启用");
                ShowSuccessfulSwitch(status,result.Launch);
                if(result.Warning!=null) {
                    codexStateLabel.Text=Lang.T("●  中转已启用，命令修复未确认");
                    codexStateLabel.ForeColor=UiTheme.Warning;
                    SwitcherNotice.Tell(this,Lang.T("已切换中转，修复未确认"),result.Warning);
                }
            } catch(Exception ex) {
                if(!Disposing&&!IsDisposed)SwitcherNotice.Tell(this,Lang.T("切换已停止"),Program.SafeMessage(ex));
            } finally {
                relayCommitting=false;
                if(!Disposing&&!IsDisposed) {
                    if(validated)ClearKeyInput();
                    if(syncLabel.Text.StartsWith(Lang.T("执行中"))||syncLabel.Text.StartsWith(Lang.T("执行日志")))
                        syncLabel.Text=Lang.T("已停止  ·  ")+DateTime.Now.ToString("HH:mm:ss");
                    SetBusy(false,"");
                    RefreshMxcLabel();
                    if(showDiagnostics)OpenDiagnostics(this,EventArgs.Empty);
                }
            }
        }
    }
}
