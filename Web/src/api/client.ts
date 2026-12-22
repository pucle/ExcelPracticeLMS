import { lsDel, lsGet, lsSet } from '../utils/storage';

const RAW_API_BASE = (import.meta.env.VITE_API_BASE ?? 'http://localhost:8000').trim().replace(/\/+$/, '');
export const API_BASE = RAW_API_BASE;
export const WS_ORIGIN = (import.meta.env.VITE_WS_BASE ?? RAW_API_BASE).trim().replace(/\/+$/, '');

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
  return lsGet('mp_lms_token', 'ep_lms_token') || '';
}

export function setStoredAuth(token: string, user: UserInfo | null) {
  invalidateApiCache();
  if (token && user) {
    lsSet('mp_lms_token', token);
    lsSet('mp_lms_user', JSON.stringify(user));
  } else {
    lsDel('mp_lms_token', 'ep_lms_token');
    lsDel('mp_lms_user', 'ep_lms_user');
  }
}

export function getStoredUser(): UserInfo | null {
  try {
    const raw = lsGet('mp_lms_user', 'ep_lms_user');
    return raw ? JSON.parse(raw) : null;
  } catch {
    return null;
  }
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms));

/** Trả thông báo lỗi tiếng Việt dễ hiểu, tuyệt đối không để lộ địa chỉ máy chủ hay chi tiết kỹ thuật. */
function explainNetworkError(): string {
  return 'Không thể kết nối tới máy chủ. Vui lòng kiểm tra đường truyền mạng hoặc đợi vài giây rồi thử lại.';
}

/** Làm sạch nội dung lỗi từ server/proxy (tránh hiện trang HTML 502/503 của Render hay stack trace). */
function sanitizeErrorText(raw: unknown, status: number): string {
  if (typeof raw === 'object' && raw !== null && 'detail' in raw) {
    const d = (raw as any).detail;
    if (typeof d === 'string' && d.trim()) return sanitizeErrorText(d, status);
  }
  if (typeof raw === 'string') {
    const t = raw.trim();
    if (/^not found$/i.test(t)) {
      return 'Tính năng này đang được cập nhật trên máy chủ. Vui lòng đợi máy chủ hoàn tất khởi động lại (2–4 phút) rồi bấm Thử lại.';
    }
    const looksTechnical =
      !t ||
      t.length > 260 ||
      /<(!doctype|html|head|body)/i.test(t) ||
      /traceback|exception|stack|onrender\.com|vercel\.app|http:\/\/|https:\/\//i.test(t);
    if (!looksTechnical) return t;
  }
  if (status === 401) return 'Phiên đăng nhập đã hết hạn hoặc không hợp lệ. Vui lòng đăng nhập lại.';
  if (status === 403) return 'Bạn không có quyền thực hiện thao tác này.';
  if (status === 404) return 'Không tìm thấy dữ liệu yêu cầu.';
  if (status === 429) return 'Bạn thao tác quá nhanh. Vui lòng đợi một lát rồi thử lại.';
  if (status >= 500) return 'Máy chủ đang bận hoặc đang khởi động lại. Vui lòng thử lại sau giây lát.';
  return 'Đã xảy ra lỗi khi xử lý yêu cầu. Vui lòng thử lại.';
}

// Chỉ tự thử lại các lệnh an toàn: đọc dữ liệu, và vài lệnh đăng nhập/vào phòng (nếu lặp lại cũng không gây hại).
const RETRY_POST_PATHS = ['/api/lms/auth/login', '/api/live/rooms/join'];

// Lightweight in-memory GET cache (20s TTL) + in-flight deduplication to avoid redundant Render round-trips on tab switches.
const GET_CACHE_TTL_MS = 20_000;
const getCache = new Map<string, { ts: number; data: any }>();
const inflightGets = new Map<string, Promise<any>>();

export function invalidateApiCache() {
  getCache.clear();
}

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
  const cacheable = method === 'GET' && init.cache !== 'no-store' && !path.startsWith('/healthz');
  const cacheKey = `${token || ''}|${path}`;

  if (method !== 'GET' && method !== 'HEAD') {
    getCache.clear();
  } else if (cacheable) {
    const hit = getCache.get(cacheKey);
    if (hit && Date.now() - hit.ts < GET_CACHE_TTL_MS) {
      return hit.data as T;
    }
    const existing = inflightGets.get(cacheKey);
    if (existing) return existing as Promise<T>;
  }

  const canRetry = method === 'GET' || method === 'HEAD' || RETRY_POST_PATHS.some((p) => path.startsWith(p));
  const maxTries = canRetry ? 4 : 1;
  const waits = [1500, 3000, 6000];

  const exec = (async (): Promise<T> => {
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
      throw new Error(sanitizeErrorText(data, res.status));
    }
    if (cacheable) {
      if (getCache.size > 80) getCache.clear();
      getCache.set(cacheKey, { ts: Date.now(), data });
    }
    return data as T;
  })();

  if (cacheable) {
    inflightGets.set(cacheKey, exec);
    exec.finally(() => inflightGets.delete(cacheKey));
  }
  return exec;
}

export async function wakeServer(): Promise<boolean> {
  try {
    const res = await fetch(`${API_BASE}/healthz`, { cache: 'no-store' });
    return res.ok;
  } catch {
    return false;
  }
}

/**
 * Kiểm tra cấu hình kết nối phía client. Trả thông báo thân thiện (không lộ URL/env) hoặc null nếu hợp lệ.
 */
export function apiConfigProblem(): string | null {
  if (typeof window === 'undefined') return null;
  if (!API_BASE) return null; // Cho phép dùng proxy cùng origin (/api/*)
  const here = window.location.hostname;
  const isLocalPage = here === 'localhost' || here === '127.0.0.1';
  if (!isLocalPage && /^https?:\/\/(localhost|127\.)/i.test(API_BASE)) {
    return 'Hệ thống chưa sẵn sàng kết nối. Vui lòng liên hệ giáo viên hoặc quản trị viên.';
  }
  if (window.location.protocol === 'https:' && API_BASE.startsWith('http://') && !/^http:\/\/(localhost|127\.)/i.test(API_BASE)) {
    return 'Kết nối bảo mật chưa được thiết lập đúng. Vui lòng liên hệ quản trị viên.';
  }
  try {
    new URL(API_BASE);
  } catch {
    return 'Cấu hình kết nối không hợp lệ. Vui lòng liên hệ quản trị viên.';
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
