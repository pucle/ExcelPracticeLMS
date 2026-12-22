# Định dạng file đề (.json)

```json
{
  "id": "my-exam-01",            // bắt buộc, dùng đặt tên file
  "title": "Tên hiển thị",
  "durationMinutes": 30,
  "projects": [
    {
      "id": "p1", "title": "...", "overview": "Mô tả project (tab Overview)",
      "workbook": { ... },       // (khuyên dùng) dữ liệu để TỰ DỰNG file .xlsx mẫu
      "template": "file.xlsx",   // hoặc dùng file .xlsx có sẵn (bỏ "workbook")
      "tasks": [
        {
          "id": "p1t1",
          "text": "Đề bài. Dùng **từ khoá** để in đậm.",
          "solution": "1. Bước 1\n2. Bước 2",
          "checks": [ { "type": "cellFormula", "sheet": "Sales", "cell": "F4", "accept": ["=SUM(B4:E4)"], "points": 1, "hint": "..." } ]
        }
      ]
    }
  ]
}
```

## workbook (tự dựng .xlsx)
```json
"workbook": { "sheets": [ {
  "name": "Sales",
  "blocks": [ { "at": "A3", "rows": [ ["Region","Q1"], ["North",1200], ["South","=B4*2"] ] } ],
  "columnWidths": { "A": 16, "B": 11 },
  "styles": [ { "range": "A3:B3", "bold": true, "fill": "D9E1F2" } ]
} ] }
```
- Mỗi `block` bắt đầu ở ô `at`; mỗi phần tử của `rows` là một hàng. Số -> số, chuỗi -> chữ, chuỗi bắt đầu bằng `=` -> công thức, `null` -> bỏ trống.
- `styles`: `range`, `bold`, `italic`, `fontSize`, `fontColor` (RRGGBB), `fill` (RRGGBB), `numberFormat`, `align` (Left/Center/Right), `wrap`, `border`, `merge`.
- Đừng đặt sẵn trạng thái mà task yêu cầu làm (ví dụ đừng tô sẵn màu mà task bảo tô màu).

## Các loại check (`type`)
| type | trường dùng | ghi chú |
|---|---|---|
| sheetExists | sheet | worksheet phải tồn tại (dùng cho task đổi tên sheet) |
| cellValue | sheet, cell, expected/accept, tolerance | giá trị ô (sau khi Excel tính) |
| cellFormula | sheet, cell, expected/accept | công thức khớp một trong các đáp án (không phân biệt hoa thường/khoảng trắng) |
| formulaUses | sheet, cell, accept | công thức phải chứa MỌI đoạn trong accept (vd `["COUNTIF("]`) |
| numberFormat | sheet, cell, format/accept | vd `#,##0`, `0.0`, `#,##0.00` |
| cellFill | sheet, cell, color | RRGGBB, vd `FFFF00` (Yellow), `92D050` (Light Green) |
| fontBold | sheet, cell | |
| horizontalAlignment | sheet, cell, expected | Left, Center, Right... |
| mergedRange | sheet, range | vd `A1:F1` |
| freezeRows | sheet, expected | số hàng đầu bị freeze |
| tableExists | sheet, [range], [expected] | expected = tên style, vd `TableStyleLight2`, `TableStyleMedium2` |
| definedName | expected, [range] | vd expected `Prices`, range `Inventory!$D$4:$D$12` |
| conditionalFormat | sheet, range, [expected] | expected: cellIs, top10, colorScale, dataBar... |
| dataValidation | sheet, range, [expected] | expected: whole, decimal, list, date... |
| chartExists | sheet, [chartType] | column, bar, line, pie, scatter |
| chartTitle | sheet, expected | |

Mỗi check có `points` (mặc định 1) và `hint` tuỳ chọn. Điểm cuối cùng quy về thang 1000.
Exam Builder có sẵn mô tả từng loại check và nút "Kiểm tra đề" để bắt lỗi trước khi lưu.


## Tệp đính kèm (files)
```json
"files": [ { "name": "Accessories.csv", "text": "Item #,Description\n101,Skis\n" } ]
```
Ghi vào `Documents\ExcelPracticeFiles` khi bắt đầu bài thi (dùng cho task "import file"). Nhị phân: dùng `"base64"` thay cho `"text"`.
Trong đề bài hãy ghi rõ: "located in the **ExcelPracticeFiles** folder (inside your Documents folder)".

