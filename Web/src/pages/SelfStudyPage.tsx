import React, { useEffect, useMemo, useRef, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken, UserInfo } from '../api/client';
import { EmptyState, Icon, PageHeader, Skeleton, useToast } from '../components/ui/ui';
import { HelpTip } from '../components/HelpTutorial';

type QType = 'mcq_single' | 'mcq_multi' | 'short_text' | 'order' | 'excel_task';

interface VisualCriterion {
  checkType: 'value' | 'formula' | 'format_bold' | 'format_fill' | 'number_format' | 'sheet_exists';
  sheet: string;
  cell: string;
  expected: string;
  points: number;
  label: string;
}

interface QuestionDraft {
  id?: string;
  title: string;
  qType: QType;
  topicTag: string;
  difficulty: 'easy' | 'medium' | 'hard';
  points: number;
  payload: Record<string, any>;
  visualCriteria?: VisualCriterion[];
}

const QTYPE_LABEL: Record<QType, string> = {
  mcq_single: 'Trắc nghiệm (1 đáp án)',
  mcq_multi: 'Trắc nghiệm (nhiều đáp án)',
  short_text: 'Trả lời ngắn',
  order: 'Sắp xếp thứ tự',
  excel_task: 'Thực hành Excel (Add-in)',
};

const CHECK_TYPE_LABEL: Record<VisualCriterion['checkType'], string> = {
  value: 'Giá trị ô',
  formula: 'Hàm / Công thức',
  format_bold: 'In đậm (Bold)',
  format_fill: 'Màu nền (Fill)',
  number_format: 'Định dạng số',
  sheet_exists: 'Tồn tại Sheet',
};

function makeEmptyQuestion(qType: QType = 'mcq_single'): QuestionDraft {
  if (qType === 'mcq_single' || qType === 'mcq_multi') {
    return {
      title: '',
      qType,
      topicTag: 'Excel cơ bản',
      difficulty: 'easy',
      points: 100,
      payload: { prompt: '', options: ['', '', '', ''], correctIndices: [0], explanation: '' },
    };
  }
  if (qType === 'short_text') {
    return {
      title: '',
      qType,
      topicTag: 'Hàm Excel',
      difficulty: 'medium',
      points: 100,
      payload: { prompt: '', acceptedAnswers: [''], caseSensitive: false, explanation: '' },
    };
  }
  if (qType === 'order') {
    return {
      title: '',
      qType,
      topicTag: 'Thao tác',
      difficulty: 'medium',
      points: 100,
      payload: { prompt: '', items: ['Bước 1', 'Bước 2', 'Bước 3'], correctOrder: ['Bước 1', 'Bước 2', 'Bước 3'], explanation: '' },
    };
  }
  return {
    title: '',
    qType: 'excel_task',
    topicTag: 'Thực hành Excel',
    difficulty: 'medium',
    points: 100,
    payload: { prompt: '', sheet: 'Sheet1', explanation: '' },
    visualCriteria: [
      { checkType: 'formula', sheet: 'Sheet1', cell: 'E2', expected: 'SUMIF', points: 50, label: 'Dùng hàm SUMIF ở E2' },
      { checkType: 'value', sheet: 'Sheet1', cell: 'E2', expected: '450', points: 50, label: 'Giá trị E2 = 450' },
    ],
  };
}

