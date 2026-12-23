import React, { useEffect, useState } from 'react';
import { apiFetch, UserInfo } from '../api/client';
import { HelpTip } from '../components/HelpTutorial';

type SubjectApp = 'excel' | 'word' | 'powerpoint';
type StudioTab = 'exams' | 'recorder' | 'compose' | 'analysis' | 'inbox';

interface SubjectConfig {
  app: SubjectApp;
  name: string;
  examCode: string;
  color: string;
  softBg: string;
  ext: string;
  desc: string;
  templates: { title: string; summary: string }[];
  checks: string[];
  objectives: string[];
}

const SUBJECT_CONFIGS: Record<SubjectApp, SubjectConfig> = {
  excel: {
    app: 'excel',
    name: 'Microsoft Excel',
    examCode: 'MO-210',
    color: '#107C41',
    softBg: 'rgba(16, 124, 65, 0.08)',
    ext: '.xlsx',
    desc: 'Bảng tính, công thức hàm (SUM/IF/XLOOKUP), bảng Table, biểu đồ, Conditional Formatting và in ấn.',
    templates: [
      { title: 'Báo cáo doanh số Quý (Excel MO-210)', summary: 'Công thức SUM/AVERAGE, Table, Biểu đồ cột' },
      { title: 'Quản lý tồn kho & lọc dữ liệu', summary: 'Conditional Formatting, Sparkline, Page Setup' },
    ],
    checks: ['cellValue', 'formulaUses', 'cellProperty', 'numberFormat', 'tableExists', 'tableProperty', 'chartProperty', 'conditionalFormat', 'sparkline', 'pageSetup', 'sheetProperty'],
    objectives: ['MO210.1 Quản lý trang tính & sổ làm việc', 'MO210.2 Ô & vùng dữ liệu', 'MO210.3 Bảng & dữ liệu bảng', 'MO210.4 Công thức & hàm', 'MO210.5 Biểu đồ'],
  },
  word: {
    app: 'word',
    name: 'Microsoft Word',
    examCode: 'MO-110',
    color: '#185ABD',
    softBg: 'rgba(24, 90, 189, 0.08)',
    ext: '.docx',
    desc: 'Soạn thảo văn bản, Style, Section, Bảng & Danh sách, Mục lục (TOC), Footnote, Đồ họa và Track Changes.',
    templates: [
      { title: 'Báo cáo hành chính chuẩn (Word MO-110)', summary: 'Heading Styles, Page Setup, Header/Footer, TOC' },
      { title: 'Tài liệu cộng tác & Đồ họa', summary: 'Bảng, SmartArt, Wrap Text, Alt Text, Track Changes' },
    ],
    checks: ['wordTextContains', 'wordParagraphStyle', 'wordFontFormat', 'wordParagraphFormat', 'wordPageSetup', 'wordPageDesign', 'wordHeaderFooter', 'wordTableExists', 'wordTableAdvanced', 'wordList', 'wordTocExists', 'wordFootnoteExists', 'wordGraphic', 'wordComment', 'wordTrackChanges', 'wordAccessibility'],
    objectives: ['MO110.1 Quản lý tài liệu', 'MO110.2 Văn bản, đoạn & section', 'MO110.3 Bảng & danh sách', 'MO110.4 Tham chiếu (TOC, Footnote)', 'MO110.5 Đồ họa', 'MO110.6 Cộng tác'],
  },
  powerpoint: {
    app: 'powerpoint',
    name: 'Microsoft PowerPoint',
    examCode: 'MO-310',
    color: '#C43E1C',
    softBg: 'rgba(196, 62, 28, 0.08)',
    ext: '.pptx',
    desc: 'Slide Master, quản lý slide & section, văn bản/hình/ảnh, bảng/biểu đồ/SmartArt/Media, chuyển cảnh & hiệu ứng.',
    templates: [
      { title: 'Giới thiệu sản phẩm mới (PowerPoint MO-310)', summary: 'Slide Size 16:9, Layout, Section, Transition & Animation' },
      { title: 'Báo cáo dữ liệu & Đa phương tiện', summary: 'Table, Chart, SmartArt, Audio/Video, Alt Text' },
    ],
    checks: ['pptSlideSize', 'pptSlideCount', 'pptSlideText', 'pptSlideLayout', 'pptSlideHidden', 'pptSlideBackground', 'pptSectionExists', 'pptMasterTheme', 'pptTextFormat', 'pptShape', 'pptTable', 'pptChart', 'pptSmartArtExists', 'pptMedia', 'pptTransition', 'pptAnimation', 'pptAccessibility'],
    objectives: ['MO310.1 Quản lý bản trình bày', 'MO310.2 Quản lý slide', 'MO310.3 Văn bản, hình & ảnh', 'MO310.4 Bảng, biểu đồ, SmartArt, 3D, Media', 'MO310.5 Chuyển cảnh & hiệu ứng'],
  },
};

