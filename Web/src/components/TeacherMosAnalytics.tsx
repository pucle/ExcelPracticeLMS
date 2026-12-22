import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { EmptyState, Skeleton } from './ui/ui';

type AppFilter = 'all' | 'excel' | 'word' | 'powerpoint';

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
          {/* KPI Summary */}
          <div className="grid4" style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))', gap: 12 }}>
            <div className="card"><small className="muted">Điểm TB (thang 1000)</small><h2 style={{ margin: '4px 0 0' }}>{sum?.avgScore1000 ?? 0}</h2></div>
            <div className="card"><small className="muted">Tỷ lệ đạt (≥ 700)</small><h2 style={{ margin: '4px 0 0' }}>{sum?.passRatePct ?? 0}%</h2></div>
            <div className="card"><small className="muted">Độ chính xác</small><h2 style={{ margin: '4px 0 0' }}>{sum?.accuracyPct ?? 0}%</h2></div>
            <div className="card"><small className="muted">Bài đã nộp / HS hoạt động</small><h2 style={{ margin: '4px 0 0' }}>{sum?.submittedAttempts ?? 0} / {sum?.activeStudents ?? 0}</h2></div>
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
