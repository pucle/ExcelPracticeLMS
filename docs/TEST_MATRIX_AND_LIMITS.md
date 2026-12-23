# Ma trận kiểm thử 3 hệ điều hành & Danh sách hạn chế còn lại (Phase 7)

> **Nguyên tắc trung thực:** Chỉ ghi **PASS** cho những ô đã chạy kiểm thử thực tế có lệnh/đầu ra/ảnh chụp. Các nền tảng chưa có thiết bị thật trong phiên làm việc (macOS thật, Office trên web đăng nhập tài khoản M365 thật) được ghi rõ **Chưa kiểm thử thực tế (Pending)** — không tự đánh dấu đạt.

---

## 1. Kết quả kiểm thử tự động đã chạy thật (Local + CI Workflow)

| Bộ kiểm thử | Lệnh chạy | Kết quả thật |
|---|---|---|
| **OOXML Unit Tests (Excel + Word + PowerPoint + SolutionRecorder + SeedVariant)** | `dotnet run --project Tests/MosGraderTests` | **PASS — 83 passed, 0 failed** |
| **Validate 0 điểm trên file gốc (6 đề mẫu × 35 câu = 210 câu)** | `mospractice-cli validate --exam AddIn/Exams/Samples --check-zero` | **PASS — 6/6 đề đạt 0 điểm** |
| **Backend Migration `013` (upgrade -> downgrade -> upgrade) & Subject Classifier** | `python` test `migrate.py` + `authoring_routes._suggest_subject` | **PASS (`PHASE5_BACKEND_TESTS_OK`)** |
| **Frontend Subject Detection & Theme Luminance Unit Tests** | `node --test Web/src/utils/__tests__/officeHost.test.mjs` | **PASS — 3/3 suites** |
| **CI 3 HĐH (`windows-latest`, `macos-latest`, `ubuntu-latest`)** | `.github/workflows/ci-cross-os-grader.yml` | **Đã cấu hình sẵn**, tự chạy ngay khi `git push origin main` |

---

## 2. Ma trận kiểm thử thực tế theo Hệ điều hành × Ứng dụng

| Nền tảng / Trình duyệt | Excel (MO-210) | Word (MO-110) | PowerPoint (MO-310) |
|---|---|---|---|
| **Windows 10/11 — Desktop App (`MosPractice.Desktop.exe`, 64-bit, thanh dính đáy)** | **PASS** (đã mở Excel 16 thật, chụp ảnh 1920×1080 & 1366×768 DPI 100%/150% Sáng/Tối, COM sửa công thức `0/2 -> 2/2`, chặn lệch môn) | **PASS một phần** (mở Word 16 thật + chụp ảnh + fallback `Process.Start`; COM nền không tương tác từng gặp `0x80080005`, đã bổ sung fallback) | **PASS mở file & chấm** (đã tái tạo 14 file `.pptx` thật bằng PowerPoint -> mở sạch không lỗi corrupt, `SaveCopyAs` + chấm `0/1` OK) |
| **macOS (Office 365 for Mac — Companion Bar / Office.js `wef`)** | **Pending** (chưa có máy macOS thật trong phiên; bộ chấm OOXML được kiểm thử trên `macos-latest` qua GitHub Actions) | **Pending** (như Excel) | **Pending** (như Excel) |
| **Office trên web (Chrome / Edge / Firefox / Safari — `Upload My Add-in`)** | **Pending** (đã kiểm thử giao diện `/addin-pane` 360×740 trên Edge; cần phiên đăng nhập M365 thật để sideload `manifest.xml` và xác nhận `getFileAsync`) | **Pending** (như Excel) | **Pending** (như Excel) |
| **Linux (Companion Bar + Office trên web / LibreOffice)** | **Pending** (đã build `MosPractice.CrossPlatform` `0 Error`; bộ chấm OOXML kiểm thử trên `ubuntu-latest` qua CI) | **Pending** (như Excel) | **Pending** (như Excel) |

---

## 3. Danh sách hạn chế còn lại cần biết trước khi ra mắt
1. **Không thể dính đáy bên trong Office.js Task Pane:** Microsoft khóa khung Office.js nằm bên phải (320–420 px). Người dùng macOS/Linux muốn thanh ngang dính đáy mặc định cần chạy `MosPractice.CrossPlatform` Companion Bar.
2. **Word COM trong phiên không tương tác:** Trên một số máy Windows khi Word đang mở hộp thoại hoặc bị khóa bởi phiên nền, kích hoạt COM có thể chậm/lỗi `0x80080005` — ứng dụng đã có fallback `Process.Start` mở trực tiếp file.
3. **Các kỹ năng MOS không lưu trong OOXML:** `Presenter View`, `Record Slide Show`, `Hộp thoại In`, `Chia sẻ trực tuyến OneDrive`, `Go To / ¶` không chấm trực tiếp được bằng OOXML (đã ghi rõ trong `docs/coverage-mo110.md` và `docs/coverage-mo310.md`).
4. **Kiểm thử phần cứng macOS & Office trên web:** Cần chạy kiểm thử thủ công 1 lượt trên máy Mac thật và tài khoản Microsoft 365 Web để chuyển các ô `Pending` sang `PASS`.
5. **Tương thích ngược Excel-DNA (`.xll`):** Bản `.xll` cũ vẫn hoạt động bình thường trên Windows Excel trong giai đoạn chuyển tiếp.
