using System;
using System.IO;
using System.Text;
using System.Collections.Generic;
using CodexLanSwitcher;

// No Windows desktop changes. Every file goes to a fresh fixture under out/ and all probes are stubs.
internal static class RelayChecks
{
    static int count;
    static void Expect(bool condition,string name) {
        if(!condition)throw new Exception("FAIL "+name);
        count++;Console.WriteLine("PASS "+name);
    }
    static string home, path;
    const string original="model = \"fixture\"\r\n\r\n[features]\r\nweb_search = true\r\n";
    static readonly string catalog="{\"models\":[{\"slug\":\"fixture\"}]}";

    static void NewCase(string content) {
        home=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("CODEX_HOME",home,EnvironmentVariableTarget.Process);
        path=Path.Combine(home,"config.toml");
        if(content!=null)File.WriteAllText(path,content,new UTF8Encoding(false));
    }

    static RelayHealth Inspect(ProbeKind at,CommandState state) {
        return RelayHealth.Inspect(home,delegate(ProbeKind kind) {
            return kind==at ? state : kind==ProbeKind.Current ? CommandState.Launch1920 : CommandState.Passed;
        },delegate {});
    }
    static RelayHealth Ready() {return Inspect(ProbeKind.Current,CommandState.Launch1920);}
    static bool Preferred() {return File.ReadAllText(path).Contains("prefer_mxc = true");}
    static OperationResult Apply(RelayHealth health,bool repair,Action<string> saveKey) {
        return new CodexModeManager(home).SwitchRelayCore("http://127.0.0.1:8317/v1","fixture-only",catalog,saveKey,health,repair);
    }
    static void Main() {
        Expect(LocalCommandProbe.Classify(1,"","CreateProcessAsUserW failed: 1920")==CommandState.Launch1920,"exact launch error");
        Expect(LocalCommandProbe.Classify(1,"1920 x 1080","")==CommandState.Failed,"unrelated numbers");
        Expect(LocalCommandProbe.Classify(1,"os error 1920","denied by policy")==CommandState.Policy,"policy before repair");
        NewCase(original);
        Expect(Inspect(ProbeKind.Current,CommandState.Passed).Healthy,"current succeeds");
        foreach(var kind in new[]{ProbeKind.System,ProbeKind.Mxc,ProbeKind.Preferred})
            Expect(!Inspect(kind,CommandState.Failed).CanRepair,kind+" fails closed");
        foreach(var state in new[]{CommandState.Timeout,CommandState.Unsupported,CommandState.Policy,CommandState.NotInstalled})
            Expect(!Inspect(ProbeKind.Current,state).CanRepair,state+" is not repairable");
        var health=Ready();
        Expect(health.CanRepair && File.ReadAllText(path)==original,"preview before consent is read-only");
        File.AppendAllText(path,"# concurrent change");
        Expect(!Apply(health,true,null).Success && File.ReadAllText(path).EndsWith("# concurrent change"),"preserve concurrent edit");
        NewCase("[mcp_servers.lan_images]\r\ncommand = \"owned-elsewhere\"\r\n");
        Expect(Ready().Blocked,"foreign MCP tool is protected");
        NewCase("[features]\r\nprefer_mxc = true\r\n");
        Expect(!Ready().CanRepair,"do not repeat existing preference");
        NewCase(original);
        health=Ready();
        Expect(Apply(health,false,null).Success && !Preferred(),"switch without repair");
        NewCase(original);
        health=Ready();
        Expect(Apply(health,true,null).Success && Preferred() && MxcSetting.CanUndo(home),"repair with backup");
        Expect(health.VerifyRepair(delegate{return CommandState.Passed;})==null && Preferred(),"post-write probe succeeds");
        Expect(new CodexModeManager(home).SwitchToAccount(false).Success && Preferred() && MxcSetting.CanUndo(home),"account restore carries MXC");
        NewCase(original);
        health=Ready();
        Expect(Apply(health,true,null).Success && health.VerifyRepair(delegate{return CommandState.Failed;})!=null
            && !Preferred() && new CodexModeManager(home).GetStatus().Provider=="cliproxyapi","failed probe undoes preference only");
        NewCase(original);
        health=Ready();
        Expect(Apply(health,true,null).Success && health.VerifyRepair(delegate{
            File.AppendAllText(path,"# keep");return CommandState.Failed;
        })!=null && File.ReadAllText(path).EndsWith("# keep"),"preserve edit during retest");
        foreach(string before in new string[]{null,original}) {
            NewCase(before);
            string models=Path.Combine(home,"cliproxyapi-models.json");
            if(before!=null) File.WriteAllText(models,"old");
            bool ok=Apply(Ready(),true,delegate{throw new IOException();}).Success;
            Expect(!ok && (before==null ? !File.Exists(path) && !File.Exists(models) :
                File.ReadAllText(path)==before && File.ReadAllText(models)=="old"),"credential error restores "+(before==null?"fresh":"existing")+" state");
        }
        Console.WriteLine("Verified {0} checks",count);
    }
}
