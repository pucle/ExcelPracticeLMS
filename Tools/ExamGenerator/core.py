"""Khung sinh đề: mô tả dữ liệu, task, check và đáp án bằng Python; xuất đề JSON + file đáp án."""
import copy, json, re, random, datetime
from openpyxl.utils import get_column_letter as CL, column_index_from_string as CI, coordinate_to_tuple

def rc(ref):                      # "B4" -> (4, 2)
    r, c = coordinate_to_tuple(ref.replace("$", "")); return r, c
def addr(r, c): return f"{CL(c)}{r}"
def num(x):                       # số -> chuỗi mong đợi gọn
    if isinstance(x, str): return x
    if abs(x - round(x)) < 1e-9: return str(int(round(x)))
    return ("%.6f" % x).rstrip("0").rstrip(".")
def serial(y, m, d): return (datetime.date(y, m, d) - datetime.date(1899, 12, 30)).days

class Sheet:
    def __init__(s, name): s.name = name; s.cells = {}; s.styles = []; s.extra = {}
    def put(s, at, rows):
        r0, c0 = rc(at)
        for i, row in enumerate(rows):
            for j, v in enumerate(row):
                if v is not None: s.cells[(r0 + i, c0 + j)] = v
    def set(s, ref, v): s.cells[rc(ref)] = v
    def get(s, ref): return s.cells.get(rc(ref))
    def clear(s, rng):
        a, b = (rng.split(":") + [rng])[:2]; r1, c1 = rc(a); r2, c2 = rc(b)
        for r in range(r1, r2 + 1):
            for c in range(c1, c2 + 1): s.cells.pop((r, c), None)
    def style(s, rng, **kw): s.styles.append(dict(range=rng, **kw))
    def add(s, key, item): s.extra.setdefault(key, []).append(item)
    def to_spec(s):
        d = {"name": s.name, "blocks": []}
        if s.cells:
            rs = [k[0] for k in s.cells]; cs = [k[1] for k in s.cells]
            r1, r2, c1, c2 = min(rs), max(rs), min(cs), max(cs)
            rows = [[s.cells.get((r, c)) for c in range(c1, c2 + 1)] for r in range(r1, r2 + 1)]
            d["blocks"] = [{"at": addr(r1, c1), "rows": rows}]
        if s.styles: d["styles"] = copy.deepcopy(s.styles)
        d.update(copy.deepcopy(s.extra))
        return d

class Book:
    def __init__(s): s.sheets = {}; s.names = []; s.props = None
    def sheet(s, name):
        if name not in s.sheets: s.sheets[name] = Sheet(name)
        return s.sheets[name]
    def __getitem__(s, name): return s.sheets[name]
    def to_spec(s):
        d = {"sheets": [sh.to_spec() for sh in s.sheets.values()]}
        if s.names: d["names"] = copy.deepcopy(s.names)
        if s.props: d["properties"] = copy.deepcopy(s.props)
        return d

# ------------------------------------------------------------------ check constructors
def _c(t, pts, hint, **kw):
    d = {"type": t, **{k: v for k, v in kw.items() if v is not None}, "points": pts}
    if hint: d["hint"] = hint
    return d
def cv(sh, cell, exp, pts=1, tol=None, hint=None, accept=None):
    kw = dict(sheet=sh, cell=cell)
    if accept: kw["accept"] = [num(a) for a in accept]
    else: kw["expected"] = num(exp)
    if tol is None and not isinstance(exp, str) and accept is None and abs(exp - round(exp)) > 1e-9: tol = 0.01
    return _c("cellValue", pts, hint, tolerance=tol, **kw)
def fu(sh, cell, *tokens, pts=1, hint=None): return _c("formulaUses", pts, hint, sheet=sh, cell=cell, accept=list(tokens))
def cfm(sh, cell, *accept, pts=1, hint=None): return _c("cellFormula", pts, hint, sheet=sh, cell=cell, accept=list(accept))
def cp(sh, target, prop, value="true", pts=1, hint=None, accept=None):
    kw = dict(sheet=sh, property=prop, value=value, accept=accept)
    kw["range" if ":" in target else "cell"] = target
    return _c("cellProperty", pts, hint, **kw)
def nf(sh, target, *tokens, pts=1, hint=None):   # định dạng số theo loại (@currency, @percent:0, @date ...)
    return cp(sh, target, "numberFormat", None, pts, hint, accept=list(tokens))
def merged(sh, rng, pts=1, hint=None, value=None): return _c("mergedRange", pts, hint, sheet=sh, range=rng, value=value)
def stat(sh, rng, prop, value, pts=1, hint=None, tol=None): return _c("rangeStat", pts, hint, sheet=sh, range=rng, property=prop, value=num(value) if not isinstance(value, str) else value, tolerance=tol)
def shp(sh, prop, value, cell=None, pts=1, hint=None, tol=None): return _c("sheetProperty", pts, hint, sheet=sh, property=prop, value=value if isinstance(value, str) else num(value), cell=cell, tolerance=tol)
def page(sh, prop, value, pts=1, hint=None): return _c("pageSetup", pts, hint, sheet=sh, property=prop, value=value)
def wbp(prop, value, pts=1, hint=None): return _c("workbookProperty", pts, hint, property=prop, value=value)
def chart(sh, target, prop, value, pts=1, hint=None): return _c("chartProperty", pts, hint, sheet=sh, target=str(target), property=prop, value=value)
def cond(sh, rng, prop, value, pts=1, hint=None): return _c("conditionalFormat", pts, hint, sheet=sh, range=rng, property=prop, value=value)
def dval(sh, rng, prop, value, pts=1, hint=None): return _c("dataValidation", pts, hint, sheet=sh, range=rng, property=prop, value=value)
def tbl(sh, rng=None, style=None, pts=1, hint=None, value=None): return _c("tableExists", pts, hint, sheet=sh, range=rng, expected=style, value=value)
def tblp(sh, prop, value, target=None, pts=1, hint=None): return _c("tableProperty", pts, hint, sheet=sh, target=target, property=prop, value=value)
def dname(name, rng=None, pts=1, hint=None): return _c("definedName", pts, hint, expected=name, range=rng)
def sheetx(sh, pts=1, hint=None): return _c("sheetExists", pts, hint, sheet=sh)
def pivot(sh, prop, value, target=None, pts=1, hint=None): return _c("pivotProperty", pts, hint, sheet=sh, target=target, property=prop, value=value)
def anyof(*kids, pts=1): return {"type": "anyOf", "points": pts, "checks": list(kids)}

