package play

import (
	"bytes"
	_ "embed"
	"encoding/base64"
	"fmt"
	"html"
	"mime"
	"strings"
	"time"
)

// 岚桥手账风 HTML 验证码邮件（二次元风格）。
// 看板娘以 CID 内嵌图片发送（37KB），不依赖外网图片，邮箱客户端里也能显示。

//go:embed userweb/assets/anime-chibi.jpg
var mailChibiJPG []byte

const mailChibiCID = "lq-chibi@lanqiao"

type verifyMail struct {
	Subject  string
	Preheader string
	Greeting string
	Lead     string
	Tip      string
	Foot     string
}

// verifyMailParts 按用途返回文案（register = 注册，login = 验证码登录，reset = 重置密码）。
func verifyMailParts(purpose, code string) verifyMail {
	var m verifyMail
	switch purpose {
	case "register":
		m.Subject = "🌸 岚桥联机 · 注册验证码"
		m.Preheader = "你的岚桥联机注册验证码是 " + code + "，10 分钟内有效～"
		m.Greeting = "欢迎来到岚桥～ 新朋友你好呀！"
		m.Lead = "你正在注册 <b style=\"color:#075E43;\">岚桥联机</b> 账号，输入下面这 6 位数字就能完成注册啦："
		m.Tip = "完成注册后，就能拥有自己的手账工作台：FRP 隧道、游戏房间、摸鱼电台、B 站都在等你～"
		m.Foot = "注册时填写这个验证码即可。"
	case "reset":
		m.Subject = "🌸 岚桥联机 · 重置密码验证码"
		m.Preheader = "你的岚桥联机重置密码验证码是 " + code + "，10 分钟内有效～"
		m.Greeting = "有新的开始～ 别担心呀！"
		m.Lead = "你正在重置 <b style=\"color:#075E43;\">岚桥联机</b> 的登录密码，这是本次重置的专属验证码："
		m.Tip = "重置成功后旧密码会失效，记得把新密码收进小本本里，别弄丢啦～"
		m.Foot = "在「忘记密码」页面填写这个验证码和新密码即可。"
	default: // login
		m.Subject = "🌸 岚桥联机 · 登录验证码"
		m.Preheader = "你的岚桥联机登录验证码是 " + code + "，10 分钟内有效～"
		m.Greeting = "欢迎回来～ 好久不见呀！"
		m.Lead = "你正在用邮箱验证码登录 <b style=\"color:#075E43;\">岚桥联机</b>，这是本次登录的专属验证码："
		m.Tip = "登录后就能进入你的手账工作台啦，今天也要元气满满哦～"
		m.Foot = "在「用邮箱验证码登录」页面填写这个验证码即可。"
	}
	return m
}

// verifyMailText 纯文本版本（不支持 HTML 的客户端回退用）。
func verifyMailText(purpose, code string) string {
	m := verifyMailParts(purpose, code)
	var b strings.Builder
	b.WriteString("岚桥 LANQIAO · 手账小站\n\n")
	b.WriteString(m.Greeting + "\n")
	b.WriteString(m.Lead + "\n\n")
	b.WriteString("  【 验证码 】  " + code + "\n\n")
	b.WriteString("⏰ 10 分钟内有效，只能使用一次。\n")
	b.WriteString(m.Foot + "\n")
	b.WriteString("如果这不是你本人操作，请忽略这封邮件～\n\n")
	b.WriteString("—— 岚桥 LANQIAO · FRP 内网穿透 × Minecraft 联机\n")
	b.WriteString("用户中心：https://play.fmjj.top\n隧道面板：https://frp.fmjj.top\nGitHub：https://github.com/Q-zhiai/lanqiao-FRP\n")
	b.WriteString("B 站：https://space.bilibili.com/1819596639\n")
	return b.String()
}

