import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { EmptyState, Skeleton } from './ui/ui';

type MosApp = 'excel' | 'word' | 'powerpoint';

const APP_INFO: Record<MosApp, { label: string; code: string; color: string; soft: string; ink: string }> = {
  excel: { label: 'Excel', code: 'MO-210', color: 'var(--sub-excel)', soft: 'var(--sub-excel-soft)', ink: 'var(--sub-excel-ink)' },
  word: { label: 'Word', code: 'MO-110', color: 'var(--sub-word)', soft: 'var(--sub-word-soft)', ink: 'var(--sub-word-ink)' },
  powerpoint: { label: 'PowerPoint', code: 'MO-310', color: 'var(--sub-ppt)', soft: 'var(--sub-ppt-soft)', ink: 'var(--sub-ppt-ink)' },
};

function fmtDuration(sec: number): string {
  const s = Math.max(0, Math.round(sec || 0));
  if (s < 60) return `${s} giây`;
  const m = Math.floor(s / 60);
  const r = s % 60;
  return r > 0 ? `${m} phút ${r} giây` : `${m} phút`;
}

function StudentRadarSvg({ items, color }: { items: { domainCode: string; masteryPct: number }[]; color: string }) {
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
  return (
    <svg width="230" height="230" viewBox="0 0 230 230" role="img" aria-label="Biểu đồ Radar mức nắm vững theo Domain MOS">
      {[25, 50, 75, 100].map((lv) => (
        <polygon key={lv} points={items.map((_, i) => pt(i, lv).join(',')).join(' ')} fill="none" stroke="var(--border-strong)" strokeWidth="1" strokeDasharray={lv === 50 ? '3 3' : undefined} />
      ))}
      {items.map((d, i) => {
        const [x, y] = pt(i, 100);
        const [lx, ly] = pt(i, 118);
        return (
          <g key={d.domainCode}>
            <line x1={cx} y1={cy} x2={x} y2={y} stroke="var(--border-subtle)" strokeWidth="1" />
            <text x={lx} y={ly} textAnchor="middle" dominantBaseline="central" fontSize="10.5" fontWeight="800" fill="var(--ink)">{d.domainCode}</text>
          </g>
        );
      })}
      <polygon points={poly} fill={color} fillOpacity="0.22" stroke={color} strokeWidth="2.4" />
      {items.map((d, i) => {
        const [x, y] = pt(i, d.masteryPct);
        return <circle key={d.domainCode} cx={x} cy={y} r="4" fill={color} />;
      })}
    </svg>
  );
}

function StudentProgressSvg({ items, color }: { items: { score1000: number; submittedAt: string }[]; color: string }) {
  if (items.length < 2) {
    return <p className="muted small" style={{ margin: 0 }}>Hoàn thành ít nhất 2 bài luyện/thi để xem đường tiến bộ.</p>;
  }
  const w = 440;
  const h = 150;
  const padL = 34;
  const padR = 14;
  const padT = 16;
  const padB = 26;
  const plotW = w - padL - padR;
  const plotH = h - padT - padB;
  const y700 = padT + plotH * 0.3;
  const pts = items.map((it, i) => ({
    x: padL + (i / (items.length - 1)) * plotW,
    y: padT + plotH * (1 - Math.min(1000, Math.max(0, it.score1000)) / 1000),
    sc: it.score1000,
    dt: String(it.submittedAt || '').slice(5, 10),
  }));
  return (
    <svg viewBox={`0 0 ${w} ${h}`} style={{ width: '100%', height: 'auto', display: 'block' }} role="img" aria-label="Biểu đồ tiến bộ điểm theo thời gian">
      <line x1={padL} y1={y700} x2={w - padR} y2={y700} stroke="var(--st-ok)" strokeWidth="1.6" strokeDasharray="4 3" />
      <text x={padL - 5} y={y700 + 3} textAnchor="end" fontSize="9.5" fontWeight="800" fill="var(--st-ok-ink)">700</text>
      <text x={padL - 5} y={padT + 4} textAnchor="end" fontSize="9" fill="var(--muted)">1000</text>
      <text x={padL - 5} y={padT + plotH} textAnchor="end" fontSize="9" fill="var(--muted)">0</text>
      <polyline points={pts.map((p) => `${p.x.toFixed(1)},${p.y.toFixed(1)}`).join(' ')} fill="none" stroke={color} strokeWidth="2.6" strokeLinecap="round" strokeLinejoin="round" />
      {pts.map((p, i) => (
        <g key={i}>
          <title>{`${p.dt}: ${p.sc}/1000`}</title>
          <circle cx={p.x} cy={p.y} r="4.5" fill={p.sc >= 700 ? 'var(--st-ok)' : 'var(--st-warn)'} stroke="var(--bg-surface)" strokeWidth="1.5" />
          <text x={p.x} y={h - 6} textAnchor="middle" fontSize="9" fill="var(--muted)">{p.dt}</text>
        </g>
      ))}
    </svg>
  );
}

