import React, { lazy, Suspense, useEffect, useState } from 'react';
import { apiConfigProblem, getStoredUser, setStoredAuth, UserInfo, wakeServerWithRetry } from './api/client';
import { isSoundEnabled, setSoundEnabled, unlockAudio } from './utils/sound';
import { Avatar, Icon, Skeleton, ToastProvider, useDismiss } from './components/ui/ui';
import { SubjectSwitcher } from './components/SubjectSwitcher';
import { getStoredLang, Lang, setStoredLang, SubjectId, SUBJECT_META } from './utils/i18n';
import { lsGet, lsSet, migrateLegacyStorage, ssSet } from './utils/storage';

const LandingPage = lazy(() => import('./pages/LandingPage').then((m) => ({ default: m.LandingPage })));
const LoginPage = lazy(() => import('./pages/LoginPage').then((m) => ({ default: m.LoginPage })));
const HomePage = lazy(() => import('./pages/HomePage').then((m) => ({ default: m.HomePage })));
const ClassesPage = lazy(() => import('./pages/ClassesPage').then((m) => ({ default: m.ClassesPage })));
const QuestionsPage = lazy(() => import('./pages/QuestionsPage').then((m) => ({ default: m.QuestionsPage })));
const ExamSetsPage = lazy(() => import('./pages/ExamSetsPage').then((m) => ({ default: m.ExamSetsPage })));
const ReportsPage = lazy(() => import('./pages/ReportsPage').then((m) => ({ default: m.ReportsPage })));
const StudentPortalPage = lazy(() => import('./pages/StudentPortalPage').then((m) => ({ default: m.StudentPortalPage })));
const ProfilePage = lazy(() => import('./pages/ProfilePage').then((m) => ({ default: m.ProfilePage })));
const AddinPage = lazy(() => import('./pages/AddinPage').then((m) => ({ default: m.AddinPage })));
const ConnectionDiagnostics = lazy(() => import('./components/ConnectionDiagnostics').then((m) => ({ default: m.ConnectionDiagnostics })));
const LiveHostPage = lazy(() => import('./pages/LiveHostPage').then((m) => ({ default: m.LiveHostPage })));
const LivePlayPage = lazy(() => import('./pages/LivePlayPage').then((m) => ({ default: m.LivePlayPage })));
const DesignSystemPage = lazy(() => import('./pages/DesignSystemPage').then((m) => ({ default: m.DesignSystemPage })));
const SelfStudyPage = lazy(() => import('./pages/SelfStudyPage').then((m) => ({ default: m.SelfStudyPage })));
const OnboardingPage = lazy(() => import('./pages/OnboardingPage').then((m) => ({ default: m.OnboardingPage })));

function PageLoader() {
  return (
    <div className="container" style={{ padding: '32px 16px' }} role="status" aria-label="Đang tải trang">
      <div className="card" style={{ display: 'grid', gap: 14 }}>
        <Skeleton h={26} w="42%" />
        <Skeleton h={14} w="72%" />
        <Skeleton h={120} />
      </div>
    </div>
  );
}

export type Tab =
  | 'landing' | 'home' | 'live-play' | 'live-host' | 'design' | 'classes' | 'questions'
  | 'exams' | 'reports' | 'student' | 'self-study' | 'onboarding' | 'profile' | 'login' | 'addin';

const TAB_SLUG: Record<Exclude<Tab, 'landing'>, string> = {
  home: '/tong-quan',
  classes: '/lop-hoc',
  questions: '/ngan-hang-cau-hoi',
  exams: '/bo-de',
  reports: '/bao-cao',
  student: '/bai-cua-toi',
  'self-study': '/tu-ra-de',
  'live-play': '/thi-dau',
  'live-host': '/to-chuc-thi-dau',
  addin: '/tai-add-in',
  profile: '/ho-so',
  login: '/dang-nhap',
  onboarding: '/bat-dau',
  design: '/design',
};