// verifyMailHTML 二次元手账风 HTML 版本。
func verifyMailHTML(purpose, code string) string {
	m := verifyMailParts(purpose, code)
	e := html.EscapeString
	font := "'PingFang SC','Microsoft YaHei','Hiragino Sans GB',sans-serif"
	codeSpaced := code // 用 letter-spacing 拉开数字
	htmlDoc := `<!doctype html>
<html lang="zh-CN"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>` + e(m.Subject) + `</title></head>
<body style="margin:0;padding:0;background-color:#FFF3F8;">
<div style="display:none;font-size:1px;color:#FFF3F8;line-height:1px;max-height:0;max-width:0;opacity:0;overflow:hidden;">` + e(m.Preheader) + `</div>
<table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:#FFF3F8;padding:26px 10px;">
<tr><td align="center">
  <table role="presentation" width="600" cellpadding="0" cellspacing="0" border="0" style="width:100%;max-width:600px;background-color:#FFFDF7;border:2px dashed #FFB6D1;border-radius:24px;font-family:` + font + `;">
    <tr><td style="padding:12px 30px 0 30px;font-size:0;line-height:0;">
      <div style="height:14px;background-color:#FFB6D1;border-radius:4px;background-image:repeating-linear-gradient(45deg,#FFB6D1 0,#FFB6D1 7px,#FFFFFF 7px,#FFFFFF 14px);">&nbsp;</div>
    </td></tr>
    <tr><td style="padding:18px 30px 4px 30px;">
      <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"><tr>
        <td valign="middle" style="width:56px;">
          <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr><td width="44" height="44" align="center" valign="middle" style="width:44px;height:44px;border-radius:22px;background-color:#2FD39A;background-image:linear-gradient(135deg,#4FE2B4,#18B983);color:#FFFFFF;font-size:21px;font-weight:800;font-family:` + font + `;">岚</td></tr></table>
        </td>
        <td valign="middle" style="padding-left:10px;">
          <div style="font-size:21px;font-weight:800;color:#0B7A56;letter-spacing:2px;line-height:1.25;">岚桥 <span style="font-family:Georgia,'Times New Roman',serif;letter-spacing:3px;">LANQIAO</span></div>
          <div style="font-size:11px;color:#67857A;letter-spacing:2px;margin-top:3px;">用户中心 · 手账小站</div>
        </td>
        <td valign="middle" align="right" style="font-size:11px;color:#FF76A8;font-weight:700;">好朋友的服务器 ♪</td>
      </tr></table>
    </td></tr>
    <tr><td style="padding:16px 30px 0 30px;">
      <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0"><tr>
        <td valign="top" width="126" style="width:126px;">
          <table role="presentation" cellpadding="0" cellspacing="0" border="0" style="background-color:#FFFFFF;border:1px solid #FFE3EF;border-radius:10px;">
            <tr><td align="center" style="padding:6px 6px 0 6px;"><img src="cid:` + mailChibiCID + `" width="96" alt="岚桥看板娘" style="display:block;width:96px;max-width:96px;height:auto;border-radius:5px;border:0;" /></td></tr>
            <tr><td align="center" style="padding:5px 4px 9px 4px;font-size:10px;color:#67857A;letter-spacing:.5px;">今日も元気 ♪</td></tr>
          </table>
        </td>
        <td valign="middle" style="padding-left:16px;">
          <div style="display:inline-block;background-color:#FFE9F2;border:1px solid #FFB6D1;border-radius:16px;padding:9px 14px;color:#B84A7A;font-size:14px;font-weight:700;line-height:1.5;">` + e(m.Greeting) + `</div>
          <div style="font-size:13px;color:#3F5F54;margin-top:11px;line-height:1.85;">` + m.Lead + `</div>
        </td>
      </tr></table>
    </td></tr>
    <tr><td style="padding:18px 30px 0 30px;">
      <table role="presentation" width="100%" cellpadding="0" cellspacing="0" border="0" style="background-color:#EAFBF3;border:2px dashed #2FD39A;border-radius:18px;">
        <tr><td align="center" style="padding:16px 10px 12px 10px;">
          <div style="font-size:11px;color:#0B7A56;letter-spacing:3px;font-weight:700;">VERIFICATION CODE · 验证码</div>
          <div style="font-family:'Courier New',Consolas,'Liberation Mono',monospace;font-size:42px;line-height:54px;font-weight:800;letter-spacing:11px;color:#075E43;padding:4px 0 0 11px;">` + codeSpaced + `</div>
        </td></tr>
      </table>
    </td></tr>
    <tr><td align="center" style="padding:14px 30px 0 30px;">
      <span style="display:inline-block;background-color:#FFF6DD;border:1px solid #FFCF66;color:#8A6A1F;border-radius:999px;padding:5px 14px;font-size:12px;font-weight:700;line-height:1.6;">⏰ 10 分钟内有效 · 只能使用一次哦</span>
    </td></tr>
    <tr><td style="padding:18px 30px 0 30px;">
      <div style="border-top:1px dashed #F3CF85;padding-top:13px;font-size:12px;color:#3F5F54;line-height:1.85;">
        ✨ ` + m.Tip + `<br/>` + m.Foot + `<br/><span style="color:#67857A;">如果这不是你本人操作，请直接忽略这封邮件～ 你的账号很安全 ♡</span>
      </div>
    </td></tr>
    <tr><td align="center" style="padding:14px 30px 10px 30px;">
      <a href="https://play.fmjj.top" style="color:#0B7A56;font-weight:700;text-decoration:none;font-size:12px;">🏠 用户中心</a>
      <span style="color:#C6D4CE;">&nbsp;·&nbsp;</span>
      <a href="https://frp.fmjj.top" style="color:#0B7A56;font-weight:700;text-decoration:none;font-size:12px;">🛠️ 隧道面板</a>
      <span style="color:#C6D4CE;">&nbsp;·&nbsp;</span>
      <a href="https://github.com/Q-zhiai/lanqiao-FRP" style="color:#0B7A56;font-weight:700;text-decoration:none;font-size:12px;">🐙 GitHub</a>
      <span style="color:#C6D4CE;">&nbsp;·&nbsp;</span>
      <a href="https://space.bilibili.com/1819596639" style="color:#0B7A56;font-weight:700;text-decoration:none;font-size:12px;">📺 B 站</a>
    </td></tr>
    <tr><td align="center" style="padding:0 30px 20px 30px;">
      <div style="font-size:11px;color:#9FB2AA;letter-spacing:1px;line-height:1.7;">岚桥 LANQIAO · FRP 内网穿透 × Minecraft 联机 · 与你同行 ♪</div>
    </td></tr>
  </table>
  <div style="font-family:` + font + `;font-size:11px;color:#B0BFB8;margin-top:14px;line-height:1.7;">本邮件由系统自动发送，请勿直接回复～</div>
</td></tr>
</table>
</body></html>`
	return htmlDoc
}

