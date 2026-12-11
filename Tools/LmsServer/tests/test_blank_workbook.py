"""Phòng thực hành không có workbook đề: máy chủ cấp file .xlsx trống có đủ sheet, và bộ chấm đọc được file đó."""
import sys
import tempfile
from pathlib import Path

SERVER_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(SERVER_DIR))


def test_blank_workbook_is_valid_and_gradable():
    from live_analytics import verify_xlsx_workbook
    from live_routes import _practical_sheet_names, blank_workbook_bytes
    from grader_bridge import get_cli_cmd, grade_task_workbook

    raw = blank_workbook_bytes(["Cau01_SUMIF", "Cau02", "Cau01_SUMIF", "Bad:Name"])
    assert verify_xlsx_workbook(raw) == ["Cau01_SUMIF", "Cau02", "BadName"]
    assert _practical_sheet_names('[{"qType":"excel_task","payload":{"sheet":"A"}},{"qType":"mcq_single"},{"qType":"excel_task","payload":{"sheet":"A"}}]') == ["A"]

    if get_cli_cmd():
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "blank.xlsx"
            p.write_bytes(raw)
            spec = {"id": "t", "checks": [{"type": "cellValue", "sheet": "Cau01_SUMIF", "cell": "E2", "expected": "350", "tolerance": 0.01}]}
            res = grade_task_workbook(p, task_spec=spec, tmp_dir=Path(td))
            assert res["correct"] is False and res["criteriaTotal"] == 1
