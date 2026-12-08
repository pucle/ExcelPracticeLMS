import React, { useState } from 'react';

export const AVATAR_CHARACTERS = [
  { id: 'owl', label: 'Cú thông thái', unlockHint: 'Mặc định' },
  { id: 'fox', label: 'Cáo nhanh nhẹn', unlockHint: 'Mặc định' },
  { id: 'cat', label: 'Mèo tinh anh', unlockHint: 'Mặc định' },
  { id: 'panda', label: 'Gấu trúc', unlockHint: 'Mặc định' },
  { id: 'rocket', label: 'Tên lửa', unlockHint: '1.000 điểm' },
  { id: 'star', label: 'Ngôi sao', unlockHint: '2.500 điểm' },
];

export const AVATAR_ACCESSORIES = [
  { id: 'none', label: 'Không', unlockHint: 'Mặc định' },
  { id: 'glasses', label: 'Kính tri thức', unlockHint: 'Mặc định' },
  { id: 'hat', label: 'Mũ cử nhân', unlockHint: '1 trận' },
  { id: 'headphone', label: 'Tai nghe Pro', unlockHint: '2.000 điểm' },
  { id: 'cape', label: 'Áo choàng', unlockHint: 'Streak 3' },
  { id: 'crown', label: 'Vương miện', unlockHint: 'Hạng 1' },
];

export const AVATAR_EXPRESSIONS = [
  { id: 'happy', label: 'Tươi vui', unlockHint: 'Mặc định' },
  { id: 'focus', label: 'Tập trung', unlockHint: 'Mặc định' },
  { id: 'cool', label: 'Tự tin', unlockHint: '2 trận' },
  { id: 'star_eyes', label: 'Mắt sao', unlockHint: 'Streak 5' },
];

export const AVATAR_COLORS = [
  '#46178f',
  '#1368ce',
  '#26890c',
  '#d89e00',
  '#e21b3c',
  '#0d9488',
  '#db2777',
  '#334155',
];

export interface AvatarConfig {
  character: string;
  color: string;
  accessory?: string;
  expression?: string;
}

export function KahootShapeIcon({ index, size = 20 }: { index: number; size?: number }) {
  const s = index % 4;
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
      {s === 0 && <polygon points="12,3 22,20 2,20" />}
      {s === 1 && <polygon points="12,2 22,12 12,22 2,12" />}
      {s === 2 && <circle cx="12" cy="12" r="9" />}
      {s === 3 && <rect x="4" y="4" width="16" height="16" rx="2" />}
    </svg>
  );
}