const TAB_TITLE: Record<Tab, string> = {
  landing: 'MosPractice — Nền tảng luyện thi MOS',
  home: 'Tổng quan — MosPractice',
  classes: 'Lớp học — MosPractice',
  questions: 'Ngân hàng câu hỏi — MosPractice',
  exams: 'Bộ đề — MosPractice',
  reports: 'Báo cáo — MosPractice',
  student: 'Bài của tôi — MosPractice',
  'self-study': 'Tự ra đề & Luyện tập — MosPractice',
  'live-play': 'Thi đấu Live — MosPractice',
  'live-host': 'Tổ chức thi đấu — MosPractice',
  addin: 'Tải Add-in Excel — MosPractice',
  profile: 'Hồ sơ cá nhân — MosPractice',
  login: 'Đăng nhập — MosPractice',
  onboarding: 'Thiết lập tài khoản — MosPractice',
  design: 'Design System — MosPractice',
};

function subjectFromPath(pathname: string): SubjectId {
  const p = pathname.toLowerCase().replace(/\/+$/, '');
  if (p === '/excel') return 'excel';
  if (p === '/word') return 'word';
  if (p === '/powerpoint') return 'powerpoint';
  return 'neutral';
}

function tabFromPath(pathname: string, search: string, u: UserInfo | null): Tab {
  const p = pathname.toLowerCase().replace(/\/+$/, '') || '/';
  if (p === '/design' || (typeof window !== 'undefined' && window.location.hash === '#/design')) return 'design';
  if (new URLSearchParams(search).get('pin')) return 'live-play';
  if (p === '/excel' || p === '/word' || p === '/powerpoint') return 'landing';
  const slugMap: Record<string, Tab> = {
    '/tong-quan': 'home', '/home': 'home',
    '/lop-hoc': 'classes', '/classes': 'classes',
    '/ngan-hang-cau-hoi': 'questions', '/questions': 'questions',
    '/bo-de': 'exams', '/exams': 'exams',
    '/bao-cao': 'reports', '/reports': 'reports',
    '/bai-cua-toi': 'student', '/student': 'student',
    '/tu-ra-de': 'self-study', '/self-study': 'self-study',
    '/thi-dau': 'live-play', '/live': 'live-play',
    '/to-chuc-thi-dau': 'live-host', '/host': 'live-host', '/live-host': 'live-host',
    '/tai-add-in': 'addin', '/addin': 'addin',
    '/ho-so': 'profile', '/profile': 'profile',
    '/dang-nhap': 'login', '/login': 'login',
    '/bat-dau': 'onboarding', '/onboarding': 'onboarding',
  };
  const matched = slugMap[p];
  if (matched) {
    const publicTabs: Tab[] = ['landing', 'live-play', 'addin', 'login', 'design'];
    if (!u && !publicTabs.includes(matched)) return 'login';
    if (u && matched === 'login') return u.role === 'student' ? 'student' : 'home';
    return matched;
  }
  if (!u) return 'landing';
  return u.role === 'student' ? 'student' : 'home';
}

function slugFor(t: Tab, sub: SubjectId): string {
  if (t === 'landing') return SUBJECT_META[sub].path;
  return TAB_SLUG[t];
}

const ROLE_LABEL = { admin: 'Quản trị viên', teacher: 'Giáo viên', student: 'Học viên' } as const;

