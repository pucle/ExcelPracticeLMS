import React, { useEffect, useState } from 'react';
import { apiFetch, UserInfo } from '../api/client';

type SubTab = 'library' | 'leaderboard' | 'privacy' | 'moderation';
type AppFilter = 'all' | 'excel' | 'word' | 'powerpoint';

const APP_LABEL: Record<string, string> = {
  all: 'Tất cả 3 môn',
  excel: 'Excel · MO-210',
  word: 'Word · MO-110',
  powerpoint: 'PowerPoint · MO-310',
};

const APP_COLOR: Record<string, string> = {
  excel: '#107C41',
  word: '#185ABD',
  powerpoint: '#C43E1C',
  all: '#0F6CBD',
};

interface Props {
  user: UserInfo | null;
  onAccountDeleted: () => void;
  onLogin: () => void;
}

export function CommunityPage({ user, onAccountDeleted, onLogin }: Props) {
  const [subTab, setSubTab] = useState<SubTab>('library');
  const [appFilter, setAppFilter] = useState<AppFilter>('all');
  const [searchQ, setSearchQ] = useState('');
  const [period, setPeriod] = useState<'week' | 'all'>('week');

  const [exams, setExams] = useState<any[]>([]);
  const [leaderboard, setLeaderboard] = useState<any[]>([]);
  const [reports, setReports] = useState<any[]>([]);
  const [selectedExam, setSelectedExam] = useState<any | null>(null);
  const [comments, setComments] = useState<any[]>([]);
  const [commentBody, setCommentBody] = useState('');
  const [statusMsg, setStatusMsg] = useState('');

  // Privacy & opt-in public profile state
  const [isPublic, setIsPublic] = useState(false);
  const [anonLb, setAnonLb] = useState(false);
  const [bio, setBio] = useState('');
  const [targetExams, setTargetExams] = useState<string[]>(['MO-210']);
  const [badges, setBadges] = useState<any[]>([]);
  const [deleteConfirm, setDeleteConfirm] = useState('');
  const [deleting, setDeleting] = useState(false);

  const isMod = user?.role === 'admin' || user?.role === 'teacher';

  useEffect(() => {
    if (subTab === 'library') {
      const qs = new URLSearchParams({ app: appFilter, q: searchQ }).toString();
      apiFetch<any>(`/api/community/exams?${qs}`).then((d) => setExams(d.items || [])).catch(() => setExams([]));
    } else if (subTab === 'leaderboard') {
      const qs = new URLSearchParams({ app: appFilter, period }).toString();
      apiFetch<any>(`/api/community/leaderboard?${qs}`).then((d) => setLeaderboard(d.items || [])).catch(() => setLeaderboard([]));
    } else if (subTab === 'privacy' && user) {
      apiFetch<any>('/api/community/profile/me')
        .then((d) => {
          setIsPublic(Boolean(d.is_public));
          setAnonLb(Boolean(d.anonymous_leaderboard));
          setBio(d.bio || '');
          setTargetExams(d.target_exams || ['MO-210']);
          setBadges(d.badges || []);
        })
        .catch(() => {});
    } else if (subTab === 'moderation' && isMod) {
      apiFetch<any>('/api/community/moderation/reports').then((d) => setReports(d.items || [])).catch(() => setReports([]));
    }
  }, [subTab, appFilter, searchQ, period, user, isMod]);

  const openExamQa = (ex: any) => {
    setSelectedExam(ex);
    apiFetch<any>(`/api/community/exams/${encodeURIComponent(ex.exam_id)}/comments`)
      .then((d) => setComments(d.items || []))
      .catch(() => setComments([]));
  };

  const rateExam = async (examId: string, rating: number) => {
    if (!user) { onLogin(); return; }
    try {
      await apiFetch(`/api/community/exams/${encodeURIComponent(examId)}/rate`, {
        method: 'POST',
        body: JSON.stringify({ rating }),
      });
      setStatusMsg(`Đã đánh giá ${rating} sao.`);
      const qs = new URLSearchParams({ app: appFilter, q: searchQ }).toString();
      const d = await apiFetch<any>(`/api/community/exams?${qs}`);
      setExams(d.items || []);
    } catch (e: any) {
      setStatusMsg(e.message || 'Không thể đánh giá.');
    }
  };

  const submitComment = async () => {
    if (!user) { onLogin(); return; }
    if (!selectedExam || commentBody.trim().length < 2) return;
    try {
      await apiFetch(`/api/community/exams/${encodeURIComponent(selectedExam.exam_id)}/comments`, {
        method: 'POST',
        body: JSON.stringify({ body: commentBody.trim() }),
      });
      setCommentBody('');
      openExamQa(selectedExam);
    } catch (e: any) {
      setStatusMsg(e.message || 'Không thể gửi câu hỏi.');
    }
  };

  const reportTarget = async (targetType: 'exam' | 'comment', targetId: string) => {
    if (!user) { onLogin(); return; }
    const reason = window.prompt('Nhập lý do báo cáo vi phạm / sai sót:');
    if (!reason || reason.trim().length < 3) return;
    try {
      await apiFetch('/api/community/reports', {
        method: 'POST',
        body: JSON.stringify({ target_type: targetType, target_id: targetId, reason: reason.trim() }),
      });
      setStatusMsg('Đã gửi báo cáo để kiểm duyệt viên xem xét.');
    } catch (e: any) {
      setStatusMsg(e.message || 'Gửi báo cáo thất bại.');
    }
  };

  const savePrivacy = async () => {
    if (!user) return;
    try {
      await apiFetch('/api/community/profile/me', {
        method: 'PUT',
        body: JSON.stringify({ is_public: isPublic, anonymous_leaderboard: anonLb, bio, target_exams: targetExams }),
      });
      setStatusMsg('Đã lưu cài đặt hồ sơ công khai & quyền riêng tư.');
    } catch (e: any) {
      setStatusMsg(e.message || 'Không thể lưu cài đặt.');
    }
  };

  const handleDeleteAccount = async () => {
    if (deleteConfirm.trim().toUpperCase() !== 'XOA TAI KHOAN') {
      setStatusMsg('Vui lòng gõ chính xác XOA TAI KHOAN để xác nhận.');
      return;
    }
    setDeleting(true);
    try {
      await apiFetch('/api/account/me', {
        method: 'DELETE',
        body: JSON.stringify({ confirm: deleteConfirm.trim() }),
      });
      onAccountDeleted();
    } catch (e: any) {
      setStatusMsg(e.message || 'Xóa tài khoản thất bại.');
      setDeleting(false);
    }
  };

  const resolveReport = async (id: string, action: 'resolve' | 'dismiss' | 'hide_target') => {
    try {
      await apiFetch(`/api/community/moderation/reports/${encodeURIComponent(id)}/resolve`, {
        method: 'POST',
        body: JSON.stringify({ action }),
      });
      const d = await apiFetch<any>('/api/community/moderation/reports');
      setReports(d.items || []);
    } catch {}
  };

  return (
    <div style={{ display: 'grid', gap: 18 }}>
      <div className="card" style={{ display: 'flex', flexWrap: 'wrap', gap: 12, alignItems: 'center', justifyContent: 'space-between' }}>
        <div>
          <h1 style={{ margin: 0, fontSize: '1.35rem' }}>Cộng đồng luyện thi MOS</h1>
          <p className="muted" style={{ margin: '4px 0 0', fontSize: '0.88rem' }}>
            Thư viện đề 3 môn, bảng xếp hạng tuần có chế độ ẩn danh, hỏi đáp & quyền riêng tư dữ liệu.
          </p>
        </div>
        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <button className={`btn sm ${subTab === 'library' ? '' : 'ghost'}`} onClick={() => setSubTab('library')}>Thư viện đề</button>
          <button className={`btn sm ${subTab === 'leaderboard' ? '' : 'ghost'}`} onClick={() => setSubTab('leaderboard')}>Bảng xếp hạng</button>
          <button className={`btn sm ${subTab === 'privacy' ? '' : 'ghost'}`} onClick={() => setSubTab('privacy')}>Hồ sơ & Quyền riêng tư</button>
          {isMod && (
            <button className={`btn sm ${subTab === 'moderation' ? '' : 'ghost'}`} onClick={() => setSubTab('moderation')}>Kiểm duyệt</button>
          )}
        </div>
      </div>

      {statusMsg && (
        <div className="card" style={{ padding: '10px 14px', borderLeft: '4px solid var(--subj-accent, #0F6CBD)' }}>
          {statusMsg}
        </div>
      )}

      {(subTab === 'library' || subTab === 'leaderboard') && (
        <div className="card" style={{ display: 'flex', flexWrap: 'wrap', gap: 10, alignItems: 'center', justifyContent: 'space-between', padding: '12px 16px' }}>
          <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
            {(['all', 'excel', 'word', 'powerpoint'] as AppFilter[]).map((k) => (
              <button
                key={k}
                className={`btn sm ${appFilter === k ? '' : 'ghost'}`}
                style={appFilter === k ? { background: APP_COLOR[k], borderColor: APP_COLOR[k], color: '#fff' } : undefined}
                onClick={() => setAppFilter(k)}
              >
                {APP_LABEL[k]}
              </button>
            ))}
          </div>
          {subTab === 'library' ? (
            <input
              value={searchQ}
              onChange={(e) => setSearchQ(e.target.value)}
              placeholder="Tìm tên đề hoặc mô tả..."
              style={{ minWidth: 220 }}
            />
          ) : (
            <div className="row" style={{ gap: 6 }}>
              <button className={`btn sm ${period === 'week' ? '' : 'ghost'}`} onClick={() => setPeriod('week')}>Tuần này</button>
              <button className={`btn sm ${period === 'all' ? '' : 'ghost'}`} onClick={() => setPeriod('all')}>Toàn thời gian</button>
            </div>
          )}
        </div>
      )}

      {subTab === 'library' && (
        <div style={{ display: 'grid', gap: 14 }}>
          {exams.length === 0 ? (
            <div className="card" style={{ textAlign: 'center', padding: 32 }}>
              <b>Chưa có đề cộng đồng công khai cho bộ lọc này</b>
              <p className="muted" style={{ marginTop: 6 }}>Giáo viên hoặc tác giả có thể công khai bộ đề của mình để cộng đồng cùng luyện tập và đánh giá.</p>
            </div>
          ) : (
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fill, minmax(300px, 1fr))', gap: 14 }}>
              {exams.map((ex) => (
                <div key={ex.exam_id} className="card" style={{ display: 'grid', gap: 10, borderTop: `3px solid ${APP_COLOR[ex.app] || '#0F6CBD'}` }}>
                  <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center' }}>
                    <span className="badge" style={{ background: APP_COLOR[ex.app] || '#0F6CBD', color: '#fff' }}>{APP_LABEL[ex.app] || ex.app}</span>
                    <span className="muted" style={{ fontSize: '0.82rem' }}>★ {ex.avg_rating || '—'} ({ex.rating_count}) · {ex.attempt_count} lượt làm</span>
                  </div>
                  <h3 style={{ margin: 0, fontSize: '1.05rem' }}>{ex.title}</h3>
                  {ex.description && <p className="muted" style={{ margin: 0, fontSize: '0.86rem' }}>{ex.description}</p>}
                  {ex.objective_tags?.length > 0 && (
                    <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                      {ex.objective_tags.map((t: string) => (
                        <span key={t} className="badge" style={{ fontSize: '0.74rem' }}>{t}</span>
                      ))}
                    </div>
                  )}
                  <div className="row" style={{ justifyContent: 'space-between', alignItems: 'center', marginTop: 4 }}>
                    <div className="row" style={{ gap: 2 }}>
                      {[1, 2, 3, 4, 5].map((star) => (
                        <button key={star} className="btn ghost sm" style={{ padding: '2px 5px' }} onClick={() => rateExam(ex.exam_id, star)} title={`Đánh giá ${star} sao`}>★</button>
                      ))}
                    </div>
                    <div className="row" style={{ gap: 6 }}>
                      <button className="btn sm ghost" onClick={() => openExamQa(ex)}>Hỏi đáp</button>
                      <button className="btn sm ghost" onClick={() => reportTarget('exam', ex.exam_id)}>Báo cáo</button>
                    </div>
                  </div>
                </div>
              ))}
            </div>
          )}

          {selectedExam && (
            <div className="card" style={{ display: 'grid', gap: 12 }}>
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <h3 style={{ margin: 0 }}>Hỏi đáp đề: {selectedExam.title}</h3>
                <button className="btn sm ghost" onClick={() => setSelectedExam(null)}>Đóng</button>
              </div>
              {comments.length === 0 ? (
                <p className="muted" style={{ margin: 0 }}>Chưa có câu hỏi nào dưới đề này.</p>
              ) : (
                <div style={{ display: 'grid', gap: 8 }}>
                  {comments.map((cm) => (
                    <div key={cm.id} style={{ padding: '10px 12px', borderRadius: 8, background: 'var(--bg-subtle, rgba(0,0,0,0.03))' }}>
                      <div className="row" style={{ justifyContent: 'space-between', fontSize: '0.82rem' }}>
                        <b>{cm.author_name}</b>
                        <button className="btn ghost sm" onClick={() => reportTarget('comment', cm.id)}>Báo cáo</button>
                      </div>
                      <p style={{ margin: '4px 0 0' }}>{cm.body}</p>
                    </div>
                  ))}
                </div>
              )}
              <div className="row" style={{ gap: 8 }}>
                <input
                  style={{ flex: 1 }}
                  value={commentBody}
                  onChange={(e) => setCommentBody(e.target.value)}
                  placeholder="Đặt câu hỏi hoặc chia sẻ mẹo làm bài..."
                />
                <button className="btn sm" onClick={submitComment}>Gửi</button>
              </div>
            </div>
          )}
        </div>
      )}

      {subTab === 'leaderboard' && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Bảng xếp hạng {period === 'week' ? 'tuần này' : 'toàn thời gian'} — {APP_LABEL[appFilter]}</h3>
          {leaderboard.length === 0 ? (
            <p className="muted">Chưa có bài thi hoàn thành trong khoảng thời gian này.</p>
          ) : (
            <table className="table" style={{ width: '100%' }}>
              <thead>
                <tr>
                  <th>Hạng</th>
                  <th>Học viên</th>
                  <th>Điểm cao nhất</th>
                  <th>Điểm TB</th>
                  <th>Số bài nộp</th>
                </tr>
              </thead>
              <tbody>
                {leaderboard.map((row) => (
                  <tr key={`${row.rank}-${row.display_name}`}>
                    <td><b>#{row.rank}</b></td>
                    <td>
                      {row.display_name}
                      {row.is_anonymous && <span className="badge" style={{ marginLeft: 8, fontSize: '0.72rem' }}>Ẩn danh</span>}
                    </td>
                    <td><b>{row.best_score}</b> / 1000</td>
                    <td>{row.avg_score}</td>
                    <td>{row.attempts}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}

      {subTab === 'privacy' && (
        <div style={{ display: 'grid', gap: 16 }}>
          {user ? (
            <div className="card" style={{ display: 'grid', gap: 12 }}>
              <h3 style={{ margin: 0 }}>Hồ sơ công khai & Chế độ ẩn danh</h3>
              <label className="row" style={{ gap: 8 }}>
                <input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} />
                <span>Cho phép hiển thị hồ sơ công khai (tên, huy hiệu, kỳ thi đang luyện)</span>
              </label>
              <label className="row" style={{ gap: 8 }}>
                <input type="checkbox" checked={anonLb} onChange={(e) => setAnonLb(e.target.checked)} />
                <span>Ẩn danh tên thật trên bảng xếp hạng cộng đồng</span>
              </label>
              <textarea rows={2} value={bio} onChange={(e) => setBio(e.target.value)} placeholder="Giới thiệu ngắn về mục tiêu MOS của bạn..." />
              {badges.length > 0 && (
                <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                  {badges.map((b) => <span key={b.id} className="badge">{b.label}</span>)}
                </div>
              )}
              <div>
                <button className="btn sm" onClick={savePrivacy}>Lưu cài đặt hồ sơ</button>
              </div>
            </div>
          ) : (
            <div className="card">
              <p>Đăng nhập để tùy chỉnh hồ sơ công khai và chế độ ẩn danh.</p>
              <button className="btn sm" onClick={onLogin}>Đăng nhập</button>
            </div>
          )}

          <div className="card" style={{ display: 'grid', gap: 8 }}>
            <h3 style={{ margin: 0 }}>Điều khoản sử dụng & Chính sách quyền riêng tư</h3>
            <ul style={{ margin: 0, paddingLeft: 18, display: 'grid', gap: 6, fontSize: '0.9rem' }}>
              <li><b>Dữ liệu lưu trữ:</b> MosPractice chỉ lưu thông tin tài khoản, kết quả luyện tập và thống kê mục tiêu MOS trên cơ sở dữ liệu Neon; file bài làm (`.xlsx`/`.docx`/`.pptx`) lưu riêng tư trên Backblaze B2 và truy cập qua liên kết tạm có thời hạn.</li>
              <li><b>Ai xem được dữ liệu của bạn:</b> Chỉ bạn xem được lịch sử cá nhân. Nếu bạn tham gia lớp học bằng mã lớp, giáo viên phụ trách lớp đó mới xem được điểm và tiến độ mục tiêu MOS của bạn.</li>
              <li><b>Quyền kiểm soát:</b> Bạn có thể bật chế độ ẩn danh trên bảng xếp hạng hoặc xóa vĩnh viễn toàn bộ tài khoản và dữ liệu bất cứ lúc nào.</li>
              <li><b>Dữ liệu học sinh dưới 16 tuổi (cần duyệt pháp lý):</b> Học sinh dưới 16 tuổi cần có sự đồng ý của phụ huynh/người giám hộ hoặc đăng ký thông qua lớp học của nhà trường theo quy định bảo vệ dữ liệu cá nhân.</li>
              <li><b>Miễn trừ thương hiệu:</b> MosPractice là nền tảng luyện thi độc lập, <b>không liên kết, không được tài trợ hay chứng nhận bởi Microsoft Corporation hoặc GMetrix</b>. Microsoft, Office, Excel, Word, PowerPoint và MOS là nhãn hiệu đã đăng ký của các chủ sở hữu tương ứng.</li>
            </ul>
          </div>

          {user && (
            <div className="card" style={{ display: 'grid', gap: 10, border: '1px solid #d13438' }}>
              <h3 style={{ margin: 0, color: '#d13438' }}>Xóa tài khoản & toàn bộ dữ liệu (Neon + Backblaze B2)</h3>
              <p className="muted" style={{ margin: 0, fontSize: '0.88rem' }}>
                Hành động này không thể hoàn tác: toàn bộ lịch sử làm bài, điểm mục tiêu, bình luận và file bài làm lưu trên Backblaze B2 sẽ bị xóa vĩnh viễn.
              </p>
              <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                <input
                  value={deleteConfirm}
                  onChange={(e) => setDeleteConfirm(e.target.value)}
                  placeholder="Nhập XOA TAI KHOAN để xác nhận"
                  style={{ minWidth: 260 }}
                />
                <button className="btn sm" style={{ background: '#d13438', borderColor: '#d13438', color: '#fff' }} disabled={deleting} onClick={handleDeleteAccount}>
                  {deleting ? 'Đang xóa...' : 'Xóa vĩnh viễn tài khoản'}
                </button>
              </div>
            </div>
          )}
        </div>
      )}

      {subTab === 'moderation' && isMod && (
        <div className="card" style={{ display: 'grid', gap: 10 }}>
          <h3 style={{ margin: 0 }}>Kiểm duyệt báo cáo vi phạm ({reports.length})</h3>
          {reports.length === 0 ? (
            <p className="muted">Không có báo cáo nào.</p>
          ) : (
            reports.map((r) => (
              <div key={r.id} style={{ padding: 12, borderRadius: 8, border: '1px solid var(--border, #e5e7eb)', display: 'flex', justifyContent: 'space-between', gap: 12, flexWrap: 'wrap' }}>
                <div>
                  <b>[{r.target_type}] {r.target_id}</b> · <span className="badge">{r.status}</span>
                  <div className="muted" style={{ fontSize: '0.84rem', marginTop: 4 }}>Người báo: {r.reporter_name} — Lý do: {r.reason}</div>
                </div>
                {r.status === 'open' && (
                  <div className="row" style={{ gap: 6 }}>
                    <button className="btn sm" onClick={() => resolveReport(r.id, 'hide_target')}>Ẩn nội dung</button>
                    <button className="btn sm ghost" onClick={() => resolveReport(r.id, 'resolve')}>Đã xử lý</button>
                    <button className="btn sm ghost" onClick={() => resolveReport(r.id, 'dismiss')}>Bỏ qua</button>
                  </div>
                )}
              </div>
            ))
          )}
        </div>
      )}
    </div>
  );
}
