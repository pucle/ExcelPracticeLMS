import React, { useState } from 'react';
import { Lang, SUBJECT_META, SubjectId } from '../utils/i18n';
import { Icon } from '../components/ui/ui';

function InteractiveExcelDemo({ lang }: { lang: Lang }) {
  const [formula, setFormula] = useState('=SUM(B2:B4)');
  const [graded, setGraded] = useState<null | boolean>(null);
  const isRight = /^=\s*SUM\(\s*B2:B4\s*\)$/i.test(formula.trim());

  return (
    <div className="demo-excel" aria-label="Minh họa Excel tương tác">
      <div className="demo-excel-fx">
        <b style={{ color: 'var(--brand-excel)' }}>fx</b>
        <input
          value={formula}
          onChange={(e) => { setFormula(e.target.value); setGraded(null); }}
          aria-label="Thanh công thức Excel"
          style={{ flex: 1, border: 0, background: 'transparent', fontFamily: 'inherit', color: 'var(--ink)', outline: 'none' }}
        />
        <button type="button" className="btn sm" style={{ background: '#107C41', color: '#fff' }} onClick={() => setGraded(isRight)}>
          {lang === 'vi' ? 'Chấm thử' : 'Grade'}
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
      {graded !== null && (
        <div style={{ padding: '8px 12px', fontSize: '0.82rem', fontWeight: 700, color: graded ? '#107C41' : '#b91c1c' }}>
          {graded
            ? (lang === 'vi' ? '✓ Đạt 2/2 tiêu chí (formulaUses: SUM + cellValue: 550)' : '✓ Passed 2/2 checks (formulaUses: SUM + cellValue: 550)')
            : (lang === 'vi' ? '✕ Gợi ý: dùng =SUM(B2:B4) tại ô B5' : '✕ Hint: use =SUM(B2:B4) in cell B5')}
        </div>
      )}
    </div>
  );
}

function InteractiveWordDemo({ lang }: { lang: Lang }) {
  const [style, setStyle] = useState<'Heading 1' | 'Normal' | 'Quote'>('Heading 1');
  return (
    <div className="demo-word" aria-label="Minh họa Word tương tác">
      <div className="row" style={{ gap: 6, marginBottom: 10, flexWrap: 'wrap' }}>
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
      <div className="demo-word-ruler"><span>1</span><span>2</span><span>3</span><span>4</span><span>5</span><span>6 in</span></div>
      <div className="demo-word-page">
        <div
          style={{
            fontSize: style === 'Heading 1' ? '1.2rem' : '0.94rem',
            fontWeight: style === 'Heading 1' ? 800 : 400,
            fontStyle: style === 'Quote' ? 'italic' : 'normal',
            color: style === 'Heading 1' ? '#185ABD' : 'var(--ink)',
            borderLeft: style === 'Quote' ? '3px solid #185ABD' : 'none',
            paddingLeft: style === 'Quote' ? 12 : 0,
          }}
        >
          {lang === 'vi' ? '1. Báo cáo tổng kết quý IV' : '1. Q4 Executive Summary'}
        </div>
        <p style={{ margin: '8px 0 0', fontSize: '0.82rem', color: 'var(--muted)' }}>
          {lang === 'vi'
            ? 'Mục lục tự động (Table of Contents) nhận diện Heading 1 · Chấm OOXML trực tiếp trên word/document.xml.'
            : 'Automatic Table of Contents tracks Heading 1 · Direct OOXML grading on word/document.xml.'}
        </p>
      </div>
    </div>
  );
}

