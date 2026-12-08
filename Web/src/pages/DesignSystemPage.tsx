import React, { useState } from 'react';
import { AvatarBadge } from '../components/AvatarPicker';
import { ANSWER_THEME, AnswerShapeIcon } from '../components/quiz/AnswerShapes';
import { LeaderboardAnimated } from '../components/quiz/LeaderboardAnimated';
import { QrCodeBox } from '../components/quiz/QrCodeBox';
import { RevealPanel } from '../components/quiz/RevealPanel';
import { ScoreDecayBar } from '../components/quiz/ScoreDecayBar';

export function DesignSystemPage({ onBack }: { onBack?: () => void }) {
  const [locked, setLocked] = useState(false);
  const [paused, setPaused] = useState(false);
  const nowIso = new Date(Date.now() - 6000).toISOString();
  const endIso = new Date(Date.now() + 19000).toISOString();

  const sampleLeaderboard = [
    { id: '1', nickname: 'Minh Anh', score: 3420, correctCount: 4, streak: 3, rank: 1, avatar: { character: 'owl', color: '#4338ca' } },
    { id: '2', nickname: 'Tuấn Kiệt', score: 3180, correctCount: 3, streak: 2, rank: 2, avatar: { character: 'fox', color: '#1764d1' } },
    { id: '3', nickname: 'Hà Linh', score: 2890, correctCount: 3, streak: 1, rank: 3, avatar: { character: 'panda', color: '#15803d' } },
  ];

  return (
    <div className="ads-arena">
      <div className="ads-geo-bg" aria-hidden="true">
        <div className="ads-geo-shape s1" />
        <div className="ads-geo-shape s2" />
        <div className="ads-geo-shape s3" />
      </div>

      <div className="container" style={{ position: 'relative', zIndex: 2, maxWidth: 980 }}>
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 18, flexWrap: 'wrap', gap: 10 }}>
          <div>
            <h1 style={{ margin: 0 }}>ArenaDS — Design System</h1>
            <p style={{ margin: '4px 0 0', opacity: 0.85 }}>
              Hệ thống UI game giáo dục nguyên bản (WCAG AA · Self-hosted Be Vietnam Pro &amp; JetBrains Mono)
            </p>
          </div>
          {onBack && (
            <button className="ads-btn-3d ghost" onClick={onBack}>
              ← Quay lại ứng dụng
            </button>
          )}
        </div>

        {/* 1. Score Decay Bar */}
        <div style={{ marginBottom: 20 }}>
          <ScoreDecayBar
            questionStartedAt={nowIso}
            questionEndsAt={endIso}
            basePoints={1000}
            minSpeedRatio={0.5}
            locked={locked}
            paused={paused}
          />
          <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
            <button className="ads-btn-3d blue" onClick={() => setLocked((v) => !v)}>
              {locked ? 'Mở khóa thanh điểm' : 'Thử đóng băng ("Đã khóa")'}
            </button>
            <button className="ads-btn-3d amber" onClick={() => setPaused((v) => !v)}>
              {paused ? 'Tiếp tục' : 'Tạm dừng'}
            </button>
          </div>
        </div>

        {/* 2. 6 Answer Tiles */}
        <div className="ads-card" style={{ marginBottom: 20 }}>
          <h3 style={{ marginTop: 0 }}>6 Màu &amp; Hình dạng Đáp án Original</h3>
          <div className="ads-ans-grid">
            {ANSWER_THEME.map((t, idx) => (
              <button key={t.key} className={`ads-ans-tile ${t.key}`}>
                <span className="ads-shape-badge">
                  <AnswerShapeIcon index={idx} size={22} />
                </span>
                <span>
                  Đáp án {t.label} — {t.name}
                </span>
              </button>
            ))}
          </div>
        </div>

        {/* 3. Tactile 3D Buttons & QR */}
        <div className="ads-card" style={{ marginBottom: 20, display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 18 }}>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <h3 style={{ margin: 0 }}>Nút nổi 3D (Squish) &amp; Huy hiệu</h3>
            <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
              <button className="ads-btn-3d">Primary</button>
              <button className="ads-btn-3d green">Bắt đầu</button>
              <button className="ads-btn-3d red">Kết thúc</button>
              <button className="ads-btn-3d blue">Câu tiếp</button>
              <button className="ads-btn-3d amber">Tạm dừng</button>
            </div>
            <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
              <span className="ads-streak-fire">🔥 Chuỗi 5 câu đúng!</span>
              <AvatarBadge avatar={{ character: 'owl', accessory: 'crown', color: '#4338ca' }} size={44} />
            </div>
          </div>
          <div style={{ textAlign: 'center' }}>
            <QrCodeBox value="http://localhost:5173/?pin=906662" size={120} />
            <div style={{ fontSize: 12, color: 'var(--ads-muted)', marginTop: 6 }}>QR SVG thuần</div>
          </div>
        </div>

        {/* 4. REVEAL Samples */}
        <div style={{ marginBottom: 20 }}>
          <RevealPanel
            question={{
              qType: 'mcq_multi',
              payload: { options: ['SUMIF', 'COUNTIFS', 'AVERAGEIF', 'CONCAT'] },
            }}
            reveal={{
              correctIndices: [0, 1, 2],
              answerCounts: [18, 16, 15, 3],
              correctRate: 82,
              fastestPlayer: { id: '1', nickname: 'Minh Anh', responseMs: 1840, avatar: { character: 'owl', color: '#4338ca' } },
              explanation: 'SUMIF, COUNTIFS và AVERAGEIF là các hàm có điều kiện; CONCAT dùng để nối chuỗi.',
            }}
            myAnswer={{
              isCorrect: true,
              pointsAwarded: 1240,
              streakBonus: 300,
              responseMs: 1840,
              criteriaPassed: 3,
              criteriaTotal: 3,
              answer: { indices: [0, 1, 2] },
            }}
            me={{ rank: 1 }}
            prevRank={2}
          />
        </div>

        {/* 5. Leaderboard */}
        <LeaderboardAnimated leaderboard={sampleLeaderboard} myId="1" prevRank={2} />
      </div>
    </div>
  );
}
