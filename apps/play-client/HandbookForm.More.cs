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

        // ---------- 摸鱼电台（修复：每行独立索引、随机不重复、WMP 切歌可靠） ----------
        List<Dictionary<string, object>> musicItems = new List<Dictionary<string, object>>();
        string musicKw = ""; bool musicLoading; string musicMsg = "";
        static readonly string[] RAND_KWS = { "周杰伦", "林俊杰", "薛之谦", "邓紫棋", "孙燕姿", "五月天", "陈奕迅", "毛不易", "周深", "汪苏泷", "许嵩", "蔡依林", "王菲", "告五人", "梁静茹", "张杰", "陶喆", "王力宏" };
        string lastPlayedTitleKey = "";

        // 歌名归一化去重：去掉 (Live)/(伴奏)/（超点大弦乐）等括号后缀、空格标点，英文小写；同名翻唱只保留第一条
        static string MusicTitleKey(string song)
        {
            string s0 = (song ?? "").Trim().ToLowerInvariant();
            string s1 = System.Text.RegularExpressions.Regex.Replace(s0, @"[\(\[（【][^\)\]）】]*[\)\]）】]", "");
            s1 = System.Text.RegularExpressions.Regex.Replace(s1, @"[\s\-_'’·.,，。!！?？~～&＆/+]+", "");
            foreach (var suf in new[] { "live版", "live", "现场版", "伴奏版", "伴奏", "纯音乐版", "翻唱版", "完整版", "remix", "dj版", "dj" }) if (s1.EndsWith(suf)) s1 = s1.Substring(0, s1.Length - suf.Length);
            return s1.Length > 0 ? s1 : s0;
        }
        static List<Dictionary<string, object>> DedupeMusic(List<Dictionary<string, object>> raw)
        {
            var seenKey = new HashSet<string>(); var seenId = new HashSet<string>(); var outl = new List<Dictionary<string, object>>();
            foreach (var m in raw)
            {
                string id = S(m, "id"), song = S(m, "song"); string k = MusicTitleKey(song);
                if (k == "" || seenKey.Contains(k) || (id != "" && seenId.Contains(id))) continue;
                seenKey.Add(k); if (id != "") seenId.Add(id); outl.Add(m);
            }
            return outl;
        }
        List<int> AvailableMusicIndexes()
        {
            var list = new List<int>();
            for (int i = 0; i < musicItems.Count; i++)
            {
                string k = MusicTitleKey(S(musicItems[i], "song"));
                if (i == lastPlayIdx || k == lastPlayedTitleKey) continue;
                list.Add(i);
            }
            return list;
        }

        int PickRandomIndex(int count, int avoid)
        {
            if (count <= 1) return 0;
            int idx = rng.Next(count);
            if (idx == avoid) idx = (idx + 1 + rng.Next(count - 1)) % count;
            return idx;
        }

        async Task<bool> LoadMusic()
        {
            int ki = rng.Next(RAND_KWS.Length);
            if (RAND_KWS.Length > 1) { for (int t = 0; t < 8 && ki == lastRandKw; t++) ki = rng.Next(RAND_KWS.Length); }
            lastRandKw = ki;
            await LoadMusicKw(RAND_KWS[ki], true);
            return musicItems.Count > 0;
        }

        async Task LoadMusicKw(string kw, bool randomPick = false)
        {
            musicLoading = true; musicKw = kw; musicMsg = randomPick ? "正在随机挑歌…" : "正在搜索…"; Invalidate();
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/music/search?q=" + Uri.EscapeDataString(kw) + "&num=30&page=1");
                int rawCount = Arr(r, "items").Count;
                musicItems = DedupeMusic(Arr(r, "items"));
                if (musicItems.Count == 0) musicMsg = "没搜到结果，换个关键词试试～"; else musicMsg = (randomPick ? "随机到歌手「" : "搜索「") + kw + "」· " + musicItems.Count + " 首不重复好歌 · 点任意歌曲在软件内播放" + (rawCount > musicItems.Count ? "（已合并 " + (rawCount - musicItems.Count) + " 条同名重复）" : "");
            }
            catch (Exception ex) { musicMsg = "搜歌失败：" + ex.Message; }
            musicLoading = false; Invalidate();
        }

        async Task PlayRandomSong(bool newKeyword)
        {
            if (musicLoading) return;
            if (newKeyword)
            {
                bool ok = await LoadMusic();
                if (!ok) { Flash("没拿到随机歌单，稍后再试～"); return; }
            }
            if (musicItems.Count == 0) { Flash("先搜索点歌加载几首歌吧～"); return; }
            var pool = AvailableMusicIndexes();
            if (pool.Count == 0)
            {
                // 只有一首或全被标记为上一首：退回全列表并排除索引
                pool = new List<int>(); for (int k = 0; k < musicItems.Count; k++) if (k != lastPlayIdx || musicItems.Count == 1) pool.Add(k);
            }
            // 随机最多尝试 4 首：个别 VIP/版权歌拿不到播放地址时自动换下一首，而不是卡住
            int tries = Math.Min(4, pool.Count);
            for (int t = 0; t < tries; t++)
            {
                int pick = rng.Next(pool.Count); int idx = pool[pick]; pool.RemoveAt(pick);
                if (await PlayMusicAt(idx)) return;
            }
            Flash("随机到的几首歌暂时拿不到播放地址，再点一次随机听歌试试～");
        }

        void ToggleOrPlayMusic(int i)
        {
            if (i < 0 || i >= musicItems.Count) return;
            string id = S(musicItems[i], "id");
            if (musicPlaying && !string.IsNullOrEmpty(playingId) && id == playingId) { StopMusic(); return; }
            _ = PlayMusicAt(i);
        }

        async Task<bool> PlayMusicAt(int i)
        {
            if (i < 0 || i >= musicItems.Count) return false;
            var m = musicItems[i]; var id = S(m, "id");
            int seq = ++playSeq;
            Flash("正在取播放地址…");
            try
            {
                var u = await api.GetAsync<Dictionary<string, object>>("/api/user/music/url?id=" + Uri.EscapeDataString(id));
                if (seq != playSeq) return false; // 用户已点了别的歌/停止，丢弃旧的异步响应
                var url = S(u, "url");
                if (url == "") { Flash("《" + S(m, "song") + "》拿不到播放地址（VIP / 版权），换一首试试～"); return false; }
                string prevId = playingId; bool prevPlaying = musicPlaying;
                playingId = id; musicNow = S(m, "song") + " - " + S(m, "singer");
                if (!PlayInApp(url)) { playingId = prevId; musicPlaying = prevPlaying; Invalidate(); return false; }
                lastPlayIdx = i; lastPlayedTitleKey = MusicTitleKey(S(m, "song"));
                musicPlaying = true;
                Flash("♪ 正在播放：" + musicNow);
                Invalidate();
                return true;
            }
            catch (Exception ex) { if (seq == playSeq) Flash("播放失败：" + ex.Message); return false; }
        }

        void DrawMusic(Graphics g)
        {
            if (!musicLoading && musicItems.Count == 0 && musicMsg == "") { _ = LoadMusic(); }
            DrawMainHeader(g, "摸鱼电台", "软件内听歌：随机听歌 / 搜索点歌，点任意歌曲都能切歌 · 点正在播放的条目可停止");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 120, 150, 38);
            Hb.GradientPill(g, b, 19f, false, true, 4f);
            Hb.PillText(g, musicLoading ? "♪ 挑歌中…" : "♪ 随机听歌", Hb.Title(15f), b);
            AddHit("musrand", b, () => { if (!musicLoading) _ = PlayRandomSong(true); });
            var sb = new RectangleF(392, 120, 132, 38);
            Hb.SoftPill(g, sb, Color.FromArgb(255, 255, 253, 255), Hb.Pink, 1.8f, true);
            Hb.Text(g, "搜索点歌", Hb.Body(14f, FontStyle.Bold), Hb.PinkInk, sb, StringAlignment.Center, StringAlignment.Center);
            AddHit("mussearch", sb, SearchMusicDialog);
            float msgX = 536;
            if (musicPlaying)
            {
                var stop = new RectangleF(536, 120, 94, 38);
                Hb.SoftPill(g, stop, Color.FromArgb(255, 255, 240, 245), Hb.PinkDeep, 1.8f, true);
                Hb.Text(g, "■ 停止", Hb.Body(13f, FontStyle.Bold), Hb.PinkInk, stop, StringAlignment.Center, StringAlignment.Center);
                AddHit("musstop", stop, () => StopMusic());
                msgX = 646;
            }
            Hb.Text(g, musicMsg, Hb.Body(12.5f), Hb.Muted, new RectangleF(msgX, 126, Math.Max(80, VW - msgX - 18), 26));
            float y = 178;
            for (int i = 0; i < musicItems.Count && y < VH - 64; i++)
            {
                int idx = i; // 每轮独立闭包捕获：修复点击任意行都传入循环结束值导致只播同一首的问题
                var m = musicItems[i]; bool on = musicPlaying && !string.IsNullOrEmpty(playingId) && S(m, "id") == playingId;
                var r = new RectangleF(232, y, cw, 46);
                Hb.CardPanel(g, r, 18f, 3f);
                if (on)
                {
                    using (var tint = new LinearGradientBrush(r, Color.FromArgb(228, 255, 226, 240), Color.FromArgb(222, 222, 241, 255), 0f))
                    using (var gp = Hb.Round(r, 18f)) g.FillPath(tint, gp);
                }
                Hb.Text(g, on ? "♪" : (i + 1).ToString("00"), Hb.Body(11f, FontStyle.Bold), on ? Hb.PinkDeep : Hb.PinkInk, new RectangleF(r.X + 14, r.Y, 28, 46), StringAlignment.Center, StringAlignment.Center);
                Hb.Text(g, S(m, "song"), Hb.Title(15.5f), Hb.TextC, new RectangleF(r.X + 48, r.Y, 330, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "singer") + (S(m, "album") != "" ? " · " + S(m, "album") : ""), Hb.Body(12f), Hb.Muted, new RectangleF(r.X + 382, r.Y, 420, 46), StringAlignment.Near, StringAlignment.Center);
                Hb.Text(g, S(m, "duration"), Hb.Body(11f), Hb.Muted, new RectangleF(r.Right - 128, r.Y, 54, 46), StringAlignment.Far, StringAlignment.Center);
                var pl = new RectangleF(r.Right - 66, r.Y + 8, 56, 30);
                Hb.FillRound(g, on ? Color.FromArgb(255, 255, 214, 231) : Color.FromArgb(255, 255, 228, 239), pl, 15);
                if (on) Hb.FillStrokeRound(g, Color.FromArgb(255, 250, 172, 200), Hb.PinkDeep, pl, 15, 1.4f);
                Hb.Text(g, on ? "■" : "▶", Hb.Body(11f, FontStyle.Bold), on ? Hb.PinkDeep : Hb.PinkInk, pl, StringAlignment.Center, StringAlignment.Center);
                AddHit("play:" + i, r, () => ToggleOrPlayMusic(idx));
                y += 50;
            }
        }

        // ---------- 追番 / B 站（封面卡片墙 + 软件内嵌视频播放） ----------
        List<Dictionary<string, object>> biliItems = new List<Dictionary<string, object>>();
        bool biliLoading; string biliMsg = ""; string biliMode = "popular", biliKw = ""; int biliPage = 1, biliPages = 1;
        readonly Dictionary<string, Image> biliThumbs = new Dictionary<string, Image>();
        readonly HashSet<string> biliThumbLoading = new HashSet<string>();
        string BiliPic(string pic)
        {
            if (string.IsNullOrEmpty(pic)) return "";
            if (pic.StartsWith("//")) pic = "https:" + pic;
            if (pic.StartsWith("http://")) pic = "https://" + pic.Substring(7);
            return pic;
        }
        void EnsureBiliThumb(string rawPic)
        {
            string url = BiliPic(rawPic); if (url == "" || url.StartsWith("demo://")) return;
            lock (biliThumbLoading) { if (biliThumbs.ContainsKey(url) || biliThumbLoading.Contains(url)) return; biliThumbLoading.Add(url); }
            _ = Task.Run(() => {
                try
                {
                    using (var wc = new System.Net.WebClient())
                    {
                        wc.Headers.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126 Safari/537.36");
                        wc.Headers.Add("Referer", "https://www.bilibili.com/");
                        byte[] data = wc.DownloadData(url);
                        using (var ms = new System.IO.MemoryStream(data))
                        using (var img = Image.FromStream(ms))
                        {
                            var bmp = new Bitmap(img);
                            InvokeIfNeeded(() => { lock (biliThumbs) { if (!biliThumbs.ContainsKey(url)) biliThumbs[url] = bmp; else bmp.Dispose(); } Invalidate(); });
                        }
                    }
                }
                catch { }
                finally { lock (biliThumbLoading) { biliThumbLoading.Remove(url); } }
            });
        }
        async Task LoadBili()
        {
            biliLoading = true; biliMode = "popular"; biliKw = ""; biliPage = 1; biliPages = 1; biliMsg = "正在加载热门…"; Invalidate();
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/popular");
                biliItems = Arr(r, "items");
                foreach (var v in biliItems) EnsureBiliThumb(S(v, "pic"));
                biliMsg = "热门视频 · " + biliItems.Count + " 条 · 点封面卡片 → 软件内播放";
            }
            catch (Exception ex) { biliMsg = "加载失败：" + ex.Message; }
            biliLoading = false; Invalidate();
        }
        async Task LoadBiliSearch(string kw, int page = 1)
        {
            biliLoading = true; biliMode = "search"; biliKw = kw; biliMsg = "正在搜索 B 站…"; Invalidate();
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/bili/search?q=" + Uri.EscapeDataString(kw) + "&page=" + page + "&page_size=15");
                biliItems = Arr(r, "items");
                int np; int.TryParse(S(r, "num_pages"), out np); biliPages = Math.Max(1, np); biliPage = page;
                foreach (var v in biliItems) EnsureBiliThumb(S(v, "pic"));
                biliMsg = "搜索「" + kw + "」第 " + page + "/" + biliPages + " 页 · " + biliItems.Count + " 条 · 点卡片软件内播放";
            }
            catch (Exception ex) { biliMsg = "搜索失败：" + ex.Message; }
            biliLoading = false; Invalidate();
        }
        void OpenBiliPlayer(Dictionary<string, object> v)
        {
            string bvid = S(v, "bvid"); if (bvid == "") return;
            try
            {
                var f = new BiliPlayerForm(api, bvid, S(v, "title"));
                if (IsHandleCreated) f.Show(this); else f.Show();
            }
            catch (Exception ex) { Flash("无法打开内置播放器：" + ex.Message); }
        }
        void DrawBili(Graphics g)
        {
            if (!biliLoading && biliItems.Count == 0 && biliMsg == "") { _ = LoadBili(); }
            DrawMainHeader(g, "追番 / B 站", "封面卡片浏览热门 / 搜索 · 点任意视频直接在软件内播放（无需跳转浏览器）");
            float cw = VW - 232 - 32;
            var b = new RectangleF(232, 116, 142, 36);
            Hb.GradientPill(g, b, 18f, false, true, 4f);
            Hb.PillText(g, "↻ 刷新热门", Hb.Title(14.5f), b);
            AddHit("bilireload", b, () => { if (!biliLoading) _ = LoadBili(); });
            var w = new RectangleF(384, 116, 136, 36);
            Hb.SoftPill(g, w, Color.FromArgb(255, 238, 248, 255), Hb.Sky, 1.8f, true);
            Hb.Text(g, "搜索视频", Hb.Body(14f, FontStyle.Bold), Hb.SkyInk, w, StringAlignment.Center, StringAlignment.Center);
            AddHit("bilisearch", w, SearchBiliDialog);
            if (biliMode == "search" && !biliLoading)
            {
                bool hasPrev = biliPage > 1;
                var prev = new RectangleF(VW - 264, 116, 108, 36);
                Hb.SoftPill(g, prev, Color.White, hasPrev ? Hb.Pink : Hb.LinePink, 1.6f, true);
                Hb.Text(g, "‹ 上一页", Hb.Body(13f, FontStyle.Bold), hasPrev ? Hb.PinkInk : Hb.Muted, prev, StringAlignment.Center, StringAlignment.Center);
                if (hasPrev) AddHit("biliprev", prev, () => { if (!biliLoading) _ = LoadBiliSearch(biliKw, biliPage - 1); });
                bool hasNext = biliPage < biliPages;
                var next = new RectangleF(VW - 148, 116, 108, 36);
                Hb.SoftPill(g, next, Color.White, hasNext ? Hb.Sky : Hb.LinePink, 1.6f, true);
                Hb.Text(g, "下一页 ›", Hb.Body(13f, FontStyle.Bold), hasNext ? Hb.SkyInk : Hb.Muted, next, StringAlignment.Center, StringAlignment.Center);
                if (hasNext) AddHit("bilinext", next, () => { if (!biliLoading) _ = LoadBiliSearch(biliKw, biliPage + 1); });
            }
            float msgW = biliMode == "search" && !biliLoading ? Math.Max(80, VW - 536 - 286) : Math.Max(80, VW - 566);
            Hb.Text(g, biliMsg, Hb.Body(12f), Hb.Muted, new RectangleF(536, 122, msgW, 26));
            int cols = 5; float gap = 12f, top = 158f, bottomPad = 14f, textBlock = 58f;
            float cardW = (cw - gap * (cols - 1)) / cols;
            float coverH = cardW * 9f / 16f;
            float cardH = coverH + textBlock;
            int rows = Math.Max(1, (int)Math.Floor((VH - top - bottomPad + gap) / (cardH + gap)));
            int maxCards = Math.Min(biliItems.Count, cols * rows);
            for (int i = 0; i < maxCards; i++)
            {
                var v = biliItems[i]; int col = i % cols, row = i / cols;
                float x = 232 + col * (cardW + gap), y = top + row * (cardH + gap);
                var card = new RectangleF(x, y, cardW, cardH);
                var cover = new RectangleF(x + 6, y + 6, cardW - 12, coverH - 2);
                Hb.CandyShadow(g, card, 20f, 4f);
                Hb.FillRound(g, Color.White, card, 20f);
                using (var cg = Hb.Round(cover, 15f))
                {
                    var st = g.Save(); g.SetClip(cg, CombineMode.Intersect);
                    string purl = BiliPic(S(v, "pic")); Image thumb = null;
                    if (purl != "" && biliThumbs.TryGetValue(purl, out thumb) && thumb != null) Hb.DrawCropped(g, thumb, cover, 0.5f, 0.42f);
                    else
                    {
                        using (var lb = new LinearGradientBrush(cover, Color.FromArgb(255, 255, 225, 240), Color.FromArgb(255, 221, 239, 255), 30f)) g.FillRectangle(lb, cover);
                        Hb.Cloud(g, new RectangleF(cover.X + cover.Width * 0.34f, cover.Y + cover.Height * 0.28f, cover.Width * 0.32f, cover.Height * 0.30f), Color.FromArgb(185, 255, 255, 255));
                    }
                    using (var shade = new LinearGradientBrush(new RectangleF(cover.X, cover.Bottom - 40, cover.Width, 40), Color.FromArgb(0, 40, 24, 46), Color.FromArgb(120, 40, 24, 46), 90f)) g.FillRectangle(shade, cover.X, cover.Bottom - 40, cover.Width, 40);
                    g.Restore(st);
                }
                float pr = Math.Min(19f, coverH * 0.19f); var pbtn = new RectangleF(cover.X + cover.Width / 2f - pr, cover.Y + cover.Height / 2f - pr - 1, pr * 2, pr * 2);
                using (var pb = new SolidBrush(Color.FromArgb(155, 255, 255, 255))) g.FillEllipse(pb, pbtn);
                using (var pen = new Pen(Color.FromArgb(225, 255, 255, 255), 1.6f)) g.DrawEllipse(pen, pbtn);
                using (var tri = new SolidBrush(Hb.PinkDeep)) g.FillPolygon(tri, new[] { new PointF(pbtn.X + pr * 0.78f, pbtn.Y + pr * 0.56f), new PointF(pbtn.X + pr * 0.78f, pbtn.Y + pr * 1.44f), new PointF(pbtn.X + pr * 1.48f, pbtn.Y + pr) });
                string dur = S(v, "duration");
                if (dur != "")
                {
                    float dw = Math.Max(38f, dur.Length * 6.7f + 14f); var dpill = new RectangleF(cover.Right - dw - 6, cover.Bottom - 23, dw, 18);
                    using (var db = new SolidBrush(Color.FromArgb(180, 44, 32, 56))) using (var dg = Hb.Round(dpill, 9f)) g.FillPath(db, dg);
                    Hb.Text(g, dur, Hb.Body(10f, FontStyle.Bold), Color.White, dpill, StringAlignment.Center, StringAlignment.Center);
                }
                int maxTitle = Math.Max(8, (int)((cardW - 28) / 13.6f));
                string title = S(v, "title"); if (title.Length > maxTitle) title = title.Substring(0, maxTitle - 1) + "…";
                Hb.Text(g, title, Hb.Title(Math.Max(12.5f, Math.Min(14.5f, cardW * 0.068f))), Hb.TextC, new RectangleF(x + 12, y + coverH + 1, cardW - 24, 25), StringAlignment.Near, StringAlignment.Center);
                int maxMeta = Math.Max(6, (int)((cardW - 76) / 10.8f));
                string meta = "UP：" + S(v, "author"); if (meta.Length > maxMeta) meta = meta.Substring(0, maxMeta - 1) + "…";
                Hb.Text(g, meta, Hb.Body(10.8f), Hb.Muted, new RectangleF(x + 12, y + coverH + 27, cardW - 72, 22), StringAlignment.Near, StringAlignment.Center);
                var mini = new RectangleF(card.Right - 60, y + coverH + 29, 48, 20);
                Hb.FillRound(g, Color.FromArgb(255, 255, 228, 239), mini, 10);
                Hb.Text(g, "▶ 播放", Hb.Body(9.2f, FontStyle.Bold), Hb.PinkInk, mini, StringAlignment.Center, StringAlignment.Center);
                var vv = v;
                if (S(v, "bvid") != "") AddHit("biliplay:" + S(v, "bvid"), card, () => OpenBiliPlayer(vv));
            }
            if (biliLoading)
            {
                Hb.Text(g, "☁ 正在把封面搬过来…", Hb.Body(13f, FontStyle.Bold), Hb.Muted, new RectangleF(232, top + 24, cw, 30), StringAlignment.Center, StringAlignment.Center);
            }
            else if (biliItems.Count == 0)
            {
                Hb.Text(g, "还没有视频，点「↻ 刷新热门」或「搜索视频」试试～", Hb.Body(13f), Hb.Muted, new RectangleF(232, top + 24, cw, 30), StringAlignment.Center, StringAlignment.Center);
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

            biliLoading = false; biliMsg = "热门视频 · 8 条 · 点封面卡片 → 软件内播放";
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
            // 离线自检缩略图：用已收集的二次元照片展示封面卡片版式
            lock (biliThumbs) { biliThumbs.Clear(); for (int i = 0; i < biliItems.Count; i++) { string key = "demo://" + i; var im = photoPool != null && photoPool.Length > 0 ? photoPool[i % photoPool.Length] : igHero; if (im != null) biliThumbs[key] = im; biliItems[i]["pic"] = key; } }
            musicMsg = "随机到「晴天」· 9 首 · 点任意歌曲在软件内播放";
        }
    }
}
