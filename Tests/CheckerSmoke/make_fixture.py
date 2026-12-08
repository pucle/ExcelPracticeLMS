import zipfile, shutil, json, re
from openpyxl import Workbook
from openpyxl.chart import BarChart, PieChart, Reference
from openpyxl.chart.label import DataLabelList
from openpyxl.comments import Comment
from openpyxl.formatting.rule import CellIsRule, ColorScaleRule
from openpyxl.styles import PatternFill, Font
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.worksheet.table import Table, TableStyleInfo
from openpyxl.worksheet.filters import AutoFilter, FilterColumn, Filters, SortState, SortCondition
from openpyxl.workbook.protection import WorkbookProtection

wb = Workbook(); ws = wb.active; ws.title = "Data"
ws["A1"] = "Report"; ws["A1"].style = "Title"
ws.append([]); ws.append(["Region","Q1","Q2","Q3"])
rows = [("West",45,120,80),("East",60,95,70),("North",30,110,90),("South",75,60,40),("West",55,130,85),("East",20,90,65),
        ("North",65,70,95),("South",35,100,55),("West",80,85,45),("East",40,75,60)]
for r in rows: ws.append(list(r))
ws["A20"].hyperlink = "https://example.com/report"; ws["A20"] = "Link"
ws["B2"].comment = Comment("Check this value", "Author")
tab = Table(displayName="Table1", ref="A3:D13")
tab.tableStyleInfo = TableStyleInfo(name="TableStyleMedium2", showRowStripes=True, showColumnStripes=False)
tab.autoFilter = AutoFilter(ref="A3:D13")
tab.autoFilter.filterColumn.append(FilterColumn(colId=0, filters=Filters(filter=["West"])))
tab.autoFilter.sortState = SortState(ref="A4:D13", sortCondition=[SortCondition(ref="B4:B13", descending=True)])
ws.add_table(tab)
# sheet props
ws.sheet_properties.tabColor = "92D050"; ws.sheet_view.zoomScale = 120; ws.sheet_view.showGridLines = False
ws.freeze_panes = "B4"
ws.column_dimensions["A"].width = 12.7109375; ws.column_dimensions["E"].hidden = True
ws.row_dimensions[5].height = 30; ws.row_dimensions[6].outlineLevel = 1
ws.protection.sheet = True
# page setup
ws.page_setup.orientation = "landscape"; ws.page_setup.paperSize = 9; ws.page_setup.fitToWidth = 1; ws.page_setup.fitToHeight = 0
ws.sheet_properties.pageSetUpPr.fitToPage = True
ws.page_margins.left = 0.25; ws.page_margins.right = 0.25; ws.page_margins.top = 0.75; ws.page_margins.bottom = 0.75
ws.print_options.horizontalCentered = True; ws.print_options.gridLines = True
ws.print_area = "A1:F20"; ws.print_title_rows = "1:3"
ws.oddFooter.center.text = "Page &P of &N"; ws.oddHeader.center.text = "Quarterly Report"
# conditional formatting + validation
red = PatternFill(bgColor="FFC7CE"); ws.conditional_formatting.add("B4:B13", CellIsRule(operator="lessThan", formula=["50"], fill=red, font=Font(color="9C0006")))
ws.conditional_formatting.add("D4:D13", ColorScaleRule(start_type="min", start_color="FFFFFF", end_type="max", end_color="63BE7B"))
dv = DataValidation(type="whole", operator="between", formula1="0", formula2="1000", allow_blank=True, showErrorMessage=True, errorTitle="Bad value", error="Enter 0-1000", errorStyle="stop")
dv.add("C4:C13"); ws.add_data_validation(dv)
dv2 = DataValidation(type="list", formula1='"Yes,No"', allow_blank=False); dv2.add("D4:D13"); ws.add_data_validation(dv2)
# chart
bc = BarChart(); bc.type = "col"; bc.grouping = "clustered"; bc.title = "Sales by Region"; bc.x_axis.title = "Region"; bc.y_axis.title = "Amount"
bc.add_data(Reference(ws, min_col=2, min_row=3, max_col=4, max_row=13), titles_from_data=True)
bc.set_categories(Reference(ws, min_col=1, min_row=4, max_row=13)); bc.legend.position = "b"
bc.dataLabels = DataLabelList(); bc.dataLabels.showVal = True
ws.add_chart(bc, "H3")
# sheet Pie
wp = wb.create_sheet("Pie"); wp.append(["Item","Qty"]); [wp.append(r) for r in (("A",5),("B",7),("C",3))]
pc = PieChart(); pc.title = "Share"; pc.add_data(Reference(wp, min_col=2, min_row=1, max_row=4), titles_from_data=True); pc.set_categories(Reference(wp, min_col=1, min_row=2, max_row=4)); wp.add_chart(pc, "D2")
wp.sheet_view.view = "pageLayout"
# sheet Secret
w3 = wb.create_sheet("Secret"); w3.sheet_state = "hidden"; w3.append(["a","b","c"]); w3.append([1,2,3]); w3.auto_filter.ref = "A1:C2"
wb.properties.title = "Quarterly Report"; wb.properties.creator = "Phuc"; wb.properties.subject = "Practice"
wb.calculation.calcMode = "manual"; wb.security = WorkbookProtection(lockStructure=True)
wb.save("base.xlsx")

