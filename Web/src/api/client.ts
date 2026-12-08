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

export async function apiFetch<T = any>(path: string, init: RequestInit = {}): Promise<T> {
  const token = getStoredToken();
  const headers = new Headers(init.headers || {});
  if (token && !headers.has('Authorization')) {
    headers.set('Authorization', `Bearer ${token}`);
  }
  if (init.body && !(init.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const res = await fetch(`${API_BASE}${path}`, { ...init, headers });
  const text = await res.text();
  let data: any = null;
  try {
    data = text ? JSON.parse(text) : null;
  } catch {
    data = text;
  }
  if (!res.ok) {
    const detail = typeof data === 'object' && data?.detail ? data.detail : typeof data === 'string' ? data : `HTTP ${res.status}`;
    throw new Error(detail);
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

export async function wakeServerWithRetry(onAttempt?: (attempt: number) => void, maxAttempts = 6): Promise<boolean> {
  for (let i = 1; i <= maxAttempts; i++) {
    onAttempt?.(i);
    if (await wakeServer()) return true;
    if (i < maxAttempts) {
      await new Promise((r) => setTimeout(r, Math.min(5000, i * 1500)));
    }
  }
  return false;
}
