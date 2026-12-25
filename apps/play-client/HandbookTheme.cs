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
        private static FontFamily titleFF;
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
                    if (pfc.Families.Length > 0) { titleFF = pfc.Families[0]; titleFamily = titleFF.Name; }
                }
            }
            catch { }
        }

        public static Font Title(float px, FontStyle style = FontStyle.Regular)
        {
            InitFonts();
            if (titleFF != null)
            {
                try { return new Font(titleFF, px, style, GraphicsUnit.Pixel); } catch { }
                try { return new Font(titleFF, px, FontStyle.Regular, GraphicsUnit.Pixel); } catch { }
            }
            return new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel);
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


        /// <summary>把图片按「居中裁切填充」画进目标矩形（可按 focus 偏移 0..1），不拉伸。</summary>
        public static void DrawCropped(Graphics g, Image img, RectangleF dest, float fx = 0.5f, float fy = 0.5f)
        {
            if (img == null) return;
            float dw = img.Width, dh = img.Height;
            float scale = Math.Max(dest.Width / dw, dest.Height / dh);
            float sw = dest.Width / scale, sh = dest.Height / scale;
            float sx = (dw - sw) * fx, sy = (dh - sh) * fy;
            if (sx < 0) sx = 0; if (sy < 0) sy = 0;
            var old = g.Save();
            g.SetClip(dest, System.Drawing.Drawing2D.CombineMode.Intersect);
            g.DrawImage(img, new[] { new PointF(dest.X, dest.Y), new PointF(dest.Right, dest.Y), new PointF(dest.X, dest.Bottom) }, new RectangleF(sx, sy, sw, sh), GraphicsUnit.Pixel);
            g.Restore(old);
        }

        public static void DrawCircleImage(Graphics g, Image img, RectangleF dest, float fx = 0.5f, float fy = 0.35f)
        {
            if (img == null) return;
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(dest);
                var old = g.Save();
                g.SetClip(gp, System.Drawing.Drawing2D.CombineMode.Intersect);
                DrawCropped(g, img, dest, fx, fy);
                g.Restore(old);
            }
        }

        // ---------------- 过桥小云 Logo（按 A8 的 64×64 视口等比缩放） ----------------
        public static void DrawLogo(Graphics g, RectangleF r)
        {
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float sx = r.Width / 64f, sy = r.Height / 64f;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(sx, sy);
            using (var bridge = new GraphicsPath())
            {
                bridge.AddBezier(9, 49, 18, 31, 46, 31, 55, 49);
                bridge.AddLine(55, 49, 46, 49);
                bridge.AddBezier(46, 49, 40, 40, 24, 40, 18, 49);
                bridge.CloseFigure();
                using (var b = new SolidBrush(C("#2FD39A"))) g.FillPath(b, bridge);
            }
            using (var cloud = new GraphicsPath())
            {
                cloud.StartFigure();
                cloud.AddBezier(18, 35, 11, 35, 11, 26, 17, 24);
                cloud.AddBezier(17, 24, 16, 17, 25, 14, 30, 19);
                cloud.AddBezier(30, 19, 35, 13, 44, 16, 44, 23);
                cloud.AddBezier(44, 23, 52, 23, 53, 33, 46, 35);
                cloud.CloseFigure();
                using (var b = new SolidBrush(Paper)) g.FillPath(b, cloud);
                using (var pen = new Pen(C("#0B7A56"), 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, cloud);
            }
            using (var b = new SolidBrush(TextC)) { g.FillEllipse(b, 25.9f, 25.9f, 2.2f, 2.2f); g.FillEllipse(b, 35.9f, 25.9f, 2.2f, 2.2f); }
            using (var pen = new Pen(TextC, 0.9f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawBezier(pen, 30, 29, 31, 30.6f, 33, 30.6f, 34, 29);
            using (var b = new SolidBrush(Color.FromArgb(230, 255, 143, 184))) { g.FillEllipse(b, 19.7f, 27.7f, 4.6f, 2.6f); g.FillEllipse(b, 39.7f, 27.7f, 4.6f, 2.6f); }
            using (var star = new GraphicsPath())
            {
                star.AddPolygon(new[] { new PointF(52, 5), new PointF(54, 10), new PointF(59, 12), new PointF(54, 14), new PointF(52, 19), new PointF(50, 14), new PointF(45, 12), new PointF(50, 10) });
                using (var b = new SolidBrush(PinkDeep)) g.FillPath(b, star);
            }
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
