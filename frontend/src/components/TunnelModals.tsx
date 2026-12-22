import { Download, KeyRound, ShieldAlert, TerminalSquare } from 'lucide-react';
import { useMemo, useState, type FormEvent } from 'react';
import { api, errorMessage, jsonBody } from '../lib/api';
import { installCommand } from '../lib/format';
import type { Settings, TunnelAccess, TunnelView } from '../types';
import { Button, CopyButton, Field, Modal } from './ui';

export function tunnelConfigPath(tunnel: Pick<TunnelView, 'id'>): string {
  return `/api/tunnels/${encodeURIComponent(tunnel.id)}/config`;
}

export function getInstallUrl(tunnel: Pick<TunnelView, 'id'> & Partial<TunnelAccess>): string | null {
  if (tunnel.install_url) return new URL(tunnel.install_url, window.location.origin).href;
  if (tunnel.agent_key) return `${window.location.origin}/api/agent/install.sh?id=${encodeURIComponent(tunnel.id)}&key=${encodeURIComponent(tunnel.agent_key)}`;
  return null;
}

export function TunnelAccessModal({ tunnel, settings, onClose }: { tunnel: TunnelView; settings: Settings | null; onClose: () => void }) {
  const url = getInstallUrl(tunnel);
  const command = useMemo(() => url ? installCommand(url, settings?.client.frpc_download_url) : '', [url, settings]);
  return <Modal wide title={`接入 ${tunnel.name}`} description="在这台服务器上以具备 sudo 权限的账号执行。一个主隧道对应一个 frpc 实例。" onClose={onClose} footer={<><a className="button button-secondary" href={tunnelConfigPath(tunnel)} download="frpc.toml"><Download /><span>下载 frpc.toml</span></a><Button onClick={onClose}>完成</Button></>}>
    {url ? <div className="access-content">
      <div className="secret-warning"><ShieldAlert /><div><strong>接入命令包含主隧道专属密钥</strong><p>请勿发送到群聊、提交到代码仓库或公开分享。轮换密钥后，旧命令立即失效。</p></div></div>
      <div className="access-step"><span>01</span><div><h3>复制并在服务器执行</h3><p>脚本安装 frpc 与同步器，保存映射后无需手动重启。</p></div></div>
      <div className="command-box"><TerminalSquare /><pre><code>{command}</code></pre><CopyButton value={command} label="复制接入命令" showText /></div>
      {tunnel.agent_key && <div className="key-line"><span>AGENT KEY</span><code>{tunnel.agent_key}</code><CopyButton value={tunnel.agent_key} label="复制主隧道密钥" /></div>}
      <div className="access-footnote">安装后即可关闭此弹窗。服务器每 20 秒检查配置哈希，变化时自动更新并重启 frpc。</div>
    </div> : <div className="access-revoked"><KeyRound /><h3>暂时无法生成接入命令</h3><p>请重新读取接入信息；若仍然失败，可轮换密钥后重试。</p></div>}
  </Modal>;
}

interface TunnelFormProps {
  tunnel: TunnelView | null;
  onClose: () => void;
  onCreated: (tunnel: TunnelView) => void;
  onEdited: (tunnel: TunnelView) => void;
}

export function TunnelFormModal({ tunnel, onClose, onCreated, onEdited }: TunnelFormProps) {
  const [name, setName] = useState(tunnel?.name || '');
  const [note, setNote] = useState(tunnel?.note || '');
  const [error, setError] = useState('');
  const [saving, setSaving] = useState(false);
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!name.trim()) { setError('请输入主隧道名称，例如「家里 NAS」。'); return; }
    setSaving(true); setError('');
    try {
      const result = await api<TunnelView>(tunnel ? `/api/tunnels/${tunnel.id}` : '/api/tunnels', {
        method: tunnel ? 'PATCH' : 'POST', ...jsonBody({ name: name.trim(), note: note.trim() }),
      });
      if (tunnel) onEdited(result); else onCreated(result);
    } catch (reason) { setError(errorMessage(reason, '主隧道保存失败，请检查输入。')); }
    finally { setSaving(false); }
  };
  return <Modal title={tunnel ? '修改主隧道信息' : '新建主隧道'} description={tunnel ? '更新便于识别的名称与备注。' : '一个主隧道对应一台服务器，创建后再添加 HTTP、TCP 或 UDP 映射。'} onClose={onClose} footer={<><Button variant="ghost" onClick={onClose} disabled={saving}>取消</Button><Button type="submit" form="tunnel-form" loading={saving}>{tunnel ? '保存修改' : '创建并获取接入命令'}</Button></>}>
    <form id="tunnel-form" className="modal-form" onSubmit={submit} noValidate>
      {error && <div className="form-alert" role="alert">{error}</div>}
      <Field label="主隧道名称" htmlFor="tunnel-name" required><input id="tunnel-name" autoFocus value={name} onChange={(event) => { setName(event.target.value); setError(''); }} maxLength={64} placeholder="例如：家里 NAS" /></Field>
      <Field label="备注" htmlFor="tunnel-note" hint="可选"><textarea id="tunnel-note" value={note} onChange={(event) => setNote(event.target.value)} rows={3} maxLength={200} placeholder="服务器位置、用途或其他识别信息" /></Field>
      {!tunnel && <div className="form-explainer"><KeyRound /><p>创建后会生成专属接入命令和 frpc.toml，并自动打开接入指引。之后添加的每条映射都会写入这一份配置。</p></div>}
    </form>
  </Modal>;
}
