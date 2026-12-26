import type { Overview } from '../types';

export default function TopologyGraph({ gateway, nodes }: { gateway: Overview['topology']['gateway']; nodes: Overview['topology']['nodes'] }) {
  const visible = nodes.slice(0, 5);
  const startY = visible.length === 1 ? 130 : 48;
  const gap = visible.length > 1 ? Math.min(58, 164 / (visible.length - 1)) : 0;
  return <div className="topology-graph">
    <svg viewBox="0 0 400 280" role="img" aria-label={`公网入口经岚桥引擎连接 ${nodes.length} 个主隧道`}>
      <g className="graph-grid"><path d="M0 40H400M0 100H400M0 160H400M0 220H400M60 0V280M140 0V280M220 0V280M300 0V280M380 0V280" /></g>
      <g className="graph-orbits"><ellipse cx="202" cy="137" rx="62" ry="103" /><ellipse cx="202" cy="137" rx="90" ry="52" transform="rotate(-25 202 137)" /></g>
      <path className="graph-main-link" d="M64 137H171" />
      <circle className="graph-packet" cx="75" cy="137" r="3" />
      <g className="graph-gateway"><rect x="25" y="116" width="56" height="42" rx="8" /><path d="M36 145v-15h7v11h9v-11h7v15M65 130h7v15h-7" /></g>
      <g className="graph-core"><circle cx="202" cy="137" r="35" /><circle cx="202" cy="137" r="25" /><path d="M189 147v-21h6v15h8v-15h6v21M215 126h7v21h-7" /></g>
      {visible.map((node, index) => {
        const y = startY + index * gap;
        return <g key={node.id} className={`graph-node ${node.online ? 'is-online' : 'is-offline'}`}>
          <path className="graph-node-link" d={`M224 ${137 + (index - 2) * 6}C260 ${137 + (index - 2) * 6} 262 ${y} 288 ${y}`} />
          <circle className="graph-node-ring" cx="300" cy={y} r="12" /><circle className="graph-node-dot" cx="300" cy={y} r="4" />
          <text className="graph-node-name" x="317" y={y - 2}>{node.name.length > 7 ? `${node.name.slice(0, 6)}…` : node.name}</text>
          <text className="graph-node-meta" x="317" y={y + 12}>{node.rules} 条映射</text>
        </g>;
      })}
      <text className="graph-label" x="20" y="179">公网入口</text><text className="graph-value" x="20" y="193">{gateway.host}</text>
      <text className="graph-label" x="168" y="190">岚桥引擎</text><text className="graph-value" x="177" y="204">frps core</text>
      {nodes.length > 5 && <text className="graph-value" x="300" y="267">+ {nodes.length - 5} 个主隧道</text>}
    </svg>
  </div>;
}
