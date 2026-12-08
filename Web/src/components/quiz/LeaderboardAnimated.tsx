import React from 'react';
import { AvatarBadge } from '../AvatarPicker';
import { CountUpNumber } from './CountUpNumber';

export function LeaderboardAnimated({
  leaderboard,
  myId,
  prevRank,
  maxRows = 5,
  projector = false,
}: {
  leaderboard: any[];
  myId?: string;
  prevRank?: number;
  maxRows?: number;
  /** Large layout for the host's projector: full width, big type, bars scaled to the leader's score. */
  projector?: boolean;
}) {
  const top = (leaderboard || []).slice(0, maxRows);
  const best = Math.max(1, ...top.map((p) => Number(p.score || 0)));
  const meIdx = myId ? leaderboard.findIndex((p) => p.id === myId) : -1;
  const me = meIdx >= 0 ? leaderboard[meIdx] : null;
  const overtookRow =
    me && prevRank && prevRank > me.rank && me.rank < leaderboard.length
      ? leaderboard[me.rank] // player directly behind me now
      : null;

  return (
    <div className="ads-card" style={{ maxWidth: projector ? 960 : 680, width: projector ? '100%' : undefined, margin: '0 auto' }}>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14, flexWrap: 'wrap', gap: 8 }}>
        <h3 style={{ margin: 0, fontSize: projector ? '1.6rem' : undefined }}>Bảng xếp hạng Top {Math.min(maxRows, top.length)}</h3>
        {overtookRow && (
          <span className="ads-streak-fire">
            🚀 Bạn vừa vượt {overtookRow.nickname}!
          </span>
        )}
      </div>

      <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
        {top.map((p, idx) => {
          const isMe = myId && p.id === myId;
          const medal = idx === 0 ? '🥇' : idx === 1 ? '🥈' : idx === 2 ? '🥉' : `#${p.rank}`;
          return (
            <div
              key={p.id}
              className="ads-pop-in"
              style={{
                display: 'flex',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 12,
                padding: projector ? '16px 20px' : '10px 14px',
                borderRadius: 14,
                background: projector
                  ? `linear-gradient(90deg, color-mix(in srgb, var(--ads-brand) 22%, transparent) ${Math.round((Number(p.score || 0) / best) * 100)}%, var(--surface-2, #f1f5f9) ${Math.round((Number(p.score || 0) / best) * 100)}%)`
                  : isMe ? 'var(--ads-surface-2)' : 'var(--surface-2, #f1f5f9)',
                border: isMe ? '2px solid var(--ads-brand)' : '1px solid var(--ads-border)',
                transition: 'transform 0.35s ease',
              }}
            >
              <div style={{ display: 'flex', alignItems: 'center', gap: 12, minWidth: 0 }}>
                <span style={{ fontWeight: 800, fontSize: projector ? '1.6rem' : '1.1rem', minWidth: projector ? 48 : 32 }}>{medal}</span>
                <AvatarBadge avatar={p.avatar} size={projector ? 52 : 36} />
                <div style={{ minWidth: 0 }}>
                  <div style={{ fontWeight: 800, fontSize: projector ? '1.35rem' : undefined, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                    {p.nickname} {isMe && <span style={{ color: 'var(--ads-brand)' }}>(Bạn)</span>}
                  </div>
                  <div style={{ fontSize: projector ? 15 : 12, color: 'var(--ads-muted)' }}>
                    {p.correctCount} câu đúng {p.streak >= 2 ? `· 🔥 Chuỗi ${p.streak}` : ''}
                  </div>
                </div>
              </div>
              <div style={{ fontFamily: 'var(--ads-font-mono)', fontWeight: 800, fontSize: projector ? '1.7rem' : '1.08rem', color: 'var(--ads-brand)' }}>
                <CountUpNumber value={Number(p.score || 0)} />
              </div>
            </div>
          );
        })}
      </div>
    </div>
  );
}
