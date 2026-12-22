import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { EmptyState, Skeleton } from './ui/ui';

type AppFilter = 'all' | 'excel' | 'word' | 'powerpoint';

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

          {/* SUBTAB 1: Overview, Score Distribution, Remedial Suggestions */}
          {subTab === 'overview' && (
            <div className="two-col">
              <div className="card" style={{ display: 'grid', gap: 10 }}>
                <h3 style={{ margin: 0 }}>Phân bố điểm (thang 1000)</h3>
                {['<500', '500-699', '700-849', '850-1000'].map((b) => {
                  const val = Number(dist[b] || 0);
                  const w = Math.round((val / distMax) * 100);
                  return (
                    <div key={b} className="obj-bar-row">
                      <div className="row" style={{ justifyContent: 'space-between', fontSize: '0.84rem' }}>
                        <span>{b}</span><b>{val} bài</b>
                      </div>
                      <div className="obj-bar-track">
                        <div className="obj-bar-fill" style={{ width: `${w}%`, background: b.startsWith('<') || b.startsWith('500') ? '#dc2626' : 'var(--subject-accent)' }} />
                      </div>
                    </div>
                  );
                })}
              </div>

              <div className="card" style={{ display: 'grid', gap: 10, alignContent: 'start' }}>
                <h3 style={{ margin: 0 }}>Gợi ý bài củng cố cho cả lớp</h3>
                {(heatmap?.remedialSuggestions || []).length === 0 ? (
                  <p className="muted" style={{ margin: 0 }}>Chưa phát hiện mục tiêu yếu chung (&lt; 60%) trong lớp.</p>
                ) : (
                  (heatmap.remedialSuggestions as any[]).map((r) => (
                    <div key={r.objectiveId} style={{ padding: '10px 12px', borderRadius: 10, border: '1px solid var(--border-subtle)', background: 'var(--surface-subtle)' }}>
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <b>{r.objectiveId} — {r.titleVi}</b>
                        <span className="pill bad">{r.avgMasteryPct}%</span>
                      </div>
                      <small className="muted">{r.reason} · Gợi ý giao {r.recommendedTasks} câu ôn tập.</small>
                    </div>
                  ))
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
