import React from 'react';

export const ANSWER_THEME = [
  { key: 'c0', label: 'A', name: 'Ngôi sao' },
  { key: 'c1', label: 'B', name: 'Lục giác' },
  { key: 'c2', label: 'C', name: 'Thoi' },
  { key: 'c3', label: 'D', name: 'Vòng tròn' },
  { key: 'c4', label: 'E', name: 'Tam giác' },
  { key: 'c5', label: 'F', name: 'Chữ thập' },
] as const;

/** Original rounded geometric SVG shapes (distinct from Kahoot's standard set). */
export function AnswerShapeIcon({ index, size = 22 }: { index: number; size?: number }) {
  const i = ((index % 6) + 6) % 6;
  const common = {
    width: size,
    height: size,
    viewBox: '0 0 24 24',
    fill: 'currentColor',
    'aria-hidden': true as const,
  };

  if (i === 0) {
    // 4-point rounded star
    return (
      <svg {...common}>
        <path d="M12 2.2c.6 0 1.1.4 1.3 1l1.9 5.5 5.5 1.9c.6.2 1 .7 1 1.4s-.4 1.2-1 1.4l-5.5 1.9-1.9 5.5c-.2.6-.7 1-1.3 1s-1.1-.4-1.3-1l-1.9-5.5-5.5-1.9c-.6-.2-1-.7-1-1.4s.4-1.2 1-1.4l5.5-1.9 1.9-5.5c.2-.6.7-1 1.3-1z" />
      </svg>
    );
  }
  if (i === 1) {
    // Rounded hexagon
    return (
      <svg {...common}>
        <path d="M10.7 2.6a2.6 2.6 0 0 1 2.6 0l6.1 3.5a2.6 2.6 0 0 1 1.3 2.3v7.2a2.6 2.6 0 0 1-1.3 2.3l-6.1 3.5a2.6 2.6 0 0 1-2.6 0l-6.1-3.5a2.6 2.6 0 0 1-1.3-2.3V8.4a2.6 2.6 0 0 1 1.3-2.3l6.1-3.5z" />
      </svg>
    );
  }
  if (i === 2) {
    // Hollow diamond-ring / emblem
    return (
      <svg {...common}>
        <path
          fillRule="evenodd"
          d="M12 2.4a2 2 0 0 1 1.4.6l7.6 7.6a2 2 0 0 1 0 2.8l-7.6 7.6a2 2 0 0 1-2.8 0L3 13.4a2 2 0 0 1 0-2.8L10.6 3A2 2 0 0 1 12 2.4zm0 5.4L7.8 12 12 16.2 16.2 12 12 7.8z"
        />
      </svg>
    );
  }
  if (i === 3) {
    // Concentric ring
    return (
      <svg {...common}>
        <path
          fillRule="evenodd"
          d="M12 2.5a9.5 9.5 0 1 0 0 19 9.5 9.5 0 0 0 0-19zm0 4.6a4.9 4.9 0 1 0 0 9.8 4.9 4.9 0 0 0 0-9.8z"
        />
      </svg>
    );
  }
  if (i === 4) {
    // Rounded triangle
    return (
      <svg {...common}>
        <path d="M10.4 4.1a1.9 1.9 0 0 1 3.2 0l7.1 12.1a1.9 1.9 0 0 1-1.6 2.8H4.9a1.9 1.9 0 0 1-1.6-2.8L10.4 4.1z" />
      </svg>
    );
  }
  // Rounded plus
  return (
    <svg {...common}>
      <path d="M10 3.5a2 2 0 0 1 4 0V10h6.5a2 2 0 0 1 0 4H14v6.5a2 2 0 0 1-4 0V14H3.5a2 2 0 0 1 0-4H10V3.5z" />
    </svg>
  );
}
