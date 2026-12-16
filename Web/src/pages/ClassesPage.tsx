import React, { useEffect, useMemo, useRef, useState } from 'react';
import { apiFetch } from '../api/client';
import { Avatar, EmptyState, Icon, PageHeader, Skeleton, Tabs, useToast } from '../components/ui/ui';
import { ClassAssignmentsPanel } from './ClassAssignmentsPanel';

interface ClassItem { id: string; code: string; name: string; student_count: number }
interface StudentRow { id: string; student_code: string; full_name: string; email: string }
type Pane = 'students' | 'import' | 'assignments';

const TEMPLATE = 'full_name,student_code,email\nNguyễn Văn An,SV001,an@example.com\nTrần Thị Bình,SV002,binh@example.com\n';

/** Tiny CSV reader (quotes + commas) for the pre-import preview only; the server stays the source of truth. */
function parseCsv(text: string): string[][] {
  const rows: string[][] = [];
  for (const line of text.replace(/\r/g, '').split('\n')) {
    if (!line.trim()) continue;
    const out: string[] = [];
    let cur = '', q = false;
    for (let i = 0; i < line.length; i++) {
      const ch = line[i];
      if (ch === '"') { if (q && line[i + 1] === '"') { cur += '"'; i++; } else q = !q; }
      else if (ch === ',' && !q) { out.push(cur.trim()); cur = ''; }
      else cur += ch;
    }
    out.push(cur.trim());
    rows.push(out);
  }
  return rows;
}

