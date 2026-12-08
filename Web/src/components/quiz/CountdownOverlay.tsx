import React, { useEffect, useRef, useState } from 'react';
import { playCountdownBeep } from '../../utils/sound';

export function CountdownOverlay({
  countdownEndsAt,
  serverOffsetMs = 0,
  title,
  paused = false,
}: {
  countdownEndsAt?: string;
  serverOffsetMs?: number;
  title?: string;
  paused?: boolean;
}) {
  const [secLeft, setSecLeft] = useState(3);
  const lastBeepRef = useRef<number>(-1);

  useEffect(() => {
    if (paused || !countdownEndsAt) return;
    const tick = () => {
      const endMs = Date.parse(countdownEndsAt);
      const left = Math.max(1, Math.ceil((endMs - (Date.now() + serverOffsetMs)) / 1000));
      setSecLeft(left);
      if (left !== lastBeepRef.current) {
        lastBeepRef.current = left;
        playCountdownBeep(left <= 1);
      }
    };
    tick();
    const id = window.setInterval(tick, 120);
    return () => clearInterval(id);
  }, [countdownEndsAt, serverOffsetMs, paused]);

  return (
    <div className="ads-countdown-screen">
      {title && (
        <div style={{ fontSize: '1.25rem', fontWeight: 700, opacity: 0.9, marginBottom: 16 }}>
          {title}
        </div>
      )}
      <div className="ads-countdown-num" key={secLeft}>
        {paused ? '⏸' : secLeft}
      </div>
      <div style={{ marginTop: 18, fontSize: '1.1rem', fontWeight: 700, opacity: 0.85 }}>
        {paused ? 'Đang tạm dừng...' : 'Chuẩn bị sẵn sàng!'}
      </div>
    </div>
  );
}
