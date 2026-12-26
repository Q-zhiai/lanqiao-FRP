/**
 * 管理端（星云控制台）主题色运行时绑定。
 *
 * 数据来源：GET /api/studio/public/admin 的 theme 字段
 *（设计工作室 → 管理端 → 主题色：accent / accent2 / lilac / amber）。
 * - 只采用合法的 #RGB / #RRGGBB；非法或缺失的单个颜色回退到默认粉蓝云朵配色；
 * - 生成的全部规则写入同一个 <style id="nb-studio-theme">，重复调用只更新这一处；
 * - 文字颜色按对比度计算：浅色渐变上自动改用深墨 #3A2E47，深色渐变上改用纯白，
 *   作为小字的主题强调色会向深墨方向加深到与白底 ≥5.2:1，避免“粉字看不清”。
 */

/** 管理端主题色发生变化时在 window 上派发的事件名（设计工作室发布后用于即时刷新外壳配色） */
export const ADMIN_THEME_EVENT = 'lanqiao:admin-theme';
/** 运行时主题样式节点 id */
export const ADMIN_THEME_STYLE_ID = 'nb-studio-theme';

export interface ResolvedAdminTheme {
  accent: string;
  accent2: string;
  lilac: string;
  amber: string;
  /** 落在 accent → accent2 渐变上的文字色（#3A2E47 或 #FFFFFF） */
  onAccent: string;
}

type RGB = [number, number, number];

const DEFAULT_COLORS = { accent: '#F48FAC', accent2: '#7FB8E5', lilac: '#C9B4F4', amber: '#F7C97A' } as const;
const DARK_INK = '#3A2E47';
const PURE_WHITE = '#FFFFFF';
const HEX_RE = /^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6})$/;
/** 主题强调色文字在白底上的最低对比度目标（留足余量，落在浅粉/浅蓝胶囊底上也 ≥4.5:1） */
const TEXT_INK_TARGET = 6.5;

function normalizeColor(value: unknown, fallback: string): string {
  if (typeof value !== 'string') return fallback;
  const raw = value.trim();
  if (!HEX_RE.test(raw)) return fallback;
  if (raw.length === 4) return ('#' + raw[1] + raw[1] + raw[2] + raw[2] + raw[3] + raw[3]).toUpperCase();
  return raw.toUpperCase();
}

function toRgb(hex: string): RGB {
  return [parseInt(hex.slice(1, 3), 16), parseInt(hex.slice(3, 5), 16), parseInt(hex.slice(5, 7), 16)];
}

function toHex(rgb: RGB): string {
  return '#' + rgb.map((v) => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('').toUpperCase();
}

/** 把 a 向 b 混合，weight=0 全是 a，weight=1 全是 b */
function mixRgb(a: RGB, b: RGB, weight: number): RGB {
  return [a[0] + (b[0] - a[0]) * weight, a[1] + (b[1] - a[1]) * weight, a[2] + (b[2] - a[2]) * weight];
}

function linearChannel(value: number): number {
  const c = value / 255;
  return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4);
}

function relativeLuminance(rgb: RGB): number {
  return 0.2126 * linearChannel(rgb[0]) + 0.7152 * linearChannel(rgb[1]) + 0.0722 * linearChannel(rgb[2]);
}

/** WCAG 对比度（1–21） */
export function contrastRatio(a: RGB, b: RGB): number {
  const la = relativeLuminance(a);
  const lb = relativeLuminance(b);
  return (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05);
}

function rgba(rgb: RGB, alpha: number): string {
  return `rgba(${Math.round(rgb[0])}, ${Math.round(rgb[1])}, ${Math.round(rgb[2])}, ${alpha})`;
}

/** 渐变上的文字色：在深墨与纯白之间取“最差位置对比度”更高的那个（同时检查两端与中点） */
function pickOnAccent(a: RGB, b: RGB): string {
  const ink = toRgb(DARK_INK);
  const white = toRgb(PURE_WHITE);
  const samples = [a, b, mixRgb(a, b, 0.5)];
  const worst = (fg: RGB) => Math.min(...samples.map((bg) => contrastRatio(fg, bg)));
  return worst(ink) >= worst(white) ? DARK_INK : PURE_WHITE;
}

/** 作为浅底小字强调色：对比度不足时向深墨混合，直到与白底达到目标对比度 */
function readableInk(base: RGB): string {
  const white = toRgb(PURE_WHITE);
  if (contrastRatio(base, white) >= TEXT_INK_TARGET) return toHex(base);
  const ink = toRgb(DARK_INK);
  let lo = 0;
  let hi = 1;
  for (let i = 0; i < 24; i += 1) {
    const mid = (lo + hi) / 2;
    if (contrastRatio(mixRgb(base, ink, mid), white) >= TEXT_INK_TARGET) hi = mid;
    else lo = mid;
  }
  return toHex(mixRgb(base, ink, hi));
}

