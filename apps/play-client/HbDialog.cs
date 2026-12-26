using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>星云手账风自绘弹窗（粉蓝渐变描边 + 糖纸白卡）：用于所有原生表单（登录注册、找回密码、编辑资料、新建隧道、添加映射、房间、好友、搜索、服务器地址等）。</summary>
    public class HbInputDialog : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int wp, int lp);

        readonly string title; readonly string[] labels; readonly bool[] pw; readonly string extraText; readonly Func<string[], Task<string>> extraAction;
        readonly TextBox[] boxes; readonly float[] ys;
        string tip; bool tipOk; readonly string hint; int focus = -1; int hover = -1; bool sending;
        public string[] Values { get; private set; }
        const int W = 560;

        static RectangleF R(float x, float y, float w, float h) { return new RectangleF(x, y, w, h); }

        public HbInputDialog(string title, string[] labels, string[] values = null, bool[] password = null, string extraText = null, Func<string[], Task<string>> extraAction = null)
        {
            this.title = title ?? "岚桥"; this.labels = labels ?? new string[0]; this.pw = password; this.extraText = extraText; this.extraAction = extraAction;
            int n = this.labels.Length;
            float by = 96 + n * 82 + 4;
            int H = (int)(by + 50 + 56);
            FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            BackColor = Hb.Paper; DoubleBuffered = true; KeyPreview = true; ClientSize = new Size(W, H); Font = Hb.Body(13.5f);
            boxes = new TextBox[n]; ys = new float[n];
            for (int i = 0; i < n; i++)
            {
                ys[i] = 96 + i * 82;
                var tb = new TextBox { Location = new Point(46, (int)ys[i] + 36), Width = W - 92, BorderStyle = BorderStyle.None, BackColor = Color.White, ForeColor = Hb.TextC, Font = Hb.Body(15.5f), Text = values != null && i < values.Length ? (values[i] ?? "") : "" };
                if (password != null && i < password.Length && password[i]) tb.UseSystemPasswordChar = true;
                int idx = i;
                tb.Enter += (s, e) => { focus = idx; Invalidate(); };
                tb.Leave += (s, e) => { if (focus == idx) { focus = -1; Invalidate(); } };
                tb.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; _ = AcceptAsync(); } };
                boxes[i] = tb; Controls.Add(tb);
            }
            hint = extraAction != null ? "填好后点「确定」，验证码会发到你的邮箱哦～" : "填好后点「确定」就好啦～";
            UpdateRegion();
        }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        bool dwmTried, dwmRound;
        void ApplyDwm()
        {
            if (dwmTried) return; dwmTried = true;
            try
            {
                if (Environment.OSVersion.Version.Build >= 22000)
                {
                    int pref = 2; // DWMWCP_ROUND
                    if (DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0) { dwmRound = true; try { int border = 0x00E6CCEE; DwmSetWindowAttribute(Handle, 34, ref border, 4); } catch { } }
                }
            }
            catch { }
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ApplyDwm(); UpdateRegion(); }
        protected override CreateParams CreateParams { get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } }
        void UpdateRegion()
        {
            try
            {
                if (!dwmTried) ApplyDwm();
                if (dwmRound) { if (Region != null) { try { Region.Dispose(); } catch { } Region = null; } return; } // Win11 DWM 抗锯齿圆角
                using (var gp = Hb.Round(new RectangleF(0, 0, Width, Height), 26)) { var old = Region; Region = new System.Drawing.Region(gp); if (old != null) old.Dispose(); }
            }
            catch { }
        }
        RectangleF CloseRect { get { return R(W - 52, 14, 32, 32); } }
        RectangleF OkRect { get { float by = 96 + labels.Length * 82 + 4; return extraAction != null ? R(58, by, 146, 50) : R(30, by, W - 60 - 132, 50); } }
        RectangleF ExtraRect { get { float by = 96 + labels.Length * 82 + 4; return R(214, by, 156, 50); } }
        RectangleF CancelRect { get { float by = 96 + labels.Length * 82 + 4; return extraAction != null ? R(380, by, 122, 50) : R(W - 152, by, 122, 50); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Hb.Paper);
            var full = new RectangleF(0, 0, Width, Height);
            // 星云手账弹窗底：奶粉 → 纸白 → 淡天蓝 的斜向柔光渐变
            using (var bg = new LinearGradientBrush(full, Color.FromArgb(255, 255, 236, 246), Color.FromArgb(255, 231, 244, 255), 35f))
            {
                bg.InterpolationColors = new ColorBlend { Colors = new[] { Color.FromArgb(255, 255, 235, 246), Color.FromArgb(255, 255, 247, 252), Color.FromArgb(255, 233, 245, 255) }, Positions = new[] { 0f, 0.46f, 1f } };
                g.FillRectangle(bg, ClientRectangle);
            }
            // 柔光团 + 淡点阵（粉 / 蓝交替）
            Hb.RadialGlow(g, new RectangleF(-80, -96, 330, 236), Color.FromArgb(96, 255, 190, 216), Color.FromArgb(0, 255, 190, 216));
            Hb.RadialGlow(g, new RectangleF(W - 270, Height - 220, 320, 250), Color.FromArgb(98, 160, 212, 250), Color.FromArgb(0, 160, 212, 250));
            using (var pinkDot = new SolidBrush(Color.FromArgb(50, 244, 143, 172)))
            using (var blueDot = new SolidBrush(Color.FromArgb(46, 127, 184, 229)))
            {
                int ix = 0;
                for (int x = 14; x < W - 8; x += 24, ix++)
                {
                    int iy = 0;
                    for (int y = 14; y < Height - 8; y += 24, iy++)
                    {
                        if (((ix + iy) & 1) == 0) g.FillEllipse(pinkDot, x, y, 1.8f, 1.8f);
                        else if (ix % 3 == 0) g.FillEllipse(blueDot, x + 1, y + 1, 1.5f, 1.5f);
                    }
                }
            }
            // 顶部樱粉和纸胶带
            var st = g.Save(); g.TranslateTransform(W / 2f, 8); g.RotateTransform(-3);
            Hb.FillRound(g, Color.FromArgb(252, 255, 222, 235), R(-52, -11, 104, 22), 4);
            using (var bb = new SolidBrush(Color.FromArgb(232, 244, 143, 172))) for (int k = -2; k <= 2; k++) g.FillRectangle(bb, k * 19 - 3, -11, 6, 22);
            g.Restore(st);
            // 兔耳云朵 Logo + 标题 + 手账星球副标
            Hb.DrawLogo(g, R(24, 24, 46, 46));
            var titleFont = Hb.Title(24f);
            Hb.Text(g, title, titleFont, Hb.TextC, R(80, 22, 376, 34), StringAlignment.Near, StringAlignment.Center);
            using (var b = new SolidBrush(Color.FromArgb(215, 244, 143, 172))) g.FillEllipse(b, 99, 61, 5.2f, 5.2f);
            using (var b = new SolidBrush(Color.FromArgb(200, 127, 184, 229))) g.FillEllipse(b, 88, 65, 3.6f, 3.6f);
            Hb.Text(g, "手账星球 · LANQIAO HOME", Hb.Body(11.5f, FontStyle.Bold), Hb.SkyInk, R(98, 53, 360, 20), StringAlignment.Near, StringAlignment.Center);
            // 关闭键（全胶囊小圆钮）
            bool ch = hover == 100;
            Hb.FillRound(g, Color.FromArgb(ch ? 48 : 26, 244, 143, 172), new RectangleF(CloseRect.X, CloseRect.Y + 2.2f, CloseRect.Width, CloseRect.Height), CloseRect.Height / 2f);
            Hb.FillStrokeRound(g, ch ? Hb.PinkDeep : Color.White, ch ? Color.White : Hb.LineSky, CloseRect, CloseRect.Height / 2f, ch ? 1.8f : 1.5f);
            using (var pen = new Pen(ch ? Color.White : Hb.TextC, 1.9f)) { g.DrawLine(pen, CloseRect.X + 11, CloseRect.Y + 11, CloseRect.Right - 11, CloseRect.Bottom - 11); g.DrawLine(pen, CloseRect.Right - 11, CloseRect.Y + 11, CloseRect.X + 11, CloseRect.Bottom - 11); }
            // 字段：白底圆角输入框 + 樱粉聚焦光环 + 天蓝静息描边
            for (int i = 0; i < labels.Length; i++)
            {
                float y = ys[i];
                Hb.Text(g, labels[i], Hb.Body(13.5f, FontStyle.Bold), focus == i ? Hb.PinkInk : Hb.Muted, R(34, y, W - 68, 20));
                var box = R(30, y + 24, W - 60, 48);
                using (var sb = new SolidBrush(Color.FromArgb(26, 244, 143, 172))) g.FillPath(sb, Hb.Round(R(box.X, box.Y + 3, box.Width, box.Height), 16));
                if (focus == i) Hb.StrokeRound(g, Color.FromArgb(92, 244, 143, 172), R(box.X - 3, box.Y - 3, box.Width + 6, box.Height + 6), 19, 1.4f);
                Hb.FillStrokeRound(g, Color.White, focus == i ? Hb.PinkDeep : Hb.LineSky, box, 16, focus == i ? 2.2f : 1.5f);
            }
            // 主按钮：樱粉 → 天蓝渐变胶囊 + 白描边 + 糖果硬投影（深字保证对比度）
            bool oh = hover == 0 || hover == 101;
            var ob = OkRect;
            if (oh) ob = new RectangleF(ob.X, ob.Y - 1f, ob.Width, ob.Height);
            if (hover == 101) { Hb.FillRound(g, Color.FromArgb(30, 244, 143, 172), R(ob.X - 2, ob.Y - 2, ob.Width + 4, ob.Height + 4), ob.Height / 2f + 2); }
            Hb.GradientPill(g, ob, ob.Height / 2f, oh, true, oh ? 5f : 4f);
            if (ob.Width > 240)
            {
                Hb.DrawStar4Straight(g, ob.X + 36, ob.Y + ob.Height / 2f, 5.8f, Color.FromArgb(210, 255, 255, 255));
                Hb.DrawStar4Straight(g, ob.X + 52, ob.Y + ob.Height / 2f + 11, 2.6f, Color.FromArgb(165, 255, 255, 255));
                Hb.DrawStar4Straight(g, ob.Right - 38, ob.Y + ob.Height / 2f, 4.6f, Color.FromArgb(190, 255, 255, 255));
            }
            Hb.PillText(g, "确  定", Hb.Body(17f, FontStyle.Bold), ob);
            if (extraAction != null)
            {
                var eb = ExtraRect; bool eh = hover == 1;
                Hb.SoftPill(g, eb, eh ? Color.FromArgb(255, 222, 240, 254) : Color.FromArgb(255, 238, 248, 255), eh ? Hb.Sky : Color.FromArgb(200, 127, 184, 229), 1.8f, true);
                Hb.Text(g, sending ? "发送中…" : (extraText ?? "发送验证码"), Hb.Body(15.5f, FontStyle.Bold), Hb.SkyInk, eb, StringAlignment.Center, StringAlignment.Center);
            }
            {
                var cb = CancelRect; bool hh = hover == 2;
                Hb.SoftPill(g, cb, hh ? Color.FromArgb(255, 255, 244, 250) : Color.White, hh ? Hb.Pink : Hb.LineSky, hh ? 1.9f : 1.6f, true);
                Hb.Text(g, "取消", Hb.Body(15.5f, FontStyle.Bold), hh ? Hb.PinkInk : Hb.TextC, cb, StringAlignment.Center, StringAlignment.Center);
            }
            // 提示条：中性薰衣草 / 成功柔和绿 / 失败柔粉红
            {
                float ty = CancelRect.Bottom + 14;
                var tr = R(30, ty, W - 60, 32);
                string msg = sending ? "正在发送，请稍等…" : (tip != null ? tip : hint);
                bool ok = tipOk;
                bool err = tip != null && !tipOk && !sending;
                if (msg.Length > 36) msg = msg.Substring(0, 36) + "…";
                Color trFill = err ? Hb.SoftDanger : (ok ? Hb.SoftMint : Hb.SoftLavender);
                Color trInk = err ? Hb.Danger : (ok ? Hb.MintDeep : Color.FromArgb(255, 92, 76, 138));
                Hb.FillStrokeRound(g, trFill, Color.White, tr, 16, 1.8f);
                Hb.Text(g, msg, Hb.Body(12f, FontStyle.Bold), trInk, tr, StringAlignment.Center, StringAlignment.Center);
            }
            // 小星点点缀（右上角标题旁）
            Hb.DrawStar4Straight(g, W - 68, 38, 5.2f, Color.FromArgb(225, 247, 201, 122));
            using (var b = new SolidBrush(Color.FromArgb(210, 244, 143, 172))) g.FillEllipse(b, W - 88, 42, 4.4f, 4.4f);
            // 粉 → 蓝 渐变圆角描边
            using (var bp = Hb.Round(R(1.1f, 1.1f, Width - 2.2f, Height - 2.2f), 26))
            using (var br = Hb.PinkSkyBrush(full, 25f))
            using (var pen = new Pen(br, 2.2f)) g.DrawPath(pen, bp);
        }

        async Task AcceptAsync()
        {
            if (sending) return;
            var vals = new string[boxes.Length]; for (int i = 0; i < boxes.Length; i++) vals[i] = boxes[i].Text.Trim();
            Values = vals; AcceptedFlag = true;
            DialogResult = DialogResult.OK; Close();
            await Task.CompletedTask;
        }
        bool AcceptedFlag = false;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = new PointF(e.X, e.Y); int h = -1;
            if (CloseRect.Contains(p)) h = 100;
            else if (OkRect.Contains(p)) h = 0;
            else if (extraAction != null && ExtraRect.Contains(p)) h = 1;
            else if (CancelRect.Contains(p)) h = 2;
            else for (int i = 0; i < labels.Length; i++) if (R(30, ys[i] + 24, W - 60, 48).Contains(p)) h = i;
            if (h != hover) { hover = h; Cursor = (h == 100 || h == 0 || h == 1 || h == 2) ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); } }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var p = new PointF(e.X, e.Y);
            if (CloseRect.Contains(p)) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (OkRect.Contains(p)) { _ = AcceptAsync(); return; }
            if (extraAction != null && ExtraRect.Contains(p)) { _ = RunExtraAsync(); return; }
            if (CancelRect.Contains(p)) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (e.Y < 72) { try { ReleaseCapture(); SendMessage(Handle, 0xA1, 0x2, 0); } catch { } return; }
            for (int i = 0; i < boxes.Length; i++) if (R(30, ys[i] + 24, W - 60, 48).Contains(p)) { boxes[i].Focus(); return; }
        }
        async Task RunExtraAsync()
        {
            if (sending) return; sending = true; tip = null; Invalidate();
            try
            {
                var vals = new string[boxes.Length]; for (int i = 0; i < boxes.Length; i++) vals[i] = boxes[i].Text.Trim();
                var msg = await extraAction(vals);
                tip = msg ?? "已发送"; tipOk = tip.IndexOf("失败") < 0 && tip.IndexOf("先填写") < 0 && tip.IndexOf("请先") < 0;
            }
            catch (Exception ex) { tip = "发送失败：" + ex.Message; tipOk = false; }
            sending = false; Invalidate();
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); if (boxes.Length > 0) { boxes[0].Focus(); boxes[0].SelectionStart = boxes[0].TextLength; } }
    }
}
