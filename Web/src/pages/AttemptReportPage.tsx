import { useEffect, useMemo, useState } from 'react';
import { apiFetch } from '../api/client';

interface Criterion { label: string; passed: boolean; detail: string; earned: number; max: number; }
interface SolutionDetail { steps: string[]; notes?: string; commonMistakes?: string[]; shortcuts?: string[]; verified?: boolean; }
interface TaskReport {
  globalIndex: number; projectId: string; projectTitle: string; taskId: string;
  objectiveId: string; prompt: string; passed: boolean; skipped: boolean; flagged: boolean;
  earned: number; max: number; timeSpentSeconds: number;
  criteria: Criterion[]; solution: SolutionDetail;
}
interface ObjectiveReport {
  objectiveId: string; domain: string; nameVi: string; nameEn: string;
  correctTasks: number; totalTasks: number; percent: number; statusLabel: string;
}
export interface AttemptReport {
  attemptId: string; examId: string; examTitle: string; app: 'excel' | 'word' | 'powerpoint';
  examCode: string; mode: string; submittedAt: string; attemptNumber: number;
  score1000: number; passingScore: number; passed: boolean; previousScore1000?: number | null;
  elapsedSeconds: number; durationMinutes: number;
  correctCount: number; incorrectCount: number; skippedCount: number; flaggedCount: number;
  hintsUsed: number; hideSolutions: boolean;
  objectives: ObjectiveReport[]; tasks: TaskReport[]; nextObjectives: ObjectiveReport[];
}

const APP_COLOR: Record<string, string> = { excel: '#107C41', word: '#185ABD', powerpoint: '#C43E1C' };
const APP_LABEL: Record<string, string> = { excel: 'Microsoft Excel', word: 'Microsoft Word', powerpoint: 'Microsoft PowerPoint' };

function fmtDuration(sec: number) {
  if (!sec || sec <= 0) return 'Chưa có';
  const m = Math.floor(sec / 60);
  const s = sec % 60;
  return m > 0 ? `${m} phút ${s} giây` : `${s} giây`;
}

