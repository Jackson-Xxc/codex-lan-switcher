using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Xml;

namespace CodexLanSwitcher
{
    internal static class LanguageSwitch
    {
        internal static PillButton Attach(Form window, Action refresh)
        {
            var button = new PillButton { Name = "languageButton" };
            DialogControls.ActionAt(window, button, NextLabel(), 596, 5, 90, 30, 0);
            button.Font = UiTheme.SmallFont;
            button.Click += delegate {
                bool saved = Lang.Toggle();
                window.SuspendLayout();
                try {
                    UpdateCaptions(window, button);
                    button.Text = button.AccessibleName = NextLabel();
                    refresh();
                } finally {
                    window.ResumeLayout(true);
                    window.Invalidate(true);
                }
                if (!saved)
                    SwitcherNotice.Tell(window, Lang.English ? "Language" : "界面语言",
                        Lang.English ? "Could not save the language preference. This selection applies to this window only."
                                     : "语言偏好未能保存，本次选择只在当前窗口有效。");
            };
            return button;
        }

        private static string NextLabel() { return Lang.English ? "简体中文" : "English"; }
        private static void UpdateCaptions(Control control, Control skip)
        {
            if (control == skip || control is TextBoxBase) return;
            if (control is Form || control is Label || control is ButtonBase)
                control.Text = Lang.Caption(control.Text);
            if (!String.IsNullOrEmpty(control.AccessibleName))
                control.AccessibleName = Lang.Caption(control.AccessibleName);
            if (!String.IsNullOrEmpty(control.AccessibleDescription))
                control.AccessibleDescription = Lang.Caption(control.AccessibleDescription);
            foreach (Control child in control.Controls) UpdateCaptions(child, skip);
        }
    }

    internal static class UiTheme
    {
        internal static readonly Color Canvas = Color.FromArgb(7, 10, 15);
        internal static readonly Color Surface = Color.FromArgb(22, 30, 41);
        internal static readonly Color InputSurface = Color.FromArgb(9, 15, 23);
        internal static readonly Color StatusSurface = Color.FromArgb(9, 15, 23);
        internal static readonly Color Ink = Color.FromArgb(238, 244, 255);
        internal static readonly Color Text = Color.FromArgb(207, 216, 230);
        internal static readonly Color Muted = Color.FromArgb(151, 166, 190);
        internal static readonly Color Faint = Color.FromArgb(102, 120, 149);
        internal static readonly Color Border = Color.FromArgb(47, 60, 79);
        internal static readonly Color Soft = Color.FromArgb(33, 44, 60);
        internal static readonly Color SoftHover = Color.FromArgb(45, 59, 80);
        internal static readonly Color SoftPressed = Color.FromArgb(25, 34, 47);
        internal static readonly Color Secondary = Color.FromArgb(23, 33, 48);
        internal static readonly Color SecondaryHover = Color.FromArgb(35, 49, 70);
        internal static readonly Color Disabled = Color.FromArgb(35, 43, 55);
        internal static readonly Color Blue = Color.FromArgb(65, 128, 255);
        internal static readonly Color Mint = Color.FromArgb(45, 212, 191);
        internal static readonly Color GreenInk = Color.FromArgb(137, 230, 195);
        internal static readonly Color Warning = Color.FromArgb(251, 189, 122);
        internal static readonly Color GreenSoft = Color.FromArgb(17, 52, 43);
        internal static readonly Color BlueSoft = Color.FromArgb(22, 43, 82);

