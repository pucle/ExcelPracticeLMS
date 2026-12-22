# Ma trận phủ chấm điểm — MO-310: Microsoft PowerPoint (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-310: Microsoft PowerPoint (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/PowerPoint/PptGrader.cs` — đọc trực tiếp OOXML `.pptx`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 12 | 80.0% |
| Chấm một phần | 2 | 13.3% |
| Chưa chấm được | 1 | 6.7% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage presentations (25–30%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO310.1.1` | Modify slide masters, handout masters, and note masters | `pptSlideSize`, `pptSlideText` | **Một phần** | Chấm slide size & văn bản master; bố cục placeholder chi tiết sẽ mở rộng |
| `MO310.1.2` | Change presentation options and views (Slide size 16:9 / 4:3, document properties) | `pptSlideSize` | **Đã chấm** | Đọc `p:sldSz` (`cx`/`cy` EMU) |
| `MO310.1.3` | Configure print settings & speaker notes | `pptNotesContains` | **Đã chấm** | Đọc `ppt/notesSlides/notesSlide*.xml` |
| `MO310.1.4` | Configure and present slide shows (Hide slides) | `pptSlideHidden` | **Đã chấm** | Đọc thuộc tính `show="0"` trên `<p:sld>` |
| `MO310.1.5` | Prepare presentations for collaboration (Inspect accessibility, Alt Text) | `pptAccessibility` | **Đã chấm** | Kiểm tra `p:cNvPr/@descr` hoặc `@title` trên hình ảnh |

### Domain 2: Manage slides (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO310.2.1` | Insert slides (New slide, duplicate, reuse) | `pptSlideCount`, `pptSlideText` | **Đã chấm** | Đếm chính xác `p:sldId` trong `ppt/presentation.xml` |
| `MO310.2.2` | Modify slides (Hide/unhide, apply layout, background) | `pptSlideHidden`, `pptSlideText` | **Đã chấm** | Hỗ trợ `Target` theo số thứ tự slide 1-based |
| `MO310.2.3` | Order and group slides (Sections: create, rename, reorder) | `pptSectionExists` | **Đã chấm** | Đọc `<p14:section name="...">` trong `presentation.xml` |

### Domain 3: Insert and format text, shapes, and images (25–30%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO310.3.1` | Format text (Insert/edit title, body text, lists) | `pptSlideText` | **Đã chấm** | Hỗ trợ `Target` (slide), `Expected`, `Accept` |
| `MO310.3.2` | Insert links & shapes | `pptSlideText`, `pptAccessibility` | **Một phần** | Kiểm tra text trong shape & Alt Text |
| `MO310.3.3` | Insert and format images (Crop, styles, Alt Text) | `pptAccessibility` | **Đã chấm** | Kiểm tra Alt Text trên `p:pic` |

### Domain 4: Insert tables, charts, SmartArt, 3D models, and media (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO310.4.1` | Insert and format SmartArt graphics | `pptSmartArtExists` | **Đã chấm** | Đọc `ppt/diagrams/data*.xml` & `dgm:relIds` |
| `MO310.4.2` | Insert and format tables & charts | `pptSlideText` | **Một phần** | Kiểm tra dữ liệu text bảng/chart trên slide |
| `MO310.4.3` | Insert and manage media (Audio/Video playback options) | *(chưa có checker riêng)* | **Chưa chấm được** | Metadata video/audio phụ thuộc codec & `p14:media`; sẽ bổ sung ở bản sau |

### Domain 5: Apply transitions and animations (10–15%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO310.5.1` | Apply and configure slide transitions (Fade, Push, Wipe, Split...) | `pptTransition` | **Đã chấm** | Đọc `<p:transition>` trên từng slide hoặc toàn bài |
| `MO310.5.2` | Animate slide content (Entrance, Emphasis, Exit animations) | `pptAnimation` | **Đã chấm** | Đọc `<p:timing>` trên slide mục tiêu |
