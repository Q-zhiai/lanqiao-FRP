using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>品牌色 & 圆角绘制工具（让原生控件也圆润、抗锯齿）。</summary>
    public static class UiTheme
    {
        public static readonly Color Forest = Color.FromArgb(0x0f, 0x21, 0x1b);
        public static readonly Color Stat = Color.FromArgb(0x2b, 0x4a, 0x3d);
        public static readonly Color Green = Color.FromArgb(0x1f, 0x6f, 0x54);
        public static readonly Color GreenDark = Color.FromArgb(0x17, 0x54, 0x3f);
        public static readonly Color Lime = Color.FromArgb(0xc6, 0xf1, 0x6d);
        public static readonly Color Paper = Color.FromArgb(0xf3, 0xf1, 0xea);
        public static readonly Color Card = Color.FromArgb(0xfb, 0xfa, 0xf6);
        public static readonly Color Ink = Color.FromArgb(0x14, 0x23, 0x1d);
        public static readonly Color Muted = Color.FromArgb(0x65, 0x73, 0x6b);
        public static readonly Color Faint = Color.FromArgb(0x89, 0x93, 0x8c);
        public static readonly Color Line = Color.FromArgb(0xdc, 0xd8, 0xcb);
        public static readonly Color LineSoft = Color.FromArgb(0xe5, 0xe1, 0xd6);
        public static readonly Color Danger = Color.FromArgb(0xc0, 0x39, 0x2b);
        public static readonly Color SoftGreen = Color.FromArgb(0xe8, 0xf0, 0xea);
        public static readonly Color PillOff = Color.FromArgb(0xb7, 0xc0, 0xb9);
        public static readonly Color OnlineDot = Color.FromArgb(0x2e, 0x9e, 0x6e);

        public static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0) { path.AddRectangle(r); return path; }
            int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>圆角卡片/面板：先铺周围底色，再画抗锯齿圆角填充与 1px 描边。</summary>
    public class RoundPanel : Panel
    {
        public Color Fill = UiTheme.Card;
        public Color Border = UiTheme.Line;
        public Color Outer = UiTheme.Paper;
        public int Radius = 14;

        public RoundPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Outer);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiTheme.RoundRect(r, Radius))
            using (var b = new SolidBrush(Fill))
                g.FillPath(b, path);
            if (!Border.IsEmpty)
            {
                using (var path2 = UiTheme.RoundRect(r, Radius))
                using (var pen = new Pen(Border))
                    g.DrawPath(pen, path2);
            }
        }
    }

    /// <summary>圆角按钮：自绘抗锯齿圆角、悬停/按下状态。</summary>
    public class RoundButton : Button
    {
        public int Radius = 9;
        public Color Fill = UiTheme.Green;
        public Color HoverFill = UiTheme.GreenDark;
        public Color PressFill = UiTheme.GreenDark;
        public Color Outline = Color.Empty;
        public Color TextColor = Color.White;
        private bool hover, press;

        public RoundButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Font = new Font("Microsoft YaHei UI", 9.5F);
            Cursor = Cursors.Hand;
            BackColor = UiTheme.Paper;
            ForeColor = Color.White;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; press = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { press = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { press = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var col = !Enabled ? Color.FromArgb(0xb9, 0xc6, 0xbf) : (press ? PressFill : (hover ? HoverFill : Fill));
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiTheme.RoundRect(r, Radius))
            using (var b = new SolidBrush(col))
                g.FillPath(b, path);
            if (Outline != Color.Empty)
            {
                using (var p2 = UiTheme.RoundRect(r, Radius))
                using (var pen = new Pen(Outline))
                    g.DrawPath(pen, p2);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle,
                Enabled ? TextColor : Color.FromArgb(0x9a, 0xa8, 0xa1),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>圆角输入框：自绘圆角白底+描边（聚焦时绿色），内嵌一个无边框原生 TextBox（支持中文输入/密码/剪切）。</summary>
    public class RoundInput : Panel
    {
        public readonly TextBox Box = new TextBox();
        public int Radius = 9;
        private bool focused;

        public RoundInput()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Color.White;
            Box.ForeColor = UiTheme.Ink;
            Box.Font = new Font("Microsoft YaHei UI", 10.5F);
            Controls.Add(Box);
            Box.Enter += (s, e) => { focused = true; Invalidate(); };
            Box.Leave += (s, e) => { focused = false; Invalidate(); };
            Cursor = Cursors.IBeam;
            Click += (s, e) => { Box.Focus(); };
            FontChanged += (s, e) => LayoutBox();
            Resize += (s, e) => LayoutBox();
        }

        public override string Text
        {
            get { return Box.Text; }
            set { Box.Text = value ?? ""; }
        }

        public bool Password
        {
            get { return Box.UseSystemPasswordChar; }
            set { Box.UseSystemPasswordChar = value; }
        }

        public void RefreshLayout()
        {
            LayoutBox();
        }

        private void LayoutBox()
        {
            int padX = 12;
            int h = Box.PreferredHeight;
            Box.SetBounds(padX, Math.Max(0, (Height - h) / 2), Math.Max(10, Width - padX * 2), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = UiTheme.RoundRect(r, Radius))
            using (var b = new SolidBrush(Color.White))
                g.FillPath(b, path);
            using (var p2 = UiTheme.RoundRect(r, Radius))
            using (var pen = new Pen(focused ? UiTheme.Green : UiTheme.LineSoft, focused ? 1.5f : 1f))
                g.DrawPath(pen, p2);
        }
    }

    /// <summary>小圆点（在线状态等）。</summary>
    public class Dot : Control
    {
        public Color DotColor = UiTheme.PillOff;
        public Dot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(10, 10); BackColor = Color.Transparent;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(DotColor)) g.FillEllipse(b, 1, 1, Width - 3, Height - 3);
        }
    }
}
