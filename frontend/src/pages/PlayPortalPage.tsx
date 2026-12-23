import { Download, ExternalLink } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { PageHeader, Panel, PanelHeader } from '../components/ui';

const PLAY = 'https://play.fmjj.top';

interface UpdateInfo { version: string; size: number; sha256?: string; notes?: string; url?: string }

const fmtSize = (n: number) => {
  const v = Number(n || 0);
  if (v >= 1048576) return (v / 1048576).toFixed(1) + ' MB';
  if (v >= 1024) return (v / 1024).toFixed(1) + ' KB';
  return v + ' B';
};

/** 统一平台里的「玩家门户」：下载客户端 + 联机教程 + 入口（FRP 仍在 隧道/动态 里）。 */
export default function PlayPortalPage() {
  const [upd, setUpd] = useState<UpdateInfo | null>(null);
  const [ok, setOk] = useState<boolean | null>(null);
  const [exeSize, setExeSize] = useState<number | null>(null);

  useEffect(() => {
    let stop = false;
    (async () => {
      try {
        const r = await fetch(PLAY + '/api/client/update/latest', { cache: 'no-store' });
        const j = await r.json();
        if (!stop) setUpd(j && j.update ? j.update : null);
      } catch { /* ignore */ }
    })();
    (async () => {
      try {
        const r = await fetch(PLAY + '/api/health', { cache: 'no-store' });
        const j = await r.json();
        if (!stop) setOk(Boolean(j && j.ok && j.service === 'lanqiao-play'));
      } catch { if (!stop) setOk(false); }
    })();
    (async () => {
      try {
        const r = await fetch(PLAY + '/download', { method: 'HEAD', cache: 'no-store' });
        const n = Number(r.headers.get('content-length') || 0);
        if (!stop && n > 0) setExeSize(n);
      } catch { /* ignore */ }
    })();
    return () => { stop = true; };
  }, []);

  return <div className="page playportal-page">
    <PageHeader eyebrow="游戏联机 · LANQIAO PLAY" title="玩家门户" description="邀请朋友玩《我的世界》：下载客户端、用 6 位房间码联机。内网穿透（FRP 映射）仍在「隧道 / 动态」里管理，左边导航按功能分开。"
      actions={<a className="button button-primary" href={PLAY + '/download'}><Download size={14} /> 下载 Windows 客户端</a>} />

    <div className="playadmin-stats">
      <div><span>最新客户端</span><strong>{upd ? upd.version : '—'}</strong></div>
      <div><span>客户端大小</span><strong>{exeSize ? fmtSize(exeSize) : upd ? fmtSize(upd.size) : '—'}</strong></div>
      <div><span>联机服务端</span><strong style={{ color: ok === false ? '#c0392b' : undefined }}>{ok === null ? '检测中…' : ok ? '运行中' : '不可达'}</strong></div>
    </div>

    <div className="playportal-grid">
      <Panel>
        <PanelHeader title="怎么联机《我的世界》" meta="Minecraft Java 版 · 房主开中转，好友直接连接" />
        <ol className="playportal-steps">
          <li><b>装客户端 &amp; 注册：</b>下载 <code>LanqiaoPlay.exe</code>（单文件，双击即用）→ 用邮箱注册并登录（首次收邮箱验证码）→ 记下自己的<b>好友码</b>。</li>
          <li><b>加好友 / 建房：</b>用好友码或邮箱互加好友；房主在客户端「联机房间」→ 创建房间 → 拿到 <b>6 位房间码</b> 发给朋友。</li>
          <li><b>开中转，进游戏：</b>房主在 Minecraft 里「对局域网开放」或开专用服（25565）→ 客户端填端口 → <b>开启中转</b>；好友输房间码加入 → <b>连接房间</b> → 复制 <code>127.0.0.1:端口</code> → Minecraft「多人游戏 → 直接连接」粘贴进服。</li>
        </ol>
        <p className="muted" style={{ marginTop: 10 }}>说明：客户端只用于游戏联机；你自己的内网服务（NAS、SSH、网站…）要用 FRP 映射，请到左侧 <Link to="/tunnels">隧道</Link> 里配置端口映射。</p>
      </Panel>

      <Panel>
        <PanelHeader title="快速入口" meta="平台入口统一在 frp.fmjj.top；联机服务/下载走 play.fmjj.top" />
        <div className="playportal-links">
          <a className="playportal-link" href={PLAY + '/download'}><span><b>下载 Windows 客户端 {upd ? upd.version : ''}</b><span>单文件 exe，默认连本平台联机服务</span></span><Download size={15} /></a>
          <Link className="playportal-link" to="/play-admin"><span><b>联机管理</b><span>用户 / 用量 / 房间 / 封禁 / 客户端更新推送</span></span><ExternalLink size={15} /></Link>
          <a className="playportal-link" href={PLAY + '/api/health'} target="_blank" rel="noreferrer"><span><b>联机服务状态</b><span>play.fmjj.top/api/health</span></span><ExternalLink size={15} /></a>
          <Link className="playportal-link" to="/tunnels"><span><b>FRP 隧道 / 端口映射</b><span>内网穿透：HTTP / TCP / UDP 映射（管理端功能）</span></span><ExternalLink size={15} /></Link>
        </div>
      </Panel>
    </div>
  </div>;
}
