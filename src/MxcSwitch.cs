using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

// A change performed by the local checker is managed only while the original
// bytes and the exact post-change configuration form a verified pair. A manually
// edited configuration must never be restored over a different provider.
internal static partial class MxcSetting
{
    internal static byte[] ConfigForCheck(string home)
    {
        string path=Path.Combine(home,"config.toml");
        try {File.GetAttributes(path);}
        catch(FileNotFoundException) {return null;}
        catch(DirectoryNotFoundException) {return null;}
        return Read(path);
    }
    internal static bool CanAddPreference(byte[] current)
    {
        return current==null || !Changed(current).SequenceEqual(current);
    }
    internal static bool RestoreMatching(string home,byte[] expected)
    {
        if(expected==null)return false;
        return ApplyGuarded(home,true,null,expected).StartsWith(Lang.T("已恢复原配置"),StringComparison.Ordinal);
    }

    internal static string PreferenceLabel(string home)
    {
        string file = Path.Combine(home, "config.toml");
        try {
            if (!File.Exists(file)) return Lang.T("沙箱偏好  ·  默认");
            string text = File.ReadAllText(file, Encoding.UTF8);
            var flag = Regex.Match(text, @"(?m)^[ \t]*prefer_mxc[ \t]*=[ \t]*(true|false)[ \t]*(?:#[^\r\n]*)?\r?$");
            if (flag.Success) {
                string before = text.Substring(0, flag.Index);
                var headers = Regex.Matches(before, @"(?m)^[ \t]*\[([^\]\r\n]+)\]");
                if (headers.Count > 0 && headers[headers.Count-1].Groups[1].Value.Trim()=="features")
                    return flag.Groups[1].Value=="true" ? Lang.T("沙箱偏好  ·  优先使用 MXC") : Lang.T("沙箱偏好  ·  未优先使用 MXC");
            }
            return Lang.T("沙箱偏好  ·  默认");
        } catch { return Lang.T("沙箱偏好  ·  未能读取"); }
    }

    internal static string ModeBaseline(string home, string text, out bool carry)
    {
        carry=false;
        if (!CanUndo(home)) return text;
        byte[] current=Read(Path.Combine(home,"config.toml"));
        var utf=new UTF8Encoding(false,true);
        if (utf.GetString(current).TrimStart('\uFEFF')!=text)
            throw new InvalidOperationException(Lang.T("配置已变化，请刷新状态后重试。"));
        var original=Read(Backup(home,current));
        if (!Changed(original).SequenceEqual(current)) throw new InvalidOperationException(Lang.T("MXC 备份不匹配。"));
        carry=true;
        return utf.GetString(original).TrimStart('\uFEFF');
    }

    internal static string ForMode(string home, string baseline, bool carry)
    {
        if (!carry) return baseline;
        var utf=new UTF8Encoding(false,true);
        var clean=utf.GetBytes(baseline);
        var result=Changed(clean);
        if (result.SequenceEqual(clean)) return baseline;
        // The undo image must contain the *new* provider, model catalog and MCP
        // entries, with the old preference. Never copy a prior provider wholesale.
        string path=Backup(home,result);
        if (!File.Exists(path)) {
            using (var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                stream.Write(clean,0,clean.Length);
        }
        if (!Read(path).SequenceEqual(clean))
            throw new IOException(Lang.T("无法确认当前模式对应的 MXC 备份，未切换。"));
        return utf.GetString(result);
    }
}
