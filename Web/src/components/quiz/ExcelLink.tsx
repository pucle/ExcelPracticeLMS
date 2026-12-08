import React, { useEffect, useState } from 'react';
import { API_BASE } from '../../api/client';

/**
 * Cho phép trang web tự đọc file Excel đang làm trên máy học viên mà không cần cài add-in.
 * Dùng File System Access API (Chrome / Edge): học viên cấp quyền cho ĐÚNG MỘT file, trang web đọc lại file đó
 * mỗi khi nộp bài. Trang web không thể tự mở hay điều khiển Excel; Excel vẫn do học viên mở và bấm Ctrl+S.
 */
export function excelLinkSupported(): boolean {
  return typeof window !== 'undefined' && 'showOpenFilePicker' in window && 'showSaveFilePicker' in window;
}

const XLSX_TYPE = { description: 'Excel (.xlsx)', accept: { 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet': ['.xlsx'] } };

function clock(ms: number): string {
  return new Date(ms).toLocaleTimeString('vi-VN');
}

export function ExcelLink({
  roomId,
  playerToken,
  pin,
  sheet,
  questionStartedAt,
  handleRef,
  onLinkedChange,
}: {
  roomId: string;
  playerToken: string;
  pin: string;
  sheet?: string;
  questionStartedAt?: string;
  handleRef: React.MutableRefObject<any>;
  onLinkedChange: (linked: boolean) => void;
}) {
  const [name, setName] = useState('');
  const [modified, setModified] = useState(0);
  const [linkedAt, setLinkedAt] = useState(0);   // lần lưu gần nhất tại lúc liên kết (chưa tính là học viên đã làm)
  const [readErr, setReadErr] = useState('');
  const [msg, setMsg] = useState('');
  const [busy, setBusy] = useState(false);
  const [, tick] = useState(0);

  const linked = Boolean(name);

  // Theo dõi thời điểm Excel lưu file gần nhất.
  useEffect(() => {
    if (!linked) return;
    let alive = true;
    const poll = async () => {
      try {
        const f: File = await handleRef.current.getFile();
        if (!alive) return;
        setModified(f.lastModified);
        setReadErr('');
      } catch {
        if (alive) setReadErr('Không đọc được file. Kiểm tra file chưa bị đổi tên, di chuyển hoặc xoá.');
      }
      tick((n) => n + 1);
    };
    poll();
    const id = window.setInterval(poll, 1500);
    return () => { alive = false; window.clearInterval(id); };
  }, [linked, handleRef]);

  async function link(handle: any) {
    handleRef.current = handle;
    const f: File = await handle.getFile();
    setName(f.name);
    setModified(f.lastModified);
    setLinkedAt(f.lastModified);
    onLinkedChange(true);
  }

  async function createFile() {
    setMsg(''); setBusy(true);
    try {
      const res = await fetch(`${API_BASE}/api/live/rooms/${roomId}/workbook`, { headers: { Authorization: `Bearer ${playerToken}` } });
      if (!res.ok) throw new Error('Không tải được file đề từ máy chủ');
      const blob = await res.blob();
      const handle = await (window as any).showSaveFilePicker({ suggestedName: `bai-lam-${pin || 'live'}.xlsx`, types: [XLSX_TYPE] });
      const w = await handle.createWritable();
      await w.write(blob);
      await w.close();
      await link(handle);
      setMsg('Đã tạo file. Hãy mở file này bằng Excel (nhấp đúp trong thư mục vừa chọn).');
    } catch (e: any) {
      if (e?.name !== 'AbortError') setMsg(e?.message || 'Không tạo được file');
    } finally { setBusy(false); }
  }

  async function pickFile() {
    setMsg(''); setBusy(true);
    try {
      const [handle] = await (window as any).showOpenFilePicker({ types: [XLSX_TYPE], multiple: false });
      await link(handle);
    } catch (e: any) {
      if (e?.name !== 'AbortError') setMsg(e?.message || 'Không mở được file');
    } finally { setBusy(false); }
  }

  function unlink() {
    handleRef.current = null;
    setName(''); setModified(0); setLinkedAt(0);
    onLinkedChange(false);
  }

  if (!linked) {
    return (
      <div className="xl-box">
        <div className="xl-title">Kết nối Excel trên máy bạn (không cần cài thêm gì)</div>
        <p className="xl-help">
          Tạo file bài làm rồi mở bằng Excel, hoặc chọn một file bạn đang làm. Trang web chỉ đọc file này khi bạn bấm Nộp.
        </p>
        <div className="xl-actions">
          <button type="button" className="ads-btn-3d green" disabled={busy} onClick={createFile}>Tạo file bài làm</button>
          <button type="button" className="ads-btn-3d ghost" disabled={busy} onClick={pickFile}>Chọn file Excel của tôi</button>
        </div>
        {msg && <div className="xl-msg">{msg}</div>}
      </div>
    );
  }

  const startedMs = questionStartedAt ? new Date(questionStartedAt).getTime() : 0;
  const savedSinceStart = modified > Math.max(startedMs, linkedAt);
  const ago = modified ? Math.max(0, Math.round((Date.now() - modified) / 1000)) : 0;

  return (
    <div className="xl-box linked">
      <div className="xl-row">
        <span className={`xl-dot ${readErr ? 'bad' : 'ok'}`} />
        <div style={{ flex: 1, minWidth: 0 }}>
          <div className="xl-title" style={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>Đang theo dõi: {name}</div>
          {readErr ? (
            <div className="xl-msg bad">{readErr}</div>
          ) : (
            <div className="xl-help">
              Lưu lần cuối lúc {clock(modified)} ({ago < 60 ? `${ago} giây` : `${Math.round(ago / 60)} phút`} trước)
            </div>
          )}
        </div>
        <button type="button" className="btn ghost sm" onClick={unlink}>Đổi file</button>
      </div>
      {!readErr && (
        savedSinceStart
          ? <div className="xl-msg ok">Đã nhận bản lưu mới từ khi câu này bắt đầu. Có thể nộp.</div>
          : <div className="xl-msg warn">Chưa thấy bản lưu mới. Mở file bằng Excel, làm bài{sheet ? ` (sheet ${sheet})` : ''} rồi nhấn Ctrl+S trước khi nộp (nút Nộp vẫn bấm được).</div>
      )}
      {msg && <div className="xl-msg">{msg}</div>}
    </div>
  );
}
