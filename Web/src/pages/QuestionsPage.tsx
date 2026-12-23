import React, { useEffect, useState } from 'react';
import { apiFetch } from '../api/client';
import { EmptyState, Icon, PageHeader, useToast } from '../components/ui/ui';

interface Question {
  id: string;
  title: string;
  qType: string;
  topicTag: string;
  difficulty: string;
  points: number;
  payload: any;
}

const SAMPLE_KAHOOT_CSV = [
  'Question,Answer 1,Answer 2,Answer 3,Answer 4,Time limit,Correct answer(s),Topic,Difficulty',
  '"Hàm nào dùng để tính tổng một vùng ô trong Excel?",SUM,AVERAGE,COUNT,MAX,20,1,MO-210,easy',
  '"Phím tắt nào dùng để chuyển đổi tham chiếu tuyệt đối ($A$1)?",F2,F4,F9,Ctrl+Shift+$,25,2,MO-210,medium',
  '"Hàm VLOOKUP mặc định dò tìm theo cột đầu tiên bên trái của bảng.",Đúng,Sai,,,15,1,MO-210,easy',
  '"Những hàm nào thuộc nhóm hàm điều kiện?",SUMIF,COUNTIF,VLOOKUP,AVERAGEIF,30,"1,2,4",MO-210,hard',
].join('\n');

const SAMPLE_JSON = JSON.stringify(
  {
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
        question: 'Nhập tên hàm đếm các ô không rỗng trong Excel:',
        qType: 'short_text',
        acceptedAnswers: ['COUNTA', '=COUNTA'],
        topicTag: 'MO-210',
        difficulty: 'medium',
        points: 1000,
      },
    ],
  },
  null,
  2,
);

const MOS_TOPICS = [
  'MO-210 | Manage worksheets and workbooks',
  'MO-210 | Manage data in cells and ranges',
  'MO-210 | Manage tables and table data',
  'MO-210 | Formulas and functions',
  'MO-210 | Manage charts',
  'MO-211 | Expert',
];

function downloadText(filename: string, text: string, mime = 'text/plain;charset=utf-8') {
  const blob = new Blob(['\ufeff' + text], { type: mime });
  const a = document.createElement('a');
  a.href = URL.createObjectURL(blob);
  a.download = filename;
  a.click();
}

const QTYPE_LABEL: Record<string, string> = {
  mcq_single: 'Trắc nghiệm 1 đáp án', mcq_multi: 'Nhiều đáp án', true_false: 'Đúng / Sai',
  short_text: 'Điền từ ngắn', order: 'Sắp xếp', excel_task: 'Thực hành Excel',
};
const DIFF: Record<string, [string, string]> = { easy: ['Dễ', 'ok'], medium: ['Trung bình', ''], hard: ['Khó', 'bad'] };

