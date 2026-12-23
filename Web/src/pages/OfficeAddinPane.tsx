import React, { useEffect, useMemo, useState } from 'react';
import '../styles/addin-pane.css';
import { apiFetch } from '../api/client';
import {
  captureOfficeDocumentBlob,
  checkHostExamMatch,
  detectOfficeHost,
  detectOfficeTheme,
  normalizeExamApp,
  OFFICE_SUBJECTS,
  OfficeHostApp,
} from '../utils/officeHost';

interface PaneExamItem {
  id: string;
  title: string;
  app: OfficeHostApp;
  durationMinutes: number;
  taskCount: number;
  tasks: { id: string; text: string; objective?: string; hint?: string }[];
}

const BUILTIN_PREVIEW_EXAMS: PaneExamItem[] = [
  {
    id: 'mo210-sample-1',
    title: 'Đề thi thử MOS Excel MO-210 — Đề 1',
    app: 'excel',
    durationMinutes: 50,
    taskCount: 35,
    tasks: [
      { id: 'p1t1', objective: 'MO210.4.2', text: 'Tại sheet SalesQ1, ô D6, viết công thức SUM tính tổng cột Thành tiền (D3:D5).', hint: 'Nhập =SUM(D3:D5)' },
      { id: 'p1t2', objective: 'MO210.2.2', text: 'Gộp và căn giữa vùng A1:D1 trên sheet SalesQ1, đồng thời in đậm tiêu đề.', hint: 'Chọn A1:D1 > Merge & Center > Bold' },
      { id: 'p1t3', objective: 'MO210.3.1', text: 'Chuyển vùng A2:D5 thành Excel Table có tên Bang1.', hint: 'Insert > Table > đặt tên Bang1' },
    ],
  },
  {
    id: 'mo110-sample-1',
    title: 'Đề thi thử MOS Word MO-110 — Đề 1',
    app: 'word',
    durationMinutes: 50,
    taskCount: 35,
    tasks: [
      { id: 'p1t1', objective: 'MO110.2.2', text: 'Áp dụng kiểu Heading 1 cho tiêu đề chính của tài liệu.', hint: 'Home > Styles > Heading 1' },
      { id: 'p1t2', objective: 'MO110.1.2', text: 'Chuyển hướng trang của tài liệu sang ngang (Landscape).', hint: 'Layout > Orientation > Landscape' },
      { id: 'p1t3', objective: 'MO110.4.2', text: 'Chèn mục lục tự động (Table of Contents) vào đầu tài liệu.', hint: 'References > Table of Contents' },
    ],
  },
  {
    id: 'mo310-sample-1',
    title: 'Đề thi thử MOS PowerPoint MO-310 — Đề 1',
    app: 'powerpoint',
    durationMinutes: 50,
    taskCount: 35,
    tasks: [
      { id: 'p1t1', objective: 'MO310.1.2', text: 'Đổi kích thước trang chiếu (Slide Size) sang Widescreen (16:9).', hint: 'Design > Slide Size > Widescreen (16:9)' },
      { id: 'p1t2', objective: 'MO310.2.2', text: 'Ẩn slide số 3 (Hide Slide) để không trình chiếu phần phụ lục.', hint: 'Chuột phải slide 3 > Hide Slide' },
      { id: 'p1t3', objective: 'MO310.5.1', text: 'Áp dụng hiệu ứng chuyển cảnh Fade cho slide 2.', hint: 'Transitions > Fade' },
    ],
  },
];

