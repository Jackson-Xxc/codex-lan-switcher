using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace CodexLanSwitcher
{
    // A connection is data only. Never import commands, provider configuration or an admin secret.
    internal sealed class Connection
    {
        internal string Url, Key;

        internal static Connection Read(string path)
        {
            path = Path.GetFullPath(path);
            if(new Uri(path).IsUnc || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException();
            string json;
            using(var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                if(file.Length < 32 || file.Length > 4096)throw new InvalidDataException();
                using(var reader = new StreamReader(file, new UTF8Encoding(false,true)))
                    json = reader.ReadToEnd();
            }
            var map = new JavaScriptSerializer{RecursionLimit=3, MaxJsonLength=4096}
                .DeserializeObject(json) as Dictionary<string,object>;
            if(map==null || map.Count!=3 || (string)map["format"]!="codex-lan-v1")
                throw new InvalidDataException();
            string url = CodexModeManager.NormalizeBaseUrl((string)map["base_url"]);
            var uri = new Uri(url);
            IPAddress ip;
            if(!IPAddress.TryParse(uri.Host,out ip) || ip.GetAddressBytes().Length!=4 ||
                uri.Port<1024 || url!="http://"+ip.ToString()+":"+uri.Port+"/v1")
                throw new InvalidDataException();
            byte[] b=ip.GetAddressBytes();
            if(!(ip.Equals(IPAddress.Loopback) || b[0]==10 || (b[0]==172 && b[1]>=16 && b[1]<=31)
                || (b[0]==192 && b[1]==168)))throw new InvalidDataException();
            string key = (string)map["client_key"];
            if(!Regex.IsMatch(key??"", @"\A[a-f0-9]{64}\z"))throw new InvalidDataException();
            return new Connection {Url=url, Key=key};
        }

        // Console-free checks for deployment tools. Only an explicit probe contacts the host.
        internal static int Check(string file, bool probe)
        {
            Connection c;
            try { c=Read(file); } catch {return 41;}
            if(!probe)return 0;
            try { NetworkTester.FetchCatalog(c.Url,c.Key);return 0; }
            catch(WebException e) {
                var response = e.Response as HttpWebResponse;
                if(response==null)return 42;
                using(response)return response.StatusCode==HttpStatusCode.Unauthorized?43:44;
            } catch {return 45;}
        }
    }

    internal sealed partial class MainForm
    {
        private PillButton importButton;
        internal string InitialConnection;

        private void AddImport(Control parent)
        {
            importButton=CreateActionButton(Lang.T("导入连接文件"),new Point(550,21),new Size(144,36),
                UiTheme.BlueSoft,UiTheme.SoftHover,UiTheme.Ink,Color.Transparent);
            importButton.AccessibleDescription=Lang.T("选择主机导出的 JSON 文件，仅填入地址和密钥");
            importButton.Click+=delegate {
                using(var pick=new OpenFileDialog{Title=Lang.T("导入主机连接文件"),Filter=Lang.T("中转连接文件 (*.json)|*.json"),
                    CheckFileExists=true, Multiselect=false, RestoreDirectory=true}) {
                    if(pick.ShowDialog(this)==DialogResult.OK)ImportConnection(pick.FileName);
                }
            };
            parent.Controls.Add(importButton);
            baseUrlBox.TextChanged+=delegate { if(keyBox.TextLength!=0)ClearKeyInput(); };
        }

        private void ShowImportedDetails()
        {
            syncLabel.Text=Lang.T("已导入，等待确认");
            statusBox.Text=Lang.T("已填入连接信息，尚未发送请求。\r\n\r\n目标    ")+baseUrlBox.Text+
                Lang.T("\r\n\r\n请向主机管理员核对地址。确认后点击「使用局域网中转」。\r\n连接文件含客户端密钥，请妥善保管。");
            UpdateLogScrollBar();
        }

        private void ImportConnection(string path)
        {
            try {
                Connection c=Connection.Read(path);
                ClearKeyInput();
                baseUrlBox.Text=c.Url;
                keyBox.Text=c.Key;
                ShowImportedDetails();
            } catch {
                SwitcherNotice.Tell(this,Lang.T("无法导入连接"),Lang.T("请选择主机导出的本地 JSON 连接文件。\r\n也可以手动填写地址和客户端密钥。"));
            }
        }
    }
}