// wrap76 把 base64 字符串按 76 字符一行折行（RFC 2045 要求，CRLF 结尾）。
func wrap76(s string) string {
	var b strings.Builder
	for len(s) > 0 {
		n := 76
		if len(s) < n {
			n = len(s)
		}
		b.WriteString(s[:n])
		b.WriteString("\r\n")
		s = s[n:]
	}
	return b.String()
}

func b64Part(b []byte) string { return wrap76(base64.StdEncoding.EncodeToString(b)) }

// buildVerifyMIME 生成 multipart/related { multipart/alternative { text/plain, text/html }, 内嵌看板娘图片 }。
func buildVerifyMIME(c SMTPConfig, to, purpose, code string) []byte {
	fromAddr := c.From
	if i := strings.LastIndexByte(fromAddr, '<'); i >= 0 {
		fromAddr = strings.TrimSuffix(strings.TrimSpace(fromAddr[i+1:]), ">")
	}
	m := verifyMailParts(purpose, code)
	fromName := mime.BEncoding.Encode("utf-8", "岚桥 LANQIAO")
	rel := "lq-rel-" + randHex(10)
	alt := "lq-alt-" + randHex(10)
	var b bytes.Buffer
	b.WriteString("From: " + fromName + " <" + fromAddr + ">\r\n")
	b.WriteString("To: <" + to + ">\r\n")
	b.WriteString("Subject: " + mime.QEncoding.Encode("utf-8", m.Subject) + "\r\n")
	b.WriteString("Date: " + time.Now().Format(time.RFC1123Z) + "\r\n")
	b.WriteString("Message-ID: <" + randHex(14) + "@fmjj.top>\r\n")
	b.WriteString("MIME-Version: 1.0\r\n")
	b.WriteString("Content-Type: multipart/related; type=\"multipart/alternative\"; boundary=\"" + rel + "\"\r\n")
	b.WriteString("\r\n--" + rel + "\r\n")
	b.WriteString("Content-Type: multipart/alternative; boundary=\"" + alt + "\"\r\n\r\n")
	b.WriteString("--" + alt + "\r\n")
	b.WriteString("Content-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: base64\r\n\r\n")
	b.WriteString(b64Part([]byte(verifyMailText(purpose, code))))
	b.WriteString("\r\n--" + alt + "\r\n")
	b.WriteString("Content-Type: text/html; charset=UTF-8\r\nContent-Transfer-Encoding: base64\r\n\r\n")
	b.WriteString(b64Part([]byte(verifyMailHTML(purpose, code))))
	b.WriteString("\r\n--" + alt + "--\r\n\r\n--" + rel + "\r\n")
	b.WriteString("Content-Type: image/jpeg; name=\"lanqiao-chibi.jpg\"\r\nContent-Transfer-Encoding: base64\r\nContent-ID: <" + mailChibiCID + ">\r\nContent-Disposition: inline; filename=\"lanqiao-chibi.jpg\"\r\n\r\n")
	b.WriteString(b64Part(mailChibiJPG))
	b.WriteString("\r\n--" + rel + "--\r\n")
	return b.Bytes()
}

// sendVerify 发送手账风 HTML 验证码邮件（purpose: register / login / reset）。
func (c SMTPConfig) sendVerify(to, purpose, code string) error {
	if !c.Enabled() {
		return fmt.Errorf("smtp not configured")
	}
	return c.sendRaw(to, buildVerifyMIME(c, to, purpose, code))
}
