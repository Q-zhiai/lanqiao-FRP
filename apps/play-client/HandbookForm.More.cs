using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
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
            Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
            Hb.Text(g, "我的房间", Hb.Title(19f), Hb.MintDeep, new RectangleF(card.X + 20, card.Y + 12, 220, 28));
            float bx = card.X + 20, by = card.Y + 50;
            Action<string, float, Color, string, Action> pb = (label, x, col, key, act) => { var r = R(x, by, 132, 40); Hb.FillStrokeRound(g, col, col == Color.White ? Hb.Pink : col, r, 14, 2f); Hb.Text(g, label, Hb.Body(13.5f, FontStyle.Bold), col == Color.White ? Hb.PinkDeep : Color.White, r, StringAlignment.Center, StringAlignment.Center); AddHit(key, r, act); };
            pb("＋ 创建房间", bx, Hb.Pink, "roomcreate", CreateRoomDialog);
            pb("加入房间", bx + 144, Hb.Mint, "roomjoin", JoinRoomDialog);
            pb("刷新", bx + 288, Hb.MintDeep, "roomrefresh", () => { _ = LoadRooms(); });
            if (myRoom != null)
            {
                pb("离开房间", bx + 432, Color.FromArgb(255, 185, 110), "roomleave", LeaveRoom);
                pb("关闭房间", bx + 576, Color.White, "roomclose", CloseRoom);
                Hb.Text(g, "房间码 " + S(myRoom, "code") + " · " + S(myRoom, "name") + " · 上限 " + S(myRoom, "max_players") + " 人", Hb.Title(17f), Hb.TextC, new RectangleF(card.X + 20, card.Y + 100, cw - 40, 26));
                var members = Arr(myRoom, "members"); float mx = card.X + 20; float my = card.Y + 134;
                if (members.Count == 0) Hb.Text(g, "还没有其他成员～ 把房间码发给朋友吧", Hb.Body(12.5f), Hb.Muted, new RectangleF(mx, my + 4, cw - 40, 22));
                foreach (var m in members)
                {
                    string nm = S(m, "nickname"); if (nm == "") nm = "玩家";
                    if (mx + 160 > card.Right - 20) break;
                    var mr = R(mx, my, 150, 34); bool host = S(m, "is_host").ToLower() == "true";
                    Hb.FillRound(g, host ? Color.FromArgb(255, 236, 243) : Color.FromArgb(238, 249, 245), mr, 17);
                    bool on = S(m, "online").ToLower() == "true";
                    using (var db = new SolidBrush(on ? Hb.Mint : Color.FromArgb(190, 200, 196))) g.FillEllipse(db, mr.X + 10, mr.Y + 13, 8, 8);
                    Hb.Text(g, nm + (host ? " · 房主" : ""), Hb.Body(12f, FontStyle.Bold), Hb.InkDeep, new RectangleF(mr.X + 24, mr.Y, 122, 34), StringAlignment.Near, StringAlignment.Center);
                    mx += 160;
                }
            }
            else Hb.Text(g, "当前没有开着的房间～ 点「＋ 创建房间」当房主，或点「加入房间」输入 6 位房间码", Hb.Body(13f), Hb.Muted, new RectangleF(card.X + 20, card.Y + 100, cw - 40, 24));
            float fy = 344;
            Hb.Text(g, "好友（" + roomFriends.Count + "）", Hb.Title(19f), Hb.MintDeep, new RectangleF(232, fy, 260, 28));
            var addb = R(VW - 32 - 150, fy - 2, 150, 38); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, addb, 15, 2f); Hb.Text(g, "＋ 添加好友", Hb.Body(13f, FontStyle.Bold), Color.White, addb, StringAlignment.Center, StringAlignment.Center); AddHit("friendadd", addb, AddFriendDialog);
            fy += 40;
            foreach (var fr in friendIncoming)
            {
                var uobj = fr.ContainsKey("user") && fr["user"] is Dictionary<string, object> ? (Dictionary<string, object>)fr["user"] : fr;
                var rr = R(232, fy, cw, 46); Hb.FillRound(g, Color.FromArgb(255, 249, 236), rr, 13);
                Hb.Text(g, S(uobj, "nickname") + " 想加你好友", Hb.Body(13.5f, FontStyle.Bold), Hb.TextC, new RectangleF(rr.X + 16, rr.Y, 360, 46), StringAlignment.Near, StringAlignment.Center);
                var okb = R(rr.Right - 190, rr.Y + 7, 84, 32); Hb.FillRound(g, Hb.Mint, okb, 16); Hb.Text(g, "同意", Hb.Body(12.5f, FontStyle.Bold), Color.White, okb, StringAlignment.Center, StringAlignment.Center); string rid = S(fr, "request_id"); AddHit("frok:" + rid, okb, () => RespondFriend(rid, true));
                var nob = R(rr.Right - 96, rr.Y + 7, 84, 32); Hb.FillRound(g, Color.White, nob, 16); Hb.Text(g, "拒绝", Hb.Body(12.5f, FontStyle.Bold), Hb.Muted, nob, StringAlignment.Center, StringAlignment.Center); AddHit("frno:" + rid, nob, () => RespondFriend(rid, false));
                fy += 52;
            }
            if (roomFriends.Count == 0 && friendIncoming.Count == 0) Hb.Text(g, "还没有好友～ 点右上角「＋ 添加好友」，输入对方的好友码或邮箱", Hb.Body(13.5f), Hb.Muted, new RectangleF(236, fy + 8, cw, 24));
            foreach (var f in roomFriends)
            {
                if (fy > VH - 80) break;
                var r = R(232, fy, cw, 46); Hb.FillRound(g, Color.White, r, 13); Hb.StrokeRound(g, Color.FromArgb(245, 220, 231), r, 13, 1.5f);
                bool on = S(f, "online").ToLower() == "true";
                using (var br = new SolidBrush(on ? Hb.Mint : Color.FromArgb(190, 200, 196))) g.FillEllipse(br, r.X + 18, r.Y + 18, 9, 9);
                Hb.Text(g, S(f, "nickname"), Hb.Title(16f), Hb.InkDeep, new RectangleF(r.X + 38, r.Y, 220, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, "好友码 " + S(f, "friend_code") + (on ? " · 在线" : " · 离线"), Hb.Body(12.5f), Hb.Muted, new RectangleF(r.X + 250, r.Y, 380, 46), StringAlignment.Near, StringAlignment.Center);
                var db = R(r.Right - 92, r.Y + 8, 76, 30); Hb.FillStrokeRound(g, Color.White, Hb.LinePink, db, 15, 1.4f); Hb.Text(g, "删除", Hb.Body(12f, FontStyle.Bold), Hb.PinkDeep, db, StringAlignment.Center, StringAlignment.Center); string fid = S(f, "id"); AddHit("frrm:" + fid, db, () => RemoveFriend(fid));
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
            var b = new RectangleF(232, 120, 150, 38); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b, 15, 2f); Hb.Text(g, "♪ 随机听歌", Hb.Title(15f), Color.White, b, StringAlignment.Center, StringAlignment.Center);
            AddHit("musrand", b, () => { if (!musicLoading) _ = LoadMusic(); });
            var sb = new RectangleF(392, 120, 150, 38); Hb.FillStrokeRound(g, Color.White, Hb.Pink, sb, 15, 2f); Hb.Text(g, "搜索点歌", Hb.Body(14f, FontStyle.Bold), Hb.PinkDeep, sb, StringAlignment.Center, StringAlignment.Center);
            AddHit("mussearch", sb, SearchMusicDialog);
            Hb.Text(g, musicMsg, Hb.Body(12.5f), Hb.Muted, new RectangleF(556, 126, VW - 590, 26));
            float y = 168;
            for (int i = 0; i < musicItems.Count && y < VH - 64; i++)
            {
                var m = musicItems[i]; bool on = false;
                var r = new RectangleF(232, y, cw, 46); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), r, 13, 1.5f);
                Hb.Text(g, (i + 1).ToString("00"), Hb.Body(11f, FontStyle.Bold), Hb.PinkDeep, new RectangleF(r.X + 12, r.Y, 26, 46), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, S(m, "song"), Hb.Title(15.5f), Hb.InkDeep, new RectangleF(r.X + 46, r.Y, 330, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "singer") + (S(m, "album") != "" ? " · " + S(m, "album") : ""), Hb.Body(12f), Hb.Muted, new RectangleF(r.X + 380, r.Y, 420, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "duration"), Hb.Body(11f), Color.FromArgb(160, 180, 170), new RectangleF(r.Right - 120, r.Y, 50, 46), StringAlignment.Far, StringAlignment.Center);
                var pl = new RectangleF(r.Right - 62, r.Y + 8, 54, 30); Hb.FillRound(g, on ? Hb.Mint : Color.FromArgb(255, 233, 242), pl, 15); Hb.Text(g, "▶", Hb.Body(11f, FontStyle.Bold), on ? Color.White : Hb.PinkDeep, pl, StringAlignment.Center, StringAlignment.Center);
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
            var b = new RectangleF(232, 120, 150, 38); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b, 15, 2f); Hb.Text(g, "↻ 刷新热门", Hb.Title(15f), Color.White, b, StringAlignment.Center, StringAlignment.Center);
            AddHit("bilireload", b, () => { if (!biliLoading) _ = LoadBili(); });
            var w = new RectangleF(392, 120, 150, 38); Hb.FillStrokeRound(g, Color.White, Hb.Pink, w, 15, 2f); Hb.Text(g, "搜索视频", Hb.Body(14f, FontStyle.Bold), Hb.PinkDeep, w, StringAlignment.Center, StringAlignment.Center);
            AddHit("bilisearch", w, SearchBiliDialog);
            Hb.Text(g, biliMsg, Hb.Body(12.5f), Hb.Muted, new RectangleF(556, 126, VW - 590, 26));
            float y = 168; int shown = 0;
            foreach (var v in biliItems)
            {
                if (y > VH - 64) break;
                var r = new RectangleF(232, y, cw, 46); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), r, 13, 1.5f);
                Hb.Text(g, (shown + 1).ToString("00"), Hb.Body(11f, FontStyle.Bold), Hb.PinkDeep, new RectangleF(r.X + 12, r.Y, 26, 46), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, S(v, "title"), Hb.Body(13f, FontStyle.Bold), Hb.InkDeep, new RectangleF(r.X + 46, r.Y, 580, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, "UP：" + S(v, "author") + " · " + S(v, "duration") + " · " + S(v, "typename"), Hb.Body(11.5f), Hb.Muted, new RectangleF(r.X + 640, r.Y, 280, 46), StringAlignment.Near, StringAlignment.Center);
                var bv = S(v, "bvid");
                var open = new RectangleF(r.Right - 74, r.Y + 8, 64, 30); Hb.FillRound(g, Color.FromArgb(255, 233, 242), open, 15); Hb.Text(g, "打开", Hb.Body(11f, FontStyle.Bold), Hb.PinkDeep, open, StringAlignment.Center, StringAlignment.Center);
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
            Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
            var nick = user != null ? (user.nickname ?? "") : "";
            using (var br = new SolidBrush(Hb.Pink)) g.FillEllipse(br, card.X + 30, card.Y + 26, 88, 88);
            Hb.Text(g, nick == "" ? "?" : nick.Substring(0, 1), Hb.Title(40f), Color.White, new RectangleF(card.X + 30, card.Y + 26, 88, 88), StringAlignment.Center, StringAlignment.Center);
            Hb.Text(g, nick == "" ? "未设置昵称" : nick, Hb.Title(26f), Hb.InkDeep, new RectangleF(card.X + 142, card.Y + 26, 500, 36));
            Hb.Text(g, "邮箱：" + (user != null ? user.email : "") + "　·　好友码：" + (user != null ? user.friend_code : ""), Hb.Body(13.5f), Hb.Muted, new RectangleF(card.X + 142, card.Y + 68, cw - 160, 24));
            Hb.Text(g, "简介：" + (profileBio == "" ? "（还没写简介，点下面按钮写一句吧～）" : profileBio), Hb.Body(13.5f), Hb.TextC, new RectangleF(card.X + 142, card.Y + 98, cw - 170, 26));
            Hb.Text(g, "● 已自动登录 · 当前服务器 " + ServerConfig.Base, Hb.Body(12.5f), Hb.MintDeep, new RectangleF(card.X + 142, card.Y + 126, cw - 160, 22));
            float bx = card.X + 30, by = card.Y + 158;
            var b1 = R(bx, by, 176, 46); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, b1, 16, 2f); Hb.Text(g, "编辑昵称 / 简介", Hb.Body(14f, FontStyle.Bold), Color.White, b1, StringAlignment.Center, StringAlignment.Center); AddHit("editprof", b1, EditProfileDialog);
            var b2 = R(bx + 192, by, 110, 46); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b2, 16, 2f); Hb.Text(g, "刷新", Hb.Body(14f, FontStyle.Bold), Color.White, b2, StringAlignment.Center, StringAlignment.Center); AddHit("refreshprof", b2, () => { _ = LoadProfile(); });
            var b3 = R(bx + 318, by, 150, 46); Hb.FillStrokeRound(g, Color.White, Hb.Pink, b3, 16, 2f); Hb.Text(g, "切换服务器", Hb.Body(14f, FontStyle.Bold), Hb.PinkDeep, b3, StringAlignment.Center, StringAlignment.Center); AddHit("switchsrv", b3, OpenServerDialog);
            var b4 = R(bx + 484, by, 150, 46); Hb.FillStrokeRound(g, Color.White, Hb.LinePink, b4, 16, 2f); Hb.Text(g, "退出登录", Hb.Body(14f, FontStyle.Bold), Hb.TextC, b4, StringAlignment.Center, StringAlignment.Center); AddHit("logout2", b4, () => { try { api.PostAsync<OkResp>("/api/auth/logout", new { }); } catch { } AutoLogin.ClearToken(); api.Token = null; user = null; ShowAuth(); });
        }
    }
}
