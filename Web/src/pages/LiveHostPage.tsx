import React, { useEffect, useRef, useState } from 'react';
import { API_BASE, apiFetch, getStoredToken } from '../api/client';
import { LiveWsClient } from '../api/ws';
import { AvatarBadge } from '../components/AvatarPicker';
import { PodiumAndBadges } from '../components/PodiumAndConfetti';
import { ANSWER_THEME, AnswerShapeIcon } from '../components/quiz/AnswerShapes';
import { CountdownOverlay } from '../components/quiz/CountdownOverlay';
import { LeaderboardAnimated } from '../components/quiz/LeaderboardAnimated';
import { ModeVisuals } from '../components/quiz/ModeVisuals';
import { QrCodeBox } from '../components/quiz/QrCodeBox';
import { RevealPanel } from '../components/quiz/RevealPanel';
import { ScoreDecayBar } from '../components/quiz/ScoreDecayBar';
import { playVictoryFanfare, startLobbyMusic, stopLobbyMusic } from '../utils/sound';

export function LiveHostPage() {
  const [examSets, setExamSets] = useState<any[]>([]);
  const [presets, setPresets] = useState<Record<string, any>>({});
  const [modes, setModes] = useState<any[]>([]);
  const [examSetId, setExamSetId] = useState('');
  const [roomType, setRoomType] = useState<'live_quiz' | 'practice_live'>('live_quiz');
  const [title, setTitle] = useState('Live Quiz — Đấu trường');
  const [mode, setMode] = useState('classic');
  const [preset, setPreset] = useState('classic');
  const [questionTimeSec, setQuestionTimeSec] = useState(25);
  const [countdownSec, setCountdownSec] = useState(3);
  const [introSec, setIntroSec] = useState(3);
  const [teamCount, setTeamCount] = useState(2);
  const [teamScoring, setTeamScoring] = useState<'avg' | 'sum'>('avg');
  const [eliminatePerRound, setEliminatePerRound] = useState(1);
  const [officialMode, setOfficialMode] = useState(false);
  const [allowLateJoin, setAllowLateJoin] = useState(true);

  const [roomId, setRoomId] = useState(() => sessionStorage.getItem('ep_host_room_id') || '');
  const [hostToken, setHostToken] = useState(() => sessionStorage.getItem('ep_host_token') || '');
  const [state, setState] = useState<any | null>(null);
  const [wsStatus, setWsStatus] = useState('closed');
  const [serverOffsetMs, setServerOffsetMs] = useState(0);
  const [lobbyMusic, setLobbyMusic] = useState(false);
  const [report, setReport] = useState<any | null>(null);
  const [activeRooms, setActiveRooms] = useState<any[]>([]);
  const [projectorScale, setProjectorScale] = useState(1);
  const [err, setErr] = useState('');
  const wsRef = useRef<LiveWsClient | null>(null);

  // Sets that match the chosen room type. The selected id must always be one of these,
  // otherwise the dropdown shows one set while a different (invalid) one is submitted.
  const visibleSets = examSets.filter((es) =>
    roomType === 'practice_live' ? es.contentKind === 'practice' : (es.contentKind || 'quiz') === 'quiz',
  );
  useEffect(() => {
    if (visibleSets.length === 0) {
      if (examSetId) setExamSetId('');
    } else if (!visibleSets.some((es) => es.id === examSetId)) {
      setExamSetId(visibleSets[0].id);
    }
  }, [examSets, roomType, examSetId]);

  useEffect(() => {
    Promise.all([
      apiFetch<any[]>('/api/lms/exam-sets'),
      apiFetch<any>('/api/live/presets'),
      apiFetch<any[]>('/api/live/rooms').catch(() => []),
    ])
      .then(([es, pr, rms]) => {
        setExamSets(es);
        const pre = sessionStorage.getItem('ep_host_selected_set');
        const preSet = pre ? es.find((x) => x.id === pre) : null;
        if (preSet) {
          // Coming from the exam-set list: open the room type that matches the set's content.
          if (preSet.contentKind === 'practice') {
            setRoomType('practice_live');
            setTitle('Excel Practice Live — Thực hành Add-in');
          }
          setExamSetId(preSet.id);
          sessionStorage.removeItem('ep_host_selected_set');
        }
        setPresets(pr.presets || {});
        setModes(pr.modes || []);
        setActiveRooms((rms || []).filter((r) => r.status !== 'finished'));
      })
      .catch((e) => setErr(e.message));
  }, []);

  useEffect(() => {
    if (!roomId) return;
    const tok = hostToken || getStoredToken();
    if (!tok) return;
    const client = new LiveWsClient(
      roomId,
      tok,
      (env) => {
        setServerOffsetMs(client.serverOffsetMs);
        if (env.event === 'room_state') setState(env.data);
        else if (env.event === 'player_joined') {
          setState((s: any) => (s ? { ...s, players: env.data.players, playerCount: env.data.playerCount } : s));
        } else if (env.event === 'player_connection') {
          setState((s: any) => (s ? { ...s, onlinePlayerIds: env.data.onlinePlayerIds } : s));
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
          setState((s: any) =>
            s ? { ...s, paused: true, pausedRemainingMs: env.data.remainingMs } : s,
          );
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
          setState((s: any) =>
            s
              ? {
                  ...s,
                  status: 'reveal',
                  paused: false,
                  reveal: env.data.reveal,
                  leaderboard: env.data.leaderboard,
                  modeSummary: env.data.modeSummary ?? s.modeSummary,
                }
              : s,
          );
        } else if (env.event === 'leaderboard_toggled') {
          setState((s: any) =>
            s ? { ...s, status: env.data.status, leaderboard: env.data.leaderboard } : s,
          );
        } else if (env.event === 'leaderboard_update') {
          setState((s: any) =>
            s ? { ...s, leaderboard: env.data.leaderboard, modeSummary: env.data.modeSummary ?? s.modeSummary } : s,
          );
        } else if (env.event === 'contest_ended') {
          stopLobbyMusic();
          setLobbyMusic(false);
          playVictoryFanfare();
          setState((s: any) =>
            s ? { ...s, status: 'finished', leaderboard: env.data.leaderboard, badges: env.data.badges } : s,
          );
        }
      },
      setWsStatus,
    );
    wsRef.current = client;
    client.connect();
    return () => {
      client.close();
      stopLobbyMusic();
    };
  }, [roomId, hostToken]);

  async function hostAction(
    action: 'start' | 'next' | 'lock' | 'finish' | 'pause' | 'resume' | 'skip' | 'leaderboard' | 'pvp-next-round',
  ) {
    setErr('');
    try {
      const res = await apiFetch(`/api/live/rooms/${roomId}/${action}`, {
        method: 'POST',
        headers: hostToken ? { Authorization: `Bearer ${hostToken}` } : undefined,
      });
      setState(res);
    } catch (e: any) {
      setErr(e.message);
    }
  }

  // Keyboard shortcuts for Host: Space = Start/Next, E = Lock/End current question
  useEffect(() => {
    if (!roomId || !state) return;
    const onKeyDown = (e: KeyboardEvent) => {
      const tag = (e.target as HTMLElement)?.tagName;
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;
      if (e.code === 'Space') {
        if (state.status === 'lobby') {
          e.preventDefault();
          hostAction('start');
        } else if (state.status === 'reveal' || state.status === 'leaderboard') {
          e.preventDefault();
          hostAction('next');
        }
      } else if ((e.key === 'e' || e.key === 'E') && (state.status === 'question' || state.status === 'intro')) {
        e.preventDefault();
        hostAction('lock');
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [roomId, state?.status]);

  async function createRoom(e: React.FormEvent) {
    e.preventDefault();
    setErr('');
    try {
      const res = await apiFetch<any>('/api/live/rooms', {
        method: 'POST',
        body: JSON.stringify({
          examSetId,
          title,
          mode,
          roomType,
          officialMode,
          allowLateJoin,
          settings: {
            preset,
            questionTimeSec,
            countdownSec,
            introSec,
            teamCount,
            teamScoring,
            eliminatePerRound,
          },
        }),
      });
      setRoomId(res.roomId);
      setHostToken(res.hostToken);
      sessionStorage.setItem('ep_host_room_id', res.roomId);
      sessionStorage.setItem('ep_host_token', res.hostToken);
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function assignTeamsAuto() {
    const players: any[] = state?.players || [];
    const assignments: Record<string, string> = {};
    players.forEach((p, idx) => {
      assignments[p.id] = `T${(idx % teamCount) + 1}`;
    });
    try {
      const res = await apiFetch(`/api/live/rooms/${roomId}/teams`, {
        method: 'POST',
        headers: hostToken ? { Authorization: `Bearer ${hostToken}` } : undefined,
        body: JSON.stringify({ assignments }),
      });
      setState(res);
    } catch (e: any) {
      setErr(e.message);
    }
  }

  async function loadReport() {
    const tok = hostToken || getStoredToken();
    const res = await apiFetch(`/api/live/rooms/${roomId}/report`, {
      headers: tok ? { Authorization: `Bearer ${tok}` } : undefined,
    });
    setReport(res);
  }

  async function downloadCsv() {
    const tok = hostToken || getStoredToken();
    const res = await fetch(`${API_BASE}/api/live/rooms/${roomId}/report.csv`, {
      headers: tok ? { Authorization: `Bearer ${tok}` } : undefined,
    });
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `bao-cao-tran-${state?.pin || roomId}.csv`;
    a.click();
  }

  async function downloadXlsx() {
    const tok = hostToken || getStoredToken();
    const res = await fetch(`${API_BASE}/api/live/rooms/${roomId}/report.xlsx`, {
      headers: tok ? { Authorization: `Bearer ${tok}` } : undefined,
    });
    if (!res.ok) {
      setErr('Không xuất được file Excel (kiểm tra EXPRACTICE_CLI trên server)');
      return;
    }
    const blob = await res.blob();
    const a = document.createElement('a');
    a.href = URL.createObjectURL(blob);
    a.download = `bao-cao-tran-${state?.pin || roomId}.xlsx`;
    a.click();
  }

  if (!roomId || !state) {
    return (
      <div className="container" style={{ maxWidth: 740 }}>
        <div className="page-header">
          <div>
            <h2>Tổ chức phòng Thi đấu Live Quiz</h2>
            <p className="page-sub">Tạo phòng lấy mã PIN 6 số &amp; QR để học viên tham gia trực tiếp.</p>
          </div>
        </div>
        <div className="card">
          {err && <div className="alert err">{err}</div>}
          <form onSubmit={createRoom}>
            <div style={{ display: 'flex', gap: 10, marginBottom: 14 }}>
              <button
                type="button"
                className={`ads-btn-3d ${roomType === 'live_quiz' ? 'blue' : 'ghost'}`}
                style={{
                  flex: 1,
                  color: roomType === 'live_quiz' ? '#fff' : 'var(--ads-ink)',
                  borderColor: 'var(--ads-border)',
                }}
                onClick={() => {
                  setRoomType('live_quiz');
                  setTitle('Live Quiz — Đấu trường');
                  const first = examSets.find((es) => (es.contentKind || 'quiz') === 'quiz');
                  setExamSetId(first ? first.id : '');
                }}
              >
                🎯 Live Quiz (Câu hỏi Quiz trên Web)
              </button>
              <button
                type="button"
                className={`ads-btn-3d ${roomType === 'practice_live' ? 'green' : 'ghost'}`}
                style={{
                  flex: 1,
                  color: roomType === 'practice_live' ? '#fff' : 'var(--ads-ink)',
                  borderColor: 'var(--ads-border)',
                }}
                onClick={() => {
                  setRoomType('practice_live');
                  setTitle('Excel Practice Live — Thực hành Add-in');
                  const first = examSets.find((es) => es.contentKind === 'practice');
                  setExamSetId(first ? first.id : '');
                }}
              >
                📊 Excel Practice Live (Thực hành trên Add-in)
              </button>
            </div>
            <label className="field">
              <span>Tên phòng đấu</span>
              <input value={title} onChange={(e) => setTitle(e.target.value)} required />
            </label>
            <div className="row">
              <label className="field" style={{ flex: 1 }}>
                <span>Chế độ chơi</span>
                <select value={mode} onChange={(e) => setMode(e.target.value)}>
                  {(modes.length > 0
                    ? modes
                    : [
                        { id: 'classic', name: 'Cổ điển (Classic)' },
                        { id: 'self_paced', name: 'Tự chọn nhịp (Self-paced)' },
                        { id: 'team_pk', name: 'PK Đồng đội' },
                        { id: 'pvp_1v1', name: 'PvP 1v1 (Đối kháng)' },
                        { id: 'race', name: 'Đua tiến độ (Track)' },
                        { id: 'survival', name: 'Sinh tồn (Loại trực tiếp)' },
                      ]
                  ).map((m) => (
                    <option key={m.id} value={m.id}>
                      {m.name}
                    </option>
                  ))}
                </select>
              </label>
              <label className="field" style={{ flex: 1 }}>
                <span>Bộ đề ({roomType === 'practice_live' ? 'Thực hành Excel' : 'Quiz'})</span>
                <select value={examSetId} onChange={(e) => setExamSetId(e.target.value)} required>
                  {visibleSets.length === 0 && (
                    <option value="">
                      {roomType === 'practice_live' ? 'Chưa có bộ đề thực hành nào' : 'Chưa có bộ đề quiz nào'}
                    </option>
                  )}
                  {visibleSets.map((es) => (
                    <option key={es.id} value={es.id}>
                      {es.title} ({es.items?.length ?? 0} câu)
                    </option>
                  ))}
                </select>
              </label>
            </div>

            <div className="row">
              <label className="field" style={{ flex: 1 }}>
                <span>Chính sách tính điểm</span>
                <select value={preset} onChange={(e) => setPreset(e.target.value)}>
                  <option value="classic">Cổ điển (1000đ, tốc độ 50%, chuỗi +100)</option>
                  <option value="fair">Công bằng (ít phụ thuộc tốc độ 85%)</option>
                  <option value="speed">Tốc độ cao (ưu tiên trả lời cực nhanh)</option>
                </select>
              </label>
              <label className="field" style={{ width: 130 }}>
                <span>Giây / câu</span>
                <input
                  type="number"
                  min={5}
                  max={180}
                  value={questionTimeSec}
                  onChange={(e) => setQuestionTimeSec(Number(e.target.value))}
                />
              </label>
              <label className="field" style={{ width: 120 }}>
                <span>Đếm ngược</span>
                <input type="number" min={0} max={5} value={countdownSec} onChange={(e) => setCountdownSec(Number(e.target.value))} />
              </label>
              <label className="field" style={{ width: 120 }}>
                <span>Đọc đề (s)</span>
                <input type="number" min={0} max={10} value={introSec} onChange={(e) => setIntroSec(Number(e.target.value))} />
              </label>
            </div>

            {mode === 'team_pk' && (
              <div className="row">
                <label className="field" style={{ flex: 1 }}>
                  <span>Số đội</span>
                  <input type="number" min={2} max={4} value={teamCount} onChange={(e) => setTeamCount(Number(e.target.value))} />
                </label>
                <label className="field" style={{ flex: 1 }}>
                  <span>Cách tính điểm đội</span>
                  <select value={teamScoring} onChange={(e) => setTeamScoring(e.target.value as any)}>
                    <option value="avg">Trung bình thành viên</option>
                    <option value="sum">Tổng điểm toàn đội</option>
                  </select>
                </label>
              </div>
            )}

            {mode === 'survival' && (
              <label className="field">
                <span>Số người bị loại mỗi câu</span>
                <input type="number" min={1} max={5} value={eliminatePerRound} onChange={(e) => setEliminatePerRound(Number(e.target.value))} />
              </label>
            )}

            <label className="row" style={{ marginBottom: 10 }}>
              <input style={{ width: 'auto' }} type="checkbox" checked={officialMode} onChange={(e) => setOfficialMode(e.target.checked)} />
              <span>Chế độ Thi chính thức (bắt buộc nhập Họ tên + MSSV)</span>
            </label>
            <label className="row" style={{ marginBottom: 16 }}>
              <input style={{ width: 'auto' }} type="checkbox" checked={allowLateJoin} onChange={(e) => setAllowLateJoin(e.target.checked)} />
              <span>Cho phép học sinh vào muộn khi trận đã bắt đầu</span>
            </label>
            <button className="ads-btn-3d green" disabled={!examSetId}>
              Tạo phòng &amp; Lấy mã PIN
            </button>
          </form>
        </div>

        {activeRooms.length > 0 && (
          <div className="card" style={{ marginTop: 16 }}>
            <h3 style={{ marginTop: 0 }}>Phòng đang mở ({activeRooms.length})</h3>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              {activeRooms.map((r) => (
                <div
                  key={r.id}
                  className="row"
                  style={{
                    justifyContent: 'space-between',
                    alignItems: 'center',
                    padding: '10px 12px',
                    background: 'var(--ads-surface-2, #f8fafc)',
                    borderRadius: 12,
                  }}
                >
                  <div>
                    <div style={{ fontWeight: 700 }}>{r.title}</div>
                    <div className="muted" style={{ fontSize: 13 }}>
                      PIN: <strong>{r.pin}</strong> · Chế độ: {r.mode} · Trạng thái: {r.status}
                    </div>
                  </div>
                  <button
                    type="button"
                    className="ads-btn-3d blue"
                    style={{ padding: '9px 16px', fontSize: 14 }}
                    onClick={() => {
                      setRoomId(r.id);
                      setHostToken('');
                      sessionStorage.setItem('ep_host_room_id', r.id);
                      sessionStorage.removeItem('ep_host_token');
                    }}
                  >
                    Vào điều khiển
                  </button>
                </div>
              ))}
            </div>
          </div>
        )}
      </div>
    );
  }

  const joinUrl = typeof window !== 'undefined' ? `${window.location.origin}/?pin=${state.pin}` : `PIN:${state.pin}`;
  const onlineCount = (state.onlinePlayerIds || []).length || state.playerCount || 0;
  const settings = state.settings || {};
  const isPractical = state.question?.qType === 'excel_task';

  return (
    <div className="ads-arena">
      <div className="ads-geo-bg" aria-hidden="true">
        <div className="ads-geo-shape s1" />
        <div className="ads-geo-shape s2" />
        <div className="ads-geo-shape s3" />
      </div>

      <div
        className="container"
        style={{
          position: 'relative',
          zIndex: 2,
          maxWidth: 1080,
          transform: projectorScale !== 1 ? `scale(${projectorScale})` : undefined,
          transformOrigin: 'top center',
        }}
      >
        {/* Top Host Control Bar */}
        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10, marginBottom: 14 }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
            <span className="pill ok" style={{ background: 'rgba(255,255,255,0.16)', color: '#fff' }}>
              PIN: <strong style={{ fontFamily: 'var(--ads-font-mono)' }}>{state.pin}</strong>
            </span>
            <span className="pill" style={{ background: 'rgba(255,255,255,0.14)', color: '#fff' }}>
              {state.mode} · {state.playerCount} người chơi
            </span>
            <span className={`pill ${wsStatus === 'connected' ? 'ok' : 'warn'}`}>WS: {wsStatus}</span>
            {(state as any).roomType === 'practice_live' && (
              <button
                type="button"
                className="pill"
                style={{ background: 'rgba(255,255,255,0.14)', color: '#fff', cursor: 'pointer', border: 0 }}
                title="Học viên nhập địa chỉ này vào ô Máy chủ trong add-in (không phải địa chỉ trang web)"
                onClick={() => navigator.clipboard?.writeText(API_BASE)}
              >
                Máy chủ add-in: {API_BASE} · sao chép
              </button>
            )}
          </div>

          <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
            <button
              className="ads-btn-3d ghost"
              style={{ padding: '7px 12px', fontSize: 13 }}
              onClick={() => setProjectorScale((s) => (s >= 1.1 ? 0.9 : s < 1 ? 1 : 1.15))}
              title="Thu nhỏ / Phóng to màn chiếu"
            >
              🔍 {Math.round(projectorScale * 100)}%
            </button>
            <button
              className="ads-btn-3d ghost"
              style={{ padding: '7px 12px', fontSize: 13 }}
              onClick={() => {
                if (lobbyMusic) {
                  stopLobbyMusic();
                  setLobbyMusic(false);
                } else {
                  startLobbyMusic();
                  setLobbyMusic(true);
                }
              }}
            >
              {lobbyMusic ? '🔇 Tắt nhạc' : '🎵 Nhạc nền'}
            </button>
            <button
              className="ads-btn-3d ghost"
              style={{ padding: '7px 12px', fontSize: 13 }}
              onClick={() => {
                sessionStorage.removeItem('ep_host_room_id');
                sessionStorage.removeItem('ep_host_token');
                setRoomId('');
                setState(null);
                setReport(null);
              }}
            >
              Thoát phòng
            </button>
          </div>
        </div>

        {err && <div className="alert err">{err}</div>}
        {wsStatus === 'reconnecting' && (
          <div className="alert warn">Mất kết nối WebSocket — đang tự động kết nối lại...</div>
        )}

        {/* LOBBY */}
        {state.status === 'lobby' && (
          <div className="ads-card" style={{ textAlign: 'center', background: 'rgba(15, 23, 42, 0.72)', color: '#fff', border: '1px solid rgba(255,255,255,0.16)' }}>
            <div style={{ display: 'flex', justifyContent: 'center', alignItems: 'center', gap: 28, flexWrap: 'wrap', marginBottom: 18 }}>
              <div>
                <div style={{ fontSize: 14, opacity: 0.8 }}>Tham gia bằng mã PIN tại màn hình chính</div>
                <div className="ads-pin-huge">{state.pin}</div>
                <div style={{ fontSize: 15, fontWeight: 700, marginTop: 4 }}>{state.title}</div>
              </div>
              <QrCodeBox value={joinUrl} size={136} />
            </div>

            <div style={{ display: 'flex', justifyContent: 'center', gap: 10, flexWrap: 'wrap', marginBottom: 18 }}>
              <button className="ads-btn-3d green" onClick={() => hostAction('start')} disabled={state.playerCount === 0}>
                🚀 Bắt đầu (Space) · {state.playerCount} người chơi
              </button>
              {state.mode === 'team_pk' && (
                <button className="ads-btn-3d blue" onClick={assignTeamsAuto}>
                  Chia {teamCount} đội tự động
                </button>
              )}
              {state.mode === 'pvp_1v1' && (
                <button
                  className="ads-btn-3d blue"
                  onClick={() =>
                    apiFetch(`/api/live/rooms/${roomId}/pvp-pairings`, {
                      method: 'POST',
                      headers: hostToken ? { Authorization: `Bearer ${hostToken}` } : undefined,
                      body: JSON.stringify({}),
                    }).then(setState)
                  }
                >
                  Ghép cặp PvP 1v1
                </button>
              )}
            </div>

            <div style={{ display: 'flex', flexWrap: 'wrap', justifyContent: 'center', gap: 10 }}>
              {(state.players || []).map((p: any) => (
                <div
                  key={p.id}
                  className="ads-pop-in"
                  style={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: 8,
                    padding: '6px 12px',
                    borderRadius: 999,
                    background: 'rgba(255,255,255,0.14)',
                    fontWeight: 700,
                  }}
                >
                  <AvatarBadge avatar={p.avatar} size={28} />
                  <span>{p.nickname}</span>
                  {p.teamId && <span className="pill ok">{p.teamId}</span>}
                </div>
              ))}
              {state.playerCount === 0 && <div style={{ opacity: 0.75 }}>Đang chờ thí sinh nhập mã PIN tham gia...</div>}
            </div>
          </div>
        )}

        {/* COUNTDOWN 3-2-1 */}
        {state.status === 'countdown' && (
          <CountdownOverlay
            countdownEndsAt={state.countdownEndsAt}
            serverOffsetMs={serverOffsetMs}
            title={state.title}
            paused={Boolean(state.paused)}
          />
        )}

        {/* INTRO (Read question before options unlock) */}
        {state.status === 'intro' && state.question && (
          <div className="ads-card ads-pop-in" style={{ textAlign: 'center', padding: 32 }}>
            <div className="pill warn" style={{ marginBottom: 12 }}>
              Câu {state.currentIndex + 1} / {state.questionCount} · Đọc kỹ đề bài...
            </div>
            <h2 style={{ fontSize: 'clamp(1.35rem, 3vw, 2rem)', margin: '8px 0 16px' }}>
              {state.question.payload?.prompt || state.question.title}
            </h2>
            {state.question.payload?.imageUrl && (
              <img
                src={state.question.payload.imageUrl}
                alt={state.question.payload.imageAlt || 'Hình minh họa câu hỏi'}
                style={{ maxWidth: 420, width: '100%', borderRadius: 14, margin: '0 auto 14px', display: 'block' }}
              />
            )}
            <div style={{ display: 'flex', justifyContent: 'center', gap: 10, marginTop: 12 }}>
              <button className="ads-btn-3d amber" onClick={() => hostAction(state.paused ? 'resume' : 'pause')}>
                {state.paused ? '▶ Tiếp tục' : '⏸ Tạm dừng'}
              </button>
              <button className="ads-btn-3d red" onClick={() => hostAction('skip')}>
                ⏭ Bỏ qua câu
              </button>
            </div>
          </div>
        )}

        {/* ANSWERING */}
        {state.status === 'question' && state.question && (
          <div>
            <ScoreDecayBar
              questionStartedAt={state.questionStartedAt}
              questionEndsAt={state.questionEndsAt}
              serverOffsetMs={serverOffsetMs}
              basePoints={state.question.points || settings.basePoints || 1000}
              minSpeedRatio={isPractical ? settings.practicalMinSpeedRatio ?? 0.8 : settings.minSpeedRatio ?? 0.5}
              paused={Boolean(state.paused)}
              pausedRemainingMs={state.pausedRemainingMs}
              isPractical={isPractical}
              tickSound={true}
            />

            <div className="ads-card" style={{ marginBottom: 14 }}>
              <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10, marginBottom: 12 }}>
                <span className="pill">
                  Câu {state.currentIndex + 1} / {state.questionCount} · {state.question.qType}
                </span>
                <span className="pill ok" style={{ fontSize: 15 }}>
                  Đã trả lời: <strong>{state.answeredCount} / {onlineCount}</strong>
                </span>
              </div>

              <h2 style={{ fontSize: 'clamp(1.25rem, 2.8vw, 1.85rem)', margin: '4px 0 14px' }}>
                {state.question.payload?.prompt || state.question.title}
              </h2>

              {state.question.payload?.imageUrl && (
                <img
                  src={state.question.payload.imageUrl}
                  alt={state.question.payload.imageAlt || 'Hình minh họa câu hỏi'}
                  style={{ maxWidth: 420, width: '100%', borderRadius: 14, margin: '0 auto 14px', display: 'block' }}
                />
              )}

              {Array.isArray(state.question.payload?.options) && (
                <div className="ads-ans-grid">
                  {state.question.payload.options.map((opt: string, idx: number) => (
                    <div key={idx} className={`ads-ans-tile ${ANSWER_THEME[idx % 6].key}`} style={{ cursor: 'default' }}>
                      <span className="ads-shape-badge">
                        <AnswerShapeIcon index={idx} size={22} />
                      </span>
                      <span>{opt}</span>
                    </div>
                  ))}
                </div>
              )}

              {state.question.qType === 'order' && Array.isArray(state.question.payload?.items) && (
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                  {state.question.payload.items.map((it: string, i: number) => (
                    <span key={i} className="pill">
                      {it}
                    </span>
                  ))}
                </div>
              )}

              {isPractical && (
                <div className="alert warn" style={{ marginTop: 10 }}>
                  Thí sinh đang thực hành trên sheet <strong>{state.question.payload?.sheet}</strong> trong Excel Add-in.
                </div>
              )}

              {/* Host Controls */}
              <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginTop: 16 }}>
                <button className="ads-btn-3d red" onClick={() => hostAction('lock')}>
                  ⏹ Kết thúc câu hỏi (E)
                </button>
                <button className="ads-btn-3d amber" onClick={() => hostAction(state.paused ? 'resume' : 'pause')}>
                  {state.paused ? '▶ Tiếp tục' : '⏸ Tạm dừng'}
                </button>
                <button className="ads-btn-3d ghost" style={{ color: 'var(--ads-ink)', borderColor: 'var(--ads-border)' }} onClick={() => hostAction('skip')}>
                  ⏭ Bỏ qua câu
                </button>
                <button className="ads-btn-3d ghost" style={{ color: 'var(--ads-bad)', borderColor: 'var(--ads-bad)' }} onClick={() => hostAction('finish')}>
                  🏁 Kết thúc trận
                </button>
              </div>
            </div>

            <ModeVisuals mode={state.mode} summary={state.modeSummary} />
          </div>
        )}

        {/* REVEAL / LEADERBOARD */}
        {(state.status === 'reveal' || state.status === 'leaderboard') && state.question && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10 }}>
              <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap' }}>
                <button className="ads-btn-3d green" onClick={() => hostAction('next')}>
                  {state.currentIndex + 1 >= state.questionCount ? '🏆 Xem Podium chung cuộc (Space)' : '➡ Câu tiếp theo (Space)'}
                </button>
                <button className="ads-btn-3d blue" onClick={() => hostAction('leaderboard')}>
                  {state.status === 'leaderboard' ? '📊 Hiện đáp án' : '🏅 Hiện Bảng xếp hạng'}
                </button>
                {state.mode === 'pvp_1v1' && (
                  <button className="ads-btn-3d amber" onClick={() => hostAction('pvp-next-round')}>
                    Vòng PvP kế tiếp
                  </button>
                )}
              </div>
              <button className="ads-btn-3d red" onClick={() => hostAction('finish')}>
                🏁 Kết thúc trận
              </button>
            </div>

            <ModeVisuals mode={state.mode} summary={state.modeSummary} />

            {state.status === 'reveal' ? (
              <RevealPanel question={state.question} reveal={state.reveal} isHost={true} />
            ) : (
              <LeaderboardAnimated leaderboard={state.leaderboard || []} maxRows={5} projector />
            )}
          </div>
        )}

        {/* FINISHED / PODIUM */}
        {state.status === 'finished' && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <PodiumAndBadges leaderboard={state.leaderboard || []} badges={state.badges || []} />
            <div className="ads-card">
              <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', marginBottom: 14 }}>
                <button className="ads-btn-3d blue" onClick={loadReport}>
                  📊 Xem báo cáo chi tiết
                </button>
                <button className="ads-btn-3d green" onClick={downloadXlsx}>
                  📗 Xuất Excel (.xlsx)
                </button>
                <button className="ads-btn-3d amber" onClick={downloadCsv}>
                  ⬇ Xuất CSV kết quả
                </button>
              </div>
              {report && (
                <div>
                  <h4>Phân tích từng câu (sắp xếp theo độ khó)</h4>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                    {(report.questionStats || []).map((qs: any) => (
                      <div key={qs.index} style={{ padding: '8px 12px', borderRadius: 10, background: 'var(--ads-surface-2)' }}>
                        <strong>Câu {qs.index + 1}:</strong> {qs.title} — Tỉ lệ đúng: <strong>{qs.correctRate}%</strong> (
                        {qs.correctCount}/{qs.attempts}) · TB {(qs.avgResponseMs / 1000).toFixed(1)}s
                      </div>
                    ))}
                  </div>
                </div>
              )}
            </div>
          </div>
        )}
      </div>
    </div>
  );
}
