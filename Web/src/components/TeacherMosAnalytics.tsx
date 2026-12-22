import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { EmptyState, Skeleton } from './ui/ui';

type AppFilter = 'all' | 'excel' | 'word' | 'powerpoint';

function formatDurationVi(sec: number): string {
  const s = Math.max(0, Math.round(sec || 0));
  if (s < 60) return `${s} giây`;
  const m = Math.floor(s / 60);
  const r = s % 60;
  return r > 0 ? `${m} phút ${r} giây` : `${m} phút`;
}

function subjectStyleForId(objectiveId: string): { color: string; soft: string; ink: string } {
  const id = (objectiveId || '').toUpperCase();
  if (id.startsWith('MO110')) return { color: 'var(--sub-word)', soft: 'var(--sub-word-soft)', ink: 'var(--sub-word-ink)' };
  if (id.startsWith('MO310')) return { color: 'var(--sub-ppt)', soft: 'var(--sub-ppt-soft)', ink: 'var(--sub-ppt-ink)' };
  return { color: 'var(--sub-excel)', soft: 'var(--sub-excel-soft)', ink: 'var(--sub-excel-ink)' };
}

function ScoreHistogramSvg({
  dist,
  passColor,
}: {
  dist: Record<string, number>;
  passColor: string;
}) {
  const cols = [
    { key: '<500', label: '< 500', below: true },
    { key: '500-699', label: '500–699', below: true },
    { key: '700-849', label: '700–849', below: false },
    { key: '850-1000', label: '850–1000', below: false },
  ];
  const vals = cols.map((c) => Number(dist[c.key] || 0));
  const maxV = Math.max(1, ...vals);
  const w = 440;
  const h = 195;
  const padL = 26;
  const padB = 34;
  const padT = 24;
  const chartH = h - padB - padT;
  const colW = 72;
  const gap = 28;
  const passLineX = padL + colW * 2 + gap * 1.5;

  return (
    <div style={{ display: 'grid', gap: 8 }}>
      <svg viewBox={`0 0 ${w} ${h}`} style={{ width: '100%', height: 'auto', display: 'block' }} role="img" aria-label="Biểu đồ cột phân bố điểm theo thang 1000 với mốc đạt 700">
        {[0, 0.5, 1].map((f) => {
          const y = padT + chartH * (1 - f);
          return <line key={f} x1={padL} y1={y} x2={w - 12} y2={y} stroke="var(--border-subtle)" strokeWidth="1" />;
        })}
        {/* Passing threshold line at 700 */}
        <line x1={passLineX} y1={padT - 8} x2={passLineX} y2={h - padB + 4} stroke="var(--st-ok)" strokeWidth="2" strokeDasharray="5 4" />
        <rect x={passLineX - 36} y={4} width="72" height="17" rx="8" fill="var(--st-ok-bg)" />
        <text x={passLineX} y={16} textAnchor="middle" fontSize="9.5" fontWeight="800" fill="var(--st-ok-ink)">Mốc đạt 700</text>

        {cols.map((c, i) => {
          const v = vals[i];
          const barH = v === 0 ? 4 : Math.max(10, (v / maxV) * chartH);
          const x = padL + i * (colW + gap) + 6;
          const y = padT + chartH - barH;
          const fill = c.below ? (c.key === '<500' ? 'var(--st-bad)' : 'var(--st-warn)') : passColor;
          return (
            <g key={c.key}>
              <title>{`${c.label}: ${v} bài`}</title>
              <rect x={x} y={y} width={colW - 12} height={barH} rx="7" fill={fill} fillOpacity={v === 0 ? 0.25 : 0.9} />
              <text x={x + (colW - 12) / 2} y={y - 6} textAnchor="middle" fontSize="11.5" fontWeight="800" fill="var(--ink)">
                {v}
              </text>
              <text x={x + (colW - 12) / 2} y={h - 12} textAnchor="middle" fontSize="10.5" fontWeight="700" fill="var(--muted)">
                {c.label}
              </text>
            </g>
          );
        })}
      </svg>
      <div className="mp-kpi-trilegend" style={{ justifyContent: 'space-between' }}>
        <div className="row" style={{ gap: 12 }}>
          <span><i style={{ background: 'var(--st-bad)' }} />&lt;500 (Cần hỗ trợ gấp)</span>
          <span><i style={{ background: 'var(--st-warn)' }} />500–699 (Chưa đạt)</span>
          <span><i style={{ background: passColor }} />≥700 (Đạt chuẩn MOS)</span>
        </div>
      </div>
    </div>
  );
}

function AccuracyTimeScatterSvg({ students }: { students: any[] }) {
  const w = 420;
  const h = 195;
  const padL = 38;
  const padR = 16;
  const padT = 16;
  const padB = 30;
  const plotW = w - padL - padR;
  const plotH = h - padT - padB;
  const maxMin = Math.max(40, ...students.map((s) => Math.ceil((Number(s.avgSeconds || 0) / 60) / 10) * 10));
  const y60 = padT + plotH * (1 - 0.6);

  return (
    <svg viewBox={`0 0 ${w} ${h}`} style={{ width: '100%', height: 'auto', display: 'block' }} role="img" aria-label="Biểu đồ phân tán Độ chính xác theo Thời gian làm bài">
      {/* Attention zone (< 60% accuracy) */}
      <rect x={padL} y={y60} width={plotW} height={padT + plotH - y60} fill="var(--st-bad-bg)" fillOpacity="0.45" />
      <text x={padL + 6} y={padT + plotH - 6} fontSize="9.5" fontWeight="700" fill="var(--st-bad-ink)">Vùng cần chú ý (&lt; 60%)</text>

      {/* Grid lines */}
      {[0, 50, 60, 100].map((pct) => {
        const y = padT + plotH * (1 - pct / 100);
        return (
          <g key={pct}>
            <line x1={padL} y1={y} x2={w - padR} y2={y} stroke={pct === 60 ? 'var(--st-bad)' : 'var(--border-subtle)'} strokeDasharray={pct === 60 ? '4 3' : undefined} strokeWidth="1" />
            <text x={padL - 6} y={y + 3} textAnchor="end" fontSize="9.5" fill="var(--muted)">{pct}%</text>
          </g>
        );
      })}
      <line x1={padL} y1={padT + plotH} x2={w - padR} y2={padT + plotH} stroke="var(--border-strong)" strokeWidth="1" />
      <text x={padL + plotW / 2} y={h - 6} textAnchor="middle" fontSize="9.5" fontWeight="700" fill="var(--muted)">Thời gian TB (0 – {maxMin} phút)</text>

      {students.map((s) => {
        const mins = Number(s.avgSeconds || 0) / 60;
        const acc = Math.max(0, Math.min(100, Number(s.accuracyPct || 0)));
        const cx = padL + (Math.min(mins, maxMin) / maxMin) * plotW;
        const cy = padT + plotH * (1 - acc / 100);
        const isRisk = acc < 60 || (s.alerts || []).includes('score_drop');
        return (
          <g key={s.userId}>
            <title>{`${s.displayName}: Chính xác ${acc}% · TB ${formatDurationVi(s.avgSeconds)} · Điểm TB ${s.avgScore}`}</title>
            <circle cx={cx} cy={cy} r="6.5" fill={isRisk ? 'var(--st-bad)' : 'var(--subject-accent)'} fillOpacity="0.88" stroke="var(--bg-surface)" strokeWidth="2" />
          </g>
        );
      })}
    </svg>
  );
}

