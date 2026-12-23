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
import { ExamBarHeader } from '../components/examBar/ExamBarHeader';
import { ExamBarTaskNav } from '../components/examBar/ExamBarTaskNav';
import { ExamBarActionBar } from '../components/examBar/ExamBarActionBar';
import { BarLayout, ExamMode, SharedExamItem, TaskGradeBadge } from '../components/examBar/types';

const BUILTIN_PREVIEW_EXAMS: SharedExamItem[] = [
  {
    id: 'mo210-sample-1',
    title: 'Đề thi thử MOS Excel MO-210 — Đề mẫu 1',
    app: 'excel',
    durationMinutes: 50,
    taskCount: 5,
    overview: 'Hoàn thành 5 yêu cầu MOS Excel MO-210 cho bảng tính SalesQ1 (công thức, định dạng, bảng).',
    attachments: [{ name: 'SalesQ1_starter.xlsx' }],
    tasks: [
      { id: 'p1t1', objective: 'MO210.4.2', text: 'Tại sheet SalesQ1, ô D6, viết công thức SUM tính tổng cột Thành tiền (D3:D5).', hint: 'Nhập =SUM(D3:D5)', solution: 'Chọn ô D6 trên sheet SalesQ1, gõ =SUM(D3:D5) và nhấn Enter.' },
      { id: 'p1t2', objective: 'MO210.2.2', text: 'Gộp và căn giữa vùng A1:D1 trên sheet SalesQ1, đồng thời in đậm tiêu đề.', hint: 'Chọn A1:D1 > Home > Merge & Center > Bold', solution: 'Bôi đen A1:D1, bấm Merge & Center và Bold.' },
      { id: 'p1t3', objective: 'MO210.3.1', text: 'Chuyển vùng A2:D5 thành Excel Table có tên Bang1.', hint: 'Insert > Table > đổi Table Name thành Bang1', solution: 'Chọn A2:D5 > Insert > Table > OK > nhập Bang1 ở ô Table Name.' },
      { id: 'p1t4', objective: 'MO210.4.2', text: 'Tại ô D7, dùng hàm AVERAGE tính giá trị trung bình của D3:D5.', hint: 'Nhập =AVERAGE(D3:D5)', solution: 'Chọn ô D7 và nhập =AVERAGE(D3:D5).' },
      { id: 'p1t5', objective: 'MO210.1.4', text: 'Thiết lập hướng trang in ngang (Landscape) cho sheet SalesQ1.', hint: 'Page Layout > Orientation > Landscape', solution: 'Mở thẻ Page Layout > Orientation > chọn Landscape.' },
    ],
  },
  {
    id: 'mo110-sample-1',
    title: 'Đề thi thử MOS Word MO-110 — Đề mẫu 1',
    app: 'word',
    durationMinutes: 50,
    taskCount: 3,
    overview: 'Hoàn thành các yêu cầu MOS Word MO-110 cho tài liệu Báo cáo chuyển đổi số.',
    attachments: [{ name: 'mo110-s1-p1.docx' }],
    tasks: [
      { id: 'p1t1', objective: 'MO110.2.2', text: 'Áp dụng kiểu Heading 1 cho tiêu đề chính của tài liệu.', hint: 'Home > Styles > Heading 1', solution: 'Đặt con trỏ ở đoạn tiêu đề chính, chọn Heading 1 trong nhóm Styles.' },
      { id: 'p1t2', objective: 'MO110.1.2', text: 'Chuyển hướng trang của tài liệu sang ngang (Landscape).', hint: 'Layout > Orientation > Landscape', solution: 'Vào thẻ Layout > Orientation > Landscape.' },
      { id: 'p1t3', objective: 'MO110.4.2', text: 'Chèn mục lục tự động (Table of Contents) vào đầu tài liệu.', hint: 'References > Table of Contents', solution: 'Đặt con trỏ đầu tài liệu > References > Table of Contents > Automatic Table 1.' },
    ],
  },
  {
    id: 'mo310-sample-1',
    title: 'Đề thi thử MOS PowerPoint MO-310 — Đề mẫu 1',
    app: 'powerpoint',
    durationMinutes: 50,
    taskCount: 3,
    overview: 'Hoàn thành các yêu cầu MOS PowerPoint MO-310 cho bài trình chiếu Giới thiệu sản phẩm mới.',
    attachments: [{ name: 'mo310-s1-p1.pptx' }],
    tasks: [
      { id: 'p1t1', objective: 'MO310.1.2', text: 'Đổi kích thước trang chiếu (Slide Size) sang Widescreen (16:9).', hint: 'Design > Slide Size > Widescreen (16:9)', solution: 'Vào thẻ Design > Slide Size > chọn Widescreen (16:9).' },
      { id: 'p1t2', objective: 'MO310.2.2', text: 'Ẩn slide số 3 (Hide Slide) để không trình chiếu phần phụ lục.', hint: 'Chuột phải slide 3 > Hide Slide', solution: 'Trong ngăn thumbnail bên trái, chuột phải slide 3 > chọn Hide Slide.' },
      { id: 'p1t3', objective: 'MO310.5.1', text: 'Áp dụng hiệu ứng chuyển cảnh Fade cho slide 2.', hint: 'Transitions > Fade', solution: 'Chọn slide 2 > thẻ Transitions > chọn Fade.' },
    ],
  },
];