export function AuthoringStudioPage({ user }: { user: UserInfo }) {
  // Phase 5 Step 1: Mandatory Subject Picker before entering the subject-themed editor
  const [selectedApp, setSelectedApp] = useState<SubjectApp | null>(null);
  const [tab, setTab] = useState<StudioTab>('exams');
  const [exams, setExams] = useState<any[]>([]);
  const [msg, setMsg] = useState('');
  const [validationRes, setValidationRes] = useState<{ valid: boolean; errors: string[]; warnings: string[] } | null>(null);

  // Quick exam composer / editor state
  const [title, setTitle] = useState('Đề thi thử MOS mới');
  const [passingScore, setPassingScore] = useState(700);
  const [duration, setDuration] = useState(50);
  const [isPublic, setIsPublic] = useState(false);

  // Solution Recorder (Before/After Diff)
  const [beforeFile, setBeforeFile] = useState<File | null>(null);
  const [afterFile, setAfterFile] = useState<File | null>(null);
  const [wrapAnyOf, setWrapAnyOf] = useState(false);
  const [suggestedChecks, setSuggestedChecks] = useState<any[]>([]);

  // Auto-Compose & Seed Variant
  const [composeCount, setComposeCount] = useState(10);
  const [composedExam, setComposedExam] = useState<any | null>(null);
  const [studentSeed, setStudentSeed] = useState('SV2026001');
  const [variantPreview, setVariantPreview] = useState<any | null>(null);

  // Item Analysis
  const [analysisExamId, setAnalysisExamId] = useState('mo210-sample-1');
  const [analysisItems, setAnalysisItems] = useState<any[]>([]);

  // Phase 5: Classification Inbox (Unclassified / Needs Review)
  const [inboxItems, setInboxItems] = useState<any[]>([]);
  const [inboxChoices, setInboxChoices] = useState<Record<string, SubjectApp>>({});
  const [inboxSelected, setInboxSelected] = useState<Record<string, boolean>>({});

  const isStaff = user.role === 'admin' || user.role === 'teacher';
  const cfg = selectedApp ? SUBJECT_CONFIGS[selectedApp] : null;

  const chooseSubject = (nextApp: SubjectApp, starterTitle?: string) => {
    const hasDraft = suggestedChecks.length > 0 || composedExam !== null;
    if (selectedApp && selectedApp !== nextApp && hasDraft) {
      const ok = window.confirm(
        `Chuyển từ ${SUBJECT_CONFIGS[selectedApp].name} sang ${SUBJECT_CONFIGS[nextApp].name}?\n\nCác tiêu chí chấm (checks) và đề ghép tạm của môn hiện tại sẽ bị xóa vì không hợp lệ cho môn mới.`,
      );
      if (!ok) return;
    }
    setSelectedApp(nextApp);
    setSuggestedChecks([]);
    setComposedExam(null);
    setBeforeFile(null);
    setAfterFile(null);
    setValidationRes(null);
    setTitle(starterTitle || `Đề thi thử ${SUBJECT_CONFIGS[nextApp].name} (${SUBJECT_CONFIGS[nextApp].examCode})`);
    setAnalysisExamId(nextApp === 'word' ? 'mo110-sample-1' : nextApp === 'powerpoint' ? 'mo310-sample-1' : 'mo210-sample-1');
  };

  const loadExams = (app: SubjectApp) => {
    apiFetch<any>(`/api/authoring/exams?app=${app}`)
      .then((d) => setExams(d.items || []))
      .catch(() => setExams([]));
  };

  const loadInbox = () => {
    apiFetch<any>('/api/authoring/classification/inbox')
      .then((d) => {
        const list = d.items || [];
        setInboxItems(list);
        const ch: Record<string, SubjectApp> = {};
        const sel: Record<string, boolean> = {};
        for (const it of list) {
          const k = `${it.entity_type}:${it.id}`;
          ch[k] = (it.suggested_app === 'word' || it.suggested_app === 'powerpoint' ? it.suggested_app : 'excel') as SubjectApp;
          sel[k] = true;
        }
        setInboxChoices(ch);
        setInboxSelected(sel);
      })
      .catch(() => setInboxItems([]));
  };

  useEffect(() => {
    if (selectedApp && tab === 'exams') loadExams(selectedApp);
    if (tab === 'inbox') loadInbox();
  }, [tab, selectedApp]);

  const validateCurrentExam = async () => {
    if (!selectedApp) return;
    try {
      const res = await apiFetch<any>('/api/authoring/validate', {
        method: 'POST',
        body: JSON.stringify({
          app: selectedApp,
          title,
          exam: composedExam || { projects: suggestedChecks.length ? [{ id: 'p1', tasks: [{ id: 't1', checks: suggestedChecks }] }] : [] },
        }),
      });
      setValidationRes(res);
      setMsg(res.valid ? `Đề hợp lệ cho môn ${SUBJECT_CONFIGS[selectedApp].name}.` : `Phát hiện ${res.errors.length} lỗi lệch môn/cấu trúc.`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể kiểm tra đề.');
    }
  };

  const createExam = async () => {
    if (!selectedApp) return;
    try {
      const res = await apiFetch<any>('/api/authoring/exams', {
        method: 'POST',
        body: JSON.stringify({
          app: selectedApp,
          office_version: 'M365',
          title,
          passing_score: passingScore,
          duration_minutes: duration,
          is_public: isPublic,
          summary: `Khởi tạo từ Authoring Studio (${SUBJECT_CONFIGS[selectedApp].examCode})`,
          exam: composedExam || { app: selectedApp, projects: [] },
        }),
      });
      setMsg(`Đã lưu đề "${res.title}" (v${res.version}, mã ${res.id}).`);
      loadExams(selectedApp);
    } catch (e: any) {
      setMsg(e.message || 'Không thể lưu đề.');
    }
  };

  const forkExam = async (id: string) => {
    if (!selectedApp) return;
    try {
      const res = await apiFetch<any>(`/api/authoring/exams/${encodeURIComponent(id)}/fork`, { method: 'POST' });
      setMsg(`Đã nhân bản thành "${res.title}" (${res.id}).`);
      loadExams(selectedApp);
    } catch (e: any) {
      setMsg(e.message || 'Nhân bản thất bại.');
    }
  };

  const runDiffRecorder = async () => {
    if (!selectedApp || !beforeFile || !afterFile) {
      setMsg('Vui lòng chọn đủ cả 2 file: file gốc (Trước) và file đã làm mẫu (Sau).');
      return;
    }
    try {
      const fd = new FormData();
      fd.append('app', selectedApp);
      fd.append('wrap_any_of', String(wrapAnyOf));
      fd.append('before_file', beforeFile);
      fd.append('after_file', afterFile);
      const data = await apiFetch<any>('/api/authoring/diff-suggest', { method: 'POST', body: fd });
      setSuggestedChecks(data.checks || []);
      setMsg(`Đã phát hiện ${data.count} tiêu chí chấm tự động cho ${SUBJECT_CONFIGS[selectedApp].name}.`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể phân tích file.');
    }
  };

  const runCompose = async () => {
    if (!selectedApp) return;
    try {
      const res = await apiFetch<any>('/api/authoring/compose', {
        method: 'POST',
        body: JSON.stringify({
          app: selectedApp,
          title: `Đề ghép ${SUBJECT_CONFIGS[selectedApp].examCode} (${composeCount} câu)`,
          task_count: composeCount,
          duration_minutes: duration,
          passing_score: passingScore,
          shuffle: true,
        }),
      });
      setComposedExam(res.exam);
      setMsg(`Đã ghép đề gồm ${res.task_count} câu từ ngân hàng ${SUBJECT_CONFIGS[selectedApp].name}.`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể ghép đề.');
    }
  };

  const runSeedVariant = async () => {
    if (!composedExam) return setMsg('Hãy ghép đề trước khi tạo biến thể theo mã học sinh.');
    try {
      const res = await apiFetch<any>('/api/authoring/seed-variant', {
        method: 'POST',
        body: JSON.stringify({ exam: composedExam, student_seed: studentSeed }),
      });
      setVariantPreview(res);
      setMsg(`Đã tạo biến thể chống chép cho mã "${studentSeed}".`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể tạo biến thể.');
    }
  };

  const loadAnalysis = async () => {
    try {
      const res = await apiFetch<any>(`/api/authoring/item-analysis/${encodeURIComponent(analysisExamId)}`);
      setAnalysisItems(res.items || []);
    } catch (e: any) {
      setMsg(e.message || 'Chưa có dữ liệu phân tích.');
    }
  };

  const confirmInboxBatch = async () => {
    const batch = inboxItems
      .filter((it) => inboxSelected[`${it.entity_type}:${it.id}`])
      .map((it) => ({
        entity_type: it.entity_type,
        id: it.id,
        app: inboxChoices[`${it.entity_type}:${it.id}`] || 'excel',
        suggested_app: it.suggested_app || '',
      }));
    if (batch.length === 0) return setMsg('Hãy chọn ít nhất 1 mục để xác nhận.');
    try {
      const res = await apiFetch<any>('/api/authoring/classification/confirm', {
        method: 'POST',
        body: JSON.stringify({ items: batch }),
      });
      setMsg(`Đã xác nhận phân loại môn cho ${res.confirmed} mục và ghi nhật ký.`);
      loadInbox();
    } catch (e: any) {
      setMsg(e.message || 'Không thể lưu phân loại.');
    }
  };

  // STEP 1: Mandatory 3-Card Subject Picker
  if (!selectedApp || !cfg) {
    return (
      <div className="page-wrap" style={{ maxWidth: 1120, margin: '0 auto', padding: '20px 16px' }}>
        <div style={{ marginBottom: 20 }}>
          <span className="pill" style={{ marginBottom: 8 }}>Bước 1 / 2 · Chọn môn thi</span>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <h1 style={{ margin: '4px 0 6px', fontSize: 26 }}>Authoring Studio — Chọn môn để bắt đầu soạn đề</h1>
            <HelpTip topic="authoring" label="Hướng dẫn sử dụng Authoring Studio" />
          </div>
          <p className="muted" style={{ margin: 0 }}>
            Mỗi đề thi chỉ thuộc 1 môn duy nhất. Sau khi chọn môn, giao diện, kiểu check OOXML, mẫu khởi đầu và cây mục tiêu MOS sẽ tự chuyển đúng theo môn đó.
          </p>
        </div>

        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(300px, 1fr))', gap: 16 }}>
          {(['excel', 'word', 'powerpoint'] as SubjectApp[]).map((app) => {
            const s = SUBJECT_CONFIGS[app];
            return (
              <div
                key={app}
                className="card"
                style={{
                  borderTop: `4px solid ${s.color}`,
                  display: 'flex',
                  flexDirection: 'column',
                  justifyContent: 'space-between',
                  gap: 14,
                  padding: 20,
                }}
              >
                <div>
                  <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 8 }}>
                    <span style={{ fontWeight: 700, fontSize: 12, padding: '3px 9px', borderRadius: 999, background: s.softBg, color: s.color }}>
                      {s.examCode} · {s.ext}
                    </span>
                    <span className="muted" style={{ fontSize: 12 }}>{s.checks.length} kiểu check</span>
                  </div>
                  <h2 style={{ margin: '0 0 6px', fontSize: 20, color: s.color }}>{s.name}</h2>
                  <p className="muted" style={{ fontSize: 13.5, lineHeight: 1.5, margin: '0 0 12px' }}>{s.desc}</p>
                  <div style={{ fontSize: 12.5, fontWeight: 600, marginBottom: 6 }}>Mẫu bắt đầu nhanh:</div>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                    {s.templates.map((tpl) => (
                      <button
                        key={tpl.title}
                        type="button"
                        className="btn ghost sm"
                        style={{ textAlign: 'left', justifyContent: 'flex-start', padding: '8px 10px', height: 'auto', whiteSpace: 'normal', border: '1px solid var(--border-subtle)' }}
                        onClick={() => chooseSubject(app, tpl.title)}
                      >
                        <div>
                          <div style={{ fontWeight: 600 }}>{tpl.title}</div>
                          <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{tpl.summary}</div>
                        </div>
                      </button>
                    ))}
                  </div>
                </div>
                <button
                  type="button"
                  className="btn primary"
                  style={{ background: s.color, borderColor: s.color, width: '100%' }}
                  onClick={() => chooseSubject(app)}
                >
                  Soạn đề {s.name} ({s.examCode}) →
                </button>
              </div>
            );
          })}
        </div>
      </div>
    );
  }

  return (
    <div className="page-wrap" data-subject={selectedApp} style={{ maxWidth: 1180, margin: '0 auto', padding: '16px' }}>
      <div className="card" style={{ borderLeft: `5px solid ${cfg.color}`, marginBottom: 16, display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 12 }}>
        <div>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <span style={{ fontWeight: 700, fontSize: 12, padding: '2px 8px', borderRadius: 999, background: cfg.softBg, color: cfg.color }}>
              {cfg.examCode} · {cfg.ext}
            </span>
            <h1 style={{ margin: 0, fontSize: 20 }}>Authoring Studio — {cfg.name}</h1>
          </div>
          <p className="muted" style={{ margin: '4px 0 0', fontSize: 13 }}>
            Đang hiển thị riêng {cfg.checks.length} kiểu check OOXML và {cfg.objectives.length} nhóm mục tiêu của {cfg.examCode}.
          </p>
        </div>
        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          <button type="button" className="btn" onClick={validateCurrentExam}>Kiểm tra đề (Validate)</button>
          <button type="button" className="btn" onClick={() => setSelectedApp(null)}>Đổi môn...</button>
        </div>
      </div>

      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginBottom: 16 }}>
        {([
          ['exams', `Quản lý đề ${cfg.examCode}`],
          ['recorder', `Ghi lời giải (${cfg.ext})`],
          ['compose', 'Ghép đề & Biến thể'],
          ['inbox', 'Hộp thư phân loại môn'],
          ...(isStaff ? [['analysis', 'Phân tích chất lượng câu']] : []),
        ] as [StudioTab, string][]).map(([k, label]) => (
          <button
            key={k}
            type="button"
            className={`btn ${tab === k ? 'primary' : ''}`}
            style={tab === k ? { background: cfg.color, borderColor: cfg.color } : undefined}
            onClick={() => setTab(k)}
          >
            {label}
          </button>
        ))}
      </div>

      {msg && (
        <div className="card" style={{ marginBottom: 14, borderLeft: `4px solid ${cfg.color}`, padding: '10px 14px', fontSize: 13.5 }}>
          {msg}
        </div>
      )}

      {validationRes && (
        <div className="card" style={{ marginBottom: 14, borderLeft: `4px solid ${validationRes.valid ? '#107C41' : '#C50F1F'}`, padding: '10px 14px', fontSize: 13 }}>
          <b>{validationRes.valid ? '✓ Kiểm tra hợp lệ theo môn ' + cfg.examCode : '✗ Phát hiện lỗi cần sửa'}</b>
          {validationRes.errors.map((e, i) => <div key={i} style={{ color: '#C50F1F', marginTop: 4 }}>• {e}</div>)}
          {validationRes.warnings.map((w, i) => <div key={i} className="muted" style={{ marginTop: 4 }}>• Cảnh báo: {w}</div>)}
        </div>
      )}

      {tab === 'exams' && (
        <div style={{ display: 'grid', gridTemplateColumns: '1fr 1.25fr', gap: 16 }}>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Tạo đề {cfg.examCode} mới</h3>
            <label className="field-label">Tên đề thi</label>
            <input className="input" value={title} onChange={(e) => setTitle(e.target.value)} style={{ marginBottom: 10, width: '100%' }} />
            <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10, marginBottom: 10 }}>
              <div>
                <label className="field-label">Điểm đạt (thang 1000)</label>
                <input type="number" className="input" value={passingScore} onChange={(e) => setPassingScore(Number(e.target.value))} style={{ width: '100%' }} />
              </div>
              <div>
                <label className="field-label">Thời gian (phút)</label>
                <input type="number" className="input" value={duration} onChange={(e) => setDuration(Number(e.target.value))} style={{ width: '100%' }} />
              </div>
            </div>
            <label style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 12, fontSize: 13.5 }}>
              <input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} />
              Chia sẻ công khai lên Thư viện cộng đồng
            </label>
            <div style={{ marginBottom: 12 }}>
              <div style={{ fontSize: 12, fontWeight: 700, marginBottom: 4 }}>Cây mục tiêu {cfg.examCode}:</div>
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 4 }}>
                {cfg.objectives.map((o) => (
                  <span key={o} style={{ fontSize: 11.5, padding: '2px 7px', borderRadius: 4, background: cfg.softBg, color: cfg.color }}>{o}</span>
                ))}
              </div>
            </div>
            <button type="button" className="btn primary" style={{ background: cfg.color, borderColor: cfg.color }} onClick={createExam}>
              Lưu phiên bản đề {cfg.examCode}
            </button>
          </div>

          <div className="card">
            <h3 style={{ marginTop: 0 }}>Danh sách đề {cfg.name} ({exams.length})</h3>
            {exams.length === 0 ? (
              <p className="muted">Chưa có đề {cfg.examCode} nào. Hãy tạo mới hoặc ghép đề từ ngân hàng câu hỏi.</p>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                {exams.map((ex) => (
                  <div key={ex.id} style={{ border: '1px solid var(--border)', borderRadius: 8, padding: 12, display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 10 }}>
                    <div>
                      <div style={{ fontWeight: 600 }}>{ex.title}</div>
                      <div className="muted" style={{ fontSize: 12 }}>
                        {cfg.examCode} · v{ex.version} · {ex.duration_minutes}p · Đạt {ex.passing_score}/1000
                      </div>
                    </div>
                    <button type="button" className="btn sm" onClick={() => forkExam(ex.id)}>Nhân bản</button>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      {tab === 'recorder' && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Ghi lời giải tự động — {cfg.name} ({cfg.ext})</h3>
          <p className="muted" style={{ marginTop: 0 }}>
            Chỉ chấp nhận tệp <b>{cfg.ext}</b>. Hệ thống so sánh file gốc (Trước) và file đã làm mẫu (Sau) để gợi ý các check thuộc nhóm: <code>{cfg.checks.slice(0, 6).join(', ')}...</code>
          </p>
          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 12, marginBottom: 12 }}>
            <div>
              <label className="field-label">1. File gốc (Trước khi làm, {cfg.ext})</label>
              <input type="file" accept={cfg.ext} onChange={(e) => setBeforeFile(e.target.files?.[0] || null)} />
            </div>
            <div>
              <label className="field-label">2. File đã làm mẫu (Sau khi làm, {cfg.ext})</label>
              <input type="file" accept={cfg.ext} onChange={(e) => setAfterFile(e.target.files?.[0] || null)} />
            </div>
          </div>
          <label style={{ display: 'flex', alignItems: 'center', gap: 8, marginBottom: 12, fontSize: 13.5 }}>
            <input type="checkbox" checked={wrapAnyOf} onChange={(e) => setWrapAnyOf(e.target.checked)} />
            Cho phép nhiều cách làm đúng (bọc bằng <code>anyOf</code>)
          </label>
          <button type="button" className="btn primary" style={{ background: cfg.color, borderColor: cfg.color }} onClick={runDiffRecorder}>
            So sánh & Gợi ý tiêu chí chấm
          </button>
          {suggestedChecks.length > 0 && (
            <pre style={{ marginTop: 14, background: 'var(--bg-subtle)', padding: 12, borderRadius: 8, overflowX: 'auto', fontSize: 12.5 }}>
              {JSON.stringify(suggestedChecks, null, 2)}
            </pre>
          )}
        </div>
      )}

      {tab === 'compose' && (
        <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 16 }}>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Ghép đề ngẫu nhiên — {cfg.examCode}</h3>
            <label className="field-label">Số câu muốn ghép</label>
            <input type="number" min={1} max={35} className="input" value={composeCount} onChange={(e) => setComposeCount(Number(e.target.value))} style={{ width: '100%', marginBottom: 12 }} />
            <button type="button" className="btn primary" style={{ background: cfg.color, borderColor: cfg.color }} onClick={runCompose}>
              Ghép đề từ ngân hàng {cfg.examCode}
            </button>
            {composedExam && (
              <p style={{ marginTop: 12, fontSize: 13 }}>
                Đã tạo bộ đề tạm gồm <b>{composedExam.projects?.[0]?.tasks?.length || 0}</b> câu. Bạn có thể bấm <b>Kiểm tra đề (Validate)</b> hoặc lưu ở tab Quản lý đề.
              </p>
            )}
          </div>
          <div className="card">
            <h3 style={{ marginTop: 0 }}>Biến thể số liệu chống chép theo Seed</h3>
            <label className="field-label">Mã học sinh / Seed</label>
            <input className="input" value={studentSeed} onChange={(e) => setStudentSeed(e.target.value)} style={{ width: '100%', marginBottom: 12 }} />
            <button type="button" className="btn" onClick={runSeedVariant}>Xem trước biến thể</button>
            {variantPreview && (
              <pre style={{ marginTop: 12, background: 'var(--bg-subtle)', padding: 10, borderRadius: 8, fontSize: 12, maxHeight: 220, overflow: 'auto' }}>
                {JSON.stringify(variantPreview, null, 2)}
              </pre>
            )}
          </div>
        </div>
      )}

      {tab === 'inbox' && (
        <div className="card">
          <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', flexWrap: 'wrap', gap: 10, marginBottom: 12 }}>
            <div>
              <h3 style={{ margin: 0 }}>Hộp thư phân loại môn ({inboxItems.length} mục cần xác nhận)</h3>
              <p className="muted" style={{ margin: '4px 0 0', fontSize: 13 }}>
                Hệ thống tự gợi ý môn dựa trên nội dung & kiểu check, nhưng <b>chỉ lưu sau khi bạn xác nhận theo lô</b> (có nhật ký và migration quay lại được).
              </p>
            </div>
            <button type="button" className="btn primary" style={{ background: cfg.color, borderColor: cfg.color }} onClick={confirmInboxBatch} disabled={inboxItems.length === 0}>
              Xác nhận phân loại lô đã chọn
            </button>
          </div>
          {inboxItems.length === 0 ? (
            <p className="muted">Tất cả câu hỏi và bộ đề hiện đã được phân loại môn rõ ràng.</p>
          ) : (
            <div style={{ overflowX: 'auto' }}>
              <table className="tbl" style={{ width: '100%' }}>
                <thead>
                  <tr>
                    <th style={{ width: 32 }}>Chọn</th>
                    <th>Loại</th>
                    <th>Tiêu đề</th>
                    <th>Gợi ý & Lý do</th>
                    <th>Môn xác nhận</th>
                  </tr>
                </thead>
                <tbody>
                  {inboxItems.map((it) => {
                    const k = `${it.entity_type}:${it.id}`;
                    return (
                      <tr key={k}>
                        <td>
                          <input
                            type="checkbox"
                            checked={!!inboxSelected[k]}
                            onChange={(e) => setInboxSelected((s) => ({ ...s, [k]: e.target.checked }))}
                          />
                        </td>
                        <td>{it.entity_type === 'exam_set' ? 'Bộ đề' : 'Câu hỏi'}</td>
                        <td><b>{it.title}</b></td>
                        <td className="muted" style={{ fontSize: 12 }}>{it.reason}</td>
                        <td>
                          <select
                            className="input"
                            value={inboxChoices[k] || 'excel'}
                            onChange={(e) => setInboxChoices((c) => ({ ...c, [k]: e.target.value as SubjectApp }))}
                          >
                            <option value="excel">Excel (MO-210)</option>
                            <option value="word">Word (MO-110)</option>
                            <option value="powerpoint">PowerPoint (MO-310)</option>
                          </select>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </div>
      )}

      {tab === 'analysis' && isStaff && (
        <div className="card">
          <h3 style={{ marginTop: 0 }}>Phân tích chất lượng câu hỏi (Item Analysis)</h3>
          <div style={{ display: 'flex', gap: 8, marginBottom: 14 }}>
            <input className="input" value={analysisExamId} onChange={(e) => setAnalysisExamId(e.target.value)} style={{ maxWidth: 280 }} />
            <button type="button" className="btn primary" style={{ background: cfg.color, borderColor: cfg.color }} onClick={loadAnalysis}>Xem phân tích</button>
          </div>
          {analysisItems.length === 0 ? (
            <p className="muted">Chưa có lượt làm bài cho đề này.</p>
          ) : (
            <table className="tbl" style={{ width: '100%' }}>
              <thead>
                <tr><th>Câu</th><th>Mục tiêu</th><th>Lượt</th><th>Tỷ lệ đạt</th><th>Bỏ trống</th><th>Cảnh báo</th></tr>
              </thead>
              <tbody>
                {analysisItems.map((it) => (
                  <tr key={it.task_id}>
                    <td><b>{it.task_id}</b></td>
                    <td>{it.objective_id}</td>
                    <td>{it.total_responses}</td>
                    <td>{it.pass_rate_pct}%</td>
                    <td>{it.blank_rate_pct}%</td>
                    <td>{(it.flags || []).join(', ') || 'Ổn định'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          )}
        </div>
      )}
    </div>
  );
}