# ---- bơm thêm các part mà openpyxl không tạo: sparkline, pivot, connections, model, slicer, macro ----
zin = zipfile.ZipFile("base.xlsx"); files = {n: zin.read(n) for n in zin.namelist()}; zin.close()
sheet1 = "xl/worksheets/sheet1.xml"
spark = ('<extLst><ext uri="{05C60535-1F16-4fd2-B633-F4F36F0B64E0}" xmlns:x14="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main">'
         '<x14:sparklineGroups xmlns:xm="http://schemas.microsoft.com/office/excel/2006/main"><x14:sparklineGroup type="column" markers="1">'
         '<x14:sparklines><x14:sparkline><xm:f>Data!B4:D4</xm:f><xm:sqref>F4</xm:sqref></x14:sparkline></x14:sparklines>'
         '</x14:sparklineGroup></x14:sparklineGroups></ext></extLst>')
files[sheet1] = files[sheet1].decode().replace("</worksheet>", spark + "</worksheet>").encode()
rels1 = "xl/worksheets/_rels/sheet1.xml.rels"
files[rels1] = files[rels1].decode().replace("</Relationships>",
   '<Relationship Id="rIdPv" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotTable" Target="../pivotTables/pivotTable1.xml"/></Relationships>').encode()
files["xl/pivotTables/pivotTable1.xml"] = ('<pivotTableDefinition xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" name="PivotTable1" cacheId="1" dataCaption="Values" compact="0" outline="0">'
  '<location ref="J3:K8" firstHeaderRow="1" firstDataRow="1" firstDataCol="1"/>'
  '<pivotFields count="4"><pivotField axis="axisRow" showAll="0"/><pivotField dataField="1" showAll="0"/><pivotField showAll="0"/><pivotField showAll="0"/></pivotFields>'
  '<rowFields count="1"><field x="0"/></rowFields><dataFields count="1"><dataField name="Average of Q1" fld="1" subtotal="average" baseField="0" baseItem="0"/></dataFields>'
  '<pivotTableStyleInfo name="PivotStyleLight16"/></pivotTableDefinition>').encode()
files["xl/pivotTables/_rels/pivotTable1.xml.rels"] = ('<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" '
  'Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/pivotCacheDefinition" Target="../pivotCache/pivotCacheDefinition1.xml"/></Relationships>').encode()
files["xl/pivotCache/pivotCacheDefinition1.xml"] = ('<pivotCacheDefinition xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cacheSource type="worksheet"><worksheetSource ref="A3:D13" sheet="Data"/></cacheSource>'
  '<cacheFields count="4"><cacheField name="Region"/><cacheField name="Q1"/><cacheField name="Q2"/><cacheField name="Q3"/></cacheFields></pivotCacheDefinition>').encode()
files["xl/connections.xml"] = ('<connections xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><connection id="1" name="Query - Accessories" type="5"><dbPr connection="Provider=Microsoft.Mashup.OleDb.1;Location=Accessories" command="SELECT * FROM [Accessories]"/></connection>'
  '<connection id="2" name="ThisWorkbookDataModel" type="5"><dbPr connection="Data Model" command="Model"/></connection></connections>').encode()
files["xl/model/item.data"] = b"model"
files["xl/slicers/slicer1.xml"] = b'<slicers xmlns="http://schemas.microsoft.com/office/spreadsheetml/2009/9/main"><slicer name="Region" cache="Slicer_Region" caption="Region"/></slicers>'
files["xl/vbaProject.bin"] = b"\xd0\xcf\x11\xe0 Module=Module1 Sub FormatReport() End Sub"
with zipfile.ZipFile("test.xlsx", "w", zipfile.ZIP_DEFLATED) as z:
    for n, d in files.items(): z.writestr(n, d)
