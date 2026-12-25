import { Check, CircleAlert, Copy, Inbox, LoaderCircle, RefreshCw, X, type LucideIcon } from 'lucide-react';
import { useEffect, useId, useRef, useState, type ButtonHTMLAttributes, type HTMLAttributes, type ReactNode } from 'react';
import { createPortal } from 'react-dom';
import { copyText } from '../lib/format';
import { useToast } from '../context/ToastContext';

export function BrandMark({ compact = false, dark = false }: { compact?: boolean; dark?: boolean }) {
  return <div className={`brand-mark ${dark ? 'brand-mark-dark' : ''}`} aria-label="岚桥 LANQIAO">
    <svg className="brand-symbol nebula-logo" viewBox="0 0 120 120" aria-hidden="true">
      <defs><linearGradient id="nbLg" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stopColor="#FFD4E4" /><stop offset=".55" stopColor="#FFEEF5" /><stop offset="1" stopColor="#C9E6FF" /></linearGradient></defs>
      <circle cx="60" cy="60" r="54" fill="url(#nbLg)" stroke="#fff" strokeWidth="6" />
      <circle cx="60" cy="60" r="53" fill="none" stroke="#F7D3E3" strokeWidth="1.5" />
      <g fill="#fff" stroke="#7FB8E5" strokeWidth="2.4" strokeLinejoin="round"><path d="M37 42 C32 24 38 14 45 18 C52 22 52 34 49 44Z" /><path d="M71 44 C68 34 68 22 75 18 C82 14 88 24 83 42Z" /></g>
      <path d="M39.5 40 C36.5 27 41 21 44.5 24 C47.5 27 47.5 34 46.5 41Z" fill="#FFB8D0" /><path d="M73.5 41 C72.5 34 72.5 27 75.5 24 C79 21 83.5 27 80.5 40Z" fill="#FFB8D0" />
      <path d="M22 87 C36 65 84 65 98 87 L98 93 C84 73 36 73 22 93Z" fill="#8AC5EE" stroke="#4A8DCB" strokeWidth="2.2" />
      <path d="M34 76 C21 76 21 62 32 60 C30 47 46 43 52 54 C60 43 77 49 75 62 C89 62 87 78 74 78Z" fill="#fff" stroke="#7FB8E5" strokeWidth="2.6" strokeLinejoin="round" />
      <circle cx="47" cy="67" r="2.2" fill="#4A3B55" /><circle cx="61" cy="66.5" r="2.2" fill="#4A3B55" /><ellipse cx="40.5" cy="72" rx="3.2" ry="1.9" fill="#FFAFC9" /><ellipse cx="67.5" cy="71.5" rx="3.2" ry="1.9" fill="#FFAFC9" />
      <path d="M51 71.2 Q54 74 57 71.2" fill="none" stroke="#4A3B55" strokeWidth="1.6" strokeLinecap="round" />
      <path d="M91 24 L94 31 L101 34 L94 37 L91 44 L88 37 L81 34 L88 31Z" fill="#F7C97A" stroke="#fff" strokeWidth="2" strokeLinejoin="round" />
    </svg>
    {!compact && <div className="brand-word"><strong>岚桥</strong><span>星云控制台 · ADMIN</span></div>}
  </div>;
}

interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: 'primary' | 'secondary' | 'ghost' | 'danger' | 'lime';
  size?: 'small' | 'normal';
  icon?: LucideIcon;
  loading?: boolean;
}

export function Button({ variant = 'primary', size = 'normal', icon: Icon, loading, children, className = '', disabled, ...props }: ButtonProps) {
  return <button className={`button button-${variant} button-${size} ${className}`} disabled={disabled || loading} {...props}>
    {loading ? <LoaderCircle className="spin" /> : Icon ? <Icon /> : null}<span>{children}</span>
  </button>;
}

interface IconButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> { icon: LucideIcon; label: string; size?: 'small' | 'normal' }
export function IconButton({ icon: Icon, label, size = 'normal', className = '', ...props }: IconButtonProps) {
  return <button className={`icon-button icon-button-${size} ${className}`} aria-label={label} title={label} {...props}><Icon /></button>;
}

