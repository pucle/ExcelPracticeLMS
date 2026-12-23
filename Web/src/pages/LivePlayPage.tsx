import React, { useEffect, useMemo, useRef, useState } from 'react';
import '../styles/arena.css';
import { API_BASE, apiFetch } from '../api/client';
import { LiveWsClient } from '../api/ws';
import { AvatarBadge, AvatarConfig, AvatarPicker } from '../components/AvatarPicker';
import { PodiumAndBadges } from '../components/PodiumAndConfetti';
import { ANSWER_THEME, AnswerShapeIcon } from '../components/quiz/AnswerShapes';
import { CountdownOverlay } from '../components/quiz/CountdownOverlay';
import { LeaderboardAnimated } from '../components/quiz/LeaderboardAnimated';
import { ModeVisuals } from '../components/quiz/ModeVisuals';
import { ExcelLink, excelLinkSupported } from '../components/quiz/ExcelLink';
import { RevealPanel } from '../components/quiz/RevealPanel';
import { ScoreDecayBar } from '../components/quiz/ScoreDecayBar';
import { computeScoreDecaySample, resolveUiPhase } from '../utils/quizState';
import { playCorrect, playLock, playRankUp, playStreak, playVictoryFanfare, playWrong } from '../utils/sound';
import { ssDel, ssGet, ssSet } from '../utils/storage';

const FUN_TIPS = [
  'Mẹo Excel (MO-210): Nhấn F4 khi gõ công thức để chuyển nhanh sang tham chiếu tuyệt đối $A$1!',
  'Mẹo Word (MO-110): Áp dụng Heading 1/2 giúp tự sinh Mục lục (Table of Contents) chỉ bằng 1 cú nhấp!',
  'Mẹo PowerPoint (MO-310): Chỉnh Slide Master để đồng bộ font, logo và chân trang cho mọi slide!',
  'Mẹo tốc độ: Trả lời càng sớm trong thanh điểm giảm dần, điểm thưởng tốc độ & chuỗi càng cao!',
];

type LiveSubject = 'neutral' | 'excel' | 'word' | 'powerpoint';

function detectLiveSubject(text?: string): LiveSubject {
  const s = (text || '').toLowerCase();
  if (s.includes('word') || s.includes('mo-110') || s.includes('mo110')) return 'word';
  if (s.includes('powerpoint') || s.includes('ppt') || s.includes('mo-310') || s.includes('mo310')) return 'powerpoint';
  if (s.includes('excel') || s.includes('mo-210') || s.includes('mo210')) return 'excel';
  return 'neutral';
}

const LIVE_SUBJ_BADGE: Record<LiveSubject, string> = {
  neutral: 'MOS 3 môn',
  excel: 'Excel · MO-210',
  word: 'Word · MO-110',
  powerpoint: 'PowerPoint · MO-310',
};

