import { useEffect, useState } from 'react';
import { apiFetch, UserInfo } from '../api/client';
import { Icon } from '../components/ui/ui';

export function AppLoginPage({
  user,
  mode,
  onGoLogin,
  onGoAddin,
}: {
  user: UserInfo | null;
  mode: 'app-login' | 'device';
  onGoLogin: () => void;
  onGoAddin: () => void;
}) {
  const params = new URLSearchParams(typeof window !== 'undefined' ? window.location.search : '');
  const state = params.get('state') || '';
  const codeChallenge = params.get('code_challenge') || '';
  const port = Number(params.get('port') || '0');
  const prefillCode = params.get('code') || '';

  const [status, setStatus] = useState<'idle' | 'working' | 'ready' | 'error'>('idle');
  const [err, setErr] = useState('');
  const [deepLink, setDeepLink] = useState('');
  const [loopbackUrl, setLoopbackUrl] = useState('');

  // Device code approval & active devices
  const [deviceInput, setDeviceInput] = useState(prefillCode);
  const [deviceMsg, setDeviceMsg] = useState('');
  const [devices, setDevices] = useState<Array<{ id: string; deviceName: string; connectedAt: string; method: string }>>([]);

  useEffect(() => {
    if (!user) return;
    apiFetch<{ devices: typeof devices }>('/api/auth/devices')
      .then((r) => setDevices(r.devices || []))
      .catch(() => {});
  }, [user]);

  useEffect(() => {
    if (mode !== 'app-login' || !user || !codeChallenge) return;
    let alive = true;
    setStatus('working');
    apiFetch<{ deepLink: string; loopbackUrl: string }>('/api/auth/app-code', {
      method: 'POST',
      body: JSON.stringify({ codeChallenge, state, loopbackPort: port }),
    })
      .then((res) => {
        if (!alive) return;
        setDeepLink(res.deepLink);
        setLoopbackUrl(res.loopbackUrl);
        setStatus('ready');
        // Prefer loopback 127.0.0.1 callback (zero browser protocol prompt!) then fall back to mospractice://auth
        if (res.loopbackUrl) {
          window.location.href = res.loopbackUrl;
        } else if (res.deepLink) {
          window.location.href = res.deepLink;
        }
      })
      .catch((e: any) => {
        if (!alive) return;
        setErr(e?.message || 'Không thể tạo mã xác thực cho ứng dụng.');
        setStatus('error');
      });
    return () => { alive = false; };
  }, [mode, user, codeChallenge, state, port]);

  async function approveDeviceCode(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    setDeviceMsg('');
    try {
      const r = await apiFetch<{ ok: boolean; deviceName: string }>('/api/auth/device/approve', {
        method: 'POST',
        body: JSON.stringify({ userCode: deviceInput }),
      });
      setDeviceMsg(`✓ Đã duyệt đăng nhập cho thiết bị "${r.deviceName}". Bạn có thể quay lại ứng dụng MosPractice!`);
      const list = await apiFetch<{ devices: typeof devices }>('/api/auth/devices');
      setDevices(list.devices || []);
    } catch (e: any) {
      setErr(e?.message || 'Mã thiết bị không hợp lệ hoặc đã hết hạn.');
    }
  }

  async function revokeDevice(id: string) {
    try {
      await apiFetch(`/api/auth/devices/${encodeURIComponent(id)}`, { method: 'DELETE' });
      setDevices((d) => d.filter((x) => x.id !== id));
    } catch {}
  }

  if (!user) {
    return (
      <section className="card" style={{ maxWidth: 520, margin: '36px auto', textAlign: 'center', display: 'grid', gap: 14 }}>
        <h2 style={{ margin: 0 }}>{mode === 'device' ? 'Duyệt đăng nhập thiết bị MosPractice' : 'Kết nối tài khoản với MosPractice Desktop'}</h2>
        <p className="muted" style={{ margin: 0 }}>
          Hãy đăng nhập bằng Google (hoặc tài khoản lớp) trước — sau khi đăng nhập xong, trang sẽ tự động chuyển phiên về ứng dụng MosPractice của bạn.
        </p>
        <div className="row" style={{ justifyContent: 'center', gap: 10 }}>
          <button type="button" className="btn" onClick={onGoLogin}>Đăng nhập ngay</button>
        </div>
      </section>
    );
  }

  return (
    <div style={{ maxWidth: 640, margin: '24px auto', display: 'grid', gap: 18 }}>
      {mode === 'app-login' && (
        <section className="card" style={{ display: 'grid', gap: 12 }}>
          <h2 style={{ margin: 0 }}>
            {status === 'ready' ? '✓ Đã đăng nhập. Đang mở MosPractice...' : 'Kết nối với ứng dụng MosPractice'}
          </h2>
          <p className="muted" style={{ margin: 0 }}>
            Tài khoản: <b>{user.displayName}</b> ({user.role === 'teacher' || user.role === 'admin' ? 'Giáo viên' : 'Học viên'}).
          </p>
          {err && <div className="alert err">{err}</div>}
          <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
            {deepLink && (
              <a className="btn lg" href={deepLink}>
                <Icon name="bolt" size={16} /> Mở MosPractice
              </a>
            )}
            {loopbackUrl && (
              <a className="btn ghost" href={loopbackUrl}>
                Gửi phiên qua cổng cục bộ (Loopback)
              </a>
            )}
            <button type="button" className="btn ghost" onClick={onGoAddin}>
              Chưa cài ứng dụng? Tải ngay
            </button>
          </div>
          <p className="muted small" style={{ margin: 0 }}>
            Mẹo: nếu trình duyệt hiện hộp thoại "Mở MosPractice?", bạn có thể tick <b>Luôn cho phép</b> để những lần sau mở chỉ bằng 1 bấm.
          </p>
        </section>
      )}

      <section className="card" style={{ display: 'grid', gap: 12 }}>
        <h3 style={{ margin: 0 }}>Nhập mã thiết bị (8 ký tự)</h3>
        <p className="muted small" style={{ margin: 0 }}>
          Dùng khi máy bị chặn giao thức <code>mospractice://</code> hoặc khi đăng nhập từ Office trên web / macOS.
        </p>
        <form onSubmit={approveDeviceCode} className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
          <input
            className="input"
            value={deviceInput}
            onChange={(e) => setDeviceInput(e.target.value.toUpperCase())}
            placeholder="VD: ABCD-2345"
            style={{ maxWidth: 220, fontFamily: 'monospace', fontSize: 16, letterSpacing: 1.5 }}
            required
          />
          <button type="submit" className="btn">Xác nhận duyệt thiết bị</button>
        </form>
        {deviceMsg && <div className="alert ok">{deviceMsg}</div>}
        {err && mode === 'device' && <div className="alert err">{err}</div>}
      </section>

      <section className="card" style={{ display: 'grid', gap: 10 }}>
        <h3 style={{ margin: 0 }}>Thiết bị đã đăng nhập ({devices.length})</h3>
        {devices.length === 0 ? (
          <p className="muted small" style={{ margin: 0 }}>Chưa có thiết bị Desktop nào được liên kết trong phiên này.</p>
        ) : (
          <div style={{ display: 'grid', gap: 8 }}>
            {devices.map((d) => (
              <div key={d.id} className="row" style={{ justifyContent: 'space-between', padding: '8px 12px', borderRadius: 8, background: 'var(--surface-2)' }}>
                <div>
                  <b>{d.deviceName}</b>
                  <div className="muted small">{d.method} · {new Date(d.connectedAt).toLocaleString('vi-VN')}</div>
                </div>
                <button type="button" className="btn ghost sm" onClick={() => revokeDevice(d.id)}>Thu hồi</button>
              </div>
            ))}
          </div>
        )}
      </section>
    </div>
  );
}