function resolveTheme(theme: unknown): ResolvedAdminTheme {
  const source = (theme && typeof theme === 'object' ? theme : {}) as Record<string, unknown>;
  const accent = normalizeColor(source.accent, DEFAULT_COLORS.accent);
  const accent2 = normalizeColor(source.accent2, DEFAULT_COLORS.accent2);
  const lilac = normalizeColor(source.lilac, DEFAULT_COLORS.lilac);
  const amber = normalizeColor(source.amber, DEFAULT_COLORS.amber);
  return { accent, accent2, lilac, amber, onAccent: pickOnAccent(toRgb(accent), toRgb(accent2)) };
}

function buildThemeCss(theme: ResolvedAdminTheme): string {
  const accent = toRgb(theme.accent);
  const accent2 = toRgb(theme.accent2);
  const lilac = toRgb(theme.lilac);
  const amber = toRgb(theme.amber);
  const a = theme.accent;
  const b = theme.accent2;
  const on = theme.onAccent;
  const accentInk = readableInk(accent);
  const accent2Ink = readableInk(accent2);
  const lilacInk = readableInk(lilac);
  const amberInk = readableInk(amber);
  // 糖果按钮的 3D 底边：主色向深墨压暗，浅色不发虚、深色更沉稳
  const shadow = toHex(mixRgb(accent, toRgb(DARK_INK), 0.34));
  const gradient = `linear-gradient(120deg, ${a} 0%, ${b} 100%)`;
  const activeGradient = `linear-gradient(135deg, ${a} 0%, ${b} 100%)`;

  return `
:root{
  --nb-st-accent:${a};--nb-st-accent2:${b};--nb-st-lilac:${theme.lilac};--nb-st-amber:${theme.amber};
  --nb-st-on-accent:${on};--nb-st-accent-ink:${accentInk};--nb-st-accent2-ink:${accent2Ink};
  --nb-st-lilac-ink:${lilacInk};--nb-st-amber-ink:${amberInk};
}
/* ── 主按钮 / 登录按钮：accent → accent2 渐变，文字按对比度自动取深墨或纯白 ── */
.lg-submit,.button-primary,.button-primary:hover:not(:disabled),.button-primary:focus-visible{background:${gradient}!important;color:${on}!important;border-color:#fff!important}
.button-primary{box-shadow:0 4px 0 ${shadow},0 8px 18px ${rgba(accent, 0.26)}!important}
.button-primary:hover:not(:disabled){transform:translateY(-2px);filter:brightness(1.04)}
.button-primary:active:not(:disabled){transform:translateY(2px)!important;box-shadow:0 2px 0 ${shadow}!important;background:${gradient}!important;color:${on}!important}
.lg-submit{box-shadow:0 5px 0 ${shadow},0 12px 24px ${rgba(accent, 0.3)}!important}
.lg-submit:hover:not(:disabled){transform:translateY(-2px);filter:brightness(1.04)}
.lg-submit:active:not(:disabled){transform:translateY(2px);box-shadow:0 2px 0 ${shadow}!important}
/* ── 登录页：背景光晕、标题、徽章、通行证、看板娘 ── */
.lg-g.g1{background:radial-gradient(circle,${rgba(accent, 0.5)},transparent 68%)!important}
.lg-g.g2{background:radial-gradient(circle,${rgba(accent2, 0.55)},transparent 68%)!important}
.lg-g.g3{background:radial-gradient(circle,${rgba(lilac, 0.45)},transparent 68%)!important}
.lg-card h2{color:${accentInk}!important}
.lg-badge{background:linear-gradient(90deg,${rgba(accent, 0.18)},${rgba(accent2, 0.22)})!important;color:${accentInk}!important;box-shadow:0 4px 0 ${rgba(accent, 0.24)}!important}
.lg-adminbadge{background:${rgba(accent, 0.1)}!important;border-color:${a}!important;color:${accentInk}!important}
.lg-ico{color:${accentInk}!important;background:${rgba(accent, 0.13)}!important}
.lg-ico.blue{color:${accent2Ink}!important;background:${rgba(accent2, 0.15)}!important}
.lg-inp-focus,.lg-inp:focus-within{border-color:${a}!important;box-shadow:0 0 0 4px ${rgba(accent, 0.16)}!important}
.lg-hint b{color:${accent2Ink}!important}
.lg-cbox{accent-color:${a}!important;border-color:${a}!important;color:${accentInk}!important}
.lg-tape{background:repeating-linear-gradient(45deg,${rgba(accent, 0.62)} 0 9px,#fff 9px 18px)!important}
.lg-stub{background:linear-gradient(150deg,${a},${b})!important;color:${on}!important}
.lg-pass-no{color:${accentInk}!important}
.lg-rep-t,.lg-broadcast b{color:${accent2Ink}!important}
.lg-broadcast em{color:${accentInk}!important}
.lg-rep-items > div{background:linear-gradient(160deg,${rgba(accent, 0.1)},${rgba(accent2, 0.13)})!important}
.lg-cbadge,.lg-cbubble,.lg-cpola b,.lg-cnote b,.lg-cmascot span,.lg-cap b,.lg-mascot p b{color:${accentInk}!important}
.lg-cbadge{box-shadow:0 4px 0 ${rgba(accent, 0.22)}!important}
.lg-cbubble{box-shadow:0 5px 0 ${rgba(accent, 0.22)},0 14px 24px ${rgba(accent2, 0.2)}!important}
.lg-cmascot span{border-color:${a}!important;box-shadow:0 4px 0 ${rgba(accent, 0.2)}!important}
.lg-cmascot img{box-shadow:0 0 0 3px ${a},0 8px 16px ${rgba(accent2, 0.3)}!important}
.lg-eye:hover{color:${accentInk}!important;background:${rgba(accent, 0.1)}!important}
/* ── 控制台外壳：导航高亮、健康度、顶栏操作、快捷按钮 ── */
.main-nav a:hover{color:${accentInk}!important;border-color:${rgba(accent, 0.45)}!important;box-shadow:0 4px 0 ${rgba(accent, 0.22)}!important}
.main-nav a.active,.main-nav a.active:hover{background:${activeGradient}!important;color:${on}!important;border-color:#fff!important;box-shadow:0 4px 0 ${shadow},0 0 0 2px ${a},0 8px 16px ${rgba(accent, 0.24)}!important}
.main-nav a.active svg,.main-nav a.active i{color:${on}!important}
.main-nav a.active i{background:${on}!important}
.nb-bar i{background:linear-gradient(90deg,${a},${b} 58%,${theme.lilac})!important}
.meter-fill{background:linear-gradient(90deg,${a},${b})!important}
.wu-new{background:${activeGradient}!important;color:${on}!important;box-shadow:0 3px 0 ${shadow}!important}
.wu-chip.ver{background:${rgba(accent, 0.12)}!important;color:${accentInk}!important;border-color:${rgba(accent, 0.32)}!important}
.wu-user b{background:${activeGradient}!important;color:${on}!important}
.nb-health-head b,.nb-quick-title b{color:${accent2Ink}!important}
.nb-mascot p b,.nb-sticky b,.nb-quick button:first-child{color:${accentInk}!important}
.nb-quick button:hover{color:${accentInk}!important;border-color:${rgba(accent, 0.5)}!important}
.nb-quick button:first-child{border-color:${rgba(accent, 0.38)}!important;box-shadow:0 2px 0 ${rgba(accent, 0.22)}!important}
.nb-mascot > span{box-shadow:0 0 0 2px ${b},0 5px 10px ${rgba(accent2, 0.22)}!important}
/* ── 设计工作室 / 游戏管理：选中态、开关、裁剪框 ── */
.st-tab.on{border-color:${a}!important;background:linear-gradient(120deg,#fff,${rgba(accent, 0.1)} 60%,${rgba(accent2, 0.1)})!important;box-shadow:0 4px 0 ${a},0 8px 16px ${rgba(accent, 0.2)}!important}
.st-tab-ico{color:${accentInk}!important;background:linear-gradient(135deg,${rgba(accent, 0.22)},${rgba(accent2, 0.24)})!important}
.st-switch.on{background:${gradient}!important}
.st-switch:focus-visible{outline-color:${a}!important}
.st-field input:focus,.st-field textarea:focus{border-color:${a}!important;box-shadow:0 0 0 3px ${rgba(accent, 0.16)}!important}
.st-crop-presets button.on{background:${activeGradient}!important;color:${on}!important;box-shadow:0 2px 0 ${shadow}!important;border-color:#fff!important}
.st-crop-box{box-shadow:0 0 0 9999px rgba(74,59,85,.48),0 0 0 1px ${a} inset!important}
.playadmin-tabs button:hover{color:${accentInk}!important;background:${rgba(accent, 0.1)}!important}
.playadmin-tabs button.active,.playadmin-tabs button.active:hover{background:${activeGradient}!important;color:${on}!important;border-color:#fff!important;box-shadow:0 3px 0 ${shadow},0 0 0 1.5px ${a},0 8px 14px ${rgba(accent, 0.22)}!important}
.playadmin-tabs button.active svg{color:${on}!important}
/* 点缀色（丁香紫 / 蜜糖金）备用变量，方便后续扩展 */
.lg-spark.pink{color:var(--nb-st-accent)}
.lg-spark.blue{color:var(--nb-st-accent2)}
`;
}

/**
 * 应用管理端主题色。可重复调用；任何字段缺失或非法都按默认值处理。
 * 返回实际生效的配色，方便调用方或测试断言。
 */
export function applyAdminTheme(theme?: unknown): ResolvedAdminTheme {
  const resolved = resolveTheme(theme);
  if (typeof document === 'undefined') return resolved;
  const css = buildThemeCss(resolved);
  let style = document.getElementById(ADMIN_THEME_STYLE_ID) as HTMLStyleElement | null;
  if (!style) {
    style = document.createElement('style');
    style.id = ADMIN_THEME_STYLE_ID;
    style.setAttribute('data-nb-studio-theme', 'admin');
    (document.head || document.documentElement).appendChild(style);
  }
  if (style.textContent !== css) style.textContent = css;
  return resolved;
}
