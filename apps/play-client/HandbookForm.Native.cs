using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanqiaoPlay
{
    // 客户端本地的原生功能：注册 / 找回密码 / 编辑资料 / 建隧道 / 加映射 / 建房加房 / 好友管理 / 搜索
    public partial class HandbookForm
    {
        string profileBio = "";
        List<Dictionary<string, object>> friendIncoming = new List<Dictionary<string, object>>();

        string[] ShowForm(string title, string[] labels, string[] values = null, bool[] password = null, string extraText = null, Func<string[], Task<string>> extraAction = null)
        {
            using (var dlg = new Form
            {
                Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(470, 108 + labels.Length * 60),
                BackColor = Hb.Paper, Font = Hb.Body(13.5f), ShowInTaskbar = false, Icon = Icon
            })
            {
                var tbs = new TextBox[labels.Length];
                for (int i = 0; i < labels.Length; i++)
                {
                    var lbl = new Label { Text = labels[i], Location = new Point(24, 16 + i * 60), AutoSize = true, ForeColor = Hb.Muted, Font = Hb.Body(12.5f, FontStyle.Bold) };
                    var tb = new TextBox { Location = new Point(24, 40 + i * 60), Width = 422, Font = Hb.Body(14.5f), Text = values != null && i < values.Length ? (values[i] ?? "") : "" };
                    if (password != null && i < password.Length && password[i]) tb.UseSystemPasswordChar = true;
                    tbs[i] = tb; dlg.Controls.Add(lbl); dlg.Controls.Add(tb);
                }
                int by = 64 + labels.Length * 60;
                int bx = 24;
                var ok = new Button { Text = "确定", Location = new Point(bx, by), Size = new Size(extraAction != null ? 150 : 190, 44), FlatStyle = FlatStyle.Flat, BackColor = Hb.Pink, ForeColor = Color.White, Font = Hb.Body(14.5f, FontStyle.Bold), Cursor = Cursors.Hand };
                ok.FlatAppearance.BorderSize = 0; bx += ok.Width + 10;
                if (extraAction != null)
                {
                    var extra = new Button { Text = extraText ?? "发送", Location = new Point(bx, by), Size = new Size(150, 44), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(255, 227, 239), ForeColor = Hb.MintDeep, Font = Hb.Body(13.5f, FontStyle.Bold), Cursor = Cursors.Hand };
                    extra.FlatAppearance.BorderSize = 0; bx += 160;
                    extra.Click += async (s, e) =>
                    {
                        var vals = new string[tbs.Length]; for (int i = 0; i < tbs.Length; i++) vals[i] = tbs[i].Text.Trim();
                        extra.Enabled = false; try { var msg = await extraAction(vals); MessageBox.Show(dlg, msg ?? "已发送", "岚桥 LANQIAO"); } catch (Exception ex) { MessageBox.Show(dlg, ex.Message, "岚桥 LANQIAO"); } extra.Enabled = true;
                    };
                    dlg.Controls.Add(extra);
                }
                var cancel = new Button { Text = "取消", Location = new Point(bx, by), Size = new Size(110, 44), FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = Hb.TextC, Font = Hb.Body(14f), Cursor = Cursors.Hand };
                cancel.FlatAppearance.BorderColor = Hb.LinePink;
                ok.Click += (s, e) => { dlg.DialogResult = DialogResult.OK; };
                cancel.Click += (s, e) => { dlg.DialogResult = DialogResult.Cancel; };
                dlg.Controls.Add(ok); dlg.Controls.Add(cancel); dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                if (dlg.ShowDialog(this) != DialogResult.OK) return null;
                var res = new string[tbs.Length]; for (int i = 0; i < tbs.Length; i++) res[i] = tbs[i].Text.Trim(); return res;
            }
        }

        async Task<string> PostAndMsg(string path, object body, string okMsg)
        {
            try { await api.PostAsync<Dictionary<string, object>>(path, body); return okMsg ?? "操作成功"; }
            catch (Exception ex) { return "操作失败：" + ex.Message; }
        }

        // ---------- 注册 / 找回密码（本地弹窗，不跳网页） ----------
        void RegisterDialog()
        {
            var r = ShowForm("注册账号 · 岚桥", new[] { "邮箱", "邮箱验证码（点右侧发送）", "昵称（选填）", "密码（8–72 位）", "邀请码（没有就留空）" }, new[] { emailBox != null ? emailBox.Text.Trim() : "", "", "", "", "" }, new[] { false, false, false, true, false }, "发送验证码",
                async vals => { if (vals[0] == "") return "请先填写邮箱"; try { await api.PostAsync<OkResp>("/api/auth/send-code", new { email = vals[0] }); return "验证码已发送到邮箱，请查收（可能稍慢，注意垃圾箱）"; } catch (Exception ex) { return "发送失败：" + ex.Message; } });
            if (r == null) return;
            if (r[0] == "" || r[3] == "") { Flash("请填写邮箱和密码"); return; }
            _ = DoRegister(r);
        }
        async Task DoRegister(string[] r)
        {
            busy = true;
            try
            {
                await api.PostAsync<Dictionary<string, object>>("/api/auth/register", new { email = r[0], password = r[3], nickname = r[2], code = r[1], invite_code = r[4] });
                var lr = await api.PostAsync<AuthResp>("/api/auth/login", new { email = r[0], password = r[3] });
                api.Token = lr.token; AutoLogin.SaveToken(lr.token); user = lr.user; ShowMain(); await LoadData(); Flash("注册成功，已自动登录，欢迎你 " + (user != null ? user.nickname : "") + "～");
            }
            catch (Exception ex) { Flash("注册失败：" + ex.Message); try { if (authPanel != null) authPanel.Refresh(); } catch { } }
            finally { busy = false; }
        }
        void ForgotDialog()
        {
            var r = ShowForm("找回密码 · 岚桥", new[] { "邮箱", "邮箱验证码（点右侧发送）", "新密码（8–72 位）" }, new[] { emailBox != null ? emailBox.Text.Trim() : "", "", "" }, new[] { false, false, true }, "发送验证码",
                async vals => { if (vals[0] == "") return "请先填写邮箱"; try { await api.PostAsync<OkResp>("/api/auth/forgot-code", new { email = vals[0] }); return "找回验证码已发送到邮箱，请查收"; } catch (Exception ex) { return "发送失败：" + ex.Message; } });
            if (r == null) return;
            if (r[0] == "" || r[1] == "" || r[2] == "") { Flash("请把邮箱、验证码、新密码都填好"); return; }
            _ = DoReset(r);
        }
        async Task DoReset(string[] r)
        {
            busy = true;
            try
            {
                await api.PostAsync<Dictionary<string, object>>("/api/auth/reset-password", new { email = r[0], code = r[1], password = r[2] });
                if (passBox != null) passBox.Text = r[2]; if (emailBox != null) emailBox.Text = r[0];
                Flash("密码已重置，现在可以用新密码登录啦～"); try { if (authPanel != null) authPanel.Refresh(); } catch { }
            }
            catch (Exception ex) { Flash("重置失败：" + ex.Message); }
            finally { busy = false; }
        }

        // ---------- 隧道 / 映射 ----------
        void CreateTunnelDialog()
        {
            var r = ShowForm("新建隧道 · 岚桥", new[] { "隧道名称（≤30 字）" });
            if (r == null) return; if (r[0] == "") { Flash("隧道名称不能为空"); return; }
            _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/user/tunnels", new { name = r[0] }), "已创建隧道：" + r[0]);
        }
        void AddRuleDialog(Tun t)
        {
            var r = ShowForm("添加映射 · " + (t.name ?? ""), new[] { "类型（填 http / tcp / udp）", "HTTP 域名（仅 http 填，例如 nas.example.com）", "远程端口（tcp/udp 填，如 25566）", "本地 IP（默认 127.0.0.1）", "本地端口（如 5000 / 25565）", "备注名（选填）" }, new[] { "http", "", "", "127.0.0.1", "", "" });
            if (r == null) return;
            var typ = r[0].ToLowerInvariant(); if (typ != "http" && typ != "tcp" && typ != "udp") { Flash("类型只能填 http / tcp / udp"); return; }
            if (r[4] == "") { Flash("本地端口必填"); return; }
            if (typ == "http" && r[1] == "") { Flash("HTTP 映射需要填域名"); return; }
            if (typ != "http" && r[2] == "") { Flash("TCP/UDP 映射需要填远程端口"); return; }
            int lp, rp = 0; int.TryParse(r[4], out lp); if (typ != "http") int.TryParse(r[2], out rp);
            _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/user/tunnels/" + Uri.EscapeDataString(t.id) + "/rules", new { type = typ, name = r[5], local_ip = r[3] == "" ? "127.0.0.1" : r[3], local_port = lp, remote_port = rp, domain = r[1] }), "已添加映射");
        }
        async Task Act(Func<Task> call, string okMsg)
        {
            try { await call(); Flash(okMsg); await LoadData(); await LoadRooms(); }
            catch (Exception ex) { Flash("操作失败：" + ex.Message); }
        }
        void DeleteRuleDialog(Tun t, TunRule ru)
        {
            if (MessageBox.Show(this, "确定删除这条映射吗？\n" + RuleText(ru), "岚桥 LANQIAO", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _ = Act(() => api.DeleteAsync<Dictionary<string, object>>("/api/user/rules/" + Uri.EscapeDataString(ru.id ?? "")), "已删除映射");
        }
        void DeleteTunnelDialog(Tun t)
        {
            if (MessageBox.Show(this, "确定删除隧道「" + t.name + "」吗？其下所有映射也会一起删除。", "岚桥 LANQIAO", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            _ = Act(() => api.DeleteAsync<Dictionary<string, object>>("/api/user/tunnels/" + Uri.EscapeDataString(t.id ?? "")), "已删除隧道：" + t.name);
        }

        // ---------- 游戏房间 ----------
        void CreateRoomDialog()
        {
            var r = ShowForm("创建房间", new[] { "房间名称", "人数上限（2–16）" }, new[] { "岚桥小屋", "6" });
            if (r == null) return; if (r[0] == "") { Flash("房间名称不能为空"); return; }
            int mp = 6; int.TryParse(r[1], out mp); if (mp < 2) mp = 6; if (mp > 16) mp = 16;
            _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/rooms", new { name = r[0], game = "minecraft", max_players = mp }), "房间已创建");
        }
        void JoinRoomDialog()
        {
            var r = ShowForm("加入房间", new[] { "房间码（6 位）" });
            if (r == null) return; if (r[0] == "") { Flash("请输入房间码"); return; }
            _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/rooms/join", new { code = r[0] }), "已加入房间");
        }
        void LeaveRoom() { _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/rooms/leave", new { }), "已离开房间"); }
        void CloseRoom() { _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/rooms/close", new { }), "房间已关闭"); }

        // ---------- 好友 ----------
        void AddFriendDialog()
        {
            var r = ShowForm("添加好友", new[] { "对方的好友码 或 邮箱" }, new[] { "" });
            if (r == null) return; if (r[0] == "") { Flash("请输入好友码或邮箱"); return; }
            _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/friends/request", new { code = r[0] }), "好友申请已发送～");
        }
        void RespondFriend(string reqId, bool accept) { _ = Act(() => api.PostAsync<Dictionary<string, object>>("/api/friends/respond", new { request_id = reqId, accept = accept }), accept ? "已同意好友申请" : "已拒绝"); }
        void RemoveFriend(string id) { if (MessageBox.Show(this, "确定删除这位好友吗？", "岚桥 LANQIAO", MessageBoxButtons.YesNo) != DialogResult.Yes) return; _ = Act(() => api.DeleteAsync<Dictionary<string, object>>("/api/friends/" + Uri.EscapeDataString(id)), "已删除好友"); }

        // ---------- 个人资料 ----------
        async Task LoadProfile()
        {
            try
            {
                var r = await api.GetAsync<Dictionary<string, object>>("/api/user/profile");
                if (r != null)
                {
                    if (r.ContainsKey("bio")) profileBio = S(r, "bio");
                    if (r.ContainsKey("nickname") && user != null && S(r, "nickname") != "") user.nickname = S(r, "nickname");
                }
            }
            catch { }
            Invalidate();
        }
        void EditProfileDialog()
        {
            var r = ShowForm("编辑个人资料", new[] { "昵称（≤20 字）", "简介（≤100 字）" }, new[] { user != null ? user.nickname : "", profileBio });
            if (r == null) return;
            _ = Act(async () => { await api.PostAsync<Dictionary<string, object>>("/api/user/profile", new { nickname = r[0], bio = r[1] }); if (user != null) user.nickname = r[0]; profileBio = r[1]; }, "资料已保存");
        }

        // ---------- 搜索（本地列表） ----------
        void SearchMusicDialog()
        {
            var r = ShowForm("搜索歌曲 / 歌手", new[] { "关键词（如：周杰伦 / 晴天 / 夜曲）" });
            if (r == null || r[0] == "") return; _ = LoadMusicKw(r[0]);
        }
        void SearchBiliDialog()
        {
            var r = ShowForm("搜索 B 站视频", new[] { "关键词（如：猫 / 原神 / 编曲）" });
            if (r == null || r[0] == "") return; _ = LoadBiliSearch(r[0]);
        }
    }
}
