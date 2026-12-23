/**
 * Phase 1: Office.js Host Detection, Subject-Mismatch Guard, Office Theme Sync & Compressed OOXML Snapshot.
 * Works inside real Office.js (Windows, macOS, Office on the web) and degrades cleanly in browser preview (?host=excel|word|powerpoint).
 */

export type OfficeHostApp = 'excel' | 'word' | 'powerpoint';

export interface SubjectMetaInfo {
  app: OfficeHostApp;
  name: string;
  examCode: string;
  accent: string;
  accentDark: string;
  docNoun: string;
  badgeText: string;
  openAppHint: string;
}

export const OFFICE_SUBJECTS: Record<OfficeHostApp, SubjectMetaInfo> = {
  excel: {
    app: 'excel',
    name: 'Microsoft Excel',
    examCode: 'MO-210',
    accent: '#107C41',
    accentDark: '#2EA063',
    docNoun: 'Bảng tính (.xlsx)',
    badgeText: 'XL',
    openAppHint: 'Hãy mở Microsoft Excel (Desktop hoặc Excel trên web) và bật MosPractice Add-in để làm đề này.',
  },
  word: {
    app: 'word',
    name: 'Microsoft Word',
    examCode: 'MO-110',
    accent: '#185ABD',
    accentDark: '#5B9BF3',
    docNoun: 'Tài liệu (.docx)',
    badgeText: 'WD',
    openAppHint: 'Hãy mở Microsoft Word (Desktop hoặc Word trên web) và bật MosPractice Add-in để làm đề này.',
  },
  powerpoint: {
    app: 'powerpoint',
    name: 'Microsoft PowerPoint',
    examCode: 'MO-310',
    accent: '#C43E1C',
    accentDark: '#F0714F',
    docNoun: 'Bài trình chiếu (.pptx)',
    badgeText: 'PP',
    openAppHint: 'Hãy mở Microsoft PowerPoint (Desktop hoặc PowerPoint trên web) và bật MosPractice Add-in để làm đề này.',
  },
};

export function normalizeExamApp(rawApp?: string, fallbackText?: string): OfficeHostApp {
  const a = (rawApp || '').trim().toLowerCase();
  if (a === 'word' || a === 'docx' || a === 'mo-110' || a === 'mo110') return 'word';
  if (a === 'powerpoint' || a === 'ppt' || a === 'pptx' || a === 'mo-310' || a === 'mo310') return 'powerpoint';
  if (a === 'excel' || a === 'xlsx' || a === 'mo-210' || a === 'mo210') return 'excel';
  const t = (fallbackText || '').toLowerCase();
  if (t.includes('word') || t.includes('mo-110') || t.includes('mo110')) return 'word';
  if (t.includes('powerpoint') || t.includes('pptx') || t.includes('mo-310') || t.includes('mo310')) return 'powerpoint';
  return 'excel';
}

export function detectOfficeHost(search = typeof window !== 'undefined' ? window.location.search : ''): {
  host: OfficeHostApp;
  inOffice: boolean;
} {
  const g = typeof window !== 'undefined' ? (window as any).Office : undefined;
  const hostVal = g?.context?.host;
  if (hostVal) {
    const s = String(hostVal).toLowerCase();
    if (s.includes('word')) return { host: 'word', inOffice: true };
    if (s.includes('powerpoint')) return { host: 'powerpoint', inOffice: true };
    if (s.includes('excel')) return { host: 'excel', inOffice: true };
  }
  const qHost = new URLSearchParams(search).get('host');
  if (qHost) {
    return { host: normalizeExamApp(qHost), inOffice: false };
  }
  return { host: 'excel', inOffice: false };
}

function hexLuminance(hex?: string): number | null {
  if (!hex) return null;
  const clean = hex.replace('#', '').trim();
  if (clean.length !== 6) return null;
  const r = parseInt(clean.slice(0, 2), 16);
  const g = parseInt(clean.slice(2, 4), 16);
  const b = parseInt(clean.slice(4, 6), 16);
  if (Number.isNaN(r) || Number.isNaN(g) || Number.isNaN(b)) return null;
  return (0.299 * r + 0.587 * g + 0.114 * b) / 255;
}

export function detectOfficeTheme(): 'light' | 'dark' {
  const g = typeof window !== 'undefined' ? (window as any).Office : undefined;
  const bg = g?.context?.officeTheme?.bodyBackgroundColor;
  const lum = hexLuminance(bg);
  if (lum !== null) return lum < 0.45 ? 'dark' : 'light';
  if (typeof window !== 'undefined' && window.matchMedia?.('(prefers-color-scheme: dark)').matches) {
    return 'dark';
  }
  return 'light';
}

export function checkHostExamMatch(
  host: OfficeHostApp,
  examApp: OfficeHostApp,
): { allowed: boolean; reason?: string; openHint?: string } {
  if (host === examApp) return { allowed: true };
  const curMeta = OFFICE_SUBJECTS[host];
  const reqMeta = OFFICE_SUBJECTS[examApp];
  return {
    allowed: false,
    reason: `Bạn đang mở add-in trong ${curMeta.name}, nhưng đề này thuộc môn ${reqMeta.name} (${reqMeta.examCode}).`,
    openHint: reqMeta.openAppHint,
  };
}

/**
 * Retrieve the active Office document (.xlsx / .docx / .pptx) as a Blob via Office.js getFileAsync.
 * Always closes the file handle in finally to respect Microsoft's 2-document memory limit.
 */
export async function captureOfficeDocumentBlob(): Promise<Blob> {
  const Office = (window as any).Office;
  if (!Office?.context?.document?.getFileAsync) {
    throw new Error('Không tìm thấy ngữ cảnh Office.js để chụp file tài liệu hiện tại.');
  }
  const file: any = await new Promise((resolve, reject) => {
    Office.context.document.getFileAsync(
      Office.FileType.Compressed,
      { sliceSize: 65536 }, // 64 KB safe across Windows, macOS, Web & iPad
      (res: any) => {
        if (res.status === Office.AsyncResultStatus.Succeeded) resolve(res.value);
        else reject(new Error(res.error?.message || 'Không thể đọc file từ Office.'));
      },
    );
  });

  try {
    const slices: Uint8Array[] = [];
    for (let i = 0; i < file.sliceCount; i++) {
      const slice: any = await new Promise((resolve, reject) => {
        file.getSliceAsync(i, (sr: any) => {
          if (sr.status === Office.AsyncResultStatus.Succeeded) resolve(sr.value);
          else reject(new Error(sr.error?.message || `Lỗi đọc phần ${i + 1} của file.`));
        });
      });
      slices.push(new Uint8Array(slice.data));
    }
    return new Blob(slices as BlobPart[], { type: 'application/octet-stream' });
  } finally {
    try {
      file.closeAsync();
    } catch {}
  }
}
