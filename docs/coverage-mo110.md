# Ma trận phủ chấm điểm — MO-110: Microsoft Word (Microsoft 365 Apps, Associate)

> **Nguồn đối chiếu:** Microsoft Learn — *Exam MO-110: Microsoft Word (Microsoft 365 Apps) Skills Measured* (6 domain).
> **Bộ chấm:** `ExamEngine.Core` (`Core/Word/WordGrader.cs` + `Core/Word/WordExtendedChecks.cs` — 21 kiểu check OOXML `.docx`).
> **Đề mẫu:** `AddIn/Exams/Samples/mo110-sample-1.json` & `mo110-sample-2.json` (7 project × 5 câu = 35 câu/đề, 50 phút, đã xác minh 0 điểm trên file gốc).

## Phân loại 3 mức độ trung thực
- **Chấm trực tiếp qua OOXML:** Đọc trực tiếp từ `word/document.xml`, `styles.xml`, `settings.xml`, `numbering.xml`, `header*.xml`, `footer*.xml`, `footnotes.xml`, `endnotes.xml`, `comments.xml`, `docProps/core.xml`.
- **Chấm gián tiếp:** Kiểm tra kết quả để lại trong file (thuộc tính lưu trong `settings.xml`, file xuất ra, hoặc kết quả cuối sau thao tác).
- **Không chấm được bằng OOXML:** Thao tác chỉ tồn tại trên giao diện Word đang chạy, không ghi trạng thái bền vững vào `.docx`.

## Ma trận chi tiết theo Domain

### Domain 1: Quản lý tài liệu (20–25%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.1.1a` | Tìm kiếm văn bản, liên kết trong tài liệu (Bookmark, Hyperlink) | `wordTextContains`, `wordBookmark`, `wordHyperlink` | **Chấm trực tiếp qua OOXML** | — |
| `MO110.1.1b` | Nhảy tới đối tượng (Go To), bật/tắt ký hiệu định dạng (`¶`) | Không lưu ổn định trong `.docx` | **Không chấm được bằng OOXML** | Dùng câu hỏi tự xác nhận (không tính điểm) ở Training; **không phản ánh thao tác điều hướng UI như kỳ thi thật**. |
| `MO110.1.2` | Thiết lập trang (lề, hướng, khổ giấy), Style Set, Header/Footer, nền trang/Watermark | `wordPageSetup`, `wordPageDesign`, `wordHeaderFooter` | **Chấm trực tiếp qua OOXML** | — |
| `MO110.1.3a` | Thuộc tính tài liệu tích hợp (`docProps/core.xml`), đánh số dòng | `wordDocumentProperty`, `wordPageDesign` (`lineNumbers`) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.1.3b` | Xuất định dạng khác (PDF/TXT), hộp thoại in, chia sẻ trực tuyến (OneDrive) | Kiểm tra file xuất ra nếu nộp kèm; hộp thoại in & chia sẻ không nằm trong `.docx` | **Không chấm được bằng OOXML** | Với xuất PDF/TXT: chấm gián tiếp bằng kiểm tra tệp xuất trong thư mục project. Với in & chia sẻ trực tuyến: **chưa phản ánh được như kỳ thi thật**. |
| `MO110.1.4` | Kiểm tra tài liệu: xóa thông tin cá nhân, Alt Text trợ năng, tương thích | `wordAccessibility`, `wordDocumentProperty`, `settings.xml` | **Chấm trực tiếp qua OOXML** | — |

### Domain 2: Chèn và định dạng văn bản, đoạn, section (20–25%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.2.1` | Tìm & thay thế văn bản, chèn ký tự đặc biệt | `wordTextContains` (so khớp văn bản kết quả) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.2.2` | Hiệu ứng chữ, giãn dòng/đoạn/thụt lề, Style, xóa định dạng, Format Painter | `wordFontFormat`, `wordParagraphFormat`, `wordParagraphStyle` | **Chấm trực tiếp / Gián tiếp** | Format Painter chấm gián tiếp bằng định dạng cuối của đoạn đích (không kiểm tra được người dùng có dùng đúng nút Format Painter hay chỉnh tay). |
| `MO110.2.3` | Chia cột, ngắt trang/section/cột, thiết lập trang riêng theo section (`sectPr`) | `wordBreak`, `wordPageSetup` | **Chấm trực tiếp qua OOXML** | — |

### Domain 3: Bảng và danh sách (20–25%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.3.1` | Tạo bảng, chuyển văn bản ↔ bảng | `wordTableExists`, `wordTableAdvanced` (`cellText`) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.3.2` | Sắp xếp bảng, lề ô, gộp/tách ô, đổi cỡ, tách bảng, lặp hàng tiêu đề | `wordTableExists` (`style`), `wordTableAdvanced` (`mergedCells`, `headerRowRepeat`, `autoFit`, `cellAlign`, `sorted`) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.3.3` | Danh sách bullet/numbered, ký tự tùy chỉnh, cấp danh sách, bắt đầu/tiếp tục đánh số | `wordList` (`bullet`, `numbered`, `format`, `level`, `count`) | **Chấm trực tiếp qua OOXML** | — |

### Domain 4: Tham chiếu (5–10%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.4.1` | Footnote, Endnote, Citation, Caption | `wordFootnoteExists`, `wordReference` (`endnote`, `caption`, `citation`) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.4.2` | Mục lục tự động (TOC), Bibliography, Cover Page | `wordTocExists`, `wordReference` (`bibliography`, `coverPage`) | **Chấm trực tiếp qua OOXML** | — |

### Domain 5: Đồ họa (15–20%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.5.1` | Chèn ảnh, hình, SmartArt, Text Box, 3D, biểu tượng | `wordGraphic` (`pictureCount`, `shapeCount`, `textBoxCount`, `smartArtExists`) | **Chấm trực tiếp qua OOXML** | Ảnh chụp màn hình (Screen Clipping) chấm gián tiếp qua `pictureCount` (không phân biệt nguồn chụp). |
| `MO110.5.2` | Vị trí, bao chữ (Wrap Text), Alt Text, hiệu ứng nghệ thuật/xóa nền | `wordGraphic` (`wrapText`), `wordAccessibility` | **Chấm gián tiếp (một phần)** | Hiệu ứng nghệ thuật (`a14:imgEffect`) và xóa nền chấm ở mức cơ bản; chưa chấm được độ chính xác vùng cắt nền. |

### Domain 6: Cộng tác (5–10%)
| Mã mục tiêu | Kỹ năng theo Microsoft Learn | Cách chấm / Kiểu check | Trạng thái | Thay thế & giới hạn thật |
|---|---|---|---|---|
| `MO110.6.1` | Thêm, trả lời, giải quyết (Resolve), xóa bình luận | `wordComment` (`contains`, `count`, `resolved`) | **Chấm trực tiếp qua OOXML** | — |
| `MO110.6.2` | Theo dõi thay đổi (Track Changes: bật, chấp nhận/từ chối, khóa) | `wordTrackChanges` (`settings.xml` + `w:ins`/`w:del`) | **Chấm trực tiếp qua OOXML** | — |