/** Đồng hồ tốc độ điểm 0–1000 kiểu GMetrix với vạch mốc đạt 700, kim hoạt hình (tôn trọng prefers-reduced-motion) và ARIA. */
function ScoreSpeedometer({ score, passMark, passed, delta }: { score: number; passMark: number; passed: boolean; delta?: number | null }) {
  const clamped = Math.max(0, Math.min(1000, score));
  const [animScore, setAnimScore] = useState(clamped);

  useEffect(() => {
    const reduced = typeof window !== 'undefined' && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
    if (reduced) { setAnimScore(clamped); return; }
    let frame = 0;
    const start = performance.now();
    const tick = (now: number) => {
      const t = Math.min(1, (now - start) / 700);
      const ease = 1 - Math.pow(1 - t, 3);
      setAnimScore(Math.round(clamped * ease));
      if (t < 1) frame = requestAnimationFrame(tick);
    };
    frame = requestAnimationFrame(tick);
    return () => cancelAnimationFrame(frame);
  }, [clamped]);

  const cx = 140, cy = 132, r = 104;
  const pt = (val: number, rad = r) => {
    const ang = Math.PI * (1 - val / 1000);
    return { x: cx + rad * Math.cos(ang), y: cy - rad * Math.sin(ang) };
  };
  const arc = (v1: number, v2: number) => {
    const p1 = pt(v1), p2 = pt(v2);
    return `M ${p1.x.toFixed(1)} ${p1.y.toFixed(1)} A ${r} ${r} 0 0 1 ${p2.x.toFixed(1)} ${p2.y.toFixed(1)}`;
  };
  const needle = pt(animScore, r - 18);
  const passIn = pt(passMark, r - 14);
  const passOut = pt(passMark, r + 12);

  return (
    <div
      role="meter"
      aria-label={`Điểm tổng ${clamped} trên 1000, mức đạt ${passMark}, kết quả ${passed ? 'Đạt' : 'Chưa đạt'}`}
      aria-valuemin={0}
      aria-valuemax={1000}
      aria-valuenow={clamped}
      style={{ display: 'flex', flexDirection: 'column', alignItems: 'center' }}
    >
      <svg viewBox="0 0 280 164" width="280" height="164" style={{ maxWidth: '100%' }}>
        <path d={arc(0, 500)} fill="none" stroke="#DC2626" strokeWidth="18" strokeLinecap="butt" opacity="0.85" />
        <path d={arc(500, passMark)} fill="none" stroke="#D97706" strokeWidth="18" strokeLinecap="butt" opacity="0.9" />
        <path d={arc(passMark, 1000)} fill="none" stroke="#107C41" strokeWidth="18" strokeLinecap="butt" opacity="0.9" />
        <line x1={passIn.x} y1={passIn.y} x2={passOut.x} y2={passOut.y} stroke="#111827" strokeWidth="3" />
        <text x={passOut.x + 6} y={passOut.y - 2} fontSize="11" fontWeight="700" fill="currentColor">{passMark} Đạt</text>
        <text x="26" y="150" fontSize="11" fill="#6B7280">0</text>
        <text x="234" y="150" fontSize="11" fill="#6B7280">1000</text>
        <line x1={cx} y1={cy} x2={needle.x} y2={needle.y} stroke="#111827" strokeWidth="4" strokeLinecap="round" />
        <circle cx={cx} cy={cy} r="7" fill="#111827" />
        <text x={cx} y={cy - 26} textAnchor="middle" fontSize="34" fontWeight="800" fill={passed ? '#107C41' : '#C50F1F'}>
          {animScore}
        </text>
        <text x={cx} y={cy - 8} textAnchor="middle" fontSize="12" fill="#6B7280">/ 1000 điểm</text>
      </svg>
      <div style={{ display: 'flex', gap: 8, alignItems: 'center', marginTop: -4 }}>
        <span
          style={{
            padding: '4px 12px', borderRadius: 999, fontWeight: 700, fontSize: '0.88rem',
            background: passed ? 'rgba(16,124,65,0.14)' : 'rgba(197,15,31,0.12)',
            color: passed ? '#107C41' : '#C50F1F',
          }}
        >
          {passed ? '✓ ĐẠT CHUẨN MOS' : '✗ CHƯA ĐẠT'}
        </span>
        {typeof delta === 'number' && (
          <span style={{ fontSize: '0.82rem', fontWeight: 600, color: delta >= 0 ? '#107C41' : '#C50F1F' }}>
            {delta >= 0 ? `▲ +${delta}` : `▼ ${delta}`} so với lần trước
          </span>
        )}
      </div>
    </div>
  );
}

