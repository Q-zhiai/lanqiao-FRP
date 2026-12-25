using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>手账贴纸风自绘弹窗：用于所有原生表单（登录注册、找回密码、编辑资料、新建隧道、添加映射、房间、好友、搜索、服务器地址等）。</summary>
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
        void UpdateRegion()
        {
            try { using (var gp = Hb.Round(new RectangleF(0, 0, Width, Height), 26)) { var old = Region; Region = new System.Drawing.Region(gp); if (old != null) old.Dispose(); } } catch { }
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
            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(255, 253, 248), Color.FromArgb(255, 248, 236), 90f)) g.FillRectangle(bg, ClientRectangle);
            using (var gp = Hb.Round(R(1, 1, Width - 2, Height - 2), 26)) using (var pen = new Pen(Color.FromArgb(255, 182, 209), 1.8f)) g.DrawPath(pen, gp);
            // 顶部和纸胶带
            var st = g.Save(); g.TranslateTransform(W / 2f, 8); g.RotateTransform(-3);
            Hb.FillRound(g, Color.FromArgb(255, 227, 239), R(-52, -11, 104, 22), 3);
            using (var bb = new SolidBrush(Color.FromArgb(255, 172, 204))) for (int k = -2; k <= 2; k++) g.FillRectangle(bb, k * 19 - 3, -11, 6, 22);
            g.Restore(st);
            // Logo + 标题 + 小星星
            Hb.DrawLogo(g, R(26, 26, 44, 44));
            var titleFont = Hb.Title(24f);
            Hb.Text(g, title, titleFont, Hb.TextC, R(80, 24, 380, 34), StringAlignment.Near, StringAlignment.Center);
            using (var b = new SolidBrush(Color.FromArgb(190, 255, 158, 196))) { g.FillEllipse(b, 86 + 2, 62, 6, 6); g.FillEllipse(b, 70, 70, 4, 4); }
            Hb.Text(g, "岚桥 LANQIAO · 填好点确定就行～", Hb.Body(11.5f), Color.FromArgb(184, 169, 178), R(98, 54, 340, 20), StringAlignment.Near, StringAlignment.Center);
            // 关闭键
            bool ch = hover == 100;
            Hb.FillStrokeRound(g, ch ? Hb.Pink : Color.White, ch ? Hb.Pink : Color.FromArgb(255, 182, 209), CloseRect, 11, 1.5f);
            using (var pen = new Pen(ch ? Color.White : Hb.TextC, 1.9f)) { g.DrawLine(pen, CloseRect.X + 11, CloseRect.Y + 11, CloseRect.Right - 11, CloseRect.Bottom - 11); g.DrawLine(pen, CloseRect.Right - 11, CloseRect.Y + 11, CloseRect.X + 11, CloseRect.Bottom - 11); }
            // 字段
            for (int i = 0; i < labels.Length; i++)
            {
                float y = ys[i];
                Hb.Text(g, labels[i], Hb.Body(13.5f, FontStyle.Bold), Hb.Muted, R(34, y, W - 68, 20));
                var box = R(30, y + 24, W - 60, 48);
                using (var sb = new SolidBrush(Color.FromArgb(22, 247, 150, 180))) g.FillPath(sb, Hb.Round(R(box.X, box.Y + 3, box.Width, box.Height), 16));
                Hb.FillStrokeRound(g, Color.White, focus == i ? Hb.Mint : Color.FromArgb(255, 190, 212), box, 16, focus == i ? 2.2f : 1.5f);
                if (focus == i) { using (var pen = new Pen(Color.FromArgb(120, 47, 211, 154), 1.2f)) using (var gp = Hb.Round(R(box.X + 3, box.Y + 3, box.Width - 6, box.Height - 6), 13)) g.DrawPath(pen, gp); }
            }
            // 主按钮（粉渐变胶囊）
            bool oh = hover == 0 || hover == 101;
            if (hover == 101) { var gr = OkRect; Hb.FillRound(g, Color.FromArgb(32, 255, 255, 255), R(gr.X, gr.Y, gr.Width, gr.Height), 19); }
            {
                var ob = OkRect;
                Hb.FillRound(g, Color.FromArgb(oh ? 95 : 55, 247, 96, 154), R(ob.X, ob.Y + 4, ob.Width, ob.Height), 19);
                using (var br = new LinearGradientBrush(ob, oh ? Color.FromArgb(255, 160, 197) : Color.FromArgb(255, 145, 188), oh ? Color.FromArgb(247, 88, 148) : Color.FromArgb(250, 104, 160), 0f))
                using (var gp = Hb.Round(ob, 19)) g.FillPath(br, gp);
                Hb.Text(g, "确  定", Hb.Body(17f, FontStyle.Bold), Color.White, ob, StringAlignment.Center, StringAlignment.Center);
            }
            if (extraAction != null)
            {
                var eb = ExtraRect; bool eh = hover == 1;
                Hb.FillRound(g, eh ? Color.FromArgb(255, 211, 227) : Color.FromArgb(255, 227, 239), eb, 17);
                using (var pen = new Pen(Color.FromArgb(120, 255, 158, 196), 1.4f)) using (var gp = Hb.Round(eb, 17)) g.DrawPath(pen, gp);
                Hb.Text(g, sending ? "发送中…" : (extraText ?? "发送验证码"), Hb.Body(15.5f, FontStyle.Bold), Hb.MintDeep, eb, StringAlignment.Center, StringAlignment.Center);
            }
            {
                var cb = CancelRect; bool hh = hover == 2;
                Hb.FillStrokeRound(g, hh ? Color.FromArgb(255, 246, 250) : Color.White, hh ? Hb.Pink : Color.FromArgb(255, 190, 212), cb, 17, 1.6f);
                Hb.Text(g, "取消", Hb.Body(15.5f, FontStyle.Bold), hh ? Hb.PinkDeep : Hb.TextC, cb, StringAlignment.Center, StringAlignment.Center);
            }
            // 提示条
            {
                float ty = CancelRect.Bottom + 14;
                var tr = R(30, ty, W - 60, 32);
                string msg = sending ? "正在发送，请稍等…" : (tip != null ? tip : hint);
                bool ok = tipOk;
                if (msg.Length > 36) msg = msg.Substring(0, 36) + "…";
                Hb.FillRound(g, ok ? Color.FromArgb(96, 47, 211, 154) : (tip != null && !tipOk && !sending ? Color.FromArgb(90, 255, 170, 170) : Color.FromArgb(72, 243, 207, 133)), tr, 16);
                Hb.Text(g, msg, Hb.Body(12f, FontStyle.Bold), ok ? Hb.MintDeep : Hb.TextC, tr, StringAlignment.Center, StringAlignment.Center);
            }
            // 左下/右下小贴纸点缀
            using (var b = new SolidBrush(Color.FromArgb(70, 255, 143, 184))) { g.FillEllipse(b, W - 54, Height - 62, 10, 10); g.FillEllipse(b, W - 40, Height - 46, 6, 6); }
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
