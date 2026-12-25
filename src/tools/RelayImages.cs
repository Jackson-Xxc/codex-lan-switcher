using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Imaging;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace CodexLanSwitcher {
internal static class RelayImages {
    static readonly JavaScriptSerializer Json=new JavaScriptSerializer {MaxJsonLength=72*1024*1024,RecursionLimit=50};
    const string ToolName="generate_or_edit_image";
    static readonly string Instructions=Lang.T("在用户要求生图、画图、海报或参考图编辑时，优先调用 lan_images 的 generate_or_edit_image。工具会保存 PNG 原图。请在回复中使用返回的 Markdown 原图路径显示图片并提供文件链接。没有成功结果时请说明失败，勿虚构预览或路径，勿自动重试。");
    static string Str(Map obj,string key){
        object v;return obj!=null && obj.TryGetValue(key,out v)?v as string:null;
    }
    static Map Obj(Map obj,string key){
        object v;return obj!=null && obj.TryGetValue(key,out v)?v as Map:null;
    }
    static object Error(string msg){
        return new {isError=true,content=new[]{new{type="text",text=msg+Lang.T(" 请勿自动重试。")}}};
    }
    static object Tools(){
        var def=new {name=ToolName,description=Lang.T("Generate an image, product poster or edit reference images via LAN relay. 生图、画图、产品海报、按参考图生成。一次生成一张，自动保存并返回预览和原图路径。需要参考图时设 use_references=true，让用户在 Windows 选择图片。仅在用户请求生成或编辑时使用。"),
            inputSchema=new {type="object",properties=new {
                prompt=new{type="string",description=Lang.T("完整图像要求和画面比例，保留用户原意，不要包含本机路径或密钥。")},
                use_references=new{type="boolean",description=Lang.T("需要参考图或编辑已有图时为 true，将弹出本机文件选择框。")},
                size=new{type="string",@enum=new[]{"auto","1024x1024","1024x1536","1536x1024","1600x2000"},description=Lang.T("输出尺寸，默认 auto。")}
            },required=new[]{"prompt","use_references"},additionalProperties=false}};
        return new{tools=new[]{def}};
    }
    static string Post(string url,string key,Map request){
        var http=(HttpWebRequest)WebRequest.Create(url);
        http.Method="POST";http.Proxy=null;http.AllowAutoRedirect=false;
        http.Timeout=420000;http.ReadWriteTimeout=420000;http.KeepAlive=false;
        http.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
        http.ContentType="application/json";http.UserAgent="Codex-LAN-Images/2.8.2";
        byte[] bytes=Encoding.UTF8.GetBytes(Json.Serialize(request));http.ContentLength=bytes.Length;
        using(var stream=http.GetRequestStream())stream.Write(bytes,0,bytes.Length);
        using(var result=(HttpWebResponse)http.GetResponse()){
            if(result.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException();
            using(var stream=result.GetResponseStream())
            using(var buffer=new MemoryStream()){
                var chunk=new byte[65536];int n;
                while((n=stream.Read(chunk,0,chunk.Length))>0){
                    if(buffer.Length+n>70*1024*1024)throw new InvalidDataException();
                    buffer.Write(chunk,0,n);
                }
                return Encoding.UTF8.GetString(buffer.GetBuffer(),0,(int)buffer.Length);
            }
        }
    }
    static List<object> Pick(string target){
        using(var dlg=new OpenFileDialog{Title=Lang.T("选择要发送到 ")+target+Lang.T(" 的参考图片（最多 4 张，取消即不生成）"),Filter=Lang.T("图片|*.png;*.jpg;*.jpeg"),Multiselect=true,RestoreDirectory=true})
        using(var owner=new Form{TopMost=true,ShowInTaskbar=false,Opacity=0,Width=1,Height=1}){
            owner.Show();
            if(dlg.ShowDialog(owner)!=DialogResult.OK)return null;
            return References(dlg.FileNames);
        }
    }
    internal static List<object> References(string[] paths){
        if(paths.Length==0 || paths.Length>4)throw new ArgumentException();
        var refs=new List<object>();long total=0;
        foreach(string f in paths){
            var file=new FileInfo(f);
            if((total+=file.Length)>24*1024*1024)throw new ArgumentException();
            var data=File.ReadAllBytes(f);
            using(var stream=new MemoryStream(data))
            using(var im=Image.FromStream(stream,false,true)){
                string mime=im.RawFormat.Equals(ImageFormat.Png)?"image/png":im.RawFormat.Equals(ImageFormat.Jpeg)?"image/jpeg":null;
                if(mime==null)throw new InvalidDataException();
                refs.Add(new{image_url="data:"+mime+";base64,"+Convert.ToBase64String(data)});
            }
        }
        return refs;
    }
    static object Generate(string url,string output,Map args){
        string prompt=Str(args,"prompt"),size=Str(args,"size")??"auto";
        if(string.IsNullOrWhiteSpace(prompt)||prompt.Length>30000||args==null||!args.ContainsKey("use_references")||!(args["use_references"] is bool)||
          !new[]{"auto","1024x1024","1024x1536","1536x1024","1600x2000"}.Contains(size))return Error(Lang.T("请提供有效的提示词、参考图选项和尺寸。"));
        string key=Environment.GetEnvironmentVariable("CLIPROXY_API_KEY");
        if(string.IsNullOrWhiteSpace(key))return Error(Lang.T("中转密钥没有传入，请用新版切换器重新选择中转并重启 Codex。"));
        bool edit=(bool)args["use_references"];
        var body=new Map{{"model","gpt-image-2"},{"prompt",prompt},{"output_format","png"},{"size",size}};
        if(edit){
            try{
                var images=Pick(new Uri(url).Authority);
                if(images==null)return Error(Lang.T("已取消选择参考图，没有发起生图。"));
                body.Add("images",images);
            }catch{return Error(Lang.T("请在 Windows 中选择 1 到 4 张有效 PNG 或 JPEG，合计不超过 24 MB。"));}
        }
        try{
            Directory.CreateDirectory(output);
            using(var file=new FileStream(Path.Combine(output,Guid.NewGuid().ToString("N")+".tmp"),FileMode.CreateNew,FileAccess.Write,FileShare.None,512,FileOptions.DeleteOnClose))file.WriteByte(0);
        }catch{return Error(Lang.T("无法写入 ")+output+Lang.T("，未提交生图请求。"));}
        string stage=Lang.T("中转请求");
        try{
            string response=Post(url+(edit?"/images/edits":"/images/generations"),key,body);
            stage=Lang.T("图片数据解析");
            var res=Json.Deserialize<Map>(response);
            var data=res["data"] as IList;
            string b64=Str(data[0] as Map,"b64_json");
            if(String.IsNullOrEmpty(b64))return Error(Lang.T("中转没有返回完整的图片数据。"));
            byte[] raw=Convert.FromBase64String(b64);
            stage=Lang.T("PNG 完整性检查");
            var photo=new Photo(raw,DateTime.Now,Lang.T("中转"));
            stage=Lang.T("本地保存");
            string path=photo.Export(output).Replace('\\','/');
            var blocks=new List<object>();
            string link="<"+path.Replace("<","%3C").Replace(">","%3E")+">";
            string mismatch=size!="auto" && photo.Size.Replace(" × ","x")!=size ? Lang.T(" 实际尺寸与请求的 ")+size+Lang.T(" 不同，请向用户说明。") : "";
            blocks.Add(new{type="text",text=Lang.T("PNG 已保存并回读核对，")+photo.Size+Lang.T("，")+raw.Length+Lang.T(" 字节。")+mismatch+"\n"+path+Lang.T("\n请在回复中原样展示以下图片和文件链接：\n![生成图](")+link+Lang.T(")\n[打开 PNG 原图](")+link+")"});
            try{
                using(var original=photo.Preview()){
                    double ratio=Math.Min(1,768.0/Math.Max(original.Width,original.Height));
                    using(var thumb=new Bitmap(original,Math.Max(1,(int)(original.Width*ratio)),Math.Max(1,(int)(original.Height*ratio))))
                    using(var mem=new MemoryStream()){
                        thumb.Save(mem,ImageFormat.Png);
                        blocks.Add(new{type="image",mimeType="image/png",data=Convert.ToBase64String(mem.ToArray())});
                    }
                }
            }catch{}
            return new{content=blocks};
        }catch(WebException e){
            using(var r=e.Response as HttpWebResponse){
                return Error(Lang.T("中转图片接口失败，")+(r==null?e.Status.ToString():"HTTP "+(int)r.StatusCode)+Lang.T("。未确认已保存图片。"));
            }
        }catch(Exception e){return Error(stage+Lang.T("失败（")+e.GetType().Name+Lang.T("）。未确认已保存图片。"));}
    }
    [STAThread] public static int Main(string[] args){
        if(args.Length!=2 || !Path.IsPathRooted(args[1]))return 2;
        Uri u;
        if(!Uri.TryCreate(args[0],UriKind.Absolute,out u) || !(u.Scheme=="http"||u.Scheme=="https") || u.AbsolutePath!="/v1" || u.UserInfo!="" || u.Query!="" || u.Fragment!="")return 3;
        using(var reader=new StreamReader(Console.OpenStandardInput(),new UTF8Encoding(false)))
        using(var writer=new StreamWriter(Console.OpenStandardOutput(),new UTF8Encoding(false)){AutoFlush=true}){
            string line;
            while((line=reader.ReadLine())!=null){
                object id=null;
                try{
                    var req=Json.Deserialize<Map>(line);
                    if(!req.TryGetValue("id",out id))continue;
                    string method=Str(req,"method");
                    var p=Obj(req,"params");object result;
                    if(method=="initialize")result=new{protocolVersion=Str(p,"protocolVersion")??"2025-06-18",capabilities=new{tools=new{}},serverInfo=new{name="lan_images",version="2.8.2"},instructions=Instructions};
                    else if(method=="ping")result=new{};
                    else if(method=="tools/list")result=Tools();
                    else if(method=="resources/list")result=new{resources=new object[0]};
                    else if(method=="resources/templates/list")result=new{resourceTemplates=new object[0]};
                    else if(method=="tools/call" && Str(p,"name")==ToolName)result=Generate(args[0],args[1],Obj(p,"arguments"));
                    else {writer.WriteLine(Json.Serialize(new{jsonrpc="2.0",id,error=new{code=-32601,message="Unknown method or tool"}}));continue;}
                    writer.WriteLine(Json.Serialize(new{jsonrpc="2.0",id,result}));
                }catch(IOException){return 0;}
                catch{writer.WriteLine(Json.Serialize(new{jsonrpc="2.0",id,error=new{code=-32602,message="Invalid request"}}));}
            }
        }
        return 0;
    }
}
}