function detectInitialLayout(): BarLayout {
  if (typeof window === 'undefined') return 'right';
  const q = new URLSearchParams(window.location.search).get('layout');
  if (q === 'bottom' || q === 'right') return q;
  return window.innerWidth >= 720 ? 'bottom' : 'right';
}

export function OfficeAddinPane() {
  const initialDetect = useMemo(() => detectOfficeHost(), []);
  const [hostApp, setHostApp] = useState<OfficeHostApp>(initialDetect.host);
  const [inOffice, setInOffice] = useState<boolean>(initialDetect.inOffice);
  const [paneTheme, setPaneTheme] = useState<'light' | 'dark'>(() => {
    const qTheme = typeof window !== 'undefined' ? new URLSearchParams(window.location.search).get('theme') : null;
    if (qTheme === 'dark' || qTheme === 'light') return qTheme;
    return detectOfficeTheme();
  });
  const [layout, setLayout] = useState<BarLayout>(detectInitialLayout);
  const [showOtherSubjects, setShowOtherSubjects] = useState(false);

  const [exams, setExams] = useState<SharedExamItem[]>(BUILTIN_PREVIEW_EXAMS);
  const [selectedMode, setSelectedMode] = useState<ExamMode>(() => {
    const qm = typeof window !== 'undefined' ? new URLSearchParams(window.location.search).get('mode') : null;
    return qm === 'testing' ? 'testing' : 'training';
  });
  const [activeExam, setActiveExam] = useState<SharedExamItem | null>(null);
  const [lockedMode, setLockedMode] = useState<ExamMode>('training');
  const [mismatchNotice, setMismatchNotice] = useState<{ reason: string; openHint: string } | null>(null);

  const [activeTab, setActiveTab] = useState<number>(1); // 0 = Tổng quan, 1..N = Câu
  const [fontScale, setFontScale] = useState<number>(1);
  const [remainingSec, setRemainingSec] = useState(50 * 60);
  const [elapsedSec, setElapsedSec] = useState(0);
  const [doneMap, setDoneMap] = useState<Record<string, boolean>>({});
  const [flagMap, setFlagMap] = useState<Record<string, boolean>>({});
  const [gradeMap, setGradeMap] = useState<Record<string, TaskGradeBadge>>({});
  const [grading, setGrading] = useState(false);
  const [notice, setNotice] = useState<{ kind: 'ok' | 'err' | 'warn'; text: string } | null>(null);
  const [showHelp, setShowHelp] = useState(false);
  const [report1000, setReport1000] = useState<{ score: number; passed: boolean; missedIds: string[] } | null>(null);

  useEffect(() => {
    const onResize = () => {
      const q = new URLSearchParams(window.location.search).get('layout');
      if (q === 'bottom' || q === 'right') return;
      setLayout(window.innerWidth >= 720 ? 'bottom' : 'right');
    };
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
  }, []);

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
    apiFetch<any>('/api/community/exams?app=all')
      .then((d) => {
        const remote = (d?.items || []).map((x: any) => {
          const app = normalizeExamApp(x.app, x.title);
          const fallback = BUILTIN_PREVIEW_EXAMS.find((b) => b.app === app) || BUILTIN_PREVIEW_EXAMS[0];
          return {
            id: x.exam_id,
            title: x.title,
            app,
            durationMinutes: 50,
            taskCount: fallback.tasks.length,
            overview: fallback.overview,
            tasks: fallback.tasks,
          } as SharedExamItem;
        });
        if (remote.length > 0) {
          const seen = new Set(BUILTIN_PREVIEW_EXAMS.map((b) => b.id));
          setExams([...BUILTIN_PREVIEW_EXAMS, ...remote.filter((r: SharedExamItem) => !seen.has(r.id))]);
        }
      })
      .catch(() => {});
  }, []);

  // Clock: Testing counts down, Training counts up (NEVER countdown in Training)
  useEffect(() => {
    if (!activeExam || report1000) return;
    const t = window.setInterval(() => {
      setElapsedSec((e) => e + 1);
      if (lockedMode === 'testing') {
        setRemainingSec((s) => (s > 0 ? s - 1 : 0));
      }
    }, 1000);
    return () => window.clearInterval(t);
  }, [activeExam, lockedMode, report1000]);

  // Keyboard shortcuts (Alt+ArrowLeft/Right, Alt+F, Alt+D)
  useEffect(() => {
    if (!activeExam) return;
    const onKey = (e: KeyboardEvent) => {
      if (!e.altKey) return;
      if (e.key === 'ArrowLeft') { e.preventDefault(); setActiveTab((i) => Math.max(0, i - 1)); }
      else if (e.key === 'ArrowRight') { e.preventDefault(); setActiveTab((i) => Math.min(activeExam.tasks.length, i + 1)); }
      else if (e.key.toLowerCase() === 'f' && activeTab > 0) {
        e.preventDefault();
        const tid = activeExam.tasks[activeTab - 1].id;
        setFlagMap((m) => ({ ...m, [tid]: !m[tid] }));
      } else if (e.key.toLowerCase() === 'd' && activeTab > 0) {
        e.preventDefault();
        const tid = activeExam.tasks[activeTab - 1].id;
        setDoneMap((m) => ({ ...m, [tid]: !m[tid] }));
      }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [activeExam, activeTab]);

  const activeSubject: OfficeHostApp = activeExam ? activeExam.app : hostApp;
  const hostMeta = OFFICE_SUBJECTS[hostApp];
  const visibleExams = useMemo(
    () => (showOtherSubjects ? exams : exams.filter((e) => e.app === hostApp)),
    [exams, hostApp, showOtherSubjects],
  );

  const startExam = (ex: SharedExamItem) => {
    const check = checkHostExamMatch(hostApp, ex.app);
    if (!check.allowed) {
      setMismatchNotice({ reason: check.reason || '', openHint: check.openHint || '' });
      return;
    }
    setMismatchNotice(null);
    setActiveExam(ex);
    setLockedMode(selectedMode);
    setActiveTab(1);
    setRemainingSec(ex.durationMinutes * 60);
    setElapsedSec(0);
    setDoneMap({});
    setFlagMap({});
    setGradeMap({});
    setReport1000(null);
    setNotice(null);
  };

  const handleCheckTask = async () => {
    if (!activeExam || activeTab === 0) return;
    const task = activeExam.tasks[activeTab - 1];
    setGrading(true);
    setNotice(null);
    try {
      const blob = await captureOfficeDocumentBlob();
      if (!blob) {
        setNotice({
          kind: 'warn',
          text: 'Chưa phát hiện phiên Office.js trực tiếp (đang xem trước trên trình duyệt). Hãy mở add-in trong Excel/Word/PowerPoint để chụp và chấm bài.',
        });
        return;
      }
      const fd = new FormData();
      const ext = activeExam.app === 'word' ? 'docx' : activeExam.app === 'powerpoint' ? 'pptx' : 'xlsx';
      fd.append('file', blob, `snapshot.${ext}`);
      fd.append('exam_id', activeExam.id);
      fd.append('task_id', task.id);
      fd.append('app', activeExam.app);
      const res = await apiFetch<any>('/api/grade-snapshot', { method: 'POST', body: fd });
      const badge: TaskGradeBadge = {
        passed: !!res?.passed,
        earned: Number(res?.earned ?? 0),
        max: Number(res?.max ?? 1),
        message: res?.message || (res?.passed ? 'Đạt yêu cầu.' : 'Chưa đạt yêu cầu.'),
      };
      setGradeMap((m) => ({ ...m, [task.id]: badge }));
      if (badge.passed) setDoneMap((m) => ({ ...m, [task.id]: true }));
    } catch {
      setNotice({ kind: 'err', text: 'Không thể gửi bản chụp chấm điểm lúc này. Hãy lưu file (Ctrl+S / Cmd+S) và thử lại.' });
    } finally {
      setGrading(false);
    }
  };

  const handleSubmitProject = () => {
    if (!activeExam) return;
    const done = activeExam.tasks.filter((t) => doneMap[t.id]).length;
    const flagged = activeExam.tasks.filter((t) => flagMap[t.id]).length;
    if (!window.confirm(`Nộp project?\n• Đã hoàn thành: ${done}/${activeExam.tasks.length}\n• Đánh dấu xem lại: ${flagged}`)) return;
    const passedCount = activeExam.tasks.filter((t) => gradeMap[t.id]?.passed || doneMap[t.id]).length;
    const score = Math.round((passedCount / Math.max(1, activeExam.tasks.length)) * 1000);
    const missedIds = activeExam.tasks.filter((t) => !(gradeMap[t.id]?.passed || doneMap[t.id])).map((t) => t.id);
    setReport1000({ score, passed: score >= 700, missedIds });
  };

  const currentTask = activeExam && activeTab > 0 ? activeExam.tasks[activeTab - 1] : null;

  return (
    <div className={`mp-pane layout-${layout}`} data-pane-subject={activeSubject} data-pane-theme={paneTheme}>
      <ExamBarHeader
        subject={activeSubject}
        layout={layout}
        projectIndex={0}
        projectTotal={1}
        mode={lockedMode}
        clockSeconds={lockedMode === 'testing' ? remainingSec : elapsedSec}
        fontScale={fontScale}
        paneTheme={paneTheme}
        hasActiveExam={!!activeExam}
        onFontScaleChange={(d) => setFontScale((s) => (d === 'reset' ? 1 : Math.min(1.4, Math.max(0.85, Number((s + d * 0.1).toFixed(2))))))}
        onResetProject={() => {
          if (window.confirm('Khôi phục project về trạng thái ban đầu?')) {
            setDoneMap({});
            setGradeMap({});
            setNotice({ kind: 'ok', text: 'Đã đặt lại trạng thái project.' });
          }
        }}
        onSubmitProject={handleSubmitProject}
        onChangeExam={() => { setActiveExam(null); setReport1000(null); setNotice(null); }}
        onToggleTheme={() => setPaneTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
        onOpenHelp={() => setShowHelp((v) => !v)}
      />

      {activeExam && !report1000 && (
        <ExamBarTaskNav
          layout={layout}
          mode={lockedMode}
          tasks={activeExam.tasks}
          activeTab={activeTab}
          doneMap={doneMap}
          flagMap={flagMap}
          gradeMap={gradeMap}
          onSelectTab={(i) => { setActiveTab(i); setNotice(null); }}
        />
      )}

      <main className="mp-pane-body" style={{ fontSize: `${Math.round(13.5 * fontScale)}px` }}>
        {showHelp && (
          <div className="mp-alert">
            <b>Cách dùng & Khác biệt bố cục theo nền tảng</b>
            <p style={{ margin: '4px 0 0' }}>
              • <b>Windows Desktop & macOS/Linux Companion Bar:</b> Thanh ngang dính đáy mặc định (phía dưới Office).
              <br />• <b>Office.js Task Pane (trong Excel/Word/PowerPoint trên Mac & Web):</b> Khung nằm bên phải (320–420 px) do giới hạn của Office.js.
              <br />• <b>Phím tắt:</b> Alt+←/→ chuyển câu · Alt+F đánh dấu · Alt+D hoàn thành.
            </p>
            <button type="button" className="mp-abtn" style={{ marginTop: 6 }} onClick={() => setShowHelp(false)}>Đóng</button>
          </div>
        )}

        {mismatchNotice && (
          <div className="mp-alert" role="alert">
            <b>Không thể mở đề khác môn</b>
            <div style={{ marginTop: 3 }}>{mismatchNotice.reason} {mismatchNotice.openHint}</div>
            <button type="button" className="mp-abtn" style={{ marginTop: 6 }} onClick={() => setMismatchNotice(null)}>Đã hiểu</button>
          </div>
        )}

        {!activeExam ? (
          <>
            <div className="mp-picker-head">
              <div>
                <b>Chọn đề {hostMeta.examCode}</b>
                <span style={{ marginLeft: 8, fontSize: 12, color: 'var(--pane-muted)' }}>
                  ({hostMeta.name})
                </span>
              </div>
              <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
                <div className="mp-mode-pick" role="group" aria-label="Chọn chế độ trước khi bắt đầu">
                  <button type="button" className={selectedMode === 'training' ? 'active' : ''} onClick={() => setSelectedMode('training')}>
                    Training
                  </button>
                  <button type="button" className={selectedMode === 'testing' ? 'active' : ''} onClick={() => setSelectedMode('testing')}>
                    Testing (50p)
                  </button>
                </div>
                <label style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: 12, cursor: 'pointer', color: 'var(--pane-muted)' }}>
                  <input type="checkbox" checked={showOtherSubjects} onChange={(e) => setShowOtherSubjects(e.target.checked)} />
                  <span>Hiện cả môn khác</span>
                </label>
              </div>
            </div>

            {!inOffice && (
              <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', alignItems: 'center', fontSize: 12, color: 'var(--pane-muted)' }}>
                <span>Môn đang mở:</span>
                {(['excel', 'word', 'powerpoint'] as OfficeHostApp[]).map((h) => (
                  <button
                    key={h}
                    type="button"
                    className={`mp-abtn ${hostApp === h ? 'primary' : ''}`}
                    onClick={() => { setHostApp(h); setMismatchNotice(null); }}
                  >
                    {OFFICE_SUBJECTS[h].name.replace('Microsoft ', '')}
                  </button>
                ))}
              </div>
            )}

            <div className="mp-exam-grid">
              {visibleExams.map((ex) => {
                const locked = ex.app !== hostApp;
                const m = OFFICE_SUBJECTS[ex.app];
                return (
                  <button key={ex.id} type="button" className={`mp-exam-item ${locked ? 'locked' : ''}`} onClick={() => startExam(ex)}>
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 6 }}>
                      <span className={`mp-chip ${ex.app}`}>{m.examCode}</span>
                      {locked && <span style={{ fontSize: 11, color: 'var(--pane-warn)', fontWeight: 700 }}>Khóa · Mở trong {m.name.replace('Microsoft ', '')}</span>}
                    </div>
                    <b style={{ fontSize: 13 }}>{ex.title}</b>
                    <span style={{ fontSize: 12, color: 'var(--pane-muted)' }}>{ex.tasks.length} câu · {ex.durationMinutes} phút</span>
                  </button>
                );
              })}
            </div>
          </>
        ) : report1000 ? (
          <div className={`mp-alert ${report1000.passed ? 'ok' : 'err'}`}>
            <b>Kết quả bài thi: {report1000.score} / 1000 — {report1000.passed ? 'ĐẠT' : 'CHƯA ĐẠT'}</b>
            <p style={{ margin: '6px 0' }}>
              Thời gian làm bài: {Math.floor(elapsedSec / 60)} phút {elapsedSec % 60} giây · Số câu cần ôn lại: {report1000.missedIds.length}
            </p>
            <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
              {report1000.missedIds.length > 0 && (
                <button
                  type="button"
                  className="mp-abtn primary"
                  onClick={() => {
                    const missedTasks = activeExam.tasks.filter((t) => report1000.missedIds.includes(t.id));
                    setActiveExam({ ...activeExam, title: `${activeExam.title} (Ôn câu sai)`, tasks: missedTasks });
                    setLockedMode('training');
                    setActiveTab(1);
                    setReport1000(null);
                  }}
                >
                  Ôn lại câu sai (Training)
                </button>
              )}
              <button type="button" className="mp-abtn" onClick={() => { setActiveExam(null); setReport1000(null); }}>
                Chọn đề khác
              </button>
            </div>
          </div>
        ) : activeTab === 0 ? (
          <>
            <div className="mp-task-meta">
              <b>Tổng quan dự án</b>
              <span className="mp-obj-code">
                Hoàn thành {Object.values(doneMap).filter(Boolean).length}/{activeExam.tasks.length} · Đánh dấu {Object.values(flagMap).filter(Boolean).length}
              </span>
            </div>
            <p className="mp-task-text">
              <b>{activeExam.title}</b> — {activeExam.overview || 'Hoàn thành tất cả các câu hỏi trong dự án trước khi nộp.'}
            </p>
            {activeExam.attachments && activeExam.attachments.length > 0 && (
              <div style={{ fontSize: 12, color: 'var(--pane-muted)' }}>
                Tệp đính kèm: {activeExam.attachments.map((a) => a.name).join(', ')}
              </div>
            )}
          </>
        ) : currentTask ? (
          <>
            <div className="mp-task-meta">
              <span><b>Câu {activeTab}/{activeExam.tasks.length}</b></span>
              {currentTask.objective && <span className="mp-obj-code">{currentTask.objective}</span>}
            </div>
            <p className="mp-task-text">{currentTask.text}</p>
            {lockedMode === 'training' && currentTask.hint && (
              <details className="mp-collapsible">
                <summary>Gợi ý</summary>
                <p>{currentTask.hint}</p>
              </details>
            )}
            {lockedMode === 'training' && currentTask.solution && (
              <details className="mp-collapsible">
                <summary>Xem cách làm</summary>
                <p>{currentTask.solution}</p>
              </details>
            )}
            {notice && <div className={`mp-alert ${notice.kind}`} role="status">{notice.text}</div>}
          </>
        ) : null}
      </main>

      {activeExam && !report1000 && (
        <ExamBarActionBar
          layout={layout}
          mode={lockedMode}
          canPrev={activeTab > 0}
          canNext={activeTab < activeExam.tasks.length}
          isTaskTab={activeTab > 0}
          isFlagged={!!(currentTask && flagMap[currentTask.id])}
          isDone={!!(currentTask && doneMap[currentTask.id])}
          grading={grading}
          inlineGrade={currentTask ? gradeMap[currentTask.id] : null}
          onPrev={() => setActiveTab((i) => Math.max(0, i - 1))}
          onNext={() => setActiveTab((i) => Math.min(activeExam.tasks.length, i + 1))}
          onToggleFlag={() => currentTask && setFlagMap((m) => ({ ...m, [currentTask.id]: !m[currentTask.id] }))}
          onToggleDone={() => currentTask && setDoneMap((m) => ({ ...m, [currentTask.id]: !m[currentTask.id] }))}
          onCheckTask={handleCheckTask}
          onOpenOverview={() => setActiveTab(0)}
        />
      )}
    </div>
  );
}