export function StatusDot({ status, pulse = false }: { status: string; pulse?: boolean }) {
  return <span className={`status-dot status-${status} ${status === 'online' && pulse ? 'is-pulsing' : ''}`} aria-hidden="true" />;
}

const statusLabels: Record<string, string> = { online: '在线', offline: '离线', unknown: '未知', disabled: '已停用', pending: '等待连接' };
export function StatusBadge({ status, label }: { status: string; label?: string }) {
  return <span className={`status-badge status-badge-${status}`}><StatusDot status={status} pulse />{label || statusLabels[status] || status}</span>;
}

export function PageHeader({ eyebrow, title, description, actions }: { eyebrow?: string; title: string; description?: string; actions?: ReactNode }) {
  return <header className="page-header"><div>{eyebrow && <div className="page-eyebrow">{eyebrow}</div>}<h1>{title}</h1>{description && <p>{description}</p>}</div>{actions && <div className="page-actions">{actions}</div>}</header>;
}

export function Panel({ children, className = '', ...props }: HTMLAttributes<HTMLElement>) {
  return <section className={`panel ${className}`} {...props}>{children}</section>;
}

export function PanelHeader({ title, meta, action }: { title: string; meta?: ReactNode; action?: ReactNode }) {
  return <div className="panel-header"><div><h2>{title}</h2>{meta && <div className="panel-meta">{meta}</div>}</div>{action}</div>;
}

export function Skeleton({ className = '' }: { className?: string }) { return <div className={`skeleton ${className}`} aria-hidden="true" />; }
export function LoadingBlock({ rows = 4 }: { rows?: number }) {
  return <div className="loading-block" role="status" aria-label="正在载入数据"><Skeleton className="skeleton-heading" />{Array.from({ length: rows }, (_, index) => <Skeleton className="skeleton-row" key={index} />)}</div>;
}

export function ErrorState({ error, retry, compact = false }: { error: unknown; retry: () => void; compact?: boolean }) {
  const message = error instanceof Error ? error.message : '数据暂时无法载入，请重试。';
  return <div className={`state-view error-state ${compact ? 'state-compact' : ''}`} role="alert">
    <span className="state-icon"><CircleAlert /></span><div><h3>连接没有完成</h3><p>{message}</p></div>
    <Button variant="secondary" size="small" icon={RefreshCw} onClick={retry}>重新加载</Button>
  </div>;
}

export function EmptyState({ icon: Icon = Inbox, title, description, action, compact = false }: { icon?: LucideIcon; title: string; description: string; action?: ReactNode; compact?: boolean }) {
  return <div className={`state-view empty-state ${compact ? 'state-compact' : ''}`}>
    <span className="state-icon"><Icon /></span><div><h3>{title}</h3><p>{description}</p></div>{action}
  </div>;
}

export function Field({ label, htmlFor, hint, error, required, children }: { label: string; htmlFor: string; hint?: ReactNode; error?: string; required?: boolean; children: ReactNode }) {
  return <div className={`field ${error ? 'field-has-error' : ''}`}>
    <div className="field-label-row"><label htmlFor={htmlFor}>{label}{required && <span> *</span>}</label>{hint && <span className="field-hint">{hint}</span>}</div>
    {children}{error && <p className="field-error" role="alert">{error}</p>}
  </div>;
}

export function CopyButton({ value, label = '复制', showText = false, className = '' }: { value: string; label?: string; showText?: boolean; className?: string }) {
  const { show } = useToast();
  const [copied, setCopied] = useState(false);
  const copy = async () => {
    try {
      await copyText(value); setCopied(true); show('已复制到剪贴板', 'success');
      window.setTimeout(() => setCopied(false), 1800);
    } catch (error) { show(error instanceof Error ? error.message : '复制失败，请手动复制。', 'error'); }
  };
  return showText ? <Button type="button" variant="secondary" size="small" icon={copied ? Check : Copy} onClick={copy} className={className}>{copied ? '已复制' : label}</Button>
    : <IconButton type="button" icon={copied ? Check : Copy} label={copied ? '已复制' : label} onClick={copy} size="small" className={`${copied ? 'is-copied' : ''} ${className}`} />;
}

export function Toggle({ checked, onChange, label, disabled = false }: { checked: boolean; onChange: (value: boolean) => void; label: string; disabled?: boolean }) {
  return <button type="button" role="switch" aria-checked={checked} aria-label={label} className={`toggle ${checked ? 'is-on' : ''}`} onClick={() => onChange(!checked)} disabled={disabled}><span /></button>;
}

