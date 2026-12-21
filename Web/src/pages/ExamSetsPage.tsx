import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { EmptyState, Icon, PageHeader, useToast } from '../components/ui/ui';

const SAMPLE_KAHOOT_CSV = [
  'Question,Answer 1,Answer 2,Answer 3,Answer 4,Time limit,Correct answer(s),Topic,Difficulty',
  '"Hàm nào dùng để tính tổng một vùng ô trong Excel?",SUM,AVERAGE,COUNT,MAX,20,1,MO-210,easy',
  '"Phím tắt nào dùng để chuyển đổi tham chiếu tuyệt đối ($A$1)?",F2,F4,F9,Ctrl+Shift+$,25,2,MO-210,medium',
  '"Hàm VLOOKUP mặc định dò tìm theo cột đầu tiên bên trái của bảng.",Đúng,Sai,,,15,1,MO-210,easy',
  '"Những hàm nào thuộc nhóm hàm điều kiện?",SUMIF,COUNTIF,VLOOKUP,AVERAGEIF,30,"1,2,4",MO-210,hard',
].join('\n');

const SAMPLE_KAHOOT_JSON = JSON.stringify(
  {
    title: 'Đề thi thử MOS Excel nhanh (Kahoot JSON)',
    questions: [
      {
        question: 'Công thức nào trả về giá trị lớn nhất trong vùng B2:B10?',
        qType: 'mcq_single',
        options: ['=MAX(B2:B10)', '=MIN(B2:B10)', '=LARGE(B2:B10)', '=TOP(B2:B10)'],
        correctIndices: [0],
        topicTag: 'MO-210',
        difficulty: 'easy',
        points: 1000,
      },
      {
        question: 'Hàm nào nối chuỗi văn bản từ nhiều ô kèm dấu phân cách?',
        qType: 'mcq_single',
        options: ['CONCAT', 'TEXTJOIN', 'MID', 'TRIM'],
        correctIndices: [1],
        topicTag: 'MO-210',
        difficulty: 'medium',
        points: 1000,
      },
    ],
  },
  null,
  2,
);

function downloadFile(name: string, content: string, mime: string) {
  const blob = new Blob(['\ufeff' + content], { type: mime });
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = name;
  a.click();
}