export function LivePlayPage({ compactPane = false }: { compactPane?: boolean }) {
  const initialPin = useMemo(() => {
    if (typeof window === 'undefined') return '';
    const p = new URLSearchParams(window.location.search).get('pin') || '';
    return p.replace(/\D/g, '').slice(0, 6);
  }, []);

  const [pin, setPin] = useState(initialPin);
  const [nickname, setNickname] = useState('');
  const [studentName, setStudentName] = useState('');
  const [studentCode, setStudentCode] = useState('');
  const [needOfficial, setNeedOfficial] = useState(false);
  const [avatar, setAvatar] = useState<AvatarConfig>({
    character: 'owl',
    accessory: 'none',
    expression: 'happy',
    color: '#4338ca',
  });
  const [joining, setJoining] = useState(false);

  const [roomId, setRoomId] = useState(() => ssGet('mp_play_room_id', 'ep_play_room_id') || '');
  const [playerToken, setPlayerToken] = useState(() => ssGet('mp_play_token', 'ep_play_token') || '');
  const [playerId, setPlayerId] = useState(() => ssGet('mp_play_id', 'ep_play_id') || '');
  const [state, setState] = useState<any | null>(null);
  const [wsStatus, setWsStatus] = useState('closed');
  const [serverOffsetMs, setServerOffsetMs] = useState(0);
  const [hostOnline, setHostOnline] = useState(true);
  const [tabBlurred, setTabBlurred] = useState(false);

  // Answer state
  const [selectedMulti, setSelectedMulti] = useState<number[]>([]);
  const [shortText, setShortText] = useState('');
  const [orderItems, setOrderItems] = useState<string[]>([]);
  const [excelFile, setExcelFile] = useState<File | null>(null);
  const excelHandleRef = useRef<any>(null);        // file Excel đã liên kết (File System Access API)
  const [excelLinked, setExcelLinked] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [hasSubmitted, setHasSubmitted] = useState(false);
  const [lockedPoints, setLockedPoints] = useState<number | undefined>(undefined);
  const [myAnswer, setMyAnswer] = useState<any | null>(null);
  const [prevRank, setPrevRank] = useState<number>(0);
  const [err, setErr] = useState('');

  // While a player is inside a room, give the whole phone screen to the game (hide the site header on small screens).
  const inRoom = Boolean(roomId && playerToken);
  useEffect(() => {
    document.body.classList.toggle('in-game', inRoom);
    return () => document.body.classList.remove('in-game');
  }, [inRoom]);

  const lastQIdxRef = useRef<number>(-1);
  const prevRankRef = useRef<number>(0);

  useEffect(() => {
    const onVis = () => setTabBlurred(document.hidden);
    document.addEventListener('visibilitychange', onVis);
    return () => document.removeEventListener('visibilitychange', onVis);
  }, []);

  function resetQuestionInputs(q: any) {
    setSelectedMulti([]);
    setShortText('');
    setOrderItems(q?.qType === 'order' ? [...(q.payload?.items || [])] : []);
    setExcelFile(null);
    setHasSubmitted(false);
    setLockedPoints(undefined);
    setMyAnswer(null);
    setErr('');
  }

  useEffect(() => {
    if (!roomId || !playerToken) return;
    // Khôi phục ngay trạng thái phòng qua REST khi reload trang (không cần chờ WS mở xong)
    apiFetch<any>(`/api/live/rooms/${roomId}/state`, {
      headers: { Authorization: `Bearer ${playerToken}` },
    })
      .then((d) => {
        setState(d);
        setHostOnline(d.hostOnline !== false);
        if (d.me?.rank) prevRankRef.current = d.me.rank;
        if (d.currentIndex !== lastQIdxRef.current) {
          lastQIdxRef.current = d.currentIndex;
          resetQuestionInputs(d.question);
        }
        if (d.myAnswer) {
          setMyAnswer(d.myAnswer);
          setHasSubmitted(true);
        }
      })
      .catch(() => {
        // Nếu phòng không còn tồn tại / token hết hạn sẽ được xử lý khi WS đóng hoặc người dùng thoát
      });
  }, [roomId, playerToken]);

  useEffect(() => {
    if (!roomId || !playerToken) return;
    const client = new LiveWsClient(
      roomId,
      playerToken,
      (env) => {
        setServerOffsetMs(client.serverOffsetMs);
        if (env.event === 'room_state') {
          const d = env.data;
          setState(d);
          setHostOnline(d.hostOnline !== false);
          if (d.me?.rank) prevRankRef.current = d.me.rank;
          if (d.currentIndex !== lastQIdxRef.current) {
            lastQIdxRef.current = d.currentIndex;
            resetQuestionInputs(d.question);
          }
          if (d.myAnswer) {
            setMyAnswer(d.myAnswer);
            setHasSubmitted(true);
          }
        } else if (env.event === 'host_status') {
          setHostOnline(Boolean(env.data.online));
        } else if (env.event === 'player_joined') {
          setState((s: any) => (s ? { ...s, players: env.data.players, playerCount: env.data.playerCount } : s));
        } else if (env.event === 'countdown_started') {
          setState((s: any) =>
            s
              ? {
                  ...s,
                  status: 'countdown',
                  currentIndex: env.data.index,
                  countdownEndsAt: env.data.countdownEndsAt,
                  paused: false,
                  reveal: null,
                }
              : s,
          );
        } else if (env.event === 'question_intro') {
          lastQIdxRef.current = env.data.index;
          resetQuestionInputs(env.data.question);
          setState((s: any) =>
            s
              ? {
                  ...s,
                  status: 'intro',
                  currentIndex: env.data.index,
                  question: env.data.question,
                  introEndsAt: env.data.introEndsAt,
                  paused: false,
                  reveal: null,
                }
              : s,
          );
        } else if (env.event === 'question_started') {
          if (lastQIdxRef.current !== env.data.index) {
            lastQIdxRef.current = env.data.index;
            resetQuestionInputs(env.data.question);
          }
          setState((s: any) =>
            s
              ? {
                  ...s,
                  status: 'question',
                  currentIndex: env.data.index,
                  question: env.data.question,
                  questionStartedAt: env.data.questionStartedAt,
                  questionEndsAt: env.data.questionEndsAt,
                  answeredCount: 0,
                  paused: false,
                  reveal: null,
                }
              : s,
          );
        } else if (env.event === 'room_paused') {
          setState((s: any) => (s ? { ...s, paused: true, pausedRemainingMs: env.data.remainingMs } : s));
        } else if (env.event === 'room_resumed') {
          setState((s: any) =>
            s
              ? {
                  ...s,
                  paused: false,
                  pausedRemainingMs: 0,
                  questionStartedAt: env.data.questionStartedAt || s.questionStartedAt,
                  questionEndsAt: env.data.questionEndsAt || s.questionEndsAt,
                  countdownEndsAt: env.data.countdownEndsAt || s.countdownEndsAt,
                  introEndsAt: env.data.introEndsAt || s.introEndsAt,
                }
              : s,
          );
        } else if (env.event === 'answer_progress') {
          setState((s: any) =>
            s ? { ...s, answeredCount: env.data.answeredCount, playerCount: env.data.playerCount } : s,
          );
        } else if (env.event === 'question_ended') {
          const oldRank = prevRankRef.current;
          setPrevRank(oldRank);
          const myRow = (env.data.leaderboard || []).find((r: any) => r.id === playerId);
          if (myRow?.rank) prevRankRef.current = myRow.rank;
          const graded = env.data.myAnswer || null;
          if (graded) {
            setMyAnswer(graded);
            if (graded.isCorrect) {
              if ((myRow?.streak || 0) >= 2) playStreak();
              else playCorrect();
              if (oldRank > 0 && myRow?.rank > 0 && myRow.rank < oldRank) playRankUp();
            } else {
              playWrong();
            }
          }
          setState((s: any) =>
            s
              ? {
                  ...s,
                  status: 'reveal',
                  paused: false,
                  reveal: env.data.reveal,
                  leaderboard: env.data.leaderboard,
                  myAnswer: graded || s.myAnswer,
                  me: myRow || s.me,
                  modeSummary: env.data.modeSummary ?? s.modeSummary,
                }
              : s,
          );
        } else if (env.event === 'leaderboard_toggled') {
          setState((s: any) => (s ? { ...s, status: env.data.status, leaderboard: env.data.leaderboard } : s));
        } else if (env.event === 'leaderboard_update') {
          setState((s: any) => {
            if (!s) return s;
            const myRow = (env.data.leaderboard || []).find((r: any) => r.id === playerId);
            return { ...s, leaderboard: env.data.leaderboard, me: myRow || s.me, modeSummary: env.data.modeSummary ?? s.modeSummary };
          });
        } else if (env.event === 'contest_ended') {
          playVictoryFanfare();
          setState((s: any) =>
            s ? { ...s, status: 'finished', leaderboard: env.data.leaderboard, badges: env.data.badges } : s,
          );
        }
      },
      setWsStatus,
    );
    client.connect();
    return () => client.close();
  }, [roomId, playerToken, playerId]);

  async function joinRoom(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    if (pin.length !== 6) {
      setErr('Vui lòng nhập đủ 6 chữ số mã PIN');
      return;
    }
    setJoining(true);
    try {
      const res = await apiFetch<any>('/api/live/rooms/join', {
        method: 'POST',
        body: JSON.stringify({
          pin: pin.trim(),
          nickname: nickname.trim(),
          avatar,
          studentName: studentName.trim(),
          studentCode: studentCode.trim(),
          expectedRoomType: '',
        }),
      });
      setRoomId(res.roomId);
      setPlayerToken(res.playerToken);
      setPlayerId(res.playerId);
      setState(res.state);
      ssSet('mp_play_room_id', res.roomId);
      ssSet('mp_play_token', res.playerToken);
      ssSet('mp_play_id', res.playerId);
    } catch (ex: any) {
      const msg = ex.message || 'Không thể vào phòng';
      if (msg.toLowerCase().includes('họ tên') || msg.toLowerCase().includes('mssv')) {
        setNeedOfficial(true);
      }
      setErr(msg);
    } finally {
      setJoining(false);
    }
  }

  async function submitAnswer(answerPayload: Record<string, any>) {
    if (!state?.question || submitting || hasSubmitted) return;
    setSubmitting(true);
    setErr('');

    const settings = state.settings || {};
    const sample = computeScoreDecaySample({
      questionStartedAt: state.questionStartedAt,
      questionEndsAt: state.questionEndsAt,
      serverOffsetMs,
      basePoints: state.question.points || settings.basePoints || 1000,
      minSpeedRatio: settings.minSpeedRatio ?? 0.5,
      paused: Boolean(state.paused),
      pausedRemainingMs: state.pausedRemainingMs,
    });
    setLockedPoints(sample.potentialPoints);
    playLock();

    try {
      const res = await apiFetch<any>(`/api/live/rooms/${roomId}/answer`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${playerToken}` },
        body: JSON.stringify({
          questionIndex: state.currentIndex,
          answer: answerPayload,
        }),
      });
      setHasSubmitted(true);
      setMyAnswer({ ...res, answer: answerPayload });
      if (!state.isSynchronous && res.nextQuestion) {
        lastQIdxRef.current = res.nextQuestion.index;
        resetQuestionInputs(res.nextQuestion);
        setState((s: any) =>
          s ? { ...s, currentIndex: res.nextQuestion.index, question: res.nextQuestion } : s,
        );
      }
    } catch (ex: any) {
      setLockedPoints(undefined);
      setErr(ex.message);
    } finally {
      setSubmitting(false);
    }
  }

  async function submitPractical(e: React.FormEvent) {
    e.preventDefault();
    if ((!excelFile && !excelHandleRef.current) || !state?.question || submitting || hasSubmitted) return;
    setSubmitting(true);
    setErr('');
    playLock();
    try {
      // Nếu đã liên kết file: đọc lại bản lưu MỚI NHẤT ngay lúc nộp.
      let file: File | null = excelFile;
      if (excelHandleRef.current) {
        try { file = await excelHandleRef.current.getFile(); }
        catch { throw new Error('Không đọc được file đã liên kết. Hãy lưu file trong Excel (Ctrl+S) rồi nộp lại.'); }
      }
      if (!file) throw new Error('Chưa có file bài làm');
      const fd = new FormData();
      fd.append('questionIndex', String(state.currentIndex));
      fd.append('file', file);
      const raw = await fetch(`${API_BASE}/api/live/rooms/${roomId}/answer-practical`, {
        method: 'POST',
        headers: { Authorization: `Bearer ${playerToken}` },
        body: fd,
      });
      const res = await raw.json();
      if (!raw.ok) throw new Error(res.detail || 'Lỗi nộp bài thực hành');
      setHasSubmitted(true);
      setMyAnswer({ ...res, answer: { type: 'excel_task', filename: file.name } });
    } catch (ex: any) {
      setErr(ex.message);
    } finally {
      setSubmitting(false);
    }
  }

  async function downloadWorkbook() {
    const res = await fetch(`${API_BASE}/api/live/rooms/${roomId}/workbook`, {
      headers: { Authorization: `Bearer ${playerToken}` },
    });
    if (!res.ok) {
      setErr('Không tải được file thực hành');
      return;
    }
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `de-thuc-hanh-${state?.pin || roomId}.xlsx`;
    a.click();
  }

  function moveOrder(idx: number, dir: -1 | 1) {
    const next = [...orderItems];
    const target = idx + dir;
    if (target < 0 || target >= next.length) return;
    [next[idx], next[target]] = [next[target], next[idx]];
    setOrderItems(next);
  }

  // JOIN SCREEN
  if (!roomId || !playerToken || !state) {
    return (
      <div className="ads-arena" data-live-subject="neutral">
        <div className="ads-geo-bg" aria-hidden="true" />

        <div className={compactPane ? 'container' : 'ads-join-shell'} style={compactPane ? { maxWidth: 348, position: 'relative', zIndex: 2 } : undefined}>
          {!compactPane && (
            <div className="ads-join-hero">
              <div className="ads-subj-pills">
                <span className="ads-subj-pill excel">Excel · MO-210</span>
                <span className="ads-subj-pill word">Word · MO-110</span>
                <span className="ads-subj-pill powerpoint">PowerPoint · MO-310</span>
              </div>
              <h1>Đấu trường MOS Live Quiz &amp; Practice Live</h1>
              <p>
                Nhập mã PIN 6 số do giáo viên chia sẻ để thi đấu trắc nghiệm tốc độ hoặc thực hành trực tiếp trên Word, Excel, PowerPoint.
              </p>
              <div className="ads-join-features">
                <div className="ads-join-feat">
                  <b>Thanh điểm giảm dần</b>
                  <span>Trả lời chính xác và nhanh tay để giữ chuỗi streak và bứt phá bảng xếp hạng.</span>
                </div>
                <div className="ads-join-feat">
                  <b>Tự khôi phục khi mất mạng</b>
                  <span>Tải lại trang vẫn vào đúng phòng, câu hỏi và điểm số đồng bộ theo máy chủ.</span>
                </div>
                <div className="ads-join-feat">
                  <b>Đa chế độ thi đấu</b>
                  <span>Cổ điển, PK Đồng đội, PvP 1v1, Đua tiến độ và Sinh tồn loại trực tiếp.</span>
                </div>
                <div className="ads-join-feat">
                  <b>Hỗ trợ cả 3 môn MOS</b>
                  <span>Tự đổi giao diện theo đúng môn Excel, Word hoặc PowerPoint của phòng thi.</span>
                </div>
              </div>
            </div>
          )}

          <div className="ads-card ads-pop-in">
            <h2 style={{ marginTop: 0, marginBottom: 4, fontSize: '1.35rem' }}>Vào phòng bằng mã PIN</h2>
            <p className="muted small" style={{ marginTop: 0, marginBottom: 14 }}>
              Không cần đăng nhập — nhập mã PIN 6 số và chọn nhân vật của bạn.
            </p>
            {err && <div className="alert err">{err}</div>}
            <form onSubmit={joinRoom}>
              <label className="field">
                <span>Mã PIN phòng (6 chữ số)</span>
                <input
                  className="ads-pin-input"
                  value={pin}
                  onChange={(e) => setPin(e.target.value.replace(/\D/g, '').slice(0, 6))}
                  inputMode="numeric"
                  placeholder="000000"
                  maxLength={6}
                  required
                />
              </label>

              {/* Mobile-only numeric keypad */}
              <div className="ads-keypad-mobile">
                {['1', '2', '3', '4', '5', '6', '7', '8', '9', 'Xoá', '0', '⌫'].map((k) => (
                  <button
                    key={k}
                    type="button"
                    className="btn secondary"
                    style={{ padding: '8px 0', fontFamily: 'var(--ads-font-mono)', fontWeight: 700 }}
                    onClick={() => {
                      if (k === 'Xoá') setPin('');
                      else if (k === '⌫') setPin((p) => p.slice(0, -1));
                      else setPin((p) => (p.length < 6 ? p + k : p));
                    }}
                  >
                    {k}
                  </button>
                ))}
              </div>

              <label className="field">
                <span>Tên hiển thị (Nickname)</span>
                <input
                  value={nickname}
                  onChange={(e) => setNickname(e.target.value)}
                  placeholder="Ví dụ: Minh Anh"
                  maxLength={24}
                  required
                />
              </label>

              {needOfficial && (
                <div style={{ padding: 10, borderRadius: 12, background: 'var(--ads-surface-2)', marginBottom: 10 }}>
                  <div style={{ fontSize: 12, fontWeight: 700, marginBottom: 6 }}>Phòng thi chính thức yêu cầu:</div>
                  <label className="field">
                    <span>Họ và tên</span>
                    <input value={studentName} onChange={(e) => setStudentName(e.target.value)} required />
                  </label>
                  <label className="field">
                    <span>Mã số sinh viên (MSSV)</span>
                    <input value={studentCode} onChange={(e) => setStudentCode(e.target.value)} required />
                  </label>
                </div>
              )}

              <div style={{ marginBottom: 14 }}>
                <div style={{ fontSize: 13, fontWeight: 700, marginBottom: 6 }}>Chọn nhân vật của bạn</div>
                <AvatarPicker value={avatar} onChange={setAvatar} />
              </div>

              <button className="ads-btn-3d blue" style={{ width: '100%' }} disabled={joining}>
                {joining ? 'Đang vào phòng...' : 'Vào phòng thi đấu'}
              </button>
            </form>
          </div>
        </div>
      </div>
    );
  }

  const phase = resolveUiPhase(state.status, hasSubmitted, Boolean(state.isSynchronous));
  const settings = state.settings || {};
  const q = state.question;
  const isPractical = q?.qType === 'excel_task';
  const tip = FUN_TIPS[(state.currentIndex >= 0 ? state.currentIndex : 0) % FUN_TIPS.length];
  const liveSubject = detectLiveSubject(`${state.title || ''} ${state.examSetTitle || ''}`);

  return (
    <div className="ads-arena" data-live-subject={liveSubject}>
      <div className="ads-geo-bg" aria-hidden="true" />

      <div className="container" style={{ maxWidth: compactPane ? 348 : 780, position: 'relative', zIndex: 2 }}>
        {/* Top Player Status Bar */}
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 8, marginBottom: 12 }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <AvatarBadge avatar={state.me?.avatar || avatar} size={32} />
            <span style={{ fontWeight: 800 }}>{state.me?.nickname || nickname}</span>
            <span className={`ads-subj-pill ${liveSubject}`} style={{ padding: '2px 9px', fontSize: '0.72rem' }}>
              {LIVE_SUBJ_BADGE[liveSubject]}
            </span>
            {(state.me?.streak || 0) >= 2 && <span className="ads-streak-fire">🔥 {state.me.streak}</span>}
          </div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <span className="pill ok" style={{ fontFamily: 'var(--ads-font-mono)', fontWeight: 800 }}>
              {Number(state.me?.score || 0).toLocaleString('vi-VN')} đ
            </span>
            {state.me?.rank > 0 && <span className="pill">#{state.me.rank}</span>}
            <button
              className="ads-btn-3d ghost"
              style={{ padding: '5px 10px', fontSize: 12 }}
              onClick={() => {
                ssDel('mp_play_room_id', 'ep_play_room_id');
                ssDel('mp_play_token', 'ep_play_token');
                ssDel('mp_play_id', 'ep_play_id');
                setRoomId('');
                setPlayerToken('');
                setState(null);
              }}
            >
              Rời
            </button>
          </div>
        </div>

        {/* Edge-case Banners */}
        {wsStatus === 'reconnecting' && (
          <div className="alert warn">Mất kết nối mạng — đang tự động kết nối lại và khôi phục câu hỏi...</div>
        )}
        {!hostOnline && phase !== 'finished' && (
          <div className="alert warn">Chủ phòng tạm mất kết nối — vui lòng chờ trong giây lát...</div>
        )}
        {tabBlurred && phase === 'question' && (
          <div className="alert warn">Lưu ý: Bạn vừa rời khỏi tab thi đấu!</div>
        )}
        {err && <div className="alert err">{err}</div>}

        {/* LOBBY */}
        {phase === 'lobby' && (
          <div className="ads-card ads-pop-in" style={{ textAlign: 'center', padding: 28 }}>
            <AvatarBadge avatar={state.me?.avatar || avatar} size={74} />
            <h2 style={{ margin: '12px 0 4px' }}>Đã vào phòng: {state.title}</h2>
            <p className="muted">Mã PIN: <strong>{state.pin}</strong> · Đang chờ chủ phòng bắt đầu...</p>
            {state.hasWorkbook && (
              <button className="ads-btn-3d blue" style={{ marginTop: 10 }} onClick={downloadWorkbook}>
                📥 Tải file Excel thực hành (.xlsx)
              </button>
            )}
            <div style={{ marginTop: 14, fontSize: 13, color: 'var(--ads-muted)' }}>
              Hiện có {state.playerCount} người chơi trong phòng chờ.
            </div>
          </div>
        )}

        {/* COUNTDOWN */}
        {phase === 'countdown' && (
          <CountdownOverlay
            countdownEndsAt={state.countdownEndsAt}
            serverOffsetMs={serverOffsetMs}
            title={state.title}
            paused={Boolean(state.paused)}
          />
        )}

        {/* INTRO (Read prompt before answering) */}
        {phase === 'intro' && q && (
          <div className="ads-card ads-pop-in" style={{ textAlign: 'center', padding: 26 }}>
            <div className="pill warn" style={{ marginBottom: 10 }}>
              Câu {state.currentIndex + 1} / {state.questionCount} · Đọc đề...
            </div>
            <h3 style={{ margin: '8px 0 14px' }}>{q.payload?.prompt || q.title}</h3>
            {q.payload?.imageUrl && (
              <img
                src={q.payload.imageUrl}
                alt={q.payload.imageAlt || 'Minh họa'}
                style={{ maxWidth: '100%', borderRadius: 12, margin: '0 auto' }}
              />
            )}
            <div className="muted" style={{ marginTop: 12, fontSize: 13 }}>
              Các đáp án sẽ mở sau vài giây...
            </div>
          </div>
        )}

        {/* ANSWERING */}
        {phase === 'question' && q && (
          <div>
            <ScoreDecayBar
              questionStartedAt={state.questionStartedAt}
              questionEndsAt={state.questionEndsAt}
              serverOffsetMs={serverOffsetMs}
              basePoints={q.points || settings.basePoints || 1000}
              minSpeedRatio={isPractical ? settings.practicalMinSpeedRatio ?? 0.8 : settings.minSpeedRatio ?? 0.5}
              locked={hasSubmitted}
              lockedPoints={lockedPoints}
              paused={Boolean(state.paused)}
              pausedRemainingMs={state.pausedRemainingMs}
              isPractical={isPractical}
              tickSound={true}
            />

            <div className="ads-card" style={{ marginBottom: compactPane && isPractical ? 72 : 12 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 10 }}>
                <span className="pill">Câu {state.currentIndex + 1} / {state.questionCount}</span>
                {q.topicTag && <span className="pill ok">{q.topicTag}</span>}
              </div>

              <h3 style={{ margin: '4px 0 14px', fontSize: compactPane ? '1rem' : '1.22rem' }}>
                {q.payload?.prompt || q.title}
              </h3>

              {q.payload?.imageUrl && (
                <img
                  src={q.payload.imageUrl}
                  alt={q.payload.imageAlt || 'Hình minh họa'}
                  style={{ maxWidth: '100%', borderRadius: 12, marginBottom: 14 }}
                />
              )}

              {(q.qType === 'mcq_single' || q.qType === 'true_false') && (
                <div className="ads-ans-grid">
                  {(q.payload?.options || []).map((opt: string, idx: number) => (
                    <button
                      key={idx}
                      type="button"
                      disabled={submitting || Boolean(state.paused)}
                      className={`ads-ans-tile ${ANSWER_THEME[idx % 6].key}`}
                      onClick={() => submitAnswer({ index: idx })}
                    >
                      <span className="ads-shape-badge">
                        <AnswerShapeIcon index={idx} size={22} />
                      </span>
                      <span>{opt}</span>
                    </button>
                  ))}
                </div>
              )}

              {q.qType === 'mcq_multi' && (
                <div>
                  <div className="ads-ans-grid" style={{ marginBottom: 14 }}>
                    {(q.payload?.options || []).map((opt: string, idx: number) => {
                      const picked = selectedMulti.includes(idx);
                      return (
                        <button
                          key={idx}
                          type="button"
                          disabled={submitting || Boolean(state.paused)}
                          className={`ads-ans-tile ${ANSWER_THEME[idx % 6].key} ${picked ? 'selected' : ''}`}
                          onClick={() =>
                            setSelectedMulti((prev) =>
                              prev.includes(idx) ? prev.filter((x) => x !== idx) : [...prev, idx],
                            )
                          }
                        >
                          <span className="ads-shape-badge">
                            <AnswerShapeIcon index={idx} size={22} />
                          </span>
                          <span style={{ flex: 1 }}>{opt}</span>
                          {picked && <span>✓</span>}
                        </button>
                      );
                    })}
                  </div>
                  <button
                    className="ads-btn-3d green"
                    style={{ width: '100%' }}
                    disabled={submitting || selectedMulti.length === 0 || Boolean(state.paused)}
                    onClick={() => submitAnswer({ indices: selectedMulti })}
                  >
                    Nộp {selectedMulti.length} lựa chọn
                  </button>
                </div>
              )}

              {q.qType === 'short_text' && (
                <form
                  onSubmit={(e) => {
                    e.preventDefault();
                    if (shortText.trim()) submitAnswer({ text: shortText.trim() });
                  }}
                >
                  <input
                    value={shortText}
                    onChange={(e) => setShortText(e.target.value)}
                    placeholder="Nhập câu trả lời của bạn..."
                    style={{ fontFamily: 'var(--ads-font-mono)', fontSize: '1.05rem', marginBottom: 12 }}
                    disabled={submitting || Boolean(state.paused)}
                    required
                  />
                  <button className="ads-btn-3d green" style={{ width: '100%' }} disabled={submitting || !shortText.trim()}>
                    Nộp đáp án
                  </button>
                </form>
              )}

              {q.qType === 'order' && (
                <div>
                  {orderItems.map((item, idx) => (
                    <div
                      key={`${item}-${idx}`}
                      style={{
                        display: 'flex',
                        justifyContent: 'space-between',
                        alignItems: 'center',
                        padding: '10px 12px',
                        background: 'var(--ads-surface-2)',
                        borderRadius: 12,
                        marginBottom: 8,
                        gap: 8,
                      }}
                    >
                      <span style={{ fontWeight: 700, fontSize: 14 }}>
                        #{idx + 1} · {item}
                      </span>
                      <div style={{ display: 'flex', gap: 6 }}>
                        <button type="button" className="btn secondary" onClick={() => moveOrder(idx, -1)} disabled={idx === 0}>
                          ▲
                        </button>
                        <button
                          type="button"
                          className="btn secondary"
                          onClick={() => moveOrder(idx, 1)}
                          disabled={idx === orderItems.length - 1}
                        >
                          ▼
                        </button>
                      </div>
                    </div>
                  ))}
                  <button
                    className="ads-btn-3d green"
                    style={{ width: '100%', marginTop: 6 }}
                    disabled={submitting || Boolean(state.paused)}
                    onClick={() => submitAnswer({ order: orderItems })}
                  >
                    Xác nhận thứ tự
                  </button>
                </div>
              )}

              {isPractical && (
                <form id="practical-submit-form" onSubmit={submitPractical}>
                  <div style={{ padding: 12, borderRadius: 12, background: 'var(--ads-surface-2)', marginBottom: 12 }}>
                    <div>Sheet thực hành: <strong>{q.payload?.sheet}</strong></div>
                    {state.hasWorkbook && (
                      <button type="button" className="btn secondary" style={{ marginTop: 8 }} onClick={downloadWorkbook}>
                        📥 Tải lại file đề (.xlsx)
                      </button>
                    )}
                  </div>
                  {excelLinkSupported() ? (
                    <ExcelLink
                      roomId={roomId}
                      playerToken={playerToken}
                      pin={state.pin || ''}
                      sheet={q.payload?.sheet}
                      questionStartedAt={state.questionStartedAt}
                      handleRef={excelHandleRef}
                      onLinkedChange={setExcelLinked}
                    />
                  ) : (
                    <label className="field">
                      <span>Chọn file Excel đã làm (.xlsx). Dùng Chrome hoặc Edge để trang web tự đọc file, không cần chọn lại.</span>
                      <input type="file" accept=".xlsx,.xlsm" onChange={(e) => setExcelFile(e.target.files?.[0] || null)} required />
                    </label>
                  )}
                  {!compactPane && (
                    <button className="ads-btn-3d green" style={{ width: '100%' }} disabled={submitting || (!excelFile && !excelLinked)}>
                      Nộp bài thực hành
                    </button>
                  )}
                </form>
              )}
            </div>

            {compactPane && isPractical && (
              <div className="ads-sticky-footer">
                <button
                  type="submit"
                  form="practical-submit-form"
                  className="ads-btn-3d green"
                  style={{ width: '100%' }}
                  disabled={submitting || (!excelFile && !excelLinked)}
                >
                  {submitting ? 'Đang chấm bài...' : '📤 Nộp bài thực hành'}
                </button>
              </div>
            )}
          </div>
        )}

        {/* LOCKED (Submitted, waiting for others) */}
        {phase === 'locked' && (
          <div>
            <ScoreDecayBar
              questionStartedAt={state.questionStartedAt}
              questionEndsAt={state.questionEndsAt}
              serverOffsetMs={serverOffsetMs}
              basePoints={q?.points || settings.basePoints || 1000}
              minSpeedRatio={settings.minSpeedRatio ?? 0.5}
              locked={true}
              lockedPoints={lockedPoints}
            />
            <div className="ads-card ads-pop-in" style={{ textAlign: 'center', padding: 28 }}>
              <div style={{ fontSize: '2.6rem', marginBottom: 8 }}>🔒</div>
              <h2 style={{ margin: '0 0 8px' }}>Đã khóa đáp án!</h2>
              <p className="muted">
                Đang chờ các người chơi khác hoàn thành ({state.answeredCount}/{state.playerCount})...
              </p>
              <div style={{ marginTop: 16, padding: 12, borderRadius: 12, background: 'var(--ads-surface-2)', fontSize: 13 }}>
                💡 {tip}
              </div>
            </div>
          </div>
        )}

        {/* REVEAL */}
        {phase === 'reveal' && q && (
          <RevealPanel
            question={q}
            reveal={state.reveal}
            myAnswer={myAnswer}
            me={state.me}
            prevRank={prevRank}
            isHost={false}
            pending={submitting}
          />
        )}

        {/* LEADERBOARD */}
        {phase === 'leaderboard' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <ModeVisuals mode={state.mode} summary={state.modeSummary} />
            <LeaderboardAnimated leaderboard={state.leaderboard || []} myId={playerId} prevRank={prevRank} maxRows={5} />
          </div>
        )}

        {/* FINISHED / PODIUM */}
        {phase === 'finished' && (
          <PodiumAndBadges leaderboard={state.leaderboard || []} badges={state.badges || []} />
        )}
      </div>
    </div>
  );
}