function useDialogBehavior(onClose: () => void) {
  const ref = useRef<HTMLDivElement>(null);
  const closeRef = useRef(onClose);
  closeRef.current = onClose;
  useEffect(() => {
    const previousFocus = document.activeElement as HTMLElement | null;
    const previousOverflow = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    document.body.dataset.dialogs = String(Number(document.body.dataset.dialogs || 0) + 1);
    const dialog = ref.current;
    const focusable = dialog?.querySelector<HTMLElement>('input, select, textarea, button, [href], [tabindex]:not([tabindex="-1"])');
    (focusable || dialog)?.focus();
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') { event.preventDefault(); closeRef.current(); return; }
      if (event.key !== 'Tab' || !dialog) return;
      const nodes = Array.from(dialog.querySelectorAll<HTMLElement>('input:not([disabled]), select:not([disabled]), textarea:not([disabled]), button:not([disabled]), [href], [tabindex]:not([tabindex="-1"])')).filter((element) => element.offsetParent !== null);
      if (!nodes.length) return;
      const first = nodes[0]; const last = nodes[nodes.length - 1];
      if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); }
      else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); }
    };
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.body.style.overflow = previousOverflow;
      const remaining = Number(document.body.dataset.dialogs || 1) - 1;
      if (remaining > 0) document.body.dataset.dialogs = String(remaining); else delete document.body.dataset.dialogs;
      document.removeEventListener('keydown', onKeyDown); previousFocus?.focus();
    };
  }, []);
  return ref;
}

interface DialogProps { title: string; description?: string; children: ReactNode; onClose: () => void; footer?: ReactNode; wide?: boolean }

export function Modal({ title, description, children, onClose, footer, wide }: DialogProps) {
  const ref = useDialogBehavior(onClose); const titleId = useId();
  return createPortal(<div className="overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}>
    <div className={`modal ${wide ? 'modal-wide' : ''}`} role="dialog" aria-modal="true" aria-labelledby={titleId} ref={ref} tabIndex={-1}>
      <div className="dialog-header"><div><h2 id={titleId}>{title}</h2>{description && <p>{description}</p>}</div><IconButton icon={X} label="关闭弹窗" onClick={onClose} /></div>
      <div className="dialog-body">{children}</div>{footer && <div className="dialog-footer">{footer}</div>}
    </div>
  </div>, document.body);
}

export function Drawer({ title, description, children, onClose, footer }: DialogProps) {
  const ref = useDialogBehavior(onClose); const titleId = useId();
  return createPortal(<div className="overlay drawer-overlay" onMouseDown={(event) => { if (event.target === event.currentTarget) onClose(); }}>
    <div className="drawer" role="dialog" aria-modal="true" aria-labelledby={titleId} ref={ref} tabIndex={-1}>
      <div className="dialog-header"><div><div className="drawer-kicker">隧道配置</div><h2 id={titleId}>{title}</h2>{description && <p>{description}</p>}</div><IconButton icon={X} label="关闭抽屉" onClick={onClose} /></div>
      <div className="dialog-body">{children}</div>{footer && <div className="dialog-footer">{footer}</div>}
    </div>
  </div>, document.body);
}

export function ConfirmDialog({ title, description, confirmLabel = '确认删除', tone = 'danger', loading, onConfirm, onClose, children }: {
  title: string; description: string; confirmLabel?: string; tone?: 'danger' | 'primary'; loading?: boolean;
  onConfirm: () => void; onClose: () => void; children?: ReactNode;
}) {
  return <Modal title={title} description={description} onClose={onClose} footer={<><Button variant="ghost" onClick={onClose} disabled={loading}>取消</Button><Button variant={tone} onClick={onConfirm} loading={loading}>{confirmLabel}</Button></>}>
    {children || <div className="confirm-note"><CircleAlert /><p>此操作会立即生效，请确认你已经了解影响。</p></div>}
  </Modal>;
}

export function TextLink({ children, onClick }: { children: ReactNode; onClick: () => void }) {
  return <button className="text-link" type="button" onClick={onClick}>{children}<span aria-hidden="true">→</span></button>;
}
