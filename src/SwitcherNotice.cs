using System;
using System.Drawing;
using System.Windows.Forms;

namespace CodexLanSwitcher
{
    // App-owned messages use the same palette and buttons as the two main screens.
    // Windows still owns folder selection and the last-resort exception dialog.
    internal sealed class SwitcherNotice : Form
    {
        readonly PillButton confirm = new PillButton();
        readonly PillButton cancel = new PillButton();
        readonly DiagnosticText body = new DiagnosticText();

        SwitcherNotice(string title, string message, string action)
        {
            SuspendLayout();
            bool ask = !String.IsNullOrEmpty(action);
            Text = title;
            AccessibleName = title;
            BackColor = UiTheme.Canvas;
            ForeColor = UiTheme.Ink;
            Font = UiTheme.BodyFont;
            DoubleBuffered = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.Dpi;
            int lines = Math.Max(2, Math.Min(14, message.Split('\n').Length));
            int h = lines * UiTheme.BodyFont.Height + 6;
            ClientSize = new Size(548, h+168);
            var mark = new PictureBox { Image = AssetLoader.LoadPng("CodexLanSwitcher.AppIcon.png"),
                SizeMode=PictureBoxSizeMode.Zoom, Location = new Point(21,16), Size = new Size(35,35) };
            Controls.Add(mark);
            Label heading = new Label();
            DialogControls.Caption(this, heading, title, 65, 14, 460, 38, UiTheme.SectionFont, UiTheme.Ink);
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) {
                if(e.Button == MouseButtons.Left)NativeWindowStyle.BeginWindowDrag(Handle);
            };
            mark.MouseDown += drag;
            heading.MouseDown += drag;
            MouseDown += drag;
            HandleCreated += delegate {NativeWindowStyle.TryEnableRoundedCorners(Handle);};
            FormClosed += delegate {if(mark.Image != null){mark.Image.Dispose();mark.Image = null;}};
            var card = DialogControls.Card(this,22,65,504,h+32,UiTheme.Surface,14);
            body.SetBounds(17,16,465,h);
            body.AccessibleName = title;
            body.BorderStyle = BorderStyle.None;
            body.Multiline = true;
            body.ReadOnly = true;
            body.TabStop = false;
            body.BackColor = UiTheme.Surface;
            body.ForeColor = UiTheme.Text;
            body.Font = UiTheme.BodyFont;
            body.Text = message;
            body.Rail.BackColor = body.BackColor;
            body.Rail.SetBounds(486,13,10,h+6);
            card.Controls.Add(body);
            card.Controls.Add(body.Rail);

            DialogControls.ActionAt(this,confirm,ask ? action : Lang.T("知道了"),386,h+112,140,37,1);
            confirm.DialogResult = DialogResult.OK;
            if(ask) {
                DialogControls.ActionAt(this,cancel,Lang.T("取消"),272,h+112,104,37,0);
                cancel.DialogResult = DialogResult.Cancel;
                // Closing or pressing Enter without selecting an action cannot commit a change.
                CancelButton = cancel;
                ActiveControl = cancel;
            } else {
                cancel.Dispose();
                AcceptButton = confirm;
                CancelButton = confirm;
                ActiveControl = confirm;
            }
            Load += delegate {
                int size = Math.Max(2, Math.Min(14, TextBoxScroll.LineCount(body)));
                int fit = size * TextBoxScroll.LineHeight(body) + 4;
                card.Height = fit + 32;
                body.Height = fit;
                body.Rail.Height = fit + 6;
                ClientSize = new Size(ClientSize.Width, fit+168);
                confirm.Top = fit+112;
                if(ask)cancel.Top = confirm.Top;
                body.SelectionStart=0;
                body.SelectionLength=0;
                body.ScrollToCaret();
                body.SyncRail();
                CenterToParent();
            };
            ResumeLayout(false);
        }

        internal static bool Ask(Form owner, string title, string message, string action)
        {
            using(var notice = new SwitcherNotice(title, message, action))
                return notice.ShowDialog(owner) == DialogResult.OK;
        }

        internal static void Tell(Form owner,string title,string message)
        {
            using(var notice = new SwitcherNotice(title,message,null))
                notice.ShowDialog(owner);
        }
    }
}
