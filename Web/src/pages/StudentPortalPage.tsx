import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken, UserInfo } from '../api/client';
import { Avatar, EmptyState, Icon, Skeleton } from '../components/ui/ui';

const MODE_LABEL: Record<string, string> = { exam: 'Thi', practice: 'Luyện tập', assignment: 'Bài tập', live: 'Thi đấu live' };
const fmt = (iso?: string) => (iso ? new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '—');
const mmss = (s: number) => `${Math.floor(s / 60)}:${String(Math.round(s % 60)).padStart(2, '0')}`;

export function StudentPortalPage({ user, onOpenAddin }: { user: UserInfo; onOpenAddin?: () => void }) {
  const [data, setData] = useState<any | null>(null);
  const [err, setErr] = useState('');

  useEffect(() => {
    const p = new URLSearchParams({ studentCode: user.studentCode || user.username });
    apiFetch(`/api/lms/student/overview?${p.toString()}`).then(setData).catch((e) => setErr(e.message));
  }, [user]);

  const assignments: any[] = data?.assignments || [];
  const history: any[] = data?.examHistory || [];
  const best = history.length ? Math.max(...history.map((h) => h.score_1000 || 0)) : null;
  const avg = history.length ? Math.round(history.reduce((a, h) => a + (h.score_1000 || 0), 0) / history.length) : null;
  const pending = assignments.filter((a) => !a.myAttempts).length;

  return (
    <div>
      <div className="student-hero">
        <Avatar name={user.displayName} size={56} />
        <div>
          <h1 className="page-title">Xin chào, {user.displayName}</h1>
          <p className="page-sub">
            <span className="code">{user.studentCode}</span>
            {user.className ? ` · Lớp ${user.className}` : ''}
          </p>
        </div>
      </div>

      {err && <div className="alert err" role="alert">{err}</div>}

      {onOpenAddin && (
        <div className="alert ok" style={{ display: 'flex', gap: 12, alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
          <span>Làm bài thực hành Excel: dùng trực tiếp trên web (Chrome/Edge) hoặc cài add-in một lần.</span>
          <button className="btn sm" onClick={onOpenAddin}><Icon name="download" size={14} /> Tải add-in Excel</button>
        </div>
      )}
      <div className="kpi-grid">
        {[
          ['Bài chưa làm', data ? pending : undefined, pending > 0 ? 'warn' : ''],
          ['Bài đã nộp', data ? history.length : undefined, ''],
          ['Điểm cao nhất', data ? (best ?? '—') : undefined, ''],
          ['Điểm trung bình', data ? (avg ?? '—') : undefined, ''],
        ].map(([k, v, tone]) => (
          <div key={k as string} className={`kpi-card ${tone}`}>
            <div className="kpi-label">{k}</div>
            <div className="kpi-value">{v === undefined ? <Skeleton h={28} w={48} /> : v}</div>
          </div>
        ))}
      </div>

      <section className="card flush">
        <div className="card-head"><h2>Bài được giao</h2><span className="muted small">{assignments.length} bài</span></div>
        {!data ? (
          <div className="pad"><Skeleton h={54} /></div>
        ) : assignments.length === 0 ? (
          <EmptyState icon="file" title="Chưa có bài nào được giao" hint="Khi giáo viên giao bài hoặc mở kỳ thi, bài sẽ hiện ở đây." />
        ) : (
          <ul className="task-list">
            {assignments.map((a) => {
              const max = a.maxAttempts || 0;
              const used = a.myAttempts || 0;
              const done = used > 0;
              return (
                <li key={a.id}>
                  <span className={`task-ico ${done ? 'done' : ''}`}><Icon name={done ? 'check' : 'file'} size={18} /></span>
                  <div className="task-main">
                    <b>{a.title}</b>
                    <span className="muted small">
                      <span className="pill">{MODE_LABEL[a.examMode] || a.examMode}</span>
                      {max ? ` · Đã làm ${used}/${max} lần` : used ? ` · Đã làm ${used} lần` : ' · Chưa làm'}
                    </span>
                    {max > 0 && <span className="bar"><i style={{ width: `${Math.min(100, (used / max) * 100)}%` }} /></span>}
                  </div>
                  <div className="task-score">
                    {a.myScore != null ? <><b>{a.myScore}</b><small>/1000</small></> : <span className="muted">—</span>}
                  </div>
                  <a
                    className="btn sm"
                    href={`excelpractice://open?package=${encodeURIComponent(`${API_BASE}/api/assignments/${a.id}/package`)}&token=${encodeURIComponent(getStoredToken())}`}
                    aria-label={`Mở bài ${a.title} trong Excel Add-in`}
                  >Mở bằng Add-in</a>
                </li>
              );
            })}
          </ul>
        )}
      </section>

      <section className="card flush">
        <div className="card-head"><h2>Lịch sử bài thi</h2><span className="muted small">{history.length} lần nộp</span></div>
        {!data ? (
          <div className="pad"><Skeleton h={18} /></div>
        ) : history.length === 0 ? (
          <EmptyState icon="clock" title="Chưa có bài thi nào đã nộp" />
        ) : (
          <div className="table-wrap">
            <table>
              <thead><tr><th>Đề thi</th><th className="num">Điểm</th><th className="num">Thời gian</th><th>Nộp lúc</th></tr></thead>
              <tbody>
                {history.map((h) => (
                  <tr key={h.id}>
                    <td>{h.exam_title || h.exam_id}</td>
                    <td className="num"><span className="score"><b>{h.score_1000}</b><i style={{ width: `${Math.min(100, (h.score_1000 || 0) / 10)}%` }} /></span></td>
                    <td className="num muted">{mmss(h.elapsed_seconds || 0)}</td>
                    <td className="muted">{fmt(h.submitted_at)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
