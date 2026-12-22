import React, { useState } from 'react';
import { apiFetch, setStoredAuth, UserInfo } from '../api/client';

export function ProfilePage({ user, onUserUpdated }: { user: UserInfo; onUserUpdated: (u: UserInfo) => void }) {
  const [displayName, setDisplayName] = useState(user.displayName || '');
  const [currentPassword, setCurrentPassword] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [saving, setSaving] = useState(false);
  const [msg, setMsg] = useState('');
  const [err, setErr] = useState('');
  const [legacyCode, setLegacyCode] = useState(user.studentCode || '');
  const [legacyName, setLegacyName] = useState(user.displayName || '');
  const [legacyPreview, setLegacyPreview] = useState<any | null>(null);
  const [switchingRole, setSwitchingRole] = useState(false);

  async function handleSwitchRole(nextRole: 'teacher' | 'student') {
    setErr('');
    setMsg('');
    setSwitchingRole(true);
    try {
      const res = await apiFetch<{ token: string; user: UserInfo }>('/api/auth/role', {
        method: 'PUT',
        body: JSON.stringify({ role: nextRole }),
      });
      setStoredAuth(res.token, res.user);
      onUserUpdated(res.user);
      setMsg(`Đã chuyển vai trò sang ${nextRole === 'teacher' ? 'Giáo viên' : 'Học sinh / Tự học'}.`);
    } catch (e: any) {
      setErr(e.message || 'Không thể đổi vai trò');
    } finally {
      setSwitchingRole(false);
    }
  }

  async function previewLegacy() {
    setErr('');
    setMsg('');
    try {
      const res = await apiFetch<any>('/api/auth/link-legacy/preview', {
        method: 'POST',
        body: JSON.stringify({ studentCode: legacyCode.trim(), studentName: legacyName.trim() }),
      });
      setLegacyPreview(res);
    } catch (e: any) {
      setErr(e.message || 'Không tra cứu được kết quả cũ');
    }
  }

  async function confirmLegacy() {
    setErr('');
    setMsg('');
    try {
      await apiFetch('/api/auth/link-legacy/confirm', {
        method: 'POST',
        body: JSON.stringify({ studentCode: legacyCode.trim(), studentName: legacyName.trim() }),
      });
      setLegacyPreview(null);
      setMsg(`Đã liên kết kết quả cũ của MSSV ${legacyCode.trim()} vào tài khoản của bạn.`);
    } catch (e: any) {
      setErr(e.message || 'Không liên kết được kết quả cũ');
    }
  }

  const roleLabel =
    user.role === 'admin' ? 'Quản trị viên' : user.role === 'teacher' ? 'Giáo viên' : 'Học viên';

  async function handleSave(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setMsg('');
    if (newPassword && newPassword !== confirmPassword) {
      setErr('Mật khẩu mới và xác nhận mật khẩu không khớp.');
      return;
    }
    setSaving(true);
    try {
      const res = await apiFetch<{ token: string; user: UserInfo }>('/api/lms/auth/me', {
        method: 'PUT',
        body: JSON.stringify({
          displayName,
          currentPassword,
          newPassword,
        }),
      });
      setStoredAuth(res.token, res.user);
      onUserUpdated(res.user);
      setCurrentPassword('');
      setNewPassword('');
      setConfirmPassword('');
      setMsg('Đã cập nhật thông tin cá nhân.');
    } catch (e: any) {
      setErr(e.message || 'Không thể cập nhật thông tin');
    } finally {
      setSaving(false);
    }
  }

  return (
    <div style={{ maxWidth: 720 }}>
      <div className="page-header">
        <div>
          <h2>Thông tin cá nhân</h2>
          <p className="page-sub">Xem thông tin tài khoản và cập nhật tên hiển thị hoặc mật khẩu.</p>
        </div>
        <span className="pill">{roleLabel}</span>
      </div>

      {err && <div className="alert err">{err}</div>}
      {msg && <div className="alert ok">{msg}</div>}

      <div className="grid-2">
        <div className="card">
          <h3>Hồ sơ tài khoản</h3>
          <table>
            <tbody>
              <tr>
                <td style={{ color: 'var(--muted)', width: 140 }}>Tên đăng nhập</td>
                <td><strong>{user.username}</strong></td>
              </tr>
              <tr>
                <td style={{ color: 'var(--muted)' }}>Họ và tên</td>
                <td><strong>{user.displayName}</strong></td>
              </tr>
              <tr>
                <td style={{ color: 'var(--muted)' }}>Vai trò</td>
                <td><span className="pill">{roleLabel}</span></td>
              </tr>
              {user.studentCode && (
                <tr>
                  <td style={{ color: 'var(--muted)' }}>MSSV / Mã HV</td>
                  <td><strong>{user.studentCode}</strong></td>
                </tr>
              )}
              {user.classCode && (
                <tr>
                  <td style={{ color: 'var(--muted)' }}>Lớp</td>
                  <td><strong>{user.classCode} {user.className ? `— ${user.className}` : ''}</strong></td>
                </tr>
              )}
            </tbody>
          </table>
        </div>

        <div className="card">
          <h3>Chỉnh sửa thông tin</h3>
          <form onSubmit={handleSave}>
            <label className="field">
              <span>Họ và tên hiển thị</span>
              <input value={displayName} onChange={(e) => setDisplayName(e.target.value)} required />
            </label>

            {user.role !== 'student' && (
              <>
                <div style={{ fontSize: '0.84rem', fontWeight: 700, color: 'var(--muted)', margin: '12px 0 8px' }}>
                  Đổi mật khẩu (bỏ trống nếu không đổi)
                </div>
                <label className="field">
                  <span>Mật khẩu hiện tại</span>
                  <input type="password" value={currentPassword} onChange={(e) => setCurrentPassword(e.target.value)} />
                </label>
                <label className="field">
                  <span>Mật khẩu mới</span>
                  <input type="password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} />
                </label>
                <label className="field">
                  <span>Nhập lại mật khẩu mới</span>
                  <input type="password" value={confirmPassword} onChange={(e) => setConfirmPassword(e.target.value)} />
                </label>
              </>
            )}

            <button className="btn" disabled={saving}>
              {saving ? 'Đang lưu...' : 'Lưu thay đổi'}
            </button>
          </form>
        </div>
      </div>

      <div className="grid-2" style={{ marginTop: 16 }}>
        {user.role !== 'admin' && (
          <div className="card">
            <h3>Đổi vai trò sử dụng</h3>
            <p className="muted small" style={{ marginTop: 0 }}>
              Chuyển linh hoạt giữa chế độ <b>Học sinh / Tự học</b> và <b>Giáo viên</b>. Quyền truy cập được xác thực lại trên máy chủ.
            </p>
            <div className="row" style={{ gap: 8 }}>
              <button
                type="button"
                className={`btn sm ${user.role === 'student' ? '' : 'ghost'}`}
                disabled={switchingRole || user.role === 'student'}
                onClick={() => handleSwitchRole('student')}
              >
                Học sinh / Tự học
              </button>
              <button
                type="button"
                className={`btn sm ${user.role === 'teacher' ? '' : 'ghost'}`}
                disabled={switchingRole || user.role === 'teacher'}
                onClick={() => handleSwitchRole('teacher')}
              >
                Giáo viên
              </button>
            </div>
          </div>
        )}

        <div className="card">
          <h3>Liên kết kết quả cũ (Họ tên + MSSV)</h3>
          <p className="muted small" style={{ marginTop: 0 }}>
            Nếu trước đây bạn từng làm bài bằng MSSV chưa có tài khoản Google, hãy tra cứu và xác nhận để gộp lịch sử điểm vào tài khoản này.
          </p>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <input
              style={{ flex: 1, minWidth: 130 }}
              value={legacyCode}
              onChange={(e) => setLegacyCode(e.target.value)}
              placeholder="MSSV cũ (vd: SV2026)"
            />
            <button type="button" className="btn sm ghost" onClick={previewLegacy}>Tra cứu</button>
          </div>
          {legacyPreview && (
            <div className="alert ok" style={{ marginTop: 10 }}>
              <div>
                Tìm thấy <b>{legacyPreview.examSessionsCount}</b> bài thi và <b>{legacyPreview.submissionsCount}</b> bài nộp của MSSV <b>{legacyPreview.studentCode}</b>.
              </div>
              <div className="row" style={{ marginTop: 8 }}>
                <button type="button" className="btn sm" onClick={confirmLegacy}>Xác nhận gộp vào tài khoản</button>
                <button type="button" className="btn sm ghost" onClick={() => setLegacyPreview(null)}>Hủy</button>
              </div>
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
