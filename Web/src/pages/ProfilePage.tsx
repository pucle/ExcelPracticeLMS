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
    </div>
  );
}