export function QuestionsPage() {
  const [items, setItems] = useState<Question[]>([]);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [qType, setQType] = useState('mcq_single');
  const [title, setTitle] = useState('');
  const [topicTag, setTopicTag] = useState('MO-210');
  const [difficulty, setDifficulty] = useState('medium');
  const [points, setPoints] = useState(1000);
  const [optionsText, setOptionsText] = useState('SUM\nAVERAGE\nCOUNT\nMAX');
  const [correctText, setCorrectText] = useState('0');
  const [filterType, setFilterType] = useState('');
  const [filterTopic, setFilterTopic] = useState('');
  const [filterApp, setFilterApp] = useState<string>('');
  const [appMap, setAppMap] = useState<Record<string, { app: string; exam_code: string; status: string }>>({});
  const [bulkMoveApp, setBulkMoveApp] = useState<'excel' | 'word' | 'powerpoint'>('excel');
  const [search, setSearch] = useState('');
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [importOpen, setImportOpen] = useState(false);
  const [formOpen, setFormOpen] = useState(false);
  const toast = useToast();
  const [bulkText, setBulkText] = useState('');
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  useEffect(() => { if (msg) { toast(msg); setMsg(''); } }, [msg]);
  useEffect(() => { if (err) { toast(err, 'err'); setErr(''); } }, [err]);

  async function load() {
    const qs = filterType ? `?qType=${encodeURIComponent(filterType)}` : '';
    const [list, cmap] = await Promise.all([
      apiFetch<Question[]>(`/api/lms/questions${qs}`),
      apiFetch<any>('/api/authoring/classification/map').catch(() => ({ question: {} })),
    ]);
    setItems(list);
    setAppMap(cmap?.question || {});
  }

  function resolveQuestionApp(q: Question): string {
    const rec = appMap[q.id];
    if (rec?.app) return rec.app;
    const t = `${q.title} ${q.topicTag}`.toLowerCase();
    if (t.includes('mo-110') || t.includes('mo110') || t.includes('word')) return 'word';
    if (t.includes('mo-310') || t.includes('mo310') || t.includes('powerpoint') || t.includes('slide')) return 'powerpoint';
    return 'excel';
  }

  async function bulkMoveSubject() {
    if (!selectedIds.length) return;
    try {
      const res = await apiFetch<any>('/api/authoring/classification/confirm', {
        method: 'POST',
        body: JSON.stringify({
          items: selectedIds.map((id) => ({ entity_type: 'question', id, app: bulkMoveApp })),
        }),
      });
      setMsg(`Đã chuyển môn cho ${res.confirmed} câu hỏi sang ${bulkMoveApp.toUpperCase()}.`);
      setSelectedIds([]);
      await load();
    } catch (e: any) {
      setErr(e.message || 'Không thể chuyển môn.');
    }
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message));
  }, [filterType]);

  function resetForm() {
    setEditingId(null);
    setQType('mcq_single');
    setTitle('');
    setTopicTag('MO-210');
    setDifficulty('medium');
    setPoints(1000);
    setOptionsText('SUM\nAVERAGE\nCOUNT\nMAX');
    setCorrectText('0');
  }

  function startEdit(q: Question) {
    setErr('');
    setMsg('');
    setEditingId(q.id);
    setQType(q.qType);
    setTitle(q.payload?.prompt || q.title);
    setTopicTag(q.topicTag || 'MO-210');
    setDifficulty(q.difficulty || 'medium');
    setPoints(q.points || 1000);
    if (q.qType === 'short_text') {
      setOptionsText('');
      setCorrectText((q.payload?.acceptedAnswers || []).join(' | '));
    } else if (q.qType === 'order') {
      setOptionsText((q.payload?.correctOrder || q.payload?.items || []).join('\n'));
      setCorrectText('');
    } else if (q.qType === 'excel_task') {
      setOptionsText('');
      setCorrectText('');
    } else {
      setOptionsText((q.payload?.options || []).join('\n'));
      setCorrectText((q.payload?.correctIndices || [0]).join(','));
    }
    window.scrollTo({ top: 0, behavior: 'smooth' });
    setFormOpen(true);
  }

  async function saveQuestion(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setMsg('');
    try {
      const options = optionsText
        .split('\n')
        .map((s) => s.trim())
        .filter(Boolean);
      const payload =
        qType === 'short_text'
          ? {
              prompt: title,
              acceptedAnswers: correctText
                .split('|')
                .map((s) => s.trim())
                .filter(Boolean),
            }
          : qType === 'true_false'
            ? {
                prompt: title,
                options: options.length === 2 ? options : ['Đúng', 'Sai'],
                correctIndices: [Number(correctText) || 0],
              }
            : qType === 'order'
              ? { prompt: title, items: options, correctOrder: options }
              : qType === 'excel_task'
                ? { prompt: title }
                : {
                    prompt: title,
                    options,
                    correctIndices: correctText
                      .split(',')
                      .map((s) => Number(s.trim()))
                      .filter((n) => !Number.isNaN(n)),
                  };

      if (editingId) {
        await apiFetch(`/api/lms/questions/${editingId}`, {
          method: 'PUT',
          body: JSON.stringify({ title, qType, topicTag, difficulty, points, payload }),
        });
        setMsg('Đã cập nhật câu hỏi.');
      } else {
        await apiFetch('/api/lms/questions', {
          method: 'POST',
          body: JSON.stringify({ title, qType, topicTag, difficulty, points, payload }),
        });
        setMsg('Đã thêm câu hỏi mới vào ngân hàng.');
      }
      resetForm();
      setFormOpen(false);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function deleteQuestion(q: Question) {
    if (!window.confirm(`Xóa câu hỏi "${q.title}" khỏi ngân hàng?`)) return;
    setErr('');
    setMsg('');
    try {
      await apiFetch(`/api/lms/questions/${q.id}`, { method: 'DELETE' });
      if (editingId === q.id) resetForm();
      setMsg('Đã xóa câu hỏi.');
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function runBulkImport(text: string) {
    setErr('');
    setMsg('');
    try {
      const res = await apiFetch<{ imported: number }>('/api/lms/questions/import-bulk', {
        method: 'POST',
        body: JSON.stringify({ content: text, format: 'auto', createExamSet: false, defaultPoints: 1000 }),
      });
      setMsg(`Đã nhập thành công ${res.imported} câu hỏi vào ngân hàng.`);
      setBulkText('');
      setImportOpen(false);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function bulkDeleteSelected() {
    if (selectedIds.length === 0) return;
    if (!window.confirm(`Xóa ${selectedIds.length} câu hỏi đã chọn khỏi ngân hàng?`)) return;
    setErr('');
    setMsg('');
    try {
      const res = await apiFetch<{ deleted: number }>('/api/lms/questions/bulk-delete', {
        method: 'POST',
        body: JSON.stringify({ ids: selectedIds }),
      });
      if (editingId && selectedIds.includes(editingId)) resetForm();
      setSelectedIds([]);
      setMsg(`Đã xóa ${res.deleted} câu hỏi.`);
      await load();
    } catch (e: any) {
      setErr(e.message);
    }
  }

  function toggleSelect(id: string) {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  }

  const allTopics = Array.from(new Set(items.map((q) => q.topicTag).filter(Boolean))).sort();

  const filteredItems = items.filter((q) => {
    if (filterApp && resolveQuestionApp(q) !== filterApp) return false;
    if (filterTopic && q.topicTag !== filterTopic) return false;
    if (!search.trim()) return true;
    const s = search.trim().toLowerCase();
    return q.title.toLowerCase().includes(s) || (q.topicTag || '').toLowerCase().includes(s);
  });

  const allFilteredSelected = filteredItems.length > 0 && filteredItems.every((q) => selectedIds.includes(q.id));

  function toggleSelectAllFiltered() {
    if (allFilteredSelected) {
      const fset = new Set(filteredItems.map((q) => q.id));
      setSelectedIds((prev) => prev.filter((id) => !fset.has(id)));
    } else {
      setSelectedIds((prev) => Array.from(new Set([...prev, ...filteredItems.map((q) => q.id)])));
    }
  }

  const openNew = () => { resetForm(); setFormOpen(true); };
  const closeForm = () => { resetForm(); setFormOpen(false); };
  const practiceCount = items.filter((q) => q.qType === 'excel_task').length;

  return (
    <div>
      <PageHeader
        title="Câu hỏi"
        sub={`${items.length} câu: ${items.length - practiceCount} quiz, ${practiceCount} thực hành Excel. Dùng lại cho bài tập, luyện tập, thi và thi đấu live.`}
        actions={<>
          <button type="button" className="btn ghost" onClick={() => setImportOpen(true)}><Icon name="upload" size={16} /> Nhập CSV / JSON</button>
          <button type="button" className="btn" onClick={openNew}><Icon name="plus" size={16} /> Thêm câu hỏi</button>
        </>}
      />

      <section className="card flush">
        <div className="filters">
          <div className="search boxed" style={{ flex: '1 1 240px' }}>
            <Icon name="search" size={16} />
            <input value={search} onChange={(e) => setSearch(e.target.value)} placeholder="Tìm theo nội dung hoặc chủ đề" aria-label="Tìm câu hỏi" />
          </div>
          <select style={{ width: 190 }} value={filterType} onChange={(e) => setFilterType(e.target.value)} aria-label="Lọc theo loại">
            <option value="">Tất cả loại</option>
            {Object.entries(QTYPE_LABEL).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
          </select>
          {selectedIds.length > 0 && (
            <div style={{ display: 'inline-flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
              <select style={{ width: 150 }} value={bulkMoveApp} onChange={(e) => setBulkMoveApp(e.target.value as any)} aria-label="Chọn môn chuyển hàng loạt">
                <option value="excel">Excel (MO-210)</option>
                <option value="word">Word (MO-110)</option>
                <option value="powerpoint">PowerPoint (MO-310)</option>
              </select>
              <button type="button" className="btn sm" onClick={bulkMoveSubject}>Chuyển môn ({selectedIds.length})</button>
              <button type="button" className="btn danger sm" onClick={bulkDeleteSelected}>Xóa đã chọn ({selectedIds.length})</button>
            </div>
          )}
        </div>
        <div className="filters" style={{ paddingTop: 8, paddingBottom: 8 }}>
          <div className="chips" role="group" aria-label="Lọc theo môn MOS">
            {[
              ['', 'Tất cả môn'],
              ['excel', 'Excel · MO-210'],
              ['word', 'Word · MO-110'],
              ['powerpoint', 'PowerPoint · MO-310'],
              ['unclassified', 'Chưa phân loại'],
            ].map(([k, lbl]) => (
              <button key={k} className={filterApp === k ? 'on' : ''} onClick={() => setFilterApp(k)}>{lbl}</button>
            ))}
          </div>
        </div>
        {allTopics.length > 0 && (
          <div className="filters" style={{ paddingTop: 10, paddingBottom: 10 }}>
            <div className="chips" role="group" aria-label="Lọc theo chủ đề">
              <button className={filterTopic === '' ? 'on' : ''} onClick={() => setFilterTopic('')}>Tất cả chủ đề</button>
              {allTopics.map((t) => (
                <button key={t} className={filterTopic === t ? 'on' : ''} onClick={() => setFilterTopic(filterTopic === t ? '' : t)}>{t}</button>
              ))}
            </div>
          </div>
        )}

        {items.length === 0 ? (
          <EmptyState
            icon="bank"
            title="Ngân hàng câu hỏi đang trống"
            hint="Thêm từng câu, hoặc nhập hàng loạt từ file CSV/JSON."
            action={<button className="btn" onClick={openNew}><Icon name="plus" size={16} /> Thêm câu hỏi đầu tiên</button>}
          />
        ) : filteredItems.length === 0 ? (
          <EmptyState icon="search" title="Không có câu hỏi khớp bộ lọc" />
        ) : (
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th style={{ width: 34 }}>
                    <input type="checkbox" aria-label="Chọn tất cả đang lọc" checked={allFilteredSelected} onChange={toggleSelectAllFiltered} />
                  </th>
                  <th>Câu hỏi</th>
                  <th>Môn</th>
                  <th>Loại</th>
                  <th>Chủ đề</th>
                  <th>Độ khó</th>
                  <th className="num">Điểm</th>
                  <th></th>
                </tr>
              </thead>
              <tbody>
                {filteredItems.map((q) => {
                  const [dl, dc] = DIFF[q.difficulty] || [q.difficulty, ''];
                  const qApp = resolveQuestionApp(q);
                  const appStyle = qApp === 'word'
                    ? { background: '#E8F0FC', color: '#185ABD', label: 'Word · MO-110' }
                    : qApp === 'powerpoint'
                      ? { background: '#FCECE7', color: '#C43E1C', label: 'PPT · MO-310' }
                      : qApp === 'unclassified'
                        ? { background: '#F1F5F9', color: '#475569', label: 'Chưa phân loại' }
                        : { background: '#E6F4EC', color: '#107C41', label: 'Excel · MO-210' };
                  return (
                    <tr key={q.id} className={selectedIds.includes(q.id) ? 'sel' : ''}>
                      <td><input type="checkbox" aria-label={`Chọn ${q.title}`} checked={selectedIds.includes(q.id)} onChange={() => toggleSelect(q.id)} /></td>
                      <td style={{ maxWidth: 420 }}><b>{q.title}</b></td>
                      <td><span className="pill" style={{ background: appStyle.background, color: appStyle.color, fontWeight: 700 }}>{appStyle.label}</span></td>
                      <td><span className={`pill ${q.qType === 'excel_task' ? 'ok' : ''}`}>{QTYPE_LABEL[q.qType] || q.qType}</span></td>
                      <td className="muted">{q.topicTag || '—'}</td>
                      <td><span className={`pill ${dc}`}>{dl}</span></td>
                      <td className="num">{q.points}</td>
                      <td>
                        <div className="row nowrap" style={{ justifyContent: 'flex-end' }}>
                          <button type="button" className="btn ghost sm" onClick={() => startEdit(q)}>Sửa</button>
                          <button type="button" className="btn ghost sm danger-text" onClick={() => deleteQuestion(q)}>Xóa</button>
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

      {formOpen && (
        <div className="drawer-wrap" onClick={closeForm}>
          <aside className="drawer wide" role="dialog" aria-modal="true" aria-label={editingId ? 'Sửa câu hỏi' : 'Thêm câu hỏi'} onClick={(e) => e.stopPropagation()}>
            <div className="drawer-head">
              <div>
                <h2>{editingId ? 'Sửa câu hỏi' : 'Thêm câu hỏi'}</h2>
                <span className="muted small">Câu thực hành Excel chỉ dùng được trong MOS Practice Live và bài tập; câu quiz dùng cho Live Quiz.</span>
              </div>
              <button type="button" className="btn ghost sm" onClick={closeForm} aria-label="Đóng"><Icon name="x" size={16} /></button>
            </div>
          <form onSubmit={saveQuestion}>
            <label className="field">
              <span>Loại câu hỏi</span>
              <select value={qType} onChange={(e) => setQType(e.target.value)}>
                <option value="mcq_single">Trắc nghiệm 1 đáp án</option>
                <option value="mcq_multi">Trắc nghiệm nhiều đáp án</option>
                <option value="true_false">Đúng / Sai</option>
                <option value="short_text">Điền từ ngắn</option>
                <option value="order">Sắp xếp thứ tự</option>
                <option value="excel_task">Thực hành Excel (chấm bằng Grader)</option>
              </select>
            </label>
            <label className="field">
              <span>Nội dung câu hỏi</span>
              <textarea rows={2} value={title} onChange={(e) => setTitle(e.target.value)} required />
            </label>
            <div className="row">
              <label className="field" style={{ flex: 1 }}>
                <span>Chủ đề kiến thức (tag)</span>
                <input value={topicTag} onChange={(e) => setTopicTag(e.target.value)} />
              </label>
              <label className="field" style={{ flex: 1 }}>
                <span>Độ khó</span>
                <select value={difficulty} onChange={(e) => setDifficulty(e.target.value)}>
                  <option value="easy">Dễ</option>
                  <option value="medium">Trung bình</option>
                  <option value="hard">Khó</option>
                </select>
              </label>
              <label className="field" style={{ width: 95 }}>
                <span>Điểm</span>
                <input type="number" value={points} onChange={(e) => setPoints(Number(e.target.value))} />
              </label>
            </div>
            <div className="row" style={{ gap: 6, marginBottom: 12 }}>
              <span style={{ fontSize: '0.78rem', color: 'var(--muted)', fontWeight: 700 }}>Chọn nhanh chủ đề:</span>
              {MOS_TOPICS.map((t) => (
                <button
                  key={t}
                  type="button"
                  className={`btn ${topicTag === t ? '' : 'secondary'}`}
                  style={{ padding: '3px 9px', fontSize: '0.75rem' }}
                  onClick={() => setTopicTag(t)}
                >
                  {t}
                </button>
              ))}
            </div>
            {qType !== 'excel_task' && qType !== 'short_text' && (
              <label className="field">
                <span>{qType === 'order' ? 'Các bước theo đúng thứ tự (mỗi dòng 1 bước)' : 'Các lựa chọn (mỗi dòng 1 đáp án)'}</span>
                <textarea rows={4} value={optionsText} onChange={(e) => setOptionsText(e.target.value)} />
              </label>
            )}
            {qType !== 'excel_task' && qType !== 'order' && (
              <label className="field">
                <span>
                  {qType === 'short_text'
                    ? 'Đáp án chấp nhận (ngăn cách bằng |)'
                    : 'Chỉ số đáp án đúng (bắt đầu từ 0, nhiều đáp án cách nhau dấu phẩy)'}
                </span>
                <input value={correctText} onChange={(e) => setCorrectText(e.target.value)} />
              </label>
            )}
            <button className="btn">{editingId ? 'Lưu thay đổi' : 'Lưu câu hỏi'}</button>
          </form>
          </aside>
        </div>
      )}

      {importOpen && (
        <div className="drawer-wrap" onClick={() => setImportOpen(false)}>
          <aside className="drawer wide" role="dialog" aria-modal="true" aria-label="Nhập câu hỏi" onClick={(e) => e.stopPropagation()}>
            <div className="drawer-head">
              <div><h2>Nhập câu hỏi hàng loạt</h2><span className="muted small">File CSV theo định dạng Kahoot hoặc JSON.</span></div>
              <button type="button" className="btn ghost sm" onClick={() => setImportOpen(false)} aria-label="Đóng"><Icon name="x" size={16} /></button>
            </div>

          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
            <h3 style={{ margin: 0 }}>Nhập câu hỏi từ CSV (Kahoot) hoặc JSON</h3>
            <div className="row">
              <button type="button" className="btn secondary" onClick={() => downloadText('mau-kahoot.csv', SAMPLE_KAHOOT_CSV, 'text/csv;charset=utf-8')}>
                Tải mẫu CSV
              </button>
              <button type="button" className="btn secondary" onClick={() => downloadText('mau-cau-hoi.json', SAMPLE_JSON, 'application/json;charset=utf-8')}>
                Tải mẫu JSON
              </button>
            </div>
          </div>
          <label className="field">
            <span>Chọn file .csv hoặc .json (hỗ trợ cả file đề AddIn/Exams/*.json)</span>
            <input
              type="file"
              accept=".csv,.json,text/csv,application/json"
              onChange={async (e) => {
                const f = e.target.files?.[0];
                if (f) setBulkText(await f.text());
              }}
            />
          </label>
          <label className="field">
            <span>Hoặc dán trực tiếp nội dung CSV / JSON tại đây</span>
            <textarea
              rows={5}
              value={bulkText}
              onChange={(e) => setBulkText(e.target.value)}
              placeholder="Question,Answer 1,Answer 2,Answer 3,Answer 4,Time limit,Correct answer(s),Topic"
            />
          </label>
          <button type="button" className="btn success" disabled={!bulkText.trim()} onClick={() => runBulkImport(bulkText)}>
            Nhập vào ngân hàng câu hỏi
          </button>

          </aside>
        </div>
      )}
    </div>
  );
}
