import React, { useEffect, useState } from 'react';
import { apiFetch } from '../api/client';
import { EmptyState, Icon, Skeleton, useToast } from '../components/ui/ui';

interface Assignment {
  id: string; title: string; description: string; dueAt: string; maxAttempts: number;
  classId: string; scoringPolicy: string; examMode: string; durationMinutes: number;
}
interface ClassItem { id: string; code: string; name: string }

const POLICY: Record<string, string> = { highest: 'Lần cao nhất', latest: 'Lần nộp cuối', average: 'Trung bình các lần' };

/** Giao bài đã đưa lên LMS từ add-in (gói .expractice) cho một lớp, đặt cách tính điểm và chế độ. */
export function AssignmentsPanel() {
  const toast = useToast();
  const [rows, setRows] = useState<Assignment[] | null>(null);
  const [classes, setClasses] = useState<ClassItem[]>([]);
  const [draft, setDraft] = useState<Record<string, Assignment>>({});
  const [saving, setSaving] = useState('');

  async function load() {
    const [a, c] = await Promise.all([apiFetch<Assignment[]>('/api/assignments'), apiFetch<ClassItem[]>('/api/lms/classes')]);
    setRows(a); setClasses(c); setDraft({});
  }
  useEffect(() => { load().catch((e) => { toast(e.message, 'err'); setRows([]); }); }, []);

  const cur = (a: Assignment) => draft[a.id] || a;
  const edit = (a: Assignment, patch: Partial<Assignment>) => setDraft((d) => ({ ...d, [a.id]: { ...cur(a), ...patch } }));

  async function save(a: Assignment) {
    const v = cur(a);
    setSaving(a.id);
    try {
      await apiFetch('/api/lms/assignments/configure', {
        method: 'POST',
        body: JSON.stringify({ assignmentId: a.id, classId: v.classId || '', scoringPolicy: v.scoringPolicy, examMode: v.examMode, durationMinutes: v.durationMinutes || 30 }),
      });
      toast(`Đã lưu cấu hình bài “${a.title}”.`);
      await load();
    } catch (e: any) { toast(e.message, 'err'); } finally { setSaving(''); }
  }

  if (rows === null) return <div className="pad"><Skeleton h={18} /><div style={{ height: 10 }} /><Skeleton h={18} w="70%" /></div>;
  if (rows.length === 0)
    return (
      <EmptyState
        icon="file"
        title="Chưa có bài giao nào"
        hint="Bài giao được đưa lên từ add-in: mở bộ đề trong add-in, chọn Xuất gói giao bài rồi tải lên LMS. Sau đó bạn gán lớp tại đây."
      />
    );
  return (
    <div className="table-wrap">
      <table>
        <thead>
          <tr><th>Bài giao</th><th>Giao cho lớp</th><th>Tính điểm</th><th>Chế độ</th><th className="num">Phút</th><th></th></tr>
        </thead>
        <tbody>
          {rows.map((a) => {
            const v = cur(a);
            const dirty = Boolean(draft[a.id]);
            return (
              <tr key={a.id}>
                <td>
                  <b>{a.title}</b>
                  <div className="muted small">
                    {a.dueAt ? `Hạn nộp ${new Date(a.dueAt).toLocaleDateString('vi-VN')}` : 'Không đặt hạn'} · {a.maxAttempts ? `tối đa ${a.maxAttempts} lần` : 'không giới hạn số lần'}
                  </div>
                </td>
                <td>
                  <select value={v.classId || ''} onChange={(e) => edit(a, { classId: e.target.value })} aria-label="Lớp được giao">
                    <option value="">Tất cả học viên</option>
                    {classes.map((c) => <option key={c.id} value={c.id}>{c.code} · {c.name}</option>)}
                  </select>
                </td>
                <td>
                  <select value={v.scoringPolicy} onChange={(e) => edit(a, { scoringPolicy: e.target.value })} aria-label="Cách tính điểm">
                    {Object.entries(POLICY).map(([k, l]) => <option key={k} value={k}>{l}</option>)}
                  </select>
                </td>
                <td>
                  <select value={v.examMode} onChange={(e) => edit(a, { examMode: e.target.value })} aria-label="Chế độ">
                    <option value="assignment">Bài tập</option>
                    <option value="exam">Thi</option>
                  </select>
                </td>
                <td className="num"><input type="number" min={1} value={v.durationMinutes} onChange={(e) => edit(a, { durationMinutes: Number(e.target.value) })} style={{ width: 76 }} aria-label="Số phút" /></td>
                <td><button className="btn sm" disabled={!dirty || saving === a.id} onClick={() => save(a)}><Icon name="check" size={14} /> {saving === a.id ? 'Đang lưu…' : 'Lưu'}</button></td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