        internal static readonly Font BodyFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
        internal static readonly Font SmallFont = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);
        internal static readonly Font TinyFont = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular, GraphicsUnit.Point);
        internal static readonly Font LabelFont = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold, GraphicsUnit.Point);
        internal static readonly Font InputFont = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular, GraphicsUnit.Point);
        internal static readonly Font ButtonFont = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point);
        internal static readonly Font SectionFont = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold, GraphicsUnit.Point);
        internal static readonly Font TitleFont = new Font("Microsoft YaHei UI", 19F, FontStyle.Bold, GraphicsUnit.Point);
        internal static readonly Font EyebrowFont = new Font("Segoe UI", 7.5F, FontStyle.Bold, GraphicsUnit.Point);
        internal static readonly Font StatusFont = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular, GraphicsUnit.Point);

        internal static Color Blend(Color from, Color to, float amount)
        {
            amount = Math.Max(0f, Math.Min(1f, amount));
            return Color.FromArgb(
                (int)(from.A + (to.A - from.A) * amount),
                (int)(from.R + (to.R - from.R) * amount),
                (int)(from.G + (to.G - from.G) * amount),
                (int)(from.B + (to.B - from.B) * amount));
        }
    }

    internal static class UiGeometry
    {
        internal static GraphicsPath RoundedRectangle(Rectangle rectangle, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, radius * 2);
            Rectangle arc = new Rectangle(rectangle.X, rectangle.Y, diameter, diameter);
            path.AddArc(arc, 180, 90);
            arc.X = rectangle.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = rectangle.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = rectangle.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class RoundedPanel : Panel
    {
        private int radius;

        internal int Radius
        {
            get { return radius; }
            set
            {
                radius = Math.Max(1, value);
                UpdateRoundedRegion();
                Invalidate();
            }
        }
        internal Color BorderColor { get; set; }

        internal RoundedPanel()
        {
            Radius = 14;
            BorderColor = UiTheme.Border;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor, true);
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            UpdateRoundedRegion();
        }

        private void UpdateRoundedRegion()
        {
            if (Width <= 0 || Height <= 0)
            {
                return;
            }
            using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width, Height), Radius))
            {
                Region oldRegion = Region;
                Region = new Region(path);
                if (oldRegion != null)
                {
                    oldRegion.Dispose();
                }
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color surrounding = Parent == null ? UiTheme.Canvas : Parent.BackColor;
            e.Graphics.Clear(surrounding);
            using (GraphicsPath path = UiGeometry.RoundedRectangle(
                new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1)), Radius))
            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                e.Graphics.FillPath(brush, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (BorderColor.A == 0)
            {
                return;
            }
            using (GraphicsPath path = UiGeometry.RoundedRectangle(new Rectangle(0, 0, Width - 1, Height - 1), Radius))
            using (Pen pen = new Pen(BorderColor))
            {
                e.Graphics.DrawPath(pen, path);
            }
        }
    }

    internal sealed class PillButton : Button
    {
        private readonly System.Windows.Forms.Timer hoverTimer;
        private float hoverAmount;
        private float hoverTarget;
        private bool pressed;

        internal Color NormalBackColor { get; set; }
        internal Color HoverBackColor { get; set; }
        internal Color PressedBackColor { get; set; }
        internal Color DisabledBackColor { get; set; }
        internal Color BorderColor { get; set; }
        internal int Radius { get; set; }

        internal PillButton()
        {
            NormalBackColor = UiTheme.Soft;
            HoverBackColor = Color.White;
            PressedBackColor = UiTheme.Disabled;
            DisabledBackColor = UiTheme.Disabled;
            BorderColor = Color.Transparent;
            Radius = 14;
            Cursor = Cursors.Hand;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);

            hoverTimer = new System.Windows.Forms.Timer();
            hoverTimer.Interval = 15;
            hoverTimer.Tick += delegate
            {
                hoverAmount += (hoverTarget - hoverAmount) * 0.28f;
                if (Math.Abs(hoverTarget - hoverAmount) < 0.01f)
                {
                    hoverAmount = hoverTarget;
                    hoverTimer.Stop();
                }
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverTarget = 1f;
            hoverTimer.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTarget = 0f;
            pressed = false;
            hoverTimer.Start();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            base.OnMouseDown(mevent);
            pressed = true;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            pressed = false;
            Invalidate();
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            Cursor = Enabled ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            pevent.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color surrounding = Parent == null ? UiTheme.Canvas : Parent.BackColor;
            pevent.Graphics.Clear(surrounding);
            Color background = Enabled
                ? (pressed ? PressedBackColor : UiTheme.Blend(NormalBackColor, HoverBackColor, hoverAmount))
                : DisabledBackColor;
            Color textColor = Enabled ? ForeColor : Color.FromArgb(103, 114, 132);
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiGeometry.RoundedRectangle(bounds, Radius))
            using (SolidBrush brush = new SolidBrush(background))
            {
                pevent.Graphics.FillPath(brush, path);
                if (BorderColor.A > 0)
                {
                    using (Pen pen = new Pen(BorderColor))
                    {
                        pevent.Graphics.DrawPath(pen, path);
                    }
                }
            }

            Rectangle textBounds = ClientRectangle;
            if (pressed)
            {
                textBounds.Offset(0, 1);
            }
            TextRenderer.DrawText(pevent.Graphics, Text, Font, textBounds, textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

            if (Focused && ShowFocusCues)
            {
                Rectangle focus = new Rectangle(4, 4, Width - 9, Height - 9);
                ControlPaint.DrawFocusRectangle(pevent.Graphics, focus, textColor, Color.Transparent);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hoverTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class SvgWindowButton : Control
    {
        private struct SvgLine
        {
            internal float X1;
            internal float Y1;
            internal float X2;
            internal float Y2;
        }

        private readonly List<SvgLine> lines;
        private readonly System.Windows.Forms.Timer hoverTimer;
        private readonly bool danger;
        private float viewWidth;
        private float viewHeight;
        private float hoverAmount;
        private float hoverTarget;
        private bool pressed;

        internal SvgWindowButton(string resourceName, bool isDanger)
        {
            lines = new List<SvgLine>();
            danger = isDanger;
            viewWidth = 24f;
            viewHeight = 24f;
            LoadSvg(resourceName);

            Cursor = Cursors.Hand;
            TabStop = false;
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint |
                ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.StandardClick, false);
            BackColor = Color.Transparent;

            hoverTimer = new System.Windows.Forms.Timer();
            hoverTimer.Interval = 15;
            hoverTimer.Tick += delegate
            {
                hoverAmount += (hoverTarget - hoverAmount) * 0.3f;
                if (Math.Abs(hoverTarget - hoverAmount) < 0.01f)
                {
                    hoverAmount = hoverTarget;
                    hoverTimer.Stop();
                }
                Invalidate();
            };
        }

        private void LoadSvg(string resourceName)
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        AddFallbackLines();
                        return;
                    }

                    XmlDocument document = new XmlDocument();
                    document.XmlResolver = null;
                    document.Load(stream);
                    XmlElement root = document.DocumentElement;
                    if (root != null)
                    {
                        string[] viewBox = root.GetAttribute("viewBox").Split(
                            new char[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
                        if (viewBox.Length == 4)
                        {
                            viewWidth = float.Parse(viewBox[2], CultureInfo.InvariantCulture);
                            viewHeight = float.Parse(viewBox[3], CultureInfo.InvariantCulture);
                        }
                    }

                    XmlNodeList svgLines = document.GetElementsByTagName("line");
                    foreach (XmlNode node in svgLines)
                    {
                        SvgLine line = new SvgLine();
                        line.X1 = ParseAttribute(node, "x1");
                        line.Y1 = ParseAttribute(node, "y1");
                        line.X2 = ParseAttribute(node, "x2");
                        line.Y2 = ParseAttribute(node, "y2");
                        lines.Add(line);
                    }
                }
            }
            catch
            {
                lines.Clear();
            }

            if (lines.Count == 0)
            {
                AddFallbackLines();
            }
        }

        private static float ParseAttribute(XmlNode node, string name)
        {
            XmlAttribute attribute = node.Attributes == null ? null : node.Attributes[name];
            return attribute == null ? 0f : float.Parse(attribute.Value, CultureInfo.InvariantCulture);
        }

        private void AddFallbackLines()
        {
            if (danger)
            {
                lines.Add(new SvgLine { X1 = 5, Y1 = 5, X2 = 19, Y2 = 19 });
                lines.Add(new SvgLine { X1 = 19, Y1 = 5, X2 = 5, Y2 = 19 });
            }
            else
            {
                lines.Add(new SvgLine { X1 = 4, Y1 = 12, X2 = 20, Y2 = 12 });
            }
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hoverTarget = 1f;
            hoverTimer.Start();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTarget = 0f;
            pressed = false;
            hoverTimer.Start();
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                pressed = true;
                Capture = true;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool invoke = pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location);
            pressed = false;
            Capture = false;
            base.OnMouseUp(e);
            Invalidate();
            if (invoke)
            {
                OnClick(EventArgs.Empty);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color surrounding = Parent == null ? UiTheme.Canvas : Parent.BackColor;
            e.Graphics.Clear(surrounding);

            Color hoverColor = danger ? Color.FromArgb(196, 54, 72) : UiTheme.SoftHover;
            Color pressedColor = danger ? Color.FromArgb(153, 38, 53) : UiTheme.SoftPressed;
            Color background = pressed ? pressedColor : UiTheme.Blend(UiTheme.Canvas, hoverColor, hoverAmount);
            using (GraphicsPath backgroundPath = UiGeometry.RoundedRectangle(
                new Rectangle(0, 0, Width - 1, Height - 1), 9))
            using (SolidBrush backgroundBrush = new SolidBrush(background))
            {
                e.Graphics.FillPath(backgroundBrush, backgroundPath);
            }

            Color normalIcon = Color.FromArgb(143, 160, 187);
            Color iconColor = danger
                ? UiTheme.Blend(normalIcon, Color.White, hoverAmount)
                : UiTheme.Blend(normalIcon, UiTheme.Ink, hoverAmount);
            float iconSize = 19f;
            float scale = Math.Min(iconSize / viewWidth, iconSize / viewHeight);
            float offsetX = (Width - viewWidth * scale) / 2f;
            float offsetY = (Height - viewHeight * scale) / 2f;
            if (pressed)
            {
                offsetY += 1f;
            }

            using (Pen pen = new Pen(iconColor, 1.75f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                foreach (SvgLine line in lines)
                {
                    e.Graphics.DrawLine(pen,
                        offsetX + line.X1 * scale, offsetY + line.Y1 * scale,
                        offsetX + line.X2 * scale, offsetY + line.Y2 * scale);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                hoverTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ModeBadge : Control
    {
        private bool relayMode;

        internal ModeBadge()
        {
            Font = UiTheme.LabelFont;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        internal void SetMode(bool relay)
        {
            relayMode = relay;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color background = relayMode ? UiTheme.BlueSoft : UiTheme.GreenSoft;
            Color foreground = relayMode ? UiTheme.Blue : UiTheme.GreenInk;
            Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = UiGeometry.RoundedRectangle(bounds, 17))
            using (SolidBrush backgroundBrush = new SolidBrush(background))
            using (SolidBrush dotBrush = new SolidBrush(relayMode ? UiTheme.Blue : UiTheme.Mint))
            {
                e.Graphics.FillPath(backgroundBrush, path);
                e.Graphics.FillEllipse(dotBrush, 14, 14, 8, 8);
            }
            string text = relayMode ? Lang.T("局域网中转模式") : Lang.T("个人账号模式");
            TextRenderer.DrawText(e.Graphics, text, Font, new Rectangle(28, 0, Width - 36, Height), foreground,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine);
        }
    }

    internal sealed class DarkLogScrollBar : Control
    {
        private int totalLines;
        private int visibleLines;
        private int value;
        private bool hovering;
        private bool dragging;
        private int dragOffset;

        internal event EventHandler ValueChanged;

        internal int Value
        {
            get { return value; }
        }

        internal DarkLogScrollBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            AccessibleRole = AccessibleRole.ScrollBar;
            SetStyle(ControlStyles.Selectable, false);
            totalLines = 1;
            visibleLines = 1;
        }

        internal void SetMetrics(int total, int visible, int firstVisible)
        {
            totalLines = Math.Max(0, total);
            visibleLines = Math.Max(1, visible);
            int maximum = Maximum;
            value = Math.Max(0, Math.Min(maximum, firstVisible));
            Visible = maximum > 0;
            Invalidate();
        }

        private int Maximum
        {
            get { return Math.Max(0, totalLines - visibleLines); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float center = Width / 2f;
            using (Pen track = new Pen(UiTheme.Soft, 2f))
            {
                track.StartCap = LineCap.Round;
                track.EndCap = LineCap.Round;
                e.Graphics.DrawLine(track, center, 4, center, Math.Max(4, Height - 4));
            }

            Rectangle thumb = GetThumbRectangle();
            Color thumbColor = hovering || dragging ? UiTheme.Blue : UiTheme.Faint;
            using (Pen pen = new Pen(thumbColor, 6f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float start = thumb.Top + 3f;
                float end = Math.Max(start, thumb.Bottom - 3f);
                e.Graphics.DrawLine(pen, center, start, center, end);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            Rectangle thumb = GetThumbRectangle();
            if (thumb.Contains(e.Location))
            {
                dragging = true;
                dragOffset = e.Y - thumb.Top;
                Capture = true;
            }
            else
            {
                MoveThumbTo(e.Y - thumb.Height / 2);
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool nextHover = GetThumbRectangle().Contains(e.Location);
            if (dragging)
            {
                MoveThumbTo(e.Y - dragOffset);
                nextHover = true;
            }
            if (hovering != nextHover)
            {
                hovering = nextHover;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragging = false;
            Capture = false;
            hovering = GetThumbRectangle().Contains(e.Location);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!dragging)
            {
                hovering = false;
                Invalidate();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            SetValue(value - Math.Sign(e.Delta) * 3);
        }

        private Rectangle GetThumbRectangle()
        {
            int height = totalLines <= 0
                ? Height
                : Math.Max(24, (int)Math.Round(Height * Math.Min(1.0, visibleLines / (double)totalLines)));
            height = Math.Min(Height, height);
            int travel = Math.Max(0, Height - height);
            int top = Maximum == 0 ? 0 : (int)Math.Round(travel * value / (double)Maximum);
            return new Rectangle(0, top, Width, height);
        }

        private void MoveThumbTo(int thumbTop)
        {
            Rectangle thumb = GetThumbRectangle();
            int travel = Math.Max(0, Height - thumb.Height);
            int nextValue = travel == 0 ? 0 :
                (int)Math.Round(Math.Max(0, Math.Min(travel, thumbTop)) * Maximum / (double)travel);
            SetValue(nextValue);
        }

        private void SetValue(int nextValue)
        {
            nextValue = Math.Max(0, Math.Min(Maximum, nextValue));
            if (value == nextValue)
            {
                return;
            }
            value = nextValue;
            Invalidate();
            EventHandler handler = ValueChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }
    }

    internal static class TextBoxScroll
    {
        private const int EmGetFirstVisibleLine = 0x00CE;
        private const int EmLineScroll = 0x00B6;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr wParam, IntPtr lParam);

        internal static int LineCount(TextBoxBase textBox)
        {
            const int EmGetLineCount = 0x00BA;
            if (!textBox.IsHandleCreated || textBox.TextLength == 0) return 0;
            return SendMessage(textBox.Handle, EmGetLineCount, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        internal static int LineHeight(TextBoxBase textBox)
        {
            // A Windows EDIT with mixed CJK and Latin glyphs often advances one
            // pixel more than Font.Height. Use its actual wrapped row positions.
            int first = GetFirstVisibleLine(textBox);
            int a = textBox.GetFirstCharIndexFromLine(first);
            int b = textBox.GetFirstCharIndexFromLine(first + 1);
            if (a >= 0 && b > a) {
                int dy = textBox.GetPositionFromCharIndex(b).Y - textBox.GetPositionFromCharIndex(a).Y;
                if (dy > 0) return dy;
            }
            return Math.Max(1, textBox.Font.Height);
        }

        internal static int GetFirstVisibleLine(TextBoxBase textBox)
        {
            if (textBox == null || !textBox.IsHandleCreated)
            {
                return 0;
            }
            return SendMessage(textBox.Handle, EmGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero).ToInt32();
        }

        internal static void ScrollLines(TextBoxBase textBox, int lineDelta)
        {
            if (textBox == null || !textBox.IsHandleCreated || lineDelta == 0)
            {
                return;
            }
            SendMessage(textBox.Handle, EmLineScroll, IntPtr.Zero, new IntPtr(lineDelta));
        }
    }

    internal sealed class BusySpinner : Control
    {
        private readonly System.Windows.Forms.Timer timer;
        private int angle;
        private bool active;

        internal bool Active
        {
            get { return active; }
            set
            {
                active = value;
                if (active)
                {
                    timer.Start();
                }
                else
                {
                    timer.Stop();
                    angle = 0;
                }
                Invalidate();
            }
        }

        internal BusySpinner()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            timer = new System.Windows.Forms.Timer();
            timer.Interval = 16;
            timer.Tick += delegate
            {
                angle = (angle + 12) % 360;
                Invalidate();
            };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(2, 2, Math.Max(1, Width - 5), Math.Max(1, Height - 5));
            using (Pen track = new Pen(UiTheme.Border, 2f))
            using (Pen activePen = new Pen(UiTheme.Blue, 2.4f))
            {
                track.StartCap = LineCap.Round;
                track.EndCap = LineCap.Round;
                activePen.StartCap = LineCap.Round;
                activePen.EndCap = LineCap.Round;
                e.Graphics.DrawEllipse(track, bounds);
                if (active)
                {
                    e.Graphics.DrawArc(activePen, bounds, angle, 105);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class AssetLoader
    {
        internal static Image LoadPng(string resourceName)
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        return null;
                    }
                    using (Image image = Image.FromStream(stream))
                    {
                        return new Bitmap(image);
                    }
                }
            }
            catch
            {
                return null;
            }
        }
    }

    internal static class NativeWindowStyle
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        internal static void BeginWindowDrag(IntPtr handle)
        {
            const int NonClientLeftButtonDown = 0x00A1;
            const int Caption = 2;
            ReleaseCapture();
            SendMessage(handle, NonClientLeftButtonDown, new IntPtr(Caption), IntPtr.Zero);
        }

        internal static void TryEnableRoundedCorners(IntPtr handle)
        {
            try
            {
                int preference = 2;
                DwmSetWindowAttribute(handle, 33, ref preference, sizeof(int));
                int darkMode = 1;
                int result = DwmSetWindowAttribute(handle, 20, ref darkMode, sizeof(int));
                if (result != 0)
                {
                    DwmSetWindowAttribute(handle, 19, ref darkMode, sizeof(int));
                }
            }
            catch
            {
                // Rounded corners are an enhancement; older Windows versions can ignore them.
            }
        }
    }

    internal sealed class DiagnosticText : TextBox
    {
        internal readonly DarkLogScrollBar Rail=new DarkLogScrollBar();
        internal DiagnosticText(){
            Rail.TabStop=false;Rail.Visible=false;Rail.BackColor=UiTheme.InputSurface;
            Rail.ValueChanged+=delegate{
                TextBoxScroll.ScrollLines(this,Rail.Value-TextBoxScroll.GetFirstVisibleLine(this));
                SyncRail();
            };
        }
        internal void SyncRail(){
            if(!IsHandleCreated||Rail.IsDisposed||Font.Height==0)return;
            int actual=TextBoxScroll.LineCount(this);
            int first=TextBoxScroll.GetFirstVisibleLine(this);
            int page=Math.Max(1,ClientSize.Height/TextBoxScroll.LineHeight(this));
            Rail.SetMetrics(actual,Math.Min(page,Math.Max(1,actual-first)),first);
        }
        protected override void WndProc(ref Message m){
            const int Wheel=0x20a;
            if(m.Msg==Wheel&&Rail!=null){
                int movement=(short)(m.WParam.ToInt64()>>16);
                TextBoxScroll.ScrollLines(this,-3*Math.Sign(movement));SyncRail();return;
            }
            base.WndProc(ref m);
            if(Rail!=null&&(m.Msg==0x0c||m.Msg==0x100||m.Msg==0x101||m.Msg==0x115||m.Msg==0xb7||m.Msg==0x202||m.Msg==0x5))SyncRail();
        }
    }
internal static class DialogControls
{
    internal static RoundedPanel Card(Control parent,int x,int y,int w,int h,Color color,int radius)
    {
        var panel=new RoundedPanel {BackColor=color,BorderColor=Color.Transparent,Radius=radius};
        panel.SetBounds(x,y,w,h);parent.Controls.Add(panel);return panel;
    }
    internal static void Caption(Control host, Label label, string text, int x,int y,int width,int height,Font font,Color color)
    {
        label.AutoSize=false;label.Text=text;label.Font=font;label.ForeColor=color;
        label.BackColor=Color.Transparent;label.SetBounds(x,y,width,height);
        label.TextAlign=ContentAlignment.MiddleLeft;label.AutoEllipsis=true;
        host.Controls.Add(label);
    }
    internal static void ActionAt(Control host,Button b,string label,int x,int y,int w,int height,int tone)
    {
        var pill=(PillButton)b;
        b.Text=label;b.AccessibleName=label;b.SetBounds(x,y,w,height);b.Font=UiTheme.LabelFont;
        pill.NormalBackColor=tone==2?UiTheme.GreenSoft:tone==1?UiTheme.Blue:UiTheme.Soft;
        pill.HoverBackColor=tone==2?Color.FromArgb(21,76,65):tone==1?Color.FromArgb(74,139,255):UiTheme.SoftHover;
        pill.PressedBackColor=UiTheme.Blend(pill.NormalBackColor,Color.Black,0.12f);
        pill.DisabledBackColor=UiTheme.Disabled;
        pill.BorderColor=tone==2?Color.FromArgb(36,99,80):Color.Transparent;
        pill.ForeColor=tone==2?UiTheme.GreenInk:UiTheme.Ink;
        pill.Radius=10;host.Controls.Add(b);
    }

}

}
