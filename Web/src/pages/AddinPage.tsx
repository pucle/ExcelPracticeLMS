import React, { useEffect, useRef, useState } from 'react';
import { API_BASE, apiFetch, UserInfo } from '../api/client';
import { EmptyState, Icon, PageHeader, Skeleton, useToast } from '../components/ui/ui';

interface AddinInfo {
  available: boolean;
  serverUrl: string;
  downloadPath: string;
  githubConfigured: boolean;
  lastSyncError: string;
  version?: string;
  source?: string;
  updatedAt?: string;
  size?: number;
  sha256?: string;
}

const mb = (n?: number) => (n ? `${(n / 1024 / 1024).toFixed(1)} MB` : '');

export function AddinPage({ user, onGoLive }: { user: UserInfo | null; onGoLive: () => void }) {
  const toast = useToast();
  const [info, setInfo] = useState<AddinInfo | null>(null);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const fileRef = useRef<HTMLInputElement>(null);
  const isStaff = Boolean(user && (user.role === 'admin' || user.role === 'teacher'));

  async function load() {
    try {
      setInfo(await apiFetch<AddinInfo>('/api/addin/info'));
      setErr('');
    } catch (e: any) {
      setErr(e.message);
    }
  }
  useEffect(() => { load(); }, []);

  async function upload(f: File) {
    setBusy(true);
    try {
      const fd = new FormData();
      fd.append('file', f);
      const r = await apiFetch<any>('/api/addin/upload', { method: 'POST', body: fd });
      toast(`Đã tải gói gốc lên (phiên bản ${r.version}).`);
      await load();
    } catch (e: any) {
      toast(e.message, 'err');
    } finally {
      setBusy(false);
      if (fileRef.current) fileRef.current.value = '';
    }
  }

  async function syncGithub() {
    setBusy(true);
    try {
      const r = await apiFetch<any>('/api/addin/sync-github', { method: 'POST' });
      toast(`Đã đồng bộ từ GitHub (phiên bản ${r.version}).`);
      await load();
    } catch (e: any) {
      toast(e.message, 'err');
    } finally {
      setBusy(false);
    }
  }

  const href = `${API_BASE}${info?.downloadPath || '/api/addin/download'}`;

  return (
    <div>
      <PageHeader
        title="Tải add-in Excel"
        sub="Dùng khi muốn làm bài thực hành ngay trong Excel trên máy tính Windows. Không muốn cài gì cả thì làm trực tiếp trên web (mục bên dưới)."
      />
      {err && <div className="alert err" role="alert">{err}</div>}

      <section className="card dl-hero">
        {info === null && !err ? (
          <Skeleton h={64} />
        ) : info && info.available ? (
          <>
            <div className="dl-main">
              <a className="btn lg dl-btn" href={href} rel="noopener">
                <Icon name="download" size={20} /> Tải add-in cho Excel (Windows)
              </a>
              <div className="muted small" style={{ marginTop: 8 }}>
                Phiên bản {info.version} · {mb(info.size)} · cập nhật {info.updatedAt ? new Date(info.updatedAt).toLocaleDateString('vi-VN') : ''}
              </div>
            </div>
            <ol className="dl-steps">
              <li><b>Tải về</b> file <span className="code">MosPractice-Student.zip</span> (nút bên trên).</li>
              <li><b>Giải nén</b>: chuột phải vào file zip, chọn <i>Extract All</i> (Giải nén tất cả).</li>
              <li><b>Bấm đúp</b> <span className="code">Install.cmd</span>. Không cần gõ lệnh, không cần quyền quản trị.</li>
              <li>Mở <b>Excel</b>, thấy thẻ <b>Practice</b>. Vào phòng bằng mã PIN giáo viên đưa.</li>
            </ol>
            <div className="dl-note">
              Gói cài đặt đã được cấu hình sẵn kết nối tới hệ thống lớp học, bạn không cần nhập thêm thông tin máy chủ.
            </div>
          </>
        ) : info ? (
          <EmptyState
            icon="download"
            title="Chưa có gói cài đặt trên LMS"
            hint={isStaff ? 'Hãy tải gói gốc lên ở khung giáo viên bên dưới (hoặc cấu hình đồng bộ GitHub).' : 'Giáo viên chưa đăng gói cài lên. Trong lúc chờ, bạn vẫn làm được bài thực hành trực tiếp trên web (xem bên dưới).'}
          />
        ) : null}
      </section>

      <div className="grid-2">
        <section className="card">
          <h3>Gói này làm gì trên máy bạn?</h3>
          <ul className="plain-list">
            <li>Chép add-in vào <span className="code">%LOCALAPPDATA%\MosPractice\App</span> (chỉ cho tài khoản Windows của bạn; tự chuyển dữ liệu từ bản ExcelPractice cũ nếu có).</li>
            <li>Đăng ký add-in cho Excel trong <span className="code">HKEY_CURRENT_USER</span>. Không cần quyền quản trị, không ghi vào phần của cả máy.</li>
            <li>Thêm <b>riêng thư mục add-in</b> vào “Trusted Locations” của Excel và bỏ dấu “tải từ Internet” của các file trong thư mục đó, để Excel nạp được add-in mà không chặn.</li>
            <li>Đăng ký đuôi <span className="code">.mospractice</span> (tương thích ngược <span className="code">.expractice</span>) và liên kết <span className="code">mospractice://</span> cho tài khoản của bạn, để mở bài từ LMS bằng một cú bấm. Trình mở này <b>chỉ tải bài từ máy chủ LMS đã gắn sẵn trong gói</b> và từ chối địa chỉ khác.</li>
            <li>Tạo thư mục <span className="code">Inbox</span> chứa các gói bài đã tải, và ghi địa chỉ máy chủ lớp vào <span className="code">lms-server.txt</span>.</li>
            <li>Không cài dịch vụ nền, không tự chạy cùng Windows.</li>
            <li>Add-in kết nối tới máy chủ LMS của lớp để vào phòng, nhận đề và gửi bài khi bạn nộp.</li>
            <li>Gỡ cài: chạy <span className="code">Uninstall-MosPractice.ps1</span> trong cùng thư mục.</li>
            <li>Mọi tập lệnh cài đặt là văn bản thường: mở <span className="code">Install-MosPractice.ps1</span> bằng Notepad để xem trước khi chạy.</li>
          </ul>
        </section>

        <section className="card">
          <h3>Windows hoặc Excel có thể hiện cảnh báo</h3>
          <p className="muted" style={{ marginTop: 0 }}>
            Add-in này chưa được ký số bằng chứng chỉ trả phí, nên có thể gặp:
          </p>
          <ul className="plain-list">
            <li><b>“Windows protected your PC”</b> khi mở <span className="code">Install.cmd</span>: bấm <i>More info</i> (Thông tin thêm), rồi <i>Run anyway</i> (Vẫn chạy). Chỉ làm vậy với file tải từ chính trang LMS này.</li>
            <li><b>Excel hỏi bật add-in</b> lần đầu: chọn <i>Enable</i> (Bật).</li>
          </ul>
          {info?.sha256 && (
            <>
              <p className="muted small" style={{ marginBottom: 4 }}>Mã SHA-256 của file bạn sẽ tải (đối chiếu nếu muốn kiểm tra):</p>
              <div className="hash">
                <span className="code">{info.sha256}</span>
                <button className="btn ghost sm" onClick={() => { navigator.clipboard?.writeText(info.sha256 || ''); toast('Đã sao chép mã SHA-256.'); }}>Sao chép</button>
              </div>
            </>
          )}
        </section>
      </div>

      <section className="card">
        <h3>Không muốn cài gì? Làm ngay trên web</h3>
        <p className="muted" style={{ marginTop: 0 }}>
          Dùng trình duyệt <b>Chrome</b> hoặc <b>Edge</b> trên máy tính: vào phòng bằng mã PIN, bấm “Tạo file bài làm”, làm bài trong Excel của bạn rồi nộp.
          Trang web chỉ đọc đúng file bạn chọn, khi bạn bấm Nộp. Không cần cài thêm gì.
        </p>
        <button className="btn ghost" onClick={onGoLive}><Icon name="grid" size={16} /> Vào phòng bằng mã PIN</button>
      </section>

      {isStaff && (
        <section className="card">
          <h3>Dành cho giáo viên: gói gốc</h3>
          <p className="muted" style={{ marginTop: 0 }}>
            Build gói gốc một lần bằng <span className="code">Installer\Build-Release.ps1 -Base</span> (hoặc để GitHub Actions tự build),
            rồi tải file <span className="code">MosPractice-Student-base.zip</span> lên đây. Mỗi học viên tải sẽ nhận gói đã gắn đúng địa chỉ máy chủ này,
            nên không phải build lại hay gửi file riêng.
          </p>
          <div className="row">
            <input ref={fileRef} type="file" accept=".zip" hidden onChange={(e) => e.target.files?.[0] && upload(e.target.files[0])} />
            <button className="btn" disabled={busy} onClick={() => fileRef.current?.click()}><Icon name="upload" size={16} /> {busy ? 'Đang xử lý…' : 'Tải gói gốc lên'}</button>
            {info?.githubConfigured && (
              <button className="btn ghost" disabled={busy} onClick={syncGithub}>Đồng bộ bản mới từ GitHub</button>
            )}
          </div>
          {info?.lastSyncError && <div className="alert warn" style={{ marginTop: 12 }}>Đồng bộ GitHub lần gần nhất báo lỗi: {info.lastSyncError}</div>}
          {info?.available && <p className="muted small" style={{ marginBottom: 0 }}>Đang dùng gói gốc từ: {info.source === 'github' ? 'GitHub Release' : 'file giáo viên tải lên'}.</p>}
        </section>
      )}
    </div>
  );
}