export function ExamSetsPage({ onHostExamSet }: { onHostExamSet?: (examSetId: string) => void }) {
  const [sets, setSets] = useState<any[]>([]);
  const [questions, setQuestions] = useState<any[]>([]);
  const [builderTab, setBuilderTab] = useState<'smart' | 'import' | 'package'>('smart');
  const [checkedSetIds, setCheckedSetIds] = useState<string[]>([]);

  // Package (.json / .zip Add-in) import state
  const [pkgFile, setPkgFile] = useState<File | null>(null);
  const [pkgTitle, setPkgTitle] = useState('');
  const [pkgMode, setPkgMode] = useState('assignment');
  const [pkgDuration, setPkgDuration] = useState(30);
  const [addinTemplates, setAddinTemplates] = useState<any[]>([]);
  const [cloningTplId, setCloningTplId] = useState('');

  // Smart Builder state
  const [editingId, setEditingId] = useState<string | null>(null);
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [title, setTitle] = useState('');
  const [mode, setMode] = useState('live');
  const [durationMinutes, setDurationMinutes] = useState(20);
  const [maxAttempts, setMaxAttempts] = useState(1);
  const [scoringPolicy, setScoringPolicy] = useState('highest');

  // Filters & Auto-Pick
  const [qSearch, setQSearch] = useState('');
  const [qTypeFilter, setQTypeFilter] = useState('');
  const [topicFilter, setTopicFilter] = useState('');
  const [diffFilter, setDiffFilter] = useState('');
  const [autoCount, setAutoCount] = useState(10);

  // Import CSV / JSON state
  const [importTitle, setImportTitle] = useState('');
  const [importMode, setImportMode] = useState('live');
  const [importDuration, setImportDuration] = useState(20);
  const [importText, setImportText] = useState('');
  const [previewRows, setPreviewRows] = useState<string[][]>([]);

  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  const toast = useToast();
  const [builderOpen, setBuilderOpen] = useState(false);
  const [listQuery, setListQuery] = useState('');
  const [listMode, setListMode] = useState('');

  // Feedback goes to toasts instead of a banner that scrolls out of view.
  useEffect(() => { if (msg) { toast(msg); setMsg(''); } }, [msg]);
  useEffect(() => { if (err) { toast(err, 'err'); setErr(''); } }, [err]);

  useEffect(() => {
    apiFetch<any>('/api/lms/self/addin-templates')
      .then((res) => setAddinTemplates(res?.sampleExams || []))
      .catch(() => {});
  }, []);

  async function downloadAuthAsset(path: string, filename: string) {
    try {
      const res = await fetch(`${API_BASE}${path}`, { headers: { Authorization: `Bearer ${getStoredToken()}` } });
      if (!res.ok) throw new Error('Không tải được file mẫu');
      const blob = await res.blob();
      const a = document.createElement('a');
      a.href = URL.createObjectURL(blob);
      a.download = filename;
      a.click();
    } catch (e: any) {
      setErr(e.message || 'Lỗi tải file mẫu');
    }
  }

  async function importBundledTemplate(tplId: string) {
    setCloningTplId(tplId);
    try {
      const r = await apiFetch<any>(`/api/lms/self/addin-templates/${tplId}/clone`, { method: 'POST' });
      setMsg(`Đã nhập bộ đề mẫu "${r.title}" (${r.questionCount} câu thực hành)`);
      await load();
      setBuilderOpen(false);
    } catch (e: any) {
      setErr(e.message || 'Không nhập được bộ đề mẫu');
    } finally {
      setCloningTplId('');
    }
  }

  async function load() {
    const [es, qs] = await Promise.all([apiFetch<any[]>('/api/lms/exam-sets'), apiFetch<any[]>('/api/lms/questions')]);
    setSets(es);
    setQuestions(qs);
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message));
  }, []);

  const topics = Array.from(new Set(questions.map((q) => q.topicTag).filter(Boolean))).sort();

  const filteredQuestions = questions.filter((q) => {
    if (qTypeFilter && q.qType !== qTypeFilter) return false;
    if (topicFilter && q.topicTag !== topicFilter) return false;
    if (diffFilter && q.difficulty !== diffFilter) return false;
    if (qSearch.trim()) {
      const s = qSearch.trim().toLowerCase();
      if (!q.title.toLowerCase().includes(s) && !(q.topicTag || '').toLowerCase().includes(s)) return false;
    }
    return true;
  });

  function toggleQ(id: string) {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  }

  function autoPickRandom() {
    const pool = [...filteredQuestions];
    for (let i = pool.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [pool[i], pool[j]] = [pool[j], pool[i]];
    }
    const picked = pool.slice(0, Math.max(1, autoCount)).map((q) => q.id);
    setSelectedIds(picked);
    if (!title.trim()) {
      const label = topicFilter || qTypeFilter || 'Tổng hợp';
      setTitle(`Bộ đề ${label} (${picked.length} câu)`);
    }
  }

  function moveSelected(idx: number, dir: -1 | 1) {
    const next = [...selectedIds];
    const target = idx + dir;
    if (target < 0 || target >= next.length) return;
    [next[idx], next[target]] = [next[target], next[idx]];
    setSelectedIds(next);
  }

  function resetBuilder() {
    setEditingId(null);
    setTitle('');
    setMode('live');
    setDurationMinutes(20);
    setMaxAttempts(1);
    setScoringPolicy('highest');
    setSelectedIds([]);
  }

  function startEditSet(es: any) {
    setErr('');
    setMsg('');
    setBuilderTab('smart');
    setEditingId(es.id);
    setTitle(es.title);
    setMode(es.mode || 'live');
    setDurationMinutes(es.durationMinutes || 20);
    setMaxAttempts(es.maxAttempts ?? 1);
    setScoringPolicy(es.scoringPolicy || 'highest');
    setSelectedIds((es.items || []).map((it: any) => it.question_id));
    setBuilderOpen(true);
  }

  async function duplicateSet(es: any) {
    setErr('');
    setMsg('');
    try {
      await apiFetch('/api/lms/exam-sets', {
        method: 'POST',
        body: JSON.stringify({
          title: `${es.title} (Bản sao)`,
          mode: es.mode,
          durationMinutes: es.durationMinutes,
          maxAttempts: es.maxAttempts,
          scoringPolicy: es.scoringPolicy,
          questionIds: (es.items || []).map((it: any) => it.question_id),
        }),
      });
      setMsg(`Đã nhân bản bộ đề "${es.title}".`);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function bulkDeleteSets() {
    if (checkedSetIds.length === 0) return;
    if (!window.confirm(`Xóa ${checkedSetIds.length} bộ đề đã chọn?`)) return;
    setErr('');
    setMsg('');
    try {
      const res = await apiFetch<{ deleted: number }>('/api/lms/exam-sets/bulk-delete', {
        method: 'POST',
        body: JSON.stringify({ ids: checkedSetIds }),
      });
      if (editingId && checkedSetIds.includes(editingId)) resetBuilder();
      setCheckedSetIds([]);
      setMsg(`Đã xóa ${res.deleted} bộ đề.`);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function importAddInPackage(e: React.FormEvent) {
    e.preventDefault();
    if (!pkgFile) return;
    setErr('');
    setMsg('');
    try {
      const form = new FormData();
      form.append('file', pkgFile);
      form.append('examSetTitle', pkgTitle);
      form.append('mode', pkgMode);
      form.append('durationMinutes', String(pkgDuration));
      const res = await apiFetch<{ imported: number; examSet: any }>('/api/lms/exam-sets/import-package', {
        method: 'POST',
        body: form,
      });
      setMsg(`Đã nhập đề "${res.examSet?.title}" (${res.imported} task thực hành) giống Add-in.`);
      setPkgFile(null);
      setPkgTitle('');
      setBuilderOpen(false);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function deleteSet(es: any) {
    if (!window.confirm(`Xóa bộ đề "${es.title}"?`)) return;
    setErr('');
    setMsg('');
    try {
      await apiFetch(`/api/lms/exam-sets/${es.id}`, { method: 'DELETE' });
      if (editingId === es.id) resetBuilder();
      setMsg('Đã xóa bộ đề.');
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function saveSet(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setMsg('');
    try {
      if (editingId) {
        await apiFetch(`/api/lms/exam-sets/${editingId}`, {
          method: 'PUT',
          body: JSON.stringify({ title, mode, durationMinutes, maxAttempts, scoringPolicy, questionIds: selectedIds }),
        });
        setMsg('Đã cập nhật bộ đề.');
      } else {
        await apiFetch('/api/lms/exam-sets', {
          method: 'POST',
          body: JSON.stringify({ title, mode, durationMinutes, maxAttempts, scoringPolicy, questionIds: selectedIds }),
        });
        setMsg('Đã tạo bộ đề mới.');
      }
      resetBuilder();
      setBuilderOpen(false);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  function updateImportPreview(raw: string, filename?: string) {
    setImportText(raw);
    const trimmed = raw.trim();
    if (!trimmed) {
      setPreviewRows([]);
      return;
    }
    if (filename && !importTitle.trim()) {
      setImportTitle(filename.replace(/\.(csv|json)$/i, ''));
    }
    if (trimmed.startsWith('{') || trimmed.startsWith('[')) {
      try {
        const parsed = JSON.parse(trimmed);
        if (parsed.title && !importTitle.trim()) setImportTitle(String(parsed.title));
        const list = Array.isArray(parsed) ? parsed : parsed.questions || parsed.items || [];
        if (Array.isArray(list)) {
          setPreviewRows(list.slice(0, 6).map((q: any, i: number) => [String(i + 1), q.question || q.prompt || q.title || '-', q.qType || q.type || 'mcq']));
          return;
        }
        if (Array.isArray(parsed.projects)) {
          const tasks = parsed.projects.flatMap((p: any) => p.tasks || []);
          setPreviewRows(tasks.slice(0, 6).map((t: any, i: number) => [String(i + 1), t.text || t.id, 'excel_task']));
          return;
        }
      } catch {
        setPreviewRows([]);
        return;
      }
    }
    const lines = trimmed.split(/\r?\n/).filter(Boolean).slice(0, 7);
    setPreviewRows(lines.map((l) => l.split(',').slice(0, 4).map((c) => c.replace(/^"|"$/g, ''))));
  }

  async function importExamSet(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setMsg('');
    try {
      const res = await apiFetch<{ imported: number; examSet: any }>('/api/lms/questions/import-bulk', {
        method: 'POST',
        body: JSON.stringify({
          content: importText,
          format: 'auto',
          createExamSet: true,
          examSetTitle: importTitle,
          mode: importMode,
          durationMinutes: importDuration,
          maxAttempts: 1,
          scoringPolicy: 'highest',
          defaultPoints: importMode === 'live' ? 1000 : 100,
        }),
      });
      setMsg(`Đã nhập ${res.imported} câu và tạo bộ đề "${res.examSet?.title || importTitle}" thành công!`);
      setImportText('');
      setImportTitle('');
      setPreviewRows([]);
      setBuilderOpen(false);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  const questionById = new Map(questions.map((q) => [q.id, q]));

  const MODE_LABEL: Record<string, string> = { live: 'Thi đấu live', exam: 'Thi', practice: 'Luyện tập', assignment: 'Bài tập' };
  const kindOf = (es: any): 'practice' | 'quiz' | 'mixed' | 'empty' => {
    const types = (es.items || []).map((it: any) => questionById.get(it.question_id)?.qType).filter(Boolean);
    if (types.length === 0) return 'empty';
    const p = types.filter((t: string) => t === 'excel_task').length;
    return p === 0 ? 'quiz' : p === types.length ? 'practice' : 'mixed';
  };
  const shownSets = sets.filter((s) => {
    if (listMode && s.mode !== listMode) return false;
    return !listQuery.trim() || (s.title || '').toLowerCase().includes(listQuery.trim().toLowerCase());
  });
  const modes = Array.from(new Set(sets.map((s) => s.mode).filter(Boolean)));
  const openNew = () => { resetBuilder(); setBuilderTab('smart'); setBuilderOpen(true); };
  const closeBuilder = () => { setBuilderOpen(false); resetBuilder(); };

  return (
    <div>
      <PageHeader
        title="Bộ đề"
        sub={`${sets.length} bộ đề. Live Quiz chỉ dùng câu quiz, Excel Practice Live chỉ dùng câu thực hành.`}
        actions={<button className="btn" onClick={openNew}><Icon name="plus" size={16} /> Tạo bộ đề</button>}
      />

      <section className="card flush" style={{ marginTop: 16 }}>
        <div className="filters">
          <div className="search boxed" style={{ flex: '1 1 220px' }}>
            <Icon name="search" size={16} />
            <input value={listQuery} onChange={(e) => setListQuery(e.target.value)} placeholder="Tìm theo tên bộ đề" aria-label="Tìm bộ đề" />
          </div>
          <div className="chips" role="group" aria-label="Lọc theo chế độ">
            <button className={listMode === '' ? 'on' : ''} onClick={() => setListMode('')}>Tất cả</button>
            {modes.map((m) => (
              <button key={m} className={listMode === m ? 'on' : ''} onClick={() => setListMode(m)}>{MODE_LABEL[m] || m}</button>
            ))}
          </div>
          {checkedSetIds.length > 0 && (
            <button type="button" className="btn danger sm" onClick={bulkDeleteSets}>Xóa đã chọn ({checkedSetIds.length})</button>
          )}
        </div>

        {sets.length === 0 ? (
          <EmptyState
            icon="sets"
            title="Chưa có bộ đề nào"
            hint="Chọn câu hỏi từ ngân hàng, bốc ngẫu nhiên theo chủ đề, hoặc nhập file CSV/JSON."
            action={<button className="btn" onClick={openNew}><Icon name="plus" size={16} /> Tạo bộ đề đầu tiên</button>}
          />
        ) : shownSets.length === 0 ? (
          <EmptyState icon="search" title="Không có bộ đề khớp bộ lọc" />
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th style={{ width: 34 }}>
                    <input
                      type="checkbox"
                      aria-label="Chọn tất cả bộ đề"
                      checked={shownSets.length > 0 && shownSets.every((s) => checkedSetIds.includes(s.id))}
                      onChange={() => {
                        if (shownSets.every((s) => checkedSetIds.includes(s.id))) setCheckedSetIds([]);
                        else setCheckedSetIds(shownSets.map((s) => s.id));
                      }}
                    />
                  </th>
                  <th>Tên bộ đề</th>
                  <th>Loại câu</th>
                  <th>Chế độ</th>
                  <th className="num">Số câu</th>
                  <th className="num">Thời lượng</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {shownSets.map((s) => {
                  const kind = kindOf(s);
                  return (
                    <tr key={s.id} className={checkedSetIds.includes(s.id) ? 'sel' : ''}>
                      <td>
                        <input
                          type="checkbox"
                          aria-label={`Chọn ${s.title}`}
                          checked={checkedSetIds.includes(s.id)}
                          onChange={() => setCheckedSetIds((prev) => (prev.includes(s.id) ? prev.filter((x) => x !== s.id) : [...prev, s.id]))}
                        />
                      </td>
                      <td><b>{s.title}</b><div className="muted small">Tính điểm: {({ highest: 'lần cao nhất', last: 'lần nộp cuối', average: 'trung bình các lần' } as Record<string, string>)[s.scoringPolicy] || s.scoringPolicy}</div></td>
                      <td>
                        {kind === 'practice' && <span className="pill ok">Thực hành Excel</span>}
                        {kind === 'quiz' && <span className="pill">Quiz</span>}
                        {kind === 'mixed' && <span className="pill warn" title="Live Quiz chỉ chơi được câu quiz, Excel Practice Live chỉ chơi được câu thực hành">Trộn quiz + thực hành</span>}
                        {kind === 'empty' && <span className="muted small">Chưa có câu</span>}
                      </td>
                      <td><span className="pill">{MODE_LABEL[s.mode] || s.mode}</span></td>
                      <td className="num">{s.items?.length ?? 0}</td>
                      <td className="num muted">{s.durationMinutes} phút</td>
                      <td>
                        <div className="row nowrap" style={{ justifyContent: 'flex-end' }}>
                          {onHostExamSet && (
                            <button type="button" className="btn live sm" onClick={() => onHostExamSet(s.id)}>
                              <Icon name="bolt" size={14} /> Mở phòng
                            </button>
                          )}
                          <button type="button" className="btn ghost sm" onClick={() => startEditSet(s)}>Sửa</button>
                          <button type="button" className="btn ghost sm" onClick={() => duplicateSet(s)}>Nhân bản</button>
                          <button type="button" className="btn ghost sm danger-text" onClick={() => deleteSet(s)}>Xóa</button>
                        </div>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </section>

      {builderOpen && (
        <div className="drawer-wrap" onClick={closeBuilder}>
          <aside className="drawer wide" role="dialog" aria-modal="true" aria-label={editingId ? 'Sửa bộ đề' : 'Tạo bộ đề'} onClick={(e) => e.stopPropagation()}>
            <div className="drawer-head">
              <div>
                <h2>{editingId ? 'Sửa bộ đề' : 'Tạo bộ đề'}</h2>
                <span className="muted small">
                  {selectedIds.length === 0 ? 'Chọn câu từ ngân hàng, hoặc nhập từ file.' : (() => {
                    const p = selectedIds.filter((id) => questionById.get(id)?.qType === 'excel_task').length;
                    const q = selectedIds.length - p;
                    return `Đã chọn ${selectedIds.length} câu: ${q} quiz, ${p} thực hành.`;
                  })()}
                </span>
                {selectedIds.some((id) => questionById.get(id)?.qType === 'excel_task') && selectedIds.some((id) => questionById.get(id)?.qType !== 'excel_task') && (
                  <div className="alert warn" style={{ marginTop: 8, marginBottom: 0 }}>
                    Bộ đề trộn quiz và thực hành. Live Quiz chỉ chơi được câu quiz, Excel Practice Live chỉ chơi được câu thực hành, nên hãy tách thành hai bộ đề.
                  </div>
                )}
              </div>
              <button className="btn ghost sm" onClick={closeBuilder} aria-label="Đóng"><Icon name="x" size={16} /></button>
            </div>
        <div className="builder">
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 14 }}>
            <div className="row">
              <button
                type="button"
                className={`btn ${builderTab === 'smart' ? '' : 'secondary'}`}
                onClick={() => setBuilderTab('smart')}
              >
                {editingId ? 'Sửa bộ đề' : 'Tạo đề thông minh'}
              </button>
              <button
                type="button"
                className={`btn ${builderTab === 'import' ? '' : 'secondary'}`}
                onClick={() => setBuilderTab('import')}
              >
                Nhập CSV / JSON (Kahoot)
              </button>
              <button
                type="button"
                className={`btn ${builderTab === 'package' ? '' : 'secondary'}`}
                onClick={() => setBuilderTab('package')}
              >
                Nhập đề Add-in (.json / .zip)
              </button>
            </div>
            {editingId && builderTab === 'smart' && (
              <button type="button" className="btn secondary" onClick={resetBuilder}>
                Hủy sửa
              </button>
            )}
          </div>

          {builderTab === 'smart' ? (
            <form onSubmit={saveSet}>
              <label className="field">
                <span>Tên bộ đề</span>
                <input
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                  placeholder="VD: Đấu trường Hàm Excel Buổi 3"
                  required
                />
              </label>

              <div className="row">
                <label className="field" style={{ flex: 1 }}>
                  <span>Chế độ</span>
                  <select value={mode} onChange={(e) => setMode(e.target.value)}>
                    <option value="live">Thi đấu Live Game (Kahoot)</option>
                    <option value="exam">Thi nghiêm túc</option>
                    <option value="assignment">Bài tập</option>
                    <option value="practice">Luyện tập</option>
                  </select>
                </label>
                <label className="field" style={{ width: 95 }}>
                  <span>Phút</span>
                  <input type="number" min={1} value={durationMinutes} onChange={(e) => setDurationMinutes(Number(e.target.value))} />
                </label>
                <label className="field" style={{ width: 95 }}>
                  <span>Lần nộp</span>
                  <input type="number" min={0} value={maxAttempts} onChange={(e) => setMaxAttempts(Number(e.target.value))} />
                </label>
              </div>

              <label className="field">
                <span>Cách tính điểm</span>
                <select value={scoringPolicy} onChange={(e) => setScoringPolicy(e.target.value)}>
                  <option value="highest">Điểm cao nhất</option>
                  <option value="latest">Lần cuối cùng</option>
                  <option value="average">Trung bình cộng</option>
                </select>
              </label>

              {/* Bộ lọc thông minh + Nút chủ đề kiến thức + Bốc câu ngẫu nhiên */}
              <div style={{ background: 'var(--surface-2)', border: '1px solid var(--border)', borderRadius: 12, padding: 12, marginBottom: 12 }}>
                <div style={{ fontWeight: 700, fontSize: '0.86rem', marginBottom: 8 }}>Chọn câu hỏi nhanh &amp; thông minh</div>
                <div className="row" style={{ marginBottom: 8 }}>
                  <input
                    style={{ flex: 1, minWidth: 140 }}
                    value={qSearch}
                    onChange={(e) => setQSearch(e.target.value)}
                    placeholder="Tìm nội dung..."
                  />
                  <select style={{ width: 145 }} value={qTypeFilter} onChange={(e) => setQTypeFilter(e.target.value)}>
                    <option value="">Mọi loại</option>
                    <option value="mcq_single">Trắc nghiệm 1</option>
                    <option value="mcq_multi">Nhiều đáp án</option>
                    <option value="true_false">Đúng / Sai</option>
                    <option value="short_text">Điền từ</option>
                    <option value="order">Sắp xếp</option>
                    <option value="excel_task">Thực hành Excel</option>
                  </select>
                  <select style={{ width: 120 }} value={diffFilter} onChange={(e) => setDiffFilter(e.target.value)}>
                    <option value="">Mọi độ khó</option>
                    <option value="easy">Dễ</option>
                    <option value="medium">TB</option>
                    <option value="hard">Khó</option>
                  </select>
                </div>

                {topics.length > 0 && (
                  <div className="row" style={{ gap: 6, marginBottom: 10 }}>
                    <span style={{ fontSize: '0.78rem', color: 'var(--muted)', fontWeight: 700 }}>Chủ đề kiến thức:</span>
                    <button
                      type="button"
                      className={`btn ${topicFilter === '' ? '' : 'secondary'}`}
                      style={{ padding: '3px 10px', fontSize: '0.75rem' }}
                      onClick={() => setTopicFilter('')}
                    >
                      Tất cả
                    </button>
                    {topics.map((t) => (
                      <button
                        key={t}
                        type="button"
                        className={`btn ${topicFilter === t ? '' : 'secondary'}`}
                        style={{ padding: '3px 10px', fontSize: '0.75rem' }}
                        onClick={() => setTopicFilter(topicFilter === t ? '' : t)}
                      >
                        {t}
                      </button>
                    ))}
                  </div>
                )}

                <div className="row">
                  <input
                    type="number"
                    min={1}
                    max={100}
                    style={{ width: 72 }}
                    value={autoCount}
                    onChange={(e) => setAutoCount(Number(e.target.value))}
                  />
                  <button type="button" className="btn success" onClick={autoPickRandom} disabled={filteredQuestions.length === 0}>
                    Bốc ngẫu nhiên {Math.min(autoCount, filteredQuestions.length)} câu
                  </button>
                  <button
                    type="button"
                    className="btn secondary"
                    onClick={() => setSelectedIds(Array.from(new Set([...selectedIds, ...filteredQuestions.map((q) => q.id)])))}
                  >
                    Chọn tất cả ({filteredQuestions.length})
                  </button>
                  {selectedIds.length > 0 && (
                    <button type="button" className="btn secondary" onClick={() => setSelectedIds([])}>
                      Bỏ chọn
                    </button>
                  )}
                </div>
              </div>

              <div style={{ maxHeight: 200, overflowY: 'auto', border: '1px solid var(--border)', borderRadius: 10, padding: 8, marginBottom: 12 }}>
                {filteredQuestions.length === 0 ? (
                  <div style={{ color: 'var(--muted)', fontSize: '0.88rem', padding: 6 }}>Không có câu hỏi phù hợp bộ lọc.</div>
                ) : (
                  filteredQuestions.map((q) => (
                    <label key={q.id} className="row" style={{ padding: '4px 2px', cursor: 'pointer', flexWrap: 'nowrap' }}>
                      <input style={{ width: 'auto' }} type="checkbox" checked={selectedIds.includes(q.id)} onChange={() => toggleQ(q.id)} />
                      <span style={{ flex: 1, fontSize: '0.88rem' }}>{q.title}</span>
                      <span className="pill">{q.qType}</span>
                    </label>
                  ))
                )}
              </div>

              {selectedIds.length > 0 && (
                <div style={{ marginBottom: 12 }}>
                  <div style={{ fontWeight: 700, fontSize: '0.86rem', marginBottom: 6 }}>
                    Thứ tự câu hỏi trong đề ({selectedIds.length} câu đã chọn):
                  </div>
                  <div style={{ maxHeight: 160, overflowY: 'auto', border: '1px solid var(--border)', borderRadius: 10, padding: 6 }}>
                    {selectedIds.map((id, idx) => {
                      const q = questionById.get(id);
                      return (
                        <div key={id} className="row" style={{ justifyContent: 'space-between', padding: '4px 6px', borderBottom: '1px solid var(--border)' }}>
                          <span style={{ fontSize: '0.85rem', flex: 1 }}>
                            <strong>{idx + 1}.</strong> {q?.title || id}
                          </span>
                          <div className="row" style={{ gap: 4 }}>
                            <button type="button" className="btn secondary" style={{ padding: '2px 7px', fontSize: '0.75rem' }} onClick={() => moveSelected(idx, -1)}>
                              Lên
                            </button>
                            <button type="button" className="btn secondary" style={{ padding: '2px 7px', fontSize: '0.75rem' }} onClick={() => moveSelected(idx, 1)}>
                              Xuống
                            </button>
                            <button type="button" className="btn danger" style={{ padding: '2px 7px', fontSize: '0.75rem' }} onClick={() => toggleQ(id)}>
                              Gỡ
                            </button>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                </div>
              )}

              <button className="btn" disabled={selectedIds.length === 0}>
                {editingId ? 'Lưu cập nhật bộ đề' : `Lưu bộ đề (${selectedIds.length} câu)`}
              </button>
            </form>
          ) : builderTab === 'import' ? (
            <form onSubmit={importExamSet}>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                <span style={{ fontSize: '0.88rem', color: 'var(--muted)' }}>
                  Hỗ trợ CSV chuẩn Kahoot, JSON mảng câu hỏi, hoặc file đề ExcelPractice JSON.
                </span>
                <div className="row">
                  <button type="button" className="btn secondary" style={{ padding: '5px 10px', fontSize: '0.8rem' }} onClick={() => downloadFile('mau-kahoot.csv', SAMPLE_KAHOOT_CSV, 'text/csv;charset=utf-8')}>
                    Tải mẫu CSV
                  </button>
                  <button type="button" className="btn secondary" style={{ padding: '5px 10px', fontSize: '0.8rem' }} onClick={() => downloadFile('mau-kahoot.json', SAMPLE_KAHOOT_JSON, 'application/json;charset=utf-8')}>
                    Tải mẫu JSON
                  </button>
                </div>
              </div>

              <label className="field">
                <span>Tên bộ đề mới (để trống sẽ tự lấy theo file)</span>
                <input value={importTitle} onChange={(e) => setImportTitle(e.target.value)} placeholder="VD: Quiz Tuần 1 - Hàm cơ bản" />
              </label>

              <div className="row">
                <label className="field" style={{ flex: 1 }}>
                  <span>Chế độ bộ đề</span>
                  <select value={importMode} onChange={(e) => setImportMode(e.target.value)}>
                    <option value="live">Thi đấu Live Game (Kahoot)</option>
                    <option value="exam">Thi nghiêm túc</option>
                    <option value="assignment">Bài tập</option>
                    <option value="practice">Luyện tập</option>
                  </select>
                </label>
                <label className="field" style={{ width: 110 }}>
                  <span>Thời gian (phút)</span>
                  <input type="number" min={1} value={importDuration} onChange={(e) => setImportDuration(Number(e.target.value))} />
                </label>
              </div>

              <label className="field">
                <span>Chọn file .csv hoặc .json</span>
                <input
                  type="file"
                  accept=".csv,.json,text/csv,application/json"
                  onChange={async (e) => {
                    const f = e.target.files?.[0];
                    if (f) updateImportPreview(await f.text(), f.name);
                  }}
                />
              </label>

              <label className="field">
                <span>Hoặc dán nội dung CSV / JSON</span>
                <textarea
                  rows={5}
                  value={importText}
                  onChange={(e) => updateImportPreview(e.target.value)}
                  placeholder="Question,Answer 1,Answer 2,Answer 3,Answer 4,Time limit,Correct answer(s)"
                  required
                />
              </label>

              {previewRows.length > 0 && (
                <div style={{ marginBottom: 12, border: '1px solid var(--border)', borderRadius: 10, padding: 8, background: 'var(--surface-2)' }}>
                  <div style={{ fontWeight: 700, fontSize: '0.82rem', marginBottom: 4 }}>Xem trước dữ liệu:</div>
                  <div className="table-wrap">
                    <table>
                      <tbody>
                        {previewRows.map((r, i) => (
                          <tr key={i}>
                            {r.map((cell, ci) => (
                              <td key={ci} style={{ padding: '4px 6px', fontSize: '0.8rem' }}>
                                {cell}
                              </td>
                            ))}
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              )}

              <button className="btn success" disabled={!importText.trim()}>
                Nhập file &amp; Tạo bộ đề ngay
              </button>
            </form>
          ) : (
            <form onSubmit={importAddInPackage}>
              <p style={{ fontSize: '0.88rem', color: 'var(--muted)', marginTop: 0 }}>
                Nhập trực tiếp file đề <strong>.json</strong> hoặc gói đề <strong>.zip</strong> từ ExcelPractice Add-in (tự động tách toàn bộ Project &amp; Task kèm workbook mẫu và tiêu chí chấm).
              </p>
              <label className="field">
                <span>Chọn file đề (.json hoặc .zip)</span>
                <input
                  type="file"
                  accept=".json,.zip,application/json,application/zip"
                  onChange={(e) => {
                    const f = e.target.files?.[0] || null;
                    setPkgFile(f);
                    if (f && !pkgTitle.trim()) setPkgTitle(f.name.replace(/\.(json|zip)$/i, ''));
                  }}
                  required
                />
              </label>
              <label className="field">
                <span>Tên bộ đề (để trống sẽ lấy tiêu đề trong file đề)</span>
                <input value={pkgTitle} onChange={(e) => setPkgTitle(e.target.value)} placeholder="VD: Excel Mock Exam 01" />
              </label>
              <div className="row">
                <label className="field" style={{ flex: 1 }}>
                  <span>Chế độ sử dụng</span>
                  <select value={pkgMode} onChange={(e) => setPkgMode(e.target.value)}>
                    <option value="assignment">Bài tập (Assignment)</option>
                    <option value="exam">Thi nghiêm túc (Exam)</option>
                    <option value="live">Thi đấu Live Game</option>
                    <option value="practice">Luyện tập (Practice)</option>
                  </select>
                </label>
                <label className="field" style={{ width: 120 }}>
                  <span>Thời gian (phút)</span>
                  <input type="number" min={1} value={pkgDuration} onChange={(e) => setPkgDuration(Number(e.target.value))} />
                </label>
              </div>
              <button className="btn success" disabled={!pkgFile}>
                Nhập đề &amp; Tạo bộ đề
              </button>

              {addinTemplates.length > 0 && (
                <div style={{ marginTop: 18, paddingTop: 16, borderTop: '1px solid var(--border)' }}>
                  <div style={{ fontWeight: 800, marginBottom: 4 }}>Bộ đề Add-in mẫu có sẵn (3 đề · 23 câu chuẩn MOS)</div>
                  <p style={{ fontSize: '0.84rem', color: 'var(--muted)', margin: '0 0 10px' }}>
                    Tải file <strong>.json</strong> để tham khảo/chỉnh sửa cấu trúc, tải <strong>.xlsx</strong> để chạy thử, hoặc bấm <strong>Nhập luôn</strong> để tạo bộ đề ngay.
                  </p>
                  <div style={{ display: 'grid', gap: 10 }}>
                    {addinTemplates.map((tpl) => (
                      <div key={tpl.id} style={{ padding: 10, border: '1px solid var(--border)', borderRadius: 10, background: 'var(--surface-2)' }}>
                        <div style={{ fontWeight: 700, fontSize: '0.92rem' }}>{tpl.title}</div>
                        <div style={{ fontSize: '0.8rem', color: 'var(--muted)', margin: '2px 0 8px' }}>
                          {tpl.taskCount} câu thực hành · {tpl.durationMinutes} phút{tpl.description ? ` — ${tpl.description}` : ''}
                        </div>
                        <div className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
                          <button
                            type="button"
                            className="btn sm ghost"
                            onClick={() => downloadAuthAsset(`/api/lms/self/addin-templates/${tpl.id}/json`, `${tpl.id}.json`)}
                          >
                            ↓ Tải .json mẫu
                          </button>
                          {tpl.hasStarterXlsx && (
                            <button
                              type="button"
                              className="btn sm ghost"
                              onClick={() => downloadAuthAsset(`/api/lms/self/addin-templates/${tpl.id}/xlsx?kind=starter`, `${tpl.id}-file-de.xlsx`)}
                            >
                              ↓ File đề .xlsx
                            </button>
                          )}
                          {tpl.hasAnswerXlsx && (
                            <button
                              type="button"
                              className="btn sm ghost"
                              onClick={() => downloadAuthAsset(`/api/lms/self/addin-templates/${tpl.id}/xlsx?kind=answer`, `${tpl.id}-dap-an.xlsx`)}
                            >
                              ↓ Đáp án .xlsx
                            </button>
                          )}
                          <button
                            type="button"
                            className="btn sm"
                            disabled={cloningTplId === tpl.id}
                            onClick={() => importBundledTemplate(tpl.id)}
                          >
                            {cloningTplId === tpl.id ? 'Đang nhập…' : '+ Nhập luôn'}
                          </button>
                        </div>
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </form>
          )}
        </div>


          </aside>
        </div>
      )}
    </div>
  );
}
