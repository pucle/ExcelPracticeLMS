import React, { useMemo } from 'react';

/**
 * Compact pure-TS QR Code generator (Byte mode, ECC Level L, Versions 1..4) -> SVG.
 * Zero external dependencies so lobby QR codes are scannable offline and online.
 */
const EC_TABLE: Record<number, { cap: number; ec: number }> = {
  1: { cap: 17, ec: 7 },
  2: { cap: 32, ec: 10 },
  3: { cap: 53, ec: 15 },
  4: { cap: 78, ec: 20 },
};

const ALIGN_POS: Record<number, number[]> = {
  1: [],
  2: [6, 18],
  3: [6, 22],
  4: [6, 26],
};

function gfMul(a: number, b: number): number {
  let r = 0;
  for (let i = 0; i < 8; i++) {
    if (b & 1) r ^= a;
    const hi = a & 0x80;
    a = (a << 1) & 0xff;
    if (hi) a ^= 0x11d;
    b >>= 1;
  }
  return r;
}

function rsGenerator(deg: number): number[] {
  let poly = [1];
  let root = 1;
  for (let i = 0; i < deg; i++) {
    const next = new Array(poly.length + 1).fill(0);
    for (let j = 0; j < poly.length; j++) {
      next[j] ^= poly[j];
      next[j + 1] ^= gfMul(poly[j], root);
    }
    poly = next;
    root = gfMul(root, 2);
  }
  return poly;
}

function rsRemainder(data: number[], ecLen: number): number[] {
  const gen = rsGenerator(ecLen);
  const res = [...data, ...new Array(ecLen).fill(0)];
  for (let i = 0; i < data.length; i++) {
    const factor = res[i];
    if (factor !== 0) {
      for (let j = 0; j < gen.length; j++) {
        res[i + j] ^= gfMul(gen[j], factor);
      }
    }
  }
  return res.slice(data.length);
}

