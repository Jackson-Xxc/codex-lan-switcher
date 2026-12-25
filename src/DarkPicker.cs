using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace CodexLanSwitcher
{
    // Both lists draw their own rows, including the popup. No native list,
    // popup HWND, or light system scroll bar is created by the picker.
    internal sealed class DarkRows : Control
    {
        readonly DarkLogScrollBar rail = new DarkLogScrollBar();
        readonly bool sessions;
        readonly int pitch;
        int selected=-1, top, hot=-1;
        internal readonly List<object> Items = new List<object>();
        internal event EventHandler SelectedIndexChanged, Committed, Dismissed;
        internal int Capacity { get { return Math.Max(1,(Height-10)/pitch); } }
        internal int FirstVisible { get { return top; } }
        internal int SelectedIndex {
            get {return selected;}
            set {
                int next=value>=0&&value<Items.Count?value:-1;
                bool changed=selected!=next; selected=next;
                if(next<top)Scroll(next);
                else if(next>=top+Capacity)Scroll(next-Capacity+1);
                else Scroll(top);
                if(changed&&SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
            }
        }
        internal object SelectedItem {get{return selected>=0&&selected<Items.Count?Items[selected]:null;}}
        internal void ClearItems(){
            Items.Clear();hot=-1;top=0;SelectedIndex=-1;
        }
        public DarkRows():this(false){}
        internal DarkRows(bool isSession){
            sessions=isSession;pitch=isSession?37:29;
            AccessibleRole=AccessibleRole.List;
            ForeColor=UiTheme.Text;BackColor=UiTheme.InputSurface;Font=UiTheme.BodyFont;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.ResizeRedraw,true);
            TabStop=true;Cursor=Cursors.Hand;
            rail.TabStop=false;rail.BackColor=BackColor;
            rail.ValueChanged+=delegate{Scroll(rail.Value);};Controls.Add(rail);
        }
        protected override void OnSizeChanged(EventArgs e){
            base.OnSizeChanged(e);
            if(rail==null||pitch==0)return;
            if(sessions&&Width>20&&Height>20){
                using(var edge=UiGeometry.RoundedRectangle(new Rectangle(0,0,Width,Height),10)){
                    var old=Region;Region=new Region(edge);if(old!=null)old.Dispose();
                }
            }
            rail.SetBounds(Math.Max(0,Width-15),7,10,Math.Max(8,Height-14));Scroll(top);
        }
        void Scroll(int n){
            top=Math.Max(0,Math.Min(n,Items.Count-Capacity));
            rail.SetMetrics(Items.Count,Capacity,top);
            Invalidate();
        }
        int Row(Point p){
            if(!ClientRectangle.Contains(p)||p.Y<5||p.X<5||p.X>Width-(Items.Count>Capacity?16:4))return -1;
            int r=(p.Y-5)/pitch;return r>=Capacity||r+top>=Items.Count?-1:r+top;
        }
        protected override void OnMouseMove(MouseEventArgs e){
            base.OnMouseMove(e);int n=Row(e.Location);
            if(hot!=n){hot=n;Invalidate();}
        }
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hot=-1;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){
            base.OnMouseDown(e);
            if(e.Button!=MouseButtons.Left)return;
            Focus();int r=Row(e.Location);if(r>=0)SelectedIndex=r;
        }
        protected override void OnMouseUp(MouseEventArgs e){
            base.OnMouseUp(e);
            if(e.Button==MouseButtons.Left&&Row(e.Location)>=0&&Row(e.Location)==selected&&Committed!=null)
                Committed(this,EventArgs.Empty);
        }
        protected override void OnMouseWheel(MouseEventArgs e){
            hot=-1;Scroll(top-Math.Sign(e.Delta)*Math.Min(3,Capacity));
        }
        protected override bool IsInputKey(Keys k){
            switch(k&Keys.KeyCode){
                case Keys.Up:case Keys.Down:case Keys.End:case Keys.Home:
                case Keys.PageUp:case Keys.PageDown:case Keys.Escape:case Keys.Enter:return true;
            }
            return base.IsInputKey(k);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            int n=selected;
            switch(e.KeyCode){
                case Keys.Up:n--;break;case Keys.Down:n++;break;
                case Keys.PageUp:n-=Capacity;break;case Keys.PageDown:n+=Capacity;break;
                case Keys.Home:n=0;break;case Keys.End:n=Items.Count-1;break;
                case Keys.Enter:case Keys.Space:if(Committed!=null)Committed(this,EventArgs.Empty);e.SuppressKeyPress=true;return;
                case Keys.Escape:if(Dismissed!=null)Dismissed(this,EventArgs.Empty);e.SuppressKeyPress=true;return;
                default:base.OnKeyDown(e);return;
            }
            e.SuppressKeyPress=true;SelectedIndex=Math.Max(0,Math.Min(Items.Count-1,n));
        }
        internal static void Label(Graphics g, string s, Rectangle r, Font font, Color color, bool right=false){
            TextRenderer.DrawText(g,s,font,r,color,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|
                TextFormatFlags.NoPrefix|TextFormatFlags.NoPadding|(right?TextFormatFlags.Right:TextFormatFlags.Left));
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(BackColor);
            if(sessions){
                using(var outline=UiGeometry.RoundedRectangle(new Rectangle(0,0,Width-1,Height-1),10))
                using(var border=new Pen(UiTheme.Border))g.DrawPath(border,outline);
            }
            int w=Width-(Items.Count>Capacity?23:10);
            for(int i=top;i<Math.Min(Items.Count,top+Capacity);i++){
                int y=5+(i-top)*pitch;
                bool active=i==selected;
                if(active||i==hot){
                    using(var outline=UiGeometry.RoundedRectangle(new Rectangle(5,y,w,pitch-2),7))
                    using(var bg=new SolidBrush(active?UiTheme.BlueSoft:UiTheme.Soft))g.FillPath(bg,outline);
                }
                if(active){
                    using(var pen=new Pen(UiTheme.Blue,3)){pen.StartCap=pen.EndCap=LineCap.Round;g.DrawLine(pen,10,y+8,10,y+pitch-10);}
                }
                var ink=active?UiTheme.Ink:UiTheme.Text;
                if(sessions){
                    var row=(SessionChoice)Items[i];
                    Label(g,row.Start,new Rectangle(19,y,148,pitch-2),Font,ink);
                    Label(g,Lang.T("更新 ")+row.Modified.ToString("MM-dd HH:mm:ss"),new Rectangle(171,y,149,pitch-2),Font,active?UiTheme.Ink:UiTheme.Muted);
                    Label(g,row.FileSize,new Rectangle(w-80,y,74,pitch-2),Font,UiTheme.Muted,true);
                }else{
                    var pic=(Photo)Items[i];
                    Label(g,pic.Time.ToString("MM-dd HH:mm:ss"),new Rectangle(19,y,116,pitch-2),Font,ink);
                    Label(g,pic.Size,new Rectangle(143,y,w-198,pitch-2),Font,ink);
                    Label(g,pic.Origin,new Rectangle(w-52,y,44,pitch-2),Font,active?UiTheme.GreenInk:UiTheme.Muted,true);
                }
            }
        }
    }

    internal sealed class SessionPicker : Control, IMessageFilter
    {
        internal readonly List<object> Items=new List<object>();
        internal event EventHandler SelectedIndexChanged;
        readonly DarkRows rows=new DarkRows(true);
        int selected=-1;
        bool hover;
        internal bool Opened {get;private set;}
        internal int SelectedIndex {
            get{return selected;}
            set{
                int n=value>=0&&value<Items.Count?value:-1;
                bool changed=n!=selected;selected=n;Invalidate();
                if(changed&&SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
            }
        }
        internal object SelectedItem {get{return selected<0||selected>=Items.Count?null:Items[selected];}}
        internal void ClearItems(){
            HidePopup(false);Items.Clear();SelectedIndex=-1;
        }
        internal SessionPicker(){
            Font=UiTheme.BodyFont;BackColor=UiTheme.Surface;ForeColor=UiTheme.Ink;
            Cursor=Cursors.Hand;TabStop=true;AccessibleRole=AccessibleRole.ComboBox;
            SetStyle(ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint,true);
            rows.Visible=false;rows.TabStop=false;rows.AccessibleName=Lang.T("最近更新的会话列表");
            rows.Committed+=delegate{int n=rows.SelectedIndex;HidePopup(true);SelectedIndex=n;};
            rows.Dismissed+=delegate{HidePopup(true);};
        }
        internal void ShowPopup(){
            if(Opened||Items.Count==0||!Enabled)return;
            var form=FindForm();if(form==null)return;
            var pt=form.PointToClient(PointToScreen(new Point(0,Height+6)));
            if(rows.Parent!=form)form.Controls.Add(rows);
            rows.ClearItems();rows.Items.AddRange(Items);
            rows.SetBounds(pt.X,pt.Y,Width,Math.Min(Items.Count,9)*37+10);
            rows.SelectedIndex=selected;rows.Visible=true;rows.BringToFront();Opened=true;
            form.Deactivate+=LostWindow;Application.AddMessageFilter(this);rows.Focus();Invalidate();
        }
        void LostWindow(object sender,EventArgs e){HidePopup(false);}
        internal void HidePopup(bool refocus){
            if(!Opened)return;
            Opened=false;Application.RemoveMessageFilter(this);
            var form=FindForm();if(form!=null)form.Deactivate-=LostWindow;
            if(!rows.IsDisposed)rows.Visible=false;
            if(refocus&&CanFocus)Focus();Invalidate();
        }
        public bool PreFilterMessage(ref Message m){
            if(!Opened)return false;
            if(m.Msg==0x201||m.Msg==0x204||m.Msg==0x207||m.Msg==0xa1){
                if(m.HWnd!=Handle&&!rows.RectangleToScreen(rows.ClientRectangle).Contains(MousePosition))HidePopup(false);
            }
            if(m.Msg==0x100){
                Keys key=(Keys)m.WParam.ToInt32();
                if(key==Keys.Escape||key==Keys.F4){HidePopup(true);return true;}
                if(key==Keys.Tab){HidePopup(true);return false;}
            }
            return false;
        }
        protected override void Dispose(bool disposing){
            if(disposing){HidePopup(false);if(!rows.IsDisposed)rows.Dispose();}base.Dispose(disposing);
        }
        protected override void OnClick(EventArgs e){base.OnClick(e);if(Opened)HidePopup(true);else ShowPopup();}
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=false;Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override bool IsInputKey(Keys key){
            switch(key&Keys.KeyCode){case Keys.Up:case Keys.Down:case Keys.Enter:case Keys.Space:case Keys.F4:return true;}
            return base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e){
            if(e.KeyCode==Keys.Space||e.KeyCode==Keys.Enter||e.KeyCode==Keys.F4||(e.Alt&&e.KeyCode==Keys.Down)){
                e.SuppressKeyPress=true;ShowPopup();return;
            }
            if(e.KeyCode==Keys.Up||e.KeyCode==Keys.Down){
                SelectedIndex=Math.Max(0,Math.Min(Items.Count-1,selected+(e.KeyCode==Keys.Up?-1:1)));e.SuppressKeyPress=true;return;
            }
            base.OnKeyDown(e);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);
            using(var path=UiGeometry.RoundedRectangle(new Rectangle(1,1,Width-3,Height-3),10))
            using(var fill=new SolidBrush(hover?UiTheme.Soft:UiTheme.Surface))
            using(var edge=new Pen(Opened||Focused?UiTheme.Blue:UiTheme.Border)){
                g.FillPath(fill,path);g.DrawPath(edge,path);
            }
            var entry=SelectedItem as SessionChoice;
            if(entry==null)DarkRows.Label(g,Lang.T("暂无会话"),new Rectangle(14,0,Width-48,Height),Font,UiTheme.Muted);
            else{
                DarkRows.Label(g,entry.Start,new Rectangle(14,0,147,Height),Font,Enabled?UiTheme.Ink:UiTheme.Muted);
                DarkRows.Label(g,Lang.T("更新 ")+entry.Modified.ToString("MM-dd HH:mm"),new Rectangle(164,0,134,Height),Font,UiTheme.Muted);
                DarkRows.Label(g,entry.FileSize,new Rectangle(301,0,Width-345,Height),Font,UiTheme.Muted,true);
            }
            int x=Width-22,y=Height/2;
            using(var pen=new Pen(Opened?UiTheme.Blue:UiTheme.Muted,1.8f)){
                int dy=Opened?-2:2;
                g.DrawLines(pen,new[]{new Point(x-5,y-dy),new Point(x,y+dy),new Point(x+5,y-dy)});
            }
        }
    }

}
