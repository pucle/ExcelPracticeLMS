import React, { useState } from 'react';
import { apiFetch, setStoredAuth, UserInfo } from '../api/client';
import { Icon } from '../components/ui/ui';

const MODES = [
  ['Luyện tập', 'Làm ngay trong Excel, có gợi ý và lời giải, làm lại không giới hạn.'],
  ['Bài tập', 'Giao theo lớp, có hạn nộp, tính điểm cao nhất, lần cuối hoặc trung bình.'],
  ['Thi', 'Nhập họ tên và MSSV, nộp một lần, đồng hồ do máy chủ tính.'],
  ['Thi đấu live', 'Vào phòng bằng mã PIN 6 số, xếp hạng ngay sau mỗi câu.'],
];

export function LoginPage({ onLoggedIn, onJoinPin }: { onLoggedIn: (u: UserInfo) => void; onJoinPin: () => void }) {
  const [mode, setMode] = useState<'teacher' | 'student'>('teacher');
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPw, setShowPw] = useState(false);
  const [studentCode, setStudentCode] = useState('');
  const [fullName, setFullName] = useState('');
  const [err, setErr] = useState('');
  const [loading, setLoading] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setLoading(true);
    try {
      const body = mode === 'teacher' ? { username, password } : { studentCode, fullName };
      const res = await apiFetch<{ token: string; user: UserInfo }>('/api/lms/auth/login', { method: 'POST', body: JSON.stringify(body) });
      setStoredAuth(res.token, res.user);
      onLoggedIn(res.user);
    } catch (e: any) {
      setErr(e.message || 'Đăng nhập thất bại. Kiểm tra lại thông tin rồi thử lại.');
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="login">
      <aside className="login-aside">
        <div className="login-grid" aria-hidden="true" />
        <div className="login-aside-body">
          <h2>Luyện thi MOS Excel,<br />chấm điểm ngay trên bảng tính.</h2>
          <ul>
            {MODES.map(([t, d]) => (
              <li key={t}><b>{t}</b><span>{d}</span></li>
            ))}
          </ul>
        </div>
      </aside>

      <section className="login-main">
        <div className="login-card">
          <h1>Đăng nhập</h1>
          <p className="page-sub">Học viên chỉ cần nhập MSSV (đã có tên trong danh sách lớp). Không cần mã lớp.</p>

          <div className="seg wide" role="tablist" aria-label="Loại tài khoản">
            <button type="button" role="tab" aria-selected={mode === 'teacher'} className={mode === 'teacher' ? 'on' : ''} onClick={() => setMode('teacher')}>Giáo viên / Admin</button>
            <button type="button" role="tab" aria-selected={mode === 'student'} className={mode === 'student' ? 'on' : ''} onClick={() => setMode('student')}>Học viên</button>
          </div>

          {err && <div className="alert err" role="alert">{err}</div>}

          <form onSubmit={submit}>
            {mode === 'teacher' ? (
              <>
                <label className="field"><span>Tên đăng nhập</span>
                  <input value={username} onChange={(e) => setUsername(e.target.value)} autoComplete="username" autoFocus required /></label>
                <label className="field"><span>Mật khẩu</span>
                  <div className="pw">
                    <input type={showPw ? 'text' : 'password'} value={password} onChange={(e) => setPassword(e.target.value)} autoComplete="current-password" required />
                    <button type="button" aria-label={showPw ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'} onClick={() => setShowPw(!showPw)}><Icon name={showPw ? 'eyeoff' : 'eye'} size={18} /></button>
                  </div></label>
              </>
            ) : (
              <>
                <label className="field"><span>MSSV</span>
                  <input value={studentCode} onChange={(e) => setStudentCode(e.target.value)} placeholder="Ví dụ: 20260001" autoFocus required /></label>
                <label className="field"><span>Họ và tên <em>(không bắt buộc)</em></span>
                  <input value={fullName} onChange={(e) => setFullName(e.target.value)} placeholder="Để trống nếu muốn dùng tên trong danh sách lớp" /></label>
              </>
            )}
            <button className="btn block lg" disabled={loading}>{loading ? 'Đang đăng nhập…' : 'Đăng nhập'}</button>
          </form>

          <div className="login-or"><span>hoặc</span></div>
          <button className="btn ghost block" onClick={onJoinPin}>
            <Icon name="grid" size={16} /> Chỉ vào phòng thi đấu bằng mã PIN
          </button>
        </div>
      </section>
    </div>
  );
}
