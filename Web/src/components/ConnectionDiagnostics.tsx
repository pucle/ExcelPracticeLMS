import React, { useState } from 'react';
import { API_BASE, apiConfigProblem } from '../api/client';
import { Icon } from './ui/ui';

type Level = 'ok' | 'warn' | 'bad' | 'info';
interface Step { label: string; level: Level; detail: string }

async function timed(url: string, init: RequestInit, ms: number): Promise<{ ok: boolean; res?: Response; error?: string }> {
  const ctl = new AbortController();
  const t = setTimeout(() => ctl.abort(), ms);
  try {
    const res = await fetch(url, { ...init, signal: ctl.signal, cache: 'no-store' });
    return { ok: true, res };
  } catch (e: any) {
    return { ok: false, error: e?.name === 'AbortError' ? `quá ${Math.round(ms / 1000)} giây không có phản hồi` : String(e?.message || e) };
  } finally {
    clearTimeout(t);
  }
}

/** Chạy từng bước và cho biết CHÍNH XÁC bị chặn ở đâu (cấu hình, trình duyệt/tiện ích, CORS, hay máy chủ). */
export async function runDiagnostics(): Promise<Step[]> {
  const steps: Step[] = [];
  const origin = window.location.origin;
  steps.push({ label: 'Địa chỉ trang web (origin)', level: 'info', detail: `${origin}\nĐây phải KHỚP TỪNG KÝ TỰ với một mục trong CORS_ORIGINS trên Render (không có dấu "/" ở cuối).` });
  steps.push({ label: 'Địa chỉ máy chủ API (VITE_API_BASE đã nhúng khi build)', level: 'info', detail: API_BASE });

  const cfg = apiConfigProblem();
  if (cfg) {
    steps.push({ label: 'Cấu hình địa chỉ', level: 'bad', detail: cfg });
    return steps;
  }
  steps.push({ label: 'Cấu hình địa chỉ', level: 'ok', detail: 'Địa chỉ có dạng hợp lệ.' });

  const brave = (navigator as any).brave;
  if (brave && typeof brave.isBrave === 'function' && (await brave.isBrave().catch(() => false))) {
    steps.push({ label: 'Trình duyệt', level: 'warn', detail: 'Đang dùng Brave. Brave Shields hoặc tiện ích chặn quảng cáo có thể chặn yêu cầu. Nếu bước sau báo lỗi, bấm biểu tượng sư tử, tắt Shields cho trang này rồi thử lại.' });
  }

  steps.push({ label: 'Gọi thử GET /healthz (có kiểm tra CORS)', level: 'info', detail: 'Đang thử, máy chủ gói miễn phí có thể mất đến 40 giây để thức dậy…' });
  const cors = await timed(`${API_BASE}/healthz`, { mode: 'cors' }, 45000);
  steps.pop();
  if (cors.ok && cors.res) {
    if (cors.res.ok) {
      let body = '';
      try { body = JSON.stringify(await cors.res.json()); } catch { body = '(không đọc được nội dung)'; }
      steps.push({ label: 'Gọi thử GET /healthz (có kiểm tra CORS)', level: body.includes('"ok"') ? 'ok' : 'bad', detail: `Trạng thái ${cors.res.status}. Nội dung: ${body}${body.includes('"ok"') ? '' : '\nĐây không phải máy chủ API (có thể là địa chỉ trang web).'}` });
    } else {
      steps.push({ label: 'Gọi thử GET /healthz (có kiểm tra CORS)', level: 'bad', detail: `Máy chủ trả về lỗi ${cors.res.status} (CORS đã qua). Nếu là 502/503: máy chủ đang khởi động hoặc bị lỗi, xem Logs trên Render.` });
    }
  } else {
    // CORS (hoặc chặn) thất bại: thử lại KHÔNG kiểm tra CORS để biết yêu cầu có tới được máy chủ không.
    const raw = await timed(`${API_BASE}/healthz`, { mode: 'no-cors' }, 20000);
    if (raw.ok) {
      steps.push({
        label: 'Gọi thử GET /healthz (có kiểm tra CORS)',
        level: 'bad',
        detail: `Thất bại: ${cors.error}\nNhưng khi bỏ kiểm tra CORS thì yêu cầu ĐẾN ĐƯỢC máy chủ. Vậy máy chủ chạy bình thường, lỗi là do CORS:\n` +
          `1) Trên Render, biến CORS_ORIGINS phải chứa đúng: ${origin}\n2) Sau khi sửa, đợi Render khởi động lại xong rồi thử lại.\n3) Nếu bạn mở trang bằng địa chỉ khác (bản xem trước *.vercel.app), thêm địa chỉ đó hoặc đặt CORS_ORIGIN_REGEX.`,
      });
    } else {
      steps.push({
        label: 'Gọi thử GET /healthz (có kiểm tra CORS)',
        level: 'bad',
        detail: `Thất bại: ${cors.error}\nBỏ kiểm tra CORS vẫn thất bại: yêu cầu bị chặn TRƯỚC KHI tới máy chủ, nên đây KHÔNG phải lỗi cấu hình CORS trên Render. Nguyên nhân thường gặp:\n` +
          `• Trình duyệt/tiện ích chặn (Brave Shields, uBlock/AdGuard, tiện ích bảo mật): thử cửa sổ ẩn danh hoặc tắt tiện ích cho trang này.\n` +
          `• Mạng/VPN/DNS/tường lửa trường học chặn tên miền onrender.com: thử mạng khác (4G).\n` +
          `• Máy chủ đang tắt hoặc sai tên miền: mở ${API_BASE}/healthz trực tiếp trong tab mới, phải thấy {"ok":true,...}.\n` +
          `• Trang https gọi địa chỉ http (mixed content) hoặc gọi localhost: xem lại VITE_API_BASE.`,
      });
    }
    return steps;
  }

  // Preflight: yêu cầu có header Authorization buộc trình duyệt gửi OPTIONS trước.
  const pre = await timed(`${API_BASE}/api/addin/info`, { mode: 'cors', headers: { Authorization: 'Bearer chan-doan' } }, 30000);
  steps.push(
    pre.ok
      ? { label: 'Gọi API có header Authorization (preflight)', level: 'ok', detail: `Qua (trạng thái ${pre.res?.status}).` }
      : { label: 'Gọi API có header Authorization (preflight)', level: 'bad', detail: `Thất bại: ${pre.error}\nPreflight OPTIONS bị từ chối: kiểm tra CORS_ORIGINS và bản máy chủ mới nhất.` },
  );
  return steps;
}

