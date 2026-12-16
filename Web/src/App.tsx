import React, { useEffect, useState } from 'react';
import { API_BASE, apiConfigProblem, getStoredUser, setStoredAuth, UserInfo, wakeServerWithRetry } from './api/client';
import { LoginPage } from './pages/LoginPage';
import { HomePage } from './pages/HomePage';
import { ClassesPage } from './pages/ClassesPage';
import { QuestionsPage } from './pages/QuestionsPage';
import { ExamSetsPage } from './pages/ExamSetsPage';
import { ReportsPage } from './pages/ReportsPage';
import { StudentPortalPage } from './pages/StudentPortalPage';
import { ProfilePage } from './pages/ProfilePage';
import { AddinPage } from './pages/AddinPage';
import { ConnectionDiagnostics } from './components/ConnectionDiagnostics';
import { LiveHostPage } from './pages/LiveHostPage';
import { LivePlayPage } from './pages/LivePlayPage';
import { DesignSystemPage } from './pages/DesignSystemPage';
import { isSoundEnabled, setSoundEnabled, unlockAudio } from './utils/sound';
import { Avatar, Icon, ToastProvider, useDismiss } from './components/ui/ui';

export type Tab =
  | 'home' | 'live-play' | 'live-host' | 'design' | 'classes' | 'questions'
  | 'exams' | 'reports' | 'student' | 'profile' | 'login' | 'addin';

const ROLE_LABEL = { admin: 'Quản trị viên', teacher: 'Giáo viên', student: 'Học viên' } as const;

function BrandMark() {
  // A 3x3 sheet with one "active cell" — the product's whole idea in one glyph.
  return (
    <svg width="30" height="30" viewBox="0 0 30 30" aria-hidden="true">
      <rect x="1" y="1" width="28" height="28" rx="6" fill="var(--primary)" />
      <g stroke="#fff" strokeOpacity=".45" strokeWidth="1.2">
        <path d="M10.3 5v20M19.7 5v20M5 10.3h20M5 19.7h20" />
      </g>
      <rect x="10.3" y="10.3" width="9.4" height="9.4" fill="#fff" />
      <rect x="18" y="18" width="3.4" height="3.4" fill="var(--primary)" stroke="#fff" strokeWidth="1.2" />
    </svg>
  );
}

