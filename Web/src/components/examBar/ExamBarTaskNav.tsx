import React from 'react';
import { BarLayout, ExamMode, SharedExamTask, TaskGradeBadge } from './types';

interface ExamBarTaskNavProps {
  layout: BarLayout;
  mode: ExamMode;
  tasks: SharedExamTask[];
  /** 0 = Tổng quan, 1..N = Câu 1..N */
  activeTab: number;
  doneMap: Record<string, boolean>;
  flagMap: Record<string, boolean>;
  gradeMap: Record<string, TaskGradeBadge>;
  onSelectTab: (tabIndex: number) => void;
}

export function ExamBarTaskNav({
  layout,
  mode,
  tasks,
  activeTab,
  doneMap,
  flagMap,
  gradeMap,
  onSelectTab,
}: ExamBarTaskNavProps) {
  if (layout === 'bottom') {
    return (
      <nav className="mp-tabs-row" aria-label="Danh sách câu hỏi">
        <button
          type="button"
          className={`mp-tab ${activeTab === 0 ? 'active' : ''}`}
          onClick={() => onSelectTab(0)}
        >
          Tổng quan
        </button>
        {tasks.map((t, idx) => {
          const tabNum = idx + 1;
          const isDone = !!doneMap[t.id];
          const isFlag = !!flagMap[t.id];
          const grade = mode === 'training' ? gradeMap[t.id] : undefined;
          return (
            <button
              key={t.id}
              type="button"
              className={`mp-tab ${activeTab === tabNum ? 'active' : ''} ${grade ? (grade.passed ? 'ok' : 'err') : ''}`}
              onClick={() => onSelectTab(tabNum)}
            >
              {isDone && <span className="mp-mark ok" aria-label="Hoàn thành">✓</span>}
              {isFlag && <span className="mp-mark warn" aria-label="Đánh dấu">⚑</span>}
              <span>Câu {tabNum}</span>
            </button>
          );
        })}
      </nav>
    );
  }

  // Narrow right-pane layout (320-420px): compact numbered tile strip + dropdown selector
  return (
    <nav className="mp-right-nav" aria-label="Tiến độ câu hỏi">
      <div className="mp-tile-strip">
        <button
          type="button"
          className={`mp-tile overview ${activeTab === 0 ? 'active' : ''}`}
          title="Tổng quan project"
          onClick={() => onSelectTab(0)}
        >
          TQ
        </button>
        {tasks.map((t, idx) => {
          const tabNum = idx + 1;
          const isDone = !!doneMap[t.id];
          const isFlag = !!flagMap[t.id];
          const grade = mode === 'training' ? gradeMap[t.id] : undefined;
          const cls = [
            'mp-tile',
            activeTab === tabNum ? 'active' : '',
            grade ? (grade.passed ? 'ok' : 'err') : isDone ? 'done' : '',
            isFlag ? 'flagged' : '',
          ]
            .filter(Boolean)
            .join(' ');
          return (
            <button
              key={t.id}
              type="button"
              className={cls}
              title={`Câu ${tabNum}${isDone ? ' · Hoàn thành' : ''}${isFlag ? ' · Đánh dấu' : ''}`}
              onClick={() => onSelectTab(tabNum)}
            >
              {tabNum}
              {isFlag && <i className="mp-tile-dot" aria-hidden="true" />}
            </button>
          );
        })}
      </div>
      <select
        className="mp-right-select"
        aria-label="Chọn nhanh câu hỏi"
        value={activeTab}
        onChange={(e) => onSelectTab(Number(e.target.value))}
      >
        <option value={0}>Tổng quan project ({tasks.length} câu)</option>
        {tasks.map((t, idx) => (
          <option key={t.id} value={idx + 1}>
            Câu {idx + 1}/{tasks.length}
            {doneMap[t.id] ? ' ✓' : ''}
            {flagMap[t.id] ? ' ⚑' : ''}
          </option>
        ))}
      </select>
    </nav>
  );
}
