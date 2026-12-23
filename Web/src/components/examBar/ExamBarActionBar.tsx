import React from 'react';
import { BarLayout, ExamMode, TaskGradeBadge } from './types';

interface ExamBarActionBarProps {
  layout: BarLayout;
  mode: ExamMode;
  canPrev: boolean;
  canNext: boolean;
  isTaskTab: boolean;
  isFlagged: boolean;
  isDone: boolean;
  grading: boolean;
  inlineGrade?: TaskGradeBadge | null;
  onPrev: () => void;
  onNext: () => void;
  onToggleFlag: () => void;
  onToggleDone: () => void;
  onCheckTask: () => void;
  onOpenOverview: () => void;
}

export function ExamBarActionBar(props: ExamBarActionBarProps) {
  return (
    <footer className={`mp-action-bar layout-${props.layout}`}>
      <div className="mp-action-left">
        <button type="button" className="mp-abtn" disabled={!props.canPrev} onClick={props.onPrev} title="Câu trước (Alt+←)">
          ← {props.layout === 'bottom' ? 'Câu trước' : 'Trước'}
        </button>
      </div>

      <div className="mp-action-center">
        <button
          type="button"
          className={`mp-abtn ${props.isFlagged ? 'active-warn' : ''}`}
          disabled={!props.isTaskTab}
          onClick={props.onToggleFlag}
          title="Đánh dấu xem lại (Alt+F)"
        >
          ⚑ {props.layout === 'bottom' ? (props.isFlagged ? 'Bỏ đánh dấu' : 'Đánh dấu xem lại') : 'Đánh dấu'}
        </button>
        <button
          type="button"
          className={`mp-abtn ${props.isDone ? 'active-ok' : ''}`}
          disabled={!props.isTaskTab}
          onClick={props.onToggleDone}
          title="Đánh dấu hoàn thành (Alt+D)"
        >
          ✓ {props.layout === 'bottom' ? (props.isDone ? 'Bỏ hoàn thành' : 'Đánh dấu hoàn thành') : 'Xong'}
        </button>
        {props.mode === 'training' && (
          <button
            type="button"
            className="mp-abtn primary"
            disabled={!props.isTaskTab || props.grading}
            onClick={props.onCheckTask}
          >
            {props.grading ? 'Đang chấm...' : props.layout === 'bottom' ? 'Kiểm tra câu này' : 'Kiểm tra'}
          </button>
        )}
        {props.layout === 'right' && (
          <button type="button" className="mp-abtn" onClick={props.onOpenOverview}>
            Tổng quan
          </button>
        )}
        {props.mode === 'training' && props.inlineGrade && (
          <span className={`mp-inline-badge ${props.inlineGrade.passed ? 'ok' : 'err'}`} role="status">
            {props.inlineGrade.passed ? '✓ Đạt' : '✗ Chưa đạt'} ({props.inlineGrade.earned}/{props.inlineGrade.max})
          </span>
        )}
      </div>

      <div className="mp-action-right">
        <button type="button" className="mp-abtn" disabled={!props.canNext} onClick={props.onNext} title="Câu sau (Alt+→)">
          {props.layout === 'bottom' ? 'Câu sau' : 'Sau'} →
        </button>
      </div>
    </footer>
  );
}
