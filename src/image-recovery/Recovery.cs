using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string,object>;

class Scan {
    public List<Photo> Photos=new List<Photo>();
    public int Skipped,Logs;
    readonly bool includePreviews;
    public bool LaunchError,OtherError,Limited;
    long used;
    JavaScriptSerializer parser=new JavaScriptSerializer {MaxJsonLength=64*1024*1024,RecursionLimit=80};
    static string Field(Map m,string key) {
        object v;
        return m!=null && m.TryGetValue(key,out v)?v as string:null;
    }
    static Map Child(Map m,string key) {
        object v;
        return m!=null && m.TryGetValue(key,out v)?v as Map:null;
    }
    void Add(byte[] data,DateTime time,string source) {
        if(used+data.Length>256L*1024*1024){ Limited=true;return; }
        var known=Photos.FirstOrDefault(x=>x.Data.Length==data.Length && x.Data.SequenceEqual(data));
        if(known!=null) {
            if(known.Origin==Lang.T("预览") && source!=Lang.T("预览")){known.Origin=source;known.Time=time;}
            return;
        }
        Photos.Add(new Photo(data,time,source));
        used+=data.Length;
    }
    internal void ReadEvent(string line,DateTime since) {
        bool error=line.Contains("1920") && (line.Contains("CreateProcess") ||
            line.Contains("os error 1920") || line.Contains("WinError 1920") || line.Contains("0x80070780"));
        bool preview=includePreviews && line.Contains("iVBORw0KGgo") &&
            (line.Contains("function_call_output") || line.Contains("custom_tool_call_output") || line.Contains("mcp_tool_call_end"));
        if(!preview && !error && !line.Contains("image_gen.generation") &&
           !line.Contains("image_generation_end") && !line.Contains("image_generation_call")) return;
        Map root=parser.Deserialize<Map>(line);
        Map p=Child(root,"payload");
        DateTimeOffset t;
        if(!DateTimeOffset.TryParse(Field(root,"timestamp"),out t) || t.LocalDateTime<since) return;
        string type=Field(p,"type");
        Map item=Child(p,"item");
        if(error) {
            string output=null;
            if(type=="item_completed" && Field(item,"type")=="CommandExecution") output=Field(item,"aggregated_output");
            if(type=="exec_command_end") output=Field(p,"aggregated_output")??Field(p,"stderr");
            if(type=="function_call_output" || type=="custom_tool_call_output") {
                output=Field(p,"output");
                object list;
                if(p.TryGetValue("output",out list) && list is System.Collections.IList)
                    output=String.Join(" ",((System.Collections.IList)list).Cast<object>().Select(x=>Field(x as Map,"text")));
            }
            if(output!=null && output.Contains("1920")) {
                if(output.Contains("CreateProcessAsUserW failed: 1920") || output.Contains("CreateProcessW failed: 1920"))
                    LaunchError=true;
                else if(output.Contains("os error 1920") || output.Contains("WinError 1920")) OtherError=true;
            }
        }
        if(preview && (type=="function_call_output" || type=="custom_tool_call_output" || type=="mcp_tool_call_end")) {
            object parts=null;
            if(type=="mcp_tool_call_end"){
                Map result=Child(p,"result");
                Map ok=Child(result,"Ok")??result;
                if(ok!=null) ok.TryGetValue("content",out parts);
            } else p.TryGetValue("output",out parts);
            if(parts is System.Collections.IList) foreach(object part in (System.Collections.IList)parts) {
                Map block=part as Map;
                string kind=Field(block,"type");
                if(kind!="input_image" && kind!="image" && kind!="output_image") continue;
                string url=Field(block,"image_url")??Field(block,"data")??Field(Child(block,"image_url"),"url");
                if(String.IsNullOrEmpty(url)) continue;
                if(url.StartsWith("data:image/png;base64,",StringComparison.OrdinalIgnoreCase))url=url.Substring(22);
                if(!url.StartsWith("iVBORw0KGgo",StringComparison.Ordinal)) continue;
                try { Add(Convert.FromBase64String(url),t.LocalDateTime,Lang.T("预览")); }
                catch(Exception){Skipped++;}
            }
            return;
        }
        if(type=="item_completed" && Field(item,"kind")=="image_gen.generation") p=item;
        else if(type!="image_generation_end" && type!="image_generation_call") return;
        string b=Field(p,"result")??Field(p,"image")??Field(Child(p,"image"),"base64");
        if(String.IsNullOrEmpty(b)) return;
        if(b.StartsWith("data:image/png;base64,",StringComparison.OrdinalIgnoreCase)) b=b.Substring(22);
        Add(Convert.FromBase64String(b),t.LocalDateTime,Lang.T("会话"));
    }
    List<FileInfo> Files(string root,string pattern,DateTime since) {
        var files=new List<FileInfo>();
        if(!Directory.Exists(root)) return files;
        var pending=new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(root));
        while(pending.Count>0) {
            var d=pending.Pop();
            try {
                foreach(var sub in d.GetDirectories())
                    if((sub.Attributes&FileAttributes.ReparsePoint)==0) pending.Push(sub);
                foreach(var f in d.GetFiles(pattern))
                    if(f.LastWriteTime>=since && (f.Attributes&FileAttributes.ReparsePoint)==0) files.Add(f);
            }catch(Exception){ Skipped++; }
        }
        return files.OrderByDescending(f=>f.LastWriteTime).ToList();
    }
    internal Scan(){includePreviews=true;}
    public Scan(string home,DateTime since,bool previews=true) {
        includePreviews=previews;
        foreach(var f in Files(Path.Combine(home,"generated_images"),"*.png",since)) {
            if(Limited) break;
            try {
                if(f.Length>48*1024*1024){Skipped++;continue;}
                Add(File.ReadAllBytes(f.FullName),f.LastWriteTime,Lang.T("原图"));
            } catch(Exception){ Skipped++; }
        }
        foreach(var f in Files(Path.Combine(home,"sessions"),"rollout-*.jsonl",since)) {
            if(Limited) break;
            try {
                using(var stream=new FileStream(f.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                using(var reader=new StreamReader(stream,Encoding.UTF8)) {
                    Logs++;
                    string line;
                    while(!Limited && (line=reader.ReadLine())!=null) {
                        try { ReadEvent(line,since); } catch(Exception){ Skipped++; }
                    }
                }
            } catch(Exception){ Skipped++; }
        }
        Photos.Sort((a,b)=>b.Time.CompareTo(a.Time));
    }
}
