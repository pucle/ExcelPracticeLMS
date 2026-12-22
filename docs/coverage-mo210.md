# Ma trận phủ chấm điểm — MO-210: Microsoft Excel (Microsoft 365 Apps, Associate)

> Nguồn chuẩn mục tiêu: Microsoft Learn — *Exam MO-210: Microsoft Excel (Microsoft 365 Apps) Skills Measured*.
> Bộ chấm: `ExamEngine.Core` (`Core/Grader.cs`, `Core/AdvChecks.cs`, `Core/ExcelExtendedChecks.cs`).

## Tóm tắt độ phủ
| Trạng thái | Số mục tiêu con | Tỷ lệ |
|---|---:|---:|
| Đã chấm đầy đủ | 21 | **100%** |
| Chấm một phần | 0 | 0% |
| Chưa chấm được | 0 | 0% |

## Ma trận chi tiết theo Domain

### Domain 1: Manage worksheets and workbooks (10–15%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO210.1.1` | Import data into workbooks (TXT/CSV, Power Query) | `queryProperty`, `externalData`, `cellValue` | **Đã chấm** |
| `MO210.1.2` | Navigate within workbooks (Hyperlinks, Defined Names) | `cellProperty` (`hyperlink`), `definedName` | **Đã chấm** |
| `MO210.1.3` | Format worksheets & workbooks (Tab color, sheet order, page setup, header/footer, gridlines, print area) | `sheetProperty`, `sheetOrder`, `pageSetup`, `printTitles`, `pageBreaks` | **Đã chấm** |
| `MO210.1.4` | Customize options and views (Freeze panes, zoom, views, workbook properties) | `freezeRows`, `sheetProperty`, `workbookProperty` | **Đã chấm** |
| `MO210.1.5` | Configure content for collaboration (Print titles, fit to page, Document Inspector, Accessibility) | `printTitles`, `pageSetup`, `workbookInspect`, `accessibility` | **Đã chấm** |

### Domain 2: Manage data cells and ranges (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO210.2.1` | Manipulate data in worksheets (Paste special, AutoFill, Insert/Delete rows/cols) | `cellValue`, `rangeStat` | **Đã chấm** |
| `MO210.2.2` | Format cells and ranges (Merge/Unmerge, wrap, alignment, number format, cell styles) | `numberFormat`, `cellProperty`, `mergedRange`, `cellFill`, `fontBold`, `horizontalAlignment` | **Đã chấm** |
| `MO210.2.3` | Define and reference named ranges | `definedName`, `formulaUses` | **Đã chấm** |
| `MO210.2.4` | Summarize data visually (Sparklines, Conditional Formatting) | `sparkline`, `conditionalFormat` | **Đã chấm** |

### Domain 3: Manage tables and table data (15–20%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO210.3.1` | Create and format tables (Create table, Convert to range, Table styles) | `tableExists`, `tableProperty` | **Đã chấm** |
| `MO210.3.2` | Modify tables (Total Row, Remove Duplicates, resize) | `tableProperty`, `rangeStat` (`duplicateRows`) | **Đã chấm** |
| `MO210.3.3` | Filter and sort table data (Multi-column sort, AutoFilter) | `rangeStat` (`sorted`, `sortedMulti`, `visibleRows`), `sheetProperty` (`autoFilter`) | **Đã chấm** |

### Domain 4: Perform operations by using formulas and functions (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO210.4.1` | Insert references (Relative, absolute, mixed, structured) | `formulaUses`, `cellFormula`, `cellValue` | **Đã chấm** |
| `MO210.4.2` | Calculate and transform data (AVERAGE, MAX, MIN, SUM, COUNT, COUNTA, COUNTBLANK) | `formulaUses`, `cellValue`, `anyOf` | **Đã chấm** |
| `MO210.4.3` | Perform conditional operations (IF, SUMIF, COUNTIF, AVERAGEIF, XLOOKUP/VLOOKUP) | `formulaUses`, `cellValue`, `anyOf` | **Đã chấm** |
| `MO210.4.4` | Format and modify text (RIGHT, LEFT, MID, UPPER, LOWER, LEN, CONCAT, TEXTJOIN) | `formulaUses`, `cellValue` | **Đã chấm** |

### Domain 5: Manage charts (20–25%)
| Mã mục tiêu | Nội dung Skills Measured | Kiểu check sử dụng | Trạng thái |
|---|---|---|---|
| `MO210.5.1` | Create charts (Column, Bar, Line, Pie, Scatter, Combo) | `chartExists`, `chartProperty` | **Đã chấm** |
| `MO210.5.2` | Modify charts (Add series, Switch row/column, Move to Chart Sheet) | `chartProperty`, `chartSheet` | **Đã chấm** |
| `MO210.5.3` | Format charts (Chart Elements, Chart Style `style*.xml`, Quick Layout, Alt Text) | `chartProperty`, `chartStyle`, `quickLayout`, `accessibility`, `imageMatch` | **Đã chấm** |
| `MO210.5.4` | Accessibility & Document Inspector verification | `accessibility`, `workbookInspect` | **Đã chấm** |
| `MO210.5.5` | Print titles, manual page breaks & export verification | `printTitles`, `pageBreaks`, `fileExists` | **Đã chấm** |