const ICON: Record<Level, string> = { ok: 'check', warn: 'alert', bad: 'x', info: 'search' };

export function ConnectionDiagnostics({ onClose }: { onClose?: () => void }) {
  const [steps, setSteps] = useState<Step[] | null>(null);
  const [running, setRunning] = useState(false);

  async function run() {
    setRunning(true);
    setSteps(null);
    try {
      setSteps(await runDiagnostics());
    } finally {
      setRunning(false);
    }
  }

  const report = steps ? steps.map((s) => `[${s.level.toUpperCase()}] ${s.label}\n${s.detail}`).join('\n\n') : '';

  return (
    <div className="diag" role="region" aria-label="Chẩn đoán kết nối">
      <div className="row" style={{ justifyContent: 'space-between' }}>
        <b>Chẩn đoán kết nối tới máy chủ</b>
        <div className="row">
          <button className="btn sm" disabled={running} onClick={run}>{running ? 'Đang kiểm tra…' : steps ? 'Kiểm tra lại' : 'Bắt đầu kiểm tra'}</button>
          {onClose && <button className="btn ghost sm" onClick={onClose} aria-label="Đóng"><Icon name="x" size={14} /></button>}
        </div>
      </div>
      {steps && (
        <>
          <ul className="diag-list">
            {steps.map((s, i) => (
              <li key={i} className={s.level}>
                <span className="diag-ico"><Icon name={ICON[s.level]} size={14} /></span>
                <div><b>{s.label}</b><pre>{s.detail}</pre></div>
              </li>
            ))}
          </ul>
          <button className="btn ghost sm" onClick={() => navigator.clipboard?.writeText(report)}>Sao chép kết quả để gửi cho người hỗ trợ</button>
        </>
      )}
    </div>
  );
}
