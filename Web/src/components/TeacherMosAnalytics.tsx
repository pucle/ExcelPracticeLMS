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

function DomainRadarSvg({ items }: { items: { domain: string; domainCode: string; masteryPct: number }[] }) {
  if (!items.length) return null;
  const cx = 110;
  const cy = 110;
  const rMax = 76;
  const n = items.length;
  const pt = (idx: number, pct: number) => {
    const ang = (Math.PI * 2 * idx) / n - Math.PI / 2;
    const r = (rMax * Math.max(0, Math.min(100, pct))) / 100;
    return [cx + r * Math.cos(ang), cy + r * Math.sin(ang)];
  };
  const poly = items.map((d, i) => pt(i, d.masteryPct).join(',')).join(' ');
  return (
    <svg width="220" height="220" viewBox="0 0 220 220" aria-label="Biểu đồ Radar theo Domain MOS">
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
        const [lx, ly] = pt(i, 118);
        return (
          <g key={d.domainCode}>
            <line x1={cx} y1={cy} x2={x} y2={y} stroke="var(--border-subtle)" strokeWidth="1" />
            <text x={lx} y={ly} textAnchor="middle" dominantBaseline="central" fontSize="10" fontWeight="700" fill="var(--ink)">
              {d.domainCode}
            </text>
          </g>
        );
      })}
      <polygon points={poly} fill="var(--subject-soft)" stroke="var(--subject-accent)" strokeWidth="2.2" fillOpacity="0.7" />
      {items.map((d, i) => {
        const [x, y] = pt(i, d.masteryPct);
        return <circle key={d.domainCode} cx={x} cy={y} r="3.5" fill="var(--subject-accent)" />;
      })}
    </svg>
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
  const [showAllRemedial, setShowAllRemedial] = useState(false);
  const [remedialMsg, setRemedialMsg] = useState('');
  const [loading, setLoading] = useState(true);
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

          {/* SUBTAB 2: Student Roster + Alerts + Radar Profile */}
          {subTab === 'students' && (
            <div style={{ display: 'grid', gap: 14 }}>
              {students.length === 0 ? (
                <EmptyState title="Chưa có dữ liệu làm bài" hint="Khi học sinh hoàn thành bài luyện/thi ở chế độ Training hoặc Testing, danh sách và cảnh báo sẽ hiển thị tại đây." />
              ) : (
                <div className="card" style={{ overflowX: 'auto' }}>
                  <table className="table">
                    <thead>
                      <tr>
                        <th>Học sinh</th>
                        <th>MSSV</th>
                        <th>Số bài</th>
                        <th>Điểm gần nhất</th>
                        <th>Điểm TB</th>
                        <th>Độ chính xác</th>
                        <th>Cảnh báo</th>
                        <th></th>
                      </tr>
                    </thead>
                    <tbody>
                      {students.map((s) => (
                        <tr key={s.userId}>
                          <td><b>{s.displayName}</b></td>
                          <td>{s.studentCode || '—'}</td>
                          <td>{s.attempts}</td>
                          <td><b>{s.latestScore}</b></td>
                          <td>{s.avgScore}</td>
                          <td>{s.accuracyPct}%</td>
                          <td>
                            <div className="row" style={{ gap: 4 }}>
                              {s.alerts.includes('score_drop') && <span className="pill bad">Tụt điểm</span>}
                              {s.alerts.includes('inactive') && <span className="pill warn">Không hoạt động</span>}
                              {s.alerts.length === 0 && <span className="pill ok">Ổn định</span>}
                            </div>
                          </td>
                          <td>
                            <button type="button" className="btn ghost sm" onClick={() => openStudentProfile(s.userId)}>Hồ sơ Radar</button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              )}

              {profile && (
                <div className="card" style={{ display: 'grid', gap: 14 }}>
                  <div className="row" style={{ justifyContent: 'space-between' }}>
                    <div>
                      <h3 style={{ margin: 0 }}>Hồ sơ học sinh: {profile.student.displayName} ({profile.student.studentCode || 'Tự học'})</h3>
                      <small className="muted">Độ chính xác: {profile.accuracyPct}% · Thời gian TB: {profile.avgDurationSeconds}s</small>
                    </div>
                    <button type="button" className="btn ghost sm" onClick={() => setProfile(null)}>Đóng</button>
                  </div>
                  <div className="two-col" style={{ alignItems: 'center' }}>
                    <div style={{ display: 'grid', placeItems: 'center' }}>
                      <DomainRadarSvg items={profile.radar || []} />
                    </div>
                    <div style={{ display: 'grid', gap: 10 }}>
                      <div>
                        <b>Chủ đề yếu (&lt; 60%, đã làm ≥ 3 câu):</b>
                        {(profile.weakObjectives || []).length === 0
                          ? <p className="muted small" style={{ margin: '4px 0 0' }}>Không có mục tiêu yếu.</p>
                          : (profile.weakObjectives as any[]).map((w) => (
                              <div key={w.objectiveId} className="small" style={{ marginTop: 4 }}>• <b>{w.objectiveId}</b>: {w.titleVi} ({w.masteryPct}%)</div>
                            ))}
                      </div>
                      <div>
                        <b>Phần còn hổng (&lt; 3 câu):</b>
                        <p className="muted small" style={{ margin: '4px 0 0' }}>
                          {(profile.gapObjectives || []).slice(0, 6).map((g: any) => g.objectiveId).join(', ') || 'Đã phủ đủ tất cả mục tiêu.'}
                        </p>
                      </div>
                    </div>
                  </div>
                </div>
              )}
            </div>
          )}

          {/* SUBTAB 3: Heatmap + Objectives Breakdown */}
          {subTab === 'heatmap' && (
            <div className="card" style={{ display: 'grid', gap: 12, overflowX: 'auto' }}>
              <h3 style={{ margin: 0 }}>Phân tích theo Mục tiêu MOS (Objectives Breakdown — {(app === 'all' ? 'EXCEL' : app.toUpperCase())})</h3>
              <table className="table">
                <thead>
                  <tr>
                    <th>Mã mục tiêu</th>
                    <th>Domain</th>
                    <th>Tên mục tiêu</th>
                    <th>Số HS đã làm</th>
                    <th>Mastery TB</th>
                    <th>Tỷ lệ đạt (≥ 60%)</th>
                  </tr>
                </thead>
                <tbody>
                  {(heatmap?.objectivesBreakdown || []).map((o: any) => (
                    <tr key={o.objectiveId}>
                      <td><code>{o.objectiveId}</code></td>
                      <td className="small muted">{o.domain}</td>
                      <td>{o.titleVi}</td>
                      <td>{o.studentsAttempted}</td>
                      <td>
                        <span className={`pill ${o.studentsAttempted === 0 ? '' : o.avgMasteryPct < 60 ? 'bad' : 'ok'}`}>
                          {o.studentsAttempted === 0 ? 'Chưa có' : `${o.avgMasteryPct}%`}
                        </span>
                      </td>
                      <td>{o.studentsAttempted === 0 ? '—' : `${o.passRatePct}%`}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      )}
    </div>
  );
}
