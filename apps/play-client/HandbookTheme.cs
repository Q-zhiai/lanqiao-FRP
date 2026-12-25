using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>手账贴纸风（A8 定稿）绘制工具：调色板、圆角、文字、过桥小云 Logo、幽幽 ONPU。</summary>
    public static class Hb
    {
        public static Color C(string hex) { return ColorTranslator.FromHtml(hex); }
        public static readonly Color Paper = C("#FFFDF7");
        public static readonly Color White = Color.White;
        public static readonly Color TextC = C("#4A3F45");
        public static readonly Color InkDeep = C("#173D32");
        public static readonly Color Muted = C("#8C766A");
        public static readonly Color Pink = C("#FF8FB8");
        public static readonly Color PinkDeep = C("#FF76A8");
        public static readonly Color SoftPink = C("#FFE3EF");
        public static readonly Color Mint = C("#2FD39A");
        public static readonly Color MintDeep = C("#0B7A56");
        public static readonly Color LinePink = C("#F5C9DC");
        public static readonly Color Yellow = C("#F3CF85");
        public static readonly Color Card = Color.White;
        public static readonly Color Blush = C("#FF8FB8");

        private static string titleFamily = "Microsoft YaHei UI";
        private static PrivateFontCollection pfcKeep;
        private static bool fontsReady;

        public static void InitFonts()
        {
            if (fontsReady) return;
            fontsReady = true;
            try
            {
                var p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "ZCOOLKuaiLe-Regular.ttf");
                string fp = File.Exists(p) ? p : null;
                if (fp == null)
                {
                    var asm = typeof(Hb).Assembly;
                    foreach (var rn in asm.GetManifestResourceNames())
                        if (rn.EndsWith("ZCOOLKuaiLe-Regular.ttf", StringComparison.OrdinalIgnoreCase))
                        {
                            var tmp = Path.Combine(Path.GetTempPath(), "lq_zcool_kuaile.ttf");
                            using (var st = asm.GetManifestResourceStream(rn)) using (var fs = File.Create(tmp)) st.CopyTo(fs);
                            fp = tmp; break;
                        }
                }
                if (fp != null)
                {
                    var pfc = new PrivateFontCollection();
                    pfc.AddFontFile(fp);
                    pfcKeep = pfc;
                    if (pfc.Families.Length > 0) titleFamily = pfc.Families[0].Name;
                }
            }
            catch { }
        }

        public static Font Title(float px, FontStyle style = FontStyle.Regular)
        {
            InitFonts();
            try { return new Font(titleFamily, px, style, GraphicsUnit.Pixel); }
            catch { return new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel); }
        }

        public static Font Body(float px, FontStyle style = FontStyle.Regular)
        {
            return new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel);
        }

        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var gp = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { gp.AddRectangle(r); return gp; }
            gp.AddArc(r.X, r.Y, d, d, 180, 90);
            gp.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            gp.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            gp.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            gp.CloseFigure();
            return gp;
        }

        public static void FillRound(Graphics g, Color c, RectangleF r, float rad)
        {
            using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, Color c, RectangleF r, float rad, float width = 2f)
        {
            using (var p = Round(r, rad)) using (var pen = new Pen(c, width)) { pen.Alignment = PenAlignment.Center; g.DrawPath(pen, p); }
        }

        public static void FillStrokeRound(Graphics g, Color fill, Color stroke, RectangleF r, float rad, float width = 2f)
        {
            FillRound(g, fill, r, rad);
            StrokeRound(g, stroke, r, rad, width);
        }

        public static void Text(Graphics g, string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Near, bool wrap = false)
        {
            using (var fmt = new StringFormat { Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = wrap ? 0 : StringFormatFlags.NoWrap })
            using (var b = new SolidBrush(c))
            {
                g.DrawString(s ?? "", f, b, r, fmt);
            }
        }

        public static void Shadow(Graphics g, RectangleF r, float rad, Color c, float dx = 4f, float dy = 4f)
        {
            FillRound(g, c, new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height), rad);
        }

        // ---------------- 过桥小云 Logo（按 A8 的 64×64 视口等比缩放） ----------------
        public static void DrawLogo(Graphics g, RectangleF r)
        {
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sx = r.Width / 64f, sy = r.Height / 64f;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(sx, sy);

            // 桥身（拱形带）
            using (var bridge = new GraphicsPath())
            {
                bridge.AddBezier(5, 47, 23, 25, 41, 25, 59, 47);
                bridge.AddLine(59, 52.5f, 59, 52.5f);
                bridge.AddBezier(59, 52.5f, 41, 32.2f, 23, 32.2f, 5, 52.5f);
                bridge.CloseFigure();
                using (var b = new SolidBrush(Mint)) g.FillPath(b, bridge);
                using (var pen = new Pen(MintDeep, 2.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, bridge);
            }
            // 云朵
            using (var b = new SolidBrush(Paper)) using (var pen = new Pen(LinePink, 2f))
            {
                g.FillEllipse(b, 15.6f, 27.2f, 14.8f, 13.6f); g.DrawEllipse(pen, 15.6f, 27.2f, 14.8f, 13.6f);
                g.FillEllipse(b, 22.5f, 19.9f, 18f, 17.2f); g.DrawEllipse(pen, 22.5f, 19.9f, 18f, 17.2f);
                g.FillEllipse(b, 32.6f, 27.2f, 14.8f, 13.6f); g.DrawEllipse(pen, 32.6f, 27.2f, 14.8f, 13.6f);
                g.FillRectangle(b, 19f, 34f, 28f, 7.4f);
                using (var pen2 = new Pen(LinePink, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(pen2, 33f, 20.5f, 33.6f, 16f, 36f, 13.9f, 39.2f, 13.9f);
            }
            // 小眼睛 + 腮红
            using (var b = new SolidBrush(C("#4A3F45"))) { g.FillEllipse(b, 24.5f, 32.1f, 3f, 3f); g.FillEllipse(b, 35.5f, 32.1f, 3f, 3f); }
            using (var b = new SolidBrush(Color.FromArgb(204, 255, 143, 184))) { g.FillEllipse(b, 19.8f, 35.8f, 3.4f, 3.4f); g.FillEllipse(b, 39.8f, 35.8f, 3.4f, 3.4f); }
            // 四角粉星
            DrawStar4(g, 51.5f, 17.2f, 7.2f, C("#FF76A8"));
            g.Restore(old);
        }

        public static void DrawStar4(Graphics g, float cx, float cy, float rad, Color c)
        {
            float k = rad * 0.26f;
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[]
                {
                    new PointF(cx, cy - rad), new PointF(cx + k, cy - k), new PointF(cx + rad, cy), new PointF(cx + k, cy + k),
                    new PointF(cx, cy + rad), new PointF(cx - k, cy + k), new PointF(cx - rad, cy), new PointF(cx - k, cy - k)
                });
                var m = new Matrix(); m.RotateAt(12, new PointF(cx, cy)); p.Transform(m);
                using (var b = new SolidBrush(c)) g.FillPath(b, p);
            }
        }

        // ---------------- 幽幽 ONPU（耳机音符小幽灵），r 为 60×72 的设计视口 ----------------
        public static void DrawOnpu(Graphics g, RectangleF r, bool playing)
        {
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sx = r.Width / 60f, sy = r.Height / 72f;
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(sx, sy);

            // 符杆 + 符尾
            using (var b = new SolidBrush(Paper)) using (var pen = new Pen(LinePink, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.FillRectangle(b, 25f, 36f, 5f, 30f); g.FillRectangle(b, 30f, 36f, 5f, 30f);
                g.DrawLine(pen, 27.5f, 36f, 27.5f, 66f); g.DrawLine(pen, 32.5f, 36f, 32.5f, 66f);
            }
            using (var pen = new Pen(LinePink, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(pen, 32.5f, 48f, 44f, 51f, 52f, 58f, 46f, 67f);
            DrawStar4(g, 46f, 61f, 3.6f, PinkDeep);

            // 头（米白 + 粉描边）
            using (var b = new SolidBrush(Paper)) using (var pen = new Pen(LinePink, 2.5f))
            {
                g.FillEllipse(b, 8f, 4f, 46f, 44f); g.DrawEllipse(pen, 8f, 4f, 46f, 44f);
            }
            // 薄荷耳机：头梁 + 两个耳罩
            using (var pen = new Pen(Mint, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, 6f, 3f, 50f, 30f, 188, 164);
            using (var b = new SolidBrush(Mint)) using (var pen = new Pen(MintDeep, 2f))
            {
                g.FillEllipse(b, 1f, 18f, 12f, 21f); g.DrawEllipse(pen, 1f, 18f, 12f, 21f);
                g.FillEllipse(b, 47f, 18f, 12f, 21f); g.DrawEllipse(pen, 47f, 18f, 12f, 21f);
            }
            // 眼睛 ⌒⌒ / 腮红 / 嘴
            using (var pen = new Pen(C("#4A3F45"), 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawArc(pen, 17f, 24f, 11f, 8f, 200, 140);
                g.DrawArc(pen, 32f, 24f, 11f, 8f, 200, 140);
            }
            using (var b = new SolidBrush(Color.FromArgb(191, 255, 143, 184)))
            {
                g.FillEllipse(b, 12f, 32f, 9f, 5f); g.FillEllipse(b, 39f, 32f, 9f, 5f);
            }
            using (var pen = new Pen(C("#4A3F45"), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(pen, 26.5f, 28f, 7f, 7f, 20, 140);
            // 音符
            if (playing)
            {
                using (var f = Title(15f)) using (var b = new SolidBrush(PinkDeep))
                {
                    g.DrawString("♪", f, b, 50f, -12f);
                    using (var b2 = new SolidBrush(Mint)) g.DrawString("♪", Title(11f), b2, 38f, -24f);
                }
            }
            g.Restore(old);
        }
    }
}
