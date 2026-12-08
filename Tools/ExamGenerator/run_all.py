import sys, importlib, tempfile, shutil, os
import runner
mods = sys.argv[1].split(",")
out = "/home/claude/gen/out"; ans = "/home/claude/gen/out_answers"
total_issues = 0
for m in mods:
    mod = importlib.import_module(m)
    for mk in mod.EXAMS:
        ex = mk(); work = tempfile.mkdtemp()
        iss = runner.audit_exam(ex, work); shutil.rmtree(work, ignore_errors=True)
        n = sum(len(p.tasks) for p in ex.projects); pts = sum(c.get("points", 1) for p in ex.projects for t in p.tasks for c in t.checks)
        print(f"{ex.id}: projects={len(ex.projects)} tasks={n} points={pts} -> {'OK' if not iss else str(len(iss)) + ' ISSUES'}")
        for i in iss: print("    ", i)
        total_issues += len(iss)
        runner.write_exam(ex, out, ans)
print("TOTAL ISSUES:", total_issues)
