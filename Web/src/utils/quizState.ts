export type QuizPhase =
  | 'lobby'
  | 'countdown'
  | 'intro'
  | 'question'
  | 'locked'
  | 'reveal'
  | 'leaderboard'
  | 'finished';

export interface ScoreDecaySample {
  potentialPoints: number;
  ratio: number; // 0..1 of remaining time
  remainingMs: number;
  isUrgent: boolean; // <= 5s
  color: string;
}

/**
 * Computes potential points matching Tools/LmsServer/scoring.py exactly:
 * speedMult = 1.0 - (1.0 - minRatio) * (elapsed / limit)
 * potentialPoints = Math.round(basePoints * speedMult)
 */
export function computeScoreDecaySample(params: {
  questionStartedAt?: string;
  questionEndsAt?: string;
  serverOffsetMs?: number;
  nowMs?: number;
  basePoints?: number;
  minSpeedRatio?: number;
  paused?: boolean;
  pausedRemainingMs?: number;
}): ScoreDecaySample {
  const basePoints = Math.max(100, Number(params.basePoints ?? 1000));
  const minRatio = Math.max(0.1, Math.min(1.0, Number(params.minSpeedRatio ?? 0.5)));

  const startMs = params.questionStartedAt ? Date.parse(params.questionStartedAt) : NaN;
  const endMs = params.questionEndsAt ? Date.parse(params.questionEndsAt) : NaN;
  if (!Number.isFinite(startMs) || !Number.isFinite(endMs) || endMs <= startMs) {
    return { potentialPoints: basePoints, ratio: 1, remainingMs: 0, isUrgent: false, color: '#22c55e' };
  }

  const limit = Math.max(1000, endMs - startMs);
  let remainingMs: number;
  if (params.paused && (params.pausedRemainingMs ?? 0) > 0) {
    remainingMs = Math.max(0, Math.min(limit, Number(params.pausedRemainingMs)));
  } else {
    const serverNow = (params.nowMs ?? Date.now()) + (params.serverOffsetMs ?? 0);
    remainingMs = Math.max(0, Math.min(limit, endMs - serverNow));
  }

  const elapsed = limit - remainingMs;
  const elapsedRatio = Math.max(0, Math.min(1, elapsed / limit));
  const speedMult = 1.0 - (1.0 - minRatio) * elapsedRatio;
  const potentialPoints = Math.round(basePoints * speedMult);
  const ratio = remainingMs / limit;
  const isUrgent = remainingMs > 0 && remainingMs <= 5000;

  let color = '#22c55e'; // green
  if (ratio <= 0.18 || isUrgent) color = '#ef4444'; // red
  else if (ratio <= 0.38) color = '#f97316'; // orange
  else if (ratio <= 0.62) color = '#eab308'; // yellow

  return { potentialPoints, ratio, remainingMs, isUrgent, color };
}

export function resolveUiPhase(
  serverStatus: string | undefined,
  hasSubmitted: boolean,
  isSynchronous: boolean,
): QuizPhase {
  if (!serverStatus || serverStatus === 'lobby') return 'lobby';
  if (serverStatus === 'countdown') return 'countdown';
  if (serverStatus === 'intro') return 'intro';
  if (serverStatus === 'question') {
    if (isSynchronous && hasSubmitted) return 'locked';
    return 'question';
  }
  if (serverStatus === 'reveal') return 'reveal';
  if (serverStatus === 'leaderboard') return 'leaderboard';
  if (serverStatus === 'finished') return 'finished';
  return 'lobby';
}