## Check theo thuộc tính (nhóm mới)
Các loại `cellProperty`, `rangeStat`, `sheetProperty`, `pageSetup`, `workbookProperty`, `tableProperty`, `chartProperty`, `pivotProperty`,
`sparkline`, `externalData`, `packagePart`, `macroExists`, `fileExists` dùng `property` + `value`:

```json
{ "type": "cellProperty", "sheet": "Staff", "range": "A3:E3", "property": "wrapText", "value": "true", "points": 1 }
{ "type": "tableProperty", "sheet": "Orders", "property": "sort", "value": "Region:asc,Units:desc" }
{ "type": "chartProperty", "property": "legend", "value": "bottom" }
{ "type": "pivotProperty", "property": "summary", "value": "Amount=average" }
{ "type": "fileExists", "expected": "budget.pdf", "property": "minSize", "value": "1000" }
```
- `value: "false"` nghĩa là phải **không** có (vd `merged=false`, `hasMacros=false`).
- Với văn bản, `value: "~abc"` nghĩa là **chứa** "abc" (không phân biệt hoa thường).
- `target` chọn đối tượng: tên Table/PivotTable, số thứ tự hoặc chữ trong tiêu đề của chart; `target: "autofilter"` cho AutoFilter của trang tính.
- `chartProperty`/`pivotProperty` bỏ trống `sheet` = tìm ở mọi sheet (kể cả chart sheet) - nên dùng khi task có thể làm chart/pivot di chuyển.
- Danh sách `property` hợp lệ của từng loại: xem Exam Builder (ô Property) hoặc `Core/CheckSpecs.cs`; README mục 5 có bảng tóm tắt.
- `conditionalFormat` và `dataValidation` vẫn dùng được kiểu cũ (chỉ `expected`); thêm `property` để kiểm tra chi tiết.


## Trường mới của task
```json
{
  "id": "t1", "text": "...", "solution": "1. ...\n2. ...",
  "objective": "MO-210 | Manage tables and table data",
  "hints": ["Nhắc nhẹ (mức 1)", "Chỉ đường (mức 2)"],
  "media": ["howto-sort.gif"],
  "i18n": { "vi": { "text": "...", "solution": "...", "hints": ["...", "..."] } },
  "checks": [ ... ]
}
```
- `objective`: nhóm kỹ năng, dùng cho báo cáo theo nhóm và *Ôn theo chủ đề*. Dùng cùng một chuỗi cho cùng nhóm.
- `hints`: gợi ý mức 1 và mức 2 (mức 3 là `solution`). Bỏ trống thì hệ thống tự lấy từ `hint` của check và bước đầu của lời giải.
- `media`: tên tệp ảnh/GIF nằm trong `files` của project (dùng `base64`); hiện ở Help > *Show me how*.
- `i18n`: bản dịch theo mã ngôn ngữ ("vi", "en"). Project có `i18n.<lang>.title/overview`, đề có `i18n.<lang>.title`.

## anyOf / allOf
```json
{ "type": "anyOf", "points": 1, "checks": [
    { "type": "formulaUses", "sheet": "Budget", "cell": "B8", "accept": ["SUM("], "points": 2 },
    { "type": "cellFormula", "sheet": "Budget", "cell": "B8", "accept": ["=B4+B5+B6"], "points": 1 } ] }
```
- `anyOf`: đúng nếu một check con đúng; nhận điểm của cách đúng có điểm cao nhất (điểm tối đa của check = điểm cao nhất trong các cách).
- `allOf`: phải đúng tất cả check con, nhận `points` của chính nó.

## macroProperty / drawingProperty
```json
{ "type": "macroProperty", "property": "subExists", "value": "FormatReport" }
{ "type": "macroProperty", "property": "codeContains", "accept": ["Range(\"A1\")", "Bold"] }
{ "type": "drawingProperty", "sheet": "Report", "property": "formControl", "value": "Button" }
{ "type": "drawingProperty", "property": "macroAssigned", "value": "FormatReport" }
```
Cần file mẫu `.xlsm` (project dùng `template` là `.xlsm`; đề dựng từ `workbook` luôn là `.xlsx`).

