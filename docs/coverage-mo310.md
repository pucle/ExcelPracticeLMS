# Ma trận phủ chấm điểm — MO-310: Microsoft PowerPoint (Microsoft 365 Apps, Associate)

> **Nguồn đối chiếu:** Microsoft Learn — *Exam MO-310: Microsoft PowerPoint (Microsoft 365 Apps) Skills Measured* (5 domain).
> **Bộ chấm:** `ExamEngine.Core` (`Core/PowerPoint/PptGrader.cs` + `Core/PowerPoint/PptExtendedChecks.cs` — 21 kiểu check OOXML `.pptx`).
> **Đề mẫu:** `AddIn/Exams/Samples/mo310-sample-1.json` & `mo310-sample-2.json` (7 project × 5 câu = 35 câu/đề, 50 phút, đã tái tạo bằng PowerPoint thật & xác minh 0 điểm trên file gốc).

## Phân loại 3 mức độ trung thực
- **Chấm trực tiếp qua OOXML:** Đọc trực tiếp từ `ppt/presentation.xml`, `slideMasters/*`, `slideLayouts/*`, `slides/slide*.xml`, `notesSlides/*`, `presProps.xml`, `viewProps.xml`, `docProps/core.xml`, `comments/*`.
- **Chấm gián tiếp:** Kiểm tra cài đặt lưu lại trong file hoặc tệp xuất ra.
- **Không chấm được bằng OOXML:** Các thao tác trình chiếu trực tiếp / hộp thoại hệ thống không lưu trạng thái trong `.pptx`.

## Ma trận chi tiết theo Domain

### Domain 1: Quản lý bản trình bày (20–25%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO310.1.1` | Slide Master, Handout/Notes Master, Theme, Font, Footer, Slide Number, Date | `pptMasterTheme` (`themeName`, `majorFont`, `minorFont`, `slideNumber`, `footer`, `date`), `pptSlideLayout` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.1.2` | Kích cỡ slide (16:9 / 4:3), thuộc tính tài liệu, chế độ xem | `pptSlideSize`, `pptPresentationProperty` | **Chấm trực tiếp qua OOXML** | Chế độ xem UI tức thời chấm gián tiếp qua `viewProps.xml` (nếu đã lưu). |
| `MO310.1.3` | Ghi chú diễn giả (Notes) & cấu hình in (slide/handout/notes) | `pptNotesContains` | **Chấm gián tiếp / Không chấm được hộp thoại in** | Hộp thoại lệnh in (Print execution) **không chấm được bằng OOXML**; chỉ kiểm tra được ghi chú/cài đặt lưu trong `presProps.xml`. Không phản ánh đúng thao tác hộp thoại In của kỳ thi thật. |
| `MO310.1.4a` | Ẩn/hiện slide, Custom Slide Show, tùy chọn trình chiếu lưu trong file | `pptSlideHidden`, `pptPresentationProperty` (`customShow`) | **Chấm trực tiếp qua OOXML** | — |
| `MO310.1.4b` | Trình chiếu trực tiếp: Presenter View, Rehearse Timings trực tiếp, Ghi hình (Record Slide Show) | Không có trạng thái phiên Presenter View trong `.pptx` | **Không chấm được bằng OOXML** | Với Rehearse Timings: chấm gián tiếp qua `advTm` lưu trên từng slide. Với Presenter View & ghi hình: dùng câu tự xác nhận không tính điểm; **không phản ánh đúng phần trình chiếu trực tiếp của kỳ thi thật**. |
| `MO310.1.5` | Bình luận, Alt Text trợ năng, thuộc tính ẩn; hạn chế chỉnh sửa / mật khẩu / xuất định dạng khác | `pptAccessibility`, `pptPresentationProperty` (`comments`) | **Chấm trực tiếp / Gián tiếp** | Xuất PDF/Video chấm gián tiếp bằng kiểm tra tệp xuất trong thư mục project; file mã hóa mật khẩu toàn bộ không đọc được OOXML (chỉ phát hiện trạng thái đã mã hóa). |

### Domain 2: Quản lý slide (10–15%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO310.2.1` | Thêm slide, nhân bản, nhập từ dàn ý Word / bài trình chiếu khác | `pptSlideCount`, `pptSlideText` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.2.2` | Áp dụng layout, ẩn/hiện slide, nền riêng (solid/gradient/picture) | `pptSlideLayout`, `pptSlideHidden`, `pptSlideBackground` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.2.3` | Section (tạo, sắp xếp, đổi tên) | `pptSectionExists` | **Chấm trực tiếp qua OOXML** | — |

### Domain 3: Văn bản, hình, ảnh (25–30%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO310.3.1` | Định dạng chữ, cột, danh sách bullet/number | `pptSlideText`, `pptTextFormat` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.3.2` | Liên kết (Hyperlink, Slide/Section Zoom), hình khối, nhóm, xoay, thứ tự lớp | `pptTextFormat` (`hyperlink`), `pptShape` (`shapeCount`, `shapeType`, `grouped`, `rotation`) | **Chấm trực tiếp qua OOXML** | — |
| `MO310.3.3` | Chèn ảnh, cắt (crop), kiểu/hiệu ứng, văn bản thay thế (Alt Text) | `pptShape` (`pictureCount`, `crop`), `pptAccessibility` | **Chấm trực tiếp qua OOXML** | Vẽ bút mực (Ink) & ảnh chụp màn hình chấm gián tiếp qua phần tử đồ họa kết quả. |

### Domain 4: Bảng, biểu đồ, SmartArt, 3D, Media (15–20%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO310.4.1` | SmartArt (chèn, chuyển từ/sang danh sách), mô hình 3D | `pptSmartArtExists`, `pptShape` (`smartArtText`, `model3D`) | **Chấm trực tiếp qua OOXML** | — |
| `MO310.4.2` | Bảng (tạo, hàng/cột, kiểu, header/banded) & Biểu đồ nhúng | `pptTable`, `pptChart` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.4.3` | Audio/Video (tự phát, lặp, ẩn khi không phát, cắt đoạn) | `pptMedia` | **Chấm trực tiếp qua OOXML** | Ghi màn hình (Screen Recording) chấm gián tiếp qua media đã nhúng trong slide. |

### Domain 5: Chuyển cảnh và hiệu ứng (10–15%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO310.5.1` | Chuyển cảnh cơ bản/3D, thời lượng, hướng, Apply to All, âm thanh | `pptTransition`, `pptTransitionAdvanced` | **Chấm trực tiếp qua OOXML** | — |
| `MO310.5.2` | Hiệu ứng đối tượng (Entrance/Emphasis/Exit/Motion Path), thứ tự, trigger, delay | `pptAnimation`, `pptAnimationAdvanced` | **Chấm trực tiếp qua OOXML** | — |
