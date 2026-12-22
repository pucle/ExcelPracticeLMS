import React, { useState } from 'react';
import { apiFetch, setStoredAuth, UserInfo } from '../api/client';
import { Icon, useToast } from '../components/ui/ui';

const SUBJECTS = [
  { id: 'excel', label: 'Excel (MO-210)', color: '#107C41' },
  { id: 'word', label: 'Word (MO-110)', color: '#185ABD' },
  { id: 'powerpoint', label: 'PowerPoint (MO-310)', color: '#C43E1C' },
];

const EXAMS = [
  { id: 'MO-210', label: 'MO-210 · Excel (Microsoft 365 Apps)', color: '#107C41' },
  { id: 'MO-110', label: 'MO-110 · Word (Microsoft 365 Apps)', color: '#185ABD' },
  { id: 'MO-310', label: 'MO-310 · PowerPoint (Microsoft 365 Apps)', color: '#C43E1C' },
];

export function OnboardingPage({ user, onCompleted }: { user: UserInfo; onCompleted: (u: UserInfo) => void }) {
  const toast = useToast();
  const [role, setRole] = useState<'teacher' | 'student'>(user.role === 'teacher' ? 'teacher' : 'student');
  const [displayName, setDisplayName] = useState(user.displayName || '');
  const [organization, setOrganization] = useState('');
  const [teachingSubjects, setTeachingSubjects] = useState<string[]>(['excel']);
  const [targetExams, setTargetExams] = useState<string[]>(['MO-210']);
  const [targetExamDate, setTargetExamDate] = useState('');
  const [selfLevel, setSelfLevel] = useState<'beginner' | 'intermediate' | 'advanced'>('beginner');
  const [joinClassCode, setJoinClassCode] = useState('');
  const [busy, setBusy] = useState(false);
  const [err, setErr] = useState('');

  const toggleItem = (list: string[], setList: React.Dispatch<React.SetStateAction<string[]>>, id: string) => {
    setList(list.includes(id) ? list.filter((x) => x !== id) : [...list, id]);
  };

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setBusy(true);
    try {
      const res = await apiFetch<{ token: string; user: UserInfo; joinedClass?: { name: string } }>('/api/auth/onboarding', {
        method: 'POST',
        body: JSON.stringify({
          role,
          displayName: displayName.trim(),
          organization: organization.trim(),
          teachingSubjects,
          targetExams,
          targetExamDate,
          selfLevel,
          joinClassCode: joinClassCode.trim(),
        }),
      });
      setStoredAuth(res.token, res.user);
      toast(res.joinedClass ? `Hoàn tất thiết lập & đã vào lớp ${res.joinedClass.name}!` : 'Đã hoàn tất thiết lập tài khoản!');
      onCompleted(res.user);
    } catch (e: any) {
      setErr(e.message || 'Không thể lưu thiết lập. Vui lòng thử lại.');
    } finally {
      setBusy(false);
    }
  }

  return (
    <div style={{ maxWidth: 640, margin: '24px auto' }}>
      <div className="card">
        <h1 style={{ marginTop: 0 }}>Chào mừng đến với nền tảng luyện thi MOS</h1>
        <p className="page-sub">Chọn vai trò của bạn để hệ thống cá nhân hóa giao diện và lộ trình phù hợp. Bạn luôn có thể đổi lại trong Cài đặt.</p>

        {err && <div className="alert err" role="alert">{err}</div>}

        <div className="grid-2" style={{ marginBottom: 16 }}>
          <button
            type="button"
            className={`hero-action-card ${role === 'student' ? 'primary' : ''}`}
            onClick={() => setRole('student')}
            style={{ cursor: 'pointer' }}
          >
            <h3>Học sinh / Tự học</h3>
            <p>Luyện thi MO-210, MO-110, MO-310 theo Study Guide, tự tạo đề và tham gia lớp (tùy chọn).</p>
          </button>
          <button
            type="button"
            className={`hero-action-card ${role === 'teacher' ? 'primary' : ''}`}
            onClick={() => setRole('teacher')}
            style={{ cursor: 'pointer' }}
          >
            <h3>Giáo viên</h3>
            <p>Quản lý lớp, tạo đề thi thử 3 môn, giao bài, tổ chức Live và xem báo cáo Objectives Breakdown.</p>
          </button>
        </div>

        <form onSubmit={submit}>
          <label className="field">
            <span>Tên hiển thị *</span>
            <input value={displayName} onChange={(e) => setDisplayName(e.target.value)} required placeholder="Ví dụ: Nguyễn Minh Anh" />
          </label>

          {role === 'teacher' ? (
            <>
              <label className="field">
                <span>Đơn vị / Trường học <em>(tùy chọn)</em></span>
                <input value={organization} onChange={(e) => setOrganization(e.target.value)} placeholder="Ví dụ: THPT Chu Văn An / Trung tâm MOS" />
              </label>
              <div className="field">
                <span>Môn giảng dạy</span>
                <div className="row" style={{ flexWrap: 'wrap', gap: 8 }}>
                  {SUBJECTS.map((s) => {
                    const active = teachingSubjects.includes(s.id);
                    return (
                      <button
                        key={s.id}
                        type="button"
                        className={`btn sm ${active ? '' : 'ghost'}`}
                        style={active ? { background: s.color, borderColor: s.color, color: '#fff' } : undefined}
                        onClick={() => toggleItem(teachingSubjects, setTeachingSubjects, s.id)}
                      >
                        {active ? '✓ ' : ''}{s.label}
                      </button>
                    );
                  })}
                </div>
              </div>
            </>
          ) : (
            <>
              <div className="field">
                <span>Kỳ thi MOS mục tiêu (có thể chọn nhiều)</span>
                <div style={{ display: 'grid', gap: 8 }}>
                  {EXAMS.map((ex) => {
                    const active = targetExams.includes(ex.id);
                    return (
                      <button
                        key={ex.id}
                        type="button"
                        className={`btn sm ${active ? '' : 'ghost'}`}
                        style={{
                          justifyContent: 'flex-start',
                          ...(active ? { background: ex.color, borderColor: ex.color, color: '#fff' } : {}),
                        }}
                        onClick={() => toggleItem(targetExams, setTargetExams, ex.id)}
                      >
                        {active ? '☑ ' : '☐ '}{ex.label}
                      </button>
                    );
                  })}
                </div>
              </div>
              <div className="grid-2">
                <label className="field">
                  <span>Ngày thi dự kiến <em>(tùy chọn)</em></span>
                  <input type="date" value={targetExamDate} onChange={(e) => setTargetExamDate(e.target.value)} />
                </label>
                <label className="field">
                  <span>Trình độ tự đánh giá</span>
                  <select value={selfLevel} onChange={(e) => setSelfLevel(e.target.value as any)}>
                    <option value="beginner">Mới bắt đầu</option>
                    <option value="intermediate">Đã biết cơ bản</option>
                    <option value="advanced">Ôn thi nước rút</option>
                  </select>
                </label>
              </div>
              <label className="field">
                <span>Mã tham gia lớp <em>(tùy chọn — bỏ trống để tự học đầy đủ tính năng)</em></span>
                <input value={joinClassCode} onChange={(e) => setJoinClassCode(e.target.value)} placeholder="Ví dụ: MOS12A (không bắt buộc)" />
              </label>
            </>
          )}

          <button className="btn lg block" disabled={busy} style={{ marginTop: 14 }}>
            <Icon name="check" size={16} /> {busy ? 'Đang lưu thiết lập…' : 'Bắt đầu ngay'}
          </button>
        </form>
      </div>
    </div>
  );
}
