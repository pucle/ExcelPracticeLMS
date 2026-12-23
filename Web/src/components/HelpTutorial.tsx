import React, { useEffect, useState } from 'react';

export type TutorialTopic =
  | 'overview'
  | 'addin'
  | 'live'
  | 'authoring'
  | 'classes'
  | 'reports'
  | 'install';

interface TopicGuide {
  id: TutorialTopic;
  label: string;
  title: string;
  subtitle: string;
  steps: { title: string; detail: string }[];
  tip: string;
}

export const TUTORIAL_GUIDES: TopicGuide[] = [
  {
    id: 'overview',
    label: 'Bắt đầu nhanh',
    title: 'Hướng dẫn nhanh MosPractice (3 môn MOS)',
    subtitle: 'Luyện thi trực tiếp trên Microsoft Excel (MO-210), Word (MO-110), PowerPoint (MO-310) với chấm điểm tức thì.',
    steps: [
      { title: '1. Chọn môn học ở góc trên trái', detail: 'Chuyển nhanh giữa 3 môn MOS (Excel xanh lá, Word xanh dương, PowerPoint cam đỏ) để giao diện và ngân hàng đề tự đổi theo môn.' },
      { title: '2. Đăng nhập & chọn vai trò', detail: 'Đăng nhập bằng Google hoặc tài khoản lớp. Cả Giáo viên lẫn Học sinh đều có thể tự tạo đề, tự luyện và tổ chức phòng thi đấu Live.' },
      { title: '3. Luyện tập hoặc Thi đấu Live', detail: 'Vào "Luyện tập" / "Bài của tôi" để làm đề mẫu 3 môn, hoặc bấm "Nhập PIN" / "Tổ chức thi đấu" để mở phòng Live Quiz & Live Add-in Practice.' },
    ],
    tip: 'Bấm biểu tượng dấu chấm hỏi (?) ở bất kỳ màn hình nào để mở đúng hướng dẫn của tính năng đó.',
  },
  {
    id: 'addin',
    label: 'Làm bài Add-in',
    title: 'Làm bài thực hành trực tiếp trên Office thật',
    subtitle: 'Trải nghiệm thanh thi dính đáy (Windows & macOS/Linux Companion) hoặc khung bên phải (Office.js).',
    steps: [
      { title: '1. Chọn chế độ trước khi vào bài', detail: 'Training Mode: không giới hạn giờ, có Gợi ý, Xem cách làm và nút Kiểm tra từng câu. Testing Mode: đếm ngược 50 phút, ẩn hỗ trợ như thi thật.' },
      { title: '2. Làm bài trên cửa sổ Office phía trên', detail: 'Chuyển giữa các câu bằng tab Câu 1..N hoặc phím tắt Alt+← / Alt+→. Dùng Alt+F để Đánh dấu xem lại, Alt+D để Đánh dấu hoàn thành.' },
      { title: '3. Nộp từng Project & xem điểm thang 1000', detail: 'Bấm "Nộp project" để chuyển sang project kế tiếp. Hết project cuối sẽ hiện báo cáo điểm thang 1000 (mức đạt 700), phân tích mục tiêu và nút "Ôn lại câu sai".' },
    ],
    tip: 'Nếu làm sai hoặc muốn làm lại từ đầu một project, bấm "Làm lại project" để khôi phục file gốc ngay lập tức.',
  },
  {
    id: 'live',
    label: 'Live Quiz & Add-in',
    title: 'Thi đấu Live Quiz & Live Add-in Practice',
    subtitle: 'Cả Giáo viên và Học sinh đều có thể tạo phòng thi đấu (Live Quiz trắc nghiệm hoặc Live Add-in thực hành 3 môn).',
    steps: [
      { title: '1. Tạo phòng thi đấu (Tổ chức thi đấu)', detail: 'Chọn loại phòng "Live Quiz" hoặc "MOS Practice Live (Add-in)". Chưa có đề? Bấm 1 chạm vào các Đề mẫu 3 môn (Excel / Word / PowerPoint) ngay trên màn hình để tạo đề và mở phòng.' },
      { title: '2. Chia sẻ mã PIN 6 số hoặc mã QR', detail: 'Người chơi mở mục "Nhập PIN", nhập mã 6 số, chọn avatar và vào phòng chờ.' },
      { title: '3. Điều khiển trận đấu & Bảng xếp hạng', detail: 'Bấm "Bắt đầu" để chiếu câu hỏi. Thanh điểm giảm dần theo thời gian; hết giờ hệ thống công bố đáp án, bảng xếp hạng và bục vinh danh cuối trận.' },
    ],
    tip: 'Ở chế độ Live Add-in Practice, người chơi làm trực tiếp trên Office và bấm Nộp từng câu để bảng xếp hạng cập nhật theo thời gian thực.',
  },
  {
    id: 'authoring',
    label: 'Tự ra đề & Soạn đề',
    title: 'Tự ra đề, Ngân hàng đề & Authoring Studio',
    subtitle: 'Tạo đề trắc nghiệm Live Quiz hoặc đề thực hành Office chấm tự động mà không cần viết code.',
    steps: [
      { title: '1. Bước 1 — Chọn môn thi (Excel / Word / PowerPoint)', detail: 'Mở "Soạn đề" (Authoring Studio) và chọn 1 trong 3 thẻ môn. Trình soạn tự lọc đúng kiểu check OOXML và cây mục tiêu MOS của môn đó.' },
      { title: '2. Ghi lời giải tự động hoặc Ghép đề', detail: 'Tải lên file gốc (Trước) và file bạn đã làm mẫu (Sau) để hệ thống tự sinh tiêu chí chấm; hoặc dùng "Ghép đề ngẫu nhiên" & "Biến thể chống chép theo Seed".' },
      { title: '3. Kiểm tra đề (Validate) & Lưu', detail: 'Bấm "Kiểm tra đề" để chắc chắn không có lỗi lệch môn, sau đó lưu phiên bản. Đề vừa tạo dùng được ngay cho cả Tự luyện và Thi đấu Live.' },
    ],
    tip: 'Trong mục "Luyện tập" (Tự ra đề), bạn cũng có thể nhân bản nhanh bộ đề mẫu Live Quiz & Add-in của cả 3 môn chỉ bằng 1 bấm.',
  },
  {
    id: 'classes',
    label: 'Lớp học (GV)',
    title: 'Quản lý lớp học & Giao bài (Giáo viên)',
    subtitle: 'Tạo lớp, mời học sinh bằng mã lớp và theo dõi bài nộp tập trung.',
    steps: [
      { title: '1. Tạo lớp & chia sẻ mã lớp', detail: 'Vào mục "Lớp học", bấm Tạo lớp mới hoặc nhập danh sách MSSV/họ tên học sinh.' },
      { title: '2. Giao bài tập / Đề thi thử', detail: 'Chọn bộ đề, thiết lập chế độ (Training / Testing), thời gian mở–đóng, số lượt làm và giao cho lớp.' },
      { title: '3. Thu hồi hoặc xem kết quả', detail: 'Có thể thu hồi bài đã giao bất cứ lúc nào; điểm và thời gian làm bài của học sinh tự động đồng bộ về báo cáo lớp.' },
    ],
    tip: 'Học sinh tự học không bắt buộc phải tham gia lớp — vẫn dùng được đầy đủ bộ đề mẫu, Study Guide và Live.',
  },
  {
    id: 'reports',
    label: 'Báo cáo & Study Guide',
    title: 'Báo cáo phân tích MOS, Heatmap & Study Guide',
    subtitle: 'Nhìn rõ điểm yếu theo từng mục tiêu MOS để ôn tập trúng đích.',
    steps: [
      { title: '1. Lọc theo môn & khoảng thời gian', detail: 'Xem tổng quan cả 3 môn cùng lúc (mỗi môn một màu riêng) hoặc lọc riêng Excel / Word / PowerPoint.' },
      { title: '2. Đọc Heatmap Lớp × Mục tiêu MOS', detail: 'Các ô màu đỏ/hổ phách chỉ ra mục tiêu học sinh đang yếu nhất. Bấm vào tên học sinh để mở ngăn hồ sơ chi tiết (biểu đồ Radar + lịch sử bài làm).' },
      { title: '3. Giao bài củng cố / Study Guide', detail: 'Giáo viên bấm "Giao bài củng cố" ngay trên mục tiêu yếu; học sinh chọn mục tiêu trong Study Guide để mở bài luyện đúng chỗ đang hổng.' },
    ],
    tip: 'Mọi báo cáo đều xuất được ra file CSV hoặc in PDF sạch sẽ.',
  },
  {
    id: 'install',
    label: 'Cài đặt Add-in',
    title: 'Cài đặt trên Windows, macOS & Linux / Office Web',
    subtitle: 'Không cần quyền quản trị M365; tự động nhận diện hệ điều hành.',
    steps: [
      { title: 'Windows 10/11 (khuyên dùng)', detail: 'Tải gói cài ở trang "Tải add-in", giải nén và chạy Install.cmd. Ứng dụng Desktop tự mở Excel/Word/PowerPoint với thanh thi dính đáy mặc định.' },
      { title: 'macOS (Apple Silicon & Intel)', detail: 'Tải gói MosPractice-macOS, giải nén và chạy Install-Mac.command để dùng Companion Bar dính đáy (tự chấm khi bấm Cmd+S), hoặc chép manifest.xml vào thư mục wef.' },
      { title: 'Linux / Office trên web', detail: 'Chạy gói MosPractice-Linux (install-linux.sh) với LibreOffice/Office Web, hoặc mở Office trên web > Home > Add-ins > Upload My Add-in và nạp manifest.xml.' },
    ],
    tip: 'Bấm "Chẩn đoán kết nối" ngay trên trang Tải add-in để kiểm tra máy chủ và gói cài trong 1 giây.',
  },
];

