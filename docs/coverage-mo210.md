# Ma trận phủ chấm điểm — MO-210: Microsoft Excel (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-210: Microsoft Excel (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/Grader.cs`, `Core/AdvChecks.cs`, `Core/ExcelExtendedChecks.cs`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 18 | 85.7% |
| Chấm một phần | 3 | 14.3% |
| Chưa chấm được | 0 | 0% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage worksheets and workbooks (10–15%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO210.1.1` | Import data into workbooks (TXT/CSV) | `queryProperty` (`queryExists`, `sourceFile`, `codeContains`), `externalData`, `cellValue` | **Đã chấm** | Hỗ trợ Power Query M & QueryTable |
| `MO210.1.2` | Navigate within workbooks (Hyperlinks, Defined Names) | `cellProperty` (`hyperlink`), `definedName` | **Đã chấm** | Kiểm tra target link & tên vùng |
| `MO210.1.3` | Format worksheets and workbooks (Tab color, page setup, header/footer, gridlines, print area) | `sheetProperty`, `pageSetup`, `sheetExists` | **Đã chấm** | Đọc trực tiếp `xl/worksheets/sheet*.xml` |
| `MO210.1.4` | Customize options and views (Freeze panes, zoom, views, workbook properties) | `freezeRows`, `sheetProperty` (`freezeColumns`, `zoom`, `view`, `showFormulas`), `workbookProperty` | **Đã chấm** | Đọc `docProps/core.xml` & `sheetViews` |
| `MO210.1.5` | Configure content for collaboration (Print area, scaling, inspect accessibility/properties) | `pageSetup`, `workbookProperty`, `accessibility` (`chartAltText`, `sheetNames`) | **Đã chấm** | Đã bổ sung `accessibility` ở Phase 7 |

### Domain 2: Manage data cells and ranges (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO210.2.1` | Manipulate data in worksheets (Paste special, AutoFill, Insert/Delete rows/cols) | `cellValue`, `rangeStat` (`rows`, `count`, `notContains`) | **Đã chấm** | Kiểm tra giá trị & cấu trúc vùng |
| `MO210.2.2` | Format cells and ranges (Merge/Unmerge, wrap, alignment, number format, cell styles) | `numberFormat` (`@currency`, `@percent`, ...), `cellProperty`, `mergedRange`, `cellFill`, `fontBold`, `horizontalAlignment` | **Đã chấm** | Hỗ trợ format class tránh lệch locale |
| `MO210.2.3` | Define and reference named ranges | `definedName`, `formulaUses` | **Đã chấm** | So khớp phạm vi tuyệt đối/tương đối |
| `MO210.2.4` | Summarize data visually (Sparklines, Conditional Formatting) | `sparkline`, `conditionalFormat` (`dxfFill`, `type`, `operator`, `iconSet`, `dataBar`, `colorScale`) | **Đã chấm** | Đọc `x14:sparklineGroups` & `conditionalFormatting` |

### Domain 3: Manage tables and table data (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO210.3.1` | Create and format tables (Create table, Convert to range, Table styles) | `tableExists`, `tableProperty` (`style`, `bandedRows`, `bandedColumns`, `firstColumn`, `lastColumn`) | **Đã chấm** | Kiểm tra `xl/tables/table*.xml` |
| `MO210.3.2` | Modify tables (Add/remove rows/cols, Total Row, Remove Duplicates) | `tableProperty` (`totalsRow`, `totalsRowFunction`, `range`), `rangeStat` (`duplicateRows`) | **Đã chấm** | Hỗ trợ mọi hàm Total Row |
| `MO210.3.3` | Filter and sort table data (Multi-column sort, AutoFilter) | `rangeStat` (`sorted`, `sortedMulti`, `visibleRows`), `sheetProperty` (`autoFilter`) | **Đã chấm** | Kiểm tra trạng thái ẩn hàng sau lọc |

### Domain 4: Perform operations by using formulas and functions (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO210.4.1` | Insert references (Relative, absolute, mixed, structured references) | `formulaUses`, `cellFormula`, `cellValue` | **Đã chấm** | Chuẩn hóa `_xlfn.` và khoảng trắng |
| `MO210.4.2` | Calculate and transform datas (AVERAGE, MAX, MIN, SUM, COUNT, COUNTA, COUNTBLANK) | `formulaUses`, `cellValue`, `anyOf` | **Đã chấm** | Cho phép nhiều cách viết qua `anyOf` |
| `MO210.4.3` | Perform conditional operations (IF, SUMIF, COUNTIF, AVERAGEIF, XLOOKUP/VLOOKUP) | `formulaUses`, `cellValue`, `anyOf` | **Đã chấm** | Khuyến nghị kết hợp `formulaUses` + `cellValue` |
| `MO210.4.4` | Format and modify text (RIGHT, LEFT, MID, UPPER, LOWER, LEN, CONCAT, TEXTJOIN) | `formulaUses`, `cellValue` | **Đã chấm** | Hỗ trợ hàm chuỗi M365 |

### Domain 5: Manage charts (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái | Ghi chú |
|---|---|---|---|---|
| `MO210.5.1` | Create charts (Column, Bar, Line, Pie, Scatter, Combo) | `chartExists`, `chartProperty` (`type`, `seriesCount`, `dataRange`) | **Đã chấm** | Đọc `xl/charts/chart*.xml` |
| `MO210.5.2` | Modify charts (Add series, Switch row/column, Move chart) | `chartProperty` (`seriesCount`, `categories`, `values`, `sheet`) | **Một phần** | Switch row/column chấm gián tiếp qua `categories`/`seriesCount` |
| `MO210.5.3` | Format charts (Chart Elements, Chart Style, Quick Layout, Alt Text) | `chartProperty` (`title`, `legend`, `dataLabels`, `altText`), `chartStyle`, `quickLayout`, `imageMatch` | **Đã chấm** | Đã bổ sung `chartStyle` (`style*.xml`) & `quickLayout` tổ hợp ở Phase 7 |
| `MO210.5.4` | Accessibility & visual layout verification | `accessibility` (`chartAltText`), `imageMatch` | **Một phần** | `imageMatch` chỉ chạy khi có Excel dựng ảnh trên Windows |
| `MO210.5.5` | Print/PDF export verification | `fileExists`, `pageSetup` | **Một phần** | Chấm tồn tại file xuất & cấu hình trang in |
