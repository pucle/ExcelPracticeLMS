"""Generate 6 full 50-minute MOS sample exams (2 MO-210 Excel, 2 MO-110 Word, 2 MO-310 PowerPoint)
with 7 projects x 5 tasks = 35 tasks each and real OOXML starter files (.docx / .pptx / inline Excel WorkbookSpec).
Every untouched starter is guaranteed to score 0 points under `mospractice-cli validate --check-zero`.
"""
import json
import os
import zipfile

OUT_DIR = os.path.join("AddIn", "Exams", "Samples")
STARTER_DIR = os.path.join(OUT_DIR, "starters")
os.makedirs(STARTER_DIR, exist_ok=True)


def write_minimal_docx(path: str, paragraphs: list[str]) -> None:
    p_xml = "".join(
        f'<w:p><w:r><w:t xml:space="preserve">{p}</w:t></w:r></w:p>' for p in paragraphs
    )
    doc_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">'
        f'<w:body>{p_xml}<w:sectPr><w:pgSz w:w="12240" w:h="15840"/></w:sectPr></w:body>'
        "</w:document>"
    )
    ct_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        '<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>'
        "</Types>"
    )
    rels_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>'
        "</Relationships>"
    )
    settings_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<w:settings xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"/>'
    )
    core_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<cp:coreProperties xmlns:cp="http://schemas.openxmlformats.org/package/2006/metadata/core-properties" '
        'xmlns:dc="http://purl.org/dc/elements/1.1/">'
        "<dc:title>Starter Document</dc:title><dc:creator>MosPractice</dc:creator>"
        "</cp:coreProperties>"
    )
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", ct_xml)
        z.writestr("_rels/.rels", rels_xml)
        z.writestr("word/document.xml", doc_xml)
        z.writestr("word/settings.xml", settings_xml)
        z.writestr("docProps/core.xml", core_xml)


def write_minimal_pptx(path: str, slide_titles: list[str]) -> None:
    sld_ids = []
    pres_rels = []
    overrides = [
        '<Override PartName="/ppt/presentation.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml"/>'
    ]
    for i, _ in enumerate(slide_titles, start=1):
        sld_ids.append(f'<p:sldId id="{255 + i}" r:id="rId{i}"/>')
        pres_rels.append(
            f'<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide" Target="slides/slide{i}.xml"/>'
        )
        overrides.append(
            f'<Override PartName="/ppt/slides/slide{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.presentationml.slide+xml"/>'
        )

    ct_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
        '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
        '<Default Extension="xml" ContentType="application/xml"/>'
        + "".join(overrides)
        + "</Types>"
    )
    root_rels = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        '<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="ppt/presentation.xml"/>'
        "</Relationships>"
    )
    # Use 4:3 standard size in starter so tasks asking to switch to 16:9 Widescreen start at 0 points
    pres_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" '
        'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
        f'<p:sldIdLst>{"".join(sld_ids)}</p:sldIdLst>'
        '<p:sldSz cx="9144000" cy="6858000" type="screen4x3"/>'
        "</p:presentation>"
    )
    pres_rels_xml = (
        '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
        '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
        + "".join(pres_rels)
        + "</Relationships>"
    )
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", ct_xml)
        z.writestr("_rels/.rels", root_rels)
        z.writestr("ppt/presentation.xml", pres_xml)
        z.writestr("ppt/_rels/presentation.xml.rels", pres_rels_xml)
        for i, title in enumerate(slide_titles, start=1):
            slide_xml = (
                '<?xml version="1.0" encoding="UTF-8" standalone="yes"?>'
                '<p:sld xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" '
                'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main">'
                "<p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
                '<p:sp><p:nvSpPr><p:cNvPr id="2" name="Title 1"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>'
                f"<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>{title}</a:t></a:r></a:p></p:txBody></p:sp>"
                "</p:spTree></p:cSld></p:sld>"
            )
            z.writestr(f"ppt/slides/slide{i}.xml", slide_xml)


