/**
 * Browser storage migration (ExcelPractice `ep_*` -> MosPractice `mp_*`).
 * Ensures active user sessions, theme, font scale, language, sound, and live rooms
 * continue seamlessly without forcing re-login.
 */

const LS_MAP: [string, string][] = [
  ['ep_lms_token', 'mp_lms_token'],
  ['ep_lms_user', 'mp_lms_user'],
  ['ep_theme', 'mp_theme'],
  ['ep_font', 'mp_font'],
  ['ep_lang', 'mp_lang'],
  ['ep_sound', 'mp_sound'],
];

const SS_MAP: [string, string][] = [
  ['ep_host_selected_set', 'mp_host_selected_set'],
  ['ep_host_room_id', 'mp_host_room_id'],
  ['ep_host_token', 'mp_host_token'],
  ['ep_play_room_id', 'mp_play_room_id'],
  ['ep_play_token', 'mp_play_token'],
  ['ep_play_id', 'mp_play_id'],
];

let _migrated = false;

export function migrateLegacyStorage(): void {
  if (_migrated || typeof window === 'undefined') return;
  _migrated = true;
  try {
    for (const [oldK, newK] of LS_MAP) {
      if (localStorage.getItem(newK) === null) {
        const val = localStorage.getItem(oldK);
        if (val !== null) localStorage.setItem(newK, val);
      }
    }
    for (const [oldK, newK] of SS_MAP) {
      if (sessionStorage.getItem(newK) === null) {
        const val = sessionStorage.getItem(oldK);
        if (val !== null) sessionStorage.setItem(newK, val);
      }
    }
  } catch {
    // Ignore restricted storage environments
  }
}

export function lsGet(newKey: string, legacyKey?: string): string | null {
  migrateLegacyStorage();
  try {
    const v = localStorage.getItem(newKey);
    if (v !== null) return v;
    return legacyKey ? localStorage.getItem(legacyKey) : null;
  } catch {
    return null;
  }
}

export function lsSet(newKey: string, value: string): void {
  try {
    localStorage.setItem(newKey, value);
  } catch {
    // ignore
  }
}

export function lsDel(newKey: string, legacyKey?: string): void {
  try {
    localStorage.removeItem(newKey);
    if (legacyKey) localStorage.removeItem(legacyKey);
  } catch {
    // ignore
  }
}

export function ssGet(newKey: string, legacyKey?: string): string | null {
  migrateLegacyStorage();
  try {
    const v = sessionStorage.getItem(newKey);
    if (v !== null) return v;
    return legacyKey ? sessionStorage.getItem(legacyKey) : null;
  } catch {
    return null;
  }
}

export function ssSet(newKey: string, value: string): void {
  try {
    sessionStorage.setItem(newKey, value);
  } catch {
    // ignore
  }
}

export function ssDel(newKey: string, legacyKey?: string): void {
  try {
    sessionStorage.removeItem(newKey);
    if (legacyKey) sessionStorage.removeItem(legacyKey);
  } catch {
    // ignore
  }
}
