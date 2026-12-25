using CheckButton=CodexLanSwitcher.PillButton;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Map=System.Collections.Generic.Dictionary<string,object>;

internal sealed class SessionChoice {
    internal readonly string PathName;
    internal readonly DateTime Modified;
    internal readonly string Label,Start,FileSize;
    internal SessionChoice(FileInfo f){
        PathName=f.FullName; Modified=f.LastWriteTime;
        var m=Regex.Match(f.Name,@"^rollout-(\d{4}-\d\d-\d\d)T(\d\d)-(\d\d)-(\d\d)");
        Start=(m.Success?m.Groups[1].Value+" "+m.Groups[2].Value+":"+m.Groups[3].Value+":"+m.Groups[4].Value:Lang.T("开始时间未知"));
        FileSize=f.Length<104858?Math.Max(1,(long)Math.Ceiling(f.Length/1024d))+" KB":(f.Length/1048576d).ToString("0.0")+" MB";
        Label=Start+
            Lang.T("    最近更新 ")+Modified.ToString("MM-dd HH:mm:ss")+"    "+(f.Length/1048576d).ToString("0.0")+" MB";
    }
    public override string ToString(){return Label;}
    internal static SessionChoice[] Recent(string home){
        var entries=new List<SessionChoice>();
        var baseDir=new DirectoryInfo(Path.Combine(home,"sessions"));
        if(!baseDir.Exists)return entries.ToArray();
        var work=new Stack<DirectoryInfo>();
        work.Push(baseDir);
        var since=DateTime.Now.AddDays(-7);
        while(work.Count>0){
            var dir=work.Pop();
            try {
                foreach(var d in dir.GetDirectories())
                    if((d.Attributes & FileAttributes.ReparsePoint)==0 && Regex.IsMatch(d.Name,@"^\d{1,4}$"))work.Push(d);
                foreach(var f in dir.GetFiles("rollout-*.jsonl"))
                    if((f.Attributes & FileAttributes.ReparsePoint)==0 && f.LastWriteTime>=since)entries.Add(new SessionChoice(f));
            }catch(UnauthorizedAccessException){}catch(IOException){}
        }
        return entries.OrderByDescending(x=>x.Modified).ToArray();
    }
}

internal sealed class Evidence {
    internal readonly Scan Pictures=new Scan();
    readonly JavaScriptSerializer parser=new JavaScriptSerializer{MaxJsonLength=64*1024*1024,RecursionLimit=96};
    readonly Dictionary<string,int> signals=new Dictionary<string,int>();
    string first="",last="",sandbox="",lastIssue="";
    int locationFails;
    int calls,ok,errors,denials,unknown,skipped,commands,failed,patchDenied,declared,attempted,skillReads;
    bool canceled;
    DateTime issueTime;
    DateTime recent;
    string appVersion="";

