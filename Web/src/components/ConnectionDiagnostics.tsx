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

  const cfg = apiConfigProblem();
  if (cfg) {
    steps.push({ label: 'Cấu hình kết nối', level: 'bad', detail: cfg });
    return steps;
  }
  steps.push({ label: 'Cấu hình kết nối', level: 'ok', detail: 'Cấu hình hợp lệ.' });

  const brave = (navigator as any).brave;
  if (brave && typeof brave.isBrave === 'function' && (await brave.isBrave().catch(() => false))) {
    steps.push({ label: 'Trình duyệt', level: 'warn', detail: 'Đang dùng Brave. Trình chặn quảng cáo có thể cản trở kết nối; nếu bước sau báo lỗi, hãy thử tắt khiên bảo vệ cho trang này.' });
  }

  steps.push({ label: 'Kiểm tra kết nối máy chủ', level: 'info', detail: 'Đang kiểm tra phản hồi máy chủ…' });
  const cors = await timed(`${API_BASE}/healthz`, { mode: 'cors' }, 45000);
  steps.pop();
  if (cors.ok && cors.res) {
    if (cors.res.ok) {
      let okJson = false;
      try { const j = await cors.res.json(); okJson = Boolean(j?.ok); } catch { okJson = false; }
      steps.push({ label: 'Kiểm tra kết nối máy chủ', level: okJson ? 'ok' : 'bad', detail: okJson ? 'Máy chủ hoạt động bình thường.' : 'Phản hồi từ máy chủ không đúng định dạng mong đợi.' });
    } else {
      steps.push({ label: 'Kiểm tra kết nối máy chủ', level: 'bad', detail: `Máy chủ đang bận hoặc khởi động lại (mã ${cors.res.status}). Vui lòng thử lại sau giây lát.` });
    }
  } else {
    const raw = await timed(`${API_BASE}/healthz`, { mode: 'no-cors' }, 20000);
    if (raw.ok) {
      steps.push({
        label: 'Kiểm tra kết nối máy chủ',
        level: 'bad',
        detail: 'Máy chủ đang chạy nhưng trình duyệt bị chặn chính sách truy cập chéo miền (CORS). Quản trị viên cần kiểm tra cấu hình miền được phép.',
      });
    } else {
      steps.push({
        label: 'Kiểm tra kết nối máy chủ',
        level: 'bad',
        detail: 'Không thể kết nối tới máy chủ. Kiểm tra kết nối Internet, tắt tiện ích chặn quảng cáo/VPN hoặc thử lại sau 30 giây.',
      });
    }
    return steps;
  }

  const pre = await timed(`${API_BASE}/api/addin/info`, { mode: 'cors', headers: { Authorization: 'Bearer check' } }, 30000);
  steps.push(
    pre.ok
      ? { label: 'Kiểm tra kênh xác thực', level: 'ok', detail: 'Kênh xác thực hoạt động bình thường.' }
      : { label: 'Kiểm tra kênh xác thực', level: 'bad', detail: 'Không thể xác thực qua kết nối hiện tại. Quản trị viên vui lòng kiểm tra cấu hình máy chủ.' },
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
