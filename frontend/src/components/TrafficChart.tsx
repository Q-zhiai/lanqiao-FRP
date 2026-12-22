import { useMemo, useState, type PointerEvent } from 'react';
import { formatBytes, formatDate } from '../lib/format';
import type { TrafficPoint } from '../types';

const WIDTH = 780;
const HEIGHT = 250;
const PAD = { top: 20, right: 16, bottom: 34, left: 54 };

export default function TrafficChart({ data, range }: { data: TrafficPoint[]; range: string }) {
  const [hovered, setHovered] = useState<number | null>(null);
  const geometry = useMemo(() => {
    const maxValue = Math.max(1, ...data.flatMap((point) => [point.in, point.out]));
    const niceMax = maxValue < 1024 ? 1024 : maxValue * 1.16;
    const innerWidth = WIDTH - PAD.left - PAD.right;
    const innerHeight = HEIGHT - PAD.top - PAD.bottom;
    const coords = data.map((point, index) => ({
      x: PAD.left + (data.length <= 1 ? innerWidth / 2 : index * innerWidth / (data.length - 1)),
      inY: PAD.top + innerHeight - point.in / niceMax * innerHeight,
      outY: PAD.top + innerHeight - point.out / niceMax * innerHeight,
    }));
    const line = (key: 'inY' | 'outY') => coords.map((point, index) => `${index ? 'L' : 'M'}${point.x.toFixed(2)},${point[key].toFixed(2)}`).join(' ');
    const area = (key: 'inY' | 'outY') => coords.length ? `${line(key)} L${coords[coords.length - 1].x},${HEIGHT - PAD.bottom} L${coords[0].x},${HEIGHT - PAD.bottom} Z` : '';
    return { niceMax, coords, inLine: line('inY'), outLine: line('outY'), inArea: area('inY'), outArea: area('outY') };
  }, [data]);

  const onMove = (event: PointerEvent<SVGSVGElement>) => {
    if (!data.length) return;
    const rect = event.currentTarget.getBoundingClientRect();
    const x = (event.clientX - rect.left) / rect.width * WIDTH;
    const index = Math.max(0, Math.min(data.length - 1, Math.round((x - PAD.left) / (WIDTH - PAD.left - PAD.right) * (data.length - 1))));
    setHovered(index);
  };
  const current = hovered === null ? null : data[hovered];
  const currentPoint = hovered === null ? null : geometry.coords[hovered];
  const tickIndexes = data.length ? Array.from(new Set([0, Math.floor((data.length - 1) / 3), Math.floor((data.length - 1) * 2 / 3), data.length - 1])) : [];
  const hasTraffic = data.some((point) => point.in > 0 || point.out > 0);

  return <div className="traffic-chart-wrap">
    <div className="chart-legend"><span><i className="legend-in" />入站</span><span><i className="legend-out" />出站</span>{current && <strong>{formatDate(current.ts)}</strong>}</div>
    <div className="traffic-chart">
      <svg viewBox={`0 0 ${WIDTH} ${HEIGHT}`} preserveAspectRatio="none" onPointerMove={onMove} onPointerLeave={() => setHovered(null)} role="img" aria-label={`${range} 入站与出站流量图`}>
        <defs>
          <linearGradient id="traffic-in-fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#1f6f54" stopOpacity=".22" /><stop offset="1" stopColor="#1f6f54" stopOpacity="0" /></linearGradient>
          <linearGradient id="traffic-out-fill" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#6f98b8" stopOpacity=".17" /><stop offset="1" stopColor="#6f98b8" stopOpacity="0" /></linearGradient>
        </defs>
        <g className="chart-grid">{[0, 1, 2, 3].map((tick) => {
          const y = PAD.top + tick * (HEIGHT - PAD.top - PAD.bottom) / 3;
          const value = geometry.niceMax * (3 - tick) / 3;
          return <g key={tick}><line x1={PAD.left} y1={y} x2={WIDTH - PAD.right} y2={y} /><text x={PAD.left - 10} y={y + 4} textAnchor="end">{formatBytes(value)}</text></g>;
        })}</g>
        {data.length > 0 && <g key={`${range}-${data.length}`} className="chart-series">
          <path d={geometry.inArea} fill="url(#traffic-in-fill)" /><path d={geometry.outArea} fill="url(#traffic-out-fill)" />
          <path className="chart-line chart-line-in" d={geometry.inLine} /><path className="chart-line chart-line-out" d={geometry.outLine} />
        </g>}
        {tickIndexes.map((index) => <text className="chart-x-label" key={index} x={geometry.coords[index]?.x} y={HEIGHT - 8} textAnchor={index === 0 ? 'start' : index === data.length - 1 ? 'end' : 'middle'}>{new Intl.DateTimeFormat('zh-CN', range === '24h' ? { hour: '2-digit', minute: '2-digit', hour12: false } : { month: 'numeric', day: 'numeric' }).format(new Date(data[index].ts))}</text>)}
        {currentPoint && <g className="chart-crosshair"><line x1={currentPoint.x} y1={PAD.top} x2={currentPoint.x} y2={HEIGHT - PAD.bottom} /><circle className="point-in" cx={currentPoint.x} cy={currentPoint.inY} r="4" /><circle className="point-out" cx={currentPoint.x} cy={currentPoint.outY} r="4" /></g>}
      </svg>
      {!hasTraffic && <div className="chart-empty"><span>等待第一笔流量</span><p>流量将从 frps 实时汇总，零值也会如实呈现。</p></div>}
      {current && currentPoint && <div className={`chart-tooltip ${currentPoint.x > WIDTH * .7 ? 'align-right' : ''}`} style={{ left: `${currentPoint.x / WIDTH * 100}%` }}>
        <time>{formatDate(current.ts, true)}</time><div><span><i className="legend-in" />入站</span><strong>{formatBytes(current.in, true)}</strong></div><div><span><i className="legend-out" />出站</span><strong>{formatBytes(current.out, true)}</strong></div>
      </div>}
    </div>
  </div>;
}