    internal string Report;
    static object Val(Map m,string k){object v;return m!=null&&m.TryGetValue(k,out v)?v:null;}
    static string S(Map m,string k){return Val(m,k) as string??"";}
    static Map Sub(Map m,string k){return Val(m,k) as Map;}
    static bool Has(string x,string p){return x.IndexOf(p,StringComparison.OrdinalIgnoreCase)>=0;}
    static string Cat(string s){
        if(Regex.IsMatch(s,@"(?i)CreateProcess(?:AsUser|WithLogon)?W[^\r\n]{0,65}\b1920\b"))return Has(s,"CreateProcessWithLogonW")?Lang.T("CreateProcessWithLogonW 失败 1920"):Lang.T("Windows 创建进程失败 1920");
        if(Regex.IsMatch(s,@"(?i)(?:WinError|os error|error code|错误码?)\s*[:：]?\s*1920\b"))return Lang.T("文件访问错误 1920（未定位具体进程）");
        if(Has(s,"CreateProcessWithLogonW failed")||Has(s,"CreateProcessAsUserW")||Has(s,"CreateProcessW failed"))return Lang.T("Windows 创建进程失败");
        if(Has(s,"sandbox: setup")||Has(s,"windows sandbox: runner error")||Has(s,"sandbox setup failed")||Has(s,"sandbox initialization failed"))return Lang.T("沙箱初始化或运行器失败");
        if(Has(s,"PathNotFound")||Has(s,"ItemNotFoundException")||Has(s,"Cannot find path")||Has(s,"找不到路径")||Has(s,"No such file or directory")||Has(s,"系统找不到指定的文件"))return Lang.T("指定路径或文件未找到");
        if(Has(s,"CommandNotFoundException")||Has(s,"is not recognized as the name")||Has(s,"无法将")&&Has(s,"识别为"))return Lang.T("命令未找到");
        if(Has(s,"user rejected")||Has(s,"declined")||Has(s,"blocked by policy")||Has(s,"approval is unavailable")||Has(s,"拒绝执行"))return Lang.T("执行被拒绝或未获批准");
        if(Has(s,"UnauthorizedAccess")||Has(s,"permission denied")||Has(s,"Access is denied")||Has(s,"拒绝访问")||Has(s,"访问被拒绝")||Has(s,"EACCES")||Has(s,"EPERM"))return Lang.T("操作系统拒绝访问");
        if(Has(s,"timed out")||Has(s,"timeout")||Has(s,"超时"))return Lang.T("执行超时");
        if(Has(s,"PSSecurityException")||Has(s,"execution policies"))return Lang.T("PowerShell 执行策略限制");
        return "";
    }
    void Flag(string why,string time){
        if(why=="")return;
        if(!signals.ContainsKey(why))signals.Add(why,0);
        signals[why]++;
        if(why.Contains("1920"))issueTime=recent;
        lastIssue=time+Environment.NewLine+why;
    }
    static string JsonCommand(Map m){
        var cmd=Val(m,"command") as IList;
        return cmd==null?S(m,"command"):String.Join(" ",cmd.Cast<object>().OfType<string>());
    }
    static string TextParts(object val){
        if(val is string)return (string)val;
        var parts=val as IList;
        if(parts==null)return "";
        return String.Join("\n",parts.Cast<object>().Select(x=>S(x as Map,"text")).Where(x=>x.Length>0));
    }
    void Parse(string line){
        if(line.Length>64*1024*1024){skipped++;return;}
        if(!line.Contains("session_meta")&&!line.Contains("CommandExecution")&&!line.Contains("McpToolCall")&&!line.Contains("FileChange")&&
           !line.Contains("exec_command_end")&&!line.Contains("function_call_output")&&!line.Contains("custom_tool_call_output")&&
           !line.Contains("patch_apply_end")&&!line.Contains("mcp_tool_call_end")&&!line.Contains("lan_images")&&
           !line.Contains("turn_context")&&!line.Contains("image_gen.generation")&&!line.Contains("image_generation_")&&
           !line.Contains("UserMessage")&&!line.Contains("task_started")&&!line.Contains("task_complete"))return;
        var root=parser.Deserialize<Map>(line);
        var p=Sub(root,"payload");
        if(p==null)return;
        string top=S(root,"type"),type=S(p,"type");
        DateTimeOffset ts;
        string tm=DateTimeOffset.TryParse(S(root,"timestamp"),out ts)?ts.LocalDateTime.ToString("MM-dd HH:mm:ss"):"";
        if(top=="session_meta"&&Regex.IsMatch(S(p,"cli_version"),@"^\d{1,4}\.\d{1,4}\.\d{1,4}([-.][a-z0-9]{1,8}){0,4}$"))appVersion=S(p,"cli_version");
        if(tm!="")recent=ts.LocalDateTime;
        if(first=="")first=tm;
        if(tm!="")last=tm;
        if(top=="turn_context"){
            string mode=S(Sub(p,"sandbox_policy"),"type");
            if(mode=="read-only"||mode=="workspace-write"||mode=="danger-full-access"||mode=="external-sandbox")sandbox=mode;
        }
        if((top=="world_state" || (top=="response_item"&&S(p,"role")=="developer"))&&line.Contains("mcp__lan_images")&&line.Contains("generate_or_edit_image"))declared++;
        if(top=="response_item"&&(type=="custom_tool_call"||type=="function_call")&&line.Contains("mcp__lan_images__generate_or_edit_image"))attempted++;
        var item=Sub(p,"item");
        string kind=S(item,"type");
        bool done=top=="event_msg" && type=="item_completed";
        if(done&&kind=="CommandExecution"||type=="exec_command_end"){
            var cmd=done?item:p;
            commands++;
            string status=S(cmd,"status");
            string outText=S(cmd,"aggregated_output")+"\n"+S(cmd,"stderr");
            string code=Convert.ToString(Val(cmd,"exit_code"));
            if(status=="failed"||status=="declined"||status=="rejected"||(code!=""&&code!="0")){
                failed++;
                string what=Cat(outText);
                if(what=="")what=status=="declined"||status=="rejected"?Lang.T("执行被拒绝或未获批准"):Lang.T("命令失败，记录中未识别出原因");
                if(Has(JsonCommand(cmd),"Get-Location")){locationFails++;what=Lang.T("查询当前位置时，")+what;}
                if(Has(JsonCommand(cmd),"imagegen")&&Has(JsonCommand(cmd),"SKILL.md")&&Has(JsonCommand(cmd),"Get-Content")){skillReads++;what=Lang.T("读取生图技能时，")+what;}
                Flag(what,tm);
            }
        }
        if(top=="response_item"&&(type=="custom_tool_call_output"||type=="function_call_output")){
            string outText=TextParts(Val(p,"output"));
            // Only classify tool failure records, never user/assistant messages.
            if(Has(outText,"CreateProcessWithLogonW failed:")||Has(outText,"CreateProcessAsUserW failed:")||Has(outText,"CreateProcessW failed:")||
               Has(outText,"Sandbox(")||Has(outText,"failed to spawn")||Has(outText,"windows sandbox:")||
               Has(outText,"exec_command failed:")||Has(outText,"The user rejected the patch")||
               Has(outText,"MCP tool call cancelled:")||Has(outText,"WinError 1920")||
               Has(outText,"os error 1920")||Has(outText,"EACCES: permission denied")||Has(outText,"EPERM: operation not permitted")){
                string reason=Cat(outText);
                if(reason!="")Flag(reason,tm);
                if(Has(outText,"The user rejected the patch"))patchDenied++;
            }
        }
        if((done&&kind=="FileChange")||type=="patch_apply_end"){
            string state=S(done?item:p,"status");
            if(state=="declined"||state=="rejected"||state=="denied")patchDenied++;
            else if(state=="failed")Flag(Lang.T("文件编辑失败"),tm);
        }
        if((done&&kind=="McpToolCall")||type=="mcp_tool_call_end"){
            var x=done?item:p;
            string server=done?S(x,"server"):S(Sub(x,"invocation"),"server");
            if(server=="lan_images"){
                calls++;
                string status=S(x,"status");
                var res=Sub(x,"result");var okData=Sub(res,"Ok")??res;
                string msg=TextParts(Val(okData,"content"));
                var err=Val(x,"error")??Val(res,"Err");
                if(status=="declined"||status=="cancelled"||status=="canceled"||Has(S(err as Map,"message"),"cancelled"))denials++;
                else if(status=="failed"||err!=null||true.Equals(Val(okData,"isError"))||true.Equals(Val(okData,"is_error"))||(Has(msg,"请勿自动重试")||Has(msg,"Do not retry automatically"))){
                    errors++;
                    if((Has(msg,"中转密钥没有传入")||Has(msg,"Relay key missing")))Flag(Lang.T("图片工具未收到中转密钥"),tm);
                    else if((Has(msg,"无法写入")||Has(msg,"Cannot write to")))Flag(Lang.T("图片目录写入检查失败"),tm);
                    else if((Has(msg,"取消选择参考图")||Has(msg,"Reference selection cancelled")))Flag(Lang.T("已取消选择参考图"),tm);
                    else if(Has(msg,"HTTP 429"))Flag(Lang.T("图片接口返回 429"),tm);
                    else if(Has(msg,"HTTP 401")||Has(msg,"HTTP 403"))Flag(Lang.T("图片接口鉴权失败"),tm);
                    else if((Has(msg,"PNG 完整性检查")||Has(msg,"PNG integrity check")))Flag(Lang.T("返回的图片未通过 PNG 校验"),tm);
                }
                else if((Has(msg,"PNG 已保存并回读核对")||Has(msg,"PNG saved and verified")))ok++;
                else unknown++;
            }
        }
        if(!Pictures.Limited && (type=="custom_tool_call_output"||type=="function_call_output"||
           type=="image_generation_call"||type=="image_generation_end"||type=="mcp_tool_call_end"||
           done&&S(item,"kind")=="image_gen.generation")&&line.Contains("iVBORw0KGgo")){
            Pictures.ReadEvent(line,DateTime.MinValue);
        }
    }
    internal static string Nearby(string home,DateTime when){
        if(when==DateTime.MinValue)return "";
        string selection="",available="",where="";
        bool reported=false;
        try{
            string f=Path.Combine(home,".sandbox","sandbox."+when.ToString("yyyy-MM-dd")+".log");
            if(!File.Exists(f))return "";
            using(var fs=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(fs,Encoding.UTF8)){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(line.Length<25||line[0]!='[')continue;
                    DateTime t;
                    if(!DateTime.TryParseExact(line.Substring(1,19),"yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out t))continue;
                    if(t<when.AddMinutes(-2)||t>when.AddSeconds(5))continue;
                    var match=Regex.Match(line,@"\] Windows sandbox selection: (elevated|unelevated|mxc)\b");
                    if(match.Success)selection=match.Groups[1].Value;
                    match=Regex.Match(line,@"\] MXC availability: (true|false)\b");
                    if(match.Success)available=match.Groups[1].Value;
                    if(Has(line,"helper launch resolution:")&&Has(line,@"\WindowsApps\")&&Has(line,"codex-command-runner"))where=Lang.T("，涉及 WindowsApps 运行器");
                    if(Has(line,"CreateProcessWithLogonW failed: 1920"))reported=true;
                }
            }
        }catch{return "";}
        if(selection==""&&available==""&&where==""&&!reported)return "";
        return Lang.T("故障附近的本机日志（可能含其他会话）")+Environment.NewLine+Lang.T("沙箱 ")+(selection==""?Lang.T("未知"):selection)+Lang.T("，MXC 可用性 ")+(available==""?Lang.T("未知"):available)+where+(reported?Lang.T("，有 1920"):"");
    }
    internal static string Config(string home){
        string text="";
        try{
            string cfg=Path.Combine(home,"config.toml");
            if(!File.Exists(cfg))return Lang.T("未找到 config.toml，请核对 Codex 主目录。");
            text=File.ReadAllText(cfg,Encoding.UTF8);
        }catch{return Lang.T("无法读取配置，未验证工具注册。");}
        var tab=Regex.Match(text,@"(?ms)^[ \t]*\[mcp_servers\.lan_images\][ \t]*\r?$.*?(?=^[ \t]*\[|\z)");
        if(!tab.Success)return Lang.T("当前配置未找到 [mcp_servers.lan_images]。");
        if(Regex.IsMatch(tab.Value,@"(?m)^[ \t]*enabled\s*=\s*false\b"))return Lang.T("当前配置中 lan_images 已停用。");
        var cmd=Regex.Match(tab.Value,"(?m)^[ \\t]*command\\s*=\\s*\"([^\"]+)\"");
        if(!cmd.Success||!tab.Value.Contains("# managed by CodexLanSwitcher LAN images"))return Lang.T("当前配置包含 lan_images，未识别为切换器安装版本。");
        var m=Regex.Match(cmd.Groups[1].Value.Replace('\\','/'),@"/lan-image-tools/(LanImages-[0-9A-Fa-f]{16}\.exe)$");
        if(!m.Success)return Lang.T("已注册，未识别本机工具路径。");
        string file=Path.Combine(home,"lan-image-tools",m.Groups[1].Value);
        if(!String.Equals(file.Replace('\\','/'),cmd.Groups[1].Value.Replace('\\','/'),StringComparison.OrdinalIgnoreCase))return Lang.T("已注册，工具路径与所选主目录不一致。");
        if(!File.Exists(file))return Lang.T("已注册，当前无法找到生图程序。");
        try{
            using(var stream=File.OpenRead(file))
            using(var hash=SHA256.Create()){
                string h=BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","");
                using (var embedded=typeof(Evidence).Assembly.GetManifestResourceStream("CodexLanSwitcher.LanImages.exe"))
                    if(embedded!=null && BitConverter.ToString(hash.ComputeHash(embedded)).Replace("-","")==h)
                        return Lang.T("已注册，生图组件与当前切换器内嵌版本一致。");
                return Lang.T("已注册，生图组件与当前内嵌版本不同。");
            }
        }catch{return Lang.T("已注册，生图程序无法读取。");}
    }
    internal Evidence(string home,SessionChoice file,Func<bool> stop){
        string config=Config(home);
        string skill=File.Exists(Path.Combine(home,"skills",".system","imagegen","SKILL.md"))?Lang.T("当前可见"):Lang.T("当前未找到或不可见");
        var sb=new StringBuilder();
        sb.AppendLine(Lang.T("本机配置　")+config);
        sb.AppendLine(Lang.T("imagegen/SKILL.md　")+skill+Lang.T("（当前用户）"));
        if(file==null){Report=sb.ToString()+Lang.T("近 7 天未发现可选会话。请核对主目录。");return;}
        try{
            using(var fs=new FileStream(file.PathName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(fs,Encoding.UTF8)){
                string line;
                while((line=reader.ReadLine())!=null){
                    if(stop()){canceled=true;break;}
                    try{Parse(line);}catch(Exception){skipped++;}
                }
            }
        }catch(Exception){sb.AppendLine(Lang.T("会话文件无法完整读取。"));skipped++;}
        if(canceled){Report=Lang.T("已取消");return;}
        sb.AppendLine(Lang.T("本次记录　")+first+Lang.T(" 至 ")+last);
        if(appVersion!="")sb.AppendLine(Lang.T("会话版本　")+appVersion);
        sb.AppendLine(Lang.T("工具声明　")+(declared>0?Lang.T("记录中可见 lan_images"):Lang.T("记录中未识别到 lan_images 声明")));
        sb.AppendLine(Lang.T("工具调用　")+calls+Lang.T(" 条，确认保存 ")+ok+Lang.T("，失败 ")+errors+Lang.T("，取消 ")+denials+Lang.T("，未确认 ")+unknown);
        if(attempted>0&&calls==0)sb.AppendLine(Lang.T("发现调用代码，未找到工具完成记录。"));
        sb.AppendLine(Lang.T("本地命令　")+commands+Lang.T(" 条，失败 ")+failed+Lang.T("，涉及 Get-Location ")+locationFails+Lang.T("，读取技能 ")+skillReads+Lang.T("。"));
        if(sandbox!="")sb.AppendLine(Lang.T("记录末次沙箱模式　")+sandbox);
        if(patchDenied>0)sb.AppendLine(Lang.T("有文件编辑被拒绝的记录，不能据此判断目录权限。"));
        if(lastIssue!="")sb.AppendLine(Lang.T("最近异常　")+lastIssue);
        foreach(string k in signals.Keys)if(!lastIssue.EndsWith(k))sb.AppendLine(Lang.T("另有记录　")+k);
        string nearby=Nearby(home,issueTime);
        if(nearby!="")sb.AppendLine(nearby);
        if(signals.Count==0 && failed==0)sb.AppendLine(Lang.T("未识别到明确的命令错误。"));
        sb.Append(Lang.T("可提取 PNG ")+Pictures.Photos.Count+Lang.T(" 张。"));
        if(Pictures.Photos.Any(pic=>pic.Origin==Lang.T("预览")))sb.Append(Lang.T("工具预览可能是参考图。"));
        if(skipped>0)sb.Append(Lang.T(" 跳过 ")+skipped+Lang.T(" 条。"));
        if(Pictures.Limited)sb.Append(Lang.T(" 图片达到内存上限。"));
        Report=sb.ToString();
        Pictures.Photos.Sort((a,b)=>b.Time.CompareTo(a.Time));
    }
}


internal sealed partial class ClientCheck:Form {
    readonly CheckButton mxc=new CheckButton(),setting=new CheckButton();
    bool canApply=false, undoMode=false, writing=false;
    string probeResult="",mxcResult="";
    readonly CodexLanSwitcher.SessionPicker sessions=new CodexLanSwitcher.SessionPicker();
    readonly CodexLanSwitcher.DarkRows photos=new CodexLanSwitcher.DarkRows();
    readonly CodexLanSwitcher.DiagnosticText summary=new CodexLanSwitcher.DiagnosticText();
    readonly CheckButton refresh=new CheckButton(),selectHome=new CheckButton(),check=new CheckButton(),copy=new CheckButton(),probe=new CheckButton(),save=new CheckButton();
    readonly Label head=new Label(),info=new Label(),note=new Label(),title=new Label(),imageHint=new Label();
    readonly PictureBox view=new PictureBox();
    string home=Environment.GetEnvironmentVariable("CODEX_HOME");
    string original="";
    int job=0;
    bool busy=false;
    public ClientCheck(){
        if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        home=Environment.ExpandEnvironmentVariables(home);
        LayoutIntegrated();
        copy.Enabled=save.Enabled=probe.Enabled=mxc.Enabled=false;
        Shown+=delegate{Reload();};
        sessions.SelectedIndexChanged+=delegate{if(!busy)Reset();};
        check.Click+=delegate{Analyze();};
        refresh.Click+=delegate{Reload();};
        selectHome.Click+=delegate{
            using(var dlg=new FolderBrowserDialog{Description=Lang.T("选择含 sessions 的 Codex 主目录，通常是用户目录下的 .codex"),ShowNewFolderButton=false}){
                if(dlg.ShowDialog(this)==DialogResult.OK){home=dlg.SelectedPath;canApply=false;probeResult=mxcResult="";Reload();}
            }
        };
        copy.Click+=delegate{
            try{Clipboard.SetText(summary.Text);note.Text=Lang.T("已复制排查摘要。不含路径、提示词、命令原文或密钥。");}
            catch{summary.Focus();summary.SelectAll();note.Text=Lang.T("剪贴板正被占用，请按 Ctrl+C 手动复制选中内容。");}
        };
        probe.Click+=async delegate{
            Busy(true);note.Text=Lang.T("正在系统 PowerShell 中运行只读 Get-Location，不会显示实际路径。");
            string r=await Task.Run(()=>Probe());
            if(IsDisposed)return;
            probeResult=Environment.NewLine+Lang.T("系统 PowerShell 对照　")+r;
            summary.Text=(original+probeResult+mxcResult).TrimStart();summary.SelectionStart=summary.TextLength;summary.ScrollToCaret();
            note.Text=Lang.T("对照测试只反映当前用户环境，不能代替 Codex 沙箱内测试。");Busy(false);
        };
        mxc.Click+=async delegate{
            Busy(true);note.Text=Lang.T("仅在临时空目录中测试 Codex MXC 能否执行 Get-Location，最长约 40 秒，不修改配置。");
            string r=await Task.Run(()=>Mxc());
            if(IsDisposed)return;
            canApply=r.StartsWith(Lang.T("通过"))&&MxcSetting.Active(home);
            mxcResult=Environment.NewLine+Lang.T("MXC 沙箱测试　")+r;
            summary.Text=(original+probeResult+mxcResult).TrimStart();summary.SelectionStart=summary.TextLength;summary.ScrollToCaret();
            Busy(false);
            note.Text=canApply?(undoMode?Lang.T("测试通过，已设置 MXC 优先。如需撤销可恢复原设置。"):Lang.T("测试通过。如需更改偏好，点击「优先使用 MXC」并确认。")):Lang.T("MXC 未通过或未完成，未更改配置。可复制脱敏摘要反馈。");
        };
        setting.Click+=async delegate{
            bool undo=undoMode;
            string msg=undo?Lang.T("将恢复当前账号模式下更改 MXC 偏好前的配置。\r\n如果配置已被其他程序修改，将停止恢复，保留现有文件。"):
                Lang.T("将备份当前用户的 config.toml，在 [features] 下设置 prefer_mxc = true。不会开启完全访问或更改中转密钥。\r\n\r\nMXC 的网络和文件隔离方式与旧沙箱有差异。部分版本仍标为开发中，设备和管理策略仍然有效。\r\n\r\n请确认你有权更改设置。用本版切换账号会保留此偏好。配置没有其他改动时，可以在这里恢复。");
            if(!CodexLanSwitcher.SwitcherNotice.Ask(this,undo?Lang.T("恢复原设置"):Lang.T("优先使用 MXC"),msg,undo?Lang.T("确认恢复"):Lang.T("备份并启用")))return;
            writing=true;Busy(true);note.Text=Lang.T("正在检查配置及备份…");
            string result=await Task.Run(()=>MxcSetting.Apply(home,undo,Mxc));
            writing=false;
            if(IsDisposed)return;
            canApply=false;Busy(false);
            mxcResult+=Environment.NewLine+Lang.T("设置结果　")+result;
            summary.Text=(original+probeResult+mxcResult).TrimStart();summary.SelectionStart=summary.TextLength;summary.ScrollToCaret();
            Notice(Lang.T("Codex 配置"),result);note.Text=result;
        };
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(writing)e.Cancel=true;};
        photos.SelectedIndexChanged+=delegate{
            ClearImage();var pic=photos.SelectedItem as Photo;
            if(pic!=null)try{view.Image=pic.Preview();save.Enabled=true;}catch{note.Text=Lang.T("预览打不开，未保存。");}
            if(!busy)RenderState();
        };
        save.Click+=delegate{
            var p=photos.SelectedItem as Photo;
            if(p==null)return;
            using(var dlg=new FolderBrowserDialog{Description=Lang.T("选择导出文件夹，保留已有文件")}){
                if(dlg.ShowDialog(this)==DialogResult.OK)try{
                    string path=p.Export(dlg.SelectedPath);
                    Notice(Lang.T("PNG 已导出"),Lang.T("已另存并校验。")+Environment.NewLine+path);
                }catch{Notice(Lang.T("未能导出 PNG"),Lang.T("写入或回读失败，请换一个可写文件夹。"));}
            }
        };
        FormClosed+=delegate{System.Threading.Interlocked.Increment(ref job);ClearImage();};
    }
    void Notice(string caption,string message){
        CodexLanSwitcher.SwitcherNotice.Tell(this,caption,message);
    }
    void ClearImage(){save.Enabled=false;var old=view.Image;view.Image=null;if(old!=null)old.Dispose();}
    void Reset(){
        ClearImage();
        photos.ClearItems();
        original="";
        summary.Text=probeResult.Length+mxcResult.Length>0?(probeResult+mxcResult).TrimStart():
            Lang.T("命令启动失败？\r\n先点击「系统对照测试」，再点击「测试 MXC 沙箱」。\r\n两项测试都只查询当前位置。\r\n\r\n图片没有保存？\r\n按时间选中对话，点击「检查所选」。\r\n核对预览画面和尺寸，确认后再导出 PNG。");
        copy.Enabled=probe.Enabled=mxc.Enabled=false;setting.Enabled=undoMode&&!busy;note.Text=Lang.T("对照测试在本机系统 PowerShell 中运行，不改权限。仅复制摘要即可反馈。");
        if(!busy)RenderState();
    }
    void Busy(bool yes){
        busy=yes;
        sessions.Enabled=refresh.Enabled=selectHome.Enabled=check.Enabled=!yes;
        copy.Enabled=probe.Enabled=!yes&&original.Length>0;
        mxc.Enabled=probe.Enabled&&MxcSetting.Active(home);
        if(!yes){undoMode=MxcSetting.CanUndo(home);setting.Text=undoMode?Lang.T("恢复原设置"):Lang.T("优先使用 MXC");}
        setting.Enabled=!yes&&(undoMode||canApply);
        RenderState();
    }
    async void Reload(){
        Busy(true);Reset();
        sessions.ClearItems();
        summary.Text=Lang.T("正在列出近 7 天的会话…");
        try{
            var choices=await Task.Run(()=>SessionChoice.Recent(home));
            if(IsDisposed)return;
            sessions.Items.AddRange(choices);
            if(choices.Length>0){sessions.SelectedIndex=0;Reset();}
            else{original=new Evidence(home,null,()=>false).Report;summary.Text=original;}
        }catch{if(!IsDisposed)summary.Text=Lang.T("目录读取失败，请重新选择 Codex 主目录。");}
        finally{if(!IsDisposed)Busy(false);}
    }
    async void Analyze(){
        Busy(true);Reset();int j=++job;
        var f=sessions.SelectedItem as SessionChoice;
        summary.Text=Lang.T("正在检查选中的记录…");
        try{
            var result=await Task.Run(()=>new Evidence(home,f,()=>System.Threading.Volatile.Read(ref job)!=j));
            if(IsDisposed||j!=job)return;
            original=result.Report;summary.Text=(original+probeResult+mxcResult).TrimStart();
            foreach(Photo p in result.Pictures.Photos)photos.Items.Add(p);
            if(photos.Items.Count>0)photos.SelectedIndex=0;
            note.Text=Lang.T("摘要不会包含聊天正文。工具预览可能是原始参考图或缩略图，导出前请看画面和尺寸。");
        }catch{if(!IsDisposed)summary.Text=Lang.T("未能完成检查。文件可能正在写入，请稍后再试。");}
        finally{if(!IsDisposed)Busy(false);}
    }
    internal static string Mxc(){
        string scratch=null;
        try{
            string exe=CodexLanSwitcher.LocalCommandProbe.RunningCli();
            if(exe==null)return Lang.T("未识别正在运行的商店版 Codex，未测试。");
            string dir=Path.Combine(Path.GetTempPath(),"CodexProbe-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);scratch=dir;
            string shell=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
            var start=new System.Diagnostics.ProcessStartInfo{
              FileName=exe,WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
              WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true,
              Arguments="-c windows.sandbox=mxc sandbox --include-managed-config --permission-profile :workspace -- \""+shell+"\" -NoProfile -NonInteractive -Command \"Microsoft.PowerShell.Management\\Get-Location -ErrorAction Stop | Out-Null; if ($?) {Write-Output MXC_OK} else {exit 1}\""
            };
            using(var p=System.Diagnostics.Process.Start(start)){
                var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(25000)){p.Kill();p.WaitForExit(3000);return Lang.T("超时，未确认可用。");}
                if(!Task.WaitAll(new Task[]{output,error},2000))return Lang.T("未完整收到测试输出。");
                if(p.ExitCode==0 && output.Result.Split('\n').Any(x=>x.Trim()=="MXC_OK")){
                    start.Arguments="features list";
                    using(var inspect=System.Diagnostics.Process.Start(start)){
                        var list=inspect.StandardOutput.ReadToEndAsync();var messages=inspect.StandardError.ReadToEndAsync();
                        if(!inspect.WaitForExit(8000)){inspect.Kill();inspect.WaitForExit(1000);return Lang.T("沙箱可用，未能确认当前版本是否有 MXC 偏好选项。");}
                        if(inspect.ExitCode!=0||!Task.WaitAll(new Task[]{list,messages},1500)||!Regex.IsMatch(list.Result,@"(?m)^prefer_mxc\s"))return Lang.T("沙箱可用，当前版本未确认支持 prefer_mxc。");
                    }
                    return Lang.T("通过（已在 MXC 中运行 Get-Location，未修改配置）。");
                }
                string reason=error.Result.ToLowerInvariant();
                if(reason.Contains("os error 2)"))return Lang.T("配置或所需文件缺失，测试未通过。");
                if(reason.Contains("1920"))return Lang.T("失败，错误 1920。");
                if(reason.Contains("not supported")||reason.Contains("unavailable")||reason.Contains("not available"))return Lang.T("当前环境不支持或不可用。");
                if(reason.Contains("not allowed")||reason.Contains("disabled by")||reason.Contains("requirements.toml"))return Lang.T("当前策略可能限制，需管理员核对。");
                return Lang.T("未通过，退出码 ")+p.ExitCode+Lang.T("。");
            }
        }catch(System.ComponentModel.Win32Exception e){return Lang.T("启动失败，Windows 错误 ")+e.NativeErrorCode;}
        catch{return Lang.T("无法完成测试。");}
        finally{if(scratch!=null)try{Directory.Delete(scratch,false);}catch{}}
    }
    internal static string Probe(){
        try{
            string win=Environment.GetFolderPath(Environment.SpecialFolder.System);
            var start=new System.Diagnostics.ProcessStartInfo{
              FileName=Path.Combine(win,@"WindowsPowerShell\v1.0\powershell.exe"),
              Arguments="-NoLogo -NoProfile -NonInteractive -Command \"Microsoft.PowerShell.Management\\Get-Location -ErrorAction Stop | Out-Null; if ($?) {exit 0} else {exit 1}\"",
              WorkingDirectory=win,UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden
            };
            using(var p=System.Diagnostics.Process.Start(start)){
                if(!p.WaitForExit(10000)){p.Kill();p.WaitForExit(2000);return Lang.T("查询超时");}
                return p.ExitCode==0?Lang.T("Get-Location 成功（沙箱外）"):Lang.T("Get-Location 失败，退出码 ")+p.ExitCode;
            }
        }catch(System.ComponentModel.Win32Exception e){return Lang.T("启动失败，Windows 错误 ")+e.NativeErrorCode;}
        catch{return Lang.T("无法完成查询");}
    }
}


internal static partial class MxcSetting {
    internal static string DefaultHome(){
        string h=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(String.IsNullOrWhiteSpace(h))h=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(h)).TrimEnd('\\','/');
    }
    internal static bool Active(string home){
        try{
            string h=Path.GetFullPath(home).TrimEnd('\\','/');
            return !h.StartsWith(@"\\") && String.Equals(h,DefaultHome(),StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    static string Hash(byte[] b){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(b)).Replace("-","").Substring(0,20);
    }
    static byte[] Changed(byte[] bytes){
        var enc=new UTF8Encoding(false,true);
        string text=enc.GetString(bytes);
        string prefix=text.StartsWith("\uFEFF",StringComparison.Ordinal)?"\uFEFF":"";
        string s=text.Substring(prefix.Length);
        // Only touch a simple explicit table in the current user file. No dotted keys or multi-line literals.
        if(s.Contains("\"\"\"") || s.Contains("'''") || Regex.IsMatch(s,@"(?m)^\s*(?:features\s*[.=]|[""']features[""']|[[]\s*[""']features)"))
            throw new InvalidOperationException(Lang.T("配置使用了复杂 TOML 写法，未修改。"));
        var tabs=Regex.Matches(s,@"(?m)^[ \t]*\[features\][ \t]*(?:#[^\r\n]*)?\r?$");
        string nl=s.Contains("\r\n")?"\r\n":"\n";
        if(tabs.Count>1 || (tabs.Count==0 && Regex.IsMatch(s,@"(?m)^\s*\[\s*features[.\s\]]")))
            throw new InvalidOperationException(Lang.T("无法唯一定位 features 配置，未修改。"));
        if(tabs.Count==0){
            if(Regex.IsMatch(s,@"(?m)^\s*prefer_mxc\s*="))throw new InvalidOperationException(Lang.T("已有非标准 MXC 配置，未修改。"));
            return enc.GetBytes(prefix+s.TrimEnd('\r','\n')+nl+nl+"[features]"+nl+"prefer_mxc = true"+nl);
        }
        int start=tabs[0].Index+tabs[0].Length;
        if(start<s.Length && s[start]=='\n')start++;
        var next=Regex.Match(s.Substring(start),@"(?m)^[ \t]*\[");
        string section=next.Success?s.Substring(start,next.Index):s.Substring(start);
        var flag=Regex.Match(section,@"(?m)^[ \t]*prefer_mxc[ \t]*=[ \t]*(true|false)[ \t]*(?:#[^\r\n]*)?\r?$");
        if(flag.Success){
            var value=flag.Groups[1];
            if(value.Value=="true")return bytes;
            return enc.GetBytes(prefix+s.Remove(start+value.Index,5).Insert(start+value.Index,"true"));
        }
        if(Regex.IsMatch(section,@"(?m)^\s*['""]?prefer_mxc"))throw new InvalidOperationException(Lang.T("已有非标准 MXC 配置，未修改。"));
        return enc.GetBytes(prefix+s.Insert(start,((start>0&&s[start-1]!='\n')?nl:"")+"prefer_mxc = true"+nl));
    }
    static byte[] Read(string f){
        var file=new FileInfo(f);
        if(!file.Exists || file.Length>4*1024*1024 || (file.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new InvalidOperationException(Lang.T("配置文件缺失、过大或是链接，未操作。"));
        return File.ReadAllBytes(f);
    }
    static string Backup(string home,byte[] now){
        return Path.Combine(home,"config.toml.before-mxc-"+Hash(now)+".bak");
    }
    internal static bool CanUndo(string home){
        try{
            if(!Active(home))return false;
            var now=Read(Path.Combine(home,"config.toml"));
            string backup=Backup(home,now);
            return File.Exists(backup)&&Changed(Read(backup)).SequenceEqual(now);
        }catch{return false;}
    }
    internal static string Apply(string home,bool undo,Func<string> test){
        return ApplyGuarded(home,undo,test,null);
    }
    static string ApplyGuarded(string home,bool undo,Func<string> test,byte[] expected){
        string temp=null;
        try{
            if(!Active(home))return Lang.T("仅允许更改当前用户正在使用的 Codex 主目录。");
            var cfg=Path.Combine(home,"config.toml");byte[] original=Read(cfg),target;
            if(expected!=null&&!original.SequenceEqual(expected))return Lang.T("配置已变化，未覆盖。");
            if(undo){
                var backup=Backup(home,original);
                if(!CanUndo(home))return Lang.T("配置已另行修改或缺少匹配的备份，未覆盖。");
                target=Read(backup);
                if(!Changed(target).SequenceEqual(original))return Lang.T("备份不匹配，未恢复。");
            }else{
                if(!test().StartsWith(Lang.T("通过")))return Lang.T("未通过 MXC 测试，未修改。");
                target=Changed(original);
                if(target.SequenceEqual(original))return Lang.T("配置原本已优先使用 MXC，请核对实际沙箱选择。");
                string backup=Backup(home,target);
                if(!File.Exists(backup)){
                    using(var b=new FileStream(backup,FileMode.CreateNew,FileAccess.Write,FileShare.None))b.Write(original,0,original.Length);
                }
                if(!Read(backup).SequenceEqual(original))return Lang.T("备份校验失败，未修改。");
            }
            temp=cfg+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(target,0,target.Length);
            if(!Read(temp).SequenceEqual(target)||!Read(cfg).SequenceEqual(original))return Lang.T("配置发生变化，为避免覆盖其他修改已停止。");
            File.Replace(temp,cfg,null);
            if(!Read(cfg).SequenceEqual(target))return Lang.T("写入后检查未通过。请检查 config.toml 和备份。");
            return (undo?Lang.T("已恢复原配置。"):Lang.T("已备份配置并启用 prefer_mxc。"))+Lang.T("保存当前工作后完全退出 Codex，重新打开，在新对话测试 Get-Location。");
        }catch(InvalidOperationException e){return e.Message;}
        catch{return Lang.T("操作未完成，请核对当前用户的配置和备份。");}
        finally{if(temp!=null&&File.Exists(temp))try{File.Delete(temp);}catch{}}
    }
}
