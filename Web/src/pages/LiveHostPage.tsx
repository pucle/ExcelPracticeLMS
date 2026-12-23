import React, { useEffect, useRef, useState } from 'react';
import '../styles/arena.css';
import { API_BASE, apiFetch, getStoredToken, wakeServer } from '../api/client';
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
import { ssDel, ssGet, ssSet } from '../utils/storage';
import { EmptyState, PageHeader } from '../components/ui/ui';
import { HelpTip } from '../components/HelpTutorial';

type LiveSubject = 'neutral' | 'excel' | 'word' | 'powerpoint';

const HOST_SUBJECTS: { id: LiveSubject; label: string; prefix: string }[] = [
  { id: 'neutral', label: 'MOS 3 môn', prefix: 'MOS Live Quiz' },
  { id: 'excel', label: 'Excel · MO-210', prefix: 'MOS Excel MO-210' },
  { id: 'word', label: 'Word · MO-110', prefix: 'MOS Word MO-110' },
  { id: 'powerpoint', label: 'PowerPoint · MO-310', prefix: 'MOS PowerPoint MO-310' },
];

function detectHostSubject(text?: string): LiveSubject {
  const s = (text || '').toLowerCase();
  if (s.includes('word') || s.includes('mo-110') || s.includes('mo110')) return 'word';
  if (s.includes('powerpoint') || s.includes('ppt') || s.includes('mo-310') || s.includes('mo310')) return 'powerpoint';
  if (s.includes('excel') || s.includes('mo-210') || s.includes('mo210')) return 'excel';
  return 'neutral';
}

