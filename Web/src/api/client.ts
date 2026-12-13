export const API_BASE = (import.meta.env.VITE_API_BASE || 'http://localhost:8000').replace(/\/+$/, '');

export interface UserInfo {
  id: string;
  username: string;
  role: 'admin' | 'teacher' | 'student';
  displayName: string;
  studentCode?: string;
  classId?: string;
  classCode?: string;
  className?: string;
}

export function getStoredToken(): string {
  return localStorage.getItem('ep_lms_token') || '';
}

export function setStoredAuth(token: string, user: UserInfo | null) {
  if (token && user) {
    localStorage.setItem('ep_lms_token', token);
    localStorage.setItem('ep_lms_user', JSON.stringify(user));
  } else {
    localStorage.removeItem('ep_lms_token');
    localStorage.removeItem('ep_lms_user');
  }
}

export function getStoredUser(): UserInfo | null {
  try {
    const raw = localStorage.getItem('ep_lms_user');
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

/** Lỗi mạng của trình duyệt chỉ có một câu chung ("Failed to fetch"). Đoán nguyên nhân thường gặp để báo cho người dùng biết cần làm gì. */
function explainNetworkError(): string {
  if (typeof window !== 'undefined') {
    const here = window.location.hostname;
    const isLocalPage = here === 'localhost' || here === '127.0.0.1';
    if (API_BASE.includes('localhost') && !isLocalPage) {
      return 'Trang web đang trỏ tới localhost: chưa đặt biến VITE_API_BASE trên Vercel hoặc chưa Redeploy sau khi đặt.';
    }
    if (window.location.protocol === 'https:' && API_BASE.startsWith('http://') && !API_BASE.includes('localhost')) {
      return `Trang https không gọi được địa chỉ http (${API_BASE}). Hãy dùng https cho VITE_API_BASE.`;
    }
  }
  return `Không kết nối được máy chủ (${API_BASE}). Máy chủ có thể đang khởi động (20–40 giây nếu lâu không dùng): hãy thử lại. Nếu vẫn lỗi, mở ${API_BASE}/healthz để kiểm tra.`;
}

// Chỉ tự thử lại các lệnh an toàn: đọc dữ liệu, và vài lệnh đăng nhập/vào phòng (nếu lặp lại cũng không gây hại).
const RETRY_POST_PATHS = ['/api/lms/auth/login', '/api/live/rooms/join'];

export async function apiFetch<T = any>(path: string, init: RequestInit = {}): Promise<T> {
  const token = getStoredToken();
  const headers = new Headers(init.headers || {});
  if (token && !headers.has('Authorization')) {
    headers.set('Authorization', `Bearer ${token}`);
  }
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const method = (init.method || 'GET').toUpperCase();
  const canRetry = method === 'GET' || method === 'HEAD' || RETRY_POST_PATHS.some((p) => path.startsWith(p));
  const maxTries = canRetry ? 4 : 1;
  const waits = [1500, 3000, 6000];

  let res: Response | null = null;
  let lastNetworkError = false;
  for (let attempt = 0; attempt < maxTries; attempt++) {
    try {
      res = await fetch(`${API_BASE}${path}`, { ...init, headers });
      lastNetworkError = false;
      // Proxy của Render trả 502/503/504 khi máy chủ đang thức dậy: yêu cầu chưa tới ứng dụng nên thử lại là an toàn.
      if ([502, 503, 504].includes(res.status) && attempt < maxTries - 1) {
        await sleep(waits[attempt] ?? 6000);
        continue;
      }
      break;
    } catch {
      lastNetworkError = true;
      if (attempt < maxTries - 1) await sleep(waits[attempt] ?? 6000);
    }
  }
  if (!res || lastNetworkError) throw new Error(explainNetworkError());

  const text = await res.text();
  let data: any = null;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    data = text;
  }
  if (!res.ok) {
    const detail = typeof data === 'object' && data?.detail ? data.detail : typeof data === 'string' && data.length < 300 ? data : `Máy chủ trả về lỗi ${res.status}`;
    throw new Error(typeof detail === 'string' ? detail : JSON.stringify(detail));
  }
  return data as T;
}

export async function wakeServer(): Promise<boolean> {
  try {
    const res = await fetch(`${API_BASE}/healthz`);
    return res.ok;
  } catch {
    return false;
  }
}

/**
 * Phát hiện cấu hình địa chỉ máy chủ sai ngay từ đầu (trước khi gọi mạng). Trả về câu giải thích, hoặc null nếu địa chỉ có vẻ hợp lệ.
 * Ba lỗi hay gặp: quên đặt VITE_API_BASE (mặc định localhost), dùng http trên trang https, và dán nhầm địa chỉ của chính trang web.
 */
export function apiConfigProblem(): string | null {
  if (typeof window === 'undefined') return null;
  const here = window.location.hostname;
  const isLocalPage = here === 'localhost' || here === '127.0.0.1';
  if (!isLocalPage && /^https?:\/\/(localhost|127\.)/i.test(API_BASE)) {
    return 'Trang web đang trỏ tới localhost: biến VITE_API_BASE chưa được đặt trên Vercel, hoặc đã đặt nhưng chưa Redeploy (bỏ chọn "Use existing Build Cache").';
  }
  if (window.location.protocol === 'https:' && API_BASE.startsWith('http://') && !/^http:\/\/(localhost|127\.)/i.test(API_BASE)) {
    return `VITE_API_BASE đang là địa chỉ http (${API_BASE}). Trang https bị trình duyệt chặn khi gọi http: hãy dùng https://...`;
  }
  try {
    if (new URL(API_BASE).origin === window.location.origin) {
      return 'VITE_API_BASE đang là địa chỉ của chính trang web (Vercel). Phải là địa chỉ máy chủ API (Render), ví dụ https://ten-dich-vu.onrender.com.';
    }
  } catch {
    return `VITE_API_BASE không phải địa chỉ hợp lệ: "${API_BASE}".`;
  }
  return null;
}

export async function wakeServerWithRetry(onAttempt?: (attempt: number) => void, maxAttempts = 6): Promise<boolean> {
  if (apiConfigProblem()) return false;      // cấu hình sai thì thử lại cũng vô ích
  for (let i = 1; i <= maxAttempts; i++) {
    onAttempt?.(i);
    if (await wakeServer()) return true;
    if (i < maxAttempts) {
      await new Promise((r) => setTimeout(r, Math.min(5000, i * 1500)));
    }
  }
  return false;
}
