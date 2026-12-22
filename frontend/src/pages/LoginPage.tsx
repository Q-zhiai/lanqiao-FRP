import { ArrowRight, Eye, EyeOff, LockKeyhole, ShieldCheck, UserRound } from 'lucide-react';
import { useState, type FormEvent, type KeyboardEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { BrandMark, Button } from '../components/ui';
import { useAuth } from '../context/AuthContext';
import { errorMessage } from '../lib/api';

function LoginTopology() {
  return <svg className="login-topology" viewBox="0 0 720 420" fill="none" aria-hidden="true">
    <g className="topology-grid"><path d="M0 60H720M0 140H720M0 220H720M0 300H720M0 380H720M80 0V420M180 0V420M280 0V420M380 0V420M480 0V420M580 0V420M680 0V420" /></g>
    <g className="topology-orbits"><ellipse cx="370" cy="211" rx="240" ry="118" /><ellipse cx="370" cy="211" rx="180" ry="178" transform="rotate(-28 370 211)" /><path d="M54 310C174 310 158 104 304 104S440 324 664 324" /></g>
    <g className="topology-core"><circle cx="370" cy="211" r="57" /><circle cx="370" cy="211" r="42" /><path d="M345 226v-31h9v22h14v-22h9v31M387 195h12v31h-12" /></g>
    <g className="topology-satellites"><circle cx="155" cy="155" r="7" /><circle cx="550" cy="106" r="7" /><circle cx="588" cy="296" r="7" /><circle cx="220" cy="335" r="7" /></g>
    <g className="topology-signals"><circle cx="550" cy="106" r="15" /><circle cx="588" cy="296" r="15" /></g>
    <g className="topology-labels"><text x="123" y="133">NODE / 01</text><text x="522" y="80">NODE / 02</text><text x="560" y="328">NODE / 03</text><text x="338" y="296">FRPS CORE</text></g>
  </svg>;
}

export default function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [capsLock, setCapsLock] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const detectCaps = (event: KeyboardEvent<HTMLInputElement>) => setCapsLock(event.getModifierState('CapsLock'));
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!username.trim() || !password) { setError('请输入管理员账号和密码。'); return; }
    setSubmitting(true); setError('');
    try { await login(username.trim(), password); navigate('/', { replace: true }); }
    catch (reason) { setError(errorMessage(reason, '登录未完成，请检查凭据。')); }
    finally { setSubmitting(false); }
  };

  return <main className="login-page">
    <section className="login-brand-panel">
      <div className="login-brand-top"><BrandMark dark /><span>PRIVATE NETWORK INSTRUMENT</span></div>
      <LoginTopology />
      <div className="login-story">
        <div className="login-index">岚 / 桥<span>连接内外，而非制造边界</span></div>
        <h1>让内网，<br />有迹可循。</h1>
        <p>每一条隧道、每一次连接、每一字节流量，<br />都在同一张清晰的网络图谱里。</p>
        <div className="login-traits"><span><i />自托管</span><span><ShieldCheck />官方 frps 内核</span><span><LockKeyhole />单管理员</span></div>
      </div>
      <div className="login-brand-foot"><span>东方雾色 / 精密连接</span><span>LANQIAO ENGINE</span></div>
    </section>
    <section className="login-form-panel">
      <div className="login-mobile-brand"><BrandMark /><span>个人隧道控制台</span></div>
      <div className="login-form-wrap">
        <div className="login-form-heading"><span className="login-step">管理员入口</span><h2>欢迎回来</h2><p>登录后继续管理你的私有网络。</p></div>
        <form onSubmit={submit} noValidate>
          {error && <div className="form-alert" role="alert">{error}</div>}
          <div className="login-field"><label htmlFor="username">管理员账号</label><div className="input-with-icon"><UserRound /><input id="username" name="username" autoComplete="username" autoFocus value={username} onChange={(event) => setUsername(event.target.value)} placeholder="请输入账号" disabled={submitting} /></div></div>
          <div className="login-field"><label htmlFor="password">密码</label><div className="input-with-icon"><LockKeyhole /><input id="password" name="password" type={showPassword ? 'text' : 'password'} autoComplete="current-password" value={password} onChange={(event) => setPassword(event.target.value)} onKeyDown={detectCaps} onKeyUp={detectCaps} placeholder="请输入密码" disabled={submitting} /><button type="button" onClick={() => setShowPassword((value) => !value)} aria-label={showPassword ? '隐藏密码' : '显示密码'}>{showPassword ? <EyeOff /> : <Eye />}</button></div>{capsLock && <p className="caps-hint">大写锁定已开启</p>}</div>
          <Button className="login-submit" type="submit" loading={submitting} icon={ArrowRight}>进入控制台</Button>
        </form>
        <div className="login-security"><span /><p>凭据仅提交至你的岚桥服务。会话由 HttpOnly Cookie 保护，12 小时后自动失效。</p></div>
      </div>
      <footer className="login-form-foot"><span>没有公开注册入口</span><span>安全连接 · 私有部署</span></footer>
    </section>
  </main>;
}
