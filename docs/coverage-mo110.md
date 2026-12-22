# Ma trận phủ chấm điểm — MO-110: Microsoft Word (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-110: Microsoft Word (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/Word/WordGrader.cs` + `Core/Word/WordExtendedChecks.cs` — 21 kiểu check OOXML `.docx`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 16 | **94.1%** |
| Chấm một phần | 1 | 5.9% |
| Chưa chấm được | 0 | 0% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage documents (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.1.1` | Navigate within documents (Search, Bookmarks, Hyperlinks) | `wordTextContains`, `wordBookmark`, `wordHyperlink` | **Đã chấm** |
| `MO110.1.2` | Format documents (Page setup: orientation, columns, margins, page color, page border, watermark, headers/footers) | `wordPageSetup`, `wordPageDesign`, `wordHeaderFooter` | **Đã chấm** |
| `MO110.1.3` | Save and share documents (Document properties, line numbers) | `wordDocumentProperty`, `wordPageDesign` (`lineNumbers`) | **Đã chấm** |
| `MO110.1.4` | Inspect documents for issues (Accessibility Alt Text, properties) | `wordAccessibility`, `wordDocumentProperty` | **Đã chấm** |

### Domain 2: Insert and format text, paragraphs, and sections (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.2.1` | Insert text and paragraphs (Find & replace, symbols) | `wordTextContains` | **Đã chấm** |
| `MO110.2.2` | Format text and paragraphs (Font, size, color, bold/italic/underline/smallCaps/highlight, alignment, line spacing, indent, shading, border, Drop Cap, built-in styles) | `wordFontFormat`, `wordParagraphFormat`, `wordParagraphStyle` | **Đã chấm** |
| `MO110.2.3` | Create and configure document sections (Page/Column/Section breaks, columns, landscape sections) | `wordBreak`, `wordPageSetup` | **Đã chấm** |

### Domain 3: Manage tables and lists (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.3.1` | Create tables (Insert/convert table, rows, cols, cell content) | `wordTableExists`, `wordTableAdvanced` (`cellText`) | **Đã chấm** |
| `MO110.3.2` | Modify tables (Table styles, merge cells, repeat header row, AutoFit, cell alignment, sort table) | `wordTableExists` (`style`), `wordTableAdvanced` (`mergedCells`, `headerRowRepeat`, `autoFit`, `cellAlign`, `sorted`) | **Đã chấm** |
| `MO110.3.3` | Create and modify lists (Bulleted/numbered lists, list format, list level, count) | `wordList` (`bullet`, `numbered`, `format`, `level`, `count`) | **Đã chấm** |

### Domain 4: Create and manage references (5–10%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.4.1` | Create and manage reference elements (Footnotes, Endnotes, Citations, Captions) | `wordFootnoteExists`, `wordReference` (`endnote`, `caption`, `citation`) | **Đã chấm** |
| `MO110.4.2` | Create and manage reference tables (Table of Contents, Bibliography, Cover Page) | `wordTocExists`, `wordReference` (`bibliography`, `coverPage`) | **Đã chấm** |

### Domain 5: Insert and format graphic elements (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.5.1` | Insert illustrations and text boxes (Pictures, Shapes, Text Boxes, SmartArt) | `wordGraphic` (`pictureCount`, `shapeCount`, `textBoxCount`, `smartArtExists`) | **Đã chấm** |
| `MO110.5.2` | Format illustrations and text boxes (Wrap text, Alt Text) | `wordGraphic` (`wrapText`), `wordAccessibility` | **Một phần** (Artistic effects `a14:imgEffect` chấm ở mức cơ bản) |

### Domain 6: Manage document collaboration (5–10%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO110.6.1` | Add and manage comments (Insert, count, resolve) | `wordComment` (`contains`, `count`, `resolved`) | **Đã chấm** |
| `MO110.6.2` | Manage change tracking (Track Changes) | `wordTrackChanges` | **Đã chấm** |