function BrandMark() {
  return (
    <svg width="32" height="32" viewBox="0 0 64 64" fill="none" aria-hidden="true">
      <rect width="64" height="64" rx="14" fill="var(--primary)" />
      <rect x="11" y="13" width="18" height="18" rx="4.5" fill="#185ABD" stroke="#FFFFFF" strokeWidth="2.2" />
      <rect x="35" y="13" width="18" height="18" rx="4.5" fill="#107C41" stroke="#FFFFFF" strokeWidth="2.2" />
      <rect x="11" y="35" width="18" height="18" rx="4.5" fill="#C43E1C" stroke="#FFFFFF" strokeWidth="2.2" />
      <rect x="35" y="35" width="18" height="18" rx="4.5" fill="#FFFFFF" />
      <path d="M40 44.5L43 47.5L49 40.5" stroke="var(--primary)" strokeWidth="3" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}

export default function App() {
  migrateLegacyStorage();
  const [user, setUser] = useState<UserInfo | null>(() => getStoredUser());
  const [subject, setSubject] = useState<SubjectId>(() =>
    typeof window !== 'undefined' ? subjectFromPath(window.location.pathname) : 'neutral'
  );
  const [lang, setLang] = useState<Lang>(() => getStoredLang());
  const [tab, setTab] = useState<Tab>(() =>
    typeof window !== 'undefined' ? tabFromPath(window.location.pathname, window.location.search, getStoredUser()) : 'landing'
  );
  const [theme, setTheme] = useState<'light' | 'dark'>(() => (lsGet('mp_theme', 'ep_theme') === 'dark' ? 'dark' : 'light'));
  const [fontScale, setFontScale] = useState<'sm' | 'md' | 'lg'>(() => (lsGet('mp_font', 'ep_font') as any) || 'md');
  const [soundOn, setSoundOn] = useState<boolean>(() => isSoundEnabled());
  const [serverUp, setServerUp] = useState<boolean | null>(null);
  const [wakeAttempt, setWakeAttempt] = useState(0);
  const [menuOpen, setMenuOpen] = useState(false);
  const [diagOpen, setDiagOpen] = useState(() => typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('diag') === '1');
  const menuRef = useDismiss(menuOpen, () => setMenuOpen(false));

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
    lsSet('mp_theme', theme);
  }, [theme]);

  useEffect(() => {
    document.documentElement.setAttribute('data-subject', subject);
  }, [subject]);

  useEffect(() => {
    setStoredLang(lang);
    document.documentElement.lang = lang;
  }, [lang]);

  useEffect(() => {
    if (typeof document !== 'undefined') {
      document.title = tab === 'landing' && subject !== 'neutral'
        ? `${SUBJECT_META[subject].nameVi} (${SUBJECT_META[subject].code}) — MosPractice`
        : TAB_TITLE[tab];
    }
  }, [tab, subject]);

  useEffect(() => {
    const onPop = () => {
      const nextSub = subjectFromPath(window.location.pathname);
      setSubject(nextSub);
      setTab(tabFromPath(window.location.pathname, window.location.search, getStoredUser()));
    };
    window.addEventListener('popstate', onPop);
    return () => window.removeEventListener('popstate', onPop);
  }, []);

  function pushSlug(nextTab: Tab, nextSub: SubjectId = subject, querySuffix = '') {
    if (typeof window === 'undefined') return;
    const target = slugFor(nextTab, nextSub) + querySuffix;
    if (window.location.pathname + window.location.search !== target) {
      window.history.pushState({}, '', target);
    }
  }

  function selectSubject(next: SubjectId) {
    setSubject(next);
    if (!user || tab === 'landing') {
      setTab('landing');
      pushSlug('landing', next);
    }
  }

  useEffect(() => {
    const px = fontScale === 'sm' ? '14px' : fontScale === 'lg' ? '18px' : '16px';
    document.documentElement.style.fontSize = px;
    lsSet('mp_font', fontScale);
  }, [fontScale]);

  function retryWake() {
    setServerUp(null);
    setWakeAttempt(1);
    wakeServerWithRetry((n) => setWakeAttempt(n)).then(setServerUp);
  }

  useEffect(() => {
    wakeServerWithRetry((n) => setWakeAttempt(n)).then(setServerUp);
    const onFirstTouch = () => {
      unlockAudio();
      window.removeEventListener('pointerdown', onFirstTouch);
    };
    window.addEventListener('pointerdown', onFirstTouch, { passive: true });
    return () => window.removeEventListener('pointerdown', onFirstTouch);
  }, []);

  function onLoggedIn(u: UserInfo, onboardingRequired = false) {
    setUser(u);
    const nextTab: Tab = onboardingRequired ? 'onboarding' : (u.role === 'student' ? 'student' : 'home');
    setTab(nextTab);
    pushSlug(nextTab);
  }

  function logout() {
    setStoredAuth('', null);
    setUser(null);
    setMenuOpen(false);
    setSubject('neutral');
    setTab('landing');
    pushSlug('landing', 'neutral');
  }

  function go(t: Tab) {
    setTab(t);
    setMenuOpen(false);
    pushSlug(t);
    window.scrollTo({ top: 0 });
  }

  function goWithPin(pin: string) {
    setTab('live-play');
    setMenuOpen(false);
    pushSlug('live-play', subject, pin ? `?pin=${encodeURIComponent(pin)}` : '');
    window.scrollTo({ top: 0 });
  }

  const isStaff = Boolean(user && (user.role === 'admin' || user.role === 'teacher'));
  const isArena = tab === 'live-play' || tab === 'design';
  const isPane360 = typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('pane') === '360';

  const mainNav: { id: Tab; label: string; show: boolean }[] = [
    { id: 'home', label: 'Trang chủ', show: isStaff },
    { id: 'classes', label: 'Lớp học', show: isStaff },
    { id: 'questions', label: 'Câu hỏi', show: isStaff },
    { id: 'exams', label: 'Bộ đề', show: isStaff },
    { id: 'reports', label: 'Báo cáo', show: isStaff },
    { id: 'student', label: 'Bài của tôi', show: user?.role === 'student' },
    { id: 'self-study', label: 'Tự ra đề', show: Boolean(user) },
  ];
  const visibleNav = mainNav.filter((i) => i.show);

  const statusText =
    serverUp === true ? 'Máy chủ trực tuyến'
    : serverUp === false ? 'Mất kết nối máy chủ'
    : wakeAttempt > 1 ? `Đang đánh thức máy chủ (lần ${wakeAttempt})` : 'Đang kết nối máy chủ';

  return (
    <ToastProvider>
      <div className="lms-app">
        <a className="skip-link" href="#main">Bỏ qua điều hướng</a>
        <header className="appbar">
          <div className="appbar-inner">
            <div className="row" style={{ gap: 8 }}>
              <button
                className="brand-btn"
                onClick={() => {
                  if (user) {
                    go(user.role === 'student' ? 'student' : 'home');
                  } else {
                    selectSubject('neutral');
                    go('landing');
                  }
                }}
                aria-label="Trang chủ MosPractice"
              >
                <BrandMark />
                <span className="brand-text">
                  <b>MosPractice</b>
                  <small>{lang === 'vi' ? 'Nền tảng luyện thi MOS' : 'MOS Practice Platform'}</small>
                </span>
              </button>
              <SubjectSwitcher subject={subject} lang={lang} onSelect={selectSubject} />
            </div>

            <nav className="appnav" aria-label="Điều hướng chính">
              {visibleNav.map((i) => (
                <button key={i.id} className={tab === i.id ? 'active' : ''} aria-current={tab === i.id ? 'page' : undefined} onClick={() => go(i.id)}>
                  {i.label}
                </button>
              ))}
            </nav>

            <div className="appbar-right">
              <span className={`status-chip ${serverUp === true ? 'ok' : serverUp === false ? 'bad' : 'warn'}`} title={statusText}>
                <span className={`status-dot ${serverUp === true ? 'ok' : serverUp === false ? 'bad' : 'warn'}`} />
                <span className="status-label">{serverUp === true ? 'Trực tuyến' : serverUp === false ? 'Mất kết nối' : 'Đang kết nối'}</span>
              </span>

              <button
                type="button"
                className="btn ghost sm"
                onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
                aria-label={lang === 'vi' ? 'Switch to English' : 'Chuyển sang Tiếng Việt'}
                title={lang === 'vi' ? 'Switch to English' : 'Chuyển sang Tiếng Việt'}
              >
                {lang === 'vi' ? 'VI' : 'EN'}
              </button>

              <button className={`btn ghost ${tab === 'live-play' ? 'is-on' : ''}`} onClick={() => go('live-play')}>
                <Icon name="grid" size={16} /> <span className="hide-sm">{lang === 'vi' ? 'Nhập PIN' : 'Join PIN'}</span>
              </button>
              {!user && (
                <button className={`btn ghost ${tab === 'addin' ? 'is-on' : ''}`} onClick={() => go('addin')}>
                  <Icon name="download" size={16} /> <span className="hide-sm">Tải add-in</span>
                </button>
              )}
              {isStaff && (
                <button className={`btn live ${tab === 'live-host' ? 'is-on' : ''}`} onClick={() => go('live-host')}>
                  <Icon name="bolt" size={16} /> <span className="hide-sm">Tổ chức thi đấu</span>
                </button>
              )}

              {user ? (
                <div className="usermenu" ref={menuRef}>
                  <button className="user-btn" aria-haspopup="menu" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)}>
                    <Avatar name={user.displayName} size={34} />
                    <span className="user-meta">
                      <b>{user.displayName}</b>
                      <small>{ROLE_LABEL[user.role]}{user.studentCode ? ` · ${user.studentCode}` : ''}</small>
                    </span>
                    <Icon name="chevron" size={16} />
                  </button>
                  {menuOpen && (
                    <div className="menu" role="menu">
                      <div className="menu-head">
                        <Avatar name={user.displayName} size={40} />
                        <div>
                          <b>{user.displayName}</b>
                          <small>{ROLE_LABEL[user.role]}</small>
                        </div>
                      </div>
                      <button role="menuitem" className="menu-item" onClick={() => go('profile')}>
                        <Icon name="user" /> Hồ sơ cá nhân
                      </button>
                      <button role="menuitem" className="menu-item" onClick={() => go('addin')}>
                        <Icon name="download" /> Tải add-in Excel
                      </button>
                      <div className="menu-sep" />
                      <div className="menu-row">
                        <span>Giao diện</span>
                        <div className="seg">
                          <button className={theme === 'light' ? 'on' : ''} onClick={() => setTheme('light')} aria-label="Sáng"><Icon name="sun" size={15} /></button>
                          <button className={theme === 'dark' ? 'on' : ''} onClick={() => setTheme('dark')} aria-label="Tối"><Icon name="moon" size={15} /></button>
                        </div>
                      </div>
                      <div className="menu-row">
                        <span>Cỡ chữ</span>
                        <div className="seg">
                          <button className={fontScale === 'sm' ? 'on' : ''} onClick={() => setFontScale('sm')} style={{ fontSize: 11 }} aria-label="Nhỏ">A</button>
                          <button className={fontScale === 'md' ? 'on' : ''} onClick={() => setFontScale('md')} style={{ fontSize: 14 }} aria-label="Vừa">A</button>
                          <button className={fontScale === 'lg' ? 'on' : ''} onClick={() => setFontScale('lg')} style={{ fontSize: 17 }} aria-label="Lớn">A</button>
                        </div>
                      </div>
                      <div className="menu-row">
                        <span>Âm thanh</span>
                        <button
                          className={`switch ${soundOn ? 'on' : ''}`}
                          role="switch"
                          aria-checked={soundOn}
                          aria-label="Âm thanh"
                          onClick={() => { const n = !soundOn; setSoundOn(n); setSoundEnabled(n); }}
                        ><i /></button>
                      </div>
                      <div className="menu-sep" />
                      <button role="menuitem" className="menu-item danger" onClick={logout}>
                        <Icon name="logout" /> Đăng xuất
                      </button>
                    </div>
                  )}
                </div>
              ) : (
                <button className="btn" onClick={() => go('login')}>Đăng nhập</button>
              )}
            </div>
          </div>
        </header>

        {serverUp !== true && (() => {
          const problem = apiConfigProblem();
          const failed = serverUp === false || Boolean(problem);
          const pct = failed ? 100 : Math.min(92, Math.max(15, wakeAttempt * 16));
          return (
            <div className={`banner ${failed ? 'bad' : 'warn'}`} role="status" style={{ flexWrap: 'wrap', gap: 10 }}>
              <Icon name={failed ? 'alert' : 'clock'} size={16} />
              <div style={{ flex: 1, minWidth: 220 }}>
                <div>
                  {problem
                    ? problem
                    : serverUp === false
                    ? 'Không thể kết nối tới máy chủ. Vui lòng kiểm tra mạng hoặc bấm thử lại.'
                    : wakeAttempt > 1
                    ? `Đang đánh thức máy chủ (lần thử ${wakeAttempt}/6)… Vui lòng đợi trong giây lát.`
                    : 'Đang kết nối tới máy chủ…'}
                </div>
                {!failed && (
                  <div style={{ marginTop: 6, height: 5, borderRadius: 99, background: 'rgba(0,0,0,0.12)', overflow: 'hidden', maxWidth: 340 }}>
                    <div style={{ width: `${pct}%`, height: '100%', background: 'currentColor', transition: 'width 0.4s ease' }} />
                  </div>
                )}
              </div>
              {failed && !problem && (
                <button className="btn sm" onClick={retryWake}>Thử lại ngay</button>
              )}
              {user?.role === 'admin' && (
                <button className="btn sm ghost" onClick={() => setDiagOpen(true)}>Chẩn đoán kết nối</button>
              )}
            </div>
          );
        })()}
        {diagOpen && user?.role === 'admin' && (
          <Suspense fallback={null}>
            <div style={{ padding: '0 14px' }}><ConnectionDiagnostics onClose={() => setDiagOpen(false)} /></div>
          </Suspense>
        )}

        <main id="main" className={isPane360 ? 'ads-pane-360' : undefined}>
          <Suspense fallback={<PageLoader />}>
          {tab === 'landing' && (
            <LandingPage
              subject={subject}
              lang={lang}
              onSelectSubject={selectSubject}
              onLogin={() => go('login')}
              onJoinPin={() => go('live-play')}
              onOpenAddin={() => go('addin')}
            />
          )}
          {tab === 'live-play' && <LivePlayPage compactPane={isPane360} />}
          {tab === 'live-host' && isStaff && <LiveHostPage />}
          {tab === 'design' && <DesignSystemPage onBack={() => setTab('live-play')} />}
          {tab === 'login' && !user && <LoginPage onLoggedIn={onLoggedIn} onJoinPin={() => go('live-play')} />}
          {user && tab === 'onboarding' && (
            <div className="container"><OnboardingPage user={user} onCompleted={(u) => onLoggedIn(u, false)} /></div>
          )}
          {isStaff && tab === 'home' && <div className="container"><HomePage user={user!} onGo={go} onJoinPin={goWithPin} /></div>}
          {isStaff && (tab === 'classes' || tab === 'questions' || tab === 'exams' || tab === 'reports') && (
            <div className="container">
              {tab === 'classes' && <ClassesPage />}
              {tab === 'questions' && <QuestionsPage />}
              {tab === 'exams' && (
                <ExamSetsPage
                  onHostExamSet={(id) => {
                    ssSet('mp_host_selected_set', id);
                    go('live-host');
                  }}
                />
              )}
              {tab === 'reports' && <ReportsPage />}
            </div>
          )}
          {user?.role === 'student' && tab === 'student' && (
            <div className="container">
              <StudentPortalPage
                user={user}
                onOpenAddin={() => go('addin')}
                onOpenSelfStudy={() => go('self-study')}
                onJoinPin={goWithPin}
              />
            </div>
          )}
          {user && tab === 'self-study' && (
            <div className="container">
              <SelfStudyPage
                user={user}
                onHostExamSet={isStaff ? (id) => {
                  ssSet('mp_host_selected_set', id);
                  go('live-host');
                } : undefined}
              />
            </div>
          )}
          {tab === 'addin' && (
            <div className="container"><AddinPage user={user} onGoLive={() => go('live-play')} /></div>
          )}
          {user && tab === 'profile' && (
            <div className="container"><ProfilePage user={user} onUserUpdated={setUser} /></div>
          )}
          </Suspense>
        </main>

        {!isArena && (
          <footer className="appfoot">
            <span>MosPractice · <button className="link" onClick={() => go('addin')}>Tải add-in Excel</button>{user?.role === 'admin' && <> · <button className="link" onClick={() => setDiagOpen(true)}>Chẩn đoán kết nối</button></>}</span>
            <span>Dữ liệu thi và điểm được chấm &amp; lưu trên máy chủ.</span>
          </footer>
        )}
      </div>
    </ToastProvider>
  );
}
