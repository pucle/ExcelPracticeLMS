# Ma trận phủ chấm điểm — MO-110: Microsoft Word (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-110: Microsoft Word (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/Word/WordGrader.cs` — đọc trực tiếp OOXML `.docx`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 12 | 75.0% |
| Chấm một phần | 3 | 18.75% |
| Chưa chấm được | 1 | 6.25% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage documents (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.1.1` | Navigate within documents (Search, bookmarks, hyperlinks) | `wordTextContains`, `wordParagraphStyle` | **Một phần** | Bookmark/hyperlink chuyên sâu sẽ bổ sung mở rộng |
| `MO110.1.2` | Format documents (Page setup: margins, orientation, columns, headers/footers) | `wordPageSetup`, `wordHeaderFooter` | **Đã chấm** | Đọc `w:pgSz`, `w:pgMar`, `w:cols`, `word/header*.xml`, `word/footer*.xml` |
| `MO110.1.3` | Save and share documents (Document properties, accessibility) | `wordDocumentProperty`, `wordAccessibility` | **Đã chấm** | Đọc `docProps/core.xml` & `wp:docPr/@descr` |
| `MO110.1.4` | Inspect documents for issues (Accessibility alt text, hidden properties) | `wordAccessibility`, `wordDocumentProperty` | **Đã chấm** | Kiểm tra Alt Text cho toàn bộ hình ảnh |

### Domain 2: Insert and format text, paragraphs, and sections (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.2.1` | Insert text and paragraphs (Find & replace, symbols) | `wordTextContains` | **Đã chấm** | Hỗ trợ `Expected` và `Accept` |
| `MO110.2.2` | Format text and paragraphs (Built-in styles: Heading 1/2, Title, Quote, Subtle Emphasis) | `wordParagraphStyle` | **Đã chấm** | Đọc `w:pPr/w:pStyle/@w:val` theo đoạn mục tiêu |
| `MO110.2.3` | Create and configure document sections (Columns, landscape section breaks) | `wordPageSetup` (`columns`, `orientation`) | **Đã chấm** | Đọc `w:sectPr` trên toàn tài liệu |

### Domain 3: Manage tables and lists (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.3.1` | Create tables (Convert text to table, insert table with rows/cols) | `wordTableExists` (`minRows`, `minCols`, `textContains`) | **Đã chấm** | Đọc `w:tbl`, `w:tr`, `w:tc` |
| `MO110.3.2` | Modify tables (Table styles, sort/merge cells, header row) | `wordTableExists` (`style`, `minRows`, `minCols`) | **Đã chấm** | Kiểm tra `w:tblStyle/@w:val` |
| `MO110.3.3` | Create and modify lists (Bulleted/numbered lists) | `wordParagraphStyle` (`ListParagraph`) | **Một phần** | Chấm qua style/nội dung; kiểm tra cấp độ `w:numPr` sẽ mở rộng thêm |

### Domain 4: Create and manage references (5–10%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.4.1` | Create and manage reference elements (Footnotes, endnotes, citations) | `wordFootnoteExists` | **Đã chấm** | Đọc `word/footnotes.xml` (loại bỏ separator/continuationSeparator) |
| `MO110.4.2` | Create and manage reference tables (Table of Contents, captions) | `wordTocExists` | **Đã chấm** | Nhận diện cả field `TOC` lẫn Content Control `Table of Contents` |

### Domain 5: Insert and format graphic elements (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.5.1` | Insert illustrations and text boxes (Pictures, shapes, SmartArt) | `wordAccessibility` | **Một phần** | Kiểm tra `wp:docPr` và Alt Text |
| `MO110.5.2` | Format illustrations and text boxes (Artistic effects, wrap text) | *(chưa có checker riêng)* | **Chưa chấm được** | Artistic effects lưu trong `a14:imgEffect` phức tạp; sẽ bổ sung sau |

### Domain 6: Manage document collaboration (5–10%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO110.6.1` | Add and manage comments | `wordTextContains` / `packagePart` | **Đã chấm** | Kiểm tra tồn tại comments |
| `MO110.6.2` | Manage change tracking (Track Changes) | `wordTrackChanges` | **Đã chấm** | Đọc `<w:trackRevisions/>` trong `word/settings.xml` |
