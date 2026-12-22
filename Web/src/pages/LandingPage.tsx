import React, { useState } from 'react';
import { Lang, SUBJECT_META, SubjectId } from '../utils/i18n';
import { Icon } from '../components/ui/ui';

/* ============================================================================
   1. Dedicated Neutral Hero Visual: 3 Office Windows (Excel + Word + PPT)
   ============================================================================ */
function TriAppShowcase({
  lang,
  onSelectSubject,
}: {
  lang: Lang;
  onSelectSubject: (s: SubjectId) => void;
}) {
  const vi = lang === 'vi';
  const [active, setActive] = useState<'excel' | 'word' | 'powerpoint'>('excel');

  const meta = {
    excel: { color: '#107C41', code: 'MO-210', label: 'Excel', file: 'DoanhThu_Q4.xlsx' },
    word: { color: '#185ABD', code: 'MO-110', label: 'Word', file: 'BaoCao_TongKet.docx' },
    powerpoint: { color: '#C43E1C', code: 'MO-310', label: 'PowerPoint', file: 'KeHoach_SanPham.pptx' },
  }[active];

  return (
    <div className="tri-stage" aria-label={vi ? 'Minh họa 3 ứng dụng Office MOS' : 'Three MOS Office apps showcase'}>
      <div className="tri-deck">
        <div className="tri-tabs" role="tablist" aria-label={vi ? 'Chọn ứng dụng xem trước' : 'Preview app'}>
          {(['excel', 'word', 'powerpoint'] as const).map((id) => {
            const m = SUBJECT_META[id];
            return (
              <button
                key={id}
                type="button"
                role="tab"
                aria-selected={active === id}
                className={`tri-tab ${active === id ? 'active' : ''}`}
                onClick={() => setActive(id)}
              >
                <span className="launcher-dot" style={{ background: m.color }} />
                <span>{m.short} · {m.code}</span>
              </button>
            );
          })}
        </div>

        <div key={active} className="tri-window">
          <div className="tri-win-bar" style={{ background: meta.color }}>
            <span className="tri-win-dots" aria-hidden="true"><i /><i /><i /></span>
            <span>{meta.file} — {meta.code}</span>
            <span style={{ opacity: 0.9 }}>OOXML</span>
          </div>

          <div style={{ padding: 16 }}>
            {active === 'excel' && (
              <div style={{ display: 'grid', gap: 10 }}>
                <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.8rem', padding: '6px 10px', borderRadius: 8, background: 'var(--surface-subtle)', fontFamily: 'Consolas, monospace' }}>
                  <span><b style={{ color: '#107C41' }}>fx</b> =SUM(B2:B4)</span>
                  <span style={{ color: '#107C41', fontWeight: 700 }}>✓ 2/2 check</span>
                </div>
                <table className="demo-excel-grid">
                  <thead><tr><th></th><th>A</th><th>B</th></tr></thead>
                  <tbody>
                    <tr><th>1</th><td><b>KhuVuc</b></td><td><b>DoanhThu</b></td></tr>
                    <tr><th>2</th><td>Hà Nội</td><td>120</td></tr>
                    <tr><th>3</th><td>TP.HCM</td><td>250</td></tr>
                    <tr><th>4</th><td><b>Tổng</b></td><td className="active-cell">370</td></tr>
                  </tbody>
                </table>
              </div>
            )}

            {active === 'word' && (
              <div style={{ display: 'grid', gap: 10 }}>
                <div className="demo-word-ruler" aria-hidden="true"><span>1</span><span>2</span><span>3</span><span>4</span><span>5</span><span>6 in</span></div>
                <div style={{ padding: '12px 14px', borderRadius: 10, border: '1px solid var(--border-subtle)', background: 'var(--surface-subtle)' }}>
                  <div style={{ fontSize: '1.05rem', fontWeight: 800, color: '#185ABD' }}>1. Báo cáo tổng kết quý IV</div>
                  <div style={{ fontSize: '0.8rem', color: 'var(--muted)', marginTop: 4 }}>
                    {vi ? 'Style: Heading 1 · Tự động cập nhật Mục lục & kiểm tra word/document.xml.' : 'Style: Heading 1 · Auto Table of Contents & word/document.xml grading.'}
                  </div>
                </div>
                <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', fontSize: '0.76rem' }}>
                  <span className="pill">✓ Style Heading 1</span>
                  <span className="pill">✓ Table of Contents</span>
                  <span className="pill">✓ Section Break</span>
                </div>
              </div>
            )}

            {active === 'powerpoint' && (
              <div style={{ display: 'grid', gridTemplateColumns: '84px 1fr', gap: 10 }}>
                <div style={{ display: 'grid', gap: 6 }}>
                  <div className="demo-ppt-thumb active">Slide 1</div>
                  <div className="demo-ppt-thumb">Slide 2</div>
                  <div className="demo-ppt-thumb">Slide 3</div>
                </div>
                <div style={{ borderRadius: 10, border: '1px solid var(--border-subtle)', background: 'var(--surface-subtle)', padding: 14, display: 'flex', flexDirection: 'column', justifyContent: 'space-between', minHeight: 132 }}>
                  <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.74rem' }}>
                    <span className="pill">Transition: Push</span>
                    <span style={{ color: '#C43E1C', fontWeight: 700 }}>16:9</span>
                  </div>
                  <div>
                    <b style={{ color: '#C43E1C', fontSize: '1.02rem' }}>{vi ? 'Kế hoạch ra mắt sản phẩm' : 'Product Launch Plan'}</b>
                    <div style={{ fontSize: '0.78rem', color: 'var(--muted)', marginTop: 3 }}>Slide Master · SmartArt · Animation</div>
                  </div>
                </div>
              </div>
            )}
          </div>
        </div>

        <div className="tri-score-strip">
          {(['excel', 'word', 'powerpoint'] as const).map((id) => {
            const m = SUBJECT_META[id];
            return (
              <button key={id} type="button" className="tri-score-chip" onClick={() => onSelectSubject(id)}>
                <span className="launcher-badge" style={{ background: m.color, width: 30, height: 30, fontSize: '0.78rem' }}>{m.short}</span>
                <span style={{ minWidth: 0 }}>
                  <b style={{ display: 'block', fontSize: '0.82rem', color: 'var(--ink)' }}>{m.code}</b>
                  <small style={{ color: 'var(--muted)', fontSize: '0.72rem' }}>{vi ? 'Xem trang môn →' : 'Explore →'}</small>
                </span>
              </button>
            );
          })}
        </div>
      </div>
    </div>
  );
}

