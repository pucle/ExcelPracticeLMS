import React, { lazy, Suspense, useEffect, useState } from 'react';
import { apiConfigProblem, getStoredUser, setStoredAuth, UserInfo, wakeServerWithRetry } from './api/client';
import { isSoundEnabled, setSoundEnabled, unlockAudio } from './utils/sound';
import { Avatar, Icon, Skeleton, ToastProvider, useDismiss } from './components/ui/ui';
import { HelpTip } from './components/HelpTutorial';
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
const CommunityPage = lazy(() => import('./pages/CommunityPage').then((m) => ({ default: m.CommunityPage })));
const AuthoringStudioPage = lazy(() => import('./pages/AuthoringStudioPage').then((m) => ({ default: m.AuthoringStudioPage })));
const OfficeAddinPane = lazy(() => import('./pages/OfficeAddinPane').then((m) => ({ default: m.OfficeAddinPane })));
const AppLoginPage = lazy(() => import('./pages/AppLoginPage').then((m) => ({ default: m.AppLoginPage })));
const AttemptReportPage = lazy(() => import('./pages/AttemptReportPage').then((m) => ({ default: m.AttemptReportPage })));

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
  | 'exams' | 'reports' | 'student' | 'self-study' | 'onboarding' | 'profile' | 'login' | 'addin' | 'community' | 'authoring' | 'addin-pane'
  | 'app-login' | 'device' | 'attempt-report';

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
  community: '/cong-dong',
  authoring: '/soan-de',
  'addin-pane': '/addin-pane',
  'app-login': '/app-login',
  device: '/thiet-bi',
  'attempt-report': '/ket-qua',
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
  addin: 'Tải add-in — MosPractice',
  profile: 'Hồ sơ cá nhân — MosPractice',
  login: 'Đăng nhập — MosPractice',
  onboarding: 'Thiết lập tài khoản — MosPractice',
  design: 'Design System — MosPractice',
  community: 'Cộng đồng MOS — MosPractice',
  authoring: 'Authoring Studio — MosPractice',
  'addin-pane': 'MosPractice Add-in Task Pane',
  'app-login': 'Kết nối ứng dụng MosPractice — MosPractice',
  device: 'Xác nhận thiết bị — MosPractice',
  'attempt-report': 'Báo cáo kết quả bài thi — MosPractice',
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
  if (p.startsWith('/ket-qua')) return 'attempt-report';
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
    '/cong-dong': 'community', '/community': 'community',
    '/soan-de': 'authoring', '/authoring': 'authoring',
    '/addin-pane': 'addin-pane',
    '/app-login': 'app-login',
    '/thiet-bi': 'device', '/device': 'device',
  };
  const matched = slugMap[p];
  if (matched) {
    const publicTabs: Tab[] = ['landing', 'live-play', 'addin', 'login', 'design', 'community', 'addin-pane', 'app-login', 'device'];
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
  const [theme, setTheme] = useState<'light' | 'dark'>(() => {
    if (typeof window !== 'undefined') {
      const q = new URLSearchParams(window.location.search).get('theme');
      if (q === 'dark' || q === 'light') return q;
    }
    return lsGet('mp_theme', 'ep_theme') === 'dark' ? 'dark' : 'light';
  });
  const [fontScale, setFontScale] = useState<'sm' | 'md' | 'lg'>(() => (lsGet('mp_font', 'ep_font') as any) || 'md');
  const [soundOn, setSoundOn] = useState<boolean>(() => isSoundEnabled());
  const [serverUp, setServerUp] = useState<boolean | null>(null);
  const [wakeAttempt, setWakeAttempt] = useState(0);
  const [showWakeToast, setShowWakeToast] = useState(false);
  const [toastDismissed, setToastDismissed] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const [mobileOpen, setMobileOpen] = useState(false);
  const [diagOpen, setDiagOpen] = useState(() => typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('diag') === '1');
  const menuRef = useDismiss(menuOpen, () => setMenuOpen(false));

  useEffect(() => {
    if (serverUp === true) {
      setShowWakeToast(false);
      return;
    }
    if (serverUp === false) {
      setShowWakeToast(true);
      return;
    }
    const timer = window.setTimeout(() => setShowWakeToast(true), 3200);
    return () => window.clearTimeout(timer);
  }, [serverUp]);

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
    lsSet('mp_theme', theme);
  }, [theme]);

  useEffect(() => {
    const effective = (tab === 'login' || tab === 'onboarding') ? 'neutral' : subject;
    document.documentElement.setAttribute('data-subject', effective);
  }, [subject, tab]);

  // Prefetch the most likely next route chunk during browser idle so tab navigation feels instant
  useEffect(() => {
    if (typeof window === 'undefined') return;
    const ric = (window as any).requestIdleCallback || ((fn: () => void) => window.setTimeout(fn, 1200));
    const id = ric(() => {
      if (!user) {
        import('./pages/LoginPage').catch(() => {});
      } else if (user.role === 'student') {
        import('./pages/StudentPortalPage').catch(() => {});
        import('./pages/CommunityPage').catch(() => {});
      } else {
        import('./pages/ReportsPage').catch(() => {});
        import('./pages/ClassesPage').catch(() => {});
      }
    });
    return () => {
      if ((window as any).cancelIdleCallback) (window as any).cancelIdleCallback(id);
      else window.clearTimeout(id);
    };
  }, [user]);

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
    setMobileOpen(false);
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

  const mainNav: { id: Tab; label: string; title: string; icon: string; group: string; show: boolean }[] = [
    // Học & Quản lý
    { id: 'home', label: 'Trang chủ', title: 'Trang chủ tổng quan', icon: 'home', group: 'Quản lý', show: isStaff },
    { id: 'student', label: 'Trang chủ', title: 'Bài của tôi, Study Guide & Tiến độ', icon: 'home', group: 'Học tập', show: user?.role === 'student' },
    { id: 'self-study', label: 'Luyện tập', title: 'Tự ra đề & Luyện tập', icon: 'book', group: 'Học tập', show: user?.role === 'student' },
    { id: 'classes', label: 'Lớp học', title: 'Quản lý lớp học & bài giao', icon: 'users', group: 'Quản lý', show: isStaff },
    // Soạn đề & Ngân hàng
    { id: 'authoring', label: 'Soạn đề', title: 'Authoring Studio (Soạn đề 3 môn)', icon: 'pen', group: 'Soạn đề', show: Boolean(user) },
    { id: 'exams', label: 'Bộ đề', title: 'Ngân hàng bộ đề', icon: 'sets', group: 'Soạn đề', show: isStaff },
    { id: 'questions', label: 'Câu hỏi', title: 'Ngân hàng câu hỏi', icon: 'bank', group: 'Soạn đề', show: isStaff },
    { id: 'reports', label: 'Báo cáo', title: 'Phân tích MOS & Báo cáo lớp', icon: 'chart', group: 'Báo cáo', show: isStaff },
    // Thi đấu & Cộng đồng (promoted from secondary dropdown -> Main Menu!)
    { id: 'live-play', label: 'Nhập PIN', title: 'Nhập mã PIN thi đấu', icon: 'pin', group: 'Thi đấu', show: true },
    { id: 'community', label: 'Cộng đồng', title: 'Cộng đồng & Bảng xếp hạng', icon: 'trophy', group: 'Cộng đồng', show: true },
    // Công cụ & Hồ sơ (promoted from secondary dropdown -> Main Menu!)
    { id: 'addin', label: 'Tải add-in', title: 'Tải add-in cho Excel, Word, PowerPoint', icon: 'download', group: 'Công cụ', show: true },
    { id: 'profile', label: 'Hồ sơ', title: 'Hồ sơ cá nhân', icon: 'user', group: 'Tài khoản', show: Boolean(user) },
  ];
  const visibleNav = mainNav.filter((i) => i.show);

  const statusText =
    serverUp === true ? 'Máy chủ trực tuyến'
    : serverUp === false ? 'Mất kết nối máy chủ'
    : wakeAttempt > 1 ? `Đang đánh thức máy chủ (lần ${wakeAttempt})` : 'Đang kết nối máy chủ';

  if (tab === 'addin-pane') {
    return (
      <ToastProvider>
        <Suspense fallback={<PageLoader />}>
          <OfficeAddinPane />
        </Suspense>
      </ToastProvider>
    );
  }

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
                <button
                  key={i.id}
                  className={tab === i.id ? 'active' : ''}
                  aria-current={tab === i.id ? 'page' : undefined}
                  title={i.title}
                  onClick={() => go(i.id)}
                >
                  <Icon name={i.icon} size={15} />
                  <span>{i.label}</span>
                </button>
              ))}
            </nav>

            <div className="appbar-right">
              {!user && (
                <>
                  <span className="status-mini hide-md" title={statusText} aria-label={statusText}>
                    <span className={`status-dot ${serverUp === true ? 'ok' : serverUp === false ? 'bad' : 'warn'}`} />
                  </span>
                  <button
                    type="button"
                    className="header-icon-btn hide-md"
                    onClick={() => setTheme(theme === 'light' ? 'dark' : 'light')}
                    aria-label={theme === 'light' ? 'Chuyển sang chế độ tối' : 'Chuyển sang chế độ sáng'}
                    title={theme === 'light' ? 'Chế độ tối' : 'Chế độ sáng'}
                  >
                    <Icon name={theme === 'light' ? 'moon' : 'sun'} size={15} />
                  </button>
                  <button
                    type="button"
                    className="header-icon-btn hide-md"
                    style={{ width: 'auto', padding: '0 8px', fontSize: '0.76rem', fontWeight: 700 }}
                    onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}
                    aria-label={lang === 'vi' ? 'Switch to English' : 'Chuyển sang Tiếng Việt'}
                  >
                    {lang === 'vi' ? 'VI' : 'EN'}
                  </button>
                </>
              )}

              <HelpTip topic="overview" label="Mở hướng dẫn sử dụng MosPractice" />

              {user && (
                <>
                  <button
                    className={`btn ghost sm hide-md ${tab === 'app-login' ? 'is-on' : ''}`}
                    onClick={() => go('app-login')}
                    title="Mở ứng dụng MosPractice Desktop và tự động đồng bộ đăng nhập"
                  >
                    <Icon name="download" size={14} /> <span>{lang === 'vi' ? 'Mở ứng dụng' : 'Open App'}</span>
                  </button>
                  <button className={`btn live sm hide-md ${tab === 'live-host' ? 'is-on' : ''}`} onClick={() => go('live-host')}>
                    <Icon name="bolt" size={15} /> <span>{lang === 'vi' ? 'Tổ chức thi đấu' : 'Host Live'}</span>
                  </button>
                </>
              )}

              {user ? (
                <div className="usermenu" ref={menuRef}>
                  <button className="user-btn" aria-haspopup="menu" aria-expanded={menuOpen} onClick={() => setMenuOpen(!menuOpen)} title={statusText}>
                    <span style={{ position: 'relative', display: 'inline-flex' }}>
                      <Avatar name={user.displayName} size={32} />
                      <span
                        className={`status-dot ${serverUp === true ? 'ok' : serverUp === false ? 'bad' : 'warn'}`}
                        style={{ position: 'absolute', right: -1, bottom: -1, border: '2px solid var(--bg-surface)' }}
                      />
                    </span>
                    <span className="user-meta hide-md">
                      <b>{user.displayName}</b>
                      <small>{ROLE_LABEL[user.role]}{user.studentCode ? ` · ${user.studentCode}` : ''}</small>
                    </span>
                    <Icon name="chevron" size={15} />
                  </button>
                  {menuOpen && (
                    <div className="menu" role="menu">
                      <div className="menu-head">
                        <Avatar name={user.displayName} size={40} />
                        <div>
                          <b>{user.displayName}</b>
                          <small>{ROLE_LABEL[user.role]} · {serverUp === true ? 'Trực tuyến' : serverUp === false ? 'Ngoại tuyến' : 'Đang kết nối'}</small>
                        </div>
                      </div>
                      <div className="menu-row">
                        <span>Giao diện</span>
                        <div className="seg">
                          <button className={theme === 'light' ? 'on' : ''} onClick={() => setTheme('light')} aria-label="Sáng"><Icon name="sun" size={15} /></button>
                          <button className={theme === 'dark' ? 'on' : ''} onClick={() => setTheme('dark')} aria-label="Tối"><Icon name="moon" size={15} /></button>
                        </div>
                      </div>
                      <div className="menu-row">
                        <span>Ngôn ngữ</span>
                        <div className="seg">
                          <button className={lang === 'vi' ? 'on' : ''} onClick={() => setLang('vi')}>VI</button>
                          <button className={lang === 'en' ? 'on' : ''} onClick={() => setLang('en')}>EN</button>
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
                <button className="btn" onClick={() => go('login')}>{lang === 'vi' ? 'Đăng nhập' : 'Sign in'}</button>
              )}

              <button
                type="button"
                className="header-icon-btn mobile-menu-btn"
                onClick={() => setMobileOpen(!mobileOpen)}
                aria-label="Mở menu điều hướng"
                aria-expanded={mobileOpen}
              >
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="round" aria-hidden="true">
                  {mobileOpen ? <path d="M6 6l12 12M18 6L6 18" /> : <path d="M4 7h16M4 12h16M4 17h16" />}
                </svg>
              </button>
            </div>
          </div>
          {mobileOpen && (
            <div className="mobile-drawer" role="region" aria-label="Menu di động">
              <div className="mobile-drawer-row">
                {visibleNav.map((i) => (
                  <button key={i.id} className={`btn sm ${tab === i.id ? '' : 'ghost'}`} onClick={() => go(i.id)}>
                    <Icon name={i.icon} size={14} /> {i.label}
                  </button>
                ))}
                {user && (
                  <button className="btn live sm" onClick={() => go('live-host')}>
                    <Icon name="bolt" size={14} /> {lang === 'vi' ? 'Tổ chức thi đấu' : 'Host Live'}
                  </button>
                )}
              </div>
              <div className="mobile-drawer-row" style={{ alignItems: 'center', justifyContent: 'space-between' }}>
                <span className="status-mini">
                  <span className={`status-dot ${serverUp === true ? 'ok' : serverUp === false ? 'bad' : 'warn'}`} />
                  <span>{serverUp === true ? 'Sẵn sàng' : serverUp === false ? 'Ngoại tuyến' : 'Đang kết nối'}</span>
                </span>
                <div className="row" style={{ gap: 6 }}>
                  <button type="button" className="btn ghost sm" onClick={() => setTheme(theme === 'light' ? 'dark' : 'light')}>
                    {theme === 'light' ? 'Tối' : 'Sáng'}
                  </button>
                  <button type="button" className="btn ghost sm" onClick={() => setLang(lang === 'vi' ? 'en' : 'vi')}>
                    {lang === 'vi' ? 'VI → EN' : 'EN → VI'}
                  </button>
                </div>
              </div>
            </div>
          )}
        </header>

        {serverUp !== true && showWakeToast && !toastDismissed && (() => {
          const problem = apiConfigProblem();
          const failed = serverUp === false || Boolean(problem);
          const pct = failed ? 100 : Math.min(92, Math.max(18, wakeAttempt * 16));
          return (
            <div className="server-toast" role="status" aria-live="polite">
              <div className="server-toast-head">
                <span className={`status-dot ${failed ? 'bad' : 'warn'}`} />
                <span style={{ flex: 1 }}>
                  {problem
                    ? problem
                    : failed
                    ? (lang === 'vi' ? 'Chưa kết nối được máy chủ' : 'Server unreachable')
                    : (lang === 'vi' ? `Đang khởi động máy chủ (${Math.min(wakeAttempt || 1, 6)}/6)…` : `Waking server (${Math.min(wakeAttempt || 1, 6)}/6)…`)}
                </span>
                <button
                  type="button"
                  className="btn ghost sm"
                  style={{ padding: '2px 6px', fontSize: '0.75rem' }}
                  onClick={() => setToastDismissed(true)}
                  aria-label="Ẩn thông báo"
                >
                  ✕
                </button>
              </div>
              {!failed && (
                <>
                  <div className="server-toast-bar">
                    <div className="server-toast-fill" style={{ width: `${pct}%` }} />
                  </div>
                  <div className="muted" style={{ fontSize: '0.76rem' }}>
                    {lang === 'vi' ? 'Bạn vẫn có thể xem trang và thử demo ngay bây giờ.' : 'You can browse and try interactive demos right away.'}
                  </div>
                </>
              )}
              {failed && !problem && (
                <div className="row" style={{ gap: 8 }}>
                  <button className="btn sm" onClick={() => { setToastDismissed(false); retryWake(); }}>
                    {lang === 'vi' ? 'Thử lại' : 'Retry'}
                  </button>
                  {user?.role === 'admin' && (
                    <button className="btn sm ghost" onClick={() => setDiagOpen(true)}>Chẩn đoán</button>
                  )}
                </div>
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
          {tab === 'live-host' && user && <LiveHostPage />}
          {tab === 'design' && <DesignSystemPage onBack={() => setTab('live-play')} />}
          {tab === 'community' && (
            <div className="container">
              <CommunityPage user={user} onAccountDeleted={logout} onLogin={() => go('login')} />
            </div>
          )}
          {user && tab === 'authoring' && (
            <div className="container">
              <AuthoringStudioPage user={user} />
            </div>
          )}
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
                onOpenAddin={() => go('addin')}
                onHostExamSet={(id) => {
                  ssSet('mp_host_selected_set', id);
                  go('live-host');
                }}
              />
            </div>
          )}
          {tab === 'addin' && (
            <div className="container"><AddinPage user={user} onGoLive={() => go('live-play')} /></div>
          )}
          {(tab === 'app-login' || tab === 'device') && (
            <div className="container">
              <AppLoginPage
                user={user}
                mode={tab === 'device' ? 'device' : 'app-login'}
                onGoLogin={() => go('login')}
                onGoAddin={() => go('addin')}
              />
            </div>
          )}
          {tab === 'attempt-report' && (
            <div className="container">
              <AttemptReportPage
                attemptId={typeof window !== 'undefined' ? window.location.pathname.replace(/^\/ket-qua\/?/, '').split('/')[0] : ''}
                onBack={() => go(user?.role === 'student' ? 'student' : 'reports')}
              />
            </div>
          )}
          {user && tab === 'profile' && (
            <div className="container"><ProfilePage user={user} onUserUpdated={setUser} /></div>
          )}
          </Suspense>
        </main>

        {!isArena && tab !== 'landing' && (
          <footer className="appfoot">
            <span>MosPractice · <button className="link" onClick={() => go('addin')}>Tải add-in</button>{user?.role === 'admin' && <> · <button className="link" onClick={() => setDiagOpen(true)}>Chẩn đoán kết nối</button></>}</span>
            <span>Dữ liệu thi và điểm được chấm &amp; lưu trên máy chủ.</span>
          </footer>
        )}
      </div>
    </ToastProvider>
  );
}
