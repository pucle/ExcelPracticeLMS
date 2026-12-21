import React, { useEffect, useMemo, useState } from 'react';
import { apiFetch } from '../api/client';
import { EmptyState, Icon, Skeleton, useToast } from '../components/ui/ui';

interface ExamSet {
  id: string;
  title: string;
  contentKind: string;
  durationMinutes: number;
  maxAttempts: number;
  items: Array<{ q_type: string }>;
}
interface ClassAssignment {
  id: string;
  examSetId: string;
  title: string;
  due_at: string;
  max_attempts: number;
  created: string;
}

const fmt = (s?: string) => s ? new Date(s).toLocaleString('vi-VN') : 'Không đặt hạn';

export function ClassAssignmentsPanel({ classId, className }: { classId: string; className: string }) {
  const toast = useToast();
  const [examSets, setExamSets] = useState<ExamSet[] | null>(null);
  const [assignments, setAssignments] = useState<ClassAssignment[] | null>(null);
  const [query, setQuery] = useState('');
  const [busy, setBusy] = useState('');

  async function load() {
    const [sets, rows] = await Promise.all([
      apiFetch<ExamSet[]>('/api/lms/exam-sets?kind=practice'),
      apiFetch<ClassAssignment[]>(`/api/lms/classes/${classId}/assignments`),
    ]);
    setExamSets(sets);
    setAssignments(rows);
  }
  useEffect(() => {
    setExamSets(null); setAssignments(null);
    load().catch((e) => toast(e.message, 'err'));
  }, [classId]);

  const available = useMemo(() => (examSets || []).filter((s) =>
    (s.title || '').toLowerCase().includes(query.trim().toLowerCase())), [examSets, query]);
  const assignedSetIds = new Set((assignments || []).map((a) => a.examSetId).filter(Boolean));

  async function assign(set: ExamSet) {
    setBusy(set.id);
    try {
      const assignment = await apiFetch<ClassAssignment>(`/api/lms/classes/${classId}/assignments`, {
        method: 'POST',
        // Older Render deployments still validate a required title field.
        // The current backend takes the canonical title from the exam set.
        body: JSON.stringify({ examSetId: set.id, title: set.title }),
      });
      toast(`Đã giao “${assignment.title}” cho ${className}.`);
      await load();
    } catch (e: any) { toast(e.message, 'err'); } finally { setBusy(''); }
  }

  async function revoke(a: ClassAssignment) {
    if (!window.confirm(`Thu hồi bài “${a.title}” khỏi lớp ${className}?\nHọc viên sẽ không còn thấy bài này nữa (điểm đã nộp trước đó vẫn được lưu).`)) return;
    setBusy(a.id);
    try {
      await apiFetch(`/api/lms/classes/${classId}/assignments/${a.id}`, { method: 'DELETE' });
      toast(`Đã thu hồi “${a.title}” khỏi ${className}.`);
      await load();
    } catch (e: any) { toast(e.message, 'err'); } finally { setBusy(''); }
  }

  if (!examSets || !assignments) return <div className="pad"><Skeleton h={24} /><div style={{ height: 12 }} /><Skeleton h={44} /><div style={{ height: 8 }} /><Skeleton h={44} /></div>;

  return (
    <div className="class-assignment-panel">
      <div className="pad">
        <div className="alert info" style={{ marginBottom: 16 }}>
          Chọn bộ đề thực hành Excel đã tạo từ ngân hàng câu hỏi. LMS sẽ đóng gói đề cho Add-in và giao cho lớp {className}.
        </div>
        <div className="search boxed" style={{ marginBottom: 12 }}>
          <Icon name="search" size={16} />
          <input value={query} onChange={(e) => setQuery(e.target.value)} placeholder="Tìm bộ đề" aria-label="Tìm bộ đề" />
        </div>
        {examSets.length === 0 ? (
          <EmptyState icon="sets" title="Chưa có bộ đề thực hành Excel" hint="Tạo bộ đề từ câu thực hành Excel trong mục Bộ đề trước, rồi quay lại đây để giao cho lớp." />
        ) : available.length === 0 ? (
          <EmptyState icon="search" title="Không tìm thấy bộ đề phù hợp" />
        ) : (
          <div className="class-question-list">
            {available.map((set) => (
              <div className="class-question" key={set.id}>
                <span><b>{set.title}</b><small>{set.items.length} câu · {set.durationMinutes} phút · {set.maxAttempts ? `${set.maxAttempts} lượt` : 'Không giới hạn lượt'}</small></span>
                <button className="btn sm" disabled={Boolean(busy) || assignedSetIds.has(set.id)} onClick={() => assign(set)}>
                  <Icon name="check" size={14} /> {busy === set.id ? 'Đang giao…' : assignedSetIds.has(set.id) ? 'Đã giao' : 'Giao đề'}
                </button>
              </div>
            ))}
          </div>
        )}
      </div>

      <div className="card-head"><h3>Bài đã giao cho lớp</h3><span className="muted small">{assignments.length} bài</span></div>
      {assignments.length === 0 ? (
        <EmptyState icon="file" title="Lớp chưa có bài giao" hint="Chọn một bộ đề ở trên để giao bài đầu tiên." />
      ) : (
        <div className="table-wrap">
          <table><thead><tr><th>Bài giao</th><th>Hạn nộp</th><th>Lượt làm</th><th style={{ width: 120 }}></th></tr></thead>
            <tbody>{assignments.map((a) => <tr key={a.id}>
              <td><b>{a.title}</b><div className="muted small code">{a.id}</div></td>
              <td>{fmt(a.due_at)}</td><td>{a.max_attempts ? a.max_attempts : 'Không giới hạn'}</td>
              <td style={{ textAlign: 'right' }}>
                <button
                  type="button"
                  className="btn ghost sm"
                  style={{ color: 'var(--danger)', borderColor: 'var(--danger)' }}
                  disabled={Boolean(busy)}
                  onClick={() => revoke(a)}
                >
                  {busy === a.id ? 'Đang thu hồi…' : 'Thu hồi'}
                </button>
              </td>
            </tr>)}</tbody>
          </table>
        </div>
      )}
    </div>
  );
}