export function SelfStudyPage({
  user,
  onHostExamSet,
  onOpenAddin,
}: {
  user: UserInfo;
  onHostExamSet?: (examSetId: string) => void;
  onOpenAddin?: () => void;
}) {
  const toast = useToast();
  const isStaff = user.role === 'admin' || user.role === 'teacher';

  const [view, setView] = useState<'list' | 'wizard' | 'take' | 'result' | 'history'>('list');
  const [sets, setSets] = useState<any[] | null>(null);
  const [templates, setTemplates] = useState<{ sampleExams: any[]; starterTasks: any[] } | null>(null);
  const [quizTemplates, setQuizTemplates] = useState<any[]>([]);
  const [attempts, setAttempts] = useState<any[]>([]);
  const [err, setErr] = useState('');

  // Wizard state (4 steps: 1 Info, 2 Questions, 3 Settings, 4 Preview)
  const [step, setStep] = useState<1 | 2 | 3 | 4>(1);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [desc, setDesc] = useState('');
  const [mode, setMode] = useState<'practice' | 'exam'>('practice');
  const [durationMinutes, setDurationMinutes] = useState(15);
  const [maxAttempts, setMaxAttempts] = useState(0);
  const [visibility, setVisibility] = useState<'private' | 'class' | 'public'>('private');
  const [questions, setQuestions] = useState<QuestionDraft[]>([makeEmptyQuestion('mcq_single')]);
  const [draftStatus, setDraftStatus] = useState('');
  const [saving, setSaving] = useState(false);

  // Import .xlsx & Random mix state
  const [importErrors, setImportErrors] = useState<Array<{ row: number; field: string; message: string }>>([]);
  const [mixOpen, setMixOpen] = useState(false);
  const [mixTopic, setMixTopic] = useState('');
  const [mixDiff, setMixDiff] = useState('');
  const [mixCount, setMixCount] = useState(5);

  // Test Excel task state
  const [testingIdx, setTestingIdx] = useState<number | null>(null);
  const [testResult, setTestResult] = useState<Record<number, any>>({});

  // Take-exam state
  const [activeAttempt, setActiveAttempt] = useState<any | null>(null);
  const [addinOnlyModal, setAddinOnlyModal] = useState<{ examSetId: string; title: string; count: number } | null>(null);
  const [curIdx, setCurIdx] = useState(0);
  const [answers, setAnswers] = useState<Record<string, any>>({});
  const [flagged, setFlagged] = useState<Record<string, boolean>>({});
  const [secondsLeft, setSecondsLeft] = useState(0);
  const [confirmSubmit, setConfirmSubmit] = useState(false);
  const [submittingAttempt, setSubmittingAttempt] = useState(false);
  const [attemptResult, setAttemptResult] = useState<any | null>(null);

  const autoSaveTimer = useRef<number | null>(null);

  async function loadAll() {
    try {
      const [es, tpl, att, qt] = await Promise.all([
        apiFetch<any[]>('/api/lms/self/exam-sets'),
        apiFetch<any>('/api/lms/self/addin-templates'),
        apiFetch<any[]>('/api/lms/self/attempts'),
        apiFetch<any>('/api/lms/self/quiz-templates').catch(() => ({ templates: [] })),
      ]);
      setSets(es);
      setTemplates(tpl);
      setAttempts(att);
      setQuizTemplates(qt?.templates || []);
      setErr('');
    } catch (e: any) {
      setErr(e.message);
    }
  }

  useEffect(() => {
    loadAll();
  }, []);

  // Auto-save draft while editing in wizard
  useEffect(() => {
    if (view !== 'wizard' || !title.trim()) return;
    if (autoSaveTimer.current) window.clearTimeout(autoSaveTimer.current);
    setDraftStatus('Đang chuẩn bị lưu nháp…');
    autoSaveTimer.current = window.setTimeout(async () => {
      try {
        const body = {
          title: title.trim(),
          description: desc.trim(),
          mode,
          durationMinutes,
          maxAttempts,
          visibility: isStaff ? visibility : 'private',
          isDraft: true,
          questions,
        };
        if (editingId) {
          await apiFetch(`/api/lms/self/exam-sets/${editingId}`, { method: 'PUT', body: JSON.stringify(body) });
        } else {
          const created = await apiFetch<any>('/api/lms/self/exam-sets', { method: 'POST', body: JSON.stringify(body) });
          setEditingId(created.id);
        }
        setDraftStatus(`Đã tự lưu nháp lúc ${new Date().toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', second: '2-digit' })}`);
      } catch {
        setDraftStatus('Chưa thể tự lưu nháp');
      }
    }, 2500);
    return () => {
      if (autoSaveTimer.current) window.clearTimeout(autoSaveTimer.current);
    };
  }, [view, title, desc, mode, durationMinutes, maxAttempts, visibility, questions]);

  // Timer & keyboard navigation during self-take (ArrowLeft/Right, 1-4 for MCQ, Escape to close modal)
  useEffect(() => {
    if (view !== 'take' || !activeAttempt) return;
    const t = window.setInterval(() => {
      setSecondsLeft((s) => (s > 0 ? s - 1 : 0));
    }, 1000);
    const onKey = (e: KeyboardEvent) => {
      const tag = (e.target as HTMLElement)?.tagName;
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;
      const qs: any[] = activeAttempt.questions || [];
      if (e.key === 'Escape' && confirmSubmit) {
        setConfirmSubmit(false);
      } else if (e.key === 'ArrowRight' && curIdx < qs.length - 1) {
        setCurIdx((i) => i + 1);
      } else if (e.key === 'ArrowLeft' && curIdx > 0) {
        setCurIdx((i) => i - 1);
      } else if (/^[1-4]$/.test(e.key)) {
        const curQ = qs[curIdx];
        const oi = Number(e.key) - 1;
        if (curQ && (curQ.qType === 'mcq_single' || curQ.qType === 'true_false') && oi < (curQ.payload?.options?.length || 0)) {
          setAnswers((a) => ({ ...a, [curQ.id]: { index: oi } }));
        }
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      clearInterval(t);
      window.removeEventListener('keydown', onKey);
    };
  }, [view, activeAttempt, curIdx, confirmSubmit]);

  function openNewWizard() {
    setEditingId(null);
    setTitle('');
    setDesc('');
    setMode('practice');
    setDurationMinutes(15);
    setMaxAttempts(0);
    setVisibility('private');
    setQuestions([makeEmptyQuestion('mcq_single')]);
    setImportErrors([]);
    setTestResult({});
    setDraftStatus('');
    setStep(1);
    setView('wizard');
  }

  function openEditWizard(s: any) {
    setEditingId(s.id);
    setTitle(s.title || '');
    setDesc(s.description || '');
    setMode(s.mode === 'exam' ? 'exam' : 'practice');
    setDurationMinutes(s.durationMinutes || 15);
    setMaxAttempts(s.maxAttempts || 0);
    setVisibility(s.visibility || 'private');
    setQuestions(
      (s.questions || []).length > 0
        ? s.questions.map((q: any) => ({
            id: q.id,
            title: q.title || '',
            qType: (q.qType || 'mcq_single') as QType,
            topicTag: q.topicTag || '',
            difficulty: (q.difficulty || 'medium') as any,
            points: q.points || 100,
            payload: q.payload || {},
            visualCriteria: q.payload?.visualCriteria,
          }))
        : [makeEmptyQuestion('mcq_single')],
    );
    setImportErrors([]);
    setTestResult({});
    setDraftStatus('');
    setStep(1);
    setView('wizard');
  }

  async function saveFinalSet() {
    if (!title.trim()) {
      toast('Vui lòng nhập tên bộ đề', 'err');
      setStep(1);
      return;
    }
    if (questions.length === 0) {
      toast('Bộ đề cần ít nhất 1 câu hỏi', 'err');
      setStep(2);
      return;
    }
    setSaving(true);
    try {
      const body = {
        title: title.trim(),
        description: desc.trim(),
        mode,
        durationMinutes,
        maxAttempts,
        visibility: isStaff ? visibility : 'private',
        isDraft: false,
        questions,
      };
      if (editingId) {
        await apiFetch(`/api/lms/self/exam-sets/${editingId}`, { method: 'PUT', body: JSON.stringify(body) });
      } else {
        await apiFetch('/api/lms/self/exam-sets', { method: 'POST', body: JSON.stringify(body) });
      }
      toast('Đã lưu bộ đề thành công!');
      await loadAll();
      setView('list');
    } catch (e: any) {
      toast(e.message, 'err');
    } finally {
      setSaving(false);
    }
  }

  async function cloneTemplate(tplId: string) {
    try {
      const r = await apiFetch<any>(`/api/lms/self/addin-templates/${tplId}/clone`, { method: 'POST' });
      toast(`Đã tạo bộ đề "${r.title}" (${r.questionCount} câu thực hành)`);
      await loadAll();
    } catch (e: any) {
      toast(e.message, 'err');
    }
  }

  async function downloadWithAuth(path: string, filename: string) {
    const res = await fetch(`${API_BASE}${path}`, { headers: { Authorization: `Bearer ${getStoredToken()}` } });
    if (!res.ok) {
      toast('Không tải được file mẫu', 'err');
      return;
    }
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = filename;
    a.click();
  }

  async function handleImportXlsx(file: File) {
    setImportErrors([]);
    const fd = new FormData();
    fd.append('file', file);
    try {
      const res = await apiFetch<any>('/api/lms/self/import-xlsx', { method: 'POST', body: fd });
      if (res.imported?.length) {
        setQuestions((prev) => {
          const clean = prev.filter((q) => q.payload?.prompt?.trim() || q.title.trim());
          return [...clean, ...res.imported];
        });
        toast(`Đã nhập ${res.imported.length} câu hỏi từ file Excel!`);
      }
      if (res.rowErrors?.length) {
        setImportErrors(res.rowErrors);
        toast(`Có ${res.rowErrors.length} dòng bị lỗi, xem chi tiết bên dưới`, 'err');
      }
    } catch (e: any) {
      toast(e.message, 'err');
    }
  }

  async function handleTestExcelTask(idx: number, file: File) {
    const q = questions[idx];
    if (!q) return;
    setTestingIdx(idx);
    try {
      const fd = new FormData();
      fd.append('sheet', q.payload?.sheet || 'Sheet1');
      fd.append('visualCriteriaJson', JSON.stringify(q.visualCriteria || []));
      fd.append('file', file);
      const res = await apiFetch<any>('/api/lms/self/test-excel-task', { method: 'POST', body: fd });
      setTestResult((prev) => ({ ...prev, [idx]: res.result }));
      toast(res.result?.correct ? 'Chạy thử: Đạt tất cả tiêu chí!' : 'Chạy thử hoàn tất — xem chi tiết tiêu chí bên dưới');
    } catch (e: any) {
      toast(e.message, 'err');
    } finally {
      setTestingIdx(null);
    }
  }

  async function handleRandomMix() {
    try {
      const r = await apiFetch<any>('/api/lms/self/exam-sets/random-mix', {
        method: 'POST',
        body: JSON.stringify({
          title: `Đề trộn ngẫu nhiên (${mixCount} câu)`,
          topics: mixTopic.trim() ? [mixTopic.trim()] : [],
          difficulties: mixDiff ? [mixDiff] : [],
          count: mixCount,
          mode: 'practice',
          durationMinutes: 15,
        }),
      });
      toast(`Đã trộn thành công đề "${r.title}"!`);
      setMixOpen(false);
      await loadAll();
    } catch (e: any) {
      toast(e.message, 'err');
    }
  }

  async function startTake(examSetId: string, wrongOnlyFromAttemptId = '') {
    try {
      const data = await apiFetch<any>('/api/lms/self/attempts/start', {
        method: 'POST',
        body: JSON.stringify({ examSetId, wrongOnlyFromAttemptId }),
      });
      const qs: any[] = data.questions || [];
      if (qs.length > 0 && qs.every((q) => q.qType === 'excel_task')) {
        // Practical Add-in / Office MOS exam must be done in real Office (Add-in / Desktop / Companion), NOT in Web MCQ runner!
        setAddinOnlyModal({ examSetId, title: data.title || 'Bộ đề thực hành MOS', count: qs.length });
        return;
      }
      setActiveAttempt(data);
      setCurIdx(0);
      setAnswers({});
      setFlagged({});
      setSecondsLeft(data.timeLimitSec || 900);
      setConfirmSubmit(false);
      setAttemptResult(null);
      setView('take');
    } catch (e: any) {
      toast(e.message, 'err');
    }
  }

  async function submitAttempt() {
    if (!activeAttempt || submittingAttempt) return;
    setSubmittingAttempt(true);
    try {
      const res = await apiFetch<any>(`/api/lms/self/attempts/${activeAttempt.attemptId}/submit`, {
        method: 'POST',
        body: JSON.stringify({ answers }),
      });
      setAttemptResult(res);
      setConfirmSubmit(false);
      setView('result');
      await loadAll();
    } catch (e: any) {
      toast(e.message, 'err');
    } finally {
      setSubmittingAttempt(false);
    }
  }

  async function openHistoryDetail(attemptId: string) {
    try {
      const res = await apiFetch<any>(`/api/lms/self/attempts/${attemptId}`);
      setAttemptResult(res);
      setView('result');
    } catch (e: any) {
      toast(e.message, 'err');
    }
  }

  const mmss = (s: number) => `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;

  function updateQuestion(idx: number, patch: Partial<QuestionDraft>) {
    setQuestions((prev) => prev.map((q, i) => (i === idx ? { ...q, ...patch } : q)));
  }

  // ==================== VIEW: TAKE EXAM ====================
  if (view === 'take' && activeAttempt) {
    const qs: any[] = activeAttempt.questions || [];
    const curQ = qs[curIdx];
    const answeredCount = qs.filter((q) => answers[q.id] !== undefined).length;
    const pct = Math.round((answeredCount / Math.max(1, qs.length)) * 100);
    return (
      <div>
        <div className="take-sticky-bar">
          <div>
            <b style={{ fontSize: '1.02rem' }}>{activeAttempt.examTitle}</b>
            <div className="row" style={{ gap: 10, marginTop: 4 }}>
              <div className="take-progress-track" aria-label={`Tiến độ ${pct}%`}>
                <div className="take-progress-fill" style={{ width: `${pct}%` }} />
              </div>
              <span className="muted small">{answeredCount}/{qs.length} câu ({pct}%)</span>
            </div>
          </div>
          <div className="row">
            <span className={`pill ${secondsLeft < 60 ? 'bad' : 'ok'}`} style={{ fontFamily: 'var(--ads-font-mono)' }}>
              ⏱ {mmss(secondsLeft)}
            </span>
            <button className="btn" onClick={() => setConfirmSubmit(true)}>Nộp bài</button>
          </div>
        </div>

        <div className="take-layout">
          {curQ && (
            <section className="card">
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
                <span className="pill">Câu {curIdx + 1} / {qs.length} · {QTYPE_LABEL[curQ.qType as QType] || curQ.qType}</span>
                <button
                  className={`btn sm ${flagged[curQ.id] ? '' : 'ghost'}`}
                  onClick={() => setFlagged((f) => ({ ...f, [curQ.id]: !f[curQ.id] }))}
                >
                  {flagged[curQ.id] ? '⚑ Đã đánh dấu' : '⚐ Đánh dấu xem lại'}
                </button>
              </div>

              <h3 style={{ marginTop: 0 }}>{curQ.payload?.prompt || curQ.title}</h3>

              {(curQ.qType === 'mcq_single' || curQ.qType === 'true_false') && (
                <div style={{ display: 'grid', gap: 8 }}>
                  {(curQ.payload?.options || []).map((opt: string, oi: number) => {
                    const picked = answers[curQ.id]?.index === oi;
                    return (
                      <button
                        key={oi}
                        type="button"
                        className={`btn ${picked ? '' : 'ghost'}`}
                        style={{ justifyContent: 'flex-start', textAlign: 'left', padding: '12px 14px' }}
                        onClick={() => setAnswers((a) => ({ ...a, [curQ.id]: { index: oi } }))}
                      >
                        <b>{String.fromCharCode(65 + oi)}.</b> {opt}
                      </button>
                    );
                  })}
                </div>
              )}

              {curQ.qType === 'mcq_multi' && (
                <div style={{ display: 'grid', gap: 8 }}>
                  {(curQ.payload?.options || []).map((opt: string, oi: number) => {
                    const curList: number[] = answers[curQ.id]?.indices || [];
                    const picked = curList.includes(oi);
                    return (
                      <button
                        key={oi}
                        type="button"
                        className={`btn ${picked ? '' : 'ghost'}`}
                        style={{ justifyContent: 'flex-start', textAlign: 'left', padding: '12px 14px' }}
                        onClick={() => {
                          const next = picked ? curList.filter((x) => x !== oi) : [...curList, oi];
                          setAnswers((a) => ({ ...a, [curQ.id]: { indices: next } }));
                        }}
                      >
                        <span>{picked ? '☑' : '☐'}</span> <b>{String.fromCharCode(65 + oi)}.</b> {opt}
                      </button>
                    );
                  })}
                </div>
              )}

              {curQ.qType === 'short_text' && (
                <input
                  value={answers[curQ.id]?.text || ''}
                  onChange={(e) => setAnswers((a) => ({ ...a, [curQ.id]: { text: e.target.value } }))}
                  placeholder="Nhập câu trả lời của bạn…"
                  style={{ width: '100%' }}
                />
              )}

              {curQ.qType === 'order' && (() => {
                const list: string[] = answers[curQ.id]?.order || [...(curQ.payload?.items || [])];
                const move = (i: number, d: -1 | 1) => {
                  const t = i + d;
                  if (t < 0 || t >= list.length) return;
                  const next = [...list];
                  [next[i], next[t]] = [next[t], next[i]];
                  setAnswers((a) => ({ ...a, [curQ.id]: { order: next } }));
                };
                return (
                  <div style={{ display: 'grid', gap: 8 }}>
                    {list.map((it, i) => (
                      <div key={`${it}-${i}`} className="row" style={{ justifyContent: 'space-between', padding: '8px 12px', border: '1px solid var(--border)', borderRadius: 8 }}>
                        <span><b>#{i + 1}</b> {it}</span>
                        <div className="row">
                          <button type="button" className="btn ghost sm" disabled={i === 0} onClick={() => move(i, -1)}>▲</button>
                          <button type="button" className="btn ghost sm" disabled={i === list.length - 1} onClick={() => move(i, 1)}>▼</button>
                        </div>
                      </div>
                    ))}
                  </div>
                );
              })()}

              {curQ.qType === 'excel_task' && (
                <div className="alert warn" style={{ display: 'grid', gap: 10 }}>
                  <div>
                    <b>Câu thực hành Office ({curQ.payload?.sheet || 'Sheet1'}):</b> Câu dạng Add-in không làm trực tiếp trên trình duyệt — hãy mở bằng <b>MosPractice Add-in / Desktop</b> (Windows) hoặc <b>Companion</b> (macOS/Linux) để làm trên Office thật và chấm tự động.
                  </div>
                  {onOpenAddin && (
                    <div>
                      <button type="button" className="btn sm" onClick={onOpenAddin}>
                        <Icon name="download" size={14} /> Tải / Hướng dẫn mở Add-in
                      </button>
                    </div>
                  )}
                </div>
              )}

              <div className="row" style={{ justifyContent: 'space-between', marginTop: 18 }}>
                <button className="btn ghost" disabled={curIdx === 0} onClick={() => setCurIdx((i) => i - 1)}>← Câu trước</button>
                {curIdx < qs.length - 1 ? (
                  <button className="btn" onClick={() => setCurIdx((i) => i + 1)}>Câu tiếp →</button>
                ) : (
                  <button className="btn" onClick={() => setConfirmSubmit(true)}>Hoàn thành &amp; Nộp bài</button>
                )}
              </div>
            </section>
          )}

          <aside className="card">
            <b style={{ display: 'block', marginBottom: 10 }}>Danh sách câu ({answeredCount}/{qs.length})</b>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(5, 1fr)', gap: 6 }}>
              {qs.map((q, i) => {
                const isDone = answers[q.id] !== undefined;
                const isFlag = flagged[q.id];
                return (
                  <button
                    key={q.id}
                    type="button"
                    className={`btn sm ${i === curIdx ? '' : 'ghost'}`}
                    style={{
                      padding: '6px 0',
                      borderColor: isFlag ? '#f59e0b' : isDone ? '#10b981' : undefined,
                      background: i === curIdx ? undefined : isDone ? 'rgba(16,185,129,0.12)' : undefined,
                    }}
                    onClick={() => setCurIdx(i)}
                  >
                    {i + 1}{isFlag ? '⚑' : ''}
                  </button>
                );
              })}
            </div>
            <div className="muted small" style={{ marginTop: 12 }}>
              Tiến độ: {Math.round((answeredCount / Math.max(1, qs.length)) * 100)}%
            </div>
          </aside>
        </div>

        {confirmSubmit && (
          <div className="modal-backdrop" role="dialog" aria-modal="true" aria-label="Xác nhận nộp bài" onClick={() => setConfirmSubmit(false)}>
            <div className="modal-card" onClick={(e) => e.stopPropagation()}>
              <h3 style={{ marginTop: 0 }}>Xác nhận nộp bài?</h3>
              <p className="muted">
                Bạn đã trả lời <b>{answeredCount}/{qs.length}</b> câu.
                {answeredCount < qs.length && ` Còn ${qs.length - answeredCount} câu chưa trả lời.`}
              </p>
              <div className="row" style={{ marginTop: 18, justifyContent: 'flex-end' }}>
                <button className="btn ghost" onClick={() => setConfirmSubmit(false)}>Quay lại làm tiếp</button>
                <button className="btn" disabled={submittingAttempt} onClick={submitAttempt}>
                  {submittingAttempt ? 'Đang chấm điểm…' : 'Đồng ý nộp bài'}
                </button>
              </div>
            </div>
          </div>
        )}
      </div>
    );
  }

  // ==================== VIEW: RESULT ====================
  if (view === 'result' && attemptResult) {
    return (
      <div>
        <PageHeader
          title={`Kết quả: ${attemptResult.examTitle}`}
          sub={`Điểm: ${attemptResult.score}/${attemptResult.maxScore} · Đúng ${attemptResult.correctCount}/${attemptResult.totalCount} câu`}
          actions={
            <div className="row">
              {attemptResult.wrongCount > 0 && (
                <button className="btn" onClick={() => startTake(attemptResult.examSetId, attemptResult.attemptId)}>
                  Làm lại {attemptResult.wrongCount} câu sai
                </button>
              )}
              <button className="btn ghost" onClick={() => startTake(attemptResult.examSetId)}>Làm lại cả đề</button>
              <button className="btn ghost" onClick={() => setView('list')}>Về danh sách đề</button>
            </div>
          }
        />

        <div style={{ display: 'grid', gap: 12 }}>
          {(attemptResult.results || []).map((r: any, idx: number) => (
            <section key={r.questionId || idx} className="card" style={{ borderLeft: `4px solid ${r.isCorrect ? '#10b981' : '#ef4444'}` }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 }}>
                <b>Câu {idx + 1}: {r.prompt}</b>
                <span className={`pill ${r.isCorrect ? 'ok' : 'bad'}`}>
                  {r.isCorrect ? `✓ Đúng (+${r.pointsAwarded})` : '✕ Sai (0đ)'}
                </span>
              </div>
              {r.reveal?.correctIndices && r.options && (
                <div className="small" style={{ marginTop: 4 }}>
                  <b>Đáp án đúng:</b> {r.reveal.correctIndices.map((ci: number) => `${String.fromCharCode(65 + ci)}. ${r.options[ci]}`).join(', ')}
                </div>
              )}
              {r.reveal?.acceptedAnswers && (
                <div className="small" style={{ marginTop: 4 }}>
                  <b>Đáp án chấp nhận:</b> {r.reveal.acceptedAnswers.join(' / ')}
                </div>
              )}
              {r.reveal?.correctOrder && (
                <div className="small" style={{ marginTop: 4 }}>
                  <b>Thứ tự đúng:</b> {r.reveal.correctOrder.join(' → ')}
                </div>
              )}
              {r.reveal?.explanation && (
                <div className="muted small" style={{ marginTop: 6 }}>Giải thích: {r.reveal.explanation}</div>
              )}
            </section>
          ))}
        </div>
      </div>
    );
  }

  // ==================== VIEW: WIZARD (4 STEPS) ====================
  if (view === 'wizard') {
    return (
      <div>
        <PageHeader
          title={editingId ? 'Chỉnh sửa bộ đề' : 'Tạo bộ đề mới'}
          sub={draftStatus || 'Tạo đề từng bước — tự động lưu nháp khi bạn nhập.'}
          actions={<button className="btn ghost" onClick={() => setView('list')}>Quay lại</button>}
        />

        <div className="stepper" role="tablist" aria-label="Các bước tạo đề">
          {([
            [1, 'Thông tin'],
            [2, `Câu hỏi (${questions.length})`],
            [3, 'Cài đặt'],
            [4, 'Xem trước & Lưu'],
          ] as const).map(([n, label]) => (
            <button
              key={n}
              role="tab"
              aria-selected={step === n}
              className={`stepper-btn ${step === n ? 'active' : step > n ? 'done' : ''}`}
              onClick={() => setStep(n)}
            >
              <span className="step-num">{step > n ? '✓' : n}</span>
              <span>{label}</span>
            </button>
          ))}
        </div>

        {step === 1 && (
          <section className="card" style={{ maxWidth: 680 }}>
            <label className="field">
              <span>Tên bộ đề *</span>
              <input value={title} onChange={(e) => setTitle(e.target.value)} placeholder="VD: Ôn tập hàm SUMIF và VLOOKUP" />
            </label>
            <label className="field">
              <span>Mô tả ngắn</span>
              <textarea value={desc} onChange={(e) => setDesc(e.target.value)} rows={3} placeholder="Mục tiêu hoặc lưu ý cho bộ đề này…" />
            </label>
            <div className="row" style={{ marginTop: 14 }}>
              <button className="btn" onClick={() => setStep(2)}>Tiếp tục: Soạn câu hỏi →</button>
            </div>
          </section>
        )}

        {step === 2 && (
          <div style={{ display: 'grid', gap: 14 }}>
            <section className="card">
              <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
                <div className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
                  {(['mcq_single', 'mcq_multi', 'short_text', 'order', 'excel_task'] as QType[]).map((qt) => (
                    <button key={qt} className="btn sm ghost" onClick={() => setQuestions((p) => [...p, makeEmptyQuestion(qt)])}>
                      + {QTYPE_LABEL[qt]}
                    </button>
                  ))}
                </div>
                <div className="row">
                  <button className="btn sm ghost" onClick={() => downloadWithAuth('/api/lms/self/import-template.xlsx', 'mau-nhap-cau-hoi.xlsx')}>
                    <Icon name="download" size={14} /> File Excel mẫu
                  </button>
                  <label className="btn sm" style={{ cursor: 'pointer' }}>
                    <Icon name="upload" size={14} /> Nhập từ Excel (.xlsx)
                    <input type="file" accept=".xlsx,.csv" hidden onChange={(e) => e.target.files?.[0] && handleImportXlsx(e.target.files[0])} />
                  </label>
                </div>
              </div>

              {importErrors.length > 0 && (
                <div className="alert err" style={{ marginTop: 12 }}>
                  <b>Lỗi nhập file Excel ({importErrors.length} dòng):</b>
                  <ul style={{ margin: '6px 0 0 18px' }}>
                    {importErrors.map((er, i) => (
                      <li key={i}>Dòng {er.row} ({er.field}): {er.message}</li>
                    ))}
                  </ul>
                </div>
              )}
            </section>

            {questions.map((q, idx) => (
              <section key={idx} className="card">
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                  <b>Câu {idx + 1} · {QTYPE_LABEL[q.qType]}</b>
                  <button className="btn ghost sm" onClick={() => setQuestions((p) => p.filter((_, i) => i !== idx))}>Xóa câu</button>
                </div>

                <div className="grid-2">
                  <label className="field">
                    <span>Chủ đề</span>
                    <input value={q.topicTag} onChange={(e) => updateQuestion(idx, { topicTag: e.target.value })} placeholder="VD: Hàm dò tìm" />
                  </label>
                  <div className="row">
                    <label className="field" style={{ flex: 1 }}>
                      <span>Độ khó</span>
                      <select value={q.difficulty} onChange={(e) => updateQuestion(idx, { difficulty: e.target.value as any })}>
                        <option value="easy">Dễ</option>
                        <option value="medium">Trung bình</option>
                        <option value="hard">Khó</option>
                      </select>
                    </label>
                    <label className="field" style={{ width: 90 }}>
                      <span>Điểm</span>
                      <input type="number" value={q.points} onChange={(e) => updateQuestion(idx, { points: Number(e.target.value) || 100 })} />
                    </label>
                  </div>
                </div>

                <label className="field">
                  <span>Nội dung câu hỏi *</span>
                  <textarea
                    rows={2}
                    value={q.payload?.prompt || ''}
                    onChange={(e) => updateQuestion(idx, { title: e.target.value.slice(0, 80), payload: { ...q.payload, prompt: e.target.value } })}
                    placeholder="Nhập đề bài…"
                  />
                </label>

                {(q.qType === 'mcq_single' || q.qType === 'mcq_multi') && (
                  <div style={{ display: 'grid', gap: 6, marginTop: 8 }}>
                    {(q.payload?.options || ['', '', '', '']).map((opt: string, oi: number) => {
                      const isCorrect = (q.payload?.correctIndices || []).includes(oi);
                      return (
                        <div key={oi} className="row">
                          <input
                            type={q.qType === 'mcq_single' ? 'radio' : 'checkbox'}
                            name={`corr_${idx}`}
                            checked={isCorrect}
                            onChange={() => {
                              const prev: number[] = q.payload?.correctIndices || [];
                              const next = q.qType === 'mcq_single'
                                ? [oi]
                                : isCorrect ? prev.filter((x) => x !== oi) : [...prev, oi];
                              updateQuestion(idx, { payload: { ...q.payload, correctIndices: next } });
                            }}
                          />
                          <input
                            style={{ flex: 1 }}
                            value={opt}
                            placeholder={`Đáp án ${String.fromCharCode(65 + oi)}`}
                            onChange={(e) => {
                              const nextOpts = [...(q.payload?.options || ['', '', '', ''])];
                              nextOpts[oi] = e.target.value;
                              updateQuestion(idx, { payload: { ...q.payload, options: nextOpts } });
                            }}
                          />
                        </div>
                      );
                    })}
                  </div>
                )}

                {q.qType === 'short_text' && (
                  <label className="field">
                    <span>Các đáp án đúng chấp nhận (cách nhau bằng dấu |)</span>
                    <input
                      value={(q.payload?.acceptedAnswers || []).join('|')}
                      onChange={(e) => updateQuestion(idx, { payload: { ...q.payload, acceptedAnswers: e.target.value.split('|').map((s) => s.trim()) } })}
                      placeholder="VD: COUNTA|=COUNTA|COUNTA()"
                    />
                  </label>
                )}

                {q.qType === 'order' && (
                  <label className="field">
                    <span>Các bước theo ĐÚNG THỨ TỰ (mỗi dòng 1 bước)</span>
                    <textarea
                      rows={4}
                      value={(q.payload?.items || []).join('\n')}
                      onChange={(e) => {
                        const arr = e.target.value.split('\n');
                        updateQuestion(idx, { payload: { ...q.payload, items: arr, correctOrder: arr } });
                      }}
                    />
                  </label>
                )}

                {q.qType === 'excel_task' && (
                  <div style={{ marginTop: 10, padding: 12, borderRadius: 10, background: 'var(--bg-soft, rgba(0,0,0,0.03))' }}>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap' }}>
                      <b>Tiêu chí chấm Excel tự động (không cần viết JSON)</b>
                      {templates?.starterTasks && (
                        <select
                          defaultValue=""
                          onChange={(e) => {
                            const tpl = templates.starterTasks.find((t) => t.id === e.target.value);
                            if (!tpl) return;
                            updateQuestion(idx, {
                              title: tpl.title,
                              payload: { ...q.payload, prompt: tpl.prompt, sheet: tpl.sheet },
                              visualCriteria: tpl.visualCriteria,
                            });
                          }}
                        >
                          <option value="">-- Chọn từ mẫu có sẵn --</option>
                          {templates.starterTasks.map((t) => (
                            <option key={t.id} value={t.id}>[{t.category}] {t.title}</option>
                          ))}
                        </select>
                      )}
                    </div>

                    <label className="field">
                      <span>Tên Sheet mục tiêu</span>
                      <input value={q.payload?.sheet || 'Sheet1'} onChange={(e) => updateQuestion(idx, { payload: { ...q.payload, sheet: e.target.value } })} />
                    </label>

                    <div style={{ display: 'grid', gap: 6, marginTop: 8 }}>
                      {(q.visualCriteria || []).map((cr, ci) => (
                        <div key={ci} className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
                          <select
                            value={cr.checkType}
                            onChange={(e) => {
                              const next = [...(q.visualCriteria || [])];
                              next[ci] = { ...cr, checkType: e.target.value as any };
                              updateQuestion(idx, { visualCriteria: next });
                            }}
                          >
                            {Object.entries(CHECK_TYPE_LABEL).map(([k, v]) => <option key={k} value={k}>{v}</option>)}
                          </select>
                          <input style={{ width: 70 }} value={cr.cell} placeholder="Ô (E2)" onChange={(e) => {
                            const next = [...(q.visualCriteria || [])];
                            next[ci] = { ...cr, cell: e.target.value.toUpperCase() };
                            updateQuestion(idx, { visualCriteria: next });
                          }} />
                          <input style={{ flex: 1, minWidth: 120 }} value={cr.expected} placeholder="Giá trị / Hàm kỳ vọng" onChange={(e) => {
                            const next = [...(q.visualCriteria || [])];
                            next[ci] = { ...cr, expected: e.target.value };
                            updateQuestion(idx, { visualCriteria: next });
                          }} />
                          <button type="button" className="btn ghost sm" onClick={() => updateQuestion(idx, { visualCriteria: (q.visualCriteria || []).filter((_, j) => j !== ci) })}>✕</button>
                        </div>
                      ))}
                      <div className="row" style={{ marginTop: 6 }}>
                        <button
                          type="button"
                          className="btn ghost sm"
                          onClick={() => updateQuestion(idx, {
                            visualCriteria: [...(q.visualCriteria || []), { checkType: 'value', sheet: q.payload?.sheet || 'Sheet1', cell: 'A1', expected: '', points: 50, label: '' }],
                          })}
                        >+ Thêm tiêu chí</button>
                        <label className="btn sm" style={{ cursor: 'pointer' }}>
                          {testingIdx === idx ? 'Đang chạy thử…' : 'Chạy thử chấm file .xlsx'}
                          <input type="file" accept=".xlsx" hidden onChange={(e) => e.target.files?.[0] && handleTestExcelTask(idx, e.target.files[0])} />
                        </label>
                      </div>
                      {testResult[idx] && (
                        <div className={`alert ${testResult[idx].correct ? 'ok' : 'warn'}`} style={{ marginTop: 6 }}>
                          Kết quả chạy thử: Đạt {testResult[idx].criteriaPassed}/{testResult[idx].criteriaTotal} tiêu chí.
                        </div>
                      )}
                    </div>
                  </div>
                )}

                <label className="field" style={{ marginTop: 8 }}>
                  <span>Giải thích đáp án (hiện sau khi làm xong)</span>
                  <input value={q.payload?.explanation || ''} onChange={(e) => updateQuestion(idx, { payload: { ...q.payload, explanation: e.target.value } })} placeholder="Tùy chọn…" />
                </label>
              </section>
            ))}

            <div className="row">
              <button className="btn ghost" onClick={() => setStep(1)}>← Bước 1</button>
              <button className="btn" onClick={() => setStep(3)}>Tiếp tục: Cài đặt →</button>
            </div>
          </div>
        )}

        {step === 3 && (
          <section className="card" style={{ maxWidth: 680 }}>
            <div className="grid-2">
              <label className="field">
                <span>Chế độ làm bài</span>
                <select value={mode} onChange={(e) => setMode(e.target.value as any)}>
                  <option value="practice">Luyện tập (Practice)</option>
                  <option value="exam">Kiểm tra tính giờ (Exam)</option>
                </select>
              </label>
              <label className="field">
                <span>Thời gian (phút)</span>
                <input type="number" min={1} max={180} value={durationMinutes} onChange={(e) => setDurationMinutes(Number(e.target.value) || 15)} />
              </label>
              <label className="field">
                <span>Giới hạn số lần làm (0 = không giới hạn)</span>
                <input type="number" min={0} max={50} value={maxAttempts} onChange={(e) => setMaxAttempts(Number(e.target.value) || 0)} />
              </label>
              <label className="field">
                <span>Quyền hiển thị</span>
                <select value={visibility} disabled={!isStaff} onChange={(e) => setVisibility(e.target.value as any)}>
                  <option value="private">Riêng tư (Chỉ mình tôi)</option>
                  {isStaff && <option value="class">Giao cho lớp học</option>}
                  {isStaff && <option value="public">Công khai toàn hệ thống</option>}
                </select>
                {!isStaff && <small className="muted">Đề do học viên tạo mặc định riêng tư để tự luyện tập.</small>}
              </label>
            </div>
            <div className="row" style={{ marginTop: 14 }}>
              <button className="btn ghost" onClick={() => setStep(2)}>← Bước 2</button>
              <button className="btn" onClick={() => setStep(4)}>Tiếp tục: Xem trước →</button>
            </div>
          </section>
        )}

        {step === 4 && (
          <section className="card">
            <h3 style={{ marginTop: 0 }}>{title || '(Chưa đặt tên)'}</h3>
            <p className="muted">{desc || 'Không có mô tả'} · {questions.length} câu · {durationMinutes} phút · {mode === 'exam' ? 'Kiểm tra' : 'Luyện tập'}</p>
            <ol>
              {questions.map((q, i) => (
                <li key={i} style={{ marginBottom: 8 }}>
                  <b>[{QTYPE_LABEL[q.qType]}]</b> {q.payload?.prompt || q.title || '(Trống)'} ({q.points}đ)
                </li>
              ))}
            </ol>
            <div className="row" style={{ marginTop: 16 }}>
              <button className="btn ghost" onClick={() => setStep(3)}>← Quay lại</button>
              <button className="btn" disabled={saving} onClick={saveFinalSet}>{saving ? 'Đang lưu…' : 'Hoàn tất & Lưu bộ đề'}</button>
            </div>
          </section>
        )}
      </div>
    );
  }

  // ==================== VIEW: LIST & TEMPLATES & HISTORY ====================
  return (
    <div>
      <PageHeader
        title="Tự ra đề & Luyện tập"
        sub="Tạo bộ đề của riêng bạn, nhập nhanh từ Excel, dùng mẫu Add-in có sẵn hoặc luyện tập và làm lại câu sai."
        actions={
          <div className="row">
            <button className="btn ghost" onClick={() => setMixOpen((v) => !v)}>Trộn đề ngẫu nhiên</button>
            <button className="btn ghost" onClick={() => setView(view === 'history' ? 'list' : 'history')}>
              {view === 'history' ? 'Danh sách đề' : `Lịch sử (${attempts.length})`}
            </button>
            <button className="btn" onClick={openNewWizard}><Icon name="plus" size={16} /> Tạo đề mới</button>
          </div>
        }
      />

      {err && (
        <div className="alert err" role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
          <span>{err}</span>
          <button className="btn sm" onClick={() => { setErr(''); setSets(null); setTemplates(null); loadAll(); }}>Thử lại</button>
        </div>
      )}

      {mixOpen && (
        <section className="card" style={{ marginBottom: 14 }}>
          <h3 style={{ marginTop: 0 }}>Trộn đề ngẫu nhiên từ ngân hàng câu hỏi của bạn</h3>
          <div className="row" style={{ flexWrap: 'wrap', gap: 10 }}>
            <input value={mixTopic} onChange={(e) => setMixTopic(e.target.value)} placeholder="Lọc chủ đề (để trống = tất cả)" />
            <select value={mixDiff} onChange={(e) => setMixDiff(e.target.value)}>
              <option value="">Mọi độ khó</option>
              <option value="easy">Dễ</option>
              <option value="medium">Trung bình</option>
              <option value="hard">Khó</option>
            </select>
            <input type="number" min={1} max={50} style={{ width: 90 }} value={mixCount} onChange={(e) => setMixCount(Number(e.target.value) || 5)} />
            <button className="btn" onClick={handleRandomMix}>Tạo đề trộn</button>
          </div>
        </section>
      )}

      {view === 'history' ? (
        <section className="card flush">
          <div className="card-head"><h2>Lịch sử tự làm bài</h2></div>
          {attempts.length === 0 ? (
            <EmptyState icon="clock" title="Chưa có lượt tự làm bài nào" hint="Chọn một bộ đề và bấm Làm bài để bắt đầu luyện tập." />
          ) : (
            <div className="table-wrap">
              <table>
                <thead><tr><th>Bộ đề</th><th className="num">Đúng</th><th className="num">Điểm</th><th>Trạng thái</th><th></th></tr></thead>
                <tbody>
                  {attempts.map((a) => (
                    <tr key={a.id}>
                      <td><b>{a.exam_title}</b></td>
                      <td className="num">{a.correct_count}/{a.total_count}</td>
                      <td className="num"><b>{a.score}/{a.max_score}</b></td>
                      <td>{a.status === 'submitted' ? 'Đã nộp' : 'Đang làm'}</td>
                      <td>
                        {a.status === 'submitted' && (
                          <button className="btn ghost sm" onClick={() => openHistoryDetail(a.id)}>Xem chi tiết</button>
                        )}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      ) : (
        <>
          <section className="card flush" style={{ marginBottom: 16 }}>
            <div className="card-head">
              <h2>Bộ đề của bạn</h2>
              <span className="muted small">{sets ? `${sets.length} bộ đề` : ''}</span>
            </div>
            {sets === null && !err ? (
              <div className="pad"><Skeleton h={64} /></div>
            ) : !sets || sets.length === 0 ? (
              <EmptyState
                icon="file"
                title="Bạn chưa có bộ đề nào"
                hint="Bấm 'Tạo đề mới' hoặc nhân bản nhanh từ bộ đề Add-in mẫu bên dưới."
                action={<button className="btn" onClick={openNewWizard}><Icon name="plus" size={16} /> Tạo đề đầu tiên</button>}
              />
            ) : (
              <ul className="task-list">
                {sets.map((s) => (
                  <li key={s.id}>
                    <div className="task-main">
                      <b>{s.title} {s.isDraft && <span className="pill warn">Nháp</span>}</b>
                      <span className="muted small">
                        {s.questionCount} câu · {s.durationMinutes} phút · {s.visibility === 'private' ? 'Riêng tư' : s.visibility === 'public' ? 'Công khai' : 'Lớp học'}
                      </span>
                    </div>
                    <div className="row" style={{ flexWrap: 'wrap' }}>
                      <button className="btn sm" onClick={() => startTake(s.id)}>Làm bài</button>
                      {isStaff && onHostExamSet && (
                        <button className="btn sm ghost" onClick={() => onHostExamSet(s.id)}>Mở Live</button>
                      )}
                      {s.isOwner && (
                        <button className="btn sm ghost" onClick={() => openEditWizard(s)}>Sửa</button>
                      )}
                      <button className="btn sm ghost" onClick={async () => { await apiFetch(`/api/lms/self/exam-sets/${s.id}/duplicate`, { method: 'POST' }); toast('Đã nhân bản bộ đề'); loadAll(); }}>Nhân bản</button>
                      {s.isOwner && (
                        <button className="btn sm ghost" onClick={async () => { await apiFetch(`/api/lms/self/exam-sets/${s.id}`, { method: 'DELETE' }); toast('Đã xóa bộ đề'); loadAll(); }}>Xóa</button>
                      )}
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>

          <section className="card flush" style={{ marginBottom: 16 }}>
            <div className="card-head">
              <h2 style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                Thư viện đề Live Quiz mẫu 3 môn (Excel · Word · PowerPoint)
                <HelpTip topic="live" label="Hướng dẫn tạo & tổ chức Live Quiz" />
              </h2>
              <span className="muted small">{quizTemplates.length} đề · 24 câu trắc nghiệm MOS</span>
            </div>
            <ul className="task-list">
              {quizTemplates.map((qt) => (
                <li key={qt.id}>
                  <div className="task-main">
                    <b>[{qt.examCode}] {qt.title}</b>
                    <span className="muted small">{qt.description} ({qt.questionCount} câu · {qt.durationMinutes} phút)</span>
                  </div>
                  <div className="row" style={{ flexWrap: 'wrap' }}>
                    <button
                      className="btn sm ghost"
                      onClick={async () => {
                        try {
                          const r = await apiFetch<any>(`/api/lms/self/quiz-templates/${qt.id}/clone`, { method: 'POST' });
                          toast(`Đã thêm "${r.title}" vào bộ đề của bạn.`);
                          await loadAll();
                        } catch (e: any) { toast(e.message, 'err'); }
                      }}
                    >
                      Dùng mẫu này
                    </button>
                    {onHostExamSet && (
                      <button
                        className="btn sm"
                        onClick={async () => {
                          try {
                            const r = await apiFetch<any>(`/api/lms/self/quiz-templates/${qt.id}/clone`, { method: 'POST' });
                            onHostExamSet(r.examSetId);
                          } catch (e: any) { toast(e.message, 'err'); }
                        }}
                      >
                        Tổ chức Live ngay
                      </button>
                    )}
                  </div>
                </li>
              ))}
            </ul>
          </section>

          <section className="card flush">
            <div className="card-head">
              <h2 style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                Thư viện đề Add-in mẫu 3 môn (MOS Practice Live)
                <HelpTip topic="addin" label="Hướng dẫn làm bài thực hành Add-in 3 môn" />
              </h2>
              <span className="muted small">{templates?.sampleExams?.length || 0} đề thực hành Excel · Word · PowerPoint</span>
            </div>
            {!templates && !err ? (
              <div className="pad"><Skeleton h={64} /></div>
            ) : !templates ? (
              <EmptyState icon="alert" title="Chưa tải được thư viện mẫu" hint="Hãy bấm 'Thử lại' sau khi máy chủ hoàn tất cập nhật." />
            ) : (
              <ul className="task-list">
                {templates.sampleExams.map((t) => (
                  <li key={t.id}>
                    <div className="task-main">
                      <b>{t.title}</b>
                      <span className="muted small">{t.description || `${t.taskCount} câu thực hành Excel · ${t.durationMinutes} phút`}</span>
                    </div>
                    <div className="row" style={{ flexWrap: 'wrap' }}>
                      {String(t.id || '').startsWith('mo') && (
                        <button
                          className="btn sm"
                          onClick={() => downloadWithAuth(`/api/samples/${encodeURIComponent(t.id)}/package.mospractice`, `${t.id}.mospractice`)}
                        >
                          Tải gói đề (.mospractice)
                        </button>
                      )}
                      {t.hasStarterXlsx && (
                        <button
                          className="btn sm ghost"
                          title="Chỉ để xem trước — không phải gói bài thực hành hoàn chỉnh."
                          onClick={() => downloadWithAuth(`/api/lms/self/addin-templates/${t.id}/xlsx?kind=starter`, `${t.id}-file-de.xlsx`)}
                        >
                          Xem trước (.xlsx)
                        </button>
                      )}
                      {isStaff && t.hasAnswerXlsx && (
                        <button className="btn sm ghost" onClick={() => downloadWithAuth(`/api/lms/self/addin-templates/${t.id}/xlsx?kind=answer`, `${t.id}-dap-an.xlsx`)}>
                          File đáp án
                        </button>
                      )}
                      <button className="btn sm ghost" onClick={() => cloneTemplate(t.id)}>Dùng mẫu này</button>
                    </div>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}

      {addinOnlyModal && (
        <div className="modal-backdrop" role="dialog" aria-modal="true" aria-label="Mở bài thực hành trong Office" onClick={() => setAddinOnlyModal(null)}>
          <div className="modal-card" style={{ maxWidth: 500 }} onClick={(e) => e.stopPropagation()}>
            <h3 style={{ marginTop: 0 }}>Bài thực hành MOS làm trực tiếp trên Office thật</h3>
            <p className="muted" style={{ lineHeight: 1.5 }}>
              Bộ đề <b>{addinOnlyModal.title}</b> ({addinOnlyModal.count} câu thực hành) chấm trực tiếp trên file Office thật bằng bộ chấm OOXML, <b>không làm dạng trắc nghiệm trên trình duyệt</b>.
            </p>
            <ul className="plain-list" style={{ fontSize: '0.88rem', marginBottom: 16 }}>
              <li><b>Windows:</b> Mở bằng <b>MosPractice Add-in</b> hoặc <b>MosPractice Desktop</b> (Excel / Word / PowerPoint).</li>
              <li><b>macOS / Linux:</b> Mở bằng <b>MosPractice Companion</b> (tự chấm khi nhấn Cmd+S / Ctrl+S).</li>
            </ul>
            <div className="row" style={{ gap: 8, justifyContent: 'flex-end', flexWrap: 'wrap' }}>
              <button type="button" className="btn ghost sm" onClick={() => setAddinOnlyModal(null)}>Đóng</button>
              {onOpenAddin && (
                <button
                  type="button"
                  className="btn sm ghost"
                  onClick={() => { setAddinOnlyModal(null); onOpenAddin(); }}
                >
                  <Icon name="download" size={14} /> Tải MosPractice (Win · Mac · Linux)
                </button>
              )}
              <button
                type="button"
                className="btn sm"
                onClick={() => {
                  const srv = encodeURIComponent(API_BASE || window.location.origin);
                  const tok = encodeURIComponent(getStoredToken());
                  window.location.href = `mospractice://open?examSet=${encodeURIComponent(addinOnlyModal.examSetId)}&server=${srv}&token=${tok}`;
                }}
              >
                Mở bằng Add-in / Desktop
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
