using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;

namespace LanqiaoPlay
{
    public partial class HandbookForm
    {
        // ---------- 游戏房间 ----------
        List<Dictionary<string, object>> roomFriends = new List<Dictionary<string, object>>();
        Dictionary<string, object> myRoom;
        bool roomsLoaded;

        static string S(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) && v != null ? Convert.ToString(v) : ""; }
        static List<Dictionary<string, object>> Arr(Dictionary<string, object> d, string k)
        {
            var outl = new List<Dictionary<string, object>>(); object v;
            if (d != null && d.TryGetValue(k, out v) && v != null && !(v is string))
            {
                var en = v as System.Collections.IEnumerable;
                if (en != null) foreach (var it in en) { var dd = it as Dictionary<string, object>; if (dd != null) outl.Add(dd); }
            }
            return outl;
        }

        async Task LoadRooms()
        {
            try { var f = await api.GetAsync<Dictionary<string, object>>("/api/friends"); roomFriends = Arr(f, "friends"); friendIncoming = Arr(f, "incoming"); } catch { }
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/rooms/mine"); object v;
                if (r != null && r.TryGetValue("room", out v) && v is Dictionary<string, object>) myRoom = (Dictionary<string, object>)v;
                else if (r != null && r.ContainsKey("code")) myRoom = r; else myRoom = null;
            }
            catch { myRoom = null; }
            roomsLoaded = true; Invalidate();
        }
        void DrawRooms(Graphics g)
        {
            if (!roomsLoaded) { _ = LoadRooms(); }
            DrawMainHeader(g, "游戏房间", "在客户端里直接建房 / 输房间码进房 / 管理好友，无需打开网页");
            float cw = VW - 232 - 32;
            var card = new RectangleF(232, 132, cw, 196);
            Hb.CardPanel(g, card, 26f, 5f);
            Hb.Text(g, "我的房间", Hb.Title(19f), Hb.PinkInk, new RectangleF(card.X + 24, card.Y + 13, 220, 28));
            Hb.DrawStar4Straight(g, card.X + 128, card.Y + 28, 4.6f, Color.FromArgb(225, 247, 201, 122));
            float bx = card.X + 20, by = card.Y + 50;
            // 全胶囊按钮：主操作渐变，其余粉/蓝/薰衣草/蜜糖金浅色胶囊
            Action<string, float, string, Action> pb = (label, x, key, act) =>
            {
                var r = R(x, by, 132, 40);
                if (key == "roomcreate") { Hb.GradientPill(g, r, r.Height / 2f, false, true, 3.5f); Hb.PillText(g, label, Hb.Body(13.5f, FontStyle.Bold), r); }
                else if (key == "roomjoin") { Hb.SoftPill(g, r, Hb.SoftSky, Color.FromArgb(200, 127, 184, 229), 1.8f, true); Hb.Text(g, label, Hb.Body(13.5f, FontStyle.Bold), Hb.SkyInk, r, StringAlignment.Center, StringAlignment.Center); }
                else if (key == "roomrefresh") { Hb.SoftPill(g, r, Hb.SoftLavender, Color.FromArgb(220, 201, 180, 244), 1.8f, true); Hb.Text(g, label, Hb.Body(13.5f, FontStyle.Bold), Hb.LavenderInk, r, StringAlignment.Center, StringAlignment.Center); }
                else if (key == "roomleave") { Hb.SoftPill(g, r, Hb.SoftHoney, Color.FromArgb(235, 247, 201, 122), 1.8f, true); Hb.Text(g, label, Hb.Body(13.5f, FontStyle.Bold), Hb.HoneyInk, r, StringAlignment.Center, StringAlignment.Center); }
                else { Hb.SoftPill(g, r, Color.White, Hb.LinePink, 1.8f, true); Hb.Text(g, label, Hb.Body(13.5f, FontStyle.Bold), Hb.TextC, r, StringAlignment.Center, StringAlignment.Center); }
                AddHit(key, r, act);
            };
            pb("＋ 创建房间", bx, "roomcreate", CreateRoomDialog);
            pb("加入房间", bx + 144, "roomjoin", JoinRoomDialog);
            pb("刷新", bx + 288, "roomrefresh", () => { _ = LoadRooms(); });
            if (myRoom != null)
            {
                pb("离开房间", bx + 432, "roomleave", LeaveRoom);
                pb("关闭房间", bx + 576, "roomclose", CloseRoom);
                Hb.Text(g, "房间码 " + S(myRoom, "code") + " · " + S(myRoom, "name") + " · 上限 " + S(myRoom, "max_players") + " 人", Hb.Title(17f), Hb.TextC, new RectangleF(card.X + 20, card.Y + 100, cw - 40, 26));
                var members = Arr(myRoom, "members"); float mx = card.X + 20; float my = card.Y + 134;
                if (members.Count == 0) Hb.Text(g, "还没有其他成员～ 把房间码发给朋友吧", Hb.Body(12.5f), Hb.Muted, new RectangleF(mx, my + 4, cw - 40, 22));
                foreach (var m in members)
                {
                    string nm = S(m, "nickname"); if (nm == "") nm = "玩家";
                    if (mx + 160 > card.Right - 20) break;
                    var mr = R(mx, my, 150, 34); bool host = S(m, "is_host").ToLower() == "true";
                    Hb.FillRound(g, host ? Hb.SoftPink : Color.FromArgb(255, 238, 248, 255), mr, 17);
                    if (!host) Hb.StrokeRound(g, Hb.LineSky, mr, 17, 1.4f);
                    bool on = S(m, "online").ToLower() == "true";
                    using (var db = new SolidBrush(on ? Hb.Mint : Color.FromArgb(255, 198, 182, 219))) g.FillEllipse(db, mr.X + 10, mr.Y + 13, 8, 8);
                    Hb.Text(g, nm + (host ? " · 房主" : ""), Hb.Body(12f, FontStyle.Bold), host ? Hb.PinkInk : Hb.SkyInk, new RectangleF(mr.X + 24, mr.Y, 122, 34), StringAlignment.Near, StringAlignment.Center);
                    mx += 160;
                }
            }
            else Hb.Text(g, "当前没有开着的房间～ 点「＋ 创建房间」当房主，或点「加入房间」输入 6 位房间码", Hb.Body(13f), Hb.Muted, new RectangleF(card.X + 20, card.Y + 100, cw - 40, 24));
            float fy = 344;
            Hb.Text(g, "好友（" + roomFriends.Count + "）", Hb.Title(19f), Hb.PinkInk, new RectangleF(232, fy, 260, 28));
            var addb = R(VW - 32 - 150, fy - 2, 150, 38);
            Hb.GradientPill(g, addb, addb.Height / 2f, false, true, 4f);
            Hb.PillText(g, "＋ 添加好友", Hb.Body(13f, FontStyle.Bold), addb);
            AddHit("friendadd", addb, AddFriendDialog);
            fy += 40;
            foreach (var fr in friendIncoming)
            {
                var uobj = fr.ContainsKey("user") && fr["user"] is Dictionary<string, object> ? (Dictionary<string, object>)fr["user"] : fr;
                var rr = R(232, fy, cw, 46);
                Hb.FillStrokeRound(g, Hb.SoftLavender, Color.FromArgb(215, 201, 180, 244), rr, 18, 1.5f);
                using (var db = new SolidBrush(Hb.Lavender)) g.FillEllipse(db, rr.X + 16, rr.Y + 18, 9, 9);
                Hb.Text(g, S(uobj, "nickname") + " 想加你好友", Hb.Body(13.5f, FontStyle.Bold), Hb.TextC, new RectangleF(rr.X + 36, rr.Y, 360, 46), StringAlignment.Near, StringAlignment.Center);
                var okb = R(rr.Right - 190, rr.Y + 7, 84, 32);
                Hb.GradientPill(g, okb, 16f, false, true, 3f);
                Hb.PillText(g, "同意", Hb.Body(12.5f, FontStyle.Bold), new RectangleF(okb.X, okb.Y - 1, okb.Width, okb.Height));
                string rid = S(fr, "request_id"); AddHit("frok:" + rid, okb, () => RespondFriend(rid, true));
                var nob = R(rr.Right - 96, rr.Y + 7, 84, 32);
                Hb.FillStrokeRound(g, Color.White, Hb.LinePink, nob, 16, 1.6f);
                Hb.Text(g, "拒绝", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, nob, StringAlignment.Center, StringAlignment.Center);
                AddHit("frno:" + rid, nob, () => RespondFriend(rid, false));
                fy += 52;
            }
            if (roomFriends.Count == 0 && friendIncoming.Count == 0) Hb.Text(g, "还没有好友～ 点右上角「＋ 添加好友」，输入对方的好友码或邮箱", Hb.Body(13.5f), Hb.Muted, new RectangleF(236, fy + 8, cw, 24));
            foreach (var f in roomFriends)
            {
                if (fy > VH - 80) break;
                var r = R(232, fy, cw, 46);
                Hb.CardPanel(g, r, 18f, 3f);
                bool on = S(f, "online").ToLower() == "true";
                using (var br = new SolidBrush(on ? Hb.Mint : Color.FromArgb(255, 198, 182, 219))) g.FillEllipse(br, r.X + 18, r.Y + 18, 9, 9);
                if (on) using (var pen = new Pen(Color.FromArgb(80, 47, 169, 140), 1.3f)) g.DrawEllipse(pen, r.X + 15, r.Y + 15, 15, 15);
                Hb.Text(g, S(f, "nickname"), Hb.Title(16f), Hb.TextC, new RectangleF(r.X + 40, r.Y, 220, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, "好友码 " + S(f, "friend_code") + (on ? " · 在线" : " · 离线"), Hb.Body(12.5f), Hb.Muted, new RectangleF(r.X + 250, r.Y, 380, 46), StringAlignment.Near, StringAlignment.Center);
                var db = R(r.Right - 92, r.Y + 8, 76, 30);
                Hb.FillStrokeRound(g, Color.FromArgb(255, 255, 246, 251), Hb.LinePink, db, 15, 1.4f);
                Hb.Text(g, "删除", Hb.Body(12f, FontStyle.Bold), Hb.PinkInk, db, StringAlignment.Center, StringAlignment.Center);
                string fid = S(f, "id"); AddHit("frrm:" + fid, db, () => RemoveFriend(fid));
                fy += 52;
            }
        }

        // ---------- 摸鱼电台 ----------
        List<Dictionary<string, object>> musicItems = new List<Dictionary<string, object>>();
        string musicKw = ""; bool musicLoading; string musicMsg = "";
        static readonly string[] RAND_KWS = { "晴天", "稻香", "夜曲", "七里香", "起风了", "小幸运", "海阔天空", "光辉岁月", "后来", "遇见", "十年", "花海" };

        async Task LoadMusic()
        {
            await LoadMusicKw(RAND_KWS[new Random().Next(RAND_KWS.Length)], true);
        }
        async Task LoadMusicKw(string kw, bool randomPick = false)
        {
            musicLoading = true; musicKw = kw; musicMsg = randomPick ? "正在随机挑歌…" : "正在搜索…"; Invalidate();
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/music/search?q=" + Uri.EscapeDataString(kw) + "&num=30&page=1");
                musicItems = Arr(r, "items");
                if (musicItems.Count == 0) musicMsg = "没搜到结果，换个关键词试试～"; else musicMsg = (randomPick ? "随机到「" : "搜索「") + kw + "」· " + musicItems.Count + " 首 · 点歌 → 软件内播放";
            }
            catch (Exception ex) { musicMsg = "搜歌失败：" + ex.Message; }
            musicLoading = false; Invalidate();
        }
        async Task PlayMusicAt(int i)
        {
            if (i < 0 || i >= musicItems.Count) return;
            var m = musicItems[i]; var id = S(m, "id");
            Flash("正在取播放地址…");
            try
            {
                var u = await api.GetAsync<Dictionary<string, object>>("/api/user/music/url?id=" + Uri.EscapeDataString(id));
                var url = S(u, "url");
                if (url == "") { Flash("这首歌拿不到播放地址（版权 / 登录态），换一首试试～"); return; }
                musicNow = S(m, "song") + " - " + S(m, "singer");
                musicPlaying = true;
                PlayInApp(url);
                Flash("♪ 正在播放：" + musicNow);
                Invalidate();
            }
            catch (Exception ex) { Flash("播放失败：" + ex.Message); }
        }
        void DrawMusic(Graphics g)
        {
            if (!musicLoading && musicItems.Count == 0 && musicMsg == "") { _ = LoadMusic(); }
            DrawMainHeader(g, "摸鱼电台", "客户端内随机听歌 / 搜索点歌 · 点歌曲 → 系统播放器播放（无需网页）");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 120, 150, 38);
            Hb.GradientPill(g, b, 19f, false, true, 4f);
            Hb.PillText(g, "♪ 随机听歌", Hb.Title(15f), b);
            AddHit("musrand", b, () => { if (!musicLoading) _ = LoadMusic(); });
            var sb = new RectangleF(392, 120, 150, 38);
            Hb.SoftPill(g, sb, Color.FromArgb(255, 255, 253, 255), Hb.Pink, 1.8f, true);
            Hb.Text(g, "搜索点歌", Hb.Body(14f, FontStyle.Bold), Hb.PinkInk, sb, StringAlignment.Center, StringAlignment.Center);
            AddHit("mussearch", sb, SearchMusicDialog);
            Hb.Text(g, musicMsg, Hb.Body(12.5f), Hb.Muted, new RectangleF(556, 126, VW - 590, 26));
            float y = 168;
            for (int i = 0; i < musicItems.Count && y < VH - 64; i++)
            {
                var m = musicItems[i]; bool on = false;
                var r = new RectangleF(232, y, cw, 46);
                Hb.CardPanel(g, r, 18f, 3f);
                Hb.Text(g, (i + 1).ToString("00"), Hb.Body(11f, FontStyle.Bold), Hb.PinkInk, new RectangleF(r.X + 14, r.Y, 28, 46), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, S(m, "song"), Hb.Title(15.5f), Hb.TextC, new RectangleF(r.X + 48, r.Y, 330, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "singer") + (S(m, "album") != "" ? " · " + S(m, "album") : ""), Hb.Body(12f), Hb.Muted, new RectangleF(r.X + 382, r.Y, 420, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "duration"), Hb.Body(11f), Hb.Muted, new RectangleF(r.Right - 120, r.Y, 50, 46), StringAlignment.Far, StringAlignment.Center);
                var pl = new RectangleF(r.Right - 62, r.Y + 8, 54, 30);
                Hb.FillRound(g, on ? Hb.SoftSky : Color.FromArgb(255, 255, 228, 239), pl, 15);
                Hb.Text(g, "▶", Hb.Body(11f, FontStyle.Bold), on ? Hb.SkyInk : Hb.PinkInk, pl, StringAlignment.Center, StringAlignment.Center);
                AddHit("play:" + i, r, () => { _ = PlayMusicAt(i); });
                y += 50;
            }
        }

        // ---------- 追番 / B 站 ----------
        List<Dictionary<string, object>> biliItems = new List<Dictionary<string, object>>();
        bool biliLoading; string biliMsg = "";
        async Task LoadBili()
        {
            biliLoading = true; biliMsg = "正在加载热门…"; Invalidate();
            try { var r = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/popular"); biliItems = Arr(r, "items"); biliMsg = "热门视频 · " + biliItems.Count + " 条 · 点击条目 → 浏览器打开 B 站播放页（在线视频需浏览器）"; }
            catch (Exception ex) { biliMsg = "加载失败：" + ex.Message; }
            biliLoading = false; Invalidate();
        }
        async Task LoadBiliSearch(string kw)
        {
            biliLoading = true; biliMsg = "正在搜索 B 站…"; Invalidate();
            try { var r = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/search?q=" + Uri.EscapeDataString(kw) + "&page=1&page_size=30"); biliItems = Arr(r, "items"); biliMsg = "搜索「" + kw + "」· " + biliItems.Count + " 条 · 点击条目 → 浏览器打开 B 站播放页"; }
            catch (Exception ex) { biliMsg = "搜索失败：" + ex.Message; }
            biliLoading = false; Invalidate();
        }
        void DrawBili(Graphics g)
        {
            if (!biliLoading && biliItems.Count == 0 && biliMsg == "") { _ = LoadBili(); }
            DrawMainHeader(g, "追番 / B 站", "客户端内看热门 / 搜索视频 · 点击条目 → 浏览器打开 B 站播放页（在线视频需浏览器）");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 120, 150, 38);
            Hb.GradientPill(g, b, 19f, false, true, 4f);
            Hb.PillText(g, "↻ 刷新热门", Hb.Title(15f), b);
            AddHit("bilireload", b, () => { if (!biliLoading) _ = LoadBili(); });
            var w = new RectangleF(392, 120, 150, 38);
            Hb.SoftPill(g, w, Color.FromArgb(255, 238, 248, 255), Hb.Sky, 1.8f, true);
            Hb.Text(g, "搜索视频", Hb.Body(14f, FontStyle.Bold), Hb.SkyInk, w, StringAlignment.Center, StringAlignment.Center);
            AddHit("bilisearch", w, SearchBiliDialog);
            Hb.Text(g, biliMsg, Hb.Body(12.5f), Hb.Muted, new RectangleF(556, 126, VW - 590, 26));
            float y = 168; int shown = 0;
            foreach (var v in biliItems)
            {
                if (y > VH - 64) break;
                var r = new RectangleF(232, y, cw, 46);
                Hb.CardPanel(g, r, 18f, 3f);
                Hb.Text(g, (shown + 1).ToString("00"), Hb.Body(11f, FontStyle.Bold), Hb.PinkInk, new RectangleF(r.X + 14, r.Y, 28, 46), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, S(v, "title"), Hb.Body(13f, FontStyle.Bold), Hb.TextC, new RectangleF(r.X + 48, r.Y, 580, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, "UP：" + S(v, "author") + " · " + S(v, "duration") + " · " + S(v, "typename"), Hb.Body(11.5f), Hb.Muted, new RectangleF(r.X + 640, r.Y, 280, 46), StringAlignment.Near, StringAlignment.Center);
                var bv = S(v, "bvid");
                var open = new RectangleF(r.Right - 74, r.Y + 8, 64, 30);
                Hb.FillRound(g, Hb.SoftSky, open, 15);
                Hb.Text(g, "打开", Hb.Body(11f, FontStyle.Bold), Hb.SkyInk, open, StringAlignment.Center, StringAlignment.Center);
                if (bv != "") AddHit("bilio:" + bv, r, () => { try { Process.Start(new ProcessStartInfo("https://www.bilibili.com/video/" + bv) { UseShellExecute = true }); } catch { } });
                y += 50; shown++;
            }
        }

        // ---------- 个人资料 ----------
        bool profileLoaded;
        void DrawProfile(Graphics g)
        {
            if (!profileLoaded) { profileLoaded = true; _ = LoadProfile(); }
            DrawMainHeader(g, "个人资料", "在客户端里直接修改昵称 / 简介，无需打开网页");
            float cw = VW - 232 - 32;
            var card = new RectangleF(232, 132, cw, 250);
            Hb.CardPanel(g, card, 26f, 5f);
            var nick = user != null ? (user.nickname ?? "") : "";
            var av = new RectangleF(card.X + 30, card.Y + 26, 88, 88);
            using (var sb = new SolidBrush(Color.FromArgb(26, 127, 184, 229))) g.FillEllipse(sb, av.X - 3, av.Y + 2, av.Width + 6, av.Height + 8);
            using (var sb = new SolidBrush(Color.FromArgb(56, 244, 143, 172))) g.FillEllipse(sb, av.X, av.Y + 4, av.Width, av.Height);
            using (var br = new LinearGradientBrush(av, Hb.Pink, Hb.Sky, 45f)) g.FillEllipse(br, av);
            using (var pen = new Pen(Color.White, 3f)) g.DrawEllipse(pen, av.X + 1.5f, av.Y + 1.5f, av.Width - 3f, av.Height - 3f);
            Hb.PillText(g, nick == "" ? "?" : nick.Substring(0, 1), Hb.Title(40f), av);
            // 头像右下角蜜糖星小徽章
            var st = new RectangleF(av.Right - 22, av.Bottom - 24, 26, 26);
            using (var sb = new SolidBrush(Color.FromArgb(46, 244, 143, 172))) g.FillEllipse(sb, st.X, st.Y + 2.5f, st.Width, st.Height);
            using (var wb = new SolidBrush(Color.White)) g.FillEllipse(wb, st);
            Hb.DrawStar4Straight(g, st.X + 13, st.Y + 13, 7.2f, Hb.Honey);
            Hb.Text(g, nick == "" ? "未设置昵称" : nick, Hb.Title(26f), Hb.TextC, new RectangleF(card.X + 142, card.Y + 26, 500, 36));
            Hb.Text(g, "邮箱：" + (user != null ? user.email : "") + "　·　好友码：" + (user != null ? user.friend_code : ""), Hb.Body(13.5f), Hb.Muted, new RectangleF(card.X + 142, card.Y + 68, cw - 160, 24));
            Hb.Text(g, "简介：" + (profileBio == "" ? "（还没写简介，点下面按钮写一句吧～）" : profileBio), Hb.Body(13.5f), Hb.TextC, new RectangleF(card.X + 142, card.Y + 98, cw - 170, 26));
            Hb.Text(g, "● 已自动登录 · 当前服务器 " + ServerConfig.Base, Hb.Body(12.5f), Hb.MintDeep, new RectangleF(card.X + 142, card.Y + 126, cw - 160, 22));
            float bx = card.X + 30, by = card.Y + 158;
            var b1 = R(bx, by, 176, 46);
            Hb.GradientPill(g, b1, b1.Height / 2f, false, true, 4f);
            Hb.PillText(g, "编辑昵称 / 简介", Hb.Body(14f, FontStyle.Bold), b1);
            AddHit("editprof", b1, EditProfileDialog);
            var b2 = R(bx + 192, by, 110, 46);
            Hb.SoftPill(g, b2, Hb.SoftSky, Color.FromArgb(200, 127, 184, 229), 1.8f, true);
            Hb.Text(g, "刷新", Hb.Body(14f, FontStyle.Bold), Hb.SkyInk, b2, StringAlignment.Center, StringAlignment.Center);
            AddHit("refreshprof", b2, () => { _ = LoadProfile(); });
            var b3 = R(bx + 318, by, 150, 46);
            Hb.SoftPill(g, b3, Color.White, Hb.Pink, 1.8f, true);
            Hb.Text(g, "切换服务器", Hb.Body(14f, FontStyle.Bold), Hb.PinkInk, b3, StringAlignment.Center, StringAlignment.Center);
            AddHit("switchsrv", b3, OpenServerDialog);
            var b4 = R(bx + 484, by, 150, 46);
            Hb.SoftPill(g, b4, Color.White, Hb.LinePink, 1.8f, true);
            Hb.Text(g, "退出登录", Hb.Body(14f, FontStyle.Bold), Hb.TextC, b4, StringAlignment.Center, StringAlignment.Center);
            AddHit("logout2", b4, () => { try { api.PostAsync<OkResp>("/api/auth/logout", new { }); } catch { } AutoLogin.ClearToken(); api.Token = null; user = null; ShowAuth(); });
        }

        /// <summary>仅供 --demo 自检截图：离线填充示例好友/房间/歌单/热门/简介，让所有页面的真实版式都能被渲染检查；正常运行不会调用。</summary>
        internal void ApplyDemoFixtures()
        {
            profileLoaded = true; profileBio = "喜欢摸鱼听歌的岚桥用户～";
            roomsLoaded = true;
            roomFriends = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "id", "101" }, { "nickname", "小葵" }, { "friend_code", "LQ-3F9A" }, { "online", "true" } },
                new Dictionary<string, object> { { "id", "102" }, { "nickname", "阿星" }, { "friend_code", "LQ-7C21" }, { "online", "false" } },
                new Dictionary<string, object> { { "id", "103" }, { "nickname", "眠眠" }, { "friend_code", "LQ-5E8B" }, { "online", "true" } }
            };
            friendIncoming = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "request_id", "demo-req-1" }, { "user", new Dictionary<string, object> { { "nickname", "星野" } } } }
            };
            myRoom = new Dictionary<string, object>
            {
                { "code", "LQ8K2M" }, { "name", "岚桥小屋 · 睡前摸鱼局" }, { "max_players", "6" },
                { "members", new List<Dictionary<string, object>>
                    {
                        new Dictionary<string, object> { { "nickname", "小葵" }, { "is_host", "true" }, { "online", "true" } },
                        new Dictionary<string, object> { { "nickname", "阿星" }, { "is_host", "false" }, { "online", "true" } },
                        new Dictionary<string, object> { { "nickname", "眠眠" }, { "is_host", "false" }, { "online", "false" } }
                    }
                }
            };

            musicLoading = false; musicKw = "晴天"; musicMsg = "随机到「晴天」· 9 首 · 点歌 → 软件内播放";
            musicItems = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "id", "demo-m1" }, { "song", "晴天" }, { "singer", "周杰伦" }, { "album", "叶惠美" }, { "duration", "04:29" } },
                new Dictionary<string, object> { { "id", "demo-m2" }, { "song", "稻香" }, { "singer", "周杰伦" }, { "album", "魔杰座" }, { "duration", "03:43" } },
                new Dictionary<string, object> { { "id", "demo-m3" }, { "song", "起风了" }, { "singer", "买辣椒也用券" }, { "album", "" }, { "duration", "05:11" } },
                new Dictionary<string, object> { { "id", "demo-m4" }, { "song", "小幸运" }, { "singer", "田馥甄" }, { "album", "我的少女时代 电影原声带" }, { "duration", "04:25" } },
                new Dictionary<string, object> { { "id", "demo-m5" }, { "song", "七里香" }, { "singer", "周杰伦" }, { "album", "七里香" }, { "duration", "04:59" } },
                new Dictionary<string, object> { { "id", "demo-m6" }, { "song", "遇见" }, { "singer", "孙燕姿" }, { "album", "The Moment" }, { "duration", "03:30" } },
                new Dictionary<string, object> { { "id", "demo-m7" }, { "song", "花海" }, { "singer", "周杰伦" }, { "album", "魔杰座" }, { "duration", "04:21" } },
                new Dictionary<string, object> { { "id", "demo-m8" }, { "song", "后来" }, { "singer", "刘若英" }, { "album", "我等你" }, { "duration", "05:41" } },
                new Dictionary<string, object> { { "id", "demo-m9" }, { "song", "海阔天空" }, { "singer", "Beyond" }, { "album", "乐与怒" }, { "duration", "05:25" } }
            };

            biliLoading = false; biliMsg = "热门视频 · 8 条 · 点击条目 → 浏览器打开 B 站播放页（在线视频需浏览器）";
            biliItems = new List<Dictionary<string, object>>
            {
                new Dictionary<string, object> { { "bvid", "BV1demo0001" }, { "title", "【手账拼贴】把春天贴进本子里｜星云手账 vol.1" }, { "author", "云朵收藏家" }, { "duration", "04:32" }, { "typename", "生活" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0002" }, { "title", "宿舍开黑实录：一局翻盘的快乐谁懂啊" }, { "author", "阿星不熬夜" }, { "duration", "12:08" }, { "typename", "游戏" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0003" }, { "title", "十分钟学会画一只软乎乎的兔耳云朵" }, { "author", "眠眠的画本" }, { "duration", "10:15" }, { "typename", "绘画" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0004" }, { "title", "深夜 Lo-fi 歌单｜适合写作业和发呆的 1 小时" }, { "author", "摸鱼电台编辑部" }, { "duration", "58:20" }, { "typename", "音乐" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0005" }, { "title", "零基础也能看懂：内网穿透到底是怎么连上的？" }, { "author", "岚桥技术手账" }, { "duration", "08:46" }, { "typename", "知识" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0006" }, { "title", "在 MC 里还原一座通往星空的粉色小桥" }, { "author", "方块建筑师" }, { "duration", "16:30" }, { "typename", "游戏" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0007" }, { "title", "三分钟早餐：蜜糖吐司配一杯热牛奶" }, { "author", "厨房里的云" }, { "duration", "03:05" }, { "typename", "美食" } },
                new Dictionary<string, object> { { "bvid", "BV1demo0008" }, { "title", "晚安电台｜今天也辛苦啦，听首温柔的歌再睡吧" }, { "author", "夜航星" }, { "duration", "22:41" }, { "typename", "音乐" } }
            };
        }
    }
}
