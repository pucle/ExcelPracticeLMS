import React, { useState } from 'react';
import { BarLayout, ExamMode, formatClock, getSubjectMeta } from './types';
import { OfficeHostApp } from '../../utils/officeHost';

interface ExamBarHeaderProps {
  subject: OfficeHostApp;
  layout: BarLayout;
  projectIndex: number;
  projectTotal: number;
  mode: ExamMode;
  /** Testing: remaining seconds; Training: elapsed seconds (never countdown) */
  clockSeconds: number;
  fontScale: number;
  paneTheme: 'light' | 'dark';
  hasActiveExam: boolean;
  onFontScaleChange: (delta: number | 'reset') => void;
  onResetProject: () => void;
  onSubmitProject: () => void;
  onChangeExam: () => void;
  onToggleTheme: () => void;
  onOpenHelp: () => void;
}

export function ExamBarHeader(props: ExamBarHeaderProps) {
  const [menuOpen, setMenuOpen] = useState(false);
  const meta = getSubjectMeta(props.subject);
  const shortApp = meta.name.replace('Microsoft ', '').toUpperCase();

  return (
    <header className={`mp-bar-head layout-${props.layout}`}>
      <div className="mp-bar-head-left">
        <span className="mp-bar-subj" title={`${meta.name} (${meta.examCode})`}>
          {shortApp} · {meta.examCode}
        </span>
        {props.hasActiveExam && (
          <>
            <span className="mp-bar-sep" aria-hidden="true">|</span>
            <span className="mp-bar-proj">Dự án {props.projectIndex + 1}/{props.projectTotal}</span>
            <span className="mp-bar-mode" title="Chế độ được khóa suốt bài thi">
              {props.mode === 'testing' ? 'Testing' : 'Training'}
            </span>
            <span
              className="mp-bar-clock"
              aria-label={props.mode === 'testing' ? 'Thời gian còn lại' : 'Thời gian đã dùng'}
              title={props.mode === 'testing' ? 'Đếm ngược (Testing Mode)' : 'Thời gian đã dùng (Training không giới hạn)'}
            >
              {formatClock(props.clockSeconds)}
            </span>
          </>
        )}
        {props.hasActiveExam && props.layout === 'bottom' && (
          <div className="mp-bar-font-group" role="group" aria-label="Cỡ chữ">
            <button type="button" className="mp-hbtn" onClick={() => props.onFontScaleChange(-1)} title="Thu nhỏ chữ">A-</button>
            <button type="button" className="mp-hbtn" onClick={() => props.onFontScaleChange('reset')} title="Cỡ chữ mặc định">A</button>
            <button type="button" className="mp-hbtn" onClick={() => props.onFontScaleChange(1)} title="Phóng to chữ">A+</button>
          </div>
        )}
      </div>

      <div className="mp-bar-head-right">
        {props.hasActiveExam && props.layout === 'bottom' && (
          <>
            <button type="button" className="mp-hbtn" onClick={props.onResetProject}>
              Làm lại project
            </button>
            <button type="button" className="mp-hbtn primary" onClick={props.onSubmitProject}>
              Nộp project
            </button>
          </>
        )}
        <div className="mp-menu-wrap">
          <button
            type="button"
            className="mp-hbtn"
            aria-haspopup="menu"
            aria-expanded={menuOpen}
            aria-label="Menu khác"
            title="Đổi đề, Sáng/Tối, Cách dùng"
            onClick={() => setMenuOpen((o) => !o)}
          >
            ⋯
          </button>
          {menuOpen && (
            <div className="mp-dropdown" role="menu" onMouseLeave={() => setMenuOpen(false)}>
              {props.hasActiveExam && (
                <>
                  <button type="button" role="menuitem" onClick={() => { setMenuOpen(false); props.onChangeExam(); }}>
                    Đổi đề thi...
                  </button>
                  {props.layout === 'right' && (
                    <>
                      <button type="button" role="menuitem" onClick={() => { setMenuOpen(false); props.onResetProject(); }}>
                        Làm lại project
                      </button>
                      <button type="button" role="menuitem" onClick={() => { setMenuOpen(false); props.onSubmitProject(); }}>
                        Nộp project
                      </button>
                      <button type="button" role="menuitem" onClick={() => props.onFontScaleChange(1)}>
                        Tăng cỡ chữ ({Math.round(props.fontScale * 100)}%)
                      </button>
                      <button type="button" role="menuitem" onClick={() => props.onFontScaleChange(-1)}>
                        Giảm cỡ chữ
                      </button>
                    </>
                  )}
                </>
              )}
              <button type="button" role="menuitem" onClick={() => { setMenuOpen(false); props.onToggleTheme(); }}>
                Giao diện: {props.paneTheme === 'dark' ? 'Chuyển sang Sáng' : 'Chuyển sang Tối'}
              </button>
              <button type="button" role="menuitem" onClick={() => { setMenuOpen(false); props.onOpenHelp(); }}>
                Cách dùng & Giới hạn nền tảng
              </button>
            </div>
          )}
        </div>
      </div>
    </header>
  );
}