open("out.csv", "w").write("a,b\n1,2\n")
import os
os.makedirs("out", exist_ok=True)

P = lambda **k: k
checks = []
def add(type, hint=None, **k): d = dict(type=type, **k); d.update({"hint": "FAIL"} if hint == "FAIL" else {}); checks.append(d)
# sheetProperty
add("sheetProperty", sheet="Data", property="state", value="visible"); add("sheetProperty", sheet="Secret", property="state", value="hidden")
add("sheetProperty", sheet="Data", property="state", value="hidden", hint="FAIL")
add("sheetProperty", sheet="Data", property="tabColor", value="92D050"); add("sheetProperty", sheet="Data", property="zoom", value="120")
add("sheetProperty", sheet="Data", property="showGridlines", value="false"); add("sheetProperty", sheet="Data", property="showGridlines", hint="FAIL")
add("sheetProperty", sheet="Data", property="freezeRows", value="3"); add("sheetProperty", sheet="Data", property="freezeColumns", value="1")
add("sheetProperty", sheet="Data", property="columnWidth", cell="A1", value="12"); add("sheetProperty", sheet="Data", property="columnWidth", cell="A1", value="20", hint="FAIL")
add("sheetProperty", sheet="Data", property="columnHidden", cell="E1"); add("sheetProperty", sheet="Data", property="columnHidden", cell="B1", hint="FAIL")
add("sheetProperty", sheet="Data", property="rowHeight", cell="A5", value="30"); add("sheetProperty", sheet="Data", property="rowOutline", cell="A6", value="1")
add("sheetProperty", sheet="Data", property="protected"); add("sheetProperty", sheet="Pie", property="view", value="pageLayout")
add("sheetProperty", sheet="Secret", property="autoFilter", value="A1:C2"); add("sheetProperty", sheet="Data", property="hasComments")
add("sheetProperty", sheet="Pie", property="index", value="2")
# pageSetup
for prop, val in [("orientation","landscape"),("paperSize","a4"),("fitToPage","true"),("fitToWidth","1"),("fitToHeight","0"),("marginPreset","narrow"),
                  ("centerHorizontally","true"),("printGridlines","true"),("printArea","A1:F20"),("printTitleRows","1:3"),("footer","Page"),("header","Quarterly"),
                  ("pageNumber","true"),("centerVertically","false"),("differentFirstPage","false")]:
    add("pageSetup", sheet="Data", property=prop, value=val)
add("pageSetup", sheet="Data", property="orientation", value="portrait", hint="FAIL"); add("pageSetup", sheet="Data", property="printArea", value="A1:B2", hint="FAIL")
# workbookProperty
for prop, val in [("title","Quarterly Report"),("author","Phuc"),("subject","~Prac"),("calcMode","manual"),("structureProtected","true"),("sheetCount","3"),
                  ("sheetOrder","Data;Pie;Secret"),("hasMacros","true"),("hasDataModel","true"),("hasExternalLinks","false"),("iterate","false")]:
    add("workbookProperty", property=prop, value=val)
add("workbookProperty", property="title", value="Other", hint="FAIL")
# tableProperty
for prop, val in [("count","1"),("name","Table1"),("style","TableStyleMedium2"),("bandedRows","true"),("bandedColumns","false"),("totalsRow","false"),
                  ("headerRow","true"),("filterButton","true"),("columnCount","4"),("hasColumn","Q2"),("filter","Region=West"),("sort","Q1:desc"),("sortCount","1"),("filteractive","true")]:
    add("tableProperty", sheet="Data", property=prop, value=val)
add("tableProperty", sheet="Data", property="sort", value="Q1:asc", hint="FAIL"); add("tableProperty", sheet="Data", property="filter", value="Region=East", hint="FAIL")
add("tableProperty", sheet="Data", target="Table1", property="style", value="TableStyleLight2", hint="FAIL"); add("tableProperty", sheet="Data", range="A3:D13", property="name", value="Table1")
# chartProperty
for prop, val in [("count","1"),("type","column"),("title","Sales by Region"),("hasTitle","true"),("legend","bottom"),("hasLegend","true"),("dataLabels","true"),
                  ("axisTitleCategory","Region"),("axisTitleValue","Amount"),("majorGridlines","true"),("seriesCount","3"),("seriesName","Q2"),("seriesRef","$B$4:$B$13"),
                  ("seriesOrientation","columns"),("trendline","false"),("secondaryAxis","false"),("position","H3"),("onChartSheet","false")]:
    add("chartProperty", sheet="Data", property=prop, value=val)
