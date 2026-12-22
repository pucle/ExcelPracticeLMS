import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { Avatar, EmptyState, Icon, PageHeader, Skeleton, Tabs } from '../components/ui/ui';
import { TeacherMosAnalytics } from '../components/TeacherMosAnalytics';

export function ReportsPage() {
  const [rows, setRows] = useState<any[]>([]);
  const [liveRooms, setLiveRooms] = useState<any[]>([]);
  const [liveReport, setLiveReport] = useState<any | null>(null);
  const [assignmentReports, setAssignmentReports] = useState<any[]>([]);
  const [selectedAssignmentId, setSelectedAssignmentId] = useState('');
  const [assignmentReport, setAssignmentReport] = useState<any | null>(null);
  const [assignmentLoading, setAssignmentLoading] = useState(false);
  const [assignmentErr, setAssignmentErr] = useState('');
  const [detail, setDetail] = useState<any | null>(null);
  const [className, setClassName] = useState('');
  const [examId, setExamId] = useState('');
  const [student, setStudent] = useState('');
  const [anomalyOnly, setAnomalyOnly] = useState(false);
  const [err, setErr] = useState('');
  const [tab, setTab] = useState<'mos' | 'exams' | 'assignments' | 'live'>('mos');

  async function load() {
    setErr('');
    const p = new URLSearchParams();
    if (className) p.set('className', className);
    if (examId) p.set('examId', examId);
    if (student) p.set('student', student);
    if (anomalyOnly) p.set('anomalyOnly', 'true');
    const [data, rms] = await Promise.all([
      apiFetch<any[]>(`/api/lms/reports/exams?${p.toString()}`),
      apiFetch<any[]>('/api/live/rooms').catch(() => []),
    ]);
    setRows(data);
    setLiveRooms(rms);
  }

  async function openLiveReport(roomId: string) {
    setLiveReport(await apiFetch(`/api/live/rooms/${roomId}/report`));
  }

  async function loadAssignmentReports() {
    setAssignmentErr('');
    setAssignmentLoading(true);
    try {
      const data = await apiFetch<any[]>('/api/lms/reports/assignments');
      setAssignmentReports(data);
      if (!data.some((a) => a.id === selectedAssignmentId)) setSelectedAssignmentId(data[0]?.id || '');
    } catch (e: any) { setAssignmentErr(e.message); } finally { setAssignmentLoading(false); }
  }

  async function downloadLiveCsv(roomId: string, pin: string) {
    const res = await fetch(`${API_BASE}/api/live/rooms/${roomId}/report.csv`, {
      headers: { Authorization: `Bearer ${getStoredToken()}` },
    });
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `live-${pin}.csv`;
    a.click();
  }

  useEffect(() => {
    load().catch((e) => setErr(e.message));
  }, []);

  useEffect(() => {
    if (tab === 'assignments') loadAssignmentReports();
  }, [tab]);

  useEffect(() => {
    if (tab !== 'assignments' || !selectedAssignmentId) { setAssignmentReport(null); return; }
    setAssignmentReport(null);
    setAssignmentErr('');
    apiFetch(`/api/lms/reports/assignments/${selectedAssignmentId}`)
      .then(setAssignmentReport)
      .catch((e) => setAssignmentErr(e.message));
  }, [tab, selectedAssignmentId]);

  async function openDetail(id: string) {
    setDetail(await apiFetch(`/api/lms/reports/exams/${id}`));
  }

  async function downloadCsv() {
    const p = new URLSearchParams();
    if (className) p.set('className', className);
    if (examId) p.set('examId', examId);
    if (student) p.set('student', student);
    if (anomalyOnly) p.set('anomalyOnly', 'true');
    const res = await fetch(`${API_BASE}/api/lms/reports/exams.csv?${p.toString()}`, {
      headers: { Authorization: `Bearer ${getStoredToken()}` },
    });
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = 'ket-qua-thi.csv';
    a.click();
  }

  const avg = rows.length ? Math.round(rows.reduce((a, r) => a + (r.score1000 || 0), 0) / rows.length) : null;
  const flagged = rows.filter((r) => r.anomalies?.length > 0).length;
  const assignmentStudents: any[] = assignmentReport?.students || [];
  const assignmentSubmitted = assignmentStudents.filter((s) => s.attempts > 0);
  const assignmentPending = assignmentStudents.length - assignmentSubmitted.length;
  const assignmentAvg = assignmentSubmitted.length
    ? Math.round(assignmentSubmitted.reduce((sum, s) => sum + (s.score || 0), 0) / assignmentSubmitted.length)
    : null;
  const when = (iso?: string) => (iso ? new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '—');

  return (
    <div>
      <PageHeader
        title="Báo cáo & kết quả"
        sub="Xem kết quả bài thi, bài tập Add-in và các trận thi đấu live."
        actions={<>
          <button className="btn ghost" onClick={() => tab === 'assignments' ? loadAssignmentReports() : load().catch((e) => setErr(e.message))}>Làm mới</button>
          {tab === 'exams' && <button className="btn" onClick={downloadCsv}><Icon name="download" size={16} /> Xuất CSV</button>}
        </>}
      />
      {err && <div className="alert err" role="alert">{err}</div>}

      {tab === 'assignments' && assignmentReport ? (
        <div className="kpi-grid">
          <div className="kpi-card"><div className="kpi-label">Học sinh trong lớp</div><div className="kpi-value">{assignmentStudents.length}</div></div>
          <div className="kpi-card"><div className="kpi-label">Đã nộp</div><div className="kpi-value">{assignmentSubmitted.length}</div></div>
          <div className="kpi-card warn"><div className="kpi-label">Chưa làm</div><div className="kpi-value">{assignmentPending}</div></div>
          <div className="kpi-card"><div className="kpi-label">Điểm trung bình</div><div className="kpi-value">{assignmentAvg ?? '—'}</div></div>
        </div>
      ) : tab !== 'assignments' && tab !== 'mos' && (
        <div className="kpi-grid">
          <div className="kpi-card"><div className="kpi-label">Bài đã nộp</div><div className="kpi-value">{rows.length}</div></div>
          <div className="kpi-card"><div className="kpi-label">Điểm trung bình</div><div className="kpi-value">{avg ?? '—'}</div></div>
          <div className={`kpi-card ${flagged ? 'warn' : ''}`}><div className="kpi-label">Bài có cảnh báo</div><div className="kpi-value">{flagged}</div></div>
          <div className="kpi-card"><div className="kpi-label">Trận live</div><div className="kpi-value">{liveRooms.length}</div></div>
        </div>
      )}

      <Tabs
        value={tab}
        onChange={setTab}
        items={[
          { id: 'mos', label: 'Phân tích MOS 3 môn' },
          { id: 'exams', label: 'Bài thi', count: rows.length },
          { id: 'assignments', label: 'Bài tập', count: assignmentReports.length },
          { id: 'live', label: 'Trận thi đấu live', count: liveRooms.length },
        ]}
      />

      {tab === 'mos' && <TeacherMosAnalytics />}

      {tab === 'assignments' && (
        <section className="card flush" style={{ marginTop: 16 }}>
          {assignmentErr && <div className="alert err" style={{ margin: 14 }}>{assignmentErr}</div>}
          {assignmentReports.length === 0 ? (
            <EmptyState icon="chart" title={assignmentLoading ? 'Đang tải bài giao…' : 'Chưa có bài tập được giao'} hint="Bài được giao cho lớp sẽ xuất hiện tại đây." />
          ) : (
            <>
              <div className="filters">
                <label className="field" style={{ flex: '1 1 320px', margin: 0 }}>
                  <span>Chọn bài giao</span>
                  <select value={selectedAssignmentId} onChange={(e) => setSelectedAssignmentId(e.target.value)}>
                    {assignmentReports.map((a) => <option key={a.id} value={a.id}>{a.classCode} · {a.title}</option>)}
                  </select>
                </label>
              </div>
              {assignmentReport ? (
                <>
                  <div className="card-head">
                    <div><h2>{assignmentReport.assignment.title}</h2><span className="muted small">{assignmentReport.assignment.classCode} · {assignmentReport.assignment.className} · Hạn: {when(assignmentReport.assignment.dueAt)}</span></div>
                    <span className="muted small">{assignmentReport.assignment.scoringPolicy === 'latest' ? 'Tính lần cuối' : assignmentReport.assignment.scoringPolicy === 'average' ? 'Tính trung bình' : 'Tính điểm cao nhất'}</span>
                  </div>
                  {assignmentStudents.length === 0 ? (
                    <EmptyState icon="users" title="Lớp chưa có học sinh" hint="Nhập danh sách học sinh vào lớp để theo dõi bài tập." />
                  ) : (
                    <div className="table-wrap">
                      <table>
                        <thead><tr><th>Học sinh</th><th>Trạng thái</th><th className="num">Lượt làm</th><th className="num">Điểm</th><th>Lần nộp cuối</th><th>Kiểm tra</th></tr></thead>
                        <tbody>{assignmentStudents.map((s: any) => (
                          <tr key={s.studentCode}>
                            <td><span className="who"><Avatar name={s.studentName} size={28} /><span>{s.studentName}<br /><span className="code">{s.studentCode}</span></span></span></td>
                            <td>{s.attempts ? <span className="pill ok">Đã nộp</span> : <span className="pill warn">Chưa làm</span>}</td>
                            <td className="num">{s.attempts}{assignmentReport.assignment.maxAttempts ? ` / ${assignmentReport.assignment.maxAttempts}` : ''}</td>
                            <td className="num">{s.score == null ? '—' : <b>{s.score} / 1000</b>}</td>
                            <td className="muted">{s.submittedAt ? when(s.submittedAt) : '—'}</td>
                            <td>{s.attempts ? (s.verified ? <span className="pill ok">Đã chấm lại</span> : <span className="pill warn">Chưa chấm lại</span>) : '—'}</td>
                          </tr>
                        ))}</tbody>
                      </table>
                    </div>
                  )}
                </>
              ) : <div className="pad"><Skeleton h={24} /><div style={{ height: 12 }} /><Skeleton h={44} /></div>}
            </>
          )}
        </section>
      )}

      {tab === 'exams' && (
        <section className="card flush" style={{ marginTop: 16 }}>
          <form className="filters" onSubmit={(e) => { e.preventDefault(); load().catch((er) => setErr(er.message)); }}>
            <input value={className} onChange={(e) => setClassName(e.target.value)} placeholder="Lớp" aria-label="Lọc theo lớp" />
            <input value={examId} onChange={(e) => setExamId(e.target.value)} placeholder="Mã đề" aria-label="Lọc theo mã đề" />
            <input value={student} onChange={(e) => setStudent(e.target.value)} placeholder="MSSV hoặc họ tên" aria-label="Tìm học viên" />
            <label className="check"><input type="checkbox" checked={anomalyOnly} onChange={(e) => setAnomalyOnly(e.target.checked)} /> Chỉ bài có cảnh báo</label>
            <button className="btn">Lọc</button>
          </form>
          {rows.length === 0 ? (
            <EmptyState icon="chart" title="Chưa có bài nộp phù hợp" hint="Thử bỏ bớt bộ lọc, hoặc chờ học viên nộp bài." />
          ) : (
            <div className="table-wrap">
              <table>
                <thead><tr><th>Học viên</th><th>Lớp</th><th>Đề thi</th><th className="num">Điểm</th><th className="num">Thời gian</th><th>Nộp lúc</th><th>Cảnh báo</th><th></th></tr></thead>
                <tbody>
                  {rows.map((r) => (
                    <tr key={r.id}>
                      <td><span className="who"><Avatar name={r.studentName} size={28} /><span>{r.studentName}<br /><span className="code">{r.studentCode}</span></span></span></td>
                      <td>{r.className || '—'}</td>
                      <td>{r.examTitle || r.examId}</td>
                      <td className="num"><span className="score"><b>{r.score1000}</b><i style={{ width: `${Math.min(100, (r.score1000 || 0) / 10)}%` }} /></span>
                        {!r.verified && <div className="muted small">chưa xác thực</div>}</td>
                      <td className="num muted">{Math.round(r.elapsedSeconds)}s</td>
                      <td className="muted">{when(r.submittedAt)}</td>
                      <td>{r.anomalies?.length > 0 ? r.anomalies.map((a: string) => <span key={a} className="pill warn" style={{ marginRight: 4 }}>{a}</span>) : <span className="muted small">Bình thường</span>}</td>
                      <td><button className="btn ghost sm" onClick={() => openDetail(r.id)}>Chi tiết</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {tab === 'live' && (
        <section className="card flush" style={{ marginTop: 16 }}>
          {liveRooms.length === 0 ? (
            <EmptyState icon="bolt" title="Chưa có trận thi đấu nào" hint="Báo cáo từng trận (độ khó câu hỏi, huy hiệu) sẽ hiện ở đây sau khi bạn tổ chức." />
          ) : (
            <div className="table-wrap">
              <table>
                <thead><tr><th>PIN</th><th>Tên trận</th><th>Chế độ</th><th>Trạng thái</th><th>Tạo lúc</th><th></th></tr></thead>
                <tbody>
                  {liveRooms.map((rm) => (
                    <tr key={rm.id}>
                      <td><span className="code">{rm.pin}</span></td>
                      <td><b>{rm.title}</b></td>
                      <td><span className="pill">{rm.mode}</span></td>
                      <td>{rm.status}</td>
                      <td className="muted">{when(rm.created_at)}</td>
                      <td><div className="row">
                        <button className="btn ghost sm" onClick={() => openLiveReport(rm.id)}>Xem báo cáo</button>
                        <button className="btn ghost sm" onClick={() => downloadLiveCsv(rm.id, rm.pin)}>CSV</button>
                      </div></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>
      )}

      {(detail || liveReport) && (
        <div className="drawer-wrap" onClick={() => { setDetail(null); setLiveReport(null); }}>
          <aside className="drawer" role="dialog" aria-modal="true" onClick={(e) => e.stopPropagation()}>
            <div className="drawer-head">
              <div>
                <h2>{detail ? detail.studentName : liveReport.title}</h2>
                <span className="muted small">{detail ? detail.studentCode : `PIN ${liveReport.pin}`}</span>
              </div>
              <button className="btn ghost sm" onClick={() => { setDetail(null); setLiveReport(null); }} aria-label="Đóng"><Icon name="x" size={16} /></button>
            </div>
            {detail && (
              <>
                <div className="kpi-grid">
                  <div className="kpi-card"><div className="kpi-label">Điểm</div><div className="kpi-value">{detail.score1000}</div></div>
                  <div className="kpi-card"><div className="kpi-label">Thời gian</div><div className="kpi-value">{Math.round(detail.elapsedSeconds)}s</div></div>
                  <div className={`kpi-card ${(detail.focusWarnings?.length ?? 0) > 0 ? 'warn' : ''}`}><div className="kpi-label">Mất focus</div><div className="kpi-value">{detail.focusWarnings?.length ?? 0}</div></div>
                </div>
                <table>
                  <thead><tr><th>Câu</th><th className="num">Điểm</th><th>Kết quả</th><th className="num">Thời gian</th></tr></thead>
                  <tbody>
                    {(detail.tasks || []).map((t: any, i: number) => (
                      <tr key={i}>
                        <td>{t.project ? <span className="muted small">{t.project}<br /></span> : null}{t.task || t.id}</td>
                        <td className="num">{t.earned}/{t.max}</td>
                        <td>{t.correct ? <span className="pill ok">Đúng</span> : <span className="pill bad">Chưa đạt</span>}</td>
                        <td className="num muted">{t.seconds ?? 0}s</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}
            {liveReport && (
              <>
                {liveReport.badges?.length > 0 && <div className="row" style={{ marginBottom: 14 }}>{liveReport.badges.map((b: any) => <span key={b.id} className="pill ok">{b.title}: {b.nickname} ({b.value})</span>)}</div>}
                <h3 style={{ margin: '0 0 8px' }}>Độ khó từng câu</h3>
                <table>
                  <thead><tr><th>#</th><th>Câu hỏi</th><th className="num">Tỉ lệ đúng</th><th className="num">TB</th></tr></thead>
                  <tbody>
                    {(liveReport.questionStats || []).map((q: any) => (
                      <tr key={q.id}>
                        <td>{q.index + 1}</td>
                        <td>{q.title}<br /><span className="muted small">{q.qType}</span></td>
                        <td className="num"><span className="score"><b>{q.correctRate}%</b><i style={{ width: `${q.correctRate}%` }} /></span></td>
                        <td className="num muted">{(q.avgResponseMs / 1000).toFixed(1)}s</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </>
            )}
          </aside>
        </div>
      )}
    </div>
  );
}
