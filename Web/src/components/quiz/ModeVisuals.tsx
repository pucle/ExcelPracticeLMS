import React from 'react';

export function ModeVisuals({ mode, summary }: { mode: string; summary: any }) {
  if (!summary) return null;

  if (mode === 'team_pk' && Array.isArray(summary.teams)) {
    const maxScore = Math.max(1, ...summary.teams.map((t: any) => Number(t.score || 0)));
    return (
      <div className="ads-card" style={{ marginBottom: 14 }}>
        <h4 style={{ margin: '0 0 10px' }}>Tỉ số Đồng đội (PK)</h4>
        <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          {summary.teams.map((t: any, idx: number) => {
            const pct = Math.round((Number(t.score || 0) / maxScore) * 100);
            const colors = ['#d92b4b', '#1764d1', '#15803d', '#b86e00'];
            return (
              <div key={t.teamId}>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontWeight: 700, fontSize: 14, marginBottom: 4 }}>
                  <span>{t.name || t.teamId} ({t.memberCount} TV)</span>
                  <span style={{ fontFamily: 'var(--ads-font-mono)' }}>{Number(t.score || 0).toLocaleString('vi-VN')} đ</span>
                </div>
                <div style={{ height: 12, borderRadius: 999, background: 'var(--ads-surface-2)', overflow: 'hidden' }}>
                  <div style={{ width: `${pct}%`, height: '100%', background: colors[idx % colors.length], transition: 'width 0.4s ease' }} />
                </div>
              </div>
            );
          })}
        </div>
      </div>
    );
  }

  if (mode === 'race' && Array.isArray(summary.tracks)) {
    return (
      <div className="ads-card" style={{ marginBottom: 14 }}>
        <h4 style={{ margin: '0 0 10px' }}>Đường đua tiến độ</h4>
        <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
          {summary.tracks.slice(0, 6).map((tr: any) => {
            const pct = Math.min(100, Math.round(((tr.position || 0) / Math.max(1, tr.total || 1)) * 100));
            return (
              <div key={tr.playerId} style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
                <span style={{ width: 92, fontWeight: 700, fontSize: 13, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                  {tr.nickname}
                </span>
                <div style={{ flex: 1, height: 12, borderRadius: 999, background: 'var(--ads-surface-2)', position: 'relative', overflow: 'hidden' }}>
                  <div style={{ width: `${pct}%`, height: '100%', background: 'linear-gradient(90deg, #1764d1, #15803d)', transition: 'width 0.35s ease' }} />
                </div>
                <span style={{ fontFamily: 'var(--ads-font-mono)', fontSize: 12, fontWeight: 700 }}>
                  {tr.position}/{tr.total}
                </span>
              </div>
            );
          })}
        </div>
      </div>
    );
  }

  if (mode === 'survival') {
    return (
      <div className="ads-card" style={{ marginBottom: 14 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 8 }}>
          <span style={{ fontWeight: 800 }}>⚔️ Chế độ Sinh tồn</span>
          <span className="pill ok">Còn sống: {summary.aliveCount ?? 0}</span>
          <span className="pill bad">Đã bị loại: {summary.eliminatedCount ?? 0}</span>
        </div>
      </div>
    );
  }

  if (mode === 'pvp_1v1' && Array.isArray(summary.matches)) {
    return (
      <div className="ads-card" style={{ marginBottom: 14 }}>
        <h4 style={{ margin: '0 0 10px' }}>Cặp đấu PvP 1v1 (Vòng {summary.round || 1})</h4>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 8 }}>
          {summary.matches.map((m: any, i: number) => (
            <div key={i} style={{ padding: '8px 12px', borderRadius: 10, background: 'var(--ads-surface-2)', fontSize: 13, fontWeight: 700 }}>
              {m.p1Name || 'A'} ({m.p1Score ?? 0}) vs {m.p2Name || 'BYE'} ({m.p2Score ?? 0})
            </div>
          ))}
        </div>
      </div>
    );
  }

  return null;
}
