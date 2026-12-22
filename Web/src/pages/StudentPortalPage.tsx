import React, { useEffect, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken, UserInfo } from '../api/client';
import { Avatar, EmptyState, Icon, Skeleton, Tabs } from '../components/ui/ui';
import { StudentMosDashboard } from '../components/StudentMosDashboard';

const MODE_LABEL: Record<string, string> = { exam: 'Thi', practice: 'Luyện tập', assignment: 'Bài tập', live: 'Thi đấu live' };
const fmt = (iso?: string) => (iso ? new Date(iso).toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' }) : '—');
const mmss = (s: number) => `${Math.floor(s / 60)}:${String(Math.round(s % 60)).padStart(2, '0')}`;

export function StudentPortalPage({
  user,
  onOpenAddin,
  onOpenSelfStudy,
  onJoinPin,
}: {
  user: UserInfo;
  onOpenAddin?: () => void;
  onOpenSelfStudy?: () => void;
  onJoinPin?: (pin: string) => void;
}) {
  const [data, setData] = useState<any | null>(null);
  const [err, setErr] = useState('');
  const [quickPin, setQuickPin] = useState('');
  const [portalTab, setPortalTab] = useState<'mos' | 'class'>('mos');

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

      <Tabs
        value={portalTab}
        onChange={setPortalTab}
        items={[
          { id: 'mos', label: 'Lộ trình & Phân tích MOS 3 môn' },
          { id: 'class', label: 'Bài tập lớp & Add-in', count: assignments.length },
        ]}
      />

      {portalTab === 'mos' && (
        <StudentMosDashboard onOpenSelfStudy={() => onOpenSelfStudy?.()} />
      )}

      {portalTab === 'class' && (<>
      <section aria-label="Hành động chính" className="hero-actions">
        <div className="hero-action-card primary">
          <h3>Làm tiếp &amp; Luyện tập</h3>
          <p>{pending > 0 ? `Bạn còn ${pending} bài được giao chưa làm.` : 'Tất cả bài giao đã xong — tiếp tục luyện tập thêm!'}</p>
          <div className="row">
            {onOpenSelfStudy && <button className="btn sm" onClick={onOpenSelfStudy}>Luyện tập &amp; Làm lại câu sai</button>}
          </div>
        </div>
        <div className="hero-action-card">
          <h3>Tự tạo đề mới</h3>
          <p>Tạo bộ đề riêng (trắc nghiệm, sắp xếp, thực hành Excel) hoặc dùng 3 đề Add-in mẫu.</p>
          <div>
            {onOpenSelfStudy && <button className="btn sm" onClick={onOpenSelfStudy}><Icon name="plus" size={15} /> Tạo đề ngay</button>}
          </div>
        </div>
        <div className="hero-action-card">
          <h3>Vào phòng bằng PIN</h3>
          <p>Nhập mã PIN 6 số giáo viên chiếu để tham gia đấu trường Live.</p>
          <form
            className="pin-inline"
            onSubmit={(e) => {
              e.preventDefault();
              onJoinPin?.(quickPin.replace(/\D/g, '').slice(0, 6));
            }}
          >
            <input
              value={quickPin}
              onChange={(e) => setQuickPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
              placeholder="000000"
              aria-label="Mã PIN 6 số"
              maxLength={6}
            />
            <button className="btn sm" type="submit">Vào</button>
          </form>
        </div>
      </section>

      {onOpenAddin && (
        <div className="alert ok" style={{ display: 'flex', gap: 12, alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap' }}>
          <span>Bài thực hành MOS (Excel, Word, PowerPoint) làm trực tiếp trên ứng dụng Office thật qua MosPractice Add-in / Desktop (Windows) hoặc Companion (macOS / Linux).</span>
          <button className="btn sm" onClick={onOpenAddin}><Icon name="download" size={14} /> Tải MosPractice</button>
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
                  <button
                    type="button"
                    className="btn sm"
                    onClick={() => {
                      const pkgUrl = `${API_BASE || window.location.origin}/api/assignments/${a.id}/package`;
                      window.location.href = `mospractice://open?package=${encodeURIComponent(pkgUrl)}&token=${encodeURIComponent(getStoredToken())}`;
                    }}
                    aria-label={`Mở bài ${a.title} trong Excel Add-in`}
                  >Mở bằng Add-in</button>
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
      </>)}
    </div>
  );
}