# ------------------------------------------------------------------ bảng dữ liệu
class Table:
    """Bảng dữ liệu (tiêu đề + dòng) đặt ở một ô; cung cấp địa chỉ cột/dòng cho công thức và check."""
    def __init__(s, sheet, headers, rows, at="A3", title=None, header_style=True):
        s.sh = sheet; s.headers = headers; s.rows = rows; s.at = at
        s.r0, s.c0 = rc(at); s.n = len(rows); s.name = sheet.name
        if title: sheet.set(addr(s.r0 - 2 if s.r0 > 2 else 1, s.c0), title)
        sheet.put(at, [headers] + rows)
        if header_style: sheet.style(f"{addr(s.r0, s.c0)}:{addr(s.r0, s.c0 + len(headers) - 1)}", bold=True)
    def col(s, h): return CL(s.c0 + s.headers.index(h))
    def ci(s, h): return s.c0 + s.headers.index(h)
    @property
    def first(s): return s.r0 + 1
    @property
    def last(s): return s.r0 + s.n
    def cell(s, h, i): return f"{s.col(h)}{s.first + i}"          # i = 0..n-1
    def rng(s, h): return f"{s.col(h)}{s.first}:{s.col(h)}{s.last}"
    def arng(s, h): return f"${s.col(h)}${s.first}:${s.col(h)}${s.last}"
    def qrng(s, h): return f"{s.name}!{s.arng(h)}"
    def all(s): return f"{addr(s.r0, s.c0)}:{addr(s.last, s.c0 + len(s.headers) - 1)}"
    def hdr(s): return f"{addr(s.r0, s.c0)}:{addr(s.r0, s.c0 + len(s.headers) - 1)}"
    def values(s, h): return [r[s.headers.index(h)] for r in s.rows]

# ------------------------------------------------------------------ task / project / exam
class Task:
    def __init__(s, en, vi, obj, checks, do=None, sol="", sol_vi=None, hints=None):
        s.en, s.vi, s.obj, s.checks, s.do, s.sol, s.sol_vi, s.hints = en, vi, obj, checks, do, sol, sol_vi, hints
    def spec(s, tid):
        d = {"id": tid, "text": s.en, "solution": s.sol, "objective": s.obj}
        if s.hints: d["hints"] = s.hints
        vi = {"text": s.vi}
        if s.sol_vi: vi["solution"] = s.sol_vi
        d["i18n"] = {"vi": vi}
        d["checks"] = s.checks
        return d

class Project:
    def __init__(s, pid, title, title_vi, overview, overview_vi, book, files=None):
        s.id, s.title, s.title_vi, s.overview, s.overview_vi, s.book, s.tasks, s.files = pid, title, title_vi, overview, overview_vi, book, [], files
    def add(s, t): s.tasks.append(t); return t
    def answer_book(s):
        b = copy.deepcopy(s.book)
        for t in s.tasks:
            if t.do: t.do(b)
        return b
    def spec(s, idx):
        d = {"id": s.id, "title": s.title, "overview": s.overview,
             "i18n": {"vi": {"title": s.title_vi, "overview": s.overview_vi}},
             "workbook": s.book.to_spec(),
             "tasks": [t.spec(f"p{idx}t{i + 1}") for i, t in enumerate(s.tasks)]}
        if s.files: d["files"] = s.files
        return d

class Exam:
    def __init__(s, eid, title, title_vi, minutes, projects):
        s.id, s.title, s.title_vi, s.minutes, s.projects = eid, title, title_vi, minutes, projects
    def spec(s):
        return {"id": s.id, "title": s.title, "durationMinutes": s.minutes, "i18n": {"vi": {"title": s.title_vi}},
                "projects": [p.spec(i + 1) for i, p in enumerate(s.projects)]}
    def answers(s):
        manual = {}
        for i, p in enumerate(s.projects):
            m = [f"p{i + 1}t{j + 1}" for j, t in enumerate(p.tasks) if t.do is None]
            if m: manual[p.id] = m
        return {"examId": s.id, "projects": {p.id: p.answer_book().to_spec() for p in s.projects}, **({"manual": manual} if manual else {})}

def compact(txt):
    prim = r'(?:"(?:[^"\\\n]|\\.)*"|-?\d+(?:\.\d+)?|true|false|null)'
    pat = re.compile(r'\[\s*(' + prim + r'(?:\s*,\s*' + prim + r')*)\s*\]')
    return pat.sub(lambda m: "[" + re.sub(r'\s*,\s*(?=(?:"|-?\d|true|false|null))', ', ', m.group(1)) + "]", txt)
def dump(path, obj): open(path, "w", encoding="utf-8").write(compact(json.dumps(obj, ensure_ascii=False, indent=1)) + "\n")