add("chartProperty", sheet="Data", property="type", value="bar", hint="FAIL"); add("chartProperty", sheet="Data", property="trendline", hint="FAIL")
add("chartProperty", sheet="Data", property="altText", hint="FAIL"); add("chartProperty", sheet="Pie", property="type", value="pie"); add("chartProperty", property="type", value="pie")
add("chartProperty", sheet="Data", property="legend", value="right", hint="FAIL"); add("chartProperty", sheet="Data", target="Sales", chartType="column", property="seriesCount", value="3")
add("chartProperty", sheet="Data", target="Nothing", property="type", value="column", hint="FAIL")
# conditionalFormat
add("conditionalFormat", sheet="Data", range="B4:B13", property="exists"); add("conditionalFormat", sheet="Data", range="B4:B13", property="operator", value="lessThan")
add("conditionalFormat", sheet="Data", range="B4:B13", property="dxfFill", value="FFC7CE"); add("conditionalFormat", sheet="Data", range="B4:B13", property="dxfFontColor", value="9C0006")
add("conditionalFormat", sheet="Data", range="D4:D13", property="colorScale", value="2"); add("conditionalFormat", sheet="Data", range="B4:B13", property="ruleCount", value="1")
add("conditionalFormat", sheet="Data", range="B4:B13", property="iconSet", value="3Arrows", hint="FAIL"); add("conditionalFormat", sheet="Data", range="A1:A2", property="exists", hint="FAIL")
add("conditionalFormat", sheet="Data", range="A1:A2", property="exists", value="false"); add("conditionalFormat", sheet="Data", range="B4:B13", property="formula", value="50")
# dataValidation
for prop, val in [("type","whole"),("operator","between"),("formula1","0"),("formula2","1000"),("allowBlank","true"),("errorTitle","Bad value"),("errorStyle","stop"),("errorMessage","~0-1000")]:
    add("dataValidation", sheet="Data", range="C4:C13", property=prop, value=val)
add("dataValidation", sheet="Data", range="D4:D13", property="type", value="list"); add("dataValidation", sheet="Data", range="D4:D13", property="formula1", value="Yes,No")
add("dataValidation", sheet="Data", range="C4:C13", property="type", value="decimal", hint="FAIL")
# externalData / packagePart / macro / sparkline / pivot / file
add("externalData", property="query", value="Accessories"); add("externalData", property="dataModel"); add("externalData", property="connection", value="ThisWorkbook")
add("externalData", property="externalLink", value="false"); add("externalData", property="query", value="Nope", hint="FAIL"); add("externalData", property="connectionCount", value="2")
add("packagePart", expected="xl/slicers/"); add("packagePart", expected="xl/timelines/", value="false"); add("packagePart", expected="xl/slicers/", hint="FAIL", property="count", value="5")
add("packagePart", expected="xl/slicers/slicer", property="contains", accept=["caption=\"Region\""])
add("macroExists", expected="FormatReport"); add("macroExists"); add("macroExists", expected="NoSuchMacro", hint="FAIL")
add("sparkline", sheet="Data"); add("sparkline", sheet="Data", property="type", value="column"); add("sparkline", sheet="Data", property="location", value="F4")
add("sparkline", sheet="Data", property="markers"); add("sparkline", sheet="Data", property="high", hint="FAIL"); add("sparkline", sheet="Data", property="dataRange", value="B4:D4")
for prop, val in [("count","1"),("rowField","Region"),("valueField","Average of Q1"),("summary","Q1=average"),("location","J3"),("style","PivotStyleLight16"),
                  ("source","Data"),("layout","tabular"),("slicerCount","1"),("slicer","Region")]:
    add("pivotProperty", sheet="Data", property=prop, value=val)
add("pivotProperty", sheet="Data", property="summary", value="Q1=sum", hint="FAIL"); add("pivotProperty", sheet="Data", property="calculatedField", hint="FAIL")
add("pivotProperty", property="rowField", value="Q3", hint="FAIL")
add("fileExists", expected="{files}/out.csv"); add("fileExists", expected="{files}/out.csv", property="contains", accept=["a,b", "1,2"])
add("fileExists", expected="{files}/none.csv", hint="FAIL"); add("fileExists", expected="{files}/none.csv", value="false"); add("fileExists", expected="{files}/out.csv", property="minSize", value="3")
json.dump(checks, open("checks.json", "w"))
print(len(checks), "checks")