function InteractivePptDemo({ lang }: { lang: Lang }) {
  const [slide, setSlide] = useState(0);
  const [transition, setTransition] = useState<'Fade' | 'Push' | 'Wipe'>('Fade');
  const slides = [
    { t: lang === 'vi' ? 'Kế hoạch ra mắt sản phẩm' : 'Product Launch Plan', s: 'Layout: Title Slide' },
    { t: lang === 'vi' ? 'Tăng trưởng 3 quý gần nhất' : '3-Quarter Growth', s: 'Layout: Title & Content · SmartArt' },
    { t: lang === 'vi' ? 'Lộ trình triển khai 2027' : '2027 Roadmap', s: 'Layout: Section Header' },
  ];
  return (
    <div className="demo-ppt" aria-label="Minh họa PowerPoint tương tác">
      <div className="demo-ppt-thumbs">
        {slides.map((_, i) => (
          <button key={i} type="button" className={`demo-ppt-thumb ${slide === i ? 'active' : ''}`} onClick={() => setSlide(i)}>
            Slide {i + 1}
          </button>
        ))}
      </div>
      <div className="demo-ppt-stage">
        <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
          <span className="pill" style={{ fontSize: '0.72rem' }}>Transition: {transition}</span>
          <div className="row" style={{ gap: 4 }}>
            {(['Fade', 'Push', 'Wipe'] as const).map((tr) => (
              <button key={tr} type="button" className={`btn sm ${transition === tr ? '' : 'ghost'}`} style={{ padding: '2px 7px', fontSize: '0.72rem' }} onClick={() => setTransition(tr)}>
                {tr}
              </button>
            ))}
          </div>
        </div>
        <b style={{ fontSize: '1.1rem', color: 'var(--brand-ppt)' }}>{slides[slide].t}</b>
        <span style={{ fontSize: '0.8rem', color: 'var(--muted)', marginTop: 4 }}>{slides[slide].s}</span>
      </div>
    </div>
  );
}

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
      ? (vi ? 'Luyện thi MOS Word (MO-110) trực tiếp trên tài liệu Word' : 'Practice MOS Word (MO-110) directly in Microsoft Word')
      : subject === 'powerpoint'
      ? (vi ? 'Luyện thi MOS PowerPoint (MO-310) ngay trên slide thật' : 'Practice MOS PowerPoint (MO-310) on real slides')
      : (vi
          ? 'Luyện thi MOS ngay trên chính Word, Excel, PowerPoint của bạn — chấm điểm tức thì'
          : 'Practice MOS directly inside your own Word, Excel & PowerPoint — instant grading');

  const heroSub =
    subject === 'neutral'
      ? (vi
          ? 'Mô phỏng chuẩn GMetrix với chế độ Training & Testing 50 phút, phân tích mục tiêu MOS (Objectives Breakdown), Study Guide cá nhân hóa và thi đấu Live.'
          : 'GMetrix-grade Training & 50-minute Testing modes, Objectives Breakdown analytics, personalized Study Guides, and Live Quiz arena.')
      : (vi ? subMeta.descVi : subMeta.descEn);

  return (
    <div className="mos-landing">
      {/* HERO */}
      <section className="mos-hero">
        <div>
          <span className="pill" style={{ background: 'var(--cell)', color: 'var(--primary)', fontWeight: 800 }}>
            {subject === 'neutral' ? 'MOS Microsoft 365 Apps · MO-110 · MO-210 · MO-310' : `${subMeta.code} · Microsoft 365 Apps`}
          </span>
          <h1>{heroTitle}</h1>
          <p>{heroSub}</p>
          <div className="row" style={{ flexWrap: 'wrap', gap: 10 }}>
            <button className="btn lg" onClick={onLogin}>
              <Icon name="user" size={18} /> {vi ? 'Đăng nhập với Google' : 'Sign in with Google'}
            </button>
            <button className="btn ghost lg" onClick={onJoinPin}>
              <Icon name="grid" size={18} /> {vi ? 'Vào phòng bằng PIN' : 'Join with PIN'}
            </button>
            {subject !== 'neutral' && (
              <button className="btn ghost lg" onClick={() => onSelectSubject('neutral')}>
                ← {vi ? 'Xem cả 3 môn' : 'All 3 subjects'}
              </button>
            )}
          </div>
        </div>

        <div>
          {subject === 'word' ? (
            <InteractiveWordDemo lang={lang} />
          ) : subject === 'powerpoint' ? (
            <InteractivePptDemo lang={lang} />
          ) : (
            <InteractiveExcelDemo lang={lang} />
          )}
        </div>
      </section>

      {/* 3-SUBJECT OFFICE APP LAUNCHER CARDS */}
      <section aria-label={vi ? 'Chọn môn MOS' : 'Choose MOS subject'}>
        <h2 style={{ margin: '0 0 14px' }}>{vi ? 'Chọn môn luyện thi MOS' : 'Choose your MOS certification track'}</h2>
        <div className="subject-grid">
          {(['excel', 'word', 'powerpoint'] as const).map((id) => {
            const m = SUBJECT_META[id];
            return (
              <button
                key={id}
                type="button"
                className="subject-card"
                style={{ ['--card-accent' as any]: m.color }}
                onClick={() => onSelectSubject(id)}
              >
                <div className="row" style={{ justifyContent: 'space-between', width: '100%' }}>
                  <span className="launcher-badge" style={{ background: m.color, width: 38, height: 38, fontSize: '1rem' }}>{m.short}</span>
                  <span className="pill" style={{ fontWeight: 800 }}>{m.code}</span>
                </div>
                <h3>{vi ? m.nameVi : m.nameEn}</h3>
                <p>{vi ? m.descVi : m.descEn}</p>
                <span style={{ color: m.color, fontWeight: 700, fontSize: '0.88rem' }}>
                  {vi ? 'Khám phá & thử chấm tức thì →' : 'Explore & try instant grading →'}
                </span>
              </button>
            );
          })}
        </div>
      </section>

      {/* HOW IT WORKS (3 STEPS) */}
      <section>
        <h2 style={{ margin: '0 0 14px' }}>{vi ? 'Cách hoạt động trong 3 bước' : 'How it works in 3 steps'}</h2>
        <div className="subject-grid">
          {[
            [
              '1',
              vi ? 'Chọn môn & chế độ thi' : 'Pick subject & mode',
              vi ? 'Chọn Training Mode (có gợi ý, không giới hạn giờ) hoặc Testing Mode 50 phút chuẩn MOS.' : 'Choose Training Mode (hints, untimed) or 50-minute Testing Mode.',
            ],
            [
              '2',
              vi ? 'Làm ngay trên Office cá nhân' : 'Work inside real Office',
              vi ? 'Khung câu hỏi gắn cạnh Excel, Word hoặc PowerPoint — không cần quyền Admin M365.' : 'Docked task pane beside Excel, Word, or PowerPoint — no M365 admin needed.',
            ],
            [
              '3',
              vi ? 'Chấm tức thì & Ôn câu sai' : 'Instant grading & Review',
              vi ? 'Đọc trực tiếp OOXML từng tiêu chí, chấm thang 1000 và mở Study Guide luyện đúng chỗ yếu.' : 'Direct OOXML check grading on 1000-point scale with Study Guide & Missed Questions review.',
            ],
          ].map(([num, t, d]) => (
            <div key={num} className="card">
              <span className="pill" style={{ background: 'var(--cell)', color: 'var(--primary)', fontWeight: 800, marginBottom: 8 }}>
                {vi ? `Bước ${num}` : `Step ${num}`}
              </span>
              <h3 style={{ margin: '6px 0' }}>{t}</h3>
              <p className="muted" style={{ margin: 0, fontSize: '0.9rem' }}>{d}</p>
            </div>
          ))}
        </div>
      </section>

      {/* FOR TEACHERS VS STUDENTS */}
      <section className="grid-2">
        <div className="card">
          <h3 style={{ marginTop: 0 }}>{vi ? 'Dành cho Học sinh & Người tự học' : 'For Students & Self-learners'}</h3>
          <ul className="plain-list">
            <li>{vi ? 'Tự học đầy đủ 3 môn không bắt buộc phải có mã lớp.' : 'Full self-study access across all 3 exams without needing a class code.'}</li>
            <li>{vi ? 'Lưu và làm tiếp (Saved Tests), ôn lại câu sai (Review Missed Questions).' : 'Saved & Completed Tests plus 1-click Review Missed Questions.'}</li>
            <li>{vi ? 'Study Guide theo từng mục tiêu MOS và kế hoạch ôn theo ngày thi.' : 'Objective-level Study Guide & countdown study plan.'}</li>
          </ul>
          <button className="btn" onClick={onLogin}>{vi ? 'Bắt đầu tự học miễn phí' : 'Start practicing free'}</button>
        </div>
        <div className="card">
          <h3 style={{ marginTop: 0 }}>{vi ? 'Dành cho Giáo viên & Trung tâm' : 'For Teachers & Training Centers'}</h3>
          <ul className="plain-list">
            <li>{vi ? 'Quản lý lớp, giao bài theo chế độ Training/Testing và tổ chức thi đấu Live.' : 'Manage classes, assign Training/Testing exams, and host Live arenas.'}</li>
            <li>{vi ? 'Báo cáo Objectives Breakdown, Heatmap lớp × mục tiêu và xuất CSV/PDF.' : 'Objectives Breakdown, class × objective heatmaps, and CSV/PDF export.'}</li>
            <li>{vi ? 'Thư viện đề cộng đồng và công cụ tự ra đề chuẩn MOS.' : 'Community exam library and visual MOS authoring tools.'}</li>
          </ul>
          <div className="row" style={{ gap: 8 }}>
            <button className="btn ghost" onClick={onOpenAddin}>{vi ? 'Hướng dẫn cài Add-in / App' : 'Install guide'}</button>
          </div>
        </div>
      </section>

      {/* FAQ */}
      <section>
        <h2 style={{ margin: '0 0 14px' }}>{vi ? 'Câu hỏi thường gặp (FAQ)' : 'Frequently Asked Questions'}</h2>
        <div className="faq-list">
          {[
            [
              vi ? 'Có cần quyền quản trị viên Microsoft 365 không?' : 'Do I need Microsoft 365 Admin permissions?',
              vi ? 'Không. Ứng dụng và Add-in chạy trực tiếp trên Office cá nhân (2016/2019/2021/365) mà không cần quyền Admin.' : 'No. Everything runs directly on your personal desktop Office without admin rights.',
            ],
            [
              vi ? 'Tôi có thể tự học mà không cần vào lớp của giáo viên không?' : 'Can I self-study without joining a class?',
              vi ? 'Hoàn toàn được. Bạn chỉ cần đăng nhập Google, chọn các kỳ thi mục tiêu và làm bài ngay.' : 'Yes! Sign in with Google, pick your target exams, and start practicing immediately.',
            ],
            [
              vi ? 'Hệ thống chấm điểm bằng cách nào?' : 'How are Office files graded?',
              vi ? 'Bộ chấm C# .NET 8 đọc trực tiếp cấu trúc OOXML (.xlsx/.docx/.pptx) theo từng tiêu chí, chấm chuẩn xác công thức, định dạng, bảng, biểu đồ và đối tượng.' : 'Our .NET 8 OOXML engine inspects the exact file structure for formulas, formatting, tables, charts, and layout.',
            ],
          ].map(([q, a]) => (
            <details key={q} className="faq-item">
              <summary>{q}</summary>
              <p>{a}</p>
            </details>
          ))}
        </div>
      </section>
    </div>
  );
}