/** Nhân vật Kahoot-style dựng bằng SVG nhiều lớp: nền, áo choàng, nhân vật, biểu cảm, phụ kiện. */
export function AvatarBadge({ avatar, size = 44 }: { avatar?: Partial<AvatarConfig>; size?: number }) {
  const ch = avatar?.character || 'owl';
  const acc = avatar?.accessory || 'none';
  const exp = avatar?.expression || 'happy';
  const bg = avatar?.color || '#46178f';

  return (
    <span
      className="kh-avatar-wrap"
      style={{ width: size, height: size, flexShrink: 0, display: 'inline-flex' }}
      aria-label={AVATAR_CHARACTERS.find((c) => c.id === ch)?.label || ch}
    >
      <svg width={size} height={size} viewBox="0 0 100 100" style={{ overflow: 'visible' }}>
        <defs>
          <clipPath id={`clip-${ch}-${size}`}>
            <circle cx="50" cy="52" r="44" />
          </clipPath>
        </defs>

        {/* Hero Cape behind circle */}
        {acc === 'cape' && (
          <path d="M16 56 L6 96 L94 96 L84 56 Z" fill="#e21b3c" stroke="#991b1b" strokeWidth="2.5" />
        )}

        {/* Background Disc */}
        <circle cx="50" cy="52" r="44" fill={bg} stroke="#ffffff" strokeWidth="4" />

        {/* Character Base */}
        <g clipPath={`url(#clip-${ch}-${size})`}>
          {ch === 'owl' && (
            <g>
              <path d="M22 30 L34 42 L24 48 Z" fill="#a78bfa" />
              <path d="M78 30 L66 42 L76 48 Z" fill="#a78bfa" />
              <ellipse cx="50" cy="64" rx="30" ry="30" fill="#c4b5fd" />
              <ellipse cx="50" cy="75" rx="18" ry="18" fill="#ede9fe" />
              <circle cx="38" cy="54" r="11" fill="#ffffff" />
              <circle cx="62" cy="54" r="11" fill="#ffffff" />
              <polygon points="50,59 45,66 55,66" fill="#f59e0b" />
            </g>
          )}
          {ch === 'fox' && (
            <g>
              <polygon points="22,22 42,40 24,52" fill="#ea580c" />
              <polygon points="78,22 58,40 76,52" fill="#ea580c" />
              <polygon points="26,28 38,40 27,46" fill="#fed7aa" />
              <polygon points="74,28 62,40 73,46" fill="#fed7aa" />
              <ellipse cx="50" cy="64" rx="30" ry="27" fill="#fb923c" />
              <path d="M22 64 Q36 58 50 76 Q64 58 78 64 Q70 90 50 92 Q30 90 22 64 Z" fill="#fff7ed" />
              <polygon points="50,67 45,62 55,62" fill="#1e293b" />
            </g>
          )}
          {ch === 'cat' && (
            <g>
              <polygon points="23,24 41,42 24,54" fill="#fbbf24" />
              <polygon points="77,24 59,42 76,54" fill="#fbbf24" />
              <polygon points="27,30 37,42 28,48" fill="#fda4af" />
              <polygon points="73,30 63,42 72,48" fill="#fda4af" />
              <ellipse cx="50" cy="63" rx="29" ry="26" fill="#fde68a" />
              <ellipse cx="50" cy="72" rx="14" ry="10" fill="#fef3c7" />
              <polygon points="50,64 46,60 54,60" fill="#f43f5e" />
              <line x1="20" y1="62" x2="33" y2="64" stroke="#92400e" strokeWidth="2" strokeLinecap="round" />
              <line x1="20" y1="68" x2="33" y2="68" stroke="#92400e" strokeWidth="2" strokeLinecap="round" />
              <line x1="80" y1="62" x2="67" y2="64" stroke="#92400e" strokeWidth="2" strokeLinecap="round" />
              <line x1="80" y1="68" x2="67" y2="68" stroke="#92400e" strokeWidth="2" strokeLinecap="round" />
            </g>
          )}
          {ch === 'panda' && (
            <g>
              <circle cx="27" cy="36" r="11" fill="#1e293b" />
              <circle cx="73" cy="36" r="11" fill="#1e293b" />
              <ellipse cx="50" cy="64" rx="31" ry="28" fill="#ffffff" />
              <ellipse cx="37" cy="54" rx="9" ry="11" transform="rotate(-15 37 54)" fill="#1e293b" />
              <ellipse cx="63" cy="54" rx="9" ry="11" transform="rotate(15 63 54)" fill="#1e293b" />
              <ellipse cx="50" cy="66" rx="5" ry="3.5" fill="#1e293b" />
            </g>
          )}
          {ch === 'rocket' && (
            <g>
              <path d="M22 72 L14 88 L34 80 Z" fill="#ef4444" />
              <path d="M78 72 L86 88 L66 80 Z" fill="#ef4444" />
              <ellipse cx="50" cy="60" rx="24" ry="32" fill="#f1f5f9" />
              <path d="M32 38 Q50 18 68 38 Z" fill="#ef4444" />
              <circle cx="50" cy="56" r="16" fill="#0ea5e9" stroke="#334155" strokeWidth="3" />
            </g>
          )}
          {ch === 'star' && (
            <g>
              <polygon
                points="50,18 59,41 84,43 65,59 71,84 50,70 29,84 35,59 16,43 41,41"
                fill="#facc15"
                stroke="#eab308"
                strokeWidth="3"
                strokeLinejoin="round"
              />
            </g>
          )}

          {/* Expressions */}
          {exp === 'star_eyes' ? (
            <g fill="#f43f5e">
              <polygon points="38,48 40,52 44,52 41,55 42,59 38,56 34,59 35,55 32,52 36,52" />
              <polygon points="62,48 64,52 68,52 65,55 66,59 62,56 58,59 59,55 56,52 60,52" />
            </g>
          ) : (
            <g>
              <circle cx="38" cy="54" r="4" fill={ch === 'panda' ? '#ffffff' : '#0f172a'} />
              <circle cx="62" cy="54" r="4" fill={ch === 'panda' ? '#ffffff' : '#0f172a'} />
              <circle cx="39.5" cy="52.5" r="1.4" fill={ch === 'panda' ? '#0f172a' : '#ffffff'} />
              <circle cx="63.5" cy="52.5" r="1.4" fill={ch === 'panda' ? '#0f172a' : '#ffffff'} />
              {exp === 'focus' && (
                <g stroke="#0f172a" strokeWidth="2.5" strokeLinecap="round">
                  <line x1="32" y1="45" x2="43" y2="48" />
                  <line x1="68" y1="45" x2="57" y2="48" />
                </g>
              )}
            </g>
          )}

          {/* Mouth */}
          {exp === 'focus' ? (
            <line x1="45" y1="71" x2="55" y2="71" stroke="#0f172a" strokeWidth="2.5" strokeLinecap="round" />
          ) : exp === 'cool' ? (
            <path d="M44 70 Q52 74 58 68" fill="none" stroke="#0f172a" strokeWidth="2.5" strokeLinecap="round" />
          ) : (
            <path d="M43 68 Q50 76 57 68" fill="none" stroke="#0f172a" strokeWidth="2.5" strokeLinecap="round" />
          )}

          {/* Cool Glasses / Scholar Glasses */}
          {(acc === 'glasses' || exp === 'cool') && (
            <g>
              <rect x="27" y="48" width="19" height="12" rx="4" fill="#0f172a" opacity="0.88" stroke="#e2e8f0" strokeWidth="1.5" />
              <rect x="54" y="48" width="19" height="12" rx="4" fill="#0f172a" opacity="0.88" stroke="#e2e8f0" strokeWidth="1.5" />
              <line x1="46" y1="53" x2="54" y2="53" stroke="#e2e8f0" strokeWidth="2" />
            </g>
          )}
        </g>

        {/* Top Accessories (can protrude above circle) */}
        {acc === 'crown' && (
          <polygon
            points="30,18 33,2 43,12 50,0 57,12 67,2 70,18"
            fill="#facc15"
            stroke="#ca8a04"
            strokeWidth="2.5"
            strokeLinejoin="round"
          />
        )}
        {acc === 'hat' && (
          <g>
            <polygon points="50,-2 22,10 50,20 78,10" fill="#1e293b" stroke="#0f172a" strokeWidth="2" />
            <rect x="35" y="13" width="30" height="8" rx="2" fill="#334155" />
            <line x1="74" y1="12" x2="76" y2="25" stroke="#facc15" strokeWidth="2.5" strokeLinecap="round" />
            <circle cx="76" cy="26" r="3" fill="#facc15" />
          </g>
        )}
        {acc === 'headphone' && (
          <g>
            <path d="M10 50 C10 14, 90 14, 90 50" fill="none" stroke="#0ea5e9" strokeWidth="6" strokeLinecap="round" />
            <rect x="4" y="42" width="11" height="22" rx="5" fill="#0284c7" stroke="#ffffff" strokeWidth="2" />
            <rect x="85" y="42" width="11" height="22" rx="5" fill="#0284c7" stroke="#ffffff" strokeWidth="2" />
          </g>
        )}
      </svg>
    </span>
  );
}