## definedName động
`{ "type": "definedName", "expected": "SalesData", "accept": ["OFFSET("] }` - `accept` là các đoạn bắt buộc có trong công thức của name.


## queryProperty / modelProperty / imageMatch
```json
{ "type": "externalData", "property": "query", "value": "Accessories" }
{ "type": "queryProperty", "property": "codeContains", "accept": ["Csv.Document", "Table.PromoteHeaders"], "target": "Accessories" }
{ "type": "queryProperty", "property": "sourceFile", "value": "Accessories.csv" }
{ "type": "modelProperty", "property": "measureExists", "value": "Total Sales" }
{ "type": "imageMatch", "sheet": "Report", "property": "chart", "target": "1", "expected": "ref_p1t4_1.png", "tolerance": 0.9 }
{ "type": "imageMatch", "sheet": "Report", "property": "range", "range": "A1:F12", "expected": "ref_p1t5_1.png" }
```
- `queryProperty` đọc mã M của các query Power Query (`target` = tên query để giới hạn phạm vi).
- `modelProperty` suy ra measure/bảng của Data Model từ PivotTable cache (DAX không đọc được).
- `imageMatch`: ảnh chuẩn nằm trong `files` của project (nút *Chụp ảnh chuẩn…* trong Exam Builder tạo tự động từ workbook đã làm đúng đang mở). `tolerance` là độ giống tối thiểu (0..1, mặc định 0.90). Chỉ chấm được trong Excel.


## Workbook nâng cao trong `workbook`
```json
{ "sheets": [ { "name": "Data",
    "blocks": [ { "at": "A3", "rows": [["Region","Q1","Q2"], ["West", 45, 120]] } ],
    "zoom": 120, "showGridlines": false, "rowHeights": {"1": 28}, "hiddenColumns": ["F"],
    "outlineRows": [ {"range": "4:5", "level": 1} ],
    "conditionalFormats": [ {"range": "B4:C7", "type": "cellIs", "operator": "greaterThan", "formula": "100", "fill": "FFC7CE", "fontColor": "9C0006"} ],
    "validations": [ {"range": "B4:B7", "type": "whole", "operator": "between", "formula1": "0", "formula2": "200", "errorTitle": "Bad", "error": "0-200"} ],
    "hyperlinks": [ {"cell": "A1", "url": "https://example.com"}, {"cell": "A2", "location": "Notes!A1"} ],
    "comments": [ {"cell": "B3", "text": "Half-day rates apply", "author": "Teacher"} ],
    "page": { "orientation": "landscape", "paperSize": "a4", "fitToWidth": 1, "fitToHeight": 0, "margins": "narrow", "printArea": "A1:D7", "titleRows": "1:3", "header": "Sales", "footer": "Page &P of &N" },
    "charts": [ { "type": "column", "title": "Sales", "range": "A3:C7", "position": "H2", "legend": "bottom", "dataLabels": true, "xTitle": "Region", "yTitle": "Amount", "altText": "..." },
                { "type": "column", "title": "Combo", "position": "H20", "series": [
                    { "name": "B3", "values": "B4:B7", "categories": "A4:A7", "type": "column" },
                    { "name": "C3", "values": "C4:C7", "categories": "A4:A7", "type": "line", "secondary": true } ] } ] } ],
  "names": [ { "name": "SalesData", "ref": "Data!$A$3:$C$7" } ],
  "properties": { "title": "Sales workbook", "author": "Teacher", "keywords": "excel" } }
```
Chart: `range` có hàng đầu là tên series và cột đầu là nhãn (đổi bằng `header`, `firstColumnAsCategories`, `seriesInRows`); ảnh: `{ "cell": "H2", "file": "logo.png", "width": 160, "height": 80 }` với `logo.png` có trong `files` (`base64`).

## Chế độ Bài tập và gói nộp bài
Không cần khai báo gì thêm trong đề: chọn *Bài tập* khi bắt đầu. Gói nộp (`submission_*.zip`) gồm `submission.json` (`examId`, người làm, điểm, danh sách file kèm SHA-256, chữ ký), `report.html` và các file output. Giáo viên dùng *Chấm bài nộp…* để chấm lại; `examId` của đề phải khớp nên **đừng đổi `id` của đề** sau khi phát cho học viên.