/* ============================================================================
   2. Interactive Subject Demos (Excel / Word / PowerPoint)
   ============================================================================ */
function InteractiveExcelDemo({ lang }: { lang: Lang }) {
  const vi = lang === 'vi';
  const [formula, setFormula] = useState('=SUM(B2:B4)');
  const [graded, setGraded] = useState<null | boolean>(null);
  const isRight = /^=\s*SUM\(\s*B2:B4\s*\)$/i.test(formula.trim());
  const score = graded === null ? 0 : graded ? 1000 : 350;
  const dashOffset = 126 - (126 * score) / 1000;

  return (
    <div className="demo-excel" aria-label={vi ? 'Minh họa Excel tương tác' : 'Interactive Excel demo'}>
      <div className="demo-excel-fx">
        <b style={{ color: 'var(--brand-excel)' }}>fx</b>
        <input
          value={formula}
          onChange={(e) => { setFormula(e.target.value); setGraded(null); }}
          aria-label={vi ? 'Thanh công thức Excel' : 'Excel formula bar'}
          style={{ flex: 1, border: 0, background: 'transparent', fontFamily: 'inherit', color: 'var(--ink)', outline: 'none' }}
        />
        <button type="button" className="btn sm" style={{ background: '#107C41', borderColor: '#107C41', color: '#fff' }} onClick={() => setGraded(isRight)}>
          {vi ? 'Chấm thử' : 'Grade'}
        </button>
      </div>
      <table className="demo-excel-grid">
        <thead><tr><th></th><th>A</th><th>B</th></tr></thead>
        <tbody>
          <tr><th>1</th><td><b>KhuVuc</b></td><td><b>DoanhThu</b></td></tr>
          <tr><th>2</th><td>Hà Nội</td><td>120</td></tr>
          <tr><th>3</th><td>Đà Nẵng</td><td>180</td></tr>
          <tr><th>4</th><td>TP.HCM</td><td>250</td></tr>
          <tr>
            <th>5</th>
            <td><b>Tổng cộng</b></td>
            <td className="active-cell">{isRight ? '550' : '#CHECK'}</td>
          </tr>
        </tbody>
      </table>
      <div style={{ padding: '10px 14px', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 12, borderTop: '1px solid var(--border-subtle)', background: 'var(--surface-subtle)' }}>
        <div style={{ fontSize: '0.82rem', fontWeight: 600, color: graded === null ? 'var(--muted)' : graded ? 'var(--brand-excel)' : '#dc2626' }}>
          {graded === null
            ? (vi ? 'Thử sửa công thức ở thanh fx rồi bấm Chấm thử' : 'Edit the formula above and click Grade')
            : graded
            ? (vi ? '✓ Đạt 2/2 tiêu chí: formulaUses(SUM) + cellValue(550)' : '✓ Passed 2/2 checks: formulaUses(SUM) + cellValue(550)')
            : (vi ? '✕ Gợi ý: nhập =SUM(B2:B4) tại ô B5' : '✕ Hint: enter =SUM(B2:B4) in cell B5')}
        </div>
        <svg width="46" height="46" viewBox="0 0 46 46" aria-label={`Điểm ${score}/1000`} style={{ flexShrink: 0 }}>
          <circle cx="23" cy="23" r="20" fill="none" stroke="var(--border-subtle)" strokeWidth="4" />
          <circle
            cx="23" cy="23" r="20" fill="none"
            stroke={graded === false ? '#dc2626' : '#107C41'}
            strokeWidth="4"
            strokeDasharray="126"
            strokeDashoffset={dashOffset}
            strokeLinecap="round"
            transform="rotate(-90 23 23)"
            style={{ transition: 'stroke-dashoffset 320ms ease' }}
          />
          <text x="23" y="27" textAnchor="middle" fontSize="10" fontWeight="800" fill="var(--ink)">{score}</text>
        </svg>
      </div>
    </div>
  );
}

