using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace CodexLanSwitcher
{
    internal enum ProbeKind { Current, System, Mxc, Preferred }
    internal enum CommandState { NotRun, Passed, Launch1920, NotInstalled, Timeout, Unsupported, Policy, Failed }

    // A switch probes a fixed command in a private empty directory. No conversations,
    // command history or user prompts are parsed, and no model request is made.
    internal sealed class LocalCommandProbe
    {
        private readonly string home;
        private string cli;
        private static readonly string SystemShell = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
        private const string Marker = "CODEX_RELAY_LOCATION_OK";
        private const string ShellArguments = "-NoLogo -NoProfile -NonInteractive -Command \"" +
            "Microsoft.PowerShell.Management\\Get-Location -ErrorAction Stop | Out-Null; " +
            "if ($?) {Write-Output " + Marker + "} else {exit 1}\"";
        private const string Sandbox = "sandbox --include-managed-config --permission-profile :workspace -- ";

        internal LocalCommandProbe(string home) { this.home = home; }

        private static bool TrustedCli(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps") + "\\";
            return path.StartsWith(store, StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(path.Substring(store.Length),
                    @"^OpenAI\.Codex_[0-9.]+_x64__2p2nqsd0c76g0\\app\\resources\\codex\.exe\z",RegexOptions.IgnoreCase) &&
                File.Exists(path);
        }

        internal static string RunningCli()
        {
            string found = null;
            foreach (Process process in Process.GetProcessesByName("codex")) {
                using (process) {
                    if (found != null) continue;
                    try {
                        string path = process.MainModule.FileName;
                        if (TrustedCli(path)) found = path;
                    } catch { }
                }
            }
            return found;
        }

        private static string InstalledCli(string scratch, string home)
        {
            // Only use the store package registered to this user. Never run a
            // codex.exe or shell found through PATH, the project or a config file.
            const string query = "-NoLogo -NoProfile -NonInteractive -Command \"" +
                "$app=Get-AppxPackage -Name OpenAI.Codex -ErrorAction SilentlyContinue | " +
                "Where-Object {$_.PackageFamilyName -eq 'OpenAI.Codex_2p2nqsd0c76g0'} | Select-Object -First 1; " +
                "if($app) {Write-Output $app.InstallLocation}\"";
            string stdout, stderr;
            if (RunProcess(SystemShell,query,scratch,home,4500,out stdout,out stderr) != 0) return null;
            if (String.IsNullOrWhiteSpace(stdout)) return null;
            string path=Path.Combine(stdout.Trim(),@"app\resources\codex.exe");
            return TrustedCli(path) ? path : null;
        }

        private static int RunProcess(string exe,string args,string scratch,string home,int timeout,
            out string stdout,out string stderr)
        {
            stdout=stderr="";
            var start = new ProcessStartInfo {
                FileName=exe, Arguments=args, WorkingDirectory=scratch,
                UseShellExecute=false, CreateNoWindow=true, WindowStyle=ProcessWindowStyle.Hidden,
                RedirectStandardInput=true, RedirectStandardOutput=true, RedirectStandardError=true
            };
            start.EnvironmentVariables["CODEX_HOME"]=home;
            foreach(string variable in new[]{"OPENAI_API_KEY","CLIPROXY_API_KEY","CODEX_API_KEY"})
                start.EnvironmentVariables.Remove(variable);
            using (Process p=Process.Start(start)) {
                p.StandardInput.Close();
                var output=p.StandardOutput.ReadToEndAsync();
                var error=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(timeout)) {
                    try { if(!p.HasExited)p.Kill();p.WaitForExit(1500); } catch { }
                    return Int32.MinValue;
                }
                if(!Task.WaitAll(new Task[]{output,error},1500))return Int32.MinValue;
                stdout=output.Result;stderr=error.Result;
                return p.ExitCode;
            }
        }

        internal static CommandState Classify(int code,string stdout,string stderr)
        {
            if(code==Int32.MinValue)return CommandState.Timeout;
            if(code==0)
                return (stdout??"").Split('\n').Any(s=>s.Trim()==Marker)?CommandState.Passed:CommandState.Failed;
            string detail=(stderr??"")+"\n"+(stdout??"");
            if(Regex.IsMatch(detail,@"(?i)(disabled by|denied by policy|not allowed|requirements\.toml|blocked by policy)"))
                return CommandState.Policy;
            if(Regex.IsMatch(detail,@"(?i)\bCreateProcess(?:AsUser|WithLogon)?W\b[^\r\n]{0,64}\b(?:1920|0x80070780)\b|(?:\bos error|\bWinError)\s*[:=]?\s*1920\b"))
                return CommandState.Launch1920;
            if(Regex.IsMatch(detail,@"(?i)not supported|not available|unavailable|unrecognized (?:option|subcommand)|unexpected argument|unknown feature"))
                return CommandState.Unsupported;
            return CommandState.Failed;
        }

        // Have the installed client parse the proposed catalog before stopping
        // the desktop app. A schema error can otherwise look like a command failure.
        internal string CheckCatalog(string catalog)
        {
            if(String.IsNullOrWhiteSpace(catalog))return null;
            string scratch=null,file=null;
            try {
                if(!TrustedCli(cli))cli=RunningCli();
                if(cli==null)return null; // The regular model-list validation still applies.
                var dir=Path.Combine(Path.GetTempPath(),"CodexCatalog-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);scratch=dir;
                string candidate=Path.Combine(dir,"models.json");
                using(var output=new FileStream(candidate,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    file=candidate;
                    byte[] contents=new UTF8Encoding(false).GetBytes(catalog);
                    output.Write(contents,0,contents.Length);
                }
                string args="-c \"model_catalog_json=\\\""+file.Replace('\\','/')+"\\\"\" features list";
                string stdout,stderr;
                int result=RunProcess(cli,args,dir,home,5500,out stdout,out stderr);
                if(result==0)return null;
                if(Regex.IsMatch(stderr,@"(?i)model_catalog_json|model catalog"))
                    return Lang.T("当前 Codex 无法读取中转站提供的模型列表。请让中转站管理员检查目录格式。");
                if(result==Int32.MinValue)return Lang.T("模型列表检查超时，请稍后重试。");
                if(Regex.IsMatch(stderr,@"(?i)failed to load configuration|config\.toml"))
                    return Lang.T("当前 Codex 无法加载配置，请先在「排查与修复」中检查。");
                return null; // Some older clients do not implement features list.
            } catch {return Lang.T("无法在本机检查模型列表，请核对临时目录的写入权限后重试。");}
            finally {
                if(file!=null)try{File.Delete(file);}catch{}
                if(scratch!=null)try{Directory.Delete(scratch,false);}catch{}
            }
        }

        internal CommandState Run(ProbeKind kind)
        {
            string scratch=null;
            try {
                if(!MxcSetting.Active(home))return CommandState.Failed;
                string dir=Path.Combine(Path.GetTempPath(),"CodexSwitch-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(dir);scratch=dir;
                if(kind!=ProbeKind.System && !TrustedCli(cli)) {
                    cli=RunningCli()??InstalledCli(dir,home);
                    if(cli==null)return CommandState.NotInstalled;
                }
                string stdout,stderr;
                string exe=kind==ProbeKind.System?SystemShell:cli;
                string options=kind==ProbeKind.Mxc?"-c windows.sandbox=mxc ":
                    kind==ProbeKind.Preferred?"--enable prefer_mxc ":"";
                string command=kind==ProbeKind.System?ShellArguments:
                    options+Sandbox+"\""+SystemShell+"\" "+ShellArguments;
                int timeout=kind==ProbeKind.Current?10000:kind==ProbeKind.System?5500:16000;
                int code=RunProcess(exe,command,dir,home,timeout,out stdout,out stderr);
                return Classify(code,stdout,stderr);
            } catch { return CommandState.Failed; }
            finally { if(scratch!=null)try{Directory.Delete(scratch,false);}catch{} }
        }
    }

    // A failure after installing the model catalog must not leave an unusable
    // provider selected. Only revert bytes still identical to this operation.
    internal sealed class RelayFile
    {
        private readonly string path;
        private readonly byte[] before, expected;
        internal bool Applied {get;private set;}

        internal RelayFile(string file,string text)
        {
            path=file;
            before=Read();
            expected=new UTF8Encoding(false,true).GetBytes(text);
        }

        private byte[] Read()
        {
            var info=new FileInfo(path);
            if(!info.Exists)return null;
            if(info.Length>32L*1024*1024 || (info.Attributes & FileAttributes.ReparsePoint)!=0)
                throw new IOException(Lang.T("无法安全备份切换目标文件。"));
            return File.ReadAllBytes(path);
        }

        private bool Matches(byte[] data)
        {
            byte[] now=Read();
            return now==null?data==null:data!=null && now.SequenceEqual(data);
        }

        private void Replace(byte[] oldData,byte[] newData)
        {
            string temp=path+".stage-"+Guid.NewGuid().ToString("N");
            try {
                if(newData!=null) {
                    using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                        stream.Write(newData,0,newData.Length);
                }
                if(!Matches(oldData))throw new IOException(Lang.T("切换目标已被修改，已停止覆盖。"));
                if(newData==null)File.Delete(path);
                else if(oldData==null)File.Move(temp,path);
                else File.Replace(temp,path,null);
            } finally {if(File.Exists(temp))try{File.Delete(temp);}catch{}}
        }

        internal void Apply()
        {
            Replace(before,expected);
            Applied=true;
            if(!Matches(expected))throw new IOException(Lang.T("切换文件回读核验失败。"));
        }

        internal bool Restore()
        {
            if(!Applied)return true;
            try {Replace(expected,before);return Matches(before);}
            catch {return false;}
        }
    }

    internal sealed class RelayHealth
    {
        internal CommandState Current, SystemTest, Mxc, Preferred;
        internal string Detail;
        internal bool Blocked;
        internal bool CanRepair { get; private set; }
        internal bool Healthy { get {return Current==CommandState.Passed && !Blocked;} }
        internal bool Written {get;private set;}
        private readonly string home;
        private readonly byte[] source;
        private byte[] confirmed;

        private RelayHealth(string home,byte[] source) {this.home=home;this.source=source;}

        internal static RelayHealth Inspect(string home,Func<ProbeKind,CommandState> test,Action<string> stage)
        {
            byte[] config;
            try { config=MxcSetting.ConfigForCheck(home); }
            catch { return new RelayHealth(home,null){Blocked=true, Detail=Lang.T("无法安全读取当前配置，请核对 Codex 主目录和文件权限。")}; }
            var check=new RelayHealth(home,config);
            try {
                var text=config==null?"":new UTF8Encoding(false,true).GetString(config).TrimStart('\uFEFF');
                var tools=TomlEditor.GetTableBody(text,"mcp_servers.lan_images");
                if(tools.Count>0 && !tools.Contains("# managed by CodexLanSwitcher LAN images")) {
                    check.Blocked=true;
                    check.Detail=Lang.T("已有其他来源的 lan_images 工具。请先核对同名配置，切换器不会覆盖它。");
                    return check;
                }
            } catch {
                check.Blocked=true; check.Detail=Lang.T("无法解析当前配置，请核对 config.toml。"); return check;
            }

            try {
                stage(Lang.T("正在检查当前沙箱的命令启动能力…"));
                check.Current=test(ProbeKind.Current);
                if(check.Current==CommandState.Passed) {
                    check.Detail=Lang.T("本机命令检测通过。"); return check;
                }
                if(check.Current!=CommandState.Launch1920) {
                    check.Detail=Explain(check.Current); return check;
                }
                if(!MxcSetting.Active(home)) {
                    check.Detail=Lang.T("只能修复当前用户正在使用的本地 Codex 配置。"); return check;
                }
                if(!MxcSetting.CanAddPreference(config)) {
                    check.Detail=Lang.T("当前配置已优先使用 MXC，无法通过重复设置解决。"); return check;
                }
                stage(Lang.T("发现 Windows 1920，正在对照系统 PowerShell…"));
                check.SystemTest=test(ProbeKind.System);
                if(check.SystemTest!=CommandState.Passed) {
                    check.Detail=Lang.T("系统 PowerShell 也没有通过测试，请先检查 Windows 命令环境。"); return check;
                }
                stage(Lang.T("正在验证 MXC 沙箱…"));
                check.Mxc=test(ProbeKind.Mxc);
                if(check.Mxc!=CommandState.Passed) {
                    check.Detail=Lang.T("MXC 未通过测试，无法自动更改沙箱偏好。"); return check;
                }
                stage(Lang.T("正在验证临时启用 MXC 后的命令…"));
                check.Preferred=test(ProbeKind.Preferred);
                if(check.Preferred!=CommandState.Passed) {
                    check.Detail=Lang.T("MXC 可运行，但临时启用 prefer_mxc 后未通过复测。"); return check;
                }
                if(!check.Unchanged()) {
                    check.Blocked=true; check.Detail=Lang.T("检测期间配置发生变化，请重新点击「使用局域网中转」。"); return check;
                }
                check.CanRepair=true;
                check.Detail=Lang.T("当前沙箱无法启动命令。临时优先使用 MXC 后，Get-Location 已通过。");
            } catch(InvalidOperationException) {
                check.Detail=Lang.T("配置格式不适合自动修改 MXC 偏好。请在「排查与修复」中检查。");
            } catch {check.Detail=Lang.T("自动检测未完成，可在「排查与修复」中单独测试。");}
            return check;
        }

        static string Explain(CommandState state)
        {
            switch(state) {
                case CommandState.Timeout:return Lang.T("当前沙箱测试超时，未能确认命令能否启动。");
                case CommandState.NotInstalled:return Lang.T("未找到受支持的商店版 Codex。可打开 Codex 后再试。");
                case CommandState.Policy:return Lang.T("管理策略限制了这次测试，请联系设备管理员。");
                case CommandState.Unsupported:return Lang.T("本机 Codex 不支持当前测试方式。");
                default:return Lang.T("当前沙箱未通过命令测试，未确认是 Windows 1920。");
            }
        }

        internal bool Unchanged()
        {
            try {
                byte[] now=MxcSetting.ConfigForCheck(home);
                return source==null?now==null:now!=null && source.SequenceEqual(now);
            } catch {return false;}
        }
        internal void RequireUnchanged(bool repair)
        {
            if(Blocked || (repair && !CanRepair)) throw new InvalidOperationException(Lang.T("未通过自动修复检查。"));
            if(!Unchanged())throw new InvalidOperationException(Lang.T("配置有新改动，已停止切换，请重新检测。"));
        }
        internal void RecordWrite(string expected)
        {
            Written=true;
            confirmed=new UTF8Encoding(false,true).GetBytes(expected);
            if(!MatchesWritten())throw new IOException(Lang.T("配置写入后回读不一致，请核对当前配置和备份。"));
        }
        internal bool MatchesWritten()
        {
            if(!Written || confirmed==null)return false;
            try {
                byte[] now=MxcSetting.ConfigForCheck(home);
                return now!=null && now.SequenceEqual(confirmed);
            } catch {return false;}
        }
        internal string VerifyRepair(Func<ProbeKind,CommandState> probe)
        {
            if(!CanRepair||!MatchesWritten())return Lang.T("配置已变化，未能确认修复。请打开「排查与修复」检查。");
            bool passed=false;
            try {passed=probe(ProbeKind.Current)==CommandState.Passed;}catch{}
            if(!MatchesWritten())return Lang.T("复测期间配置已变化，已保留新改动。请打开「排查与修复」检查。");
            if(passed && MxcSetting.CanUndo(home))return null;
            return UndoRepair(Lang.T("MXC 设置复测未通过"));
        }
        internal string UndoRepair(string reason)
        {
            if(MatchesWritten() && MxcSetting.RestoreMatching(home,confirmed))
                return reason+Lang.T("，已撤销本次 MXC 更改。可在「排查与修复」中查看详情。");
            return reason+Lang.T("，未能安全撤销。请核对当前配置和 MXC 备份。");
        }
    }
}