export function AttemptReportPage({
  attemptId,
  onStartStudyGuide,
  onBack,
}: {
  attemptId: string;
  onStartStudyGuide?: (app: string, objectiveId?: string) => void;
  onBack?: () => void;
}) {
  const [report, setReport] = useState<AttemptReport | null>(null);
  const [err, setErr] = useState('');
  const [tab, setTab] = useState<'all' | 'wrong' | 'skipped' | 'flagged' | 'correct'>('all');
  const [objFilter, setObjFilter] = useState('');
  const [expanded, setExpanded] = useState<Record<string, boolean>>({});

  useEffect(() => {
    if (!attemptId) return;
    apiFetch<AttemptReport>(`/api/sessions/${encodeURIComponent(attemptId)}/report`)
      .then((d) => { setReport(d); setErr(''); })
      .catch((e) => setErr(e?.message || 'Không tải được báo cáo kết quả.'));
  }, [attemptId]);

  const filteredTasks = useMemo(() => {
    if (!report) return [];
    return report.tasks.filter((t) => {
      if (objFilter && t.objectiveId !== objFilter) return false;
      if (tab === 'wrong') return !t.passed && !t.skipped;
      if (tab === 'skipped') return t.skipped;
      if (tab === 'flagged') return t.flagged;
      if (tab === 'correct') return t.passed;
      return true;
    });
  }, [report, tab, objFilter]);

  if (err) {
    return (
      <div className="card" style={{ padding: 24 }}>
        <h2>Không tải được báo cáo</h2>
        <p className="muted">{err}</p>
        {onBack && <button className="btn" onClick={onBack}>Quay lại</button>}
      </div>
    );
  }
  if (!report) return <div className="card" style={{ padding: 24 }}>Đang tải báo cáo kết quả...</div>;

  const accent = APP_COLOR[report.app] || '#0F6CBD';
  const totalTasks = Math.max(1, report.tasks.length);
  const accuracy = Math.round((report.correctCount / totalTasks) * 100);
  const avgSec = report.tasks.length > 0 ? Math.round(report.elapsedSeconds / report.tasks.length) : 0;
  const delta = typeof report.previousScore1000 === 'number' ? report.score1000 - report.previousScore1000 : null;

  return (
    <div style={{ display: 'grid', gap: 16, paddingBottom: 32 }}>
      <style>{`
        @media print {
          .no-print { display: none !important; }
          .card { box-shadow: none !important; border: 1px solid #999 !important; break-inside: avoid; }
          body { background: #fff !important; color: #000 !important; }
        }
      `}</style>

      {/* 1. Header */}
      <div className="card" style={{ borderTop: `5px solid ${accent}`, padding: 20 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 12, alignItems: 'center' }}>
          <div>
            <div style={{ display: 'flex', gap: 8, alignItems: 'center', marginBottom: 6 }}>
              <span style={{ background: accent, color: '#fff', padding: '2px 10px', borderRadius: 999, fontSize: '0.78rem', fontWeight: 700 }}>
                {APP_LABEL[report.app]} · {report.examCode}
              </span>
              <span className="pill">{report.mode === 'testing' ? 'Testing' : report.mode === 'assignment' ? 'Bài tập' : 'Training'}</span>
              <span className="muted" style={{ fontSize: '0.82rem' }}>Lần làm #{report.attemptNumber} · {report.submittedAt.slice(0, 16).replace('T', ' ')}</span>
            </div>
            <h1 style={{ margin: 0, fontSize: '1.35rem' }}>{report.examTitle}</h1>
          </div>
          <div className="no-print" style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
            {report.incorrectCount > 0 && (
              <button className="btn" style={{ background: accent, color: '#fff' }} onClick={() => onStartStudyGuide?.(report.app, report.nextObjectives[0]?.objectiveId)}>
                Ôn lại câu sai ({report.incorrectCount})
              </button>
            )}
            <button className="btn ghost" onClick={() => window.print()}>In / PDF</button>
            {onBack && <button className="btn ghost" onClick={onBack}>Quay lại</button>}
          </div>
        </div>
      </div>

      {/* 2. Gauge + Quick KPIs */}
      <div style={{ display: 'grid', gridTemplateColumns: 'minmax(280px, 340px) 1fr', gap: 16 }}>
        <div className="card" style={{ padding: 20, display: 'flex', justifyContent: 'center', alignItems: 'center' }}>
          <ScoreSpeedometer score={report.score1000} passMark={report.passingScore} passed={report.passed} delta={delta} />
        </div>
        <div className="card" style={{ padding: 20, display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 12, alignContent: 'center' }}>
          <div><div className="muted">Đúng / Sai</div><strong style={{ fontSize: '1.35rem', color: '#107C41' }}>{report.correctCount}</strong> / <strong style={{ fontSize: '1.35rem', color: '#C50F1F' }}>{report.incorrectCount}</strong></div>
          <div><div className="muted">Bỏ trống / Đánh dấu</div><strong style={{ fontSize: '1.25rem' }}>{report.skippedCount} / {report.flaggedCount}</strong></div>
          <div><div className="muted">Độ chính xác</div><strong style={{ fontSize: '1.35rem' }}>{accuracy}%</strong></div>
          <div><div className="muted">Thời gian dùng</div><strong>{fmtDuration(report.elapsedSeconds)}</strong><div className="muted" style={{ fontSize: '0.78rem' }}>Giới hạn {report.durationMinutes} phút</div></div>
          <div><div className="muted">Trung bình / câu</div><strong>{fmtDuration(avgSec)}</strong></div>
          <div><div className="muted">Gợi ý đã dùng</div><strong>{report.hintsUsed}</strong></div>
        </div>
      </div>

      {/* 3. Skills / Objectives Breakdown */}
      {report.objectives.length > 0 && (
        <div className="card" style={{ padding: 20 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
            <h2 style={{ margin: 0, fontSize: '1.1rem' }}>Kỹ năng & Mục tiêu MOS (xếp từ yếu nhất)</h2>
            {objFilter && <button className="btn ghost sm" onClick={() => setObjFilter('')}>Bỏ lọc mục tiêu ({objFilter})</button>}
          </div>
          <div style={{ display: 'grid', gap: 10 }}>
            {report.objectives.map((o) => {
              const barColor = o.percent >= 80 ? '#107C41' : o.percent >= 60 ? '#D97706' : '#C50F1F';
              const icon = o.percent >= 80 ? '✓' : o.percent >= 60 ? '⚠' : '✗';
              return (
                <div
                  key={o.objectiveId}
                  onClick={() => setObjFilter(objFilter === o.objectiveId ? '' : o.objectiveId)}
                  style={{
                    padding: '10px 12px', borderRadius: 10, cursor: 'pointer',
                    border: objFilter === o.objectiveId ? `2px solid ${accent}` : '1px solid var(--border, #e5e7eb)',
                    display: 'grid', gridTemplateColumns: '1fr 160px auto', gap: 12, alignItems: 'center',
                  }}
                >
                  <div>
                    <div style={{ fontWeight: 700 }}>{o.objectiveId} · {o.nameVi}</div>
                    {o.nameEn && <div className="muted" style={{ fontSize: '0.8rem' }}>{o.domain} · {o.nameEn}</div>}
                  </div>
                  <div>
                    <div style={{ height: 8, background: '#e5e7eb', borderRadius: 99, overflow: 'hidden' }}>
                      <div style={{ width: `${o.percent}%`, height: '100%', background: barColor }} />
                    </div>
                    <div style={{ fontSize: '0.8rem', marginTop: 4, color: barColor, fontWeight: 600 }}>
                      {icon} {o.statusLabel} · {o.percent}% ({o.correctTasks}/{o.totalTasks} câu)
                    </div>
                  </div>
                  <button
                    className="btn ghost sm no-print"
                    onClick={(e) => { e.stopPropagation(); onStartStudyGuide?.(report.app, o.objectiveId); }}
                  >
                    Luyện mục tiêu này
                  </button>
                </div>
              );
            })}
          </div>
        </div>
      )}

      {/* 4. Full Task List (no truncation) */}
      {report.tasks.length > 0 && (
        <div className="card" style={{ padding: 20 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginBottom: 12 }}>
            <h2 style={{ margin: 0, fontSize: '1.1rem' }}>Chi tiết từng câu ({filteredTasks.length}/{report.tasks.length})</h2>
            <div className="no-print" style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
              {([
                ['all', `Tất cả (${report.tasks.length})`],
                ['wrong', `Sai (${report.incorrectCount})`],
                ['skipped', `Bỏ trống (${report.skippedCount})`],
                ['flagged', `Đánh dấu (${report.flaggedCount})`],
                ['correct', `Đúng (${report.correctCount})`],
              ] as const).map(([k, lbl]) => (
                <button key={k} className={`btn sm ${tab === k ? '' : 'ghost'}`} onClick={() => setTab(k)}>{lbl}</button>
              ))}
            </div>
          </div>

          <div style={{ display: 'grid', gap: 10 }}>
            {filteredTasks.map((t) => {
              const key = `${t.projectId}:${t.taskId}:${t.globalIndex}`;
              const isOpen = !!expanded[key];
              return (
                <div key={key} style={{ border: '1px solid var(--border, #e5e7eb)', borderRadius: 10, padding: 12 }}>
                  <div
                    onClick={() => setExpanded((p) => ({ ...p, [key]: !p[key] }))}
                    style={{ display: 'flex', justifyContent: 'space-between', gap: 12, cursor: 'pointer', alignItems: 'center' }}
                  >
                    <div>
                      <strong style={{ color: t.passed ? '#107C41' : '#C50F1F', marginRight: 8 }}>
                        {t.passed ? '✓ Đạt' : t.skipped ? '○ Bỏ trống' : '✗ Chưa đạt'}
                      </strong>
                      <strong>Câu {t.globalIndex}</strong>
                      <span className="muted" style={{ marginLeft: 8, fontSize: '0.84rem' }}>{t.projectTitle} · {t.objectiveId}</span>
                      <div style={{ marginTop: 4 }}>{t.prompt}</div>
                    </div>
                    <div style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                      <strong>{t.earned}/{t.max} đ</strong>
                      <div className="muted" style={{ fontSize: '0.8rem' }}>{isOpen ? '▲ Thu gọn' : '▼ Xem lời giải'}</div>
                    </div>
                  </div>

                  {isOpen && (
                    <div style={{ marginTop: 12, paddingTop: 12, borderTop: '1px dashed var(--border, #e5e7eb)', display: 'grid', gap: 10 }}>
                      {t.criteria.length > 0 && (
                        <div>
                          <strong>Bạn đã làm (Tiêu chí chấm):</strong>
                          <ul style={{ margin: '6px 0 0 18px', padding: 0 }}>
                            {t.criteria.map((c, ci) => (
                              <li key={ci} style={{ color: c.passed ? '#107C41' : '#C50F1F', marginBottom: 4 }}>
                                <b>{c.passed ? '✓' : '✗'} {c.label}:</b> {c.detail}
                              </li>
                            ))}
                          </ul>
                        </div>
                      )}
                      {!report.hideSolutions && t.solution?.steps?.length > 0 && (
                        <div style={{ background: 'rgba(15,108,189,0.06)', padding: 12, borderRadius: 8 }}>
                          <strong>Lời giải chi tiết (Solution):</strong>
                          <ol style={{ margin: '6px 0 0 20px' }}>
                            {t.solution.steps.map((s, si) => <li key={si} style={{ marginBottom: 4 }}>{s}</li>)}
                          </ol>
                          {t.solution.shortcuts && t.solution.shortcuts.length > 0 && (
                            <div style={{ marginTop: 6, fontSize: '0.86rem' }}><b>Phím tắt:</b> {t.solution.shortcuts.join(' · ')}</div>
                          )}
                          {t.solution.notes && (
                            <div style={{ marginTop: 4, fontSize: '0.86rem' }}><b>Lưu ý:</b> {t.solution.notes}</div>
                          )}
                          {t.solution.commonMistakes && t.solution.commonMistakes.length > 0 && (
                            <div style={{ marginTop: 4, fontSize: '0.86rem', color: '#B45309' }}><b>Lỗi thường gặp:</b> {t.solution.commonMistakes.join('; ')}</div>
                          )}
                        </div>
                      )}
                    </div>
                  )}
                </div>
              );
            })}
          </div>
        </div>
      )}

      {/* 5. Footer: 3 recommended next objectives */}
      {report.nextObjectives.length > 0 && (
        <div className="card no-print" style={{ padding: 18, display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12 }}>
          <div>
            <strong>3 mục tiêu nên ôn tiếp theo:</strong>
            <div className="muted" style={{ marginTop: 4 }}>
              {report.nextObjectives.map((o) => `${o.objectiveId} (${o.percent}%)`).join('  ·  ')}
            </div>
          </div>
          <button className="btn" style={{ background: accent, color: '#fff' }} onClick={() => onStartStudyGuide?.(report.app, report.nextObjectives[0]?.objectiveId)}>
            Tạo Study Guide ngay
          </button>
        </div>
      )}
    </div>
  );
}