function MiniSparkline({ values, color }: { values: number[]; color: string }) {
  if (values.length < 2) {
    return (
      <svg width="72" height="26" viewBox="0 0 72 26" aria-hidden="true">
        <line x1="4" y1="13" x2="68" y2="13" stroke="var(--border-strong)" strokeWidth="2" strokeDasharray="3 3" />
      </svg>
    );
  }
  const min = Math.min(...values);
  const max = Math.max(...values);
  const span = Math.max(1, max - min);
  const pts = values.map((v, i) => {
    const x = 4 + (i / (values.length - 1)) * 64;
    const y = 22 - ((v - min) / span) * 18;
    return `${x.toFixed(1)},${y.toFixed(1)}`;
  });
  const last = pts[pts.length - 1].split(',');
  return (
    <svg width="72" height="26" viewBox="0 0 72 26" aria-hidden="true">
      <polyline points={pts.join(' ')} fill="none" stroke={color} strokeWidth="2.2" strokeLinecap="round" strokeLinejoin="round" />
      <circle cx={last[0]} cy={last[1]} r="3" fill={color} />
    </svg>
  );
}

function initialsOf(name: string): string {
  const parts = (name || 'HS').trim().split(/\s+/);
  if (parts.length === 1) return parts[0].slice(0, 2).toUpperCase();
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
}

function avatarColor(seed: string): string {
  const palette = ['#0F6CBD', '#107C41', '#185ABD', '#C43E1C', '#6D28D9', '#0E7490'];
  let h = 0;
  for (let i = 0; i < seed.length; i++) h = (h * 31 + seed.charCodeAt(i)) >>> 0;
  return palette[h % palette.length];
}

