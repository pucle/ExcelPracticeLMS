import React, { useEffect, useRef } from 'react';
import { AvatarBadge } from './AvatarPicker';

export function ConfettiCanvas() {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    canvas.width = window.innerWidth;
    canvas.height = 340;
    const colors = ['#46178f', '#1368ce', '#d89e00', '#e21b3c', '#26890c', '#ffffff'];
    const particles = Array.from({ length: 110 }, () => ({
      x: Math.random() * canvas.width,
      y: Math.random() * -canvas.height,
      w: 7 + Math.random() * 9,
      h: 5 + Math.random() * 6,
      vx: -2.2 + Math.random() * 4.4,
      vy: 2.4 + Math.random() * 3.8,
      rot: Math.random() * Math.PI * 2,
      vr: -0.12 + Math.random() * 0.24,
      color: colors[Math.floor(Math.random() * colors.length)],
    }));

    let raf = 0;
    const draw = () => {
      ctx.clearRect(0, 0, canvas.width, canvas.height);
      for (const p of particles) {
        p.x += p.vx;
        p.y += p.vy;
        p.rot += p.vr;
        if (p.y > canvas.height) {
          p.y = -10;
          p.x = Math.random() * canvas.width;
        }
        ctx.save();
        ctx.translate(p.x, p.y);
        ctx.rotate(p.rot);
        ctx.fillStyle = p.color;
        ctx.fillRect(-p.w / 2, -p.h / 2, p.w, p.h);
        ctx.restore();
      }
      raf = requestAnimationFrame(draw);
    };
    raf = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(raf);
  }, []);

  return (
    <canvas
      ref={canvasRef}
      style={{ position: 'absolute', inset: 0, width: '100%', height: 180, pointerEvents: 'none', display: 'block' }}
    />
  );
}

export function PodiumAndBadges({ leaderboard, badges }: { leaderboard: any[]; badges?: any[] }) {
  const top3 = leaderboard.slice(0, 3);
  const podiumOrder = [top3[1], top3[0], top3[2]].filter(Boolean);
  const heights = { 1: 168, 2: 120, 3: 88 } as Record<number, number>;
  const labels = { 1: '1st', 2: '2nd', 3: '3rd' } as Record<number, string>;
  const stepGradients = {
    1: 'linear-gradient(180deg, #facc15 0%, #ca8a04 100%)',
    2: 'linear-gradient(180deg, #e2e8f0 0%, #94a3b8 100%)',
    3: 'linear-gradient(180deg, #fdba74 0%, #c2410c 100%)',
  } as Record<number, string>;

  return (
    <div className="kh-podium-card">
      <ConfettiCanvas />
      <h2 className="kh-podium-title">Bục vinh danh Top 3</h2>
      <div className="kh-podium-row">
        {podiumOrder.map((p) => (
          <div key={p.id} className={`kh-podium-col rank-${p.rank}`}>
            <AvatarBadge avatar={p.avatar} size={p.rank === 1 ? 82 : 64} />
            <div className="kh-podium-nick">{p.nickname}</div>
            <div className="kh-podium-score">{p.score.toLocaleString()} điểm</div>
            <div
              className="kh-podium-step"
              style={{
                height: heights[p.rank] || 84,
                background: stepGradients[p.rank] || '#46178f',
                color: p.rank === 1 || p.rank === 2 ? '#0f172a' : '#ffffff',
              }}
            >
              <span>{labels[p.rank] || `#${p.rank}`}</span>
            </div>
          </div>
        ))}
      </div>

      {badges && badges.length > 0 && (
        <div className="kh-badges-section">
          <div className="kh-badges-heading">Huy hiệu nổi bật</div>
          <div className="row" style={{ justifyContent: 'center', gap: 10 }}>
            {badges.map((b) => (
              <div key={b.id} className="kh-badge-chip">
                <strong>{b.title}:</strong>
                <span>{b.nickname}</span>
                <span className="pill">{b.value}</span>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}
