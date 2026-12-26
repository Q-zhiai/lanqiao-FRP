import { ArrowRight, Eye, EyeOff, LockKeyhole, ShieldCheck, UserRound } from 'lucide-react';
import { useEffect, useState, type FormEvent, type KeyboardEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { BrandMark } from '../components/ui';
import { useAuth } from '../context/AuthContext';
import { errorMessage } from '../lib/api';
import { ADMIN_THEME_STYLE_ID, applyAdminTheme } from '../lib/studioTheme';

/** 管理端登录 · 星云控制台（D 稿：粉蓝云朵 1A + 华丽动态 2A） */
export default function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [capsLock, setCapsLock] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [site, setSite] = useState<any>(null);
  useEffect(() => {
    let alive = true;
    // 先套一份默认主题，避免接口返回前按钮/徽章沿用固定的旧配色；接口返回后再按 site.theme 覆盖
    if (!document.getElementById(ADMIN_THEME_STYLE_ID)) applyAdminTheme(undefined);
    fetch('/api/studio/public/admin', { credentials: 'omit', cache: 'no-store' })
      .then((r) => (r.ok ? r.json() : null))
      .then((c) => { if (!alive || !c || typeof c !== 'object') return; applyAdminTheme(c.theme); setSite(c); })
      .catch(() => undefined);
    return () => { alive = false; };
  }, []);
  const brand = site?.brand || {};
  const loginCfg = site?.login || {};
  const nodes: string[] = String(loginCfg.broadcastNodes || '上海 · 12ms,广州 · 28ms,成都 · 46ms').split(/[,，]/).map((x) => x.trim()).filter(Boolean);
  const tipLines: string[] = String(loginCfg.tip || '节点 3/3 在线 · 一切正常\n记得 23:00 备份配置文件 ♪').split('\n');

  const detectCaps = (event: KeyboardEvent<HTMLInputElement>) => setCapsLock(event.getModifierState('CapsLock'));
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!username.trim() || !password) { setError('请输入管理员账号和密码。'); return; }
    setSubmitting(true); setError('');
    try { await login(username.trim(), password); navigate('/', { replace: true }); }
    catch (reason) { setError(errorMessage(reason, '登录未完成，请检查凭据。')); }
    finally { setSubmitting(false); }
  };

  return <main className="lg-root">
    <div className="lg-bg" aria-hidden="true">
      <i className="lg-g g1" /><i className="lg-g g2" /><i className="lg-g g3" />
      <div className="lg-dots" />
      <div className="lg-hero" />
      <span className="lg-cloud c1" /><span className="lg-cloud c2" /><span className="lg-cloud c3" />
      <span className="lg-straw s1" /><span className="lg-straw s2" />
      <span className="lg-bow b1">❀</span><span className="lg-bow b2">✦</span>
      <span className="lg-spark" style={{ left: '29%', top: '15%' }}>✦</span>
      <span className="lg-spark pink" style={{ left: '62%', top: '19%' }}>✧</span>
      <span className="lg-spark blue" style={{ left: '25%', top: '50%' }}>✦</span>
      <span className="lg-spark pink" style={{ left: '33%', bottom: '13%' }}>♡</span>
      <span className="lg-bubble" style={{ left: '28%', top: '34%', width: 28, height: 28 }} />
      <span className="lg-bubble" style={{ left: '60%', top: '27%', width: 20, height: 20 }} />
      <span className="lg-bubble" style={{ left: '30%', bottom: '7%', width: 32, height: 32 }} />
      <span className="lg-petal" style={{ left: '27%', top: '8%' }} /><span className="lg-petal" style={{ left: '58%', top: '40%' }} /><span className="lg-petal" style={{ left: '14%', top: '62%' }} />
      <svg className="lg-wave" viewBox="0 0 1440 150" preserveAspectRatio="none"><path d="M0 74 Q90 38 180 74 T360 74 T540 74 T720 74 T900 74 T1080 74 T1260 74 T1440 74 V150 H0Z" fill="#FFE3EF" opacity=".72" /><path d="M0 104 Q100 66 200 104 T400 104 T600 104 T800 104 T1000 104 T1200 104 T1440 104 V150 H0Z" fill="#E3F2FF" opacity=".92" /></svg>
    </div>

    <section className="lg-left">
      <div className="lg-logo"><BrandMark compact /></div>
      <h1>{brand.title || '岚桥'}</h1>
      <div className="lg-en">LANQIAO · NEBULA CONSOLE</div>
      <div className="lg-badge">✦ 星云控制台 · 管理员专属</div>
      <p>把每一朵云都照顾好。在这里管理 FRP 隧道、节点健康与访问日志——和用户中心、客户端同一套粉蓝手账设计语言。</p>
      <div className="lg-feats"><span>☁ 隧道编排</span><span>✦ 节点健康</span><span>♡ 实时日志</span><span>♪ 游戏管理</span></div>
      <div className="lg-pass"><div className="lg-stub"><i>✦</i><b>管理员通行证</b></div><div className="lg-pass-body"><div className="lg-pass-t">NEBULA PASS <em>ADMIN ONLY</em></div><div className="lg-pass-no">No. 0001</div><div className="lg-pass-sm">仅限管理员 · 普通用户请前往用户中心</div></div></div>
      <div className="lg-report"><div><span className="lg-rep-t">✦ 星云快报</span><span className="lg-rep-s">实时 · 刚刚更新</span></div><div className="lg-rep-items"><div><strong>3/3</strong>节点在线</div><div><strong>12</strong>运行隧道</div><div><strong>48.2G</strong>今日流量</div></div></div>
    </section>

    <section className="lg-center">
      <div className="lg-broadcast"><b>☁ {loginCfg.broadcastTitle || '今日云朵播报'}</b>{nodes.map((n) => <span key={n}><i />{n}</span>)}<em>{loginCfg.onlineText || '全部在线 ♪'}</em></div>
      <div className="lg-card">
        <span className="lg-tape" />
        <h2>管理员登录</h2>
        <div className="lg-sub">ADMIN SIGN IN · 星云控制台</div>
        <div className="lg-adminbadge"><ShieldCheck size={13} /> {loginCfg.badge || '仅限管理员账号 · 普通用户请前往用户中心'}</div>
        <form onSubmit={submit} noValidate>
          {error && <div className="lg-error" role="alert">{error}</div>}
          <label htmlFor="username">管理员账号</label>
          <div className="lg-inp lg-inp-focus"><span className="lg-ico"><UserRound size={15} /></span><input id="username" name="username" autoComplete="username" autoFocus value={username} onChange={(event) => setUsername(event.target.value)} placeholder="请输入管理员账号" disabled={submitting} /></div>
          <label htmlFor="password">密码</label>
          <div className="lg-inp"><span className="lg-ico blue"><LockKeyhole size={15} /></span><input id="password" name="password" type={showPassword ? 'text' : 'password'} autoComplete="current-password" value={password} onChange={(event) => setPassword(event.target.value)} onKeyDown={detectCaps} onKeyUp={detectCaps} placeholder="请输入密码" disabled={submitting} /><button type="button" className="lg-eye" onClick={() => setShowPassword((value) => !value)} aria-label={showPassword ? '隐藏密码' : '显示密码'}>{showPassword ? <EyeOff size={16} /> : <Eye size={16} />}</button></div>
          {capsLock && <p className="lg-caps">大写锁定已开启</p>}
          <button className="lg-submit" type="submit" disabled={submitting}><span>{submitting ? '正在进入星云…' : (loginCfg.button || '进入星云控制台')}</span>{submitting ? null : <ArrowRight size={18} />}</button>
        </form>
        <div className="lg-hint">{loginCfg.guardNote ? loginCfg.guardNote : <>登录即代表你已阅读并同意 <b>管理员操作规范</b> · 所有操作都会记入活动日志</>}</div>
      </div>
      <div className="lg-garden">
        <span className="lg-gs" style={{ left: 18, top: 6, fontSize: 20 }}>✦</span><span className="lg-gs" style={{ right: 24, top: 14, fontSize: 16 }}>✧</span><span className="lg-gs" style={{ right: 64, top: 0, fontSize: 12 }}>✦</span><span className="lg-gs" style={{ left: 52, top: 46, fontSize: 14 }}>✧</span>
        <div className="lg-ground" /><div className="lg-bridge" />
        <div className="lg-gcloud"><span className="lg-ear l" /><span className="lg-ear r" /><span className="lg-geye l" /><span className="lg-geye r" /><span className="lg-bl l" /><span className="lg-bl r" /><span className="lg-smile" /></div>
        <img className="lg-gav a1" src="/nebula/anime-chibi2.jpg" alt="" /><img className="lg-gav a2" src="/nebula/anime-chibi.jpg" alt="" />
        <div className="lg-cap"><b>星云花园</b>里，小云和朋友们正守着你的隧道哦 ♪</div>
      </div>
    </section>

    <aside className="lg-char" aria-hidden="true">
      <div className="lg-cbadge">☁ 看板娘 · 小云（管理员专属向导）</div>
      <div className="lg-cbubble">{loginCfg.welcome || '欢迎回来，管理员 ♪'}<small>{loginCfg.welcomeSub || '今天也要顺顺利利地把云照顾好～'}</small></div>
      <div className="lg-cpola"><img src="/nebula/anime-chibi2.jpg" alt="" /><b>がんばって！</b></div>
      <div className="lg-cnote"><b>✦ 今日值班便签</b>{tipLines.map((line, i) => <span key={i}>{line}{i < tipLines.length - 1 ? <br /> : null}</span>)}</div>
      <div className="lg-cmascot"><span>{loginCfg.mascotHint || '点我可以换一句应援哦 ♪'}</span><img src="/nebula/anime-chibi2.jpg" alt="" /></div>
    </aside>
    <div className="lg-foot">岚桥 · 星云控制台 NEBULA CONSOLE · ADMIN — 私有部署 · 仅管理员可进入</div>
  </main>;
}
