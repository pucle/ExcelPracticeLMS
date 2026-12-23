import React from 'react';
import { OFFICE_SUBJECTS, OfficeHostApp } from '../../utils/officeHost';

export interface SharedExamTask {
  id: string;
  text: string;
  objective?: string;
  hint?: string;
  solution?: string;
}

export interface SharedExamItem {
  id: string;
  title: string;
  app: OfficeHostApp;
  durationMinutes: number;
  taskCount: number;
  overview?: string;
  attachments?: { name: string; url?: string }[];
  tasks: SharedExamTask[];
}

export type ExamMode = 'training' | 'testing';
export type BarLayout = 'bottom' | 'right';

export interface TaskGradeBadge {
  passed: boolean;
  earned: number;
  max: number;
  message: string;
}

export function formatClock(sec: number): string {
  const s = Math.max(0, Math.floor(sec));
  const m = String(Math.floor(s / 60)).padStart(2, '0');
  const r = String(s % 60).padStart(2, '0');
  return `${m}:${r}`;
}

export function getSubjectMeta(app: OfficeHostApp) {
  return OFFICE_SUBJECTS[app];
}
