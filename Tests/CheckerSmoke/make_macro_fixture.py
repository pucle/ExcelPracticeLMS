"""Tạo macro.xlsm hợp lệ (có VBA thật + nút gán macro) để thử các checker macroProperty / drawingProperty.
Cần: pip install xlsxwriter. vbaProject.bin do Excel tạo (lấy từ ví dụ của XlsxWriter, giấy phép BSD)."""
import xlsxwriter
wb = xlsxwriter.Workbook("macro.xlsm")
wb.add_vba_project("vbaProject.bin")
ws = wb.add_worksheet("S1")
ws.write("A1", "Macro demo")
ws.insert_button("C2", {"macro": "say_hello", "caption": "Click me", "width": 120, "height": 30})
ws.insert_textbox("E6", "Notes here", {"width": 160, "height": 40})
wb.close()
print("macro.xlsm created")
