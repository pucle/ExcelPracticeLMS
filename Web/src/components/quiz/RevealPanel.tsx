import React from 'react';
import { AvatarBadge } from '../AvatarPicker';
import { ANSWER_THEME, AnswerShapeIcon } from './AnswerShapes';
import { CountUpNumber } from './CountUpNumber';

const BAR_COLORS = ['#d92b4b', '#1764d1', '#b86e00', '#15803d', '#6d28d9', '#0f766e'];

export function RevealPanel({
  question,
  reveal,
  myAnswer,
  me,
  prevRank,
  isHost = false,
  pending = false,
}: {
  question: any;
  reveal: any;
  myAnswer?: any;
  me?: any;
  prevRank?: number;
  isHost?: boolean;
  /** Đang gửi/chấm đáp án của chính mình: không được hiện "Hết giờ" dù thông báo hết câu đã tới trước phản hồi. */
  pending?: boolean;
}) {
  if (!question || !reveal) return null;

  const qType: string = question.qType || reveal.qType || 'mcq_single';
  const payload = question.payload || {};
  const counts: number[] = reveal.answerCounts || [];
  const maxCount = Math.max(1, ...counts);

  const rankDelta = prevRank && me?.rank ? prevRank - Number(me.rank) : 0;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
      {/* Personal feedback banner (Player) */}
      {!isHost && myAnswer && (
        <div
          className={`ads-card ${myAnswer.isCorrect ? 'ads-pop-in' : 'ads-shake'}`}
          style={{
            background: myAnswer.isCorrect
              ? 'linear-gradient(135deg, #15803d, #16a34a)'
              : myAnswer.criteriaPassed > 0
                ? 'linear-gradient(135deg, #b45309, #d97706)'
                : 'linear-gradient(135deg, #991b1b, #dc2626)',
            color: '#ffffff',
            border: 'none',
            textAlign: 'center',
          }}
        >
          <div style={{ fontSize: '1.35rem', fontWeight: 800 }}>
            {myAnswer.isCorrect
              ? '🎉 Chính xác!'
              : myAnswer.criteriaPassed > 0
                ? `⚡ Đạt một phần (${myAnswer.criteriaPassed}/${myAnswer.criteriaTotal} tiêu chí)`
                : '💡 Chưa chính xác — Cố gắng câu sau nhé!'}
          </div>
          <div style={{ fontSize: '1.6rem', fontFamily: 'var(--ads-font-mono)', fontWeight: 800, margin: '6px 0' }}>
            +<CountUpNumber value={Number(myAnswer.pointsAwarded || 0)} /> điểm
          </div>
          <div style={{ display: 'flex', justifyContent: 'center', gap: 10, flexWrap: 'wrap', fontSize: 13, opacity: 0.95 }}>
            {myAnswer.streakBonus > 0 && <span>🔥 Thưởng chuỗi: +{myAnswer.streakBonus}</span>}
            {myAnswer.responseMs > 0 && <span>⏱ {(myAnswer.responseMs / 1000).toFixed(2)}s</span>}
            {me?.rank > 0 && (
              <span>
                🏅 Hạng #{me.rank}
                {rankDelta > 0 ? ` (▲ +${rankDelta})` : rankDelta < 0 ? ` (▼ ${rankDelta})` : ''}
              </span>
            )}
          </div>
        </div>
      )}

      {!isHost && !myAnswer && pending && (
        <div className="ads-card" style={{ textAlign: 'center', background: 'rgba(15,23,42,0.75)', color: '#fff' }}>
          <div style={{ fontWeight: 800, fontSize: '1.1rem' }}>⏳ Đang chấm đáp án của bạn…</div>
        </div>
      )}
      {!isHost && !myAnswer && !pending && (
        <div className="ads-card" style={{ textAlign: 'center', background: 'rgba(15,23,42,0.75)', color: '#fff' }}>
          <div style={{ fontWeight: 800, fontSize: '1.1rem' }}>⏰ Hết giờ — Bạn chưa kịp nộp câu này</div>
        </div>
      )}

      {/* Type-specific REVEAL */}
      <div className="ads-card">
        {(qType === 'mcq_single' || qType === 'mcq_multi' || qType === 'true_false') && (
          <div>
            <div style={{ fontWeight: 800, marginBottom: 12 }}>Phân bố lựa chọn &amp; Đáp án đúng</div>
            {/* Animated distribution columns */}
            <div style={{ display: 'flex', alignItems: 'flex-end', gap: 10, height: 110, marginBottom: 14, padding: '8px 4px', background: 'var(--ads-surface-2)', borderRadius: 12 }}>
              {(payload.options || []).map((_: string, idx: number) => {
                const c = counts[idx] || 0;
                const hPct = Math.max(8, Math.round((c / maxCount) * 84));
                const isOk = (reveal.correctIndices || []).includes(idx);
                return (
                  <div key={idx} style={{ flex: 1, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'flex-end', height: '100%' }}>
                    <span style={{ fontSize: 12, fontWeight: 800, marginBottom: 4 }}>{c}</span>
                    <div
                      style={{
                        width: '72%',
                        height: `${hPct}%`,
                        borderRadius: '8px 8px 4px 4px',
                        background: BAR_COLORS[idx % BAR_COLORS.length],
                        opacity: isOk ? 1 : 0.42,
                        transition: 'height 0.55s cubic-bezier(0.34, 1.56, 0.64, 1)',
                        border: isOk ? '2px solid #22c55e' : 'none',
                      }}
                    />
                  </div>
                );
              })}
            </div>

            {/* Option tiles with check / player badge / multi missing-extra */}
            <div className="ads-ans-grid">
              {(payload.options || []).map((opt: string, idx: number) => {
                const isOk = (reveal.correctIndices || []).includes(idx);
                const myIdxList: number[] = Array.isArray(myAnswer?.answer?.indices)
                  ? myAnswer.answer.indices
                  : typeof myAnswer?.answer?.index === 'number'
                    ? [myAnswer.answer.index]
                    : [];
                const picked = myIdxList.includes(idx);
                let multiTag = '';
                if (qType === 'mcq_multi' && !isHost && myAnswer) {
                  if (isOk && !picked) multiTag = ' (Thiếu)';
                  else if (!isOk && picked) multiTag = ' (Chọn thừa)';
                }
                return (
                  <div
                    key={idx}
                    className={`ads-ans-tile ${ANSWER_THEME[idx % 6].key} ${isOk ? 'correct-glow' : 'dimmed'}`}
                    style={{ cursor: 'default', minHeight: 58 }}
                  >
                    <span className="ads-shape-badge">
                      <AnswerShapeIcon index={idx} size={20} />
                    </span>
                    <span style={{ flex: 1 }}>
                      {opt}
                      {multiTag && <span style={{ fontSize: 12, opacity: 0.9 }}>{multiTag}</span>}
                    </span>
                    {picked && (
                      <span style={{ fontSize: 12, background: 'rgba(0,0,0,0.35)', padding: '3px 8px', borderRadius: 999 }}>
                        Bạn chọn
                      </span>
                    )}
                    {isOk && <span style={{ fontSize: 18 }}>✓</span>}
                  </div>
                );
              })}
            </div>
          </div>
        )}

        {qType === 'short_text' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            <div style={{ fontWeight: 800 }}>Đáp án được chấp nhận</div>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
              {(reveal.acceptedAnswers || []).map((ans: string, i: number) => (
                <span key={i} className="pill ok" style={{ fontFamily: 'var(--ads-font-mono)', fontSize: 14 }}>
                  ✓ {ans}
                </span>
              ))}
            </div>
            {!isHost && myAnswer?.answer?.text && (
              <div style={{ padding: '10px 12px', borderRadius: 10, background: 'var(--ads-surface-2)' }}>
                Câu trả lời của bạn: <strong style={{ fontFamily: 'var(--ads-font-mono)' }}>{myAnswer.answer.text}</strong>{' '}
                {myAnswer.isCorrect ? <span className="pill ok">Đúng</span> : <span className="pill bad">Chưa đúng</span>}
              </div>
            )}
            {isHost && Array.isArray(reveal.topWrongAnswers) && reveal.topWrongAnswers.length > 0 && (
              <div>
                <div style={{ fontSize: 13, fontWeight: 700, color: 'var(--ads-muted)', marginBottom: 6 }}>
                  Đáp án sai phổ biến nhất:
                </div>
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                  {reveal.topWrongAnswers.map((w: any, i: number) => (
                    <span key={i} className="pill bad">
                      "{w.text}" ({w.count} người)
                    </span>
                  ))}
                </div>
              </div>
            )}
          </div>
        )}

        {qType === 'order' && (
          <div style={{ display: 'grid', gridTemplateColumns: !isHost && Array.isArray(myAnswer?.answer?.order) ? 'repeat(auto-fit, minmax(220px, 1fr))' : '1fr', gap: 12 }}>
            <div>
              <div style={{ fontWeight: 800, marginBottom: 8 }}>Thứ tự đúng</div>
              {(reveal.correctOrder || []).map((item: string, idx: number) => (
                <div
                  key={idx}
                  className="ads-pop-in"
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: 10,
                    padding: '9px 12px',
                    borderRadius: 10,
                    background: 'rgba(21, 128, 61, 0.12)',
                    border: '1.5px solid #16a34a',
                    marginBottom: 6,
                    fontWeight: 600,
                  }}
                >
                  <span className="pill ok">#{idx + 1}</span>
                  <span>{item}</span>
                </div>
              ))}
            </div>
            {!isHost && Array.isArray(myAnswer?.answer?.order) && (
              <div>
                <div style={{ fontWeight: 800, marginBottom: 8 }}>Thứ tự của bạn</div>
                {myAnswer.answer.order.map((item: string, idx: number) => {
                  const match = (reveal.correctOrder || [])[idx] === item;
                  return (
                    <div
                      key={idx}
                      style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: 10,
                        padding: '9px 12px',
                        borderRadius: 10,
                        background: match ? 'rgba(21, 128, 61, 0.1)' : 'rgba(220, 38, 38, 0.1)',
                        border: `1.5px solid ${match ? '#16a34a' : '#dc2626'}`,
                        marginBottom: 6,
                        fontWeight: 600,
                      }}
                    >
                      <span>{match ? '✓' : '✕'}</span>
                      <span>{item}</span>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        )}

        {qType === 'excel_task' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            <div style={{ fontWeight: 800 }}>Kết quả thực hành Excel</div>
            {reveal.expectedFormula && (
              <div style={{ padding: '10px 12px', borderRadius: 10, background: 'var(--ads-surface-2)', fontFamily: 'var(--ads-font-mono)', fontSize: 13 }}>
                <strong>Đáp án / Công thức mẫu:</strong> {reveal.expectedFormula}
              </div>
            )}
            {Array.isArray(reveal.criteriaLabels) && reveal.criteriaLabels.length > 0 && (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                {reveal.criteriaLabels.map((lbl: string, idx: number) => {
                  const passedAll = myAnswer?.isCorrect;
                  const passedCount = Number(myAnswer?.criteriaPassed || 0);
                  const ok = passedAll || (!isHost && idx < passedCount);
                  return (
                    <div
                      key={idx}
                      style={{
                        display: 'flex',
                        alignItems: 'center',
                        gap: 8,
                        padding: '8px 10px',
                        borderRadius: 10,
                        background: 'var(--ads-surface-2)',
                        fontSize: 14,
                      }}
                    >
                      <span>{isHost ? '📌' : ok ? '✅' : '❌'}</span>
                      <span>{lbl}</span>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        )}

        {/* Universal stats & explanation */}
        <div style={{ marginTop: 14, paddingTop: 12, borderTop: '1px solid var(--ads-border)', display: 'flex', flexDirection: 'column', gap: 10 }}>
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
            <span className="pill warn">
              Tỉ lệ đúng toàn phòng: <strong>{reveal.correctRate ?? 0}%</strong>
            </span>
            {reveal.fastestPlayer && (
              <div style={{ display: 'flex', alignItems: 'center', gap: 8, fontSize: 13, fontWeight: 700 }}>
                <span>⚡ Nhanh nhất:</span>
                <AvatarBadge avatar={reveal.fastestPlayer.avatar} size={26} />
                <span>{reveal.fastestPlayer.nickname}</span>
                <span className="muted">({(reveal.fastestPlayer.responseMs / 1000).toFixed(2)}s)</span>
              </div>
            )}
          </div>
          {reveal.explanation && (
            <div style={{ padding: '10px 14px', borderRadius: 12, background: 'var(--ads-surface-2)', fontSize: 14 }}>
              <strong>💡 Giải thích:</strong> {reveal.explanation}
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