export default function App() {
  const [user, setUser] = useState<UserInfo | null>(() => getStoredUser());
  const [tab, setTab] = useState<Tab>(() => {
    if (typeof window !== 'undefined' && (window.location.pathname === '/design' || window.location.hash === '#/design')) {
      return 'design';
    }
    const u = getStoredUser();
    if (!u) return 'live-play';
    return u.role === 'student' ? 'student' : 'home';
  });
  const [theme, setTheme] = useState<'light' | 'dark'>(() => (localStorage.getItem('ep_theme') === 'dark' ? 'dark' : 'light'));
  const [fontScale, setFontScale] = useState<'sm' | 'md' | 'lg'>(() => (localStorage.getItem('ep_font') as any) || 'md');
  const [soundOn, setSoundOn] = useState<boolean>(() => isSoundEnabled());
  const [serverUp, setServerUp] = useState<boolean | null>(null);
  const [wakeAttempt, setWakeAttempt] = useState(0);
  const [menuOpen, setMenuOpen] = useState(false);
  const [diagOpen, setDiagOpen] = useState(() => typeof window !== 'undefined' && new URLSearchParams(window.location.search).get('diag') === '1');
  const menuRef = useDismiss(menuOpen, () => setMenuOpen(false));

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
    localStorage.setItem('ep_theme', theme);
  }, [theme]);

  useEffect(() => {
    const px = fontScale === 'sm' ? '14px' : fontScale === 'lg' ? '18px' : '16px';
    document.documentElement.style.fontSize = px;
    localStorage.setItem('ep_font', fontScale);
  }, [fontScale]);

  useEffect(() => {
    wakeServerWithRetry((n) => setWakeAttempt(n)).then(setServerUp);
    const onFirstTouch = () => {
      unlockAudio();
      window.removeEventListener('pointerdown', onFirstTouch);
    };
    window.addEventListener('pointerdown', onFirstTouch, { passive: true });
    return () => window.removeEventListener('pointerdown', onFirstTouch);
  }, []);

  function onLoggedIn(u: UserInfo) {
    setUser(u);
    setTab(u.role === 'student' ? 'student' : 'home');
  }

  function logout() {
    setStoredAuth('', null);
    setUser(null);
    setMenuOpen(false);
    setTab('live-play');
  }

  function go(t: Tab) {
    setTab(t);
    setMenuOpen(false);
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
            <button className="brand-btn" onClick={() => go(user ? (user.role === 'student' ? 'student' : 'home') : 'live-play')} aria-label="Trang chủ ExcelPractice">
              <BrandMark />
              <span className="brand-text">
                <b>ExcelPractice</b>
                <small>Luyện thi &amp; thi đấu MOS</small>
              </span>
            </button>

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

              <button className={`btn ghost ${tab === 'live-play' ? 'is-on' : ''}`} onClick={() => go('live-play')}>
                <Icon name="grid" size={16} /> <span className="hide-sm">Nhập PIN</span>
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
          return (
            <div className={`banner ${failed ? 'bad' : 'warn'}`} role="status" style={{ flexWrap: 'wrap' }}>
              <Icon name={failed ? 'alert' : 'clock'} size={16} />
              <span>
                {problem
                  ? problem
                  : serverUp === false
                  ? 'Không kết nối được máy chủ. Kiểm tra mạng, hoặc máy chủ đang khởi động: đợi khoảng 1 phút rồi tải lại trang.'
                  : 'Máy chủ đang khởi động, thường mất 20–40 giây nếu đã lâu không có ai truy cập. Bạn có thể đợi ở trang này.'}
              </span>
              <span style={{ opacity: 0.8, fontFamily: 'var(--ads-font-mono)', fontSize: '0.78rem' }}>Máy chủ API: {API_BASE}</span>
              <button className="btn sm" onClick={() => setDiagOpen(true)}>Chẩn đoán kết nối</button>
            </div>
          );
        })()}
        {diagOpen && <div style={{ padding: '0 14px' }}><ConnectionDiagnostics onClose={() => setDiagOpen(false)} /></div>}

        <main id="main" className={isPane360 ? 'ads-pane-360' : undefined}>
          {tab === 'live-play' && <LivePlayPage compactPane={isPane360} />}
          {tab === 'live-host' && isStaff && <LiveHostPage />}
          {tab === 'design' && <DesignSystemPage onBack={() => setTab('live-play')} />}
          {tab === 'login' && !user && <LoginPage onLoggedIn={onLoggedIn} onJoinPin={() => go('live-play')} />}
          {isStaff && tab === 'home' && <div className="container"><HomePage user={user!} onGo={go} /></div>}
          {isStaff && (tab === 'classes' || tab === 'questions' || tab === 'exams' || tab === 'reports') && (
            <div className="container">
              {tab === 'classes' && <ClassesPage />}
              {tab === 'questions' && <QuestionsPage />}
              {tab === 'exams' && (
                <ExamSetsPage
                  onHostExamSet={(id) => {
                    sessionStorage.setItem('ep_host_selected_set', id);
                    setTab('live-host');
                  }}
                />
              )}
              {tab === 'reports' && <ReportsPage />}
            </div>
          )}
          {user?.role === 'student' && tab === 'student' && (
            <div className="container"><StudentPortalPage user={user} onOpenAddin={() => go('addin')} /></div>
          )}
          {tab === 'addin' && (
            <div className="container"><AddinPage user={user} onGoLive={() => go('live-play')} /></div>
          )}
          {user && tab === 'profile' && (
            <div className="container"><ProfilePage user={user} onUserUpdated={setUser} /></div>
          )}
        </main>

        {!isArena && (
          <footer className="appfoot">
            <span>ExcelPractice LMS · <button className="link" onClick={() => go('addin')}>Tải add-in Excel</button> · <button className="link" onClick={() => setDiagOpen(true)}>Chẩn đoán kết nối</button></span>
            <span>Dữ liệu thi và điểm được chấm &amp; lưu trên máy chủ.</span>
          </footer>
        )}
      </div>
    </ToastProvider>
  );
}