export function StudentMosDashboard({ onOpenSelfStudy }: { onOpenSelfStudy: () => void }) {
  const [app, setApp] = useState<MosApp>('excel');
  const [view, setView] = useState<'overview' | 'study-guide' | 'history'>('overview');
  const [dash, setDash] = useState<any | null>(null);
  const [guide, setGuide] = useState<any | null>(null);
  const [quickCount, setQuickCount] = useState(5);
  const [loading, setLoading] = useState(true);
  const [notice, setNotice] = useState('');
  const [err, setErr] = useState('');
  const [launchModal, setLaunchModal] = useState<{
    attemptId: string;
    title: string;
    app: string;
    mode: string;
    deepLink: string;
    packageUrl: string;
  } | null>(null);
  const [launchingId, setLaunchingId] = useState('');

  async function openInMosPractice(attemptId: string, fallbackTitle = '') {
    setLaunchingId(attemptId);
    setErr('');
    try {
      const res = await apiFetch<any>(`/api/sessions/${encodeURIComponent(attemptId)}/launch-code`, { method: 'POST' });
      const modal = {
        attemptId: res.attemptId,
        title: res.title || fallbackTitle,
        app: res.app || app,
        mode: res.mode || 'training',
        deepLink: res.deepLink,
        packageUrl: res.packageUrl,
      };
      setLaunchModal(modal);
      // Trigger registered custom URI protocol mospractice://session/<id>?code=...
      window.location.href = res.deepLink;
    } catch (e: any) {
      setErr(e?.message || 'Không tạo được liên kết mở bài trong MosPractice.');
    } finally {
      setLaunchingId('');
    }
  }

  async function downloadSessionPackage(packageUrl: string, attemptId: string, subj: string) {
    try {
      const token = getStoredToken();
      const resp = await fetch(`${API_BASE}${packageUrl}`, {
        headers: token ? { Authorization: `Bearer ${token}` } : {},
      });
      if (!resp.ok) throw new Error(`Tải gói thất bại (${resp.status})`);
      const blob = await resp.blob();
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `MosPractice-${subj}-${attemptId}.mospractice`;
      a.click();
      setTimeout(() => URL.revokeObjectURL(url), 10000);
    } catch (e: any) {
      setErr(e?.message || 'Không thể tải gói .mospractice');
    }
  }

  useEffect(() => {
    document.documentElement.setAttribute('data-subject', app);
  }, [app]);

  async function load() {
    setLoading(true);
    setErr('');
    try {
      const [d, g] = await Promise.all([
        apiFetch<any>(`/api/student/analytics/dashboard?app=${app}`),
        apiFetch<any>(`/api/student/analytics/study-guide?app=${app}`),
      ]);
      setDash(d);
      setGuide(g);
    } catch (e: any) {
      setErr(e?.message || 'Không tải được dữ liệu học tập cá nhân');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    load();
  }, [app]);

  async function launchDrill(mode: 'training' | 'testing', objectiveId = '', questionCount = 5) {
    setNotice('');
    try {
      const res = await apiFetch<any>('/api/student/analytics/study-guide/start', {
        method: 'POST',
        body: JSON.stringify({ app, mode, objectiveId, questionCount }),
      });
      setNotice(`Đã sẵn sàng phiên "${res.title}". Đang mở trong MosPractice...`);
      await load();
      await openInMosPractice(res.attemptId, res.title);
    } catch (e: any) {
      setErr(e?.message || 'Không tạo được phiên luyện tập');
    }
  }

  async function launchReviewMissed(attemptId: string) {
    setNotice('');
    try {
      const res = await apiFetch<any>(`/api/attempts/${encodeURIComponent(attemptId)}/review-missed`, { method: 'POST' });
      setNotice(`Đã mở phiên Training "Ôn lại câu sai" gồm ${res.missedCount} câu!`);
      load();
    } catch (e: any) {
      setErr(e?.message || 'Không mở được bài ôn lại câu sai');
    }
  }

  const info = APP_INFO[app];
  const s = dash?.summary;
  const plan = dash?.studyPlan;
  const readyPct = Math.round(Number(s?.readinessPct ?? 0));
  const ringDash = 220 - (220 * readyPct) / 100;

  return (
    <div style={{ display: 'grid', gap: 16 }}>
      {/* Subject Switcher & Quick Nav */}
      <div className="mp-filter-bar">
        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
          {(['excel', 'word', 'powerpoint'] as MosApp[]).map((k) => {
            const m = APP_INFO[k];
            return (
              <button
                key={k}
                type="button"
                className={`sub-pill ${app === k ? 'active' : ''}`}
                style={{ '--pill-color': m.color, '--pill-soft': m.soft, '--pill-ink': m.ink } as React.CSSProperties}
                onClick={() => setApp(k)}
              >
                <span className="sub-pill-dot" />
                <span>{m.label} · {m.code}</span>
              </button>
            );
          })}
        </div>
        <div className="row" style={{ gap: 6 }}>
          <button type="button" className={`btn sm ${view === 'overview' ? '' : 'ghost'}`} onClick={() => setView('overview')}>Tổng quan &amp; Radar</button>
          <button type="button" className={`btn sm ${view === 'study-guide' ? '' : 'ghost'}`} onClick={() => setView('study-guide')}>Study Guide</button>
          <button type="button" className={`btn sm ${view === 'history' ? '' : 'ghost'}`} onClick={() => setView('history')}>
            Bài đã lưu &amp; Lịch sử ({(dash?.savedTests?.length || 0) + (dash?.completedTests?.length || 0)})
          </button>
        </div>
      </div>

      {err && <div className="banner bad">{err}</div>}
      {notice && <div className="banner ok">{notice}</div>}

      {loading ? (
        <div className="mp-panel"><Skeleton h={28} w="42%" /><Skeleton h={110} /></div>
      ) : (
        <>
          {/* Spotlight Hero Banner: Readiness Ring + "Luyện đúng chỗ yếu" */}
          <div
            style={{
              background: `linear-gradient(135deg, ${info.color}, var(--subject-accent-hover))`,
              color: '#fff',
              borderRadius: 18,
              padding: '22px 26px',
              display: 'flex',
              flexWrap: 'wrap',
              alignItems: 'center',
              justifyContent: 'space-between',
              gap: 20,
              boxShadow: 'var(--shadow-8)',
            }}
          >
            <div className="row" style={{ gap: 18, flexWrap: 'wrap' }}>
              <svg width="84" height="84" viewBox="0 0 84 84" aria-label={`Mức sẵn sàng ${readyPct}%`}>
                <circle cx="42" cy="42" r="35" fill="none" stroke="rgba(255,255,255,0.25)" strokeWidth="7" />
                <circle cx="42" cy="42" r="35" fill="none" stroke="#fff" strokeWidth="7" strokeDasharray="220" strokeDashoffset={ringDash} strokeLinecap="round" transform="rotate(-90 42 42)" />
                <text x="42" y="46" textAnchor="middle" fontSize="16" fontWeight="800" fill="#fff">{readyPct}%</text>
              </svg>
              <div style={{ display: 'grid', gap: 6 }}>
                <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                  <span style={{ padding: '2px 10px', borderRadius: 999, background: 'rgba(255,255,255,0.2)', fontSize: '0.76rem', fontWeight: 800 }}>
                    {info.label} · {info.code}
                  </span>
                  {plan?.daysLeft !== null && plan?.daysLeft !== undefined && (
                    <span style={{ padding: '2px 10px', borderRadius: 999, background: 'rgba(255,255,255,0.2)', fontSize: '0.76rem', fontWeight: 700 }}>
                      Còn {plan.daysLeft} ngày đến kỳ thi
                    </span>
                  )}
                </div>
                <h2 style={{ margin: 0, fontSize: '1.35rem', color: '#fff' }}>
                  Luyện đúng chỗ yếu — chinh phục 700+ {info.code}
                </h2>
                <p style={{ margin: 0, fontSize: '0.88rem', color: 'rgba(255,255,255,0.9)' }}>
                  Đạt chuẩn {s?.proficientObjectives ?? 0}/{s?.totalObjectives ?? 0} mục tiêu · Khuyến nghị {plan?.recommendedDailyTasks ?? 5} câu/ngày
                  {plan?.nextFocus?.length ? ` · Ưu tiên: ${plan.nextFocus.join(', ')}` : ''}.
                </p>
              </div>
            </div>

            <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
              <button type="button" className="mp-cta-white" onClick={() => launchDrill('training', '', 5)}>
                Luyện đúng chỗ yếu (Training)
              </button>
              <button type="button" className="mp-cta-outline" onClick={() => launchDrill('testing', '', 35)}>
                Thi thử 50 phút (Testing)
              </button>
              <button type="button" className="mp-cta-outline" onClick={onOpenSelfStudy}>
                Tự tạo đề riêng
              </button>
            </div>
          </div>

          {/* 4-Card Personal KPI Strip */}
          <div className="mp-kpi-grid">
            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Điểm gần nhất</span>
                <span className="mp-kpi-icon" style={{ background: (s?.latestScore ?? 0) >= 700 ? 'var(--st-ok-bg)' : 'var(--st-warn-bg)', color: (s?.latestScore ?? 0) >= 700 ? 'var(--st-ok-ink)' : 'var(--st-warn-ink)' }}>★</span>
              </div>
              <div className="mp-kpi-val">{s?.latestScore ?? 0}<span style={{ fontSize: '0.95rem', color: 'var(--muted)', fontWeight: 600 }}> / 1000</span></div>
              <div className="muted small">Cao nhất: <b>{s?.bestScore ?? 0}</b> · Mốc đạt: 700</div>
            </div>

            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Độ chính xác</span>
                <span className="mp-kpi-icon" style={{ background: info.soft, color: info.ink }}>◎</span>
              </div>
              <div className="mp-kpi-val">{s?.accuracyPct ?? 0}%</div>
              <div className="muted small">Tổng {s?.completedCount ?? 0} bài đã hoàn thành</div>
            </div>

            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Tốc độ TB / câu</span>
                <span className="mp-kpi-icon" style={{ background: (s?.avgSecondsPerTask ?? 0) <= (s?.targetSecondsPerTask ?? 86) ? 'var(--st-ok-bg)' : 'var(--st-warn-bg)', color: (s?.avgSecondsPerTask ?? 0) <= (s?.targetSecondsPerTask ?? 86) ? 'var(--st-ok-ink)' : 'var(--st-warn-ink)' }}>⏱</span>
              </div>
              <div className="mp-kpi-val">{s?.avgSecondsPerTask ? fmtDuration(s.avgSecondsPerTask) : '—'}</div>
              <div className="muted small">Mục tiêu thi MOS: ≤ {s?.targetSecondsPerTask ?? 86} giây/câu</div>
            </div>

            <div className="mp-kpi-card">
              <div className="mp-kpi-top">
                <span className="mp-kpi-label">Chuỗi ngày học (Streak)</span>
                <span className="mp-kpi-icon" style={{ background: 'var(--st-warn-bg)', color: 'var(--st-warn-ink)' }}>🔥</span>
              </div>
              <div className="mp-kpi-val">{s?.streakDays ?? 0} <span style={{ fontSize: '0.95rem', color: 'var(--muted)', fontWeight: 600 }}>ngày</span></div>
              <div className="row" style={{ gap: 4, flexWrap: 'wrap' }}>
                {(dash?.badges || []).slice(0, 2).map((b: any) => (
                  <span key={b.id} className={`mp-status-pill ${b.tone === 'ok' ? 'ok' : 'warn'}`} style={{ fontSize: '0.7rem' }}>{b.label}</span>
                ))}
                {(dash?.badges || []).length === 0 && <span className="muted small">Luyện 3 ngày liên tiếp để mở huy hiệu</span>}
              </div>
            </div>
          </div>

          {/* VIEW 1: Overview — Radar + Progress Chart + Weak Objectives */}
          {view === 'overview' && (
            <div className="mp-chart-grid">
              <div className="mp-panel mp-col-5" style={{ justifyItems: 'center' }}>
                <div className="mp-panel-head" style={{ width: '100%' }}>
                  <div>
                    <h3>Radar theo Domain ({info.code})</h3>
                    <p className="mp-panel-sub">Cần ≥ 3 câu ở mỗi mục tiêu để kết luận</p>
                  </div>
                </div>
                <StudentRadarSvg items={dash?.radar || []} color={info.color} />
              </div>

              <div className="mp-panel mp-col-7">
                <div className="mp-panel-head">
                  <div>
                    <h3>Tiến bộ điểm theo thời gian</h3>
                    <p className="mp-panel-sub">Đường nét đứt xanh là mốc đạt chứng chỉ MOS 700/1000</p>
                  </div>
                </div>
                <StudentProgressSvg items={dash?.progress || []} color={info.color} />

                <div style={{ display: 'grid', gap: 8, marginTop: 6 }}>
                  <b style={{ fontSize: '0.88rem' }}>Chủ đề yếu cần ưu tiên ({(dash?.weakObjectives || []).length})</b>
                  {(dash?.weakObjectives || []).length === 0 ? (
                    <p className="muted small" style={{ margin: 0 }}>Chưa có chủ đề yếu (&lt; 60%). Chuyển sang Study Guide để phủ các phần còn hổng!</p>
                  ) : (
                    (dash.weakObjectives as any[]).slice(0, 3).map((w) => (
                      <div key={w.objectiveId} className="mp-remedial-item">
                        <div style={{ flex: 1, minWidth: 0 }}>
                          <span className="mp-obj-chip" style={{ background: info.soft, color: info.ink }}>
                            <span className="sub-pill-dot" style={{ background: info.color }} /> {w.objectiveId}
                          </span>
                          <div style={{ fontSize: '0.84rem', fontWeight: 700, marginTop: 3 }}>{w.titleVi}</div>
                        </div>
                        <span className="mp-status-pill bad">{w.masteryPct}%</span>
                        <button type="button" className="btn sm" onClick={() => launchDrill('training', w.objectiveId, 5)}>Luyện ngay</button>
                      </div>
                    ))
                  )}
                </div>
              </div>
            </div>
          )}

          {/* VIEW 2: Study Guide Objective Tree + Quick Review */}
          {view === 'study-guide' && (
            <div style={{ display: 'grid', gap: 14 }}>
              <div className="mp-panel" style={{ display: 'flex', flexWrap: 'wrap', alignItems: 'center', justifyContent: 'space-between', gap: 12 }}>
                <div>
                  <h3 style={{ margin: 0 }}>Quick Review — Luyện nhanh từ vùng yếu nhất</h3>
                  <p className="mp-panel-sub">Tự động chọn câu hỏi từ các mục tiêu có mức nắm vững thấp nhất hoặc lâu chưa làm.</p>
                </div>
                <div className="row" style={{ gap: 8 }}>
                  <select value={quickCount} onChange={(e) => setQuickCount(Number(e.target.value))} aria-label="Số câu Quick Review" style={{ width: 'auto', height: 36 }}>
                    <option value={5}>5 câu (~7 phút)</option>
                    <option value={10}>10 câu (~15 phút)</option>
                    <option value={15}>15 câu (~22 phút)</option>
                  </select>
                  <button type="button" className="btn sm" onClick={() => launchDrill('training', '', quickCount)}>Bắt đầu Training</button>
                  <button type="button" className="btn ghost sm" onClick={() => launchDrill('testing', '', quickCount)}>Bắt đầu Testing</button>
                </div>
              </div>

              {(guide?.domains || []).map((dom: any) => (
                <div key={dom.domainCode} className="mp-panel">
                  <div className="mp-panel-head">
                    <div>
                      <h3>{dom.domainTitle}</h3>
                      <p className="mp-panel-sub">{dom.objectives.length} mục tiêu kỹ năng MOS</p>
                    </div>
                  </div>
                  <div style={{ display: 'grid', gap: 8 }}>
                    {dom.objectives.map((o: any) => (
                      <div key={o.id} className="mp-remedial-item">
                        <div style={{ flex: 1, minWidth: 0 }}>
                          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                            <span className="mp-obj-chip" style={{ background: info.soft, color: info.ink }}>
                              <span className="sub-pill-dot" style={{ background: info.color }} /> {o.id}
                            </span>
                            <b style={{ fontSize: '0.86rem' }}>{o.titleVi}</b>
                          </div>
                          <div className="row" style={{ gap: 10, marginTop: 5 }}>
                            <div className="obj-bar-track" style={{ height: 6, flex: 1, maxWidth: 220 }}>
                              <div className="obj-bar-fill" style={{ width: `${o.masteryPct}%`, background: o.status === 'ok' ? 'var(--st-ok)' : o.status === 'weak' ? 'var(--st-bad)' : 'var(--st-empty)' }} />
                            </div>
                            <small className="muted">
                              {o.status === 'gap' ? `Còn hổng (${o.taskCount}/3 câu)` : `${o.masteryPct}% (${o.taskCount} câu)`}
                            </small>
                          </div>
                        </div>
                        <div className="row" style={{ gap: 6 }}>
                          <button type="button" className="btn sm" onClick={() => launchDrill('training', o.id, 5)}>Training</button>
                          <button type="button" className="btn ghost sm" onClick={() => launchDrill('testing', o.id, 5)}>Testing</button>
                        </div>
                      </div>
                    ))}
                  </div>
                </div>
              ))}
            </div>
          )}

          {/* VIEW 3: Saved Tests & Completed Tests + Review Missed */}
          {view === 'history' && (
            <div className="mp-chart-grid">
              <div className="mp-panel mp-col-5">
                <div className="mp-panel-head">
                  <div>
                    <h3>Bài đang làm (Saved Tests)</h3>
                    <p className="mp-panel-sub">Tạm dừng &amp; tiếp tục bất cứ lúc nào</p>
                  </div>
                  <span className="pill">{(dash?.savedTests || []).length}</span>
                </div>
                {(dash?.savedTests || []).length === 0 ? (
                  <EmptyState title="Không có bài đang làm dở" hint="Bấm Luyện đúng chỗ yếu hoặc chọn một mục tiêu trong Study Guide để bắt đầu." />
                ) : (
                  <div style={{ display: 'grid', gap: 8 }}>
                    {(dash.savedTests as any[]).map((st) => (
                      <div key={st.id} className="mp-timeline-item" style={{ flexWrap: 'wrap', gap: 8 }}>
                        <div style={{ flex: 1, minWidth: 180 }}>
                          <b style={{ display: 'block' }}>{st.exam_title || st.exam_id}</b>
                          <small className="muted">{String(st.mode || 'training').toUpperCase()} · Đã làm {fmtDuration(st.elapsed_seconds)}</small>
                        </div>
                        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                          <button
                            type="button"
                            className="btn sm"
                            disabled={launchingId === st.id}
                            onClick={() => openInMosPractice(st.id, st.exam_title || st.exam_id)}
                          >
                            {launchingId === st.id ? 'Đang mở...' : 'Mở ngay trong MosPractice'}
                          </button>
                          <button
                            type="button"
                            className="btn ghost sm"
                            onClick={() => downloadSessionPackage(`/api/sessions/${encodeURIComponent(st.id)}/package.mospractice`, st.id, app)}
                          >
                            Tải .mospractice
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>

              <div className="mp-panel mp-col-7">
                <div className="mp-panel-head">
                  <div>
                    <h3>Bài đã hoàn thành (Completed Tests)</h3>
                    <p className="mp-panel-sub">Xem điểm thang 1000 &amp; mở ngay bài Ôn lại câu sai</p>
                  </div>
                  <span className="pill">{(dash?.completedTests || []).length}</span>
                </div>
                {(dash?.completedTests || []).length === 0 ? (
                  <EmptyState title="Chưa có bài thi hoàn thành" hint="Hoàn thành bài luyện hoặc thi thử đầu tiên để xem báo cáo và ôn lại câu sai." />
                ) : (
                  <div style={{ display: 'grid', gap: 8 }}>
                    {(dash.completedTests as any[]).map((ct) => (
                      <div key={ct.id} className="mp-timeline-item">
                        <div>
                          <b style={{ display: 'block' }}>{ct.exam_title || ct.exam_id}</b>
                          <small className="muted">
                            {String(ct.submitted_at || '').slice(0, 10)} · {ct.mode.toUpperCase()} · {fmtDuration(ct.elapsed_seconds)}
                          </small>
                        </div>
                        <div className="row" style={{ gap: 8 }}>
                          <span className={`mp-status-pill ${ct.passed ? 'ok' : 'bad'}`}>
                            {ct.score_1000}/1000 {ct.passed ? '✓ Đạt' : 'Chưa đạt'}
                          </span>
                          {ct.score_1000 < 1000 && (
                            <button type="button" className="btn ghost sm" onClick={() => launchReviewMissed(ct.id)}>
                              Ôn lại câu sai
                            </button>
                          )}
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </div>
          )}
        </>
      )}

      {launchModal && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label="Mở bài trong MosPractice"
          onClick={() => setLaunchModal(null)}
          style={{
            position: 'fixed', inset: 0, zIndex: 1100, background: 'rgba(15, 23, 42, 0.56)',
            display: 'flex', alignItems: 'center', justifyContent: 'center', padding: 16,
          }}
        >
          <div className="card" onClick={(e) => e.stopPropagation()} style={{ width: 'min(520px, 100%)', padding: 20, display: 'grid', gap: 12 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
              <h3 style={{ margin: 0 }}>Đang mở bài trong MosPractice</h3>
              <button type="button" className="btn ghost sm" onClick={() => setLaunchModal(null)}>✕</button>
            </div>
            <p className="muted" style={{ margin: 0, fontSize: 13.5 }}>
              <b>{launchModal.title}</b> ({launchModal.app.toUpperCase()} · {launchModal.mode.toUpperCase()})
            </p>
            <p className="muted" style={{ margin: 0, fontSize: 13, lineHeight: 1.5 }}>
              Nếu trình duyệt hiện hộp thoại hỏi quyền mở <code>MosPractice</code>, hãy bấm <b>Mở (Open)</b>.
              Nếu ứng dụng chưa mở sau vài giây (do trình duyệt chặn hoặc máy chưa cài), bạn có thể chọn một trong các cách dưới đây:
            </p>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <button type="button" className="btn sm" onClick={() => { window.location.href = launchModal.deepLink; }}>
                Thử mở lại trong MosPractice
              </button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => downloadSessionPackage(launchModal.packageUrl, launchModal.attemptId, launchModal.app)}
              >
                Tải gói bài (.mospractice)
              </button>
              <a className="btn ghost sm" href="/tai-add-in">
                Tải MosPractice-Setup.exe
              </a>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
