import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { Avatar, EmptyState, Icon, PageHeader, Tabs } from '../components/ui/ui';

export function ReportsPage() {
  const [rows, setRows] = useState<any[]>([]);
  const [liveRooms, setLiveRooms] = useState<any[]>([]);
  const [liveReport, setLiveReport] = useState<any | null>(null);
  const [detail, setDetail] = useState<any | null>(null);
  const [className, setClassName] = useState('');
  const [examId, setExamId] = useState('');
  const [student, setStudent] = useState('');
  const [anomalyOnly, setAnomalyOnly] = useState(false);
  const [err, setErr] = useState('');
  const [tab, setTab] = useState<'exams' | 'live'>('exams');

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
  const when = (iso?: string) => (iso ? new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '—');

  return (
    <div>
      <PageHeader
        title="Báo cáo & kết quả"
        sub="Điểm và thời gian làm của bài thi, cùng thống kê các trận thi đấu live."
        actions={<>
          <button className="btn ghost" onClick={() => load().catch((e) => setErr(e.message))}>Làm mới</button>
          <button className="btn" onClick={downloadCsv}><Icon name="download" size={16} /> Xuất CSV</button>
        </>}
      />
      {err && <div className="alert err" role="alert">{err}</div>}

      <div className="kpi-grid">
        <div className="kpi-card"><div className="kpi-label">Bài đã nộp</div><div className="kpi-value">{rows.length}</div></div>
        <div className="kpi-card"><div className="kpi-label">Điểm trung bình</div><div className="kpi-value">{avg ?? '—'}</div></div>
        <div className={`kpi-card ${flagged ? 'warn' : ''}`}><div className="kpi-label">Bài có cảnh báo</div><div className="kpi-value">{flagged}</div></div>
        <div className="kpi-card"><div className="kpi-label">Trận live</div><div className="kpi-value">{liveRooms.length}</div></div>
      </div>

      <Tabs
        value={tab}
        onChange={setTab}
        items={[{ id: 'exams', label: 'Bài thi', count: rows.length }, { id: 'live', label: 'Trận thi đấu live', count: liveRooms.length }]}
      />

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