## Định dạng số theo loại (không chấm sai mã Excel)
`{ "type": "cellProperty", "cell": "B2", "property": "numberFormat", "accept": ["@currency:2"] }` hoặc `{ "type": "numberFormat", "cell": "B2", "accept": ["@percent:0", "0%"] }`.
Loại: `@currency @accounting @percent @comma @number @date @time @text @scientific @fraction @general`; `:n` buộc số chữ số thập phân. Có thể trộn với mã nguyên văn trong cùng danh sách `accept`.

## File đáp án (tuỳ chọn): answers/<tên-đề>.answer.json
```json
{ "examId": "my-exam", "projects": { "p1": { "sheets": [ ... workbook sau khi làm đúng mọi task ... ] } }, "manual": { "p1": ["p1t4"] } }
```
`manual` liệt kê task không có đáp án tự động (vd tạo PivotTable). Dùng bởi Exam Builder > *Kiểm định TẤT CẢ đề (đáp án JSON)*.

---

## Định dạng đa ứng dụng (Phase 7: Excel MO-210, Word MO-110, PowerPoint MO-310)

JSON Schema chuẩn: `docs/exam.schema.json`. Mọi đề Excel cũ (không có trường `app`) vẫn chạy bình thường.

```json
{
  "id": "mo110-sample-1",
  "title": "Đề thi thử MOS Word MO-110 — Đề 1",
  "app": "word",
  "durationMinutes": 50,
  "passingScore": 700,
  "projects": [
    {
      "id": "p1",
      "title": "Project 1: Báo cáo dự án",
      "template": "starters/mo110-s1-p1.docx",
      "tasks": [
        {
          "id": "p1t1",
          "objective": {
            "app": "word",
            "examCode": "MO-110",
            "domain": "2. Insert and format text, paragraphs, and sections",
            "objectiveId": "MO110.2.2",
            "name": "Format text and paragraphs"
          },
          "text": "Áp dụng kiểu Heading 1 cho tiêu đề 'Tổng quan dự án'.",
          "checks": [
            { "type": "wordParagraphStyle", "target": "Tổng quan dự án", "expected": "Heading1", "points": 1 }
          ]
        }
      ]
    }
  ]
}
```

### Kiểu check đầy đủ cho 3 môn (Phase 7 Full MOS Associate Suite)
- **Excel MO-210 mở rộng:** `chartStyle` (`xl/charts/style*.xml` + `<c:style>`), `quickLayout`, `accessibility`, `sheetOrder`, `chartSheet`, `printTitles` (`rows`, `columns`, `gridlines`, `headings`, `fitToWidth`, `fitToHeight`), `pageBreaks`, `workbookInspect` (`noPersonalInfo`, `noComments`, `noHiddenSheets`).
- **Word MO-110 (`.docx`, 21 kiểu check):** `wordTextContains`, `wordParagraphStyle`, `wordPageSetup`, `wordHeaderFooter`, `wordTableExists`, `wordTocExists`, `wordFootnoteExists`, `wordTrackChanges`, `wordDocumentProperty`, `wordAccessibility`, `wordFontFormat`, `wordParagraphFormat`, `wordList`, `wordBreak`, `wordBookmark`, `wordHyperlink`, `wordPageDesign`, `wordTableAdvanced`, `wordReference`, `wordGraphic`, `wordComment`, cùng `anyOf` / `allOf`.
- **PowerPoint MO-310 (`.pptx`, 21 kiểu check):** `pptSlideCount`, `pptSlideText`, `pptSlideHidden`, `pptTransition`, `pptAnimation`, `pptNotesContains`, `pptSectionExists`, `pptSmartArtExists`, `pptSlideSize`, `pptAccessibility`, `pptSlideLayout`, `pptMasterTheme`, `pptSlideBackground`, `pptTextFormat`, `pptTable`, `pptChart`, `pptShape`, `pptTransitionAdvanced`, `pptAnimationAdvanced`, `pptMedia`, `pptPresentationProperty`, cùng `anyOf` / `allOf`.

### Kiểm định đề bằng CLI
```bash
mospractice-cli validate --exam AddIn/Exams/Samples --check-zero
```
Lệnh kiểm tra toàn bộ cấu trúc, tham số check, sự tồn tại của file mẫu và **chấm thử file gốc chưa làm để đảm bảo 0 điểm cho mọi task**.