type EditorTab = 'character' | 'accessory' | 'expression' | 'color';

export function AvatarPicker({
  value,
  onChange,
  unlocked,
  nickname,
  onNicknameChange,
  onDone,
  doneLabel = 'Xong',
}: {
  value: AvatarConfig;
  onChange: (v: AvatarConfig) => void;
  unlocked?: string[];
  nickname?: string;
  onNicknameChange?: (nick: string) => void;
  onDone?: () => void;
  doneLabel?: string;
}) {
  const [tab, setTab] = useState<EditorTab>('character');
  const isUnlocked = (id: string) => !unlocked || unlocked.includes(id);

  function randomize() {
    const chars = AVATAR_CHARACTERS.filter((c) => isUnlocked(c.id));
    const accs = AVATAR_ACCESSORIES.filter((a) => isUnlocked(a.id));
    const exps = AVATAR_EXPRESSIONS.filter((e) => isUnlocked(e.id));
    onChange({
      character: chars[Math.floor(Math.random() * chars.length)]?.id || 'owl',
      accessory: accs[Math.floor(Math.random() * accs.length)]?.id || 'none',
      expression: exps[Math.floor(Math.random() * exps.length)]?.id || 'happy',
      color: AVATAR_COLORS[Math.floor(Math.random() * AVATAR_COLORS.length)],
    });
  }

  return (
    <div className="kh-char-editor">
      {/* Stage preview */}
      <div className="kh-char-stage" style={{ background: value.color || '#46178f' }}>
        <AvatarBadge avatar={value} size={104} />
        <div className="kh-char-stage-meta">
          {onNicknameChange ? (
            <input
              className="kh-nick-inline"
              value={nickname ?? ''}
              onChange={(e) => onNicknameChange(e.target.value)}
              placeholder="Tên hiển thị..."
              maxLength={24}
            />
          ) : (
            nickname && <div className="kh-char-name">{nickname}</div>
          )}
          <div className="kh-char-sub">
            {AVATAR_CHARACTERS.find((c) => c.id === value.character)?.label} ·{' '}
            {AVATAR_ACCESSORIES.find((a) => a.id === (value.accessory || 'none'))?.label}
          </div>
          <button type="button" className="kh-mini-pill" onClick={randomize}>
            Ngẫu nhiên
          </button>
        </div>
      </div>

      {/* Category tabs (Kahoot style) */}
      <div className="kh-editor-tabs" role="tablist">
        {(
          [
            ['character', 'Nhân vật'],
            ['accessory', 'Phụ kiện'],
            ['expression', 'Biểu cảm'],
            ['color', 'Màu nền'],
          ] as [EditorTab, string][]
        ).map(([k, lbl]) => (
          <button
            key={k}
            type="button"
            role="tab"
            aria-selected={tab === k}
            className={`kh-editor-tab ${tab === k ? 'active' : ''}`}
            onClick={() => setTab(k)}
          >
            {lbl}
          </button>
        ))}
      </div>

      {/* Grid options */}
      <div className="kh-editor-grid">
        {tab === 'character' &&
          AVATAR_CHARACTERS.map((c) => {
            const ok = isUnlocked(c.id);
            const active = value.character === c.id;
            return (
              <button
                key={c.id}
                type="button"
                disabled={!ok}
                className={`kh-item-tile ${active ? 'active' : ''}`}
                onClick={() => onChange({ ...value, character: c.id })}
              >
                <AvatarBadge avatar={{ ...value, character: c.id }} size={52} />
                <span className="kh-item-label">{c.label}</span>
                {!ok && <span className="kh-lock-tag">{c.unlockHint}</span>}
              </button>
            );
          })}

        {tab === 'accessory' &&
          AVATAR_ACCESSORIES.map((a) => {
            const ok = isUnlocked(a.id);
            const active = (value.accessory || 'none') === a.id;
            return (
              <button
                key={a.id}
                type="button"
                disabled={!ok}
                className={`kh-item-tile ${active ? 'active' : ''}`}
                onClick={() => onChange({ ...value, accessory: a.id })}
              >
                <AvatarBadge avatar={{ ...value, accessory: a.id }} size={52} />
                <span className="kh-item-label">{a.label}</span>
                {!ok && <span className="kh-lock-tag">{a.unlockHint}</span>}
              </button>
            );
          })}

        {tab === 'expression' &&
          AVATAR_EXPRESSIONS.map((ex) => {
            const ok = isUnlocked(ex.id);
            const active = (value.expression || 'happy') === ex.id;
            return (
              <button
                key={ex.id}
                type="button"
                disabled={!ok}
                className={`kh-item-tile ${active ? 'active' : ''}`}
                onClick={() => onChange({ ...value, expression: ex.id })}
              >
                <AvatarBadge avatar={{ ...value, expression: ex.id }} size={52} />
                <span className="kh-item-label">{ex.label}</span>
                {!ok && <span className="kh-lock-tag">{ex.unlockHint}</span>}
              </button>
            );
          })}

        {tab === 'color' &&
          AVATAR_COLORS.map((col) => {
            const active = value.color === col;
            return (
              <button
                key={col}
                type="button"
                className={`kh-color-tile ${active ? 'active' : ''}`}
                style={{ background: col }}
                onClick={() => onChange({ ...value, color: col })}
                aria-label={`Màu ${col}`}
              >
                {active && <span className="kh-check-dot">✓</span>}
              </button>
            );
          })}
      </div>

      {onDone && (
        <button type="button" className="kh-btn kh-btn-green" style={{ width: '100%', marginTop: 14 }} onClick={onDone}>
          {doneLabel}
        </button>
      )}
    </div>
  );
}
