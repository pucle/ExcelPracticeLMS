namespace ExamEngine;

/// <summary>Dựng file .xlsx mẫu từ WorkbookSpec trong đề (ghi XML thuần, không phụ thuộc thư viện ngoài).</summary>
public static class WorkbookBuilder
{
    public static void Build(WorkbookSpec spec, string path, IEnumerable<FileSpec>? files = null)
    {
        XlsxWriter.Write(spec, path);
        WorkbookDecorator.Apply(path, spec, files);       // chart, conditional formatting, validation, comment, in ấn...
    }
}
