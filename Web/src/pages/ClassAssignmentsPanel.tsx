import React, { useEffect, useMemo, useState } from 'react';
import { apiFetch } from '../api/client';
import { EmptyState, Icon, Skeleton, useToast } from '../components/ui/ui';

interface PracticeQuestion {
  id: string;
  title: string;
  topicTag: string;
  payload: Record<string, any>;
  graderSpec: Record<string, any>;
}
interface ClassAssignment {
  id: string;
  title: string;
  due_at: string;
  max_attempts: number;
  created: string;
}

const fmt = (s?: string) => s ? new Date(s).toLocaleString('vi-VN') : 'Không đặt hạn';

export function ClassAssignmentsPanel({ classId, className }: { classId: string; className: string }) {
  const toast = useToast();
  const [questions, setQuestions] = useState<PracticeQuestion[] | null>(null);
  const [assignments, setAssignments] = useState<ClassAssignment[] | null>(null);
  const [selected, setSelected] = useState<string[]>([]);
  const [title, setTitle] = useState('');
  const [dueAt, setDueAt] = useState('');
  const [maxAttempts, setMaxAttempts] = useState(0);
  const [duration, setDuration] = useState(30);
  const [query, setQuery] = useState('');
  const [busy, setBusy] = useState(false);

  async function load() {
    const [qs, rows] = await Promise.all([
      apiFetch<PracticeQuestion[]>('/api/lms/questions?kind=practice'),
      apiFetch<ClassAssignment[]>(`/api/lms/classes/${classId}/assignments`),
    ]);
    setQuestions(qs);
    setAssignments(rows);
  }
  useEffect(() => { setQuestions(null); setAssignments(null); setSelected([]); load().catch((e) => toast(e.message, 'err')); }, [classId]);

  const usable = (q: PracticeQuestion) => Boolean(q.payload?.workbookSpec?.sheets?.length && q.graderSpec?.checks?.length);
  const filtered = useMemo(() => (questions || []).filter((q) =>
    (q.title + ' ' + (q.topicTag || '')).toLowerCase().includes(query.trim().toLowerCase())), [questions, query]);

  function toggle(id: string) {
    setSelected((prev) => prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]);
  }

  async function createAndAssign(e: React.FormEvent) {
    e.preventDefault();
    if (!title.trim() || !selected.length) return;
    setBusy(true);
    try {
      const assignment = await apiFetch<ClassAssignment>(`/api/lms/classes/${classId}/assignments`, {
        method: 'POST',
        body: JSON.stringify({
          title: title.trim(), questionIds: selected,
          dueAt: dueAt ? new Date(dueAt).toISOString() : '',
          maxAttempts, durationMinutes: duration,
        }),
      });
      toast(`Đã tạo bộ đề và giao “${assignment.title}” cho ${className}.`);
      setTitle(''); setSelected([]); setDueAt(''); setMaxAttempts(0);
      await load();
    } catch (e: any) { toast(e.message, 'err'); } finally { setBusy(false); }
  }

  if (!questions || !assignments) return <div className="pad"><Skeleton h={24} /><div style={{ height: 12 }} /><Skeleton h={44} /><div style={{ height: 8 }} /><Skeleton h={44} /></div>;

  return (
    <div className="class-assignment-panel">
      <div className="pad">
        <div className="alert info" style={{ marginBottom: 16 }}>
          Tạo bộ đề thực hành Excel ngay trong lớp từ ngân hàng câu hỏi. Học viên mở bài bằng Add-in; LMS tự đóng gói đề và gắn lớp.
        </div>
        <form onSubmit={createAndAssign}>
          <div className="grid-2">
            <label className="field"><span>Tên bài giao</span>
              <input value={title} onChange={(e) => setTitle(e.target.value)} placeholder={`Bài thực hành · ${className}`} required /></label>
            <label className="field"><span>Hạn nộp (không bắt buộc)</span>
              <input type="datetime-local" value={dueAt} onChange={(e) => setDueAt(e.target.value)} /></label>
            <label className="field"><span>Số lần làm (0 = không giới hạn)</span>
              <input type="number" min={0} value={maxAttempts} onChange={(e) => setMaxAttempts(Number(e.target.value))} /></label>
            <label className="field"><span>Thời lượng (phút)</span>
              <input type="number" min={1} max={600} value={duration} onChange={(e) => setDuration(Number(e.target.value))} /></label>
          </div>
          <div className="search boxed" style={{ margin: '12px 0' }}>
            <Icon name="search" size={16} />
            <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Tìm câu thực hành Excel" aria-label="Tìm câu hỏi" />
          </div>
          {questions.length === 0 ? (
            <EmptyState icon="file" title="Chưa có câu thực hành Excel" hint="Tạo câu hỏi loại Thực hành Excel trong Ngân hàng câu hỏi trước." />
          ) : filtered.length === 0 ? <EmptyState icon="search" title="Không tìm thấy câu hỏi phù hợp" /> : (
            <div className="class-question-list">
              {filtered.map((q) => {
                const ready = usable(q);
                return <label className={`class-question${ready ? '' : ' disabled'}`} key={q.id}>
                  <input type="checkbox" disabled={!ready || busy} checked={selected.includes(q.id)} onChange={() => toggle(q.id)} />
                  <span><b>{q.title}</b><small>{q.topicTag || 'Chưa gắn chủ đề'}{ready ? '' : ' · Thiếu workbook mẫu hoặc tiêu chí chấm'}</small></span>
                </label>;
              })}
            </div>
          )}
          <div className="row" style={{ marginTop: 14 }}>
            <button className="btn" disabled={busy || !title.trim() || selected.length === 0}>
              <Icon name="check" size={15} /> {busy ? 'Đang tạo và giao…' : `Tạo bộ đề và giao${selected.length ? ` (${selected.length} câu)` : ''}`}
            </button>
          </div>
        </form>
      </div>

      <div className="card-head"><h3>Bài đã giao cho lớp</h3><span className="muted small">{assignments.length} bài</span></div>
      {assignments.length === 0 ? <EmptyState icon="file" title="Lớp chưa có bài giao" hint="Chọn câu hỏi thực hành ở trên để tạo và giao bài đầu tiên." /> : (
        <div className="table-wrap">
          <table><thead><tr><th>Bài giao</th><th>Hạn nộp</th><th>Lượt làm</th></tr></thead>
            <tbody>{assignments.map((a) => <tr key={a.id}>
              <td><b>{a.title}</b><div className="muted small code">{a.id}</div></td>
              <td>{fmt(a.due_at)}</td><td>{a.max_attempts ? a.max_attempts : 'Không giới hạn'}</td>
            </tr>)}</tbody>
          </table>
        </div>
      )}
    </div>
  );
}
