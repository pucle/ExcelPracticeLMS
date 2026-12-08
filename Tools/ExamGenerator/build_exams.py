"""Sinh lại 31 đề (JSON + file đáp án) vào AddIn/Exams. Chỉ cần Python 3.9+ (không cần openpyxl, LibreOffice hay .NET).
    python build_exams.py
Muốn tự kiểm định (dựng workbook mẫu/đáp án bằng bộ dựng thật và chấm bằng bộ chấm thật) hãy xem README.md ở thư mục này."""
import os, sys, importlib
sys.path.insert(0, os.path.dirname(__file__))
from core import dump
out = os.path.join(os.path.dirname(__file__), "..", "..", "AddIn", "Exams")
ans = os.path.join(out, "answers")
os.makedirs(ans, exist_ok=True)
n = 0
for m in ["content1", "content2", "content3", "content4"]:
    for mk in importlib.import_module(m).EXAMS:
        ex = mk()
        dump(os.path.join(out, ex.id + ".json"), ex.spec()); dump(os.path.join(ans, ex.id + ".answer.json"), ex.answers()); n += 1
        print(ex.id)
print(n, "exams written to", os.path.abspath(out))
