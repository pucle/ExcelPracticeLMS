/** Original procedural Web Audio API synthesizer (zero external copyrighted audio). */

import { lsGet, lsSet } from './storage';

let audioCtx: AudioContext | null = null;
let lobbyTimer: number | null = null;

export function isSoundEnabled(): boolean {
  return lsGet('mp_sound', 'ep_sound') !== 'off';
}

export function setSoundEnabled(on: boolean): void {
  lsSet('mp_sound', on ? 'on' : 'off');
  if (!on) stopLobbyMusic();
}

export function unlockAudio(): void {
  const c = ctx();
  if (c && c.state === 'suspended') {
    c.resume().catch(() => {});
  }
}

function ctx(): AudioContext | null {
  if (!isSoundEnabled() || typeof window === 'undefined') return null;
  const AC = window.AudioContext || (window as any).webkitAudioContext;
  if (!AC) return null;
  if (!audioCtx) audioCtx = new AC();
  if (audioCtx.state === 'suspended') audioCtx.resume().catch(() => {});
  return audioCtx;
}

function tone(freq: number, durSec: number, type: OscillatorType = 'sine', delaySec = 0, gainVal = 0.12) {
  const c = ctx();
  if (!c) return;
  const now = c.currentTime + delaySec;
  const osc = c.createOscillator();
  const g = c.createGain();
  osc.type = type;
  osc.frequency.setValueAtTime(freq, now);
  g.gain.setValueAtTime(0.001, now);
  g.gain.exponentialRampToValueAtTime(gainVal, now + 0.02);
  g.gain.exponentialRampToValueAtTime(0.0001, now + durSec);
  osc.connect(g);
  g.connect(c.destination);
  osc.start(now);
  osc.stop(now + durSec + 0.02);
}

export function playCorrect() {
  tone(523.25, 0.14, 'triangle', 0, 0.14);
  tone(659.25, 0.14, 'triangle', 0.08, 0.14);
  tone(783.99, 0.24, 'triangle', 0.16, 0.16);
}

export function playWrong() {
  tone(220, 0.16, 'triangle', 0, 0.1);
  tone(174.61, 0.24, 'triangle', 0.12, 0.1);
}

export function playTick() {
  tone(920, 0.06, 'sine', 0, 0.07);
}

export function playCountdownBeep(finalGo = false) {
  if (finalGo) {
    tone(880, 0.24, 'triangle', 0, 0.15);
  } else {
    tone(440, 0.14, 'sine', 0, 0.12);
  }
}

export function playLock() {
  tone(660, 0.09, 'sine', 0, 0.09);
  tone(880, 0.11, 'sine', 0.06, 0.08);
}

export function playStreak() {
  tone(587.33, 0.1, 'triangle', 0, 0.12);
  tone(739.99, 0.1, 'triangle', 0.07, 0.12);
  tone(880.0, 0.2, 'triangle', 0.14, 0.14);
}

export function playRankUp() {
  tone(523.25, 0.12, 'triangle', 0, 0.11);
  tone(659.25, 0.12, 'triangle', 0.08, 0.11);
  tone(783.99, 0.12, 'triangle', 0.16, 0.12);
  tone(1046.5, 0.22, 'triangle', 0.24, 0.14);
}

export function playVictoryFanfare() {
  [523.25, 659.25, 783.99, 1046.5].forEach((f, i) => tone(f, 0.35, 'triangle', i * 0.11, 0.14));
}

export function startLobbyMusic() {
  stopLobbyMusic();
  if (!isSoundEnabled()) return;
  const notes = [261.63, 329.63, 392.0, 523.25, 392.0, 329.63];
  let step = 0;
  lobbyTimer = window.setInterval(() => {
    if (!isSoundEnabled()) {
      stopLobbyMusic();
      return;
    }
    tone(notes[step % notes.length], 0.28, 'sine', 0, 0.05);
    step++;
  }, 420);
}

export function stopLobbyMusic() {
  if (lobbyTimer !== null) {
    clearInterval(lobbyTimer);
    lobbyTimer = null;
  }
}