function encodeQrMatrix(text: string): number[][] | null {
  const bytes = Array.from(new TextEncoder().encode(text));
  const ver = [1, 2, 3, 4].find((v) => bytes.length <= EC_TABLE[v].cap);
  if (!ver) return null;

  const { cap, ec } = EC_TABLE[ver];
  const dataLen = cap + 2; // total data codewords for L
  const bits: number[] = [];
  const pushBits = (val: number, len: number) => {
    for (let i = len - 1; i >= 0; i--) bits.push((val >> i) & 1);
  };

  pushBits(0b0100, 4); // Byte mode
  pushBits(bytes.length, 8);
  for (const b of bytes) pushBits(b, 8);
  for (let i = 0; i < 4 && bits.length < dataLen * 8; i++) bits.push(0);
  while (bits.length % 8 !== 0) bits.push(0);

  const codewords: number[] = [];
  for (let i = 0; i < bits.length; i += 8) {
    let byte = 0;
    for (let j = 0; j < 8; j++) byte = (byte << 1) | bits[i + j];
    codewords.push(byte);
  }
  const pads = [0xec, 0x11];
  let p = 0;
  while (codewords.length < dataLen) {
    codewords.push(pads[p % 2]);
    p++;
  }
  const allBytes = [...codewords, ...rsRemainder(codewords, ec)];

  const size = 17 + ver * 4;
  const grid = Array.from({ length: size }, () => new Array(size).fill(-1));
  const reserved = Array.from({ length: size }, () => new Array(size).fill(false));

  const placeFinder = (r0: number, c0: number) => {
    for (let r = -1; r <= 7; r++) {
      for (let c = -1; c <= 7; c++) {
        const rr = r0 + r;
        const cc = c0 + c;
        if (rr < 0 || rr >= size || cc < 0 || cc >= size) continue;
        const on =
          r >= 0 &&
          r <= 6 &&
          c >= 0 &&
          c <= 6 &&
          (r === 0 || r === 6 || c === 0 || c === 6 || (r >= 2 && r <= 4 && c >= 2 && c <= 4));
        grid[rr][cc] = on ? 1 : 0;
        reserved[rr][cc] = true;
      }
    }
  };
  placeFinder(0, 0);
  placeFinder(0, size - 7);
  placeFinder(size - 7, 0);

  // Alignment patterns
  const align = ALIGN_POS[ver];
  for (const ar of align) {
    for (const ac of align) {
      if (reserved[ar][ac]) continue;
      for (let r = -2; r <= 2; r++) {
        for (let c = -2; c <= 2; c++) {
          const on = Math.max(Math.abs(r), Math.abs(c)) !== 1;
          grid[ar + r][ac + c] = on ? 1 : 0;
          reserved[ar + r][ac + c] = true;
        }
      }
    }
  }

  // Timing
  for (let i = 8; i < size - 8; i++) {
    grid[6][i] = i % 2 === 0 ? 1 : 0;
    grid[i][6] = i % 2 === 0 ? 1 : 0;
    reserved[6][i] = true;
    reserved[i][6] = true;
  }
  grid[size - 8][8] = 1;
  reserved[size - 8][8] = true;

  // Reserve format info
  for (let i = 0; i < 9; i++) {
    if (i !== 6) {
      reserved[8][i] = true;
      reserved[i][8] = true;
    }
  }
  for (let i = 0; i < 8; i++) {
    reserved[8][size - 1 - i] = true;
    reserved[size - 1 - i][8] = true;
  }

  // Place data bits (mask 0: (r + c) % 2 === 0)
  let bitIdx = 0;
  let dirUp = true;
  for (let col = size - 1; col > 0; col -= 2) {
    if (col === 6) col--;
    for (let step = 0; step < size; step++) {
      const r = dirUp ? size - 1 - step : step;
      for (const c of [col, col - 1]) {
        if (reserved[r][c]) continue;
        const b = bitIdx < allBytes.length * 8 ? (allBytes[bitIdx >> 3] >> (7 - (bitIdx & 7))) & 1 : 0;
        bitIdx++;
        grid[r][c] = ((r + c) % 2 === 0) ? b ^ 1 : b;
      }
    }
    dirUp = !dirUp;
  }

  // Format info for EC Level L (01) + Mask 0 (000) -> 15-bit BCH = 0x77c4 (111011111000100)
  const fmt = 0x77c4;
  for (let i = 0; i < 6; i++) {
    const bit = (fmt >> (14 - i)) & 1;
    grid[8][i] = bit;
    grid[size - 1 - i][8] = bit;
  }
  grid[8][7] = (fmt >> 8) & 1;
  grid[8][8] = (fmt >> 7) & 1;
  grid[7][8] = (fmt >> 6) & 1;
  for (let i = 0; i < 6; i++) grid[5 - i][8] = (fmt >> (5 - i)) & 1;
  for (let i = 0; i < 8; i++) grid[8][size - 8 + i] = (fmt >> (7 - i)) & 1;
  grid[size - 7][8] = (fmt >> 8) & 1;

  return grid;
}

export function QrCodeBox({ value, size = 148 }: { value: string; size?: number }) {
  const matrix = useMemo(() => encodeQrMatrix(value), [value]);

  if (!matrix) {
    return (
      <div
        style={{
          width: size,
          height: size,
          borderRadius: 14,
          background: '#ffffff',
          color: '#0f172a',
          display: 'grid',
          placeItems: 'center',
          fontSize: 12,
          padding: 8,
          textAlign: 'center',
        }}
      >
        {value}
      </div>
    );
  }

  const n = matrix.length;
  return (
    <div style={{ background: '#ffffff', padding: 10, borderRadius: 16, display: 'inline-block', boxShadow: '0 8px 24px rgba(0,0,0,0.22)' }}>
      <svg width={size} height={size} viewBox={`-2 -2 ${n + 4} ${n + 4}`} role="img" aria-label={`Mã QR tham gia ${value}`}>
        <rect x={-2} y={-2} width={n + 4} height={n + 4} fill="#ffffff" />
        {matrix.map((row, r) =>
          row.map((cell, c) =>
            cell === 1 ? <rect key={`${r}-${c}`} x={c} y={r} width={1} height={1} fill="#0f172a" /> : null,
          ),
        )}
      </svg>
    </div>
  );
}
