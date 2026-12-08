import os, sys, json, shutil, tempfile
from core import *
import verify

def flat(checks):
    out = []
    for c in checks:
        out.append(c)
    return out

def audit_project(p, work):
    """Dựng workbook mẫu (chưa làm) và đáp án, chấm bằng Grader thật. Trả danh sách vấn đề."""
    issues = []
    os.makedirs(work, exist_ok=True)
    start, ans = os.path.join(work, f"{p.id}_start.xlsx"), os.path.join(work, f"{p.id}_answer.xlsx")
    verify.build_xlsx(p.book.to_spec(), start); verify.build_xlsx(p.answer_book().to_spec(), ans)
    sc, ac = verify.open_book(start), verify.open_book(ans)
    for i, t in enumerate(p.tasks):
        tid = f"{p.id}/t{i + 1}"
        r_ans = verify.run_grader(ac, t.checks); r_start = verify.run_grader(sc, t.checks)
        if t.do is not None:
            bad = [(c, r) for c, r in zip(t.checks, r_ans) if not r["pass"]]
            for c, r in bad: issues.append(f"{tid} ANSWER FAILS {c['type']}/{c.get('property') or ''} {c.get('cell') or c.get('range') or ''}: {r['msg']}")
        if all(r["pass"] for r in r_start):
            issues.append(f"{tid} ALREADY SATISFIED in the start workbook (task is meaningless)")
        elif any(r["pass"] for r, c in zip(r_start, t.checks) if c.get("points", 1) >= 1 and c["type"] != "anyOf") and False:
            pass
    return issues

def audit_exam(exam, work):
    iss = []
    for p in exam.projects: iss += audit_project(p, os.path.join(work, exam.id))
    return iss

def write_exam(exam, outdir, ansdir):
    os.makedirs(outdir, exist_ok=True); os.makedirs(ansdir, exist_ok=True)
    dump(os.path.join(outdir, exam.id + ".json"), exam.spec())
    dump(os.path.join(ansdir, exam.id + ".answer.json"), exam.answers())
