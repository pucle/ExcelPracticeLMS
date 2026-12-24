import React, { useEffect, useRef, useState } from 'react';
import { API_BASE, apiFetch, UserInfo } from '../api/client';
import { EmptyState, Icon, PageHeader, Skeleton, useToast } from '../components/ui/ui';
import { HelpTip } from '../components/HelpTutorial';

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
  const [manifest, setManifest] = useState<any | null>(null);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [osTab, setOsTab] = useState<'windows' | 'macos' | 'linux'>(() => {
    const ua = typeof navigator !== 'undefined' ? navigator.userAgent.toLowerCase() : '';
    if (ua.includes('mac')) return 'macos';
    if (ua.includes('linux')) return 'linux';
    return 'windows';
  });
  const [diagBusy, setDiagBusy] = useState(false);
  const [diagResult, setDiagResult] = useState<{ ok: boolean; latencyMs: number; detail: string } | null>(null);
  const detectedOs = typeof navigator !== 'undefined'
    ? (navigator.userAgent.toLowerCase().includes('mac') ? 'macOS' : navigator.userAgent.toLowerCase().includes('linux') ? 'Linux' : 'Windows')
    : 'Windows';
  const fileRef = useRef<HTMLInputElement>(null);
  const isStaff = Boolean(user && (user.role === 'admin' || user.role === 'teacher'));

  async function runDiagnostics() {
    setDiagBusy(true);
    const t0 = performance.now();
    try {
      const r = await apiFetch<any>('/health');
      const ms = Math.round(performance.now() - t0);
      setDiagResult({
        ok: true,
        latencyMs: ms,
        detail: `Máy chủ sẵn sàng (${ms} ms) · Trình duyệt: ${detectedOs} · Gói cài: ${info?.available ? `v${info.version || 'mới nhất'}` : 'chưa đồng bộ gói gốc'}.`,
      });
    } catch {
      const ms = Math.round(performance.now() - t0);
      setDiagResult({
        ok: false,
        latencyMs: ms,
        detail: `Không kết nối được tới máy chủ sau ${ms} ms (có thể máy chủ đang khởi động lại — hãy thử lại sau 15 giây).`,
      });
    } finally {
      setDiagBusy(false);
    }
  }

  async function load() {
    try {
      const [inf, mf] = await Promise.all([
        apiFetch<AddinInfo>('/api/addin/info'),
        apiFetch<any>('/api/addin/update-manifest').catch(() => null),
      ]);
      setInfo(inf);
      setManifest(mf);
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
        title="Tải add-in & Ứng dụng làm bài (Windows · macOS · Linux)"
        sub={`Hệ điều hành phát hiện: ${detectedOs}. Hỗ trợ cả 3 môn MOS: Excel (MO-210), Word (MO-110), PowerPoint (MO-310).`}
        actions={
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <HelpTip topic="install" label="Hướng dẫn cài đặt Add-in 3 hệ điều hành" />
            <button type="button" className="btn ghost sm" disabled={diagBusy} onClick={runDiagnostics}>
              <Icon name="bolt" size={15} /> {diagBusy ? 'Đang kiểm tra...' : 'Chẩn đoán kết nối'}
            </button>
          </div>
        }
      />
      {diagResult && (
        <div className={`alert ${diagResult.ok ? 'ok' : 'err'}`} role="status" style={{ marginBottom: 12 }}>
          <b>{diagResult.ok ? '✓ Kết nối ổn định' : '✗ Chưa kết nối được máy chủ'}:</b> {diagResult.detail}
        </div>
      )}

      {osTab === 'windows' && manifest && (
        <section className="card" style={{ marginBottom: 16, borderLeft: '4px solid var(--primary)', display: 'grid', gap: 10 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
            <div>
              <span className="pill ok" style={{ marginRight: 8 }}>Phiên bản mới nhất: v{manifest.latestVersion}</span>
              <span className="muted small">Windows 10/11 (64-bit) · Office 2016 / 2019 / 2021 / Microsoft 365</span>
              <h2 style={{ margin: '6px 0 4px', fontSize: 19 }}>Gói cài đặt chuẩn cho Windows (Giải nén & bấm đúp Install.cmd)</h2>
              <p className="muted" style={{ margin: 0, fontSize: 13.5 }}>
                Cài đặt <b>1 lần duy nhất</b> vào máy (<code>%LOCALAPPDATA%\MosPractice\App</code>), tự tạo <b>shortcut MosPractice trên Desktop & Start Menu</b> cho cả <b>Word / Excel / PowerPoint</b>, đăng ký tab <b>Practice</b> trong Excel và nút <b>MosPractice</b> trong Word/PowerPoint. Lần sau chỉ cần bấm đúp shortcut ngoài Desktop để mở ngay, không cần cài lại.
              </p>
            </div>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <a className="btn" href={href} download="MosPractice-Student.zip">
                <Icon name="download" size={16} /> Tải gói cài đặt (.zip · Khuyên dùng)
              </a>
              {manifest.setupExeUrl && (
                <a className="btn ghost sm" href={manifest.setupExeUrl} download="MosPractice-Setup.exe">
                  Tải bản .exe (tùy chọn)
                </a>
              )}
            </div>
          </div>
          {Array.isArray(manifest.releaseNotes) && manifest.releaseNotes.length > 0 && (
            <ul className="plain-list" style={{ margin: 0, fontSize: 13 }}>
              {manifest.releaseNotes.map((n: string, i: number) => <li key={i}>{n}</li>)}
            </ul>
          )}
        </section>
      )}
      {err && <div className="alert err" role="alert">{err}</div>}

      <div className="row" style={{ gap: 8, marginBottom: 14, flexWrap: 'wrap' }}>
        <button className={`btn sm ${osTab === 'windows' ? '' : 'ghost'}`} onClick={() => setOsTab('windows')}>Windows (Add-in + Desktop 3 môn)</button>
        <button className={`btn sm ${osTab === 'macos' ? '' : 'ghost'}`} onClick={() => setOsTab('macos')}>macOS (Apple Silicon & Intel)</button>
        <button className={`btn sm ${osTab === 'linux' ? '' : 'ghost'}`} onClick={() => setOsTab('linux')}>Linux (Ubuntu / Fedora / Arch)</button>
      </div>

      {osTab === 'macos' && (
        <section className="card" style={{ display: 'grid', gap: 12, marginBottom: 18 }}>
          <h3 style={{ margin: 0 }}>MosPractice Companion cho macOS (Không cần cài .NET)</h3>
          <p className="muted" style={{ margin: 0 }}>
            Do Microsoft Excel for Mac không hỗ trợ add-in <code>.xll</code>/COM của Windows, MosPractice cung cấp bản <b>MosPractice Companion</b> chạy native (đóng gói sẵn toàn bộ runtime): tự mở file bài tập bằng <b>Excel / Word / PowerPoint for Mac</b>, tự động chấm điểm ngay mỗi khi bạn bấm <b>Cmd + S</b>.
          </p>
          {manifest?.macArm64Url && (
            <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
              <a className="btn" href={manifest.macArm64Url} download="MosPractice-macOS-arm64.tar.gz">
                <Icon name="download" size={16} /> Tải macOS Apple Silicon (M1–M4)
              </a>
              <a className="btn ghost" href={manifest.macX64Url} download="MosPractice-macOS-x64.tar.gz">
                <Icon name="download" size={16} /> Tải macOS Intel (x64)
              </a>
            </div>
          )}
          <ol className="dl-steps">
            <li>Chọn bản đúng chip Mac ở trên (<code>arm64</code> cho Apple M1/M2/M3/M4 hoặc <code>x64</code> cho máy Intel).</li>
            <li>Giải nén rồi bấm đúp <code>Install-Mac.command</code> (tự gỡ chặn Gatekeeper và tạo biểu tượng <b>MosPractice.command</b> trên Desktop).</li>
            <li>Chọn đề Excel / Word / PowerPoint, bấm <b>Mở trong Office</b>, làm bài rồi nhấn <b>Cmd + S</b> để xem điểm chấm tức thì.</li>
          </ol>
        </section>
      )}

      {osTab === 'linux' && (
        <section className="card" style={{ display: 'grid', gap: 12, marginBottom: 18 }}>
          <h3 style={{ margin: 0 }}>MosPractice Companion cho Linux (Không cần cài .NET)</h3>
          <p className="muted" style={{ margin: 0 }}>
            Bản <b>MosPractice Companion (linux-x64)</b> đóng gói thành 1 file nhị phân duy nhất, tích hợp với <b>LibreOffice Calc / Writer / Impress</b> (đọc/ghi chuẩn OOXML <code>.xlsx</code>, <code>.docx</code>, <code>.pptx</code>) và tự động chấm mỗi khi bạn nhấn <b>Ctrl + S</b>.
          </p>
          {manifest?.linuxX64Url && (
            <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
              <a className="btn" href={manifest.linuxX64Url} download="MosPractice-Linux-x64.tar.gz">
                <Icon name="download" size={16} /> Tải MosPractice Linux (x64)
              </a>
            </div>
          )}
          <ol className="dl-steps">
            <li>Tải <code>MosPractice-Linux-x64.tar.gz</code> và giải nén.</li>
            <li>Chạy <code>./install-linux.sh</code> (cài vào <code>~/.local/bin/mospractice-runner</code> và tạo lối tắt menu ứng dụng, không cần <code>sudo</code>).</li>
            <li>Mở <b>MosPractice Companion</b> từ menu ứng dụng, chọn đề và nhấn <b>Ctrl + S</b> trong LibreOffice để chấm điểm trực tiếp.</li>
          </ol>
        </section>
      )}

      {osTab === 'windows' && (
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
      )}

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

      <section className="card" style={{ marginBottom: 16 }}>
        <h3>Khác biệt bố cục & Giới hạn thật theo nền tảng</h3>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Nền tảng</th>
                <th>Trải nghiệm mặc định</th>
                <th>Bố cục bảng thi</th>
                <th>Giới hạn thật cần biết</th>
              </tr>
            </thead>
            <tbody>
              <tr>
                <td><b>Windows 10/11</b></td>
                <td>Ứng dụng Desktop (.NET 8 + COM)</td>
                <td><b>Thanh ngang dính đáy</b> (mặc định)</td>
                <td>Cần Microsoft Office (Excel/Word/PowerPoint) cài trên máy. Hỗ trợ đầy đủ cả 3 môn.</td>
              </tr>
              <tr>
                <td><b>macOS</b></td>
                <td>Companion Bar / Office.js Add-in (`wef`)</td>
                <td>Companion: <b>Thanh đáy</b> · Office.js: <b>Khung bên phải</b> (320–420 px)</td>
                <td>Office.js Task Pane không dính đáy được do giới hạn của Microsoft; Companion yêu cầu bấm Cmd+S trước khi chấm.</td>
              </tr>
              <tr>
                <td><b>Linux / Office trên web</b></td>
                <td>Companion Bar / Office trên web</td>
                <td>Companion: <b>Thanh đáy</b> · Office Web: <b>Khung bên phải</b></td>
                <td>Microsoft không có bản Office desktop cho Linux; chạy qua trình duyệt Office trên web hoặc LibreOffice.</td>
              </tr>
            </tbody>
          </table>
        </div>
        <p className="muted small" style={{ marginTop: 10, marginBottom: 0 }}>
          <b>Tương thích ngược Excel-DNA (`.xll`):</b> Học viên đang dùng bản add-in Excel-DNA cũ trên Windows vẫn tiếp tục dùng bình thường trong giai đoạn chuyển tiếp; khuyến nghị nâng cấp lên bản Desktop 3 môn (thanh dính đáy) khi học Word/PowerPoint.
        </p>
      </section>

      <section className="card">
        <h3>Không muốn cài ứng dụng? Dùng Office trên web hoặc Thi đấu Live</h3>
        <p className="muted" style={{ marginTop: 0 }}>
          Trên <b>Office trên web</b> (Chrome, Edge, Firefox, Safari): mở <i>Home &gt; Add-ins &gt; Upload My Add-in</i> và nạp tệp <code>manifest.xml</code>.
          Hoặc vào phòng thi đấu trực tuyến bằng mã PIN 6 số ngay trên trình duyệt.
        </p>
        <button className="btn ghost" onClick={onGoLive}><Icon name="pin" size={16} /> Vào phòng bằng mã PIN</button>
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
