import React, { useState } from 'react';
import { Lang, SUBJECT_META, SubjectId } from '../utils/i18n';
import { useDismiss } from './ui/ui';

const ORDER: SubjectId[] = ['neutral', 'excel', 'word', 'powerpoint'];

export function SubjectSwitcher({
  subject,
  lang,
  onSelect,
}: {
  subject: SubjectId;
  lang: Lang;
  onSelect: (s: SubjectId) => void;
}) {
  const [open, setOpen] = useState(false);
  const ref = useDismiss(open, () => setOpen(false));
  const cur = SUBJECT_META[subject];

  return (
    <div className="app-launcher" ref={ref}>
      <button
        type="button"
        className="launcher-btn"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-label={lang === 'vi' ? 'Chuyển môn MOS' : 'Switch MOS subject'}
        onClick={() => setOpen(!open)}
      >
        <span className="launcher-dot" style={{ background: cur.color }} />
        <span>{subject === 'neutral' ? (lang === 'vi' ? '3 môn MOS' : 'All MOS') : cur.code}</span>
        <span style={{ opacity: 0.65, fontSize: 11 }}>▾</span>
      </button>

      {open && (
        <div className="launcher-pop" role="menu" aria-label={lang === 'vi' ? 'Bộ chuyển môn Office' : 'Office app launcher'}>
          {ORDER.map((id) => {
            const m = SUBJECT_META[id];
            const active = id === subject;
            return (
              <button
                key={id}
                type="button"
                role="menuitem"
                className={`launcher-item ${active ? 'active' : ''}`}
                onClick={() => {
                  onSelect(id);
                  setOpen(false);
                }}
              >
                <span className="launcher-badge" style={{ background: m.color }}>{m.short}</span>
                <span>
                  <b style={{ display: 'block', fontSize: '0.88rem' }}>{lang === 'vi' ? m.nameVi : m.nameEn}</b>
                  <small style={{ color: 'var(--muted)', fontSize: '0.74rem' }}>{m.code}</small>
                </span>
              </button>
            );
          })}
        </div>
      )}
    </div>
  );
}
