using System.Collections.Generic;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    /// <summary>
    /// 星云手账主题（粉蓝云朵 · 与网页端一致）绘制工具：
    /// 调色板、圆角、文字、兔耳云朵 Logo、幽幽 ONPU，以及糖果投影 / 渐变胶囊 / 云朵等公共装饰。
    /// </summary>
    public static class Hb
    {
        public static Color C(string hex) { return ColorTranslator.FromHtml(hex); }

        // ---------- 星云手账调色板（集中换肤：全客户端只从这里取色） ----------
        public static readonly Color Paper = C("#FFF7FB");
        public static readonly Color Paper2 = C("#FFF4FA");
        public static readonly Color White = Color.White;
        public static readonly Color Card = Color.White;
        public static readonly Color TextC = C("#4A3B55");
        public static readonly Color InkDeep = C("#4A3B55");
        public static readonly Color Muted = C("#8A7A9C");
        public static readonly Color Pink = C("#F48FAC");
        public static readonly Color PinkDeep = C("#EE7EA4");
        public static readonly Color PinkText = C("#D9638C");
        public static readonly Color PinkInk = C("#B24874");
        public static readonly Color SoftPink = C("#FFE4EF");
        public static readonly Color SoftPink2 = C("#FFE9F0");
        public static readonly Color Sky = C("#7FB8E5");
        public static readonly Color SkyDeep = C("#4A8DCB");
        public static readonly Color SkyInk = C("#2F74B5");
        public static readonly Color SoftSky = C("#DCEFFE");
        public static readonly Color SoftSky2 = C("#EEF8FF");
        public static readonly Color Lavender = C("#C9B4F4");
        public static readonly Color LavenderInk = C("#7257BD");
        public static readonly Color SoftLavender = C("#F0EAFE");
        public static readonly Color Honey = C("#F7C97A");
        public static readonly Color HoneyInk = C("#996312");
        public static readonly Color SoftHoney = C("#FFF3DC");
        public static readonly Color LinePink = C("#F3D7E3");
        public static readonly Color LineSky = C("#DCEBFA");
        public static readonly Color Blush = C("#FFA6C4");
        // 状态语义色：运行中/成功才用柔和绿，其余一律粉/蓝/薰衣草/蜜糖金
        public static readonly Color Mint = C("#2FA98C");
        public static readonly Color MintDeep = C("#1F8B75");
        public static readonly Color SoftMint = C("#E3F6F0");
        public static readonly Color Danger = C("#C24D6E");
        public static readonly Color SoftDanger = C("#FFE7EE");
        public static readonly Color Yellow = C("#F7C97A");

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
            using (var p = Round(r, rad)) using (var pen = new Pen(c, width)) { pen.Alignment = PenAlignment.Center; pen.LineJoin = LineJoin.Round; g.DrawPath(pen, p); }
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

        /// <summary>旧版平面投影（保留签名兼容）；新皮肤请用 CandyShadow。</summary>
        public static void Shadow(Graphics g, RectangleF r, float rad, Color c, float dx = 4f, float dy = 4f)
        {
            FillRound(g, c, new RectangleF(r.X + dx, r.Y + dy, r.Width, r.Height), rad);
        }

        // ================= 星云手账：公共换肤绘制件 =================

        /// <summary>糖果硬投影：樱粉 0 4~6px 硬阴影 + 天蓝柔光，全程不含黑灰。</summary>
        public static void CandyShadow(Graphics g, RectangleF r, float rad, float dy = 5f)
        {
            // 天蓝柔光：多层低透明度叠加，近似柔和模糊
            for (int i = 3; i >= 1; i--)
            {
                float sp = i * 1.8f;
                FillRound(g, Color.FromArgb(8, 127, 184, 229), new RectangleF(r.X - sp * 0.5f, r.Y + dy + 1f + sp * 0.45f, r.Width + sp, r.Height + sp * 0.3f), rad + sp);
            }
            FillRound(g, Color.FromArgb(16, 127, 184, 229), new RectangleF(r.X - 1f, r.Y + dy + 1f, r.Width + 2f, r.Height + 1f), rad + 1f);
            // 樱粉硬阴影（不模糊）
            FillRound(g, Color.FromArgb(56, 244, 143, 172), new RectangleF(r.X, r.Y + dy, r.Width, r.Height), rad);
        }

        /// <summary>白卡片：糖果投影 + 纯白填充 + 白描边 2px。</summary>
        public static void CardPanel(Graphics g, RectangleF r, float rad = 24f, float dy = 5f)
        {
            CandyShadow(g, r, rad, dy);
            FillRound(g, Color.White, r, rad);
            StrokeRound(g, Color.White, r, rad, 2f);
        }

        /// <summary>樱粉 → 薰衣草 → 天蓝 的渐变胶囊填充（不含文字）；自带白描边、顶部糖霜高光。</summary>
        public static void GradientPill(Graphics g, RectangleF r, float rad = -1f, bool hover = false, bool shadow = true, float shadowDy = 4f)
        {
            if (rad <= 0) rad = r.Height / 2f;
            if (shadow) CandyShadow(g, r, rad, shadowDy);
            Color c1 = hover ? C("#F27FA6") : C("#F493B2");
            Color cm = hover ? C("#C2A6F2") : C("#D4B5F2");
            Color c2 = hover ? C("#6FAEE4") : C("#82BBE8");
            using (var br = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), Math.Max(1f, r.Height)), c1, c2, 0f))
            using (var gp = Round(r, rad))
            {
                br.InterpolationColors = new ColorBlend { Colors = new[] { c1, cm, c2 }, Positions = new[] { 0f, 0.5f, 1f } };
                g.FillPath(br, gp);
            }
            // 顶部糖霜高光（只在上半部，不遮字）
            var gs = g.Save();
            using (var gp = Round(r, rad))
            {
                g.SetClip(gp, CombineMode.Intersect);
                using (var hb = new SolidBrush(Color.FromArgb(42, 255, 255, 255)))
                    g.FillEllipse(hb, r.X + r.Width * 0.045f, r.Y - r.Height * 0.62f, r.Width * 0.91f, r.Height * 1.02f);
            }
            g.Restore(gs);
            // 白描边 2px
            StrokeRound(g, Color.White, RectangleF.Inflate(r, -1f, -1f), Math.Max(1f, rad - 1f), 2f);
        }

        /// <summary>渐变胶囊上的文字：深字在樱粉/天蓝上都保持足够对比度，加一层极淡的白色糖霜描光。</summary>
        public static void PillText(Graphics g, string s, Font f, RectangleF r, Color? color = null)
        {
            Text(g, s, f, Color.FromArgb(110, 255, 255, 255), new RectangleF(r.X, r.Y + 0.9f, r.Width, r.Height), StringAlignment.Center, StringAlignment.Center);
            Text(g, s, f, color ?? TextC, r, StringAlignment.Center, StringAlignment.Center);
        }

        /// <summary>柔和浅色胶囊按钮（粉/蓝/薰衣草/蜜糖/白），radius 默认全胶囊，带轻微樱粉硬阴影。</summary>
        public static void SoftPill(Graphics g, RectangleF r, Color fill, Color border, float borderW = 1.8f, bool shadow = true)
        {
            float rad = r.Height / 2f;
            if (shadow) FillRound(g, Color.FromArgb(38, 244, 143, 172), new RectangleF(r.X, r.Y + 3f, r.Width, r.Height), rad);
            FillStrokeRound(g, fill, border, r, rad, borderW);
        }

        /// <summary>在已有渐变胶囊/彩色底上居中写白字（用于头像首字母等装饰性大字），带柔和深色投影提升可读性。</summary>
        public static void WhiteTextShadow(Graphics g, string s, Font f, RectangleF r, Color glow)
        {
            Text(g, s, f, Color.FromArgb(90, glow), new RectangleF(r.X, r.Y + 1.4f, r.Width, r.Height), StringAlignment.Center, StringAlignment.Center);
            Text(g, s, f, Color.White, r, StringAlignment.Center, StringAlignment.Center);
        }

        /// <summary>粉→奶粉→天蓝的横向渐变画笔（用于标题条分隔线、强调条等）。</summary>
        public static LinearGradientBrush PinkSkyBrush(RectangleF r, float angle = 0f)
        {
            var br = new LinearGradientBrush(new RectangleF(r.X, r.Y, Math.Max(1f, r.Width), Math.Max(1f, r.Height)), Pink, Sky, angle);
            br.InterpolationColors = new ColorBlend { Colors = new[] { Pink, Lavender, Sky }, Positions = new[] { 0f, 0.5f, 1f } };
            return br;
        }

        /// <summary>软萌云朵剪影（单一路径，不会出现半透明叠色），用于天空背景装饰。</summary>
        public static void Cloud(Graphics g, RectangleF r, Color fill)
        {
            using (var p = new GraphicsPath())
            {
                p.FillMode = FillMode.Winding;
                p.AddEllipse(r.X, r.Y + r.Height * 0.40f, r.Width * 0.98f, r.Height * 0.60f);
                p.AddEllipse(r.X + r.Width * 0.10f, r.Y + r.Height * 0.16f, r.Width * 0.38f, r.Height * 0.66f);
                p.AddEllipse(r.X + r.Width * 0.30f, r.Y, r.Width * 0.44f, r.Height * 0.72f);
                p.AddEllipse(r.X + r.Width * 0.58f, r.Y + r.Height * 0.14f, r.Width * 0.34f, r.Height * 0.64f);
                p.AddEllipse(r.X + r.Width * 0.76f, r.Y + r.Height * 0.36f, r.Width * 0.24f, r.Height * 0.52f);
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            }
        }

        /// <summary>径向柔光团（中心 color 向四周渐隐到透明），用于粉蓝天空的星云氛围。</summary>
        public static void RadialGlow(Graphics g, RectangleF area, Color center, Color edgeTransparent)
        {
            if (area.Width <= 0 || area.Height <= 0) return;
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(area);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterPoint = new PointF(area.X + area.Width / 2f, area.Y + area.Height / 2f);
                    pgb.CenterColor = center;
                    pgb.SurroundColors = new[] { edgeTransparent };
                    g.FillPath(pgb, gp);
                }
            }
        }

        /// <summary>手账和纸胶带：斜纹双色 + 两端小锯齿，宽 w 高 h，中心在 (cx,cy)，旋转角度 deg。</summary>
        public static void WashiTape(Graphics g, float cx, float cy, float w, float h, float deg, Color baseCol, Color stripe, int stripes = 6)
        {
            var st = g.Save();
            g.TranslateTransform(cx, cy); g.RotateTransform(deg);
            var tape = new RectangleF(-w / 2f, -h / 2f, w, h);
            using (var gp = Round(tape, 2.5f)) g.SetClip(gp, CombineMode.Intersect);
            using (var b = new SolidBrush(baseCol)) g.FillRectangle(b, tape);
            using (var sb = new SolidBrush(stripe))
            {
                float step = w / Math.Max(1, stripes);
                float sw = step * 0.36f;
                var old = g.Save(); g.RotateTransform(-24f);
                float span = w + h + 24f;
                for (float x = -span; x < span; x += step) g.FillRectangle(sb, x, -span, sw, span * 2f);
                g.Restore(old);
            }
            using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1.1f)) g.DrawRectangle(pen, tape.X, tape.Y, tape.Width, tape.Height);
            g.Restore(st);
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

        // ---------------- 兔耳云朵 · 星云手账 Logo（120×120 视口等比缩放，按传入尺寸自适应） ----------------
        public static void DrawLogo(Graphics g, RectangleF r)
        {
            if (r.Width <= 0.5f || r.Height <= 0.5f) return;
            var old = g.Save();
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(r.Width / 120f, r.Height / 120f);
            var circle = new RectangleF(6f, 6f, 108f, 108f);
            using (var clip = new GraphicsPath())
            {
                clip.AddEllipse(circle);
                var clipState = g.Save();
                g.SetClip(clip, CombineMode.Intersect);

                // 1) 圆底：樱粉 → 奶粉 → 天蓝 渐变（左上到右下）
                using (var bg = new LinearGradientBrush(new RectangleF(6, 6, 108, 108), C("#FFB0CC"), C("#8FC9F5"), 45f))
                {
                    bg.InterpolationColors = new ColorBlend
                    {
                        Colors = new[] { C("#FFA9C8"), C("#FFD7E7"), C("#FFEDF5"), C("#BCDEFB"), C("#8AC6F3") },
                        Positions = new[] { 0f, 0.28f, 0.50f, 0.76f, 1f }
                    };
                    g.FillEllipse(bg, circle);
                }
                // 圆内柔光：左上奶粉高光 + 右下天蓝柔光
                using (var gl = new GraphicsPath())
                {
                    gl.AddEllipse(14, 12, 58, 46);
                    using (var pgb = new PathGradientBrush(gl))
                    {
                        pgb.CenterColor = Color.FromArgb(115, 255, 255, 255);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                        g.FillPath(pgb, gl);
                    }
                }
                using (var gl2 = new GraphicsPath())
                {
                    gl2.AddEllipse(58, 72, 52, 42);
                    using (var pgb = new PathGradientBrush(gl2))
                    {
                        pgb.CenterColor = Color.FromArgb(70, 220, 242, 255);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 220, 242, 255) };
                        g.FillPath(pgb, gl2);
                    }
                }

                // 2) 天蓝拱桥（云朵身后的小桥）
                using (var bridge = new GraphicsPath())
                {
                    bridge.AddBezier(21, 91, 34, 64, 86, 64, 99, 91);
                    bridge.AddLine(new PointF(99f, 91f), new PointF(99f, 97f));
                    bridge.AddBezier(99, 97, 86, 75, 34, 75, 21, 97);
                    bridge.CloseFigure();
                    using (var bf = new LinearGradientBrush(new RectangleF(21, 68, 78, 30), C("#B4DDFB"), C("#5FA7E6"), 90f))
                        g.FillPath(bf, bridge);
                    using (var pen = new Pen(C("#4A8DCB"), 2.2f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, bridge);
                    // 桥面高光
                    using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawBezier(pen, 33, 86.5f, 42, 75.5f, 78, 75.5f, 87, 86.5f);
                }
                // 云朵落在桥上的柔蓝小投影
                using (var b = new SolidBrush(Color.FromArgb(46, 64, 132, 196))) g.FillEllipse(b, 36, 76.5f, 48, 7f);

                // 3) 白云的粉蓝兔耳：白色耳身 + 天蓝描边 + 樱粉内耳
                Color earLine = C("#7FB8E5");
                using (var earL = new GraphicsPath())
                {
                    earL.StartFigure();
                    earL.AddBezier(41.5f, 53, 33.5f, 38, 35, 21.5f, 43.2f, 19);
                    earL.AddBezier(43.2f, 19, 51.5f, 17.5f, 54.5f, 34, 50, 53);
                    earL.CloseFigure();
                    using (var b = new SolidBrush(Color.White)) g.FillPath(b, earL);
                    using (var pen = new Pen(earLine, 2.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, earL);
                }
                using (var earR = new GraphicsPath())
                {
                    earR.StartFigure();
                    earR.AddBezier(70, 53, 66, 34, 69, 17.5f, 77, 19);
                    earR.AddBezier(77, 19, 85.5f, 21.5f, 86.8f, 38, 79, 53);
                    earR.CloseFigure();
                    using (var b = new SolidBrush(Color.White)) g.FillPath(b, earR);
                    using (var pen = new Pen(earLine, 2.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, earR);
                }
                Color innerPink = C("#FFB0CE");
                using (var inL = new GraphicsPath())
                {
                    inL.AddBezier(43.4f, 46, 39.2f, 36.5f, 40.2f, 26.5f, 44.2f, 24.6f);
                    inL.AddBezier(44.2f, 24.6f, 48.4f, 24.4f, 50, 35, 47.4f, 46);
                    inL.CloseFigure();
                    using (var b = new SolidBrush(innerPink)) g.FillPath(b, inL);
                }
                using (var inR = new GraphicsPath())
                {
                    inR.AddBezier(76.6f, 46, 74, 35, 75.6f, 24.4f, 79.8f, 24.6f);
                    inR.AddBezier(79.8f, 24.6f, 83.8f, 26.5f, 84.8f, 36.5f, 80.6f, 46);
                    inR.CloseFigure();
                    using (var b = new SolidBrush(innerPink)) g.FillPath(b, inR);
                }

                // 4) 白云身体
                using (var cloud = new GraphicsPath())
                {
                    cloud.StartFigure();
                    cloud.AddBezier(34, 77.5f, 21, 77.5f, 21, 62.5f, 32, 60);
                    cloud.AddBezier(32, 60, 30, 46.5f, 46, 42.5f, 52, 54);
                    cloud.AddBezier(52, 54, 60, 42.5f, 77.5f, 48.5f, 75.5f, 62);
                    cloud.AddBezier(75.5f, 62, 89.5f, 62, 87.5f, 78.5f, 74, 77.5f);
                    cloud.CloseFigure();
                    using (var cb = new LinearGradientBrush(new RectangleF(21, 44, 68, 36), Color.White, C("#F4F9FF"), 90f)) g.FillPath(cb, cloud);
                    using (var pen = new Pen(C("#6FAFDF"), 2.8f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, cloud);
                }
                // 云朵右上一点天蓝反光，让白云更有体积
                using (var pen = new Pen(Color.FromArgb(120, 190, 226, 250), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(pen, 69, 52.5f, 75, 52.5f, 79.5f, 56, 80.5f, 61);

                // 5) 圆点眼（带小高光）+ 粉腮红 + 微笑
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 166, 196))) { g.FillEllipse(b, 35.6f, 69.6f, 9.2f, 5.8f); g.FillEllipse(b, 62.8f, 69.2f, 9.2f, 5.8f); }
                using (var b = new SolidBrush(C("#4A3B55"))) { g.FillEllipse(b, 45.2f, 65.2f, 4.8f, 4.8f); g.FillEllipse(b, 59.2f, 64.7f, 4.8f, 4.8f); }
                using (var b = new SolidBrush(Color.White)) { g.FillEllipse(b, 46.5f, 66.1f, 1.55f, 1.55f); g.FillEllipse(b, 60.5f, 65.6f, 1.55f, 1.55f); }
                using (var pen = new Pen(C("#4A3B55"), 1.85f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawBezier(pen, 50.4f, 71.2f, 51.8f, 73.6f, 55.4f, 73.6f, 56.9f, 71.2f);

                // 6) 右上蜜糖金四角星（白描边）
                DrawGoldStar(g, 93.2f, 29.6f, 9.4f);
                // 细碎星点（只在圆内，小小提亮）
                using (var b = new SolidBrush(Color.FromArgb(205, 255, 255, 255))) { g.FillEllipse(b, 25.6f, 44.5f, 2.2f, 2.2f); g.FillEllipse(b, 99.4f, 55.2f, 1.9f, 1.9f); g.FillEllipse(b, 28.5f, 37.5f, 1.4f, 1.4f); }
                using (var b = new SolidBrush(Color.FromArgb(210, 201, 180, 244))) DrawStar(g, 24.8f, 34f, 3.2f, 0.27f, b);

                g.Restore(clipState);
            }
            // 7) 白描边 + 细粉边
            using (var pen = new Pen(Color.White, 6f)) g.DrawEllipse(pen, circle);
            using (var pen = new Pen(Color.FromArgb(235, 243, 215, 227), 1.35f)) g.DrawEllipse(pen, 8.9f, 8.9f, 102.2f, 102.2f);
            g.Restore(old);
        }

        static void DrawStar(Graphics g, float cx, float cy, float rad, float k, Brush b)
        {
            float ki = rad * k;
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[]
                {
                    new PointF(cx, cy - rad), new PointF(cx + ki, cy - ki), new PointF(cx + rad, cy), new PointF(cx + ki, cy + ki),
                    new PointF(cx, cy + rad), new PointF(cx - ki, cy + ki), new PointF(cx - rad, cy), new PointF(cx - ki, cy - ki)
                });
                g.FillPath(b, p);
            }
        }

        static void DrawGoldStar(Graphics g, float cx, float cy, float rad)
        {
            float k = rad * 0.24f;
            using (var p = new GraphicsPath())
            {
                p.AddPolygon(new[]
                {
                    new PointF(cx, cy - rad), new PointF(cx + k, cy - k), new PointF(cx + rad, cy), new PointF(cx + k, cy + k),
                    new PointF(cx, cy + rad), new PointF(cx - k, cy + k), new PointF(cx - rad, cy), new PointF(cx - k, cy - k)
                });
                // 先画白色描边底，再叠蜜糖金渐变，星尖保持圆润
                using (var pen = new Pen(Color.White, 3f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
                using (var bf = new LinearGradientBrush(new RectangleF(cx - rad, cy - rad, rad * 2, rad * 2), C("#FFE0A0"), C("#F7C97A"), 55f))
                    g.FillPath(bf, p);
                using (var pen = new Pen(C("#F1B65C"), 0.7f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, p);
            }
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

        /// <summary>不旋转的四角星（装饰/统计卡角标）。</summary>
        public static void DrawStar4Straight(Graphics g, float cx, float cy, float rad, Color c)
        {
            using (var b = new SolidBrush(c)) DrawStar(g, cx, cy, rad, 0.26f, b);
        }

        // ---------------- 幽幽 ONPU（八分音符小幽灵）· 星云手账配色：粉耳机 + 天蓝描边 + 蜜糖星 ----------------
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
            float s = r.Width / 64f;
            g.TranslateTransform(r.X, r.Y); g.ScaleTransform(s, s);
            // 背后粉白径向光晕
            using (var gp = new GraphicsPath())
            {
                gp.AddEllipse(3, 5, 58, 62);
                using (var pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(135, 255, 238, 247);
                    pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 238, 247) };
                    g.FillPath(pgb, gp);
                }
            }
            // 角色身体：樱粉糖果投影 → 3px 白贴纸外描边 → 纯白填充 → 天蓝 1.6px 描边
            using (var body = OnpuBody())
            {
                var sv = g.Save(); g.TranslateTransform(0, 3); using (var sb = new SolidBrush(Color.FromArgb(56, 244, 143, 172))) g.FillPath(sb, body); g.Restore(sv);
                using (var pen = new Pen(Color.FromArgb(240, 255, 255, 255), 3f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, body);
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, body);
                using (var pen = new Pen(SkyDeep, 1.6f) { LineJoin = LineJoin.Round }) g.DrawPath(pen, body);
            }
            var gs = g.Save(); g.TranslateTransform(31, 35); g.RotateTransform(-6); g.TranslateTransform(-31, -35);
            // 头梁 3px 樱粉
            using (var pen = new Pen(Pink, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.DrawBezier(pen, 14, 25, 12, 13, 22, 6, 32, 8);
                g.DrawBezier(pen, 32, 8, 41, 8, 47, 15, 46, 24);
            }
            // 耳罩 + 高光
            FillStrokeRound(g, Pink, PinkInk, new RectangleF(8, 23, 9, 14), 4.5f, 1.2f);
            FillStrokeRound(g, Pink, PinkInk, new RectangleF(42, 21, 9, 14), 4.5f, 1.2f);
            FillRound(g, Color.FromArgb(240, 255, 255, 255), new RectangleF(10.3f, 26f, 2f, 6f), 1f);
            FillRound(g, Color.FromArgb(240, 255, 255, 255), new RectangleF(44.3f, 24f, 2f, 6f), 1f);
            // 腮红
            using (var b = new SolidBrush(Color.FromArgb(150, 255, 143, 184))) { g.FillEllipse(b, 17, 32, 6, 3); g.FillEllipse(b, 36, 31, 6, 3); }
            // 小手（天蓝描边）
            using (var pen = new Pen(SkyDeep, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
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
                using (var b = new SolidBrush(Pink)) g.FillEllipse(b, 29, 35, 4, 2);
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
            // 蜜糖金四角星
            DrawStar4(g, 54, 9, 8, Honey);
            // 小天蓝闪点
            using (var b = new SolidBrush(Color.FromArgb(220, 127, 184, 229))) { g.FillEllipse(b, 44, 44, 2.2f, 2.2f); g.FillEllipse(b, 4, 22, 1.6f, 1.6f); }
            g.Restore(gs);
            // 播放中冒两枚小音符（不随角色旋转）
            if (playing)
            {
                DrawNote(g, 54, 29, 0.8f, PinkDeep);
                DrawNote(g, 7, 14, 0.8f, SkyDeep);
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
            FillRound(g, Color.FromArgb(245, 255, 253, 255), pill, pill.Height / 2f);
            StrokeRound(g, Color.White, pill, pill.Height / 2f, 1.6f);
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