function ScoreTimelineSvg({ history }: { history: any[] }) {
  const items = [...history].reverse();
  if (items.length < 2) return null;
  const w = 440;
  const h = 130;
  const padL = 34;
  const padR = 14;
  const padT = 14;
  const padB = 24;
  const plotW = w - padL - padR;
  const plotH = h - padT - padB;
  const y700 = padT + plotH * (1 - 0.7);
  const pts = items.map((a, i) => {
    const x = padL + (i / (items.length - 1)) * plotW;
    const y = padT + plotH * (1 - Math.min(1000, Math.max(0, Number(a.score_1000 || 0))) / 1000);
    return { x, y, sc: Number(a.score_1000 || 0), date: String(a.submitted_at || '').slice(5, 10) };
  });
  return (
    <svg viewBox={`0 0 ${w} ${h}`} style={{ width: '100%', height: 'auto', display: 'block' }} role="img" aria-label="Biểu đồ điểm theo thời gian">
      <line x1={padL} y1={y700} x2={w - padR} y2={y700} stroke="var(--st-ok)" strokeWidth="1.5" strokeDasharray="4 3" />
      <text x={padL - 5} y={y700 + 3} textAnchor="end" fontSize="9" fontWeight="700" fill="var(--st-ok-ink)">700</text>
      <text x={padL - 5} y={padT + 4} textAnchor="end" fontSize="9" fill="var(--muted)">1000</text>
      <text x={padL - 5} y={padT + plotH} textAnchor="end" fontSize="9" fill="var(--muted)">0</text>
      <polyline
        points={pts.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ')}
        fill="none"
        stroke="var(--subject-accent)"
        strokeWidth="2.4"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
      {pts.map((p, idx) => (
        <g key={idx}>
          <title>{`${p.date}: ${p.sc}/1000`}</title>
          <circle cx={p.x} cy={p.y} r="4" fill={p.sc >= 700 ? 'var(--st-ok)' : 'var(--st-bad)'} stroke="var(--bg-surface)" strokeWidth="1.5" />
          <text x={p.x} y={h - 6} textAnchor="middle" fontSize="9" fill="var(--muted)">{p.date}</text>
        </g>
      ))}
    </svg>
  );
}

function DomainRadarSvg({
  items,
  classAvgPct,
}: {
  items: { domain: string; domainCode: string; masteryPct: number }[];
  classAvgPct?: number;
}) {
  if (!items.length) return null;
  const cx = 115;
  const cy = 115;
  const rMax = 76;
  const n = items.length;
  const pt = (idx: number, pct: number) => {
    const ang = (Math.PI * 2 * idx) / n - Math.PI / 2;
    const r = (rMax * Math.max(0, Math.min(100, pct))) / 100;
    return [cx + r * Math.cos(ang), cy + r * Math.sin(ang)];
  };
  const poly = items.map((d, i) => pt(i, d.masteryPct).join(',')).join(' ');
  const clsPoly = classAvgPct && classAvgPct > 0 ? items.map((_, i) => pt(i, classAvgPct).join(',')).join(' ') : '';
  return (
    <div style={{ display: 'grid', placeItems: 'center', gap: 6 }}>
      <svg width="230" height="230" viewBox="0 0 230 230" aria-label="Biểu đồ Radar theo Domain MOS">
        {[25, 50, 75, 100].map((lv) => (
          <polygon
            key={lv}
            points={items.map((_, i) => pt(i, lv).join(',')).join(' ')}
            fill="none"
            stroke="var(--border-strong)"
            strokeWidth="1"
            strokeDasharray={lv === 50 ? '3 3' : undefined}
          />
        ))}
        {items.map((d, i) => {
          const [x, y] = pt(i, 100);
          const [lx, ly] = pt(i, 120);
          return (
            <g key={d.domainCode}>
              <line x1={cx} y1={cy} x2={x} y2={y} stroke="var(--border-subtle)" strokeWidth="1" />
              <text x={lx} y={ly} textAnchor="middle" dominantBaseline="central" fontSize="10" fontWeight="800" fill="var(--ink)">
                {d.domainCode}
              </text>
            </g>
          );
        })}
        {clsPoly && (
          <polygon points={clsPoly} fill="none" stroke="var(--muted)" strokeWidth="1.6" strokeDasharray="4 3" />
        )}
        <polygon points={poly} fill="var(--subject-soft)" stroke="var(--subject-accent)" strokeWidth="2.4" fillOpacity="0.68" />
        {items.map((d, i) => {
          const [x, y] = pt(i, d.masteryPct);
          return <circle key={d.domainCode} cx={x} cy={y} r="3.8" fill="var(--subject-accent)" />;
        })}
      </svg>
      <div className="mp-kpi-trilegend">
        <span><i style={{ background: 'var(--subject-accent)' }} />Học sinh</span>
        {clsPoly && <span><i style={{ background: 'var(--muted)' }} />TB lớp ({Math.round(classAvgPct || 0)}%)</span>}
      </div>
    </div>
  );
}

export function TeacherMosAnalytics() {
  const [app, setApp] = useState<AppFilter>('all');
  const [classId, setClassId] = useState('');
  const [rangeDays, setRangeDays] = useState<'7' | '30' | 'all'>('30');
  const [subTab, setSubTab] = useState<'overview' | 'students' | 'heatmap'>('overview');

  useEffect(() => {
    const nextSubject = app === 'all' ? 'neutral' : app;
    document.documentElement.setAttribute('data-subject', nextSubject);
  }, [app]);
  const [overview, setOverview] = useState<any | null>(null);
  const [students, setStudents] = useState<any[]>([]);
  const [heatmap, setHeatmap] = useState<any | null>(null);
  const [profile, setProfile] = useState<any | null>(null);
  const [studentQuery, setStudentQuery] = useState('');
  const [studentFilter, setStudentFilter] = useState<'all' | 'alerts' | 'pass' | 'fail'>('all');
  const [studentSort, setStudentSort] = useState<'alerts' | 'score_asc' | 'score_desc' | 'name'>('alerts');
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [bulkMsg, setBulkMsg] = useState('');
  const [showAllRemedial, setShowAllRemedial] = useState(false);
  const [showEmptyObjectives, setShowEmptyObjectives] = useState(false);
  const [hmSortWeakest, setHmSortWeakest] = useState(true);
  const [remedialMsg, setRemedialMsg] = useState('');
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    if (!profile) return;
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') setProfile(null); };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [profile]);
  const [err, setErr] = useState('');

  async function loadAll() {
    setLoading(true);
    setErr('');
    try {
      const hmApp = app === 'all' ? 'excel' : app;
      const q = new URLSearchParams({ app, classId });
      const qHm = new URLSearchParams({ app: hmApp, classId });
      const [ov, st, hm] = await Promise.all([
        apiFetch<any>(`/api/teacher/analytics/overview?${q.toString()}`),
        apiFetch<any>(`/api/teacher/analytics/students?${q.toString()}`),
        apiFetch<any>(`/api/teacher/analytics/heatmap?${qHm.toString()}`),
      ]);
      setOverview(ov);
      setStudents(st.students || []);
      setHeatmap(hm);
    } catch (e: any) {
      setErr(e?.message || 'Không tải được dữ liệu phân tích MOS');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    loadAll();
  }, [app, classId]);

  async function openStudentProfile(uid: string) {
    try {
      const pApp = app === 'all' ? 'excel' : app;
      const data = await apiFetch<any>(`/api/teacher/analytics/students/${encodeURIComponent(uid)}?app=${pApp}`);
      setProfile(data);
    } catch (e: any) {
      setErr(e?.message || 'Không mở được hồ sơ học sinh');
    }
  }

  async function downloadExport(format: 'csv' | 'html') {
    const expApp = app === 'all' ? 'excel' : app;
    const url = `${API_BASE}/api/teacher/analytics/reports/export?classId=${encodeURIComponent(classId)}&app=${expApp}&format=${format}`;
    const res = await fetch(url, { headers: { Authorization: `Bearer ${getStoredToken()}` } });
    if (!res.ok) {
      setErr('Xuất báo cáo thất bại');
      return;
    }
    const blob = await res.blob();
    const href = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = href;
    a.download = `mospractice-objectives-${expApp}.${format}`;
    a.click();
    URL.revokeObjectURL(href);
  }

  const sum = overview?.summary;
  const dist = overview?.distribution || {};
  const distMax = Math.max(1, ...Object.values(dist).map((v: any) => Number(v || 0)));
  const trendArr: { date: string; attempts: number; avgScore: number }[] = overview?.trend || [];
  const scoreSeries = trendArr.map((t) => Number(t.avgScore || 0));
  const attSeries = trendArr.map((t) => Number(t.attempts || 0));

  // Period-over-period delta computed from real trend halves (first half vs second half)
  const scoreDelta = (() => {
    if (scoreSeries.length < 2) return null;
    const mid = Math.floor(scoreSeries.length / 2);
    const prev = scoreSeries.slice(0, mid).reduce((a, b) => a + b, 0) / mid;
    const curr = scoreSeries.slice(mid).reduce((a, b) => a + b, 0) / (scoreSeries.length - mid);
    return Math.round(curr - prev);
  })();

  const usage = overview?.usageByApp || { excel: 0, word: 0, powerpoint: 0 };
  const usageTotal = Math.max(1, Number(usage.excel || 0) + Number(usage.word || 0) + Number(usage.powerpoint || 0));
  const avgScoreVal = Number(sum?.avgScore1000 ?? 0);
  const passRateVal = Number(sum?.passRatePct ?? 0);
  const accVal = Number(sum?.accuracyPct ?? 0);
  const avgGaugePct = Math.min(100, Math.max(0, avgScoreVal / 10));

  return (
    <div style={{ display: 'grid', gap: 16 }}>
      {/* Sticky Subject, Class & Time Range Filter Bar */}
      <div className="mp-filter-bar" role="region" aria-label="Bộ lọc phân tích MOS">
        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
          {([
            ['all', 'Tất cả 3 môn', 'var(--brand-nav)', 'var(--brand-nav-soft)', 'var(--brand-nav)'],
            ['excel', 'Excel · MO-210', 'var(--sub-excel)', 'var(--sub-excel-soft)', 'var(--sub-excel-ink)'],
            ['word', 'Word · MO-110', 'var(--sub-word)', 'var(--sub-word-soft)', 'var(--sub-word-ink)'],
            ['powerpoint', 'PowerPoint · MO-310', 'var(--sub-ppt)', 'var(--sub-ppt-soft)', 'var(--sub-ppt-ink)'],
          ] as [AppFilter, string, string, string, string][]).map(([k, lbl, col, soft, ink]) => (
            <button
              key={k}
              type="button"
              className={`sub-pill ${app === k ? 'active' : ''}`}
              style={{ '--pill-color': col, '--pill-soft': soft, '--pill-ink': ink } as React.CSSProperties}
              onClick={() => setApp(k)}
            >
              <span className="sub-pill-dot" />
              <span>{lbl}</span>
            </button>
          ))}
        </div>

        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <select value={classId} onChange={(e) => setClassId(e.target.value)} aria-label="Chọn lớp học" style={{ minWidth: 168 }}>
            <option value="">Tất cả lớp phụ trách</option>
            {(overview?.classes || []).map((c: any) => (
              <option key={c.id} value={c.id}>{c.name} ({c.code})</option>
            ))}
          </select>
          <select value={rangeDays} onChange={(e) => setRangeDays(e.target.value as any)} aria-label="Khoảng thời gian">
            <option value="7">7 ngày qua</option>
            <option value="30">30 ngày qua</option>
            <option value="all">Tất cả thời gian</option>
          </select>
          <button type="button" className="btn ghost sm" onClick={() => downloadExport('csv')}>Xuất CSV</button>
          <button type="button" className="btn ghost sm" onClick={() => downloadExport('html')}>Xuất PDF / In</button>
        </div>
      </div>

      {err && <div className="banner bad">{err}</div>}

      {loading ? (
        <div className="card" style={{ display: 'grid', gap: 10 }}><Skeleton h={24} w="40%" /><Skeleton h={90} /></div>
      ) : (
        <>
          {/* Context-Rich KPI Strip */}
          <div className="mp-kpi-grid" role="region" aria-label="Chỉ số tổng quan lớp học">
            {/* KPI 1: Avg Score with 700 Passing Threshold Gauge */}
            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Điểm TB (thang 1000)</span>
                <span className="mp-kpi-icon" style={{ background: avgScoreVal >= 700 ? 'var(--st-ok-bg)' : 'var(--st-warn-bg)', color: avgScoreVal >= 700 ? 'var(--st-ok-ink)' : 'var(--st-warn-ink)' }} aria-hidden="true">
                  <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2"><path d="M12 2l3 6 6 .9-4.5 4.4 1.1 6.2L12 16.5 6.4 19.5l1.1-6.2L3 8.9 9 8z" /></svg>
                </span>
              </div>
              <div className="mp-kpi-mid">
                <div>
                  <div className="mp-kpi-val">{avgScoreVal}</div>
                  <div style={{ marginTop: 6 }}>
                    {scoreDelta === null ? (
                      <span className="mp-kpi-delta flat">— Chưa đủ kỳ so sánh</span>
                    ) : scoreDelta >= 0 ? (
                      <span className="mp-kpi-delta up">▲ +{scoreDelta} điểm</span>
                    ) : (
                      <span className="mp-kpi-delta down">▼ {scoreDelta} điểm</span>
                    )}
                  </div>
                </div>
                <MiniSparkline values={scoreSeries} color={avgScoreVal >= 700 ? 'var(--st-ok)' : 'var(--st-warn)'} />
              </div>
              <div style={{ display: 'grid', gap: 4 }}>
                <div className="mp-kpi-gauge" title="Mốc đạt chuẩn MOS: 700 / 1000">
                  <div className="mp-kpi-gauge-fill" style={{ width: `${avgGaugePct}%`, background: avgScoreVal >= 700 ? 'var(--st-ok)' : 'var(--st-warn)' }} />
                  <div className="mp-kpi-gauge-mark" style={{ left: '70%' }} />
                </div>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.7rem', color: 'var(--muted)' }}>
                  <span>0</span>
                  <span style={{ fontWeight: 700, color: avgScoreVal >= 700 ? 'var(--st-ok-ink)' : 'var(--st-warn-ink)' }}>
                    Mốc đạt: 700 ({avgScoreVal >= 700 ? `+${Math.round(avgScoreVal - 700)}` : `${Math.round(avgScoreVal - 700)}`})
                  </span>
                  <span>1000</span>
                </div>
              </div>
            </div>

            {/* KPI 2: Pass Rate (>= 700) */}
            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Tỷ lệ đạt (≥ 700)</span>
                <span className="mp-kpi-icon" style={{ background: passRateVal >= 70 ? 'var(--st-ok-bg)' : passRateVal >= 50 ? 'var(--st-warn-bg)' : 'var(--st-bad-bg)', color: passRateVal >= 70 ? 'var(--st-ok-ink)' : passRateVal >= 50 ? 'var(--st-warn-ink)' : 'var(--st-bad-ink)' }} aria-hidden="true">
                  <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2"><path d="M20 6L9 17l-5-5" /></svg>
                </span>
              </div>
              <div className="mp-kpi-mid">
                <div>
                  <div className="mp-kpi-val">{passRateVal}%</div>
                  <div style={{ marginTop: 6 }}>
                    <span className={`mp-kpi-delta ${passRateVal >= 70 ? 'up' : passRateVal >= 50 ? 'flat' : 'down'}`}>
                      {passRateVal >= 70 ? '✓ Đạt mục tiêu lớp' : passRateVal >= 50 ? '• Cần củng cố thêm' : '⚠ Dưới 50% đạt'}
                    </span>
                  </div>
                </div>
                <MiniSparkline values={scoreSeries} color={passRateVal >= 70 ? 'var(--st-ok)' : 'var(--st-warn)'} />
              </div>
              <div className="muted" style={{ fontSize: '0.73rem' }}>
                Hoàn thành: <b>{sum?.completionRatePct ?? 0}%</b> số lượt bắt đầu
              </div>
            </div>

            {/* KPI 3: Accuracy */}
            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Độ chính xác tiêu chí</span>
                <span className="mp-kpi-icon" style={{ background: 'var(--subject-soft)', color: 'var(--subject-ink)' }} aria-hidden="true">
                  <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="4" /><circle cx="12" cy="12" r="1" /></svg>
                </span>
              </div>
              <div className="mp-kpi-mid">
                <div>
                  <div className="mp-kpi-val">{accVal}%</div>
                  <div style={{ marginTop: 6 }}>
                    <span className={`mp-kpi-delta ${accVal >= 75 ? 'up' : accVal >= 60 ? 'flat' : 'down'}`}>
                      {accVal >= 75 ? '✓ Chính xác cao' : accVal >= 60 ? '• Mức trung bình' : '⚠ Nhiều tiêu chí trượt'}
                    </span>
                  </div>
                </div>
                <MiniSparkline values={scoreSeries} color="var(--subject-accent)" />
              </div>
              <div className="muted" style={{ fontSize: '0.73rem' }}>
                Tổng điểm đạt / tổng điểm tối đa
              </div>
            </div>

            {/* KPI 4: Submitted Attempts & Active Students + 3-Subject Color Bar */}
            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Bài đã nộp / HS hoạt động</span>
                <span className="mp-kpi-icon" style={{ background: 'var(--brand-nav-soft)', color: 'var(--brand-nav)' }} aria-hidden="true">
                  <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2"><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2" /><circle cx="9" cy="7" r="4" /><path d="M23 21v-2a4 4 0 0 0-3-3.87" /><path d="M16 3.13a4 4 0 0 1 0 7.75" /></svg>
                </span>
              </div>
              <div className="mp-kpi-mid">
                <div className="mp-kpi-val">
                  {sum?.submittedAttempts ?? 0}
                  <span style={{ fontSize: '1rem', fontWeight: 600, color: 'var(--muted)' }}> / {sum?.activeStudents ?? 0} HS</span>
                </div>
                <MiniSparkline values={attSeries} color="var(--brand-nav)" />
              </div>
              {app === 'all' ? (
                <div style={{ display: 'grid', gap: 5 }}>
                  <div className="mp-kpi-tribar" aria-label="Tỷ lệ bài nộp theo 3 môn">
                    <div style={{ width: `${(Number(usage.excel || 0) / usageTotal) * 100}%`, background: 'var(--sub-excel)' }} />
                    <div style={{ width: `${(Number(usage.word || 0) / usageTotal) * 100}%`, background: 'var(--sub-word)' }} />
                    <div style={{ width: `${(Number(usage.powerpoint || 0) / usageTotal) * 100}%`, background: 'var(--sub-ppt)' }} />
                  </div>
                  <div className="mp-kpi-trilegend">
                    <span><i style={{ background: 'var(--sub-excel)' }} />Excel {usage.excel || 0}</span>
                    <span><i style={{ background: 'var(--sub-word)' }} />Word {usage.word || 0}</span>
                    <span><i style={{ background: 'var(--sub-ppt)' }} />PPT {usage.powerpoint || 0}</span>
                  </div>
                </div>
              ) : (
                <div className="muted" style={{ fontSize: '0.73rem' }}>
                  Đang lọc môn <b>{app.toUpperCase()}</b> · {sum?.inProgressAttempts ?? 0} bài đang làm dở
                </div>
              )}
            </div>
          </div>

          {/* Sub-navigation */}
          <div className="row" style={{ gap: 8 }}>
            <button type="button" className={`btn sm ${subTab === 'overview' ? '' : 'ghost'}`} onClick={() => setSubTab('overview')}>Phân bố & Gợi ý củng cố</button>
            <button type="button" className={`btn sm ${subTab === 'students' ? '' : 'ghost'}`} onClick={() => setSubTab('students')}>Học sinh & Cảnh báo ({students.length})</button>
            <button type="button" className={`btn sm ${subTab === 'heatmap' ? '' : 'ghost'}`} onClick={() => setSubTab('heatmap')}>Heatmap Lớp × Mục tiêu MOS</button>
          </div>

          {/* SUBTAB 1: Histogram + 3-Subject Avg + Scatter + Remedial Cards */}
          {subTab === 'overview' && (
            <div className="mp-chart-grid">
              {/* 1. Histogram with 700-pt threshold */}
              <div className="mp-panel mp-col-7">
                <div className="mp-panel-head">
                  <div>
                    <h3>Phân bố điểm theo thang 1000</h3>
                    <p className="mp-panel-sub">So sánh số bài đạt và chưa đạt quanh mốc chuẩn MOS 700</p>
                  </div>
                  <span className="pill">{sum?.submittedAttempts ?? 0} bài</span>
                </div>
                <ScoreHistogramSvg
                  dist={dist}
                  passColor={app === 'word' ? 'var(--sub-word)' : app === 'powerpoint' ? 'var(--sub-ppt)' : 'var(--sub-excel)'}
                />
              </div>

              {/* 2. Avg Score by 3 Subjects */}
              <div className="mp-panel mp-col-5">
                <div className="mp-panel-head">
                  <div>
                    <h3>Điểm trung bình theo môn</h3>
                    <p className="mp-panel-sub">Phân tách rõ 3 môn Microsoft 365 Apps</p>
                  </div>
                </div>
                <div style={{ display: 'grid', gap: 14 }}>
                  {([
                    ['excel', 'Excel · MO-210', 'var(--sub-excel)', 'var(--sub-excel-soft)', 'var(--sub-excel-ink)'],
                    ['word', 'Word · MO-110', 'var(--sub-word)', 'var(--sub-word-soft)', 'var(--sub-word-ink)'],
                    ['powerpoint', 'PowerPoint · MO-310', 'var(--sub-ppt)', 'var(--sub-ppt-soft)', 'var(--sub-ppt-ink)'],
                  ] as const).map(([k, lbl, col, soft, ink]) => {
                    const avgS = Number(overview?.avgScoreByApp?.[k] || 0);
                    const cnt = Number(usage[k] || 0);
                    return (
                      <div key={k} style={{ display: 'grid', gap: 6 }}>
                        <div className="row" style={{ justifyContent: 'space-between', fontSize: '0.84rem' }}>
                          <span className="mp-obj-chip" style={{ background: soft, color: ink }}>
                            <span className="sub-pill-dot" style={{ background: col }} /> {lbl}
                          </span>
                          <span><b>{avgS > 0 ? avgS : '—'}</b> <small className="muted">({cnt} bài)</small></span>
                        </div>
                        <div className="mp-kpi-gauge">
                          <div className="mp-kpi-gauge-fill" style={{ width: `${Math.min(100, avgS / 10)}%`, background: col }} />
                          <div className="mp-kpi-gauge-mark" style={{ left: '70%' }} />
                        </div>
                      </div>
                    );
                  })}
                </div>
              </div>

              {/* 3. Accuracy vs Time Scatter Plot */}
              <div className="mp-panel mp-col-6">
                <div className="mp-panel-head">
                  <div>
                    <h3>Độ chính xác vs Thời gian làm bài</h3>
                    <p className="mp-panel-sub">Mỗi chấm là một học sinh · Vùng đỏ cần hỗ trợ sớm (&lt; 60%)</p>
                  </div>
                  <span className="pill">{students.length} HS</span>
                </div>
                {students.length === 0 ? (
                  <EmptyState title="Chưa có dữ liệu phân tán" hint="Cần ít nhất 1 học sinh hoàn thành bài để vẽ biểu đồ." />
                ) : (
                  <AccuracyTimeScatterSvg students={students} />
                )}
              </div>

              {/* 4. Remedial Suggestions Cards */}
              <div className="mp-panel mp-col-6">
                <div className="mp-panel-head">
                  <div>
                    <h3>Gợi ý củng cố &amp; chủ đề yếu</h3>
                    <p className="mp-panel-sub">Sắp xếp theo mức nắm vững thấp nhất (&lt; 60%)</p>
                  </div>
                  {(heatmap?.remedialSuggestions || []).length > 3 && (
                    <button type="button" className="btn ghost sm" onClick={() => setShowAllRemedial(!showAllRemedial)}>
                      {showAllRemedial ? 'Thu gọn' : `Xem tất cả (${heatmap.remedialSuggestions.length})`}
                    </button>
                  )}
                </div>
                {remedialMsg && <div className="banner ok" style={{ padding: '8px 12px', fontSize: '0.82rem' }}>{remedialMsg}</div>}
                {(heatmap?.remedialSuggestions || []).length === 0 ? (
                  <EmptyState
                    title="Chưa phát hiện mục tiêu yếu chung"
                    hint="Tất cả mục tiêu đã làm đều đạt từ 60% trở lên, hoặc lớp chưa có bài nộp mới."
                  />
                ) : (
                  <div style={{ display: 'grid', gap: 10 }}>
                    {(heatmap.remedialSuggestions as any[]).slice(0, showAllRemedial ? 10 : 3).map((r) => {
                      const st = subjectStyleForId(r.objectiveId);
                      const pct = Math.max(0, Math.min(100, Math.round(Number(r.avgMasteryPct || 0))));
                      const dash = 100.5 - (100.5 * pct) / 100;
                      return (
                        <div key={r.objectiveId} className="mp-remedial-item">
                          <svg width="42" height="42" viewBox="0 0 42 42" style={{ flexShrink: 0 }} aria-label={`Mức nắm vững ${pct}%`}>
                            <circle cx="21" cy="21" r="16" fill="none" stroke="var(--border-subtle)" strokeWidth="4" />
                            <circle cx="21" cy="21" r="16" fill="none" stroke={pct < 45 ? 'var(--st-bad)' : 'var(--st-warn)'} strokeWidth="4" strokeDasharray="100.5" strokeDashoffset={dash} strokeLinecap="round" transform="rotate(-90 21 21)" />
                            <text x="21" y="24.5" textAnchor="middle" fontSize="9.5" fontWeight="800" fill="var(--ink)">{pct}%</text>
                          </svg>
                          <div style={{ flex: 1, minWidth: 0, display: 'grid', gap: 4 }}>
                            <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                              <span className="mp-obj-chip" style={{ background: st.soft, color: st.ink }}>
                                <span className="sub-pill-dot" style={{ background: st.color }} /> {r.objectiveId}
                              </span>
                              <b style={{ fontSize: '0.86rem', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{r.titleVi}</b>
                            </div>
                            <div className="obj-bar-track" style={{ height: 6 }}>
                              <div className="obj-bar-fill" style={{ width: `${pct}%`, background: pct < 45 ? 'var(--st-bad)' : 'var(--st-warn)' }} />
                            </div>
                            <small className="muted">{r.reason}</small>
                          </div>
                          <button
                            type="button"
                            className="btn sm"
                            style={{ flexShrink: 0 }}
                            onClick={() => setRemedialMsg(`Đã tạo bản nháp bài củng cố ${r.recommendedTasks} câu cho mục tiêu ${r.objectiveId}.`)}
                          >
                            Giao bài củng cố
                          </button>
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>
            </div>
          )}

          {/* SUBTAB 2: Modern Student Table + Search/Filter/Multi-select + Slide-Over Drawer */}
          {subTab === 'students' && (() => {
            const qLow = studentQuery.trim().toLowerCase();
            const filteredStudents = students
              .filter((s) => {
                if (qLow && !(`${s.displayName} ${s.studentCode}`).toLowerCase().includes(qLow)) return false;
                if (studentFilter === 'alerts') return (s.alerts || []).length > 0;
                if (studentFilter === 'pass') return Number(s.latestScore || 0) >= 700;
                if (studentFilter === 'fail') return Number(s.latestScore || 0) < 700;
                return true;
              })
              .sort((a, b) => {
                if (studentSort === 'score_asc') return a.avgScore - b.avgScore;
                if (studentSort === 'score_desc') return b.avgScore - a.avgScore;
                if (studentSort === 'name') return String(a.displayName).localeCompare(String(b.displayName), 'vi');
                return (b.alerts?.length || 0) - (a.alerts?.length || 0) || a.avgScore - b.avgScore;
              });

            const toggleSel = (uid: string) =>
              setSelectedIds((prev) => (prev.includes(uid) ? prev.filter((x) => x !== uid) : [...prev, uid]));

            return (
              <div style={{ display: 'grid', gap: 14 }}>
                <div className="mp-panel">
                  <div className="mp-table-toolbar">
                    <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                      <input
                        type="search"
                        value={studentQuery}
                        onChange={(e) => setStudentQuery(e.target.value)}
                        placeholder="Tìm theo họ tên hoặc MSSV…"
                        aria-label="Tìm học sinh"
                      />
                      <select value={studentFilter} onChange={(e) => setStudentFilter(e.target.value as any)} aria-label="Lọc trạng thái">
                        <option value="all">Tất cả ({students.length})</option>
                        <option value="alerts">Có cảnh báo</option>
                        <option value="pass">Đạt (≥ 700)</option>
                        <option value="fail">Chưa đạt (&lt; 700)</option>
                      </select>
                      <select value={studentSort} onChange={(e) => setStudentSort(e.target.value as any)} aria-label="Sắp xếp học sinh">
                        <option value="alerts">Ưu tiên cảnh báo</option>
                        <option value="score_asc">Điểm TB: Thấp → Cao</option>
                        <option value="score_desc">Điểm TB: Cao → Thấp</option>
                        <option value="name">Tên A → Z</option>
                      </select>
                    </div>
                    {selectedIds.length > 0 && (
                      <div className="row" style={{ gap: 8 }}>
                        <span className="pill">Đã chọn {selectedIds.length} HS</span>
                        <button
                          type="button"
                          className="btn sm"
                          onClick={() => {
                            setBulkMsg(`Đã tạo bản nháp bài luyện củng cố cho ${selectedIds.length} học sinh đã chọn.`);
                            setSelectedIds([]);
                          }}
                        >
                          Giao bài cho nhóm
                        </button>
                      </div>
                    )}
                  </div>
                  {bulkMsg && <div className="banner ok" style={{ padding: '8px 12px', fontSize: '0.82rem' }}>{bulkMsg}</div>}

                  {filteredStudents.length === 0 ? (
                    <EmptyState title="Không tìm thấy học sinh phù hợp" hint="Thử xóa bộ lọc hoặc mời học sinh tham gia lớp bằng mã lớp." />
                  ) : (
                    <div style={{ overflowX: 'auto' }}>
                      <table className="table">
                        <thead>
                          <tr>
                            <th style={{ width: 32 }}>
                              <input
                                type="checkbox"
                                aria-label="Chọn tất cả"
                                checked={selectedIds.length === filteredStudents.length && filteredStudents.length > 0}
                                onChange={(e) => setSelectedIds(e.target.checked ? filteredStudents.map((s) => s.userId) : [])}
                              />
                            </th>
                            <th>Học sinh</th>
                            <th>Điểm gần nhất</th>
                            <th>Độ chính xác</th>
                            <th>Thời gian TB</th>
                            <th>Trạng thái</th>
                            <th></th>
                          </tr>
                        </thead>
                        <tbody>
                          {filteredStudents.map((s) => {
                            const delta = Math.round(Number(s.latestScore || 0) - Number(s.avgScore || 0));
                            const acc = Math.max(0, Math.min(100, Number(s.accuracyPct || 0)));
                            const checked = selectedIds.includes(s.userId);
                            return (
                              <tr
                                key={s.userId}
                                className={`mp-student-row ${checked ? 'selected' : ''}`}
                                onClick={() => openStudentProfile(s.userId)}
                              >
                                <td onClick={(e) => e.stopPropagation()}>
                                  <input
                                    type="checkbox"
                                    aria-label={`Chọn ${s.displayName}`}
                                    checked={checked}
                                    onChange={() => toggleSel(s.userId)}
                                  />
                                </td>
                                <td>
                                  <div className="row" style={{ gap: 10 }}>
                                    <span className="mp-avatar-sm" style={{ background: avatarColor(s.userId) }} aria-hidden="true">
                                      {initialsOf(s.displayName)}
                                    </span>
                                    <div>
                                      <b style={{ display: 'block', lineHeight: 1.25 }}>{s.displayName}</b>
                                      <small className="muted">{s.studentCode || 'Tự học'} · {s.attempts} bài</small>
                                    </div>
                                  </div>
                                </td>
                                <td>
                                  <div className="row" style={{ gap: 6 }}>
                                    <b style={{ fontSize: '0.96rem', color: s.latestScore >= 700 ? 'var(--st-ok-ink)' : 'var(--st-bad-ink)' }}>{s.latestScore}</b>
                                    <small style={{ color: delta >= 0 ? 'var(--st-ok-ink)' : 'var(--st-bad-ink)', fontWeight: 700 }}>
                                      {delta >= 0 ? `▲+${delta}` : `▼${delta}`}
                                    </small>
                                  </div>
                                  <small className="muted">TB: {s.avgScore}</small>
                                </td>
                                <td>
                                  <div className="mp-acc-cell">
                                    <span style={{ fontSize: '0.8rem', fontWeight: 700 }}>{acc}%</span>
                                    <div className="obj-bar-track" style={{ height: 6 }}>
                                      <div className="obj-bar-fill" style={{ width: `${acc}%`, background: acc >= 70 ? 'var(--st-ok)' : acc >= 55 ? 'var(--st-warn)' : 'var(--st-bad)' }} />
                                    </div>
                                  </div>
                                </td>
                                <td style={{ whiteSpace: 'nowrap', fontSize: '0.84rem' }}>{formatDurationVi(s.avgSeconds)}</td>
                                <td>
                                  <div className="row" style={{ gap: 5, flexWrap: 'wrap' }}>
                                    {s.alerts.includes('score_drop') && <span className="mp-status-pill bad">⚠ Tụt điểm</span>}
                                    {s.alerts.includes('inactive') && <span className="mp-status-pill warn">⏱ Không hoạt động</span>}
                                    {s.alerts.length === 0 && <span className="mp-status-pill ok">✓ Ổn định</span>}
                                  </div>
                                </td>
                                <td onClick={(e) => e.stopPropagation()}>
                                  <button type="button" className="btn ghost sm" onClick={() => openStudentProfile(s.userId)}>
                                    Xem hồ sơ →
                                  </button>
                                </td>
                              </tr>
                            );
                          })}
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>
              </div>
            );
          })()}

          {/* Right-Side Slide-Over Student Profile Drawer */}
          {profile && (
            <div className="mp-drawer-backdrop" role="dialog" aria-modal="true" aria-label={`Hồ sơ học sinh ${profile.student.displayName}`} onClick={() => setProfile(null)}>
              <div className="mp-drawer" onClick={(e) => e.stopPropagation()}>
                <div className="mp-drawer-head">
                  <div className="row" style={{ gap: 10 }}>
                    <span className="mp-avatar-sm" style={{ background: avatarColor(profile.student.userId), width: 40, height: 40 }}>
                      {initialsOf(profile.student.displayName)}
                    </span>
                    <div>
                      <b style={{ display: 'block', fontSize: '1rem' }}>{profile.student.displayName}</b>
                      <small className="muted">{profile.student.studentCode || 'Tự học'} · Môn {String(profile.app || 'excel').toUpperCase()}</small>
                    </div>
                  </div>
                  <button type="button" className="btn ghost sm" onClick={() => setProfile(null)} aria-label="Đóng hồ sơ">✕</button>
                </div>

                <div className="mp-drawer-body">
                  <div className="row" style={{ gap: 8, flexWrap: 'wrap', justifyContent: 'space-between' }}>
                    <div className="row" style={{ gap: 10 }}>
                      <span className="mp-status-pill ok">Chính xác: {profile.accuracyPct}%</span>
                      <span className="pill">TB: {formatDurationVi(profile.avgDurationSeconds)}</span>
                    </div>
                    <button
                      type="button"
                      className="btn sm"
                      onClick={() => {
                        setBulkMsg(`Đã tạo bài luyện đúng chỗ yếu cho ${profile.student.displayName}.`);
                        setProfile(null);
                      }}
                    >
                      Giao luyện đúng chỗ yếu
                    </button>
                  </div>

                  {/* Radar vs Class Avg */}
                  <div style={{ padding: 14, borderRadius: 12, border: '1px solid var(--border-subtle)', background: 'var(--bg-elevated)' }}>
                    <b style={{ display: 'block', fontSize: '0.88rem', marginBottom: 8 }}>Radar theo Domain (so với trung bình lớp)</b>
                    <DomainRadarSvg items={profile.radar || []} classAvgPct={accVal} />
                  </div>

                  {/* Score-over-Time Line Chart */}
                  {(profile.history || []).length >= 2 && (
                    <div style={{ padding: 14, borderRadius: 12, border: '1px solid var(--border-subtle)', background: 'var(--bg-elevated)' }}>
                      <b style={{ display: 'block', fontSize: '0.88rem', marginBottom: 6 }}>Biểu đồ điểm theo thời gian</b>
                      <ScoreTimelineSvg history={profile.history} />
                    </div>
                  )}

                  {/* Weak Objectives */}
                  <div style={{ display: 'grid', gap: 8 }}>
                    <b style={{ fontSize: '0.88rem' }}>Chủ đề yếu (&lt; 60%, đã làm ≥ 3 câu)</b>
                    {(profile.weakObjectives || []).length === 0 ? (
                      <p className="muted small" style={{ margin: 0 }}>Chưa phát hiện chủ đề yếu.</p>
                    ) : (
                      (profile.weakObjectives as any[]).map((w) => {
                        const st = subjectStyleForId(w.objectiveId);
                        return (
                          <div key={w.objectiveId} className="mp-timeline-item">
                            <div style={{ minWidth: 0 }}>
                              <span className="mp-obj-chip" style={{ background: st.soft, color: st.ink, marginBottom: 3 }}>
                                <span className="sub-pill-dot" style={{ background: st.color }} /> {w.objectiveId}
                              </span>
                              <div style={{ fontSize: '0.82rem', fontWeight: 600 }}>{w.titleVi}</div>
                            </div>
                            <span className="mp-status-pill bad">{w.masteryPct}%</span>
                          </div>
                        );
                      })
                    )}
                  </div>

                  {/* Attempt Timeline */}
                  <div style={{ display: 'grid', gap: 8 }}>
                    <b style={{ fontSize: '0.88rem' }}>Lịch sử làm bài gần đây ({(profile.history || []).length})</b>
                    {(profile.history || []).slice(0, 6).map((h: any) => (
                      <div key={h.id} className="mp-timeline-item">
                        <div>
                          <b style={{ display: 'block' }}>{h.exam_title || h.exam_id}</b>
                          <small className="muted">{String(h.submitted_at || '').slice(0, 10)} · {formatDurationVi(h.elapsed_seconds)}</small>
                        </div>
                        <span className={`mp-status-pill ${h.passed ? 'ok' : 'bad'}`}>
                          {h.score_1000}/1000
                        </span>
                      </div>
                    ))}
                  </div>
                </div>
              </div>
            </div>
          )}

          {/* SUBTAB 3: True Class x MOS Objective Heatmap + Compact Objectives Breakdown */}
          {subTab === 'heatmap' && (() => {
            const hmApp = app === 'all' ? 'excel' : app;
            const hmStudents: any[] = heatmap?.students || [];
            const hmBreakdown: any[] = heatmap?.objectivesBreakdown || [];
            const hmCells: any[] = heatmap?.cells || [];
            const cellMap = new Map<string, any>();
            for (const c of hmCells) cellMap.set(`${c.userId}|${c.objectiveId}`, c);

            const visibleObjs = showEmptyObjectives
              ? hmBreakdown
              : hmBreakdown.filter((o) => Number(o.studentsAttempted || 0) > 0);
            const hiddenCount = hmBreakdown.length - hmBreakdown.filter((o) => Number(o.studentsAttempted || 0) > 0).length;

            const hmClass = (taskCount: number, pct: number) => {
              if (!taskCount) return 'hm-0';
              if (pct < 40) return 'hm-1';
              if (pct < 60) return 'hm-2';
              if (pct < 75) return 'hm-3';
              if (pct < 90) return 'hm-4';
              return 'hm-5';
            };

            const studentAvgs = new Map<string, number>();
            for (const s of hmStudents) {
              const vals = visibleObjs
                .map((o) => cellMap.get(`${s.userId}|${o.objectiveId}`))
                .filter((c) => c && c.taskCount > 0)
                .map((c) => Number(c.masteryPct || 0));
              studentAvgs.set(s.userId, vals.length ? Math.round(vals.reduce((a, b) => a + b, 0) / vals.length) : -1);
            }
            const sortedHmStudents = [...hmStudents].sort((a, b) => {
              if (!hmSortWeakest) return String(a.displayName).localeCompare(String(b.displayName), 'vi');
              return (studentAvgs.get(a.userId) ?? 999) - (studentAvgs.get(b.userId) ?? 999);
            });

            // Group visible objectives by domain for top header
            const domainGroups: { domain: string; code: string; count: number }[] = [];
            for (const o of visibleObjs) {
              const d = String(o.domain || 'Khác');
              const code = d.split('.')[0] ? `D${d.split('.')[0].trim()}` : 'D';
              const last = domainGroups[domainGroups.length - 1];
              if (last && last.domain === d) last.count += 1;
              else domainGroups.push({ domain: d, code, count: 1 });
            }

            return (
              <div style={{ display: 'grid', gap: 16 }}>
                <div className="mp-panel">
                  <div className="mp-panel-head" style={{ flexWrap: 'wrap' }}>
                    <div>
                      <h3>Heatmap Lớp × Mục tiêu MOS ({hmApp.toUpperCase()})</h3>
                      <p className="mp-panel-sub">Ô tô màu theo mức nắm vững (0–100%) · Ô gạch chéo là chưa có dữ liệu · Bấm hàng học sinh để mở hồ sơ Radar</p>
                    </div>
                    <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                      {([
                        ['excel', 'Excel', 'var(--sub-excel)', 'var(--sub-excel-soft)', 'var(--sub-excel-ink)'],
                        ['word', 'Word', 'var(--sub-word)', 'var(--sub-word-soft)', 'var(--sub-word-ink)'],
                        ['powerpoint', 'PowerPoint', 'var(--sub-ppt)', 'var(--sub-ppt-soft)', 'var(--sub-ppt-ink)'],
                      ] as const).map(([k, lbl, col, soft, ink]) => (
                        <button
                          key={k}
                          type="button"
                          className={`sub-pill ${hmApp === k ? 'active' : ''}`}
                          style={{ height: 30, fontSize: '0.76rem', '--pill-color': col, '--pill-soft': soft, '--pill-ink': ink } as React.CSSProperties}
                          onClick={() => setApp(k)}
                        >
                          <span className="sub-pill-dot" /> {lbl}
                        </button>
                      ))}
                    </div>
                  </div>

                  {/* Legend + Controls */}
                  <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 10 }}>
                    <div className="mp-hm-legend" aria-label="Chú giải thang màu Heatmap">
                      <span>Thang nắm vững:</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--st-empty-hatch)' }} />Chưa có</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--hm-1-bg)' }} />&lt;40%</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--hm-2-bg)' }} />40–59%</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--hm-3-bg)' }} />60–74%</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--hm-4-bg)' }} />75–89%</span>
                      <span className="mp-hm-swatch"><i style={{ background: 'var(--hm-5-bg)' }} />90–100%</span>
                    </div>
                    <div className="row" style={{ gap: 8 }}>
                      <button type="button" className="btn ghost sm" onClick={() => setHmSortWeakest(!hmSortWeakest)}>
                        {hmSortWeakest ? 'Đang xếp: Yếu nhất trước' : 'Đang xếp: A → Z'}
                      </button>
                      {hiddenCount > 0 && (
                        <button type="button" className="btn ghost sm" onClick={() => setShowEmptyObjectives(!showEmptyObjectives)}>
                          {showEmptyObjectives ? 'Ẩn mục tiêu chưa làm' : `Hiện cả mục tiêu chưa làm (+${hiddenCount})`}
                        </button>
                      )}
                    </div>
                  </div>

                  {sortedHmStudents.length === 0 || visibleObjs.length === 0 ? (
                    <EmptyState
                      title="Chưa có dữ liệu Heatmap cho môn này"
                      hint="Khi học sinh nộp bài có gắn mã mục tiêu MOS, lưới màu nắm vững sẽ hiển thị trực tiếp tại đây."
                    />
                  ) : (
                    <div className="mp-hm-wrap">
                      <table className="mp-hm-table" role="grid" aria-label="Ma trận Heatmap học sinh theo mục tiêu MOS">
                        <thead>
                          <tr>
                            <th rowSpan={2} className="mp-hm-sticky">Học sinh</th>
                            {domainGroups.map((dg) => (
                              <th key={dg.domain} colSpan={dg.count} title={dg.domain} style={{ fontSize: '0.73rem', color: 'var(--muted)' }}>
                                {dg.code}
                              </th>
                            ))}
                            <th rowSpan={2}>TB HS</th>
                          </tr>
                          <tr>
                            {visibleObjs.map((o) => {
                              const shortCode = String(o.objectiveId).split('.').slice(1).join('.') || o.objectiveId;
                              return (
                                <th key={o.objectiveId} title={`${o.objectiveId}: ${o.titleVi}`}>
                                  {shortCode}
                                </th>
                              );
                            })}
                          </tr>
                        </thead>
                        <tbody>
                          {sortedHmStudents.map((s) => {
                            const avgS = studentAvgs.get(s.userId) ?? -1;
                            return (
                              <tr key={s.userId} className="mp-student-row" onClick={() => openStudentProfile(s.userId)}>
                                <td className="mp-hm-sticky">
                                  <div className="row" style={{ gap: 8 }}>
                                    <span className="mp-avatar-sm" style={{ background: avatarColor(s.userId), width: 26, height: 26, fontSize: '0.68rem' }}>
                                      {initialsOf(s.displayName)}
                                    </span>
                                    <div>
                                      <b style={{ display: 'block', fontSize: '0.82rem' }}>{s.displayName}</b>
                                      <small className="muted" style={{ fontSize: '0.7rem' }}>{s.studentCode || 'Tự học'}</small>
                                    </div>
                                  </div>
                                </td>
                                {visibleObjs.map((o) => {
                                  const cell = cellMap.get(`${s.userId}|${o.objectiveId}`);
                                  const tcnt = Number(cell?.taskCount || 0);
                                  const pct = Math.round(Number(cell?.masteryPct || 0));
                                  return (
                                    <td key={o.objectiveId}>
                                      <span
                                        className={`mp-hm-cell ${hmClass(tcnt, pct)}`}
                                        title={`${s.displayName} · ${o.objectiveId} (${o.titleVi}): ${tcnt > 0 ? `${pct}% (${tcnt} câu)` : 'Chưa làm'}`}
                                      >
                                        {tcnt > 0 ? `${pct}%` : '—'}
                                      </span>
                                    </td>
                                  );
                                })}
                                <td>
                                  <span className={`mp-hm-cell ${hmClass(avgS >= 0 ? 1 : 0, Math.max(0, avgS))}`}>
                                    {avgS >= 0 ? `${avgS}%` : '—'}
                                  </span>
                                </td>
                              </tr>
                            );
                          })}
                          {/* Summary row: Class Average per Objective */}
                          <tr className="mp-hm-summary-row">
                            <td className="mp-hm-sticky">TB cả lớp ({sortedHmStudents.length} HS)</td>
                            {visibleObjs.map((o) => {
                              const pct = Math.round(Number(o.avgMasteryPct || 0));
                              const cnt = Number(o.studentsAttempted || 0);
                              return (
                                <td key={o.objectiveId}>
                                  <span className={`mp-hm-cell ${hmClass(cnt, pct)}`}>
                                    {cnt > 0 ? `${pct}%` : '—'}
                                  </span>
                                </td>
                              );
                            })}
                            <td>—</td>
                          </tr>
                        </tbody>
                      </table>
                    </div>
                  )}
                </div>

                {/* Compact Objectives Breakdown Table */}
                <div className="mp-panel">
                  <div className="mp-panel-head">
                    <div>
                      <h3>Chi tiết Objectives Breakdown</h3>
                      <p className="mp-panel-sub">Hiển thị {visibleObjs.length}/{hmBreakdown.length} mục tiêu {showEmptyObjectives ? '(tất cả)' : '(đã có dữ liệu)'}</p>
                    </div>
                  </div>
                  <div style={{ overflowX: 'auto' }}>
                    <table className="table">
                      <thead>
                        <tr>
                          <th>Mục tiêu</th>
                          <th>Tên mục tiêu</th>
                          <th>Số HS</th>
                          <th style={{ minWidth: 160 }}>Mastery TB</th>
                          <th>Tỷ lệ đạt (≥ 60%)</th>
                        </tr>
                      </thead>
                      <tbody>
                        {visibleObjs.map((o: any) => {
                          const st = subjectStyleForId(o.objectiveId);
                          const pct = Math.round(Number(o.avgMasteryPct || 0));
                          const hasData = Number(o.studentsAttempted || 0) > 0;
                          return (
                            <tr key={o.objectiveId}>
                              <td>
                                <span className="mp-obj-chip" style={{ background: st.soft, color: st.ink }}>
                                  <span className="sub-pill-dot" style={{ background: st.color }} /> {o.objectiveId}
                                </span>
                              </td>
                              <td>
                                <b style={{ display: 'block', fontSize: '0.86rem' }}>{o.titleVi}</b>
                                <small className="muted">{o.domain}</small>
                              </td>
                              <td>{o.studentsAttempted}</td>
                              <td>
                                {hasData ? (
                                  <div className="mp-acc-cell">
                                    <span style={{ fontSize: '0.8rem', fontWeight: 800, color: pct < 60 ? 'var(--st-bad-ink)' : 'var(--st-ok-ink)' }}>{pct}%</span>
                                    <div className="obj-bar-track" style={{ height: 6 }}>
                                      <div className="obj-bar-fill" style={{ width: `${pct}%`, background: pct < 40 ? 'var(--st-bad)' : pct < 60 ? 'var(--st-warn)' : 'var(--st-ok)' }} />
                                    </div>
                                  </div>
                                ) : (
                                  <span className="muted small">Chưa làm</span>
                                )}
                              </td>
                              <td>{hasData ? <b>{o.passRatePct}%</b> : '—'}</td>
                            </tr>
                          );
                        })}
                      </tbody>
                    </table>
                  </div>
                </div>
              </div>
            );
          })()}
        </>
      )}
    </div>
  );
}
