import React, { useEffect, useRef, useState } from 'react';
import { computeScoreDecaySample, ScoreDecaySample } from '../../utils/quizState';
import { playTick } from '../../utils/sound';

export function ScoreDecayBar({
  questionStartedAt,
  questionEndsAt,
  serverOffsetMs = 0,
  basePoints = 1000,
  minSpeedRatio = 0.5,
  locked = false,
  lockedPoints,
  paused = false,
  pausedRemainingMs = 0,
  isPractical = false,
  tickSound = false,
}: {
  questionStartedAt?: string;
  questionEndsAt?: string;
  serverOffsetMs?: number;
  basePoints?: number;
  minSpeedRatio?: number;
  locked?: boolean;
  lockedPoints?: number;
  paused?: boolean;
  pausedRemainingMs?: number;
  isPractical?: boolean;
  tickSound?: boolean;
}) {
  const [sample, setSample] = useState<ScoreDecaySample>(() =>
    computeScoreDecaySample({
      questionStartedAt,
      questionEndsAt,
      serverOffsetMs,
      basePoints,
      minSpeedRatio,
      paused,
      pausedRemainingMs,
    }),
  );
  const frozenRef = useRef<ScoreDecaySample | null>(null);
  const lastBeepSecRef = useRef<number>(-1);

  useEffect(() => {
    if (!locked) {
      frozenRef.current = null;
    } else if (!frozenRef.current) {
      frozenRef.current = computeScoreDecaySample({
        questionStartedAt,
        questionEndsAt,
        serverOffsetMs,
        basePoints,
        minSpeedRatio,
        paused,
        pausedRemainingMs,
      });
    }
  }, [locked, questionStartedAt, questionEndsAt, serverOffsetMs, basePoints, minSpeedRatio, paused, pausedRemainingMs]);

  useEffect(() => {
    lastBeepSecRef.current = -1;
  }, [questionStartedAt, questionEndsAt]);

  useEffect(() => {
    if (locked && frozenRef.current) {
      setSample(frozenRef.current);
      return;
    }

    const reducedMotion =
      typeof window !== 'undefined' &&
      window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;

    const update = () => {
      const next = computeScoreDecaySample({
        questionStartedAt,
        questionEndsAt,
        serverOffsetMs,
        basePoints,
        minSpeedRatio,
        paused,
        pausedRemainingMs,
      });
      setSample(next);
      if (tickSound && !paused && !locked && next.isUrgent) {
        const sec = Math.ceil(next.remainingMs / 1000);
        if (sec > 0 && sec <= 5 && sec !== lastBeepSecRef.current) {
          lastBeepSecRef.current = sec;
          playTick();
        }
      }
    };

    update();
    if (paused) return;

    if (reducedMotion) {
      const id = window.setInterval(update, 500);
      return () => clearInterval(id);
    }

    let raf = 0;
    const loop = () => {
      update();
      raf = requestAnimationFrame(loop);
    };
    raf = requestAnimationFrame(loop);
    return () => cancelAnimationFrame(raf);
  }, [questionStartedAt, questionEndsAt, serverOffsetMs, basePoints, minSpeedRatio, locked, paused, pausedRemainingMs, tickSound]);

  const shownPoints = locked && typeof lockedPoints === 'number' ? lockedPoints : sample.potentialPoints;
  const pct = Math.max(0, Math.min(100, sample.ratio * 100));
  const secLeft = Math.max(0, Math.ceil(sample.remainingMs / 1000));

  return (
    <div
      className={`ads-decay-wrap ${sample.isUrgent && !locked && !paused ? 'urgent' : ''} ${locked ? 'locked' : ''}`}
      role="status"
      aria-label="Thanh điểm theo tốc độ"
    >
      <div className="ads-decay-head">
        <span>
          {paused
            ? 'Đang tạm dừng'
            : locked
              ? 'Đã khóa điểm tốc độ'
              : isPractical
                ? 'Điểm tối đa theo tốc độ (còn phụ thuộc tiêu chí)'
                : `Còn ${secLeft}s`}
        </span>
        <span className="ads-decay-points">
          {locked ? '🔒 ' : ''}
          +{shownPoints.toLocaleString('vi-VN')}
        </span>
      </div>
      <div className="ads-decay-track">
        <div
          className="ads-decay-fill"
          style={{
            width: `${pct}%`,
            backgroundColor: locked ? '#38bdf8' : sample.color,
          }}
        />
      </div>
    </div>
  );
}