export function OfficeAddinPane() {
  const initialDetect = useMemo(() => detectOfficeHost(), []);
  const [hostApp, setHostApp] = useState<OfficeHostApp>(initialDetect.host);
  const [inOffice, setInOffice] = useState<boolean>(initialDetect.inOffice);
  const [paneTheme, setPaneTheme] = useState<'light' | 'dark'>(() => detectOfficeTheme());
  const [showOtherSubjects, setShowOtherSubjects] = useState(false);

  const [exams, setExams] = useState<PaneExamItem[]>(BUILTIN_PREVIEW_EXAMS);
  const [activeExam, setActiveExam] = useState<PaneExamItem | null>(null);
  const [mismatchNotice, setMismatchNotice] = useState<{ reason: string; openHint: string; targetApp: OfficeHostApp } | null>(null);

  const [mode, setMode] = useState<'training' | 'testing'>('training');
  const [taskIdx, setTaskIdx] = useState(0);
  const [secondsLeft, setSecondsLeft] = useState(50 * 60);
  const [doneMap, setDoneMap] = useState<Record<string, boolean>>({});
  const [flagMap, setFlagMap] = useState<Record<string, boolean>>({});
  const [feedback, setFeedback] = useState<{ kind: 'ok' | 'err' | 'warn'; text: string } | null>(null);
  const [grading, setGrading] = useState(false);

  // Detect real Office.js host & theme when loaded inside Excel / Word / PowerPoint
  useEffect(() => {
    const Office = (window as any).Office;
    if (Office?.onReady) {
      Office.onReady(() => {
        const det = detectOfficeHost();
        setHostApp(det.host);
        setInOffice(det.inOffice);
        setPaneTheme(detectOfficeTheme());
      });
    }
    // Load community/public exams from backend (merge with builtin 3-subject samples)
    apiFetch<any>('/api/community/exams?app=all')
      .then((d) => {
        const remote = (d?.items || []).map((x: any) => ({
          id: x.exam_id,
          title: x.title,
          app: normalizeExamApp(x.app, x.title),
          durationMinutes: 50,
          taskCount: 35,
          tasks: BUILTIN_PREVIEW_EXAMS.find((b) => b.app === normalizeExamApp(x.app, x.title))?.tasks || BUILTIN_PREVIEW_EXAMS[0].tasks,
        }));
        if (remote.length > 0) {
          const seen = new Set(BUILTIN_PREVIEW_EXAMS.map((b) => b.id));
          setExams([...BUILTIN_PREVIEW_EXAMS, ...remote.filter((r: PaneExamItem) => !seen.has(r.id))]);
        }
      })
      .catch(() => {});
  }, []);

  // Countdown timer in Testing mode
  useEffect(() => {
    if (!activeExam || mode !== 'testing') return;
    const t = window.setInterval(() => setSecondsLeft((s) => (s > 0 ? s - 1 : 0)), 1000);
    return () => window.clearInterval(t);
  }, [activeExam, mode]);

  const activeSubject: OfficeHostApp = activeExam ? activeExam.app : hostApp;
  const subjMeta = OFFICE_SUBJECTS[activeSubject];
  const hostMeta = OFFICE_SUBJECTS[hostApp];

  const visibleExams = useMemo(
    () => (showOtherSubjects ? exams : exams.filter((e) => e.app === hostApp)),
    [exams, showOtherSubjects, hostApp],
  );

  function selectExam(exam: PaneExamItem) {
    const chk = checkHostExamMatch(hostApp, exam.app);
    if (!chk.allowed) {
      setMismatchNotice({
        reason: chk.reason || 'Đề không khớp với ứng dụng Office hiện tại.',
        openHint: chk.openHint || OFFICE_SUBJECTS[exam.app].openAppHint,
        targetApp: exam.app,
      });
      return;
    }
    setMismatchNotice(null);
    setActiveExam(exam);
    setTaskIdx(0);
    setSecondsLeft((exam.durationMinutes || 50) * 60);
    setDoneMap({});
    setFlagMap({});
    setFeedback(null);
  }

  async function checkCurrentTask() {
    if (!activeExam) return;
    const task = activeExam.tasks[taskIdx];
    if (!task) return;
    setGrading(true);
    setFeedback(null);
    try {
      if (!inOffice) {
        setFeedback({
          kind: 'warn',
          text: `Đang ở chế độ xem trước trình duyệt (${hostMeta.name}). Khi mở trong Office thật, nút này chụp ${hostMeta.docNoun} qua getFileAsync và chấm tự động bằng ExamEngine.`,
        });
        return;
      }
      const blob = await captureOfficeDocumentBlob();
      const ext = activeExam.app === 'word' ? '.docx' : activeExam.app === 'powerpoint' ? '.pptx' : '.xlsx';
      const fd = new FormData();
      fd.append('file', blob, `snapshot${ext}`);
      fd.append('app', activeExam.app);
      fd.append('examId', activeExam.id);
      fd.append('taskId', task.id);
      const res = await apiFetch<any>('/api/lms/self/test-excel-task', { method: 'POST', body: fd });
      const ok = Boolean(res?.result?.correct);
      setDoneMap((m) => ({ ...m, [task.id]: ok }));
      setFeedback({
        kind: ok ? 'ok' : 'err',
        text: ok ? `Đạt câu ${taskIdx + 1} (${task.objective || subjMeta.examCode}).` : 'Chưa đạt hết tiêu chí. Hãy kiểm tra lại thao tác và chấm lại.',
      });
    } catch (e: any) {
      setFeedback({ kind: 'err', text: e.message || 'Không thể chấm câu lúc này. Hãy thử lại.' });
    } finally {
      setGrading(false);
    }
  }

  const mm = String(Math.floor(secondsLeft / 60)).padStart(2, '0');
  const ss = String(secondsLeft % 60).padStart(2, '0');
  const currentTask = activeExam?.tasks[taskIdx];
  const doneCount = activeExam ? activeExam.tasks.filter((t) => doneMap[t.id]).length : 0;
  const pct = activeExam ? Math.round((doneCount / Math.max(1, activeExam.tasks.length)) * 100) : 0;

  return (
    <div className="mp-pane" data-pane-subject={activeSubject} data-pane-theme={paneTheme}>
      <header className="mp-pane-head">
        <div className="mp-pane-head-row">
          <span className="mp-pane-badge">
            <span>{subjMeta.badgeText}</span>
            <span>{subjMeta.name} · {subjMeta.examCode}</span>
          </span>
          <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
            {activeExam && (
              <span className="mp-pane-timer" aria-label="Đồng hồ">{mm}:{ss}</span>
            )}
            <button
              type="button"
              className="mp-pane-btn"
              style={{ padding: '3px 8px', fontSize: 11, background: 'rgba(255,255,255,0.18)', color: '#fff', border: 'none' }}
              onClick={() => setPaneTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
              title="Chuyển giao diện Sáng/Tối"
            >
              {paneTheme === 'dark' ? 'Sáng' : 'Tối'}
            </button>
          </div>
        </div>

        {activeExam ? (
          <>
            <div style={{ fontWeight: 700, fontSize: 14, lineHeight: 1.3 }}>{activeExam.title}</div>
            <div className="mp-pane-head-row" style={{ fontSize: 12, opacity: 0.92 }}>
              <span>{mode === 'training' ? 'Training Mode' : 'Testing Mode'} · Câu {taskIdx + 1}/{activeExam.tasks.length}</span>
              <span>Hoàn thành {doneCount}/{activeExam.tasks.length}</span>
            </div>
            <div className="mp-pane-progress" aria-label="Tiến độ bài làm">
              <i style={{ width: `${pct}%` }} />
            </div>
          </>
        ) : (
          <div style={{ fontSize: 12.5, opacity: 0.92 }}>
            Ứng dụng đang mở: <b>{hostMeta.name}</b> ({hostMeta.docNoun})
          </div>
        )}
      </header>

      <main className="mp-pane-body">
        {!inOffice && !activeExam && (
          <div className="mp-pane-card" style={{ gap: 6 }}>
            <div style={{ fontSize: 12, fontWeight: 700, color: 'var(--pane-muted)' }}>
              Mô phỏng ứng dụng chủ (xem trước trên trình duyệt):
            </div>
            <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
              {(['excel', 'word', 'powerpoint'] as OfficeHostApp[]).map((h) => (
                <button
                  key={h}
                  type="button"
                  className={`mp-pane-btn ${hostApp === h ? 'primary' : ''}`}
                  style={{ padding: '4px 10px', fontSize: 12 }}
                  onClick={() => { setHostApp(h); setMismatchNotice(null); }}
                >
                  {OFFICE_SUBJECTS[h].name.replace('Microsoft ', '')}
                </button>
              ))}
            </div>
          </div>
        )}

        {mismatchNotice && (
          <div className="mp-pane-alert warn" role="alert">
            <b>Không thể mở đề khác môn</b>
            <div style={{ marginTop: 4 }}>{mismatchNotice.reason}</div>
            <div style={{ marginTop: 4 }}>{mismatchNotice.openHint}</div>
            <div style={{ marginTop: 8 }}>
              <button type="button" className="mp-pane-btn" onClick={() => setMismatchNotice(null)}>
                Đã hiểu
              </button>
            </div>
          </div>
        )}

        {!activeExam ? (
          <>
            <div className="mp-pane-head-row" style={{ padding: '0 2px' }}>
              <b style={{ fontSize: 13 }}>Đề thi {hostMeta.examCode}</b>
              <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12, cursor: 'pointer', color: 'var(--pane-muted)' }}>
                <input
                  type="checkbox"
                  checked={showOtherSubjects}
                  onChange={(e) => setShowOtherSubjects(e.target.checked)}
                />
                <span>Hiện cả môn khác</span>
              </label>
            </div>

            {visibleExams.map((ex) => {
              const locked = ex.app !== hostApp;
              const m = OFFICE_SUBJECTS[ex.app];
              return (
                <button
                  key={ex.id}
                  type="button"
                  className={`mp-pane-exam-item ${locked ? 'locked' : ''}`}
                  onClick={() => selectExam(ex)}
                >
                  <div className="mp-pane-head-row">
                    <span className={`mp-pane-chip ${ex.app}`}>{m.examCode} · {m.name.replace('Microsoft ', '')}</span>
                    {locked && (
                      <span style={{ fontSize: 11, fontWeight: 700, color: 'var(--pane-warn)' }}>
                        Khóa (mở trong {m.name.replace('Microsoft ', '')})
                      </span>
                    )}
                  </div>
                  <b style={{ fontSize: 13.5 }}>{ex.title}</b>
                  <span style={{ fontSize: 12, color: 'var(--pane-muted)' }}>
                    {ex.taskCount} câu · {ex.durationMinutes} phút
                  </span>
                </button>
              );
            })}
          </>
        ) : (
          <>
            <div className="mp-pane-head-row">
              <div style={{ display: 'flex', gap: 6 }}>
                <button
                  type="button"
                  className={`mp-pane-btn ${mode === 'training' ? 'primary' : ''}`}
                  style={{ padding: '4px 10px', fontSize: 12 }}
                  onClick={() => setMode('training')}
                >
                  Training
                </button>
                <button
                  type="button"
                  className={`mp-pane-btn ${mode === 'testing' ? 'primary' : ''}`}
                  style={{ padding: '4px 10px', fontSize: 12 }}
                  onClick={() => setMode('testing')}
                >
                  Testing (50p)
                </button>
              </div>
              <button
                type="button"
                className="mp-pane-btn"
                style={{ padding: '4px 10px', fontSize: 12 }}
                onClick={() => setActiveExam(null)}
              >
                Đổi đề
              </button>
            </div>

            {currentTask && (
              <div className="mp-pane-card">
                <div className="mp-pane-head-row">
                  <span className={`mp-pane-chip ${activeSubject}`}>{currentTask.objective || subjMeta.examCode}</span>
                  {flagMap[currentTask.id] && <span style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--pane-warn)' }}>Đã đánh dấu</span>}
                </div>
                <p style={{ margin: '4px 0', fontSize: 14, lineHeight: 1.5 }}>{currentTask.text}</p>
                {mode === 'training' && currentTask.hint && (
                  <div style={{ fontSize: 12, color: 'var(--pane-muted)', padding: '6px 8px', borderRadius: 6, background: 'var(--pane-accent-soft)' }}>
                    <b>Gợi ý:</b> {currentTask.hint}
                  </div>
                )}
              </div>
            )}

            {feedback && (
              <div className={`mp-pane-alert ${feedback.kind}`} role="status">
                {feedback.text}
              </div>
            )}
          </>
        )}
      </main>

      {activeExam && currentTask && (
        <footer className="mp-pane-footer">
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 6 }}>
            <button
              type="button"
              className="mp-pane-btn"
              disabled={taskIdx === 0}
              onClick={() => { setTaskIdx((i) => Math.max(0, i - 1)); setFeedback(null); }}
            >
              ← Câu trước
            </button>
            <button
              type="button"
              className="mp-pane-btn"
              disabled={taskIdx >= activeExam.tasks.length - 1}
              onClick={() => { setTaskIdx((i) => Math.min(activeExam.tasks.length - 1, i + 1)); setFeedback(null); }}
            >
              Câu sau →
            </button>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: mode === 'training' ? '1fr auto' : '1fr', gap: 6 }}>
            {mode === 'training' && (
              <button type="button" className="mp-pane-btn primary" disabled={grading} onClick={checkCurrentTask}>
                {grading ? 'Đang chấm...' : 'Kiểm tra câu này'}
              </button>
            )}
            <button
              type="button"
              className="mp-pane-btn"
              onClick={() => setFlagMap((m) => ({ ...m, [currentTask.id]: !m[currentTask.id] }))}
            >
              {flagMap[currentTask.id] ? 'Bỏ đánh dấu' : 'Đánh dấu'}
            </button>
          </div>
        </footer>
      )}
    </div>
  );
}