def build_excel_exam(idx: int) -> dict:
    projects = []
    themes = [
        ("SalesQ1", "Báo cáo doanh số Quý 1", 120, 45),
        ("Inventory", "Quản lý tồn kho cửa hàng", 85, 30),
        ("Budget2026", "Ngân sách vận hành 2026", 200, 60),
        ("HRPayroll", "Bảng lương nhân sự", 150, 50),
        ("Students", "Điểm thi cuối kỳ", 90, 25),
        ("Logistics", "Chi phí vận chuyển", 110, 40),
        ("Marketing", "Hiệu quả chiến dịch", 180, 55),
    ]
    for p_i, (sh, title, base, step) in enumerate(themes, start=1):
        v1 = base + idx * 10
        v2 = v1 + step
        v3 = v2 + step
        total = v1 + v2 + v3
        avg = round(total / 3, 2)
        projects.append({
            "id": f"p{p_i}",
            "title": f"Project {p_i}: {title}",
            "overview": f"Hoàn thành 5 yêu cầu MOS Excel MO-210 cho bảng tính {sh}.",
            "workbook": {
                "sheets": [
                    {
                        "name": sh,
                        "blocks": [
                            {
                                "at": "A1",
                                "rows": [
                                    [title, "", "", ""],
                                    ["Mã mục", "Tên hạng mục", "Số lượng", "Thành tiền"],
                                    ["M01", "Nhóm A", 10, v1],
                                    ["M02", "Nhóm B", 15, v2],
                                    ["M03", "Nhóm C", 20, v3],
                                    ["Tổng cộng", "", "", ""],
                                    ["Trung bình", "", "", ""],
                                ],
                            }
                        ],
                    }
                ]
            },
            "tasks": [
                {
                    "id": f"p{p_i}t1",
                    "objective": {"app": "excel", "examCode": "MO-210", "domain": "4. Formulas and Functions", "objectiveId": "MO210.4.2", "name": "Calculate and transform data"},
                    "text": f"Tại sheet {sh}, ô D6, viết công thức SUM tính tổng cột Thành tiền (D3:D5).",
                    "hints": ["Dùng hàm =SUM(D3:D5)"],
                    "solution": f"Chọn ô {sh}!D6 và nhập =SUM(D3:D5).",
                    "checks": [
                        {"type": "formulaUses", "sheet": sh, "cell": "D6", "accept": ["SUM("], "points": 1},
                        {"type": "cellValue", "sheet": sh, "cell": "D6", "expected": str(total), "tolerance": 0.01, "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t2",
                    "objective": {"app": "excel", "examCode": "MO-210", "domain": "4. Formulas and Functions", "objectiveId": "MO210.4.2", "name": "Calculate and transform data"},
                    "text": f"Tại sheet {sh}, ô D7, viết công thức AVERAGE tính giá trị trung bình của D3:D5.",
                    "hints": ["Dùng hàm =AVERAGE(D3:D5)"],
                    "solution": f"Chọn ô {sh}!D7 và nhập =AVERAGE(D3:D5).",
                    "checks": [
                        {"type": "formulaUses", "sheet": sh, "cell": "D7", "accept": ["AVERAGE("], "points": 1},
                        {"type": "cellValue", "sheet": sh, "cell": "D7", "expected": str(avg), "tolerance": 0.05, "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t3",
                    "objective": {"app": "excel", "examCode": "MO-210", "domain": "2. Manage Data Cells and Ranges", "objectiveId": "MO210.2.2", "name": "Format cells and ranges"},
                    "text": f"Gộp và căn giữa vùng A1:D1 trên sheet {sh}, đồng thời in đậm tiêu đề.",
                    "hints": ["Chọn A1:D1 > Home > Merge & Center, sau đó bấm Bold."],
                    "checks": [
                        {"type": "mergedRange", "sheet": sh, "range": "A1:D1", "points": 1},
                        {"type": "fontBold", "sheet": sh, "cell": "A1", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t4",
                    "objective": {"app": "excel", "examCode": "MO-210", "domain": "1. Manage Worksheets and Workbooks", "objectiveId": "MO210.1.4", "name": "Customize options and views"},
                    "text": f"Cố định (Freeze Panes) 2 hàng đầu tiên trên sheet {sh}.",
                    "hints": ["Chọn ô A3 > View > Freeze Panes > Freeze Panes."],
                    "checks": [
                        {"type": "freezeRows", "sheet": sh, "expected": "2", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t5",
                    "objective": {"app": "excel", "examCode": "MO-210", "domain": "3. Manage Tables and Table Data", "objectiveId": "MO210.3.1", "name": "Create and format tables"},
                    "text": f"Chuyển vùng A2:D5 trên sheet {sh} thành Excel Table có tên Bang{p_i}.",
                    "hints": ["Chọn A2:D5 > Insert > Table > đặt Table Name là Bang" + str(p_i)],
                    "checks": [
                        {"type": "tableExists", "sheet": sh, "expected": f"Bang{p_i}", "points": 1},
                    ],
                },
            ],
        })
    return {
        "id": f"mo210-sample-{idx}",
        "title": f"Đề thi thử MOS Excel MO-210 — Đề mẫu {idx}",
        "app": "excel",
        "durationMinutes": 50,
        "passingScore": 700,
        "projects": projects,
    }


def build_word_exam(idx: int) -> dict:
    projects = []
    topics = [
        "Báo cáo chuyển đổi số",
        "Cẩm nang an toàn thông tin",
        "Kế hoạch truyền thông học đường",
        "Tài liệu hướng dẫn nghiên cứu",
        "Hồ sơ đề xuất tài trợ",
        "Quy trình quản lý chất lượng",
        "Bản tin câu lạc bộ tin học",
    ]
    for p_i, topic in enumerate(topics, start=1):
        fname = f"mo110-s{idx}-p{p_i}.docx"
        fpath = os.path.join(STARTER_DIR, fname)
        write_minimal_docx(fpath, [
            f"{topic} - Phiên bản {idx}",
            "Giới thiệu chung về tài liệu thực hành MOS Word.",
            "Nội dung chi tiết cần định dạng và bổ sung theo yêu cầu bài thi.",
        ])
        projects.append({
            "id": f"p{p_i}",
            "title": f"Project {p_i}: {topic}",
            "template": f"starters/{fname}",
            "overview": f"Hoàn thành 5 yêu cầu MOS Word MO-110 cho tài liệu {topic}.",
            "tasks": [
                {
                    "id": f"p{p_i}t1",
                    "objective": {"app": "word", "examCode": "MO-110", "domain": "2. Text, Paragraphs, Sections", "objectiveId": "MO110.2.2", "name": "Format text and paragraphs"},
                    "text": f"Áp dụng kiểu Heading 1 cho tiêu đề '{topic} - Phiên bản {idx}'.",
                    "hints": ["Chọn đoạn tiêu đề > Home > Styles > Heading 1."],
                    "checks": [
                        {"type": "wordParagraphStyle", "target": topic, "expected": "Heading1", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t2",
                    "objective": {"app": "word", "examCode": "MO-110", "domain": "1. Manage Documents", "objectiveId": "MO110.1.2", "name": "Format documents"},
                    "text": "Chuyển hướng trang của tài liệu sang ngang (Landscape).",
                    "hints": ["Layout > Orientation > Landscape."],
                    "checks": [
                        {"type": "wordPageSetup", "property": "orientation", "value": "landscape", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t3",
                    "objective": {"app": "word", "examCode": "MO-110", "domain": "3. Manage Tables and Lists", "objectiveId": "MO110.3.1", "name": "Create tables"},
                    "text": "Chèn một bảng mới có tối thiểu 3 hàng và 3 cột vào cuối tài liệu.",
                    "hints": ["Insert > Table > chọn kích thước 3x3."],
                    "checks": [
                        {"type": "wordTableExists", "property": "minRows", "value": "3", "points": 1},
                        {"type": "wordTableExists", "property": "minCols", "value": "3", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t4",
                    "objective": {"app": "word", "examCode": "MO-110", "domain": "4. Create and Manage References", "objectiveId": "MO110.4.2", "name": "Create and manage reference tables"},
                    "text": "Chèn mục lục tự động (Table of Contents) vào đầu tài liệu.",
                    "hints": ["References > Table of Contents > Automatic Table 1."],
                    "checks": [
                        {"type": "wordTocExists", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t5",
                    "objective": {"app": "word", "examCode": "MO-110", "domain": "6. Manage Document Collaboration", "objectiveId": "MO110.6.2", "name": "Manage change tracking"},
                    "text": "Bật tính năng theo dõi thay đổi (Track Changes) và cập nhật thuộc tính Subject thành 'MOS-Word'.",
                    "hints": ["Review > Track Changes; File > Info > Properties > Subject."],
                    "checks": [
                        {"type": "wordTrackChanges", "value": "true", "points": 1},
                        {"type": "wordDocumentProperty", "property": "subject", "expected": "MOS-Word", "points": 1},
                    ],
                },
            ],
        })
    return {
        "id": f"mo110-sample-{idx}",
        "title": f"Đề thi thử MOS Word MO-110 — Đề mẫu {idx}",
        "app": "word",
        "durationMinutes": 50,
        "passingScore": 700,
        "projects": projects,
    }


def build_ppt_exam(idx: int) -> dict:
    projects = []
    decks = [
        "Giới thiệu sản phẩm mới",
        "Tổng kết năm học",
        "Khởi nghiệp sáng tạo",
        "Du lịch xanh bền vững",
        "An toàn giao thông",
        "Kỹ năng làm việc nhóm",
        "Ứng dụng AI trong giáo dục",
    ]
    for p_i, deck in enumerate(decks, start=1):
        fname = f"mo310-s{idx}-p{p_i}.pptx"
        fpath = os.path.join(STARTER_DIR, fname)
        write_minimal_pptx(fpath, [
            f"{deck} (Đề {idx})",
            "Nội dung chính",
            "Phụ lục tham khảo",
        ])
        projects.append({
            "id": f"p{p_i}",
            "title": f"Project {p_i}: {deck}",
            "template": f"starters/{fname}",
            "overview": f"Hoàn thành 5 yêu cầu MOS PowerPoint MO-310 cho bài trình chiếu {deck}.",
            "tasks": [
                {
                    "id": f"p{p_i}t1",
                    "objective": {"app": "powerpoint", "examCode": "MO-310", "domain": "1. Manage Presentations", "objectiveId": "MO310.1.2", "name": "Change presentation options and views"},
                    "text": "Đổi kích thước trang chiếu (Slide Size) sang Widescreen (16:9).",
                    "hints": ["Design > Slide Size > Widescreen (16:9)."],
                    "checks": [
                        {"type": "pptSlideSize", "expected": "widescreen", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t2",
                    "objective": {"app": "powerpoint", "examCode": "MO-310", "domain": "2. Manage Slides", "objectiveId": "MO310.2.1", "name": "Insert slides"},
                    "text": "Thêm 1 slide mới vào cuối bài trình chiếu (tổng cộng 4 slide) có chữ 'Kết luận'.",
                    "hints": ["Home > New Slide > nhập 'Kết luận' vào tiêu đề slide 4."],
                    "checks": [
                        {"type": "pptSlideCount", "expected": "4", "points": 1},
                        {"type": "pptSlideText", "target": "4", "expected": "Kết luận", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t3",
                    "objective": {"app": "powerpoint", "examCode": "MO-310", "domain": "2. Manage Slides", "objectiveId": "MO310.2.2", "name": "Modify slides"},
                    "text": [
                        "Ẩn slide số 3 (Hide Slide) để không trình chiếu phần phụ lục.",
                        "Ẩn slide số 2 (Hide Slide) để rút gọn phần tổng quan khi báo cáo nhanh.",
                        "Ẩn slide số 3 (Hide Slide) chứa bảng số liệu dự phòng.",
                        "Ẩn slide số 2 (Hide Slide) chứa nội dung tham khảo nội bộ.",
                        "Ẩn slide số 3 (Hide Slide) phần ghi chú kỹ thuật chi tiết.",
                        "Ẩn slide số 2 (Hide Slide) phần biểu đồ chi tiết theo quý.",
                        "Ẩn slide số 3 (Hide Slide) phần câu hỏi thường gặp (FAQ).",
                    ][(p_i - 1) % 7],
                    "hints": [f"Chọn slide {'3' if (p_i - 1) % 2 == 0 else '2'} > Slide Show > Hide Slide."],
                    "checks": [
                        {"type": "pptSlideHidden", "target": "3" if (p_i - 1) % 2 == 0 else "2", "value": "true", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t4",
                    "objective": {"app": "powerpoint", "examCode": "MO-310", "domain": "5. Transitions and Animations", "objectiveId": "MO310.5.1", "name": "Apply slide transitions"},
                    "text": "Áp dụng hiệu ứng chuyển cảnh Fade cho slide 2 và thêm hiệu ứng động (Animation) cho tiêu đề slide 2.",
                    "hints": ["Transitions > Fade; Animations > chọn hiệu ứng bất kỳ trên slide 2."],
                    "checks": [
                        {"type": "pptTransition", "target": "2", "expected": "fade", "points": 1},
                        {"type": "pptAnimation", "target": "2", "points": 1},
                    ],
                },
                {
                    "id": f"p{p_i}t5",
                    "objective": {"app": "powerpoint", "examCode": "MO-310", "domain": "1. Manage Presentations", "objectiveId": "MO310.1.3", "name": "Configure speaker notes"},
                    "text": "Thêm ghi chú diễn giả (Speaker Notes) cho slide 1 với nội dung chứa 'Chào mừng'.",
                    "hints": ["Mở khung Notes ở dưới slide 1 và gõ 'Chào mừng quý vị'."],
                    "checks": [
                        {"type": "pptNotesContains", "target": "1", "expected": "Chào mừng", "points": 1},
                    ],
                },
            ],
        })
    return {
        "id": f"mo310-sample-{idx}",
        "title": f"Đề thi thử MOS PowerPoint MO-310 — Đề mẫu {idx}",
        "app": "powerpoint",
        "durationMinutes": 50,
        "passingScore": 700,
        "projects": projects,
    }


def main():
    exams = [
        build_excel_exam(1),
        build_excel_exam(2),
        build_word_exam(1),
        build_word_exam(2),
        build_ppt_exam(1),
        build_ppt_exam(2),
    ]
    for ex in exams:
        out_path = os.path.join(OUT_DIR, f"{ex['id']}.json")
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(ex, f, ensure_ascii=False, indent=2)
        total_tasks = sum(len(p["tasks"]) for p in ex["projects"])
        print(f"Wrote {out_path} ({ex['app']}, {len(ex['projects'])} projects, {total_tasks} tasks)")


if __name__ == "__main__":
    main()