function InteractiveWordDemo({ lang }: { lang: Lang }) {
  const vi = lang === 'vi';
  const [style, setStyle] = useState<'Heading 1' | 'Normal' | 'Quote'>('Heading 1');
  return (
    <div className="demo-word" aria-label={vi ? 'Minh họa Word tương tác' : 'Interactive Word demo'}>
      <div className="row" style={{ gap: 6, marginBottom: 10, flexWrap: 'wrap', justifyContent: 'space-between' }}>
        <div className="row" style={{ gap: 6 }}>
          {(['Heading 1', 'Normal', 'Quote'] as const).map((st) => (
            <button
              key={st}
              type="button"
              className={`btn sm ${style === st ? '' : 'ghost'}`}
              style={style === st ? { background: '#185ABD', borderColor: '#185ABD', color: '#fff' } : undefined}
              onClick={() => setStyle(st)}
            >
              {st}
            </button>
          ))}
        </div>
        <span className="pill" style={{ fontSize: '0.72rem' }}>
          {style === 'Heading 1' ? (vi ? '✓ Hiện trong Mục lục' : '✓ In Table of Contents') : (vi ? 'Chưa vào Mục lục' : 'Not in TOC')}
        </span>
      </div>
      <div className="demo-word-ruler" aria-hidden="true"><span>1</span><span>2</span><span>3</span><span>4</span><span>5</span><span>6 in</span></div>
      <div className="demo-word-page">
        <div className="demo-word-toc">
          <b style={{ display: 'block', marginBottom: 3, color: 'var(--brand-word)' }}>{vi ? 'Mục lục tự động (TOC)' : 'Automatic Table of Contents'}</b>
          {style === 'Heading 1' ? (
            <div style={{ display: 'flex', justifyContent: 'space-between' }}>
              <span>1. Báo cáo tổng kết quý IV</span>
              <b>Trang 1</b>
            </div>
          ) : (
            <span style={{ color: 'var(--muted)' }}>{vi ? '(Áp dụng Heading 1 để tiêu đề tự động xuất hiện tại đây)' : '(Apply Heading 1 so the heading appears here)'}</span>
          )}
        </div>
        <div style={{
          fontSize: style === 'Heading 1' ? '1.15rem' : '0.94rem',
          fontWeight: style === 'Heading 1' ? 800 : 400,
          fontStyle: style === 'Quote' ? 'italic' : 'normal',
          color: style === 'Heading 1' ? 'var(--brand-word)' : 'var(--ink)',
          borderLeft: style === 'Quote' ? '3px solid var(--brand-word)' : 'none',
          paddingLeft: style === 'Quote' ? 10 : 0,
        }}>
          1. Báo cáo tổng kết quý IV
        </div>
        <div style={{ fontSize: '0.82rem', color: 'var(--muted)' }}>
          {vi ? 'Chấm trực tiếp OOXML (word/document.xml & styles.xml) chuẩn MO-110.' : 'Direct OOXML grading (word/document.xml & styles.xml) for MO-110.'}
        </div>
      </div>
    </div>
  );
}

function InteractivePptDemo({ lang }: { lang: Lang }) {
  const vi = lang === 'vi';
  const [slide, setSlide] = useState(0);
  const [transition, setTransition] = useState<'Fade' | 'Push' | 'Wipe'>('Fade');
  const [animKey, setAnimKey] = useState(0);
  const slides = [
    { t: vi ? 'Kế hoạch ra mắt sản phẩm' : 'Product Launch Plan', s: 'Layout: Title Slide · Theme Office' },
    { t: vi ? 'Phân tích doanh thu theo quý' : 'Quarterly Revenue Chart', s: 'Layout: Title & Content · Clustered Column' },
    { t: vi ? 'Lộ trình triển khai 2026' : '2026 Rollout Roadmap', s: 'Layout: SmartArt Process · Morph/Push' },
  ];
  return (
    <div className="demo-ppt" aria-label={vi ? 'Minh họa PowerPoint tương tác' : 'Interactive PowerPoint demo'}>
      <div className="demo-ppt-thumbs">
        {slides.map((_, idx) => (
          <button
            key={idx}
            type="button"
            className={`demo-ppt-thumb ${slide === idx ? 'active' : ''}`}
            onClick={() => { setSlide(idx); setAnimKey((k) => k + 1); }}
          >
            Slide {idx + 1}
          </button>
        ))}
      </div>
      <div className="demo-ppt-stage">
        <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 6 }}>
          <span className="pill" style={{ fontSize: '0.72rem' }}>Transition: {transition}</span>
          <div className="row" style={{ gap: 4 }}>
            {(['Fade', 'Push', 'Wipe'] as const).map((tr) => (
              <button
                key={tr}
                type="button"
                className={`btn sm ${transition === tr ? '' : 'ghost'}`}
                style={{ padding: '2px 8px', fontSize: '0.72rem' }}
                onClick={() => { setTransition(tr); setAnimKey((k) => k + 1); }}
              >
                {tr}
              </button>
            ))}
          </div>
        </div>
        <div key={`${slide}-${animKey}`} className={`ppt-anim-${transition}`} style={{ marginTop: 12 }}>
          <b style={{ display: 'block', fontSize: '1.12rem', color: 'var(--brand-ppt)' }}>{slides[slide].t}</b>
          <span style={{ display: 'block', fontSize: '0.82rem', color: 'var(--muted)', marginTop: 4 }}>{slides[slide].s}</span>
        </div>
        <div style={{ fontSize: '0.75rem', color: 'var(--muted)', display: 'flex', justifyContent: 'space-between' }}>
          <span>Slide {slide + 1} / {slides.length}</span>
          <span>MO-310 · OOXML</span>
        </div>
      </div>
    </div>
  );
}

/* ============================================================================
   3. Main Landing Page (Neutral 3-Subject Portal + Dedicated Subject Pages)
   ============================================================================ */