export function LiveHostPage() {
  const [examSets, setExamSets] = useState<any[]>([]);
  const [presets, setPresets] = useState<Record<string, any>>({});
  const [modes, setModes] = useState<any[]>([]);
  const [examSetId, setExamSetId] = useState('');
  const [roomType, setRoomType] = useState<'live_quiz' | 'practice_live'>('live_quiz');
  const [liveSubject, setLiveSubject] = useState<LiveSubject>('neutral');
  const [title, setTitle] = useState('MOS Live Quiz — Đấu trường');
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

  const [roomId, setRoomId] = useState(() => ssGet('mp_host_room_id', 'ep_host_room_id') || '');
  const [hostToken, setHostToken] = useState(() => ssGet('mp_host_token', 'ep_host_token') || '');
  const [state, setState] = useState<any | null>(null);
  const [wsStatus, setWsStatus] = useState('closed');
  const [serverOffsetMs, setServerOffsetMs] = useState(0);
  const [lobbyMusic, setLobbyMusic] = useState(false);
  const [report, setReport] = useState<any | null>(null);
  const [activeRooms, setActiveRooms] = useState<any[]>([]);
  const [projectorScale, setProjectorScale] = useState(1);
  const [err, setErr] = useState('');
  const [quizTemplates, setQuizTemplates] = useState<any[]>([]);
  const [addinTemplates, setAddinTemplates] = useState<any[]>([]);
  const [cloningTpl, setCloningTpl] = useState('');
  const wsRef = useRef<LiveWsClient | null>(null);

  async function reloadExamSets() {
    // Staff can access /api/lms/exam-sets; students (and staff) can access /api/lms/self/exam-sets
    const [staffSets, selfSets] = await Promise.all([
      apiFetch<any[]>('/api/lms/exam-sets').catch(() => []),
      apiFetch<any[]>('/api/lms/self/exam-sets').catch(() => []),
    ]);
    const map = new Map<string, any>();
    for (const s of [...(staffSets || []), ...(selfSets || [])]) {
      const norm = {
        ...s,
        contentKind: s.contentKind || s.settings?.contentKind || (s.mode === 'practice' ? 'practice' : 'quiz'),
      };
      map.set(norm.id, norm);
    }
    const merged = Array.from(map.values());
    setExamSets(merged);
    return merged;
  }

  async function quickCloneTemplate(kind: 'quiz' | 'addin', tpl: any) {
    setCloningTpl(tpl.id);
    setErr('');
    try {
      const url = kind === 'quiz'
        ? `/api/lms/self/quiz-templates/${encodeURIComponent(tpl.id)}/clone`
        : `/api/lms/self/addin-templates/${encodeURIComponent(tpl.id)}/clone`;
      const res = await apiFetch<any>(url, { method: 'POST' });
      const merged = await reloadExamSets();
      setRoomType(kind === 'addin' ? 'practice_live' : 'live_quiz');
      if (tpl.app) setLiveSubject(tpl.app);
      setTitle(res.title || tpl.title);
      if (res.examSetId) setExamSetId(res.examSetId);
      else if (merged.length > 0) setExamSetId(merged[0].id);
    } catch (e: any) {
      setErr(e.message || 'Không thể nhân bản đề mẫu.');
    } finally {
      setCloningTpl('');
    }
  }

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
    // Host chủ động đánh thức máy chủ ngay khi mở trang Tổ chức thi đấu
    wakeServer();
    Promise.all([
      reloadExamSets(),
      apiFetch<any>('/api/live/presets'),
      apiFetch<any[]>('/api/live/rooms').catch(() => []),
      apiFetch<any>('/api/lms/self/quiz-templates').catch(() => ({ templates: [] })),
      apiFetch<any>('/api/lms/self/addin-templates').catch(() => ({ sampleExams: [] })),
    ])
      .then(([es, pr, rms, qt, at]) => {
        setQuizTemplates(qt?.templates || []);
        setAddinTemplates(at?.sampleExams || []);
        const pre = ssGet('mp_host_selected_set', 'ep_host_selected_set');
        const preSet = pre ? es.find((x) => x.id === pre) : null;
        if (preSet) {
          // Coming from the exam-set list: open the room type that matches the set's content.
          if (preSet.contentKind === 'practice') {
            setRoomType('practice_live');
            setTitle('MOS Practice Live — Thực hành Add-in');
          }
          setExamSetId(preSet.id);
          ssDel('mp_host_selected_set', 'ep_host_selected_set');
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
      ssSet('mp_host_room_id', res.roomId);
      ssSet('mp_host_token', res.hostToken);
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
    const modeOptions =
      modes.length > 0
        ? modes
        : [
            { id: 'classic', name: 'Cổ điển (Classic)' },
            { id: 'self_paced', name: 'Tự chọn nhịp' },
            { id: 'team_pk', name: 'PK Đồng đội' },
            { id: 'pvp_1v1', name: 'PvP 1v1' },
            { id: 'race', name: 'Đua tiến độ' },
            { id: 'survival', name: 'Sinh tồn' },
          ];
    return (
      <div className="container" style={{ maxWidth: 1120 }}>
        <PageHeader
          title="Tổ chức phòng Thi đấu MOS Live"
          sub="Chọn môn MOS (Excel · Word · PowerPoint), chế độ thi đấu và tạo mã PIN 6 số kèm QR chiếu lên màn hình lớp."
        />
        <div className="ads-host-grid">
          <div className="card">
            {err && <div className="alert err">{err}</div>}
            <form onSubmit={createRoom}>
              <div style={{ fontSize: 13, fontWeight: 700, marginBottom: 8 }}>1. Chọn môn &amp; giao diện phòng thi</div>
              <div className="ads-subj-bar">
                {HOST_SUBJECTS.map((s) => (
                  <button
                    key={s.id}
                    type="button"
                    className={`ads-subj-btn ${s.id} ${liveSubject === s.id ? 'active' : ''}`}
                    onClick={() => {
                      setLiveSubject(s.id);
                      setTitle(`${s.prefix} — ${roomType === 'practice_live' ? 'Thực hành Office' : 'Live Quiz'}`);
                    }}
                  >
                    {s.label}
                  </button>
                ))}
              </div>

              <div style={{ fontSize: 13, fontWeight: 700, marginBottom: 8 }}>2. Hình thức phòng</div>
              <div className="ads-type-cards">
                <button
                  type="button"
                  className={`ads-type-card ${roomType === 'live_quiz' ? 'active' : ''}`}
                  onClick={() => {
                    setRoomType('live_quiz');
                    const cur = HOST_SUBJECTS.find((x) => x.id === liveSubject) || HOST_SUBJECTS[0];
                    setTitle(`${cur.prefix} — Live Quiz`);
                    const first = examSets.find((es) => (es.contentKind || 'quiz') === 'quiz');
                    setExamSetId(first ? first.id : '');
                  }}
                >
                  <b>Live Quiz (Trắc nghiệm trên Web)</b>
                  <span>Phù hợp chiếu máy chiếu, điện thoại &amp; laptop — thanh điểm giảm dần kiểu Kahoot.</span>
                </button>
                <button
                  type="button"
                  className={`ads-type-card ${roomType === 'practice_live' ? 'active' : ''}`}
                  onClick={() => {
                    setRoomType('practice_live');
                    const cur = HOST_SUBJECTS.find((x) => x.id === liveSubject) || HOST_SUBJECTS[0];
                    setTitle(`${cur.prefix} — Thực hành Office`);
                    const first = examSets.find((es) => es.contentKind === 'practice');
                    setExamSetId(first ? first.id : '');
                  }}
                >
                  <b>MOS Practice Live (Thực hành Office)</b>
                  <span>Học sinh làm bài trực tiếp trên Excel / Word / PowerPoint thật qua Add-in &amp; Desktop.</span>
                </button>
              </div>

              <div className="two">
                <label className="field">
                  <span>Tên phòng đấu</span>
                  <input value={title} onChange={(e) => setTitle(e.target.value)} required />
                </label>
                <label className="field">
                  <span style={{ display: 'inline-flex', alignItems: 'center', gap: 6 }}>
                    Bộ đề ({roomType === 'practice_live' ? 'Thực hành MOS' : 'Live Quiz'})
                    <HelpTip topic="live" label="Hướng dẫn tạo phòng Live Quiz & Live Add-in" />
                  </span>
                  <select value={examSetId} onChange={(e) => setExamSetId(e.target.value)} required>
                    {visibleSets.length === 0 && (
                      <option value="">
                        {roomType === 'practice_live' ? 'Chưa có bộ đề thực hành — bấm đề mẫu bên dưới' : 'Chưa có bộ đề quiz — bấm đề mẫu bên dưới'}
                      </option>
                    )}
                    {visibleSets.map((es) => (
                      <option key={es.id} value={es.id}>
                        {es.title} ({es.items?.length ?? es.questionCount ?? 0} câu)
                      </option>
                    ))}
                  </select>
                </label>
              </div>

              <div style={{ margin: '6px 0 12px', padding: '10px 12px', borderRadius: 10, border: '1px solid var(--border-subtle)', background: 'var(--bg-subtle)' }}>
                <div style={{ fontSize: 12.5, fontWeight: 700, marginBottom: 6, display: 'flex', alignItems: 'center', gap: 6 }}>
                  <span>⚡ Tạo nhanh từ Đề mẫu 3 môn ({roomType === 'practice_live' ? 'Add-in thực hành' : 'Live Quiz'}):</span>
                </div>
                <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                  {(roomType === 'practice_live'
                    ? addinTemplates.slice(0, 6)
                    : quizTemplates
                  ).map((tpl: any) => (
                    <button
                      key={tpl.id}
                      type="button"
                      className="btn ghost sm"
                      disabled={cloningTpl === tpl.id}
                      onClick={() => quickCloneTemplate(roomType === 'practice_live' ? 'addin' : 'quiz', tpl)}
                    >
                      {cloningTpl === tpl.id ? 'Đang tạo...' : `+ [${(tpl.examCode || tpl.app || 'MOS').toUpperCase()}] ${tpl.title}`}
                    </button>
                  ))}
                </div>
              </div>

              <div style={{ fontSize: 13, fontWeight: 700, margin: '8px 0' }}>3. Chế độ thi đấu</div>
              <div className="ads-mode-grid">
                {modeOptions.map((m) => (
                  <button
                    key={m.id}
                    type="button"
                    className={`ads-mode-chip ${mode === m.id ? 'active' : ''}`}
                    onClick={() => setMode(m.id)}
                  >
                    {m.name}
                  </button>
                ))}
              </div>

              <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
                <label className="field" style={{ flex: 1, minWidth: 220 }}>
                  <span>Chính sách tính điểm</span>
                  <select value={preset} onChange={(e) => setPreset(e.target.value)}>
                    <option value="classic">Cổ điển (1000đ, tốc độ 50%, chuỗi +100)</option>
                    <option value="fair">Công bằng (ít phụ thuộc tốc độ 85%)</option>
                    <option value="speed">Tốc độ cao (ưu tiên trả lời cực nhanh)</option>
                  </select>
                </label>
                <label className="field" style={{ width: 112 }}>
                  <span>Giây / câu</span>
                  <input type="number" min={5} max={180} value={questionTimeSec} onChange={(e) => setQuestionTimeSec(Number(e.target.value))} />
                </label>
                <label className="field" style={{ width: 106 }}>
                  <span>Đếm ngược</span>
                  <input type="number" min={0} max={5} value={countdownSec} onChange={(e) => setCountdownSec(Number(e.target.value))} />
                </label>
                <label className="field" style={{ width: 106 }}>
                  <span>Đọc đề (s)</span>
                  <input type="number" min={0} max={10} value={introSec} onChange={(e) => setIntroSec(Number(e.target.value))} />
                </label>
              </div>

              {mode === 'team_pk' && (
                <div className="two">
                  <label className="field">
                    <span>Số đội</span>
                    <input type="number" min={2} max={4} value={teamCount} onChange={(e) => setTeamCount(Number(e.target.value))} />
                  </label>
                  <label className="field">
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

              <label className="row" style={{ marginBottom: 8 }}>
                <input style={{ width: 'auto' }} type="checkbox" checked={officialMode} onChange={(e) => setOfficialMode(e.target.checked)} />
                <span>Chế độ Thi chính thức (bắt buộc nhập Họ tên + MSSV)</span>
              </label>
              <label className="row" style={{ marginBottom: 16 }}>
                <input style={{ width: 'auto' }} type="checkbox" checked={allowLateJoin} onChange={(e) => setAllowLateJoin(e.target.checked)} />
                <span>Cho phép học sinh vào muộn khi trận đã bắt đầu</span>
              </label>
              <button className="btn lg" disabled={!examSetId} style={{ width: '100%' }}>
                Tạo phòng &amp; Lấy mã PIN chiếu lớp
              </button>
            </form>
          </div>

          <aside className="card">
            <h3 style={{ marginTop: 0, marginBottom: 10 }}>Phòng đang mở ({activeRooms.length})</h3>
            {activeRooms.length === 0 ? (
              <EmptyState
                icon="grid"
                title="Chưa có phòng nào đang chạy"
                hint="Tạo phòng ở khung bên trái để lấy mã PIN 6 số và mã QR cho lớp học."
              />
            ) : (
              <div style={{ display: 'grid', gap: 10 }}>
                {activeRooms.map((r) => (
                  <div
                    key={r.id}
                    style={{
                      padding: '12px',
                      background: 'var(--bg-subtle, rgba(0,0,0,0.03))',
                      border: '1px solid var(--border, #e2e8f0)',
                      borderRadius: 10,
                      display: 'grid',
                      gap: 8,
                    }}
                  >
                    <div style={{ fontWeight: 700 }}>{r.title}</div>
                    <div className="muted small">
                      PIN: <strong>{r.pin}</strong> · {r.mode} · {r.status}
                    </div>
                    <button
                      type="button"
                      className="btn sm"
                      onClick={() => {
                        setRoomId(r.id);
                        setHostToken('');
                        ssSet('mp_host_room_id', r.id);
                        ssDel('mp_host_token', 'ep_host_token');
                      }}
                    >
                      Vào điều khiển phòng
                    </button>
                  </div>
                ))}
              </div>
            )}
          </aside>
        </div>
      </div>
    );
  }

  const joinUrl = typeof window !== 'undefined' ? `${window.location.origin}/?pin=${state.pin}` : `PIN:${state.pin}`;
  const onlineCount = (state.onlinePlayerIds || []).length || state.playerCount || 0;
  const settings = state.settings || {};
  const isPractical = state.question?.qType === 'excel_task';
  const activeSubject = detectHostSubject(`${state.title || ''} ${state.examSetTitle || ''}`) !== 'neutral'
    ? detectHostSubject(`${state.title || ''} ${state.examSetTitle || ''}`)
    : liveSubject;

  return (
    <div className="ads-arena" data-live-subject={activeSubject}>
      <div className="ads-geo-bg" aria-hidden="true" />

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
            <span className={`pill ${wsStatus === 'connected' ? 'ok' : 'warn'}`}>
              {wsStatus === 'connected' ? 'Trực tuyến' : 'Đang kết nối lại…'}
            </span>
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
                ssDel('mp_host_room_id', 'ep_host_room_id');
                ssDel('mp_host_token', 'ep_host_token');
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
