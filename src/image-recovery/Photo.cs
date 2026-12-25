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

class Photo {
    public DateTime Time;
    public string Origin, Size;
    public byte[] Data;
    public override string ToString() { return Time.ToString("MM-dd HH:mm:ss")+"    "+Size+"    "+Origin; }
    static uint U32(byte[] a,int i) {
        return ((uint)a[i]<<24)|((uint)a[i+1]<<16)|((uint)a[i+2]<<8)|a[i+3];
    }
    static readonly uint[] Table=Enumerable.Range(0,256).Select(x=>{
        uint v=(uint)x;
        for(int i=0;i<8;i++) v=(v>>1)^((v&1)==0?0:0xedb88320u);
        return v;
    }).ToArray();
    static void CheckPng(byte[] a) {
        if(a.Length<45 || U32(a,0)!=0x89504e47 || U32(a,4)!=0x0d0a1a0a ||
           U32(a,12)!=0x49484452 || (ulong)U32(a,16)*U32(a,20)>64000000UL)
            throw new InvalidDataException();
        int p=8;
        while(p<=a.Length-12) {
            uint n=U32(a,p);
            if(n>a.Length-p-12) break;
            int end=p+8+(int)n;
            uint crc=0xffffffff;
            for(int j=p+4;j<end;j++) crc=(crc>>8)^Table[(crc^a[j])&255];
            if(~crc!=U32(a,end)) break;
            if(U32(a,p+4)==0x49454e44 && n==0 && end+4==a.Length) return;
            p=end+4;
        }
        throw new InvalidDataException();
    }
    public Photo(byte[] data,DateTime time,string source) {
        CheckPng(data);
        using(var m=new MemoryStream(data))
        using(var im=Image.FromStream(m,false,true)) {
            Size=im.Width+" × "+im.Height;
        }
        Data=data; Time=time; Origin=source;
    }
    public Bitmap Preview() {
        using(var m=new MemoryStream(Data))
        using(var im=Image.FromStream(m,false,true)) return new Bitmap(im);
    }
    public string Export(string dir) {
        Directory.CreateDirectory(dir);
        string stem=Path.Combine(dir,"Codex_"+Time.ToString("yyyyMMdd_HHmmss"));
        string temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write)) {
            f.Write(Data,0,Data.Length);
        }
        try {
            if(!File.ReadAllBytes(temp).SequenceEqual(Data)) throw new IOException(Lang.T("写入后校验失败"));
            for(int i=0;i<1000;i++){
                string path=stem+(i==0?"":"_"+i)+".png";
                if(File.Exists(path)) continue;
                File.Move(temp,path);
                return path;
            }
            throw new IOException(Lang.T("同名文件过多，请换一个文件夹"));
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
}
