using System.Collections.Generic;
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

        static readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();
        /// <summary>字号倍率：主界面用更大的字，登录页保持 1.0。</summary>
        public static float BodyK = 1f; public static float TitleK = 1f;

        public static Font Title(float px, FontStyle style = FontStyle.Regular)
        {
            InitFonts();
            float ep = px * TitleK;
            string key = "T|" + px.ToString("0.##") + "|" + ep.ToString("0.##") + "|" + (int)style;
            Font f; if (fontCache.TryGetValue(key, out f)) return f;
            try
            {
                if (titleFF != null)
                {
                    try { f = new Font(titleFF, ep, style, GraphicsUnit.Pixel); } catch { f = new Font(titleFF, ep, FontStyle.Regular, GraphicsUnit.Pixel); }
                }
                else f = new Font("Microsoft YaHei UI", ep, style, GraphicsUnit.Pixel);
            }
            catch { f = new Font("Microsoft YaHei UI", ep, style, GraphicsUnit.Pixel); }
            fontCache[key] = f; return f;
        }

        public static Font Body(float px, FontStyle style = FontStyle.Regular)
        {
            float ep = px * BodyK;
            string key = "B|" + px.ToString("0.##") + "|" + ep.ToString("0.##") + "|" + (int)style;
            Font f; if (fontCache.TryGetValue(key, out f)) return f;
            f = new Font("Microsoft YaHei UI", ep, style, GraphicsUnit.Pixel);
            fontCache[key] = f; return f;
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

        // ---------------- 幽幽 ONPU（八分音符小幽灵）· 按 Kimi-K3.1-Pro 精修规格重画（64×72 视口） ----------------
        static GraphicsPath OnpuBody()
        {
            var p = new GraphicsPath();
            p.StartFigure();
            p.AddBezier(30, 8, 17, 7, 10, 17, 11, 29);
            p.AddBezier(11, 29, 12, 39, 20, 45, 28, 46);
            p.AddLine(28, 46, 29, 61);
            p.AddBezier(29, 61, 29, 67, 35, 68, 39, 62);
            p.AddBezier(39, 62, 43, 56, 49, 55, 55, 58);
            p.AddBezier(55, 58, 51, 50, 44, 47, 37, 50);
            p.AddLine(37, 50, 36, 44);
            p.AddBezier(36, 44, 45, 40, 49, 31, 46, 21);
            p.AddBezier(46, 21, 43, 13, 38, 9, 30, 8);
            p.CloseFigure();
            return p;
        }

        static void DrawNote(Graphics g, float x, float y, float scale, Color c)
        {
            var old = g.Save();
            g.TranslateTransform(x, y); g.ScaleTransform(scale, scale);
            using (var b = new SolidBrush(c)) g.FillEllipse(b, -2f, -2f, 5f, 4f);
            using (var pen = new Pen(c, 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.DrawLine(pen, 2f, 0f, 2f, -11f);
                g.DrawLine(pen, 2f, -11f, 7f, -13f);
                g.DrawLine(pen, 7f, -13f, 7f, -3f);
            }
            g.Restore(old);
        }

        public static void DrawNoteIcon(Graphics g, float cx, float cy, float scale, Color c)
        {
            var old = g.Save(); g.SmoothingMode = SmoothingMode.AntiAlias; DrawNote(g, cx, cy, scale, c); g.Restore(old);
        }

        public static void DrawOnpu(Graphics g, RectangleF r, bool playing)
        {
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float s = r.Width / 64f, sy = r.Height / 72f;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(s, sy == 0 ? s : s);
            // 背后径向光晕
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(3, 5, 58, 62);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(115, 255, 253, 247);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 253, 247) };
                    g.FillPath(pgb, gp);
                }
            }
            // 角色身体：柔和投影 → 3px 纸白贴纸外描边 → 米白填充 → 深绿 1.6px 描边
            using (var body = OnpuBody())
            {
                var sv = g.Save(); g.TranslateTransform(0, 3); using (var sb = new SolidBrush(Color.FromArgb(90, 74, 63, 69))) g.FillPath(sb, body); g.Restore(sv);
                using (var pen = new Pen(Color.FromArgb(235, 255, 253, 247), 3f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, body);
                using (var b = new SolidBrush(Paper)) g.FillPath(b, body);
                using (var pen = new Pen(MintDeep, 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, body);
            }
            var gs = g.Save(); g.TranslateTransform(31, 35); g.RotateTransform(-6); g.TranslateTransform(-31, -35);
            // 头梁 3px 薄荷
            using (var pen = new Pen(Mint, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(pen, 14, 25, 12, 13, 22, 6, 32, 8);
                g.DrawBezier(pen, 32, 8, 41, 8, 47, 15, 46, 24);
            }
            // 耳罩 + 高光
            FillStrokeRound(g, Mint, MintDeep, new RectangleF(8, 23, 9, 14), 4.5f, 1.2f);
            FillStrokeRound(g, Mint, MintDeep, new RectangleF(42, 21, 9, 14), 4.5f, 1.2f);
            FillRound(g, Color.FromArgb(240, 255, 253, 247), new RectangleF(10.3f, 26f, 2f, 6f), 1f);
            FillRound(g, Color.FromArgb(240, 255, 253, 247), new RectangleF(44.3f, 24f, 2f, 6f), 1f);
            // 腮红 α55%
            using (var b = new SolidBrush(Color.FromArgb(140, 255, 143, 184))) { g.FillEllipse(b, 17, 32, 6, 3); g.FillEllipse(b, 36, 31, 6, 3); }
            // 小手
            using (var pen = new Pen(MintDeep, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(pen, 14, 38, 10, 39.33f, 8, 38, 8, 34);
                g.DrawBezier(pen, 43, 37, 47, 38.33f, 49.67f, 37.33f, 51, 34);
            }
            // 眼睛：圆点 + 白高光
            using (var b = new SolidBrush(TextC)) { g.FillEllipse(b, 21.45f, 26.45f, 3.1f, 3.1f); g.FillEllipse(b, 32.45f, 25.45f, 3.1f, 3.1f); }
            using (var b = new SolidBrush(Color.White)) { g.FillEllipse(b, 22.1f, 27f, 0.95f, 0.95f); g.FillEllipse(b, 33.1f, 26f, 0.95f, 0.95f); }
            if (playing)
            {
                using (var b = new SolidBrush(TextC)) g.FillEllipse(b, 27, 31, 7, 8);
                using (var b = new SolidBrush(Color.FromArgb(255, 143, 184))) g.FillEllipse(b, 29, 35, 4, 2);
            }
            else
            {
                using (var pen = new Pen(TextC, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                using (var mp = new GraphicsPath())
                {
                    mp.AddBezier(26, 33, 27.33f, 34.67f, 28.67f, 34.67f, 30, 33);
                    mp.AddBezier(30, 33, 31.33f, 34.67f, 32.67f, 34.67f, 34, 33);
                    g.DrawPath(pen, mp);
                }
            }
            // 四角粉星
            using (var sp = new GraphicsPath())
            {
                sp.AddPolygon(new[] { new PointF(54, 2), new PointF(56, 7), new PointF(61, 9), new PointF(56, 11), new PointF(54, 16), new PointF(52, 11), new PointF(47, 9), new PointF(52, 7) });
                using (var b = new SolidBrush(PinkDeep)) g.FillPath(b, sp);
            }
            g.Restore(gs);
            // 播放中冒两枚小音符（不随角色旋转）
            if (playing)
            {
                DrawNote(g, 54, 29, 0.8f, PinkDeep);
                DrawNote(g, 7, 14, 0.8f, Mint);
            }
            g.Restore(old);
        }

        /// <summary>幽幽的名牌气泡：胶囊 58,39,102,30 R15 纸白 96% + 粉虚线 1.2px + 指向角色的小尖角；hover 时变实线。</summary>
        public static void DrawOnpuTag(Graphics g, RectangleF onpu, string text, bool hover = false)
        {
            float s = onpu.Width / 64f;
            var pill = new RectangleF(onpu.X + 58 * s, onpu.Y + 39 * s, 102 * s, 30 * s);
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            FillRound(g, Color.FromArgb(245, 255, 253, 247), pill, pill.Height / 2f);
            using (var pen = new Pen(Pink, 1.2f))
            {
                if (!hover) pen.DashPattern = new[] { 2f, 2f };
                using (var gp = Round(pill, pill.Height / 2f)) g.DrawPath(pen, gp);
            }
            using (var pen = new Pen(Pink, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                var p1 = new PointF(onpu.X + 59 * s, onpu.Y + 47 * s);
                var p2 = new PointF(onpu.X + 51 * s, onpu.Y + 52 * s);
                var p3 = new PointF(onpu.X + 59 * s, onpu.Y + 58 * s);
                g.DrawLines(pen, new[] { p1, p2, p3 });
            }
            float fs = Math.Max(11f, pill.Height * 0.45f);
            Text(g, text, Body(fs, FontStyle.Bold), TextC, new RectangleF(pill.X + 4 * s, pill.Y, pill.Width - 8 * s, pill.Height), StringAlignment.Center, StringAlignment.Center);
            g.Restore(old);
        }
    }
}