export function ClassesPage() {
  const toast = useToast();
  const [classes, setClasses] = useState<ClassItem[] | null>(null);
  const [selectedId, setSelectedId] = useState<string>('');
  const [students, setStudents] = useState<StudentRow[] | null>(null);
  const [pane, setPane] = useState<Pane>('students');
  const [classQuery, setClassQuery] = useState('');
  const [studentQuery, setStudentQuery] = useState('');
  const [creating, setCreating] = useState(false);
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [csvText, setCsvText] = useState('');
  const [fileName, setFileName] = useState('');
  const [busy, setBusy] = useState(false);
  const [drag, setDrag] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);
  const detailRef = useRef<HTMLElement>(null);

  const selected = classes?.find((c) => c.id === selectedId) || null;

  async function loadClasses(keep?: string) {
    const data = await apiFetch<ClassItem[]>('/api/lms/classes');
    setClasses(data);
    const want = keep || selectedId;
    if (!data.find((c) => c.id === want)) setSelectedId(data[0]?.id || '');
  }
  async function loadStudents(cid: string) {
    setStudents(null);
    setStudents(await apiFetch<StudentRow[]>(`/api/lms/classes/${cid}/students`));
  }

  useEffect(() => { loadClasses().catch((e) => toast(e.message, 'err')); }, []);
  useEffect(() => {
    if (selectedId) loadStudents(selectedId).catch((e) => toast(e.message, 'err'));
    else setStudents([]);
    setStudentQuery(''); setCsvText(''); setFileName('');
  }, [selectedId]);

  async function createClass(e: React.FormEvent) {
    e.preventDefault();
    try {
      const c = await apiFetch<ClassItem>('/api/lms/classes', { method: 'POST', body: JSON.stringify({ code: code.trim(), name: name.trim() }) });
      toast(`Đã tạo lớp ${c.code}. Bước tiếp theo: nhập danh sách học viên.`);
      setCode(''); setName(''); setCreating(false);
      await loadClasses(c.id);
      setSelectedId(c.id);
      setPane('import');
    } catch (e: any) { toast(e.message, 'err'); }
  }

  const preview = useMemo(() => {
    const rows = parseCsv(csvText);
    if (!rows.length) return { header: false, data: [] as string[][], bad: 0 };
    const header = /name|họ|mssv|code/i.test(rows[0].join(','));
    const data = header ? rows.slice(1) : rows;
    const bad = data.filter((r) => !r[0] || !r[1]).length;
    return { header, data, bad };
  }, [csvText]);

  async function runImport() {
    if (!selected || !csvText.trim()) return;
    setBusy(true);
    try {
      const form = new FormData();
      form.append('csvText', csvText);
      const res = await apiFetch<{ inserted: number; updated: number; skipped: number }>(`/api/lms/classes/${selected.id}/import-csv`, { method: 'POST', body: form });
      toast(`Đã nhập ${res.inserted} học viên mới, cập nhật ${res.updated}${res.skipped ? `, bỏ qua ${res.skipped} dòng lỗi` : ''}.`);
      setCsvText(''); setFileName('');
      await loadClasses(selected.id);
      await loadStudents(selected.id);
      setPane('students');
    } catch (e: any) { toast(e.message, 'err'); } finally { setBusy(false); }
  }

  function readFile(f: File) {
    setFileName(f.name);
    f.text().then(setCsvText);
  }
  function downloadTemplate() {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob(['\uFEFF' + TEMPLATE], { type: 'text/csv;charset=utf-8' }));
    a.download = 'mau-danh-sach-lop.csv';
    a.click();
  }

  const shownClasses = (classes || []).filter((c) => (c.code + ' ' + c.name).toLowerCase().includes(classQuery.toLowerCase()));
  const shownStudents = (students || []).filter((s) =>
    (s.full_name + ' ' + s.student_code + ' ' + (s.email || '')).toLowerCase().includes(studentQuery.toLowerCase()));
  const total = (classes || []).reduce((a, c) => a + (c.student_count || 0), 0);

  return (
    <div>
      <PageHeader
        title="Lớp học"
        sub={classes ? `${classes.length} lớp · ${total} học viên` : 'Đang tải danh sách lớp…'}
        actions={<button className="btn" onClick={() => setCreating(true)}><Icon name="plus" size={16} /> Tạo lớp</button>}
      />

      <div className="split">
        <aside className="card flush split-list" aria-label="Danh sách lớp">
          <div className="search">
            <Icon name="search" size={16} />
            <input value={classQuery} onChange={(e) => setClassQuery(e.target.value)} placeholder="Tìm theo mã hoặc tên lớp" aria-label="Tìm lớp" />
          </div>

          {creating && (
            <form className="inline-form" onSubmit={createClass}>
              <label className="field"><span>Mã lớp</span>
                <input autoFocus value={code} onChange={(e) => setCode(e.target.value)} placeholder="MOS210-01" required /></label>
              <label className="field"><span>Tên lớp</span>
                <input value={name} onChange={(e) => setName(e.target.value)} placeholder="MOS Excel · Nhóm 1" required /></label>
              <div className="row">
                <button className="btn">Tạo lớp</button>
                <button type="button" className="btn ghost" onClick={() => setCreating(false)}>Huỷ</button>
              </div>
            </form>
          )}

          {classes === null ? (
            <div className="pad"><Skeleton h={44} /><div style={{ height: 8 }} /><Skeleton h={44} /><div style={{ height: 8 }} /><Skeleton h={44} /></div>
          ) : shownClasses.length === 0 ? (
            <EmptyState
              icon="users"
              title={classes.length === 0 ? 'Chưa có lớp nào' : 'Không có lớp khớp từ khoá'}
              hint={classes.length === 0 ? 'Tạo lớp rồi nhập danh sách học viên bằng file CSV.' : undefined}
              action={classes.length === 0 ? <button className="btn" onClick={() => setCreating(true)}><Icon name="plus" size={16} /> Tạo lớp đầu tiên</button> : undefined}
            />
          ) : (
            <ul className="class-list">
              {shownClasses.map((c) => (
                <li key={c.id}>
                  <button className={c.id === selectedId ? 'active' : ''} aria-current={c.id === selectedId} onClick={() => {
                    setSelectedId(c.id); setPane('students');
                    if (window.innerWidth <= 860) setTimeout(() => detailRef.current?.scrollIntoView({ behavior: 'smooth', block: 'start' }), 60);
                  }}>
                    <span className="code">{c.code}</span>
                    <span className="name">{c.name}</span>
                    <span className="n"><Icon name="users" size={13} /> {c.student_count}</span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </aside>

        <section ref={detailRef} className="card flush split-main" aria-live="polite" style={{ scrollMarginTop: 76 }}>
          {!selected ? (
            <EmptyState icon="users" title="Chọn một lớp để xem học viên" hint="Danh sách lớp nằm ở bên trái." />
          ) : (
            <>
              <div className="detail-head">
                <div>
                  <span className="code">{selected.code}</span>
                  <h2>{selected.name}</h2>
                </div>
                {pane !== 'assignments' && <div className="row">
                  <button className="btn ghost" onClick={downloadTemplate}><Icon name="download" size={16} /> File mẫu</button>
                  <button className="btn" onClick={() => setPane('import')}><Icon name="upload" size={16} /> Nhập CSV</button>
                </div>}
              </div>
              <div className="pad-x">
                <Tabs<Pane>
                  value={pane}
                  onChange={setPane}
                  items={[
                    { id: 'students', label: 'Học viên', count: selected.student_count },
                    { id: 'import', label: 'Nhập danh sách' },
                    { id: 'assignments', label: 'Bài tập' },
                  ]}
                />
              </div>

              {pane === 'students' && (
                <>
                  <div className="pad-x pad-y">
                    <div className="search boxed">
                      <Icon name="search" size={16} />
                      <input value={studentQuery} onChange={(e) => setStudentQuery(e.target.value)} placeholder="Tìm theo tên, MSSV hoặc email" aria-label="Tìm học viên" />
                    </div>
                  </div>
                  {students === null ? (
                    <div className="pad"><Skeleton h={18} /><div style={{ height: 10 }} /><Skeleton h={18} w="85%" /><div style={{ height: 10 }} /><Skeleton h={18} w="70%" /></div>
                  ) : students.length === 0 ? (
                    <EmptyState
                      icon="upload"
                      title="Lớp chưa có học viên"
                      hint="Nhập file CSV gồm 3 cột: họ tên, MSSV, email."
                      action={<button className="btn" onClick={() => setPane('import')}><Icon name="upload" size={16} /> Nhập danh sách</button>}
                    />
                  ) : shownStudents.length === 0 ? (
                    <EmptyState icon="search" title={`Không thấy “${studentQuery}” trong lớp này`} />
                  ) : (
                    <div className="table-wrap">
                      <table>
                        <thead><tr><th>Học viên</th><th>MSSV</th><th>Email</th></tr></thead>
                        <tbody>
                          {shownStudents.map((s) => (
                            <tr key={s.id}>
                              <td><span className="who"><Avatar name={s.full_name} size={28} />{s.full_name}</span></td>
                              <td><span className="code">{s.student_code}</span></td>
                              <td className="muted">{s.email || '—'}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  )}
                </>
              )}

              {pane === 'import' && (
                <div className="pad">
                  <div
                    className={`drop ${drag ? 'over' : ''}`}
                    onDragOver={(e) => { e.preventDefault(); setDrag(true); }}
                    onDragLeave={() => setDrag(false)}
                    onDrop={(e) => { e.preventDefault(); setDrag(false); const f = e.dataTransfer.files?.[0]; if (f) readFile(f); }}
                  >
                    <Icon name="upload" size={22} />
                    <div>
                      <b>{fileName || 'Kéo thả file CSV vào đây'}</b>
                      <span>hoặc <button type="button" className="link" onClick={() => fileRef.current?.click()}>chọn từ máy</button>. Cột: họ tên, MSSV, email.</span>
                    </div>
                    <input ref={fileRef} type="file" accept=".csv,text/csv" hidden onChange={(e) => e.target.files?.[0] && readFile(e.target.files[0])} />
                  </div>

                  <label className="field" style={{ marginTop: 16 }}>
                    <span>Hoặc dán nội dung CSV</span>
                    <textarea rows={5} value={csvText} onChange={(e) => { setCsvText(e.target.value); setFileName(''); }} placeholder={TEMPLATE} spellCheck={false} />
                  </label>

                  {preview.data.length > 0 && (
                    <div className="preview">
                      <div className="preview-head">
                        <b>{preview.data.length} dòng sẽ được nhập</b>
                        {preview.bad > 0 && <span className="pill warn">{preview.bad} dòng thiếu tên hoặc MSSV</span>}
                      </div>
                      <table>
                        <tbody>
                          {preview.data.slice(0, 4).map((r, i) => (
                            <tr key={i}><td>{r[0]}</td><td><span className="code">{r[1]}</span></td><td className="muted">{r[2]}</td></tr>
                          ))}
                        </tbody>
                      </table>
                      {preview.data.length > 4 && <div className="muted small">và {preview.data.length - 4} dòng nữa</div>}
                    </div>
                  )}

                  <div className="row" style={{ marginTop: 16 }}>
                    <button className="btn" disabled={busy || preview.data.length === 0} onClick={runImport}>
                      {busy ? 'Đang nhập…' : preview.data.length ? `Nhập ${preview.data.length} học viên` : 'Nhập học viên'}
                    </button>
                    <span className="muted small">Học viên trùng MSSV sẽ được cập nhật, không bị nhân đôi.</span>
                  </div>
                </div>
              )}
              {pane === 'assignments' && <ClassAssignmentsPanel classId={selected.id} className={`${selected.code} · ${selected.name}`} />}
            </>
          )}
        </section>
      </div>
    </div>
  );
}
