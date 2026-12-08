import { computeScoreDecaySample, resolveUiPhase } from './quizState';

function assertEqual<T>(actual: T, expected: T, label: string) {
  if (actual !== expected) {
    throw new Error(`Assertion failed [${label}]: expected ${String(expected)}, got ${String(actual)}`);
  }
}

export function runQuizStateTests() {
  const start = '2026-01-01T00:00:00.000Z';
  const end = '2026-01-01T00:00:20.000Z';

  // 1. Score decay at start = 100% of basePoints
  const s0 = computeScoreDecaySample({
    questionStartedAt: start,
    questionEndsAt: end,
    nowMs: Date.parse(start),
    basePoints: 1000,
    minSpeedRatio: 0.5,
  });
  assertEqual(s0.potentialPoints, 1000, 'start points');
  assertEqual(s0.ratio, 1, 'start ratio');
  assertEqual(s0.isUrgent, false, 'start urgent');

  // 2. Score decay at midpoint (10s / 20s) = 750 pts
  const sMid = computeScoreDecaySample({
    questionStartedAt: start,
    questionEndsAt: end,
    nowMs: Date.parse(start) + 10000,
    basePoints: 1000,
    minSpeedRatio: 0.5,
  });
  assertEqual(sMid.potentialPoints, 750, 'mid points');
  assertEqual(sMid.ratio, 0.5, 'mid ratio');

  // 3. Score decay in last 5 seconds -> urgent = true, red color
  const sUrgent = computeScoreDecaySample({
    questionStartedAt: start,
    questionEndsAt: end,
    nowMs: Date.parse(start) + 17000,
    basePoints: 1000,
    minSpeedRatio: 0.5,
  });
  assertEqual(sUrgent.isUrgent, true, 'urgent flag');
  assertEqual(sUrgent.color, '#ef4444', 'urgent color');

  // 4. Clock offset compensation
  const sOffset = computeScoreDecaySample({
    questionStartedAt: start,
    questionEndsAt: end,
    nowMs: Date.parse(start),
    serverOffsetMs: 10000,
    basePoints: 1000,
    minSpeedRatio: 0.5,
  });
  assertEqual(sOffset.potentialPoints, 750, 'offset points');

  // 5. Phase resolution
  assertEqual(resolveUiPhase('countdown', false, true), 'countdown', 'phase countdown');
  assertEqual(resolveUiPhase('intro', false, true), 'intro', 'phase intro');
  assertEqual(resolveUiPhase('question', false, true), 'question', 'phase question');
  assertEqual(resolveUiPhase('question', true, true), 'locked', 'phase locked');
  assertEqual(resolveUiPhase('reveal', true, true), 'reveal', 'phase reveal');
  assertEqual(resolveUiPhase('leaderboard', true, true), 'leaderboard', 'phase leaderboard');
  assertEqual(resolveUiPhase('finished', true, true), 'finished', 'phase finished');
}
