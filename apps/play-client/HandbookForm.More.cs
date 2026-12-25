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
            try { var f = await api.GetAsync<Dictionary<string, object>>("/api/friends"); roomFriends = Arr(f, "friends"); } catch { }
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
            DrawMainHeader(g, "游戏房间", "与网页版同账号 · 房间码 / 好友（建房、加房在网页版或客户端网页打开）");
            float cw = VW - 232 - 32;
            var card = new RectangleF(232, 132, cw, 190);
            Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
            Hb.Text(g, "我的房间", Hb.Title(18f), Hb.MintDeep, new RectangleF(card.X + 20, card.Y + 12, 200, 26));
            if (myRoom != null) Hb.Text(g, "房间码 " + S(myRoom, "code") + " · " + S(myRoom, "name") + " · 在线成员见网页版", Hb.Body(13f), Hb.TextC, new RectangleF(card.X + 20, card.Y + 46, 700, 22));
            else Hb.Text(g, "当前没有开着的房间～ 到网页版「游戏房间」建一个吧（房间码 6 位，朋友输码即进）", Hb.Body(13f), Hb.Muted, new RectangleF(card.X + 20, card.Y + 46, 880, 22));
            var b1 = new RectangleF(card.X + 20, card.Y + 94, 200, 44); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, b1, 15, 2f); Hb.Text(g, "网页版 · 房间大厅 →", Hb.Title(15f), Color.White, b1, StringAlignment.Center, StringAlignment.Center);
            AddHit("webrooms", b1, async () => await OpenWebLoggedIn("/"));
            var b2 = new RectangleF(card.X + 236, card.Y + 94, 130, 44); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b2, 15, 2f); Hb.Text(g, "刷新", Hb.Title(15f), Color.White, b2, StringAlignment.Center, StringAlignment.Center);
            AddHit("reloadrooms", b2, () => { _ = LoadRooms(); });
            Hb.Text(g, "好友（" + roomFriends.Count + "）", Hb.Title(18f), Hb.MintDeep, new RectangleF(232, 340, 300, 26));
            float y = 374;
            if (roomFriends.Count == 0) Hb.Text(g, "还没有好友～ 在网页版「个人资料」里用好友码互相添加", Hb.Body(12.5f), Hb.Muted, new RectangleF(236, y + 6, 800, 22));
            foreach (var f in roomFriends)
            {
                if (y > VH - 100) break;
                var r = new RectangleF(232, y, cw, 50); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), r, 14, 1.5f);
                bool on = S(f, "online") == "True" || S(f, "online").ToLower() == "true";
                using (var br = new SolidBrush(on ? Hb.Mint : Color.FromArgb(190, 200, 196))) g.FillEllipse(br, r.X + 18, r.Y + 20, 9, 9);
                Hb.Text(g, S(f, "nickname"), Hb.Title(16f), Hb.InkDeep, new RectangleF(r.X + 38, r.Y, 240, 50), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, "好友码 " + S(f, "friend_code") + (on ? " · 在线" : " · 离线"), Hb.Body(12f), Hb.Muted, new RectangleF(r.X + 260, r.Y, 400, 50), StringAlignment.Near, StringAlignment.Center);
                y += 58;
            }
        }

        // ---------- 摸鱼电台 ----------
        List<Dictionary<string, object>> musicItems = new List<Dictionary<string, object>>();
        string musicKw = ""; bool musicLoading; string musicMsg = "";
        static readonly string[] RAND_KWS = { "晴天", "稻香", "夜曲", "七里香", "起风了", "小幸运", "海阔天空", "光辉岁月", "后来", "遇见", "十年", "花海" };

        async Task LoadMusic()
        {
            musicLoading = true; musicMsg = "正在挑歌…"; Invalidate();
            try
            {
                var kw = RAND_KWS[new Random().Next(RAND_KWS.Length)]; musicKw = kw;
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/music/search?q=" + Uri.EscapeDataString(kw) + "&num=30&page=1");
                musicItems = Arr(r, "items");
                if (musicItems.Count == 0) musicMsg = "没搜到结果，换个关键词试试～"; else musicMsg = "随机到「" + kw + "」· " + musicItems.Count + " 首";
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
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                Flash("♪ 正在播放：" + S(m, "song") + " - " + S(m, "singer"));
            }
            catch (Exception ex) { Flash("播放失败：" + ex.Message); }
        }
        void DrawMusic(Graphics g)
        {
            if (!musicLoading && musicItems.Count == 0 && musicMsg == "") { _ = LoadMusic(); }
            DrawMainHeader(g, "摸鱼电台", "随机歌单（QQ 音乐源）· 点歌曲 → 用系统播放器 / 浏览器播放 · 完整播放列表在网页版/幽幽");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 120, 150, 38); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b, 15, 2f); Hb.Text(g, "♪ 随机听歌", Hb.Title(15f), Color.White, b, StringAlignment.Center, StringAlignment.Center);
            AddHit("musrand", b, () => { if (!musicLoading) _ = LoadMusic(); });
            Hb.Text(g, musicMsg, Hb.Body(12f), Hb.Muted, new RectangleF(396, 126, 600, 26));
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
            try { var r = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/popular"); biliItems = Arr(r, "items"); biliMsg = "热门视频 · " + biliItems.Count + " 条 · 点击在浏览器打开"; }
            catch (Exception ex) { biliMsg = "加载失败：" + ex.Message; }
            biliLoading = false; Invalidate();
        }
        void DrawBili(Graphics g)
        {
            if (!biliLoading && biliItems.Count == 0 && biliMsg == "") { _ = LoadBili(); }
            DrawMainHeader(g, "追番 / B 站", "热门视频（与网页版同源）· 点击条目 → 浏览器打开 B 站播放页 · 搜索 / 分页在网页版");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 120, 150, 38); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b, 15, 2f); Hb.Text(g, "↻ 刷新热门", Hb.Title(15f), Color.White, b, StringAlignment.Center, StringAlignment.Center);
            AddHit("bilireload", b, () => { if (!biliLoading) _ = LoadBili(); });
            var w = new RectangleF(396, 120, 200, 38); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, w, 15, 2f); Hb.Text(g, "在网页版搜索 / 追番 →", Hb.Title(14f), Color.White, w, StringAlignment.Center, StringAlignment.Center);
            AddHit("biliweb", w, async () => await OpenWebLoggedIn("/"));
            Hb.Text(g, biliMsg, Hb.Body(12f), Hb.Muted, new RectangleF(612, 126, 500, 26));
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
        void DrawProfile(Graphics g)
        {
            DrawMainHeader(g, "个人资料", "头像 / 昵称 / 简介可在网页版修改，客户端与网页同一账号");
            float cw = VW - 232 - 32;
            var card = new RectangleF(232, 132, cw, 230);
            Hb.Shadow(g, card, 16, Color.FromArgb(255, 246, 225, 234), 4, 4); Hb.FillStrokeRound(g, Color.White, Color.FromArgb(245, 220, 231), card, 16, 1.5f);
            var nick = user != null ? (user.nickname ?? "") : "";
            using (var br = new SolidBrush(Hb.Pink)) g.FillEllipse(br, card.X + 30, card.Y + 28, 84, 84);
            Hb.Text(g, nick == "" ? "?" : nick.Substring(0, 1), Hb.Title(38f), Color.White, new RectangleF(card.X + 30, card.Y + 28, 84, 84), StringAlignment.Center, StringAlignment.Center);
            Hb.Text(g, nick == "" ? "未设置昵称" : nick, Hb.Title(24f), Hb.InkDeep, new RectangleF(card.X + 136, card.Y + 30, 400, 34));
            Hb.Text(g, "邮箱：" + (user != null ? user.email : "") + "　·　好友码：" + (user != null ? user.friend_code : ""), Hb.Body(12.5f), Hb.Muted, new RectangleF(card.X + 136, card.Y + 70, 700, 22));
            Hb.Text(g, "已与网页版自动登录 · 当前服务器 " + ServerConfig.Base, Hb.Body(11.5f), Hb.MintDeep, new RectangleF(card.X + 136, card.Y + 96, 700, 22));
            var b1 = new RectangleF(card.X + 30, card.Y + 140, 220, 44); Hb.FillStrokeRound(g, Hb.Pink, Hb.PinkDeep, b1, 15, 2f); Hb.Text(g, "在网页版编辑资料 →", Hb.Title(15f), Color.White, b1, StringAlignment.Center, StringAlignment.Center);
            AddHit("webprof", b1, async () => await OpenWebLoggedIn("/"));
            var b2 = new RectangleF(card.X + 266, card.Y + 140, 150, 44); Hb.FillStrokeRound(g, Hb.Mint, Hb.MintDeep, b2, 15, 2f); Hb.Text(g, "切换服务器", Hb.Title(15f), Color.White, b2, StringAlignment.Center, StringAlignment.Center);
            AddHit("switchsrv", b2, () => { try { Process.Start(new ProcessStartInfo(ServerConfig.Base + "/") { UseShellExecute = true }); } catch { } });
            var b3 = new RectangleF(card.X + 432, card.Y + 140, 150, 44); Hb.FillStrokeRound(g, Color.White, Hb.Pink, b3, 15, 2f); Hb.Text(g, "退出登录", Hb.Title(15f), Hb.PinkDeep, b3, StringAlignment.Center, StringAlignment.Center);
            AddHit("logout2", b3, () => { try { api.PostAsync<OkResp>("/api/auth/logout", new { }); } catch { } AutoLogin.ClearToken(); api.Token = null; user = null; ShowAuth(); });
        }
    }
}