export function TutorialModal({
  open,
  initialTopic = 'overview',
  onClose,
}: {
  open: boolean;
  initialTopic?: TutorialTopic;
  onClose: () => void;
}) {
  const [topic, setTopic] = useState<TutorialTopic>(initialTopic);

  useEffect(() => {
    if (open) setTopic(initialTopic);
  }, [open, initialTopic]);

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onClose();
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [open, onClose]);

  if (!open) return null;
  const active = TUTORIAL_GUIDES.find((g) => g.id === topic) || TUTORIAL_GUIDES[0];

  return (
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Hướng dẫn sử dụng MosPractice"
      onClick={onClose}
      style={{
        position: 'fixed',
        inset: 0,
        zIndex: 1200,
        background: 'rgba(15, 23, 42, 0.56)',
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'center',
        padding: 16,
      }}
    >
      <div
        className="card"
        onClick={(e) => e.stopPropagation()}
        style={{
          width: 'min(820px, 100%)',
          maxHeight: '86vh',
          display: 'flex',
          flexDirection: 'column',
          gap: 14,
          padding: 20,
          overflow: 'hidden',
          boxShadow: '0 24px 60px rgba(0, 0, 0, 0.32)',
        }}
      >
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12 }}>
          <div>
            <div style={{ fontSize: 12, fontWeight: 700, color: 'var(--primary)' }}>HƯỚNG DẪN NHANH · MOSPRACTICE</div>
            <h2 style={{ margin: '2px 0 0', fontSize: 19 }}>{active.title}</h2>
          </div>
          <button type="button" className="btn ghost sm" onClick={onClose} aria-label="Đóng hướng dẫn">✕ Đóng</button>
        </div>

        <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap', borderBottom: '1px solid var(--border-subtle)', paddingBottom: 10 }}>
          {TUTORIAL_GUIDES.map((g) => (
            <button
              key={g.id}
              type="button"
              className={`btn sm ${g.id === topic ? '' : 'ghost'}`}
              onClick={() => setTopic(g.id)}
            >
              {g.label}
            </button>
          ))}
        </div>

        <div style={{ overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 12, paddingRight: 4 }}>
          <p className="muted" style={{ margin: 0, fontSize: 13.5 }}>{active.subtitle}</p>
          <div style={{ display: 'grid', gap: 10 }}>
            {active.steps.map((st, idx) => (
              <div
                key={idx}
                style={{
                  border: '1px solid var(--border-subtle)',
                  borderRadius: 10,
                  padding: '10px 14px',
                  background: 'var(--bg-subtle)',
                }}
              >
                <div style={{ fontWeight: 700, fontSize: 14, marginBottom: 4 }}>{st.title}</div>
                <div style={{ fontSize: 13.5, lineHeight: 1.5 }}>{st.detail}</div>
              </div>
            ))}
          </div>
          <div
            style={{
              borderLeft: '3px solid var(--primary)',
              background: 'var(--bg-subtle)',
              borderRadius: 6,
              padding: '9px 12px',
              fontSize: 13,
            }}
          >
            <b>Mẹo nhanh:</b> {active.tip}
          </div>
        </div>
      </div>
    </div>
  );
}

/**
 * Small unobtrusive (?) button to open the concise tutorial for a specific feature.
 */
export function HelpTip({
  topic,
  label = 'Xem hướng dẫn tính năng này',
}: {
  topic: TutorialTopic;
  label?: string;
}) {
  const [open, setOpen] = useState(false);
  return (
    <>
      <button
        type="button"
        onClick={(e) => {
          e.stopPropagation();
          setOpen(true);
        }}
        title={label}
        aria-label={label}
        style={{
          display: 'inline-flex',
          alignItems: 'center',
          justifyContent: 'center',
          width: 22,
          height: 22,
          borderRadius: '50%',
          border: '1px solid var(--border-subtle)',
          background: 'var(--bg-subtle)',
          color: 'var(--muted)',
          fontSize: 12,
          fontWeight: 800,
          cursor: 'pointer',
          flexShrink: 0,
          lineHeight: 1,
          padding: 0,
        }}
      >
        ?
      </button>
      <TutorialModal open={open} initialTopic={topic} onClose={() => setOpen(false)} />
    </>
  );
}
