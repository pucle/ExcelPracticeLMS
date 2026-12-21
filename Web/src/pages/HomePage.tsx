import React, { useEffect, useState } from 'react';
import { apiFetch, UserInfo } from '../api/client';
import { Avatar, EmptyState, Icon, Skeleton } from '../components/ui/ui';
import type { Tab } from '../App';

interface Counts { classes: number; students: number; questions: number; sets: number }

function greeting(): string {
  const h = new Date().getHours();
  return h < 11 ? 'Chào buổi sáng' : h < 14 ? 'Chào buổi trưa' : h < 18 ? 'Chào buổi chiều' : 'Chào buổi tối';
}
const lastName = (n: string) => n.trim().split(/\s+/).slice(-1)[0] || n;

function fmtWhen(iso?: string): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (isNaN(d.getTime())) return String(iso);
  return d.toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' });
}

export function HomePage({ user, onGo, onJoinPin }: { user: UserInfo; onGo: (t: Tab) => void; onJoinPin?: (pin: string) => void }) {
  const [counts, setCounts] = useState<Counts | null>(null);
  const [recent, setRecent] = useState<any[] | null>(null);
  const [classes, setClasses] = useState<any[]>([]);
  const [quickPin, setQuickPin] = useState('');

  useEffect(() => {
    Promise.all([
      apiFetch<any[]>('/api/lms/classes').catch(() => []),
      apiFetch<any[]>('/api/lms/questions').catch(() => []),
      apiFetch<any[]>('/api/lms/exam-sets').catch(() => []),
      apiFetch<any[]>('/api/lms/reports/exams').catch(() => []),
    ]).then(([cls, qs, sets, sessions]) => {
      setClasses(cls);
      setCounts({
        classes: cls.length,
        students: cls.reduce((a, c) => a + (c.student_count || 0), 0),
        questions: qs.length,
        sets: sets.length,
      });
      setRecent(sessions.slice(0, 6));
    });
  }, []);

  const empty = counts && counts.classes === 0 && counts.questions === 0;

  return (
    <div className="home">
      <div className="home-hello">
        <h1 className="page-title">{greeting()}, {lastName(user.displayName)}</h1>
        <p className="page-sub">
          {new Date().toLocaleDateString('vi-VN', { weekday: 'long', day: 'numeric', month: 'long' })}
          {counts ? ` — ${counts.classes} lớp, ${counts.students} học viên đang quản lý.` : ''}
        </p>
      </div>

      <section aria-label="Hành động chính" className="hero-actions">
        <div className="hero-action-card primary">
          <h3>Tổ chức &amp; làm tiếp</h3>
          <p>Mở phòng thi đấu trực tiếp hoặc tiếp tục quản lý bộ đề gần đây.</p>
          <div className="row">
            <button className="btn sm" onClick={() => onGo('live-host')}><Icon name="bolt" size={15} /> Tổ chức Live</button>
            <button className="btn sm ghost" onClick={() => onGo('exams')}>Bộ đề</button>
          </div>
        </div>
        <div className="hero-action-card">
          <h3>Tạo đề mới (4 bước)</h3>
          <p>Soạn trắc nghiệm, task Excel chấm tự động, nhập từ file Excel hoặc chọn mẫu Add-in.</p>
          <div>
            <button className="btn sm" onClick={() => onGo('self-study')}><Icon name="plus" size={15} /> Tạo đề ngay</button>
          </div>
        </div>
        <div className="hero-action-card">
          <h3>Vào phòng bằng PIN</h3>
          <p>Nhập mã PIN 6 số để tham gia thi đấu Live Quiz hoặc Excel Practice Live.</p>
          <form
            className="pin-inline"
            onSubmit={(e) => {
              e.preventDefault();
              if (onJoinPin) onJoinPin(quickPin.replace(/\D/g, '').slice(0, 6));
              else onGo('live-play');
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

      <section aria-label="Bắt đầu nhanh" className="quick">
        <button className="quick-card live" onClick={() => onGo('live-host')}>
          <span className="quick-ico"><Icon name="bolt" size={22} /></span>
          <b>Tổ chức thi đấu</b>
          <span>Mở phòng, chiếu mã PIN và chấm điểm trực tiếp.</span>
        </button>
        <button className="quick-card" onClick={() => onGo('classes')}>
          <span className="quick-ico"><Icon name="users" size={22} /></span>
          <b>Thêm lớp &amp; học viên</b>
          <span>Tạo lớp, nhập danh sách từ file CSV.</span>
        </button>
        <button className="quick-card" onClick={() => onGo('questions')}>
          <span className="quick-ico"><Icon name="bank" size={22} /></span>
          <b>Soạn câu hỏi</b>
          <span>Quiz và câu thực hành Excel có thang chấm.</span>
        </button>
        <button className="quick-card" onClick={() => onGo('exams')}>
          <span className="quick-ico"><Icon name="sets" size={22} /></span>
          <b>Giao bài &amp; bộ đề</b>
          <span>Gom câu hỏi thành bộ đề, đặt hạn nộp.</span>
        </button>
      </section>

      <div className="home-cols">
        <section className="card flush">
          <div className="card-head">
            <h2>Lượt làm bài gần đây</h2>
            <button className="btn ghost sm" onClick={() => onGo('reports')}>Xem báo cáo</button>
          </div>
          {recent === null ? (
            <div className="pad"><Skeleton h={14} /><div style={{ height: 10 }} /><Skeleton h={14} w="80%" /><div style={{ height: 10 }} /><Skeleton h={14} w="65%" /></div>
          ) : recent.length === 0 ? (
            <EmptyState
              icon="chart"
              title="Chưa có bài nộp nào"
              hint="Khi học viên nộp bài thi hoặc bài tập, điểm và thời gian làm sẽ hiện ở đây."
            />
          ) : (
            <div className="table-wrap">
              <table>
                <thead><tr><th>Học viên</th><th>Bộ đề</th><th className="num">Điểm</th><th>Nộp lúc</th></tr></thead>
                <tbody>
                  {recent.map((r, i) => (
                    <tr key={r.id || i}>
                      <td><span className="who"><Avatar name={r.studentName || '?'} size={26} />{r.studentName || '—'}</span></td>
                      <td>{r.examTitle || r.examId || '—'}</td>
                      <td className="num"><b>{r.score1000 ?? '—'}</b></td>
                      <td className="muted">{fmtWhen(r.submittedAt)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        <aside className="home-side">
          <section className="card flush">
            <div className="card-head"><h2>Tổng quan</h2></div>
            <dl className="stats">
              {[
                ['Lớp học', counts?.classes],
                ['Học viên', counts?.students],
                ['Câu hỏi', counts?.questions],
                ['Bộ đề', counts?.sets],
              ].map(([k, v]) => (
                <div key={k as string}>
                  <dt>{k}</dt>
                  <dd>{v === undefined ? <Skeleton h={16} w={28} /> : v}</dd>
                </div>
              ))}
            </dl>
          </section>

          <section className="card flush">
            <div className="card-head">
              <h2>Lớp của bạn</h2>
              <button className="btn ghost sm" onClick={() => onGo('classes')}>Tất cả</button>
            </div>
            {classes.length === 0 ? (
              <EmptyState
                icon="users"
                title={empty ? 'Bắt đầu bằng việc tạo lớp' : 'Chưa có lớp nào'}
                hint="Lớp giúp giao bài theo nhóm và báo cáo điểm theo MSSV."
                action={<button className="btn" onClick={() => onGo('classes')}><Icon name="plus" size={16} /> Tạo lớp đầu tiên</button>}
              />
            ) : (
              <ul className="mini-list">
                {classes.slice(0, 5).map((c) => (
                  <li key={c.id}>
                    <button onClick={() => onGo('classes')}>
                      <span className="code">{c.code}</span>
                      <span className="name">{c.name}</span>
                      <span className="n">{c.student_count}</span>
                    </button>
                  </li>
                ))}
              </ul>
            )}
          </section>
        </aside>
      </div>
    </div>
  );
}
