package play

import (
	"encoding/base64"
	"mime"
	"os"
	"strings"
	"testing"
)

func TestVerifyMailTemplate(t *testing.T) {
	dec := new(mime.WordDecoder)
	for _, purpose := range []string{"register", "login", "reset"} {
		raw := buildVerifyMIME(SMTPConfig{From: "no-reply@example.com", Host: "smtp.example.com"}, "someone@example.com", purpose, "123456")
		s := string(raw)
		for _, want := range []string{"multipart/related", "multipart/alternative", "text/plain; charset=UTF-8", "text/html; charset=UTF-8", "image/jpeg", "Content-ID: <lq-chibi@lanqiao>", "Subject: =?utf-8?", "From: =?utf-8?", "Content-Transfer-Encoding: base64"} {
			if !strings.Contains(s, want) {
				t.Fatalf("%s: missing %q", purpose, want)
			}
		}
		subject := ""
		for _, line := range strings.Split(s, "\r\n") {
			if strings.HasPrefix(line, "Subject: ") {
				d, err := dec.DecodeHeader(strings.TrimPrefix(line, "Subject: "))
				if err != nil {
					t.Fatalf("%s: subject decode: %v", purpose, err)
				}
				subject = d
			}
		}
		if !strings.Contains(subject, "岚桥") || !strings.Contains(subject, "验证码") {
			t.Fatalf("%s: bad subject %q", purpose, subject)
		}
		// 取出 HTML 部分解码检查
		marker := "Content-Type: text/html; charset=UTF-8\r\nContent-Transfer-Encoding: base64\r\n\r\n"
		idx := strings.Index(s, marker)
		if idx < 0 {
			t.Fatalf("%s: html part not found", purpose)
		}
		rest := s[idx+len(marker):]
		end := strings.Index(rest, "\r\n--")
		b64 := strings.ReplaceAll(rest[:end], "\r\n", "")
		htmlBytes, err := base64.StdEncoding.DecodeString(b64)
		if err != nil {
			t.Fatalf("%s: html base64: %v", purpose, err)
		}
		h := string(htmlBytes)
		for _, want := range []string{"123456", "cid:lq-chibi@lanqiao", "岚桥", "10 分钟", "play.example.com", "github.com/Q-zhiai/lanqiao-FRP"} {
			if !strings.Contains(h, want) {
				t.Fatalf("%s: html missing %q", purpose, want)
			}
		}
		for _, bad := range []string{"frp.example.com", "space.bilibili.com", "隧道面板", "B 站", "bilibili"} {
			if strings.Contains(h, bad) {
				t.Fatalf("%s: html should not contain %q", purpose, bad)
			}
		}
		if os.Getenv("LQ_MAIL_DUMP") != "" {
			_ = os.WriteFile(os.Getenv("LQ_MAIL_DUMP")+"-"+purpose+".html", htmlBytes, 0o644)
			_ = os.WriteFile(os.Getenv("LQ_MAIL_DUMP")+"-"+purpose+".eml", raw, 0o644)
		}
	}
}

func TestVerifyMailTextFallback(t *testing.T) {
	txt := verifyMailText("login", "654321")
	if !strings.Contains(txt, "654321") || !strings.Contains(txt, "10 分钟") || !strings.Contains(txt, "岚桥") {
		t.Fatalf("plain fallback missing pieces: %q", txt)
	}
	for _, bad := range []string{"http", "frp.example.com", "space.bilibili.com", "隧道面板", "B 站"} {
		if strings.Contains(txt, bad) {
			t.Fatalf("plain fallback should not contain %q: %q", bad, txt)
		}
	}
}
