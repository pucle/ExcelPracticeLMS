import React, { useEffect, useState } from 'react';
import { apiFetch, UserInfo } from '../api/client';

type StudioTab = 'exams' | 'recorder' | 'compose' | 'analysis';

const APP_COLORS: Record<string, string> = {
  excel: '#107C41',
  word: '#185ABD',
  powerpoint: '#C43E1C',
};

export function AuthoringStudioPage({ user }: { user: UserInfo }) {
  const [tab, setTab] = useState<StudioTab>('exams');
  const [appFilter, setAppFilter] = useState<'excel' | 'word' | 'powerpoint'>('excel');
  const [exams, setExams] = useState<any[]>([]);
  const [msg, setMsg] = useState('');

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

  const isStaff = user.role === 'admin' || user.role === 'teacher';

  const loadExams = () => {
    apiFetch<any>(`/api/authoring/exams?app=${appFilter}`)
      .then((d) => setExams(d.items || []))
      .catch(() => setExams([]));
  };

  useEffect(() => {
    if (tab === 'exams') loadExams();
  }, [tab, appFilter]);

  const createExam = async () => {
    try {
      const res = await apiFetch<any>('/api/authoring/exams', {
        method: 'POST',
        body: JSON.stringify({
          app: appFilter,
          office_version: 'M365',
          title,
          passing_score: passingScore,
          duration_minutes: duration,
          is_public: isPublic,
          summary: 'Khởi tạo từ Authoring Studio',
          exam: composedExam || { projects: [] },
        }),
      });
      setMsg(`Đã lưu đề "${res.title}" (v${res.version}, mã ${res.id}).`);
      loadExams();
    } catch (e: any) {
      setMsg(e.message || 'Không thể lưu đề.');
    }
  };

  const forkExam = async (id: string) => {
    try {
      const res = await apiFetch<any>(`/api/authoring/exams/${encodeURIComponent(id)}/fork`, { method: 'POST' });
      setMsg(`Đã nhân bản thành "${res.title}" (${res.id}).`);
      loadExams();
    } catch (e: any) {
      setMsg(e.message || 'Nhân bản thất bại.');
    }
  };

  const runDiffRecorder = async () => {
    if (!beforeFile || !afterFile) {
      setMsg('Vui lòng chọn đủ cả 2 file: file gốc (Trước) và file đã làm mẫu (Sau).');
      return;
    }
    try {
      const fd = new FormData();
      fd.append('app', appFilter);
      fd.append('wrap_any_of', String(wrapAnyOf));
      fd.append('before_file', beforeFile);
      fd.append('after_file', afterFile);
      const data = await apiFetch<any>('/api/authoring/diff-suggest', {
        method: 'POST',
        body: fd,
      });
      setSuggestedChecks(data.checks || []);
      setMsg(`Đã phát hiện ${data.count} tiêu chí chấm tự động từ sự khác biệt OOXML.`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể phân tích file.');
    }
  };

  const runCompose = async () => {
    try {
      const res = await apiFetch<any>('/api/authoring/compose', {
        method: 'POST',
        body: JSON.stringify({
          app: appFilter,
          title: `Đề ghép ${appFilter.toUpperCase()} (${composeCount} câu)`,
          task_count: composeCount,
          duration_minutes: duration,
          passing_score: passingScore,
          shuffle: true,
        }),
      });
      setComposedExam(res.exam);
      setMsg(`Đã ghép đề gồm ${res.task_count} câu từ ngân hàng mẫu.`);
    } catch (e: any) {
      setMsg(e.message || 'Ghép đề thất bại.');
    }
  };

  const runSeedVariant = async () => {
    if (!composedExam) {
      setMsg('Hãy bấm "Ghép đề ngẫu nhiên" trước khi tạo biến thể theo seed.');
      return;
    }
    try {
      const res = await apiFetch<any>('/api/authoring/seed-variant', {
        method: 'POST',
        body: JSON.stringify({ exam: composedExam, student_seed: studentSeed }),
      });
      setVariantPreview(res);
      setMsg(`Biến thể cho seed "${res.seed}" dùng hệ số nhân ×${res.multiplier} (chống chép, chấm tự khớp).`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể tạo biến thể.');
    }
  };

  const loadItemAnalysis = async () => {
    try {
      const res = await apiFetch<any>(`/api/authoring/exams/${encodeURIComponent(analysisExamId)}/item-analysis`);
      setAnalysisItems(res.items || []);
      setMsg(`Đã tải phân tích chất lượng cho ${res.task_count} câu.`);
    } catch (e: any) {
      setMsg(e.message || 'Không thể tải phân tích chất lượng đề.');
    }
  };

  return (
    <div style={{ display: 'grid', gap: 18 }}>
      <div className="card" style={{ display: 'flex', flexWrap: 'wrap', gap: 12, justifyContent: 'space-between', alignItems: 'center' }}>
        <div>
          <h1 style={{ margin: 0, fontSize: '1.35rem' }}>Authoring Studio — Soạn đề MOS 3 môn</h1>
          <p className="muted" style={{ margin: '4px 0 0', fontSize: '0.88rem' }}>
            Ghi lời giải tự động từ file Office trước/sau, ghép đề ngẫu nhiên, biến thể theo seed chống chép và phân tích chất lượng đề.
          </p>
        </div>
        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
          {(['excel', 'word', 'powerpoint'] as const).map((a) => (
            <button
              key={a}
              className={`btn sm ${appFilter === a ? '' : 'ghost'}`}
              style={appFilter === a ? { background: APP_COLORS[a], borderColor: APP_COLORS[a], color: '#fff' } : undefined}
              onClick={() => setAppFilter(a)}
            >
              {a === 'excel' ? 'Excel MO-210' : a === 'word' ? 'Word MO-110' : 'PowerPoint MO-310'}
            </button>
          ))}
        </div>
      </div>

      <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
        <button className={`btn sm ${tab === 'exams' ? '' : 'ghost'}`} onClick={() => setTab('exams')}>Quản lý & Phiên bản đề</button>
        <button className={`btn sm ${tab === 'recorder' ? '' : 'ghost'}`} onClick={() => setTab('recorder')}>Ghi lời giải (Diff OOXML)</button>
        <button className={`btn sm ${tab === 'compose' ? '' : 'ghost'}`} onClick={() => setTab('compose')}>Ghép đề & Biến thể Seed</button>
        {isStaff && (
          <button className={`btn sm ${tab === 'analysis' ? '' : 'ghost'}`} onClick={() => setTab('analysis')}>Chất lượng đề (Item Analysis)</button>
        )}
      </div>

      {msg && (
        <div className="card" style={{ padding: '10px 14px', borderLeft: `4px solid ${APP_COLORS[appFilter]}` }}>
          {msg}
        </div>
      )}

      {tab === 'exams' && (
        <div style={{ display: 'grid', gap: 16 }}>
          <div className="card" style={{ display: 'grid', gap: 10 }}>
            <h3 style={{ margin: 0 }}>Tạo / Lưu phiên bản đề mới</h3>
            <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
              <input value={title} onChange={(e) => setTitle(e.target.value)} placeholder="Tên bộ đề" />
              <input type="number" value={duration} onChange={(e) => setDuration(Number(e.target.value))} placeholder="Thời gian (phút)" />
              <input type="number" value={passingScore} onChange={(e) => setPassingScore(Number(e.target.value))} placeholder="Mức đạt (mặc định 700)" />
              <label className="row" style={{ gap: 6 }}>
                <input type="checkbox" checked={isPublic} onChange={(e) => setIsPublic(e.target.checked)} />
                <span>Công khai cộng đồng</span>
              </label>
            </div>
            <div>
              <button className="btn sm" onClick={createExam}>Lưu bộ đề</button>
            </div>
          </div>

          <div className="card">
            <h3 style={{ marginTop: 0 }}>Danh sách đề đã lưu ({exams.length})</h3>
            {exams.length === 0 ? (
              <p className="muted">Chưa có đề nào trong Authoring Studio cho môn này.</p>
            ) : (
              <table className="table" style={{ width: '100%' }}>
                <thead>
                  <tr><th>Tên đề</th><th>Phiên bản</th><th>Mức đạt</th><th>Thời gian</th><th>Thao tác</th></tr>
                </thead>
                <tbody>
                  {exams.map((ex) => (
                    <tr key={ex.id}>
                      <td><b>{ex.title}</b><div className="muted" style={{ fontSize: '0.78rem' }}>{ex.id}</div></td>
                      <td>v{ex.version} · {ex.office_version}</td>
                      <td>{ex.passing_score}/1000</td>
                      <td>{ex.duration_minutes} phút</td>
                      <td><button className="btn sm ghost" onClick={() => forkExam(ex.id)}>Nhân bản (Fork)</button></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
      )}

      {tab === 'recorder' && (
        <div className="card" style={{ display: 'grid', gap: 12 }}>
          <h3 style={{ margin: 0 }}>Ghi lời giải — Tự động gợi ý check từ file Office trước & sau</h3>
          <p className="muted" style={{ margin: 0, fontSize: '0.88rem' }}>
            Tải lên file gốc ban đầu và file bạn đã tự giải trong Excel / Word / PowerPoint. Hệ thống so sánh cấu trúc OOXML và gợi ý ngay các check chấm điểm.
          </p>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(240px, 1fr))', gap: 12 }}>
            <label style={{ display: 'grid', gap: 6 }}>
              <b>1. File gốc (Trước khi làm)</b>
              <input type="file" accept=".xlsx,.docx,.pptx" onChange={(e) => setBeforeFile(e.target.files?.[0] || null)} />
            </label>
            <label style={{ display: 'grid', gap: 6 }}>
              <b>2. File đã giải mẫu (Sau khi làm)</b>
              <input type="file" accept=".xlsx,.docx,.pptx" onChange={(e) => setAfterFile(e.target.files?.[0] || null)} />
            </label>
          </div>
          <label className="row" style={{ gap: 8 }}>
            <input type="checkbox" checked={wrapAnyOf} onChange={(e) => setWrapAnyOf(e.target.checked)} />
            <span>Gộp nhiều cách làm đúng thành một khối <code>anyOf</code></span>
          </label>
          <div>
            <button className="btn sm" onClick={runDiffRecorder}>Phân tích & Gợi ý check</button>
          </div>
          {suggestedChecks.length > 0 && (
            <pre style={{ margin: 0, padding: 12, borderRadius: 8, background: 'var(--bg-subtle, rgba(0,0,0,0.04))', overflowX: 'auto', fontSize: '0.82rem' }}>
              {JSON.stringify(suggestedChecks, null, 2)}
            </pre>
          )}
        </div>
      )}

      {tab === 'compose' && (
        <div className="card" style={{ display: 'grid', gap: 12 }}>
          <h3 style={{ margin: 0 }}>Ghép đề ngẫu nhiên & Biến thể dữ liệu theo Seed (Chống chép)</h3>
          <div className="row" style={{ gap: 10, flexWrap: 'wrap' }}>
            <input type="number" min={1} max={35} value={composeCount} onChange={(e) => setComposeCount(Number(e.target.value))} style={{ width: 120 }} />
            <button className="btn sm" onClick={runCompose}>Ghép đề ngẫu nhiên</button>
            <input value={studentSeed} onChange={(e) => setStudentSeed(e.target.value)} placeholder="Mã SV / Seed (vd SV2026001)" style={{ width: 200 }} />
            <button className="btn sm ghost" onClick={runSeedVariant}>Tạo biến thể theo Seed</button>
          </div>
          {variantPreview && (
            <div style={{ padding: 12, borderRadius: 8, background: 'var(--bg-subtle, rgba(0,0,0,0.04))' }}>
              <b>Biến thể:</b> <code>{variantPreview.exam.id}</code> (Hệ số dữ liệu ×{variantPreview.multiplier})
            </div>
          )}
        </div>
      )}

      {tab === 'analysis' && isStaff && (
        <div className="card" style={{ display: 'grid', gap: 12 }}>
          <h3 style={{ margin: 0 }}>Phân tích chất lượng đề (Item Analysis)</h3>
          <div className="row" style={{ gap: 8 }}>
            <input value={analysisExamId} onChange={(e) => setAnalysisExamId(e.target.value)} placeholder="Nhập mã đề (vd mo210-sample-1)" style={{ minWidth: 240 }} />
            <button className="btn sm" onClick={loadItemAnalysis}>Phân tích</button>
          </div>
          {analysisItems.length === 0 ? (
            <p className="muted">Chưa có dữ liệu làm bài cho mã đề này.</p>
          ) : (
            <table className="table" style={{ width: '100%' }}>
              <thead>
                <tr><th>Câu</th><th>Mục tiêu</th><th>Lượt làm</th><th>Tỷ lệ đạt</th><th>Bỏ trống</th><th>Thời gian TB</th><th>Cảnh báo</th></tr>
              </thead>
              <tbody>
                {analysisItems.map((it) => (
                  <tr key={it.task_id}>
                    <td><b>{it.task_id}</b></td>
                    <td>{it.objective_id || '—'}</td>
                    <td>{it.total_responses}</td>
                    <td>{it.pass_rate_pct}%</td>
                    <td>{it.blank_rate_pct}%</td>
                    <td>{it.avg_seconds}s</td>
                    <td>{it.flags?.length ? it.flags.join(', ') : 'Ổn định'}</td>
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
