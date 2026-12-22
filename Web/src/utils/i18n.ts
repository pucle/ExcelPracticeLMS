import { lsGet, lsSet } from './storage';

export type Lang = 'vi' | 'en';
export type SubjectId = 'neutral' | 'excel' | 'word' | 'powerpoint';

export function getStoredLang(): Lang {
  if (typeof window === 'undefined') return 'vi';
  return lsGet('mp_lang', 'ep_lang') === 'en' ? 'en' : 'vi';
}

export function setStoredLang(lang: Lang) {
  if (typeof window !== 'undefined') lsSet('mp_lang', lang);
}

export const SUBJECT_META: Record<
  SubjectId,
  {
    code: string;
    short: string;
    nameVi: string;
    nameEn: string;
    color: string;
    path: string;
    descVi: string;
    descEn: string;
  }
> = {
  neutral: {
    code: 'MOS',
    short: 'M',
    nameVi: 'Tổng quan 3 môn',
    nameEn: 'All MOS Subjects',
    color: '#0F6CBD',
    path: '/',
    descVi: 'Nền tảng luyện thi chứng chỉ Microsoft Office Specialist.',
    descEn: 'Unified Microsoft Office Specialist practice platform.',
  },
  excel: {
    code: 'MO-210',
    short: 'X',
    nameVi: 'Excel (MO-210)',
    nameEn: 'Excel (MO-210)',
    color: '#107C41',
    path: '/excel',
    descVi: 'Công thức, bảng dữ liệu, biểu đồ, Sparklines, định dạng có điều kiện & Power Query.',
    descEn: 'Formulas, tables, charts, Sparklines, conditional formatting & data import.',
  },
  word: {
    code: 'MO-110',
    short: 'W',
    nameVi: 'Word (MO-110)',
    nameEn: 'Word (MO-110)',
    color: '#185ABD',
    path: '/word',
    descVi: 'Định dạng văn bản, Style, Section, mục lục tự động, chú thích & Track Changes.',
    descEn: 'Document layout, styles, sections, tables of contents, references & track changes.',
  },
  powerpoint: {
    code: 'MO-310',
    short: 'P',
    nameVi: 'PowerPoint (MO-310)',
    nameEn: 'PowerPoint (MO-310)',
    color: '#C43E1C',
    path: '/powerpoint',
    descVi: 'Slide Master, Layout, SmartArt, chuyển cảnh (Transition), Animation & thuyết trình.',
    descEn: 'Slide masters, layouts, SmartArt, transitions, animations & presentation setup.',
  },
};