export function LandingPage({
  subject,
  lang,
  onSelectSubject,
  onLogin,
  onJoinPin,
  onOpenAddin,
}: {
  subject: SubjectId;
  lang: Lang;
  onSelectSubject: (s: SubjectId) => void;
  onLogin: () => void;
  onJoinPin: () => void;
  onOpenAddin: () => void;
}) {
  const vi = lang === 'vi';
  const subMeta = SUBJECT_META[subject];

  const heroTitle =
    subject === 'excel'
      ? (vi ? 'Luyện thi MOS Excel (MO-210) ngay trên Excel thật' : 'Practice MOS Excel (MO-210) right inside real Excel')
      : subject === 'word'
      ? (vi ? 'Luyện thi MOS Word (MO-110) trực tiếp trên tài liệu Word' : 'Practice MOS Word (MO-110) directly in real Word')
      : subject === 'powerpoint'
      ? (vi ? 'Luyện thi MOS PowerPoint (MO-310) ngay trên slide thật' : 'Practice MOS PowerPoint (MO-310) directly in PowerPoint')
      : (vi ? 'Luyện thi MOS ngay trên chính Word, Excel, PowerPoint của bạn' : 'Practice MOS right inside your real Word, Excel & PowerPoint');

  const heroSub =
    subject === 'neutral'
      ? (vi
          ? 'Chấm điểm OOXML tức thì từng tiêu chí. Hai chế độ Training & Testing 50 phút chuẩn GMetrix, phân tích mục tiêu MOS, Study Guide cá nhân hóa và thi đấu MOS Practice Live.'
          : 'Instant OOXML grading per check. GMetrix-grade Training & 50-min Testing modes, MOS Objectives Breakdown, personalized Study Guide, and MOS Practice Live.')
      : (vi ? subMeta.descVi : subMeta.descEn);

  const subjectCards: {
    id: 'excel' | 'word' | 'powerpoint';
    preview: React.ReactNode;
  }[] = [
    {
      id: 'excel',
      preview: (
        <div className="subject-mini-preview" style={{ fontFamily: 'Consolas, monospace' }}>
          <div style={{ color: '#107C41', fontWeight: 700, marginBottom: 4 }}>fx =SUMIFS(C2:C20, A2:A20, &quot;HN&quot;)</div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, 1fr)', gap: 3, color: 'var(--muted)' }}>
            <span style={{ padding: '2px 5px', background: 'var(--surface-card)', borderRadius: 4 }}>Table</span>
            <span style={{ padding: '2px 5px', background: 'var(--surface-card)', borderRadius: 4 }}>Chart</span>
            <span style={{ padding: '2px 5px', background: 'var(--surface-card)', borderRadius: 4 }}>Sparkline</span>
          </div>
        </div>
      ),
    },
    {
      id: 'word',
      preview: (
        <div className="subject-mini-preview">
          <div style={{ color: '#185ABD', fontWeight: 800, marginBottom: 4 }}>Heading 1 · Table of Contents</div>
          <div style={{ display: 'grid', gap: 3 }}>
            <div style={{ height: 5, width: '88%', borderRadius: 3, background: 'var(--border-strong)' }} />
            <div style={{ height: 5, width: '66%', borderRadius: 3, background: 'var(--border-subtle)' }} />
          </div>
        </div>
      ),
    },
    {
      id: 'powerpoint',
      preview: (
        <div className="subject-mini-preview" style={{ display: 'flex', gap: 6, alignItems: 'center' }}>
          <div style={{ width: 26, height: 18, borderRadius: 3, border: '1.5px solid #C43E1C', background: 'var(--surface-card)' }} />
          <div style={{ flex: 1 }}>
            <div style={{ color: '#C43E1C', fontWeight: 700 }}>Slide Master · Push</div>
            <div style={{ color: 'var(--muted)' }}>SmartArt &amp; Animation</div>
          </div>
        </div>
      ),
    },
  ];

  const sampleDomains = [
    { name: vi ? '1. Quản lý trang tính & sổ làm việc' : '1. Manage Worksheets & Workbooks', pct: 86, color: '#107C41' },
    { name: vi ? '2. Ô dữ liệu, định dạng & bảng' : '2. Data Cells, Ranges & Tables', pct: 74, color: '#185ABD' },
    { name: vi ? '3. Công thức & hàm điều kiện' : '3. Formulas & Functions', pct: 52, color: '#C43E1C' },
    { name: vi ? '4. Biểu đồ & trực quan hóa' : '4. Charts & Objects', pct: 68, color: '#0F6CBD' },
  ];

  return (
    <div className="mp-landing">
      {/* 1. HERO BAND */}
      <section className="mp-hero-band" aria-labelledby="mp-hero-heading">
        <div className="mp-inner mp-hero-grid">
          <div>
            <span className="mp-eyebrow">
              <span className="launcher-dot" style={{ background: subMeta.color }} />
              {subject === 'neutral'
                ? 'MOS Microsoft 365 Apps · MO-110 · MO-210 · MO-310'
                : `${subMeta.code} · Microsoft 365 Apps`}
            </span>
            <h1 id="mp-hero-heading" className="mp-hero-title">{heroTitle}</h1>
            <p className="mp-hero-lead">{heroSub}</p>

            <div className="mp-hero-cta">
              <button type="button" className="mp-btn-primary" onClick={onLogin}>
                <Icon name="user" size={17} />
                {vi ? 'Đăng nhập với Google' : 'Sign in with Google'}
              </button>
              <button type="button" className="mp-btn-secondary" onClick={onJoinPin}>
                <Icon name="grid" size={16} />
                {vi ? 'Vào phòng bằng PIN' : 'Join with PIN'}
              </button>
              {subject !== 'neutral' && (
                <button type="button" className="mp-btn-secondary" onClick={() => onSelectSubject('neutral')}>
                  ← {vi ? 'Xem cả 3 môn' : 'All 3 subjects'}
                </button>
              )}
            </div>

            <div className="mp-hero-trust">
              <span>✓ {vi ? 'Chạy trên Office cá nhân (không cần Admin M365)' : 'Works on personal Office (no M365 Admin)'}</span>
              <span>✓ {vi ? 'Chấm điểm trực tiếp tệp OOXML' : 'Direct OOXML grading'}</span>
            </div>
          </div>

          <div>
            {subject === 'neutral' && <TriAppShowcase lang={lang} onSelectSubject={onSelectSubject} />}
            {subject === 'excel' && <InteractiveExcelDemo lang={lang} />}
            {subject === 'word' && <InteractiveWordDemo lang={lang} />}
            {subject === 'powerpoint' && <InteractivePptDemo lang={lang} />}
          </div>
        </div>
      </section>

      {/* 2. SUBJECT PICKER (OFFICE APP LAUNCHER CARDS) */}
      <section className="mp-band alt" aria-labelledby="mp-subjects-heading">
        <div className="mp-inner">
          <div className="mp-sec-head">
            <h2 id="mp-subjects-heading">{vi ? 'Chọn môn luyện thi MOS' : 'Choose your MOS subject'}</h2>
            <p>{vi ? 'Mỗi môn có không gian màu riêng, bộ chấm OOXML chuyên sâu và cấu trúc project bám sát kỳ thi Microsoft 365 Apps Associate.' : 'Each subject has its own Fluent theme, OOXML grader, and multi-project exam flow aligned with Microsoft 365 Apps Associate.'}</p>
          </div>
          <div className="subject-grid">
            {subjectCards.map(({ id, preview }) => {
              const m = SUBJECT_META[id];
              return (
                <button
                  key={id}
                  type="button"
                  className="subject-card"
                  style={{ '--card-accent': m.color } as React.CSSProperties}
                  onClick={() => onSelectSubject(id)}
                >
                  <div className="subject-card-head">
                    <span className="subject-icon" style={{ background: m.color }}>{m.short}</span>
                    <span className="pill">{m.code}</span>
                  </div>
                  <div>
                    <b style={{ display: 'block', fontSize: '1.12rem', color: 'var(--ink)' }}>{vi ? m.nameVi : m.nameEn}</b>
                    <p style={{ margin: '6px 0 0', fontSize: '0.88rem', color: 'var(--muted)', lineHeight: 1.55 }}>
                      {vi ? m.descVi : m.descEn}
                    </p>
                  </div>
                  {preview}
                  <span style={{ color: m.color, fontWeight: 700, fontSize: '0.86rem' }}>
                    {vi ? 'Khám phá & thử chấm tức thì →' : 'Explore & try live demo →'}
                  </span>
                </button>
              );
            })}
          </div>
        </div>
      </section>

      {/* 3. HOW IT WORKS (3 STEPS) */}
      <section className="mp-band" aria-labelledby="mp-steps-heading">
        <div className="mp-inner">
          <div className="mp-sec-head">
            <h2 id="mp-steps-heading">{vi ? 'Cách hoạt động trong 3 bước' : 'How it works in 3 steps'}</h2>
            <p>{vi ? 'Thao tác thật trên Word, Excel, PowerPoint của bạn — không mô phỏng giả lập.' : 'Practice directly in real Word, Excel, and PowerPoint — no simulated fake UI.'}</p>
          </div>
          <div className="steps-rail">
            <div className="step-card">
              <div className="step-num">01</div>
              <b style={{ fontSize: '1.05rem' }}>{vi ? 'Chọn môn & chế độ thi' : 'Pick subject & mode'}</b>
              <p className="muted" style={{ margin: 0, fontSize: '0.9rem', lineHeight: 1.6 }}>
                {vi ? 'Chọn Training Mode (có gợi ý, không giới hạn giờ) hoặc Testing Mode 50 phút chuẩn kỳ thi MOS.' : 'Choose Training Mode (hints, untimed) or 50-minute Testing Mode matching the real exam.'}
              </p>
            </div>
            <div className="step-card">
              <div className="step-num">02</div>
              <b style={{ fontSize: '1.05rem' }}>{vi ? 'Làm bài trực tiếp trên Office' : 'Work directly in Office'}</b>
              <p className="muted" style={{ margin: 0, fontSize: '0.9rem', lineHeight: 1.6 }}>
                {vi ? 'Khung câu hỏi gắn cạnh cửa sổ Office với danh sách project, đánh dấu xem lại và reset file gốc bất kỳ lúc nào.' : 'Side-by-side task pane with multi-project navigation, flag for review, and one-click project reset.'}
              </p>
            </div>
            <div className="step-card">
              <div className="step-num">03</div>
              <b style={{ fontSize: '1.05rem' }}>{vi ? 'Chấm tức thì & Ôn đúng chỗ yếu' : 'Instant grading & Study Guide'}</b>
              <p className="muted" style={{ margin: 0, fontSize: '0.9rem', lineHeight: 1.6 }}>
                {vi ? 'Đọc trực tiếp cấu trúc OOXML từng tiêu chí, chấm thang 1000 điểm và mở ngay bài "Ôn lại câu sai".' : 'Grades every OOXML check on a 1000-point scale and launches Review Missed Questions in one click.'}
              </p>
            </div>
          </div>
        </div>
      </section>

      {/* 4. TRAINING VS TESTING COMPARISON */}
      <section className="mp-band alt" aria-labelledby="mp-modes-heading">
        <div className="mp-inner">
          <div className="mp-sec-head">
            <h2 id="mp-modes-heading">{vi ? 'Hai chế độ luyện & thi chuẩn GMetrix' : 'Two GMetrix-grade modes: Training & Testing'}</h2>
            <p>{vi ? 'Mọi bộ đề trên MosPractice đều chạy được ở cả chế độ học có hướng dẫn lẫn thi thử áp lực thời gian thật.' : 'Every exam supports both guided learning and timed exam simulation.'}</p>
          </div>
          <div className="two-col">
            <div className="mode-card">
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <span className="pill">Training Mode</span>
                <span className="muted" style={{ fontSize: '0.82rem', fontWeight: 600 }}>{vi ? 'Không giới hạn giờ' : 'Untimed'}</span>
              </div>
              <h3 style={{ margin: 0, fontSize: '1.2rem' }}>{vi ? 'Luyện kỹ năng từng bước' : 'Step-by-step skill building'}</h3>
              <ul className="check-list">
                <li>{vi ? 'Phản hồi chấm điểm ngay sau từng câu (biết rõ tiêu chí nào đạt/trượt).' : 'Instant per-task grading showing every passed/failed check.'}</li>
                <li>{vi ? 'Có gợi ý cách làm và đáp án mẫu cho từng thao tác.' : 'Step-by-step hints and solution walkthroughs.'}</li>
                <li>{vi ? 'Tạm dừng lưu bài (Saved Tests) và mở lại bất cứ lúc nào.' : 'Pause & resume Saved Tests anytime.'}</li>
                <li>{vi ? 'Nút "Ôn lại câu sai" mở ngay bài Training chỉ gồm các câu vừa sai.' : 'One-click "Review Missed Questions" Training session.'}</li>
              </ul>
            </div>

            <div className="mode-card featured">
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <span className="pill" style={{ background: 'var(--subject-soft)', color: 'var(--subject-ink)' }}>Testing Mode</span>
                <span style={{ fontSize: '0.82rem', fontWeight: 700, color: 'var(--subject-accent)' }}>{vi ? '50 phút · Thang 1000' : '50 min · 1000-pt scale'}</span>
              </div>
              <h3 style={{ margin: 0, fontSize: '1.2rem' }}>{vi ? 'Thi thử sát đề MOS thật' : 'Realistic MOS exam simulation'}</h3>
              <ul className="check-list">
                <li>{vi ? 'Đồng hồ đếm ngược 50 phút đồng bộ theo máy chủ, không gợi ý.' : 'Server-synced 50-minute countdown with hints disabled.'}</li>
                <li>{vi ? 'Cấu trúc 5–7 project, cho phép xem tổng quan & chuyển qua lại trước khi nộp cuối.' : '5–7 multi-project structure with pre-submit overview.'}</li>
                <li>{vi ? 'Mức đạt mặc định 700/1000 (giáo viên tùy chỉnh được theo lớp).' : 'Default 700/1000 passing score (configurable by teacher).'}</li>
                <li>{vi ? 'Lưu bản chụp bài làm để xem lại lỗi chi tiết sau khi kết thúc.' : 'Saves workbook/document snapshot for post-exam review.'}</li>
              </ul>
            </div>
          </div>
        </div>
      </section>

      {/* 5. OBJECTIVES BREAKDOWN & STUDY GUIDE PREVIEW */}
      <section className="mp-band" aria-labelledby="mp-analytics-heading">
        <div className="mp-inner two-col" style={{ alignItems: 'center' }}>
          <div>
            <span className="mp-eyebrow">{vi ? 'Phân tích mục tiêu MOS' : 'MOS Objectives Breakdown'}</span>
            <h2 id="mp-analytics-heading" style={{ margin: '12px 0 10px', fontSize: 'clamp(1.45rem, 2.3vw, 1.9rem)' }}>
              {vi ? 'Biết chính xác bạn đang yếu ở mục tiêu nào' : 'Know exactly which MOS objective needs work'}
            </h2>
            <p className="muted" style={{ lineHeight: 1.65, margin: '0 0 16px' }}>
              {vi
                ? 'Mỗi câu thực hành được gắn mã mục tiêu chính thức của Microsoft. Sau khi nộp bài, hệ thống tự tổng hợp mức nắm vững theo từng domain và gợi ý Study Guide đúng phần còn hổng.'
                : 'Every task is tagged with official Microsoft skills measured codes. After submission, your dashboard highlights weak objectives (< 60%) and generates a targeted Study Guide.'}
            </p>
            <ul className="check-list">
              <li>{vi ? 'Phân tích tỷ lệ đạt/trượt theo từng mục tiêu (Objectives Breakdown).' : 'Pass/fail breakdown by official MOS objective.'}</li>
              <li>{vi ? 'Study Guide: bấm vào một mục tiêu để mở bài luyện riêng cho mục tiêu đó.' : 'Study Guide: click any objective to launch a focused drill.'}</li>
              <li>{vi ? 'Giáo viên xem Heatmap cả lớp × mục tiêu và xuất báo cáo CSV/PDF.' : 'Teachers get Class × Objective Heatmaps and CSV/PDF reports.'}</li>
            </ul>
          </div>

          <div className="mode-card" aria-label={vi ? 'Minh họa biểu đồ phân tích mục tiêu' : 'Objectives Breakdown preview'}>
            <div className="row" style={{ justifyContent: 'space-between' }}>
              <b>{vi ? 'Minh họa báo cáo Objectives Breakdown' : 'Sample Objectives Breakdown'}</b>
              <span className="pill" style={{ fontSize: '0.72rem' }}>{vi ? 'Dữ liệu minh họa' : 'Preview'}</span>
            </div>
            <div style={{ display: 'grid', gap: 12 }}>
              {sampleDomains.map((d) => (
                <div key={d.name} className="obj-bar-row">
                  <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.83rem' }}>
                    <span style={{ fontWeight: 600 }}>{d.name}</span>
                    <b style={{ color: d.pct < 60 ? '#dc2626' : d.color }}>{d.pct}%</b>
                  </div>
                  <div className="obj-bar-track">
                    <div className="obj-bar-fill" style={{ width: `${d.pct}%`, background: d.pct < 60 ? '#dc2626' : d.color }} />
                  </div>
                </div>
              ))}
            </div>
            <div style={{ padding: '10px 12px', borderRadius: 10, background: 'var(--surface-subtle)', fontSize: '0.82rem', color: 'var(--muted)' }}>
              {vi ? 'Gợi ý Study Guide: Ưu tiên luyện mục tiêu "Công thức & hàm điều kiện" (< 60%).' : 'Study Guide suggestion: Focus on "Formulas & Functions" (< 60%).'}
            </div>
          </div>
        </div>
      </section>

      {/* 6. FOR TEACHERS & STUDENTS + COMMUNITY */}
      <section className="mp-band alt" aria-labelledby="mp-roles-heading">
        <div className="mp-inner">
          <div className="mp-sec-head">
            <h2 id="mp-roles-heading">{vi ? 'Thiết kế cho cả lớp học và người tự học' : 'Built for classrooms and self-learners'}</h2>
            <p>{vi ? 'Giữ trọn sức mạnh quản lý lớp học của giáo viên, đồng thời mở toàn bộ công cụ luyện thi cho cá nhân tự học.' : 'Full classroom orchestration for teachers, plus complete self-study tools for independent learners.'}</p>
          </div>
          <div className="two-col">
            <div className="mode-card">
              <span className="pill">{vi ? 'Dành cho Giáo viên' : 'For Teachers'}</span>
              <h3 style={{ margin: 0 }}>{vi ? 'Quản lý lớp, giao đề & MOS Practice Live' : 'Manage classes, assignments & MOS Practice Live'}</h3>
              <ul className="check-list">
                <li>{vi ? 'Tạo lớp, cấp mã tham gia, giao đề thực hành và thu hồi bài linh hoạt.' : 'Create classes, share join codes, assign & manage exam sets.'}</li>
                <li>{vi ? 'Tổ chức thi đấu Live Quiz & MOS Practice Live chấm trực tiếp trên Excel.' : 'Host Live Quiz & MOS Practice Live graded in real time.'}</li>
                <li>{vi ? 'Theo dõi tiến bộ từng học sinh, cảnh báo tụt điểm và xuất báo cáo.' : 'Track student progress, drop alerts, and exportable reports.'}</li>
              </ul>
            </div>
            <div className="mode-card">
              <span className="pill">{vi ? 'Dành cho Học sinh / Tự học' : 'For Students & Self-learners'}</span>
              <h3 style={{ margin: 0 }}>{vi ? 'Lộ trình cá nhân hóa & Thư viện đề cộng đồng' : 'Personalized roadmap & Community Library'}</h3>
              <ul className="check-list">
                <li>{vi ? 'Chọn kỳ thi mục tiêu (MO-110 / MO-210 / MO-310), tự học không cần vào lớp.' : 'Pick target exams (MO-110 / MO-210 / MO-310) without needing a class.'}</li>
                <li>{vi ? 'Tự tạo đề từ ngân hàng câu hỏi, trộn đề ngẫu nhiên và làm lại câu sai.' : 'Build custom practice tests, randomize pools, and retry missed tasks.'}</li>
                <li>{vi ? 'Khám phá thư viện đề cộng đồng theo môn và nhập PIN vào phòng thi đấu.' : 'Explore subject-filtered community sets and join live PIN rooms.'}</li>
              </ul>
            </div>
          </div>
        </div>
      </section>

      {/* 7. FAQ */}
      <section className="mp-band" aria-labelledby="mp-faq-heading">
        <div className="mp-inner">
          <div className="mp-sec-head">
            <h2 id="mp-faq-heading">{vi ? 'Câu hỏi thường gặp' : 'Frequently asked questions'}</h2>
          </div>
          <div className="faq-list">
            <details className="faq-item">
              <summary>{vi ? 'Có cần quyền quản trị Microsoft 365 (Admin M365) để cài không?' : 'Do I need Microsoft 365 Admin permissions?'}</summary>
              <p>{vi ? 'Không. MosPractice chạy trực tiếp trên bản Office cá nhân của bạn trên Windows, cài ở phạm vi tài khoản người dùng hiện tại (HKEY_CURRENT_USER).' : 'No. MosPractice runs on your personal Windows Office installation under the current user profile.'}</p>
            </details>
            <details className="faq-item">
              <summary>{vi ? 'Mình đang dùng bản ExcelPractice cũ thì nâng cấp có mất bài không?' : 'Will upgrading from ExcelPractice lose my data?'}</summary>
              <p>{vi ? 'Không. Bản MosPractice mới tự động sao chép cấu hình, lịch sử và thư mục tệp thực hành từ ExcelPractice cũ sang MosPractice, đồng thời vẫn đọc được mọi gói bài tập .expractice trước đây.' : 'No. MosPractice automatically migrates settings, history, and practice files from ExcelPractice and stays compatible with legacy .expractice packages.'}</p>
            </details>
            <details className="faq-item">
              <summary>{vi ? 'Học sinh tự học không có lớp có dùng được đầy đủ tính năng không?' : 'Can independent learners use all features without joining a class?'}</summary>
              <p>{vi ? 'Có. Khi đăng nhập bằng Google, bạn chọn mục tiêu MO-110 / MO-210 / MO-310 để luyện tập, tự tạo đề và xem phân tích ngay mà không cần mã lớp.' : 'Yes. Sign in with Google, choose your target MOS exams, and practice immediately without a class code.'}</p>
            </details>
            <details className="faq-item">
              <summary>{vi ? 'Cài đặt Add-in như thế nào?' : 'How do I install the Add-in?'}</summary>
              <p>
                {vi ? 'Tải gói cài tự động trong mục Tải Add-in, giải nén và bấm đúp Install.cmd — hệ thống tự nhận diện Excel 32/64-bit và cài đủ thành phần cần thiết. ' : 'Download the package from the Add-in page, unzip, and double-click Install.cmd — it auto-detects 32/64-bit Excel. '}
                <button type="button" className="link" onClick={onOpenAddin}>{vi ? 'Xem hướng dẫn cài đặt →' : 'View installation guide →'}</button>
              </p>
            </details>
          </div>
        </div>
      </section>

      {/* 8. BOTTOM CTA BAND */}
      <section className="mp-band alt">
        <div className="mp-inner">
          <div className="mp-cta-band">
            <div>
              <h2>{vi ? 'Sẵn sàng chinh phục chứng chỉ MOS?' : 'Ready to ace your MOS certification?'}</h2>
              <p>{vi ? 'Đăng nhập miễn phí với Google để lưu tiến độ, xem phân tích mục tiêu và luyện đề chuẩn GMetrix.' : 'Sign in free with Google to track mastery, drill weak objectives, and practice GMetrix-style exams.'}</p>
            </div>
            <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
              <button type="button" className="mp-cta-white" onClick={onLogin}>
                {vi ? 'Bắt đầu với Google' : 'Start with Google'}
              </button>
              <button type="button" className="mp-cta-outline" onClick={onOpenAddin}>
                {vi ? 'Tải Add-in Excel' : 'Download Excel Add-in'}
              </button>
            </div>
          </div>
        </div>
      </section>

      {/* 9. RICH FOOTER */}
      <footer className="mp-footer">
        <div className="mp-footer-grid">
          <div>
            <b style={{ fontSize: '1.05rem', display: 'block', marginBottom: 6 }}>MosPractice</b>
            <p className="muted" style={{ margin: 0, fontSize: '0.86rem', lineHeight: 1.6, maxWidth: '34ch' }}>
              {vi ? 'Nền tảng luyện thi MOS (Word MO-110, Excel MO-210, PowerPoint MO-310) chấm điểm OOXML trực tiếp trên ứng dụng Office thật.' : 'MOS practice platform (MO-110, MO-210, MO-310) with direct OOXML grading on real Office apps.'}
            </p>
          </div>
          <div>
            <h4>{vi ? 'Môn thi MOS' : 'MOS Subjects'}</h4>
            <div className="mp-footer-links">
              <button type="button" onClick={() => onSelectSubject('excel')}>Excel (MO-210)</button>
              <button type="button" onClick={() => onSelectSubject('word')}>Word (MO-110)</button>
              <button type="button" onClick={() => onSelectSubject('powerpoint')}>PowerPoint (MO-310)</button>
              <button type="button" onClick={() => onSelectSubject('neutral')}>{vi ? 'Tổng quan 3 môn' : 'All 3 subjects'}</button>
            </div>
          </div>
          <div>
            <h4>{vi ? 'Tính năng' : 'Platform'}</h4>
            <div className="mp-footer-links">
              <button type="button" onClick={onJoinPin}>{vi ? 'Vào phòng bằng PIN' : 'Join Live PIN'}</button>
              <button type="button" onClick={onOpenAddin}>{vi ? 'Tải Add-in Excel' : 'Download Add-in'}</button>
              <button type="button" onClick={onLogin}>{vi ? 'Đăng nhập / Đăng ký' : 'Sign in / Register'}</button>
            </div>
          </div>
          <div>
            <h4>{vi ? 'Bảo mật & Chấm điểm' : 'Security & Grading'}</h4>
            <p className="muted" style={{ margin: 0, fontSize: '0.82rem', lineHeight: 1.55 }}>
              {vi ? 'Bài thi và điểm số được chấm độc lập trên máy chủ bằng ExamEngine OOXML. Không thu thập dữ liệu ngoài phạm vi học tập.' : 'Submissions are verified server-side via ExamEngine OOXML.'}
            </p>
          </div>
        </div>
        <div className="mp-footer-bottom">
          <span>© {new Date().getFullYear()} MosPractice · {vi ? 'Nền tảng luyện thi MOS' : 'MOS Practice Platform'}</span>
          <span>{vi ? 'Không liên kết chính thức với Microsoft Corporation.' : 'Not affiliated with Microsoft Corporation.'}</span>
        </div>
      </footer>
    </div>
  );
}
