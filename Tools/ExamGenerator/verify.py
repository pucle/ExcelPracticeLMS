"""Kiểm chứng độc lập: dựng workbook mẫu/đáp án bằng openpyxl + WorkbookDecorator (C#), LibreOffice tính lại công thức,
rồi chấm mọi check bằng bộ đánh giá Python (loại dựa trên ClosedXML) hoặc bộ chấm XML thật của engine (loại dựa trên XML)."""
import json, os, re, shutil, subprocess, tempfile, warnings
import openpyxl
from openpyxl.styles import Font, PatternFill, Alignment, Border, Side, Protection
from openpyxl.worksheet.table import Table as XTable, TableStyleInfo
from openpyxl.utils import get_column_letter as CL, column_index_from_string as CI, coordinate_to_tuple, range_boundaries
warnings.simplefilter("ignore")
ADV = "/tmp/adv"

def build_xlsx(spec, path):
    """Dựng workbook bằng ĐÚNG bộ dựng của ứng dụng (C# XlsxWriter + WorkbookDecorator)."""
    sp = path + ".spec.json"; json.dump(spec, open(sp, "w"))
    r = subprocess.run(["dotnet", f"{ADV}/b.dll", sp, path], capture_output=True, text=True)
    os.remove(sp)
    if r.returncode != 0 or "decorated" not in r.stdout: raise RuntimeError("builder failed: " + r.stdout + r.stderr)

def lo_recalc(path):
    out = tempfile.mkdtemp()
    subprocess.run(["soffice", "--headless", "--norestore", "--convert-to", "xlsx", "--outdir", out, path], capture_output=True, timeout=180)
    return os.path.join(out, os.path.basename(path))

# ------------------------------------------------------------------ chấm bằng Grader thật (C#) trên file có giá trị cached
from lxml import etree
NS = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"

def lo_recalc(path):
    out = tempfile.mkdtemp()
    subprocess.run(["soffice", "--headless", "--norestore", "--convert-to", "xlsx", "--outdir", out, path], capture_output=True, timeout=180)
    return os.path.join(out, os.path.basename(path))

def inject_cached(orig, out):
    """Giống file Excel lưu: giữ nguyên file gốc nhưng ghi thêm giá trị đã tính (cached) cho mọi ô công thức (lấy từ LibreOffice)."""
    import zipfile
    lo = lo_recalc(orig); wv = openpyxl.load_workbook(lo, data_only=True)
    wf = openpyxl.load_workbook(orig)
    zin = zipfile.ZipFile(orig); zout = zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED)
    wbx = etree.fromstring(zin.read("xl/workbook.xml")); rels = etree.fromstring(zin.read("xl/_rels/workbook.xml.rels"))
    rid2t = {r.get("Id"): r.get("Target") for r in rels}
    part2name = {}
    for sh in wbx.find(f"{{{NS}}}sheets"):
        t = rid2t[sh.get("{http://schemas.openxmlformats.org/officeDocument/2006/relationships}id")]
        part2name[("xl/" + t) if not t.startswith("/") else t.lstrip("/")] = sh.get("name")
    for item in zin.infolist():
        data = zin.read(item.filename)
        if item.filename in part2name:
            name = part2name[item.filename]; root = etree.fromstring(data)
            for c in root.iter(f"{{{NS}}}c"):
                f = c.find(f"{{{NS}}}f")
                if f is None: continue
                v = wv[name][c.get("r")].value
                for old in c.findall(f"{{{NS}}}v"): c.remove(old)
                if v is None: continue
                ve = etree.SubElement(c, f"{{{NS}}}v")
                if isinstance(v, bool): c.set("t", "b"); ve.text = "1" if v else "0"
                elif isinstance(v, (int, float)):
                    if "t" in c.attrib: del c.attrib["t"]
                    ve.text = repr(float(v)) if isinstance(v, float) else str(v)
                elif hasattr(v, "year"):
                    from openpyxl.utils.datetime import to_excel
                    if "t" in c.attrib: del c.attrib["t"]
                    ve.text = repr(float(to_excel(v)))
                elif isinstance(v, str) and v.startswith("#"): c.set("t", "e"); ve.text = v
                else: c.set("t", "str"); ve.text = str(v)
            data = etree.tostring(root, xml_declaration=True, encoding="UTF-8", standalone=True)
        zout.writestr(item, data)
    zout.close()

def run_grader(path, checks):
    cf = path + ".chk.json"; json.dump(checks, open(cf, "w"))
    r = subprocess.run(["dotnet", f"{ADV}/g.dll", path, cf], capture_output=True, text=True); os.remove(cf)
    try: return json.loads(r.stdout)
    except Exception: raise RuntimeError("grader: " + r.stdout[-300:] + r.stderr[-300:])

def open_book(path):
    """Trả đường dẫn file đã có giá trị cached (dùng để chấm)."""
    out = path.replace(".xlsx", ".cached.xlsx"); inject_cached(path, out); return out
