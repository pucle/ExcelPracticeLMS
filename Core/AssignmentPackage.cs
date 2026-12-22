using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ExamEngine;

/// <summary>Thông tin LMS đi kèm gói giao bài: nơi nộp bài và mã xác thực.</summary>
public sealed class LmsInfo
{
    public string ServerUrl { get; set; } = "";
    public string AssignmentId { get; set; } = "";
    /// <summary>URL nhận bài nộp (POST multipart). Trống = không tự nộp, học viên lưu file .zip và nộp tay.</summary>
    public string SubmitUrl { get; set; } = "";
    public string Token { get; set; } = "";
    public string Title { get; set; } = "";
    public string DueAt { get; set; } = "";
    public int Version { get; set; } = 1;
    public int MaxAttempts { get; set; }
}

public sealed class PackageFile { public string Name { get; set; } = ""; public string Sha256 { get; set; } = ""; }

public sealed class PackageManifest
{
    public int Schema { get; set; } = 1;
    public string ExamId { get; set; } = "";
    public string Title { get; set; } = "";
    public int Version { get; set; } = 1;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<PackageFile> Files { get; set; } = new();
    public LmsInfo? Lms { get; set; }
    public string KeyId { get; set; } = "";
    public string Signature { get; set; } = "";
}

public sealed class OpenedPackage
{
    public PackageManifest Manifest { get; init; } = new();
    public string ExamPath { get; init; } = "";
    public bool Signed { get; init; }
    public bool Trusted { get; init; }
}

/// <summary>
/// Gói giao bài (.mospractice, tương thích ngược .expractice): đề + file mẫu + thông tin LMS, có mã băm từng file và chữ ký ECDSA P-256 (tuỳ chọn) để học viên không sửa được đề.
/// </summary>
public static class AssignmentPackage
{
    public const string Ext = ".mospractice";
    public const string LegacyExt = ".expractice";
    public static bool IsPackageFile(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (path.EndsWith(Ext, StringComparison.OrdinalIgnoreCase) || path.EndsWith(LegacyExt, StringComparison.OrdinalIgnoreCase));
    const string ManifestName = "manifest.json";

    public static (string privatePem, string publicPem) GenerateKeyPair()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ec.ExportPkcs8PrivateKeyPem(), ec.ExportSubjectPublicKeyInfoPem());
    }

    public static string KeyIdOf(string publicPem)
    {
        using var ec = ECDsa.Create();
        ec.ImportFromPem(publicPem);
        return Convert.ToHexString(SHA256.HashData(ec.ExportSubjectPublicKeyInfo())).Substring(0, 16).ToLowerInvariant();
    }

    static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();

    static byte[] CanonicalManifest(PackageManifest m)
    {
        var copy = JsonSerializer.Deserialize<PackageManifest>(JsonSerializer.Serialize(m, ExamJson.Write), ExamJson.Read)!;
        copy.Signature = "";
        return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(copy, ExamJson.Write));
    }

    /// <summary>Tạo gói từ file đề (.json): kèm các file mẫu xlsx/xlsm mà project tham chiếu (cùng thư mục với đề).</summary>
    public static PackageManifest Create(string outPath, string examJsonPath, LmsInfo? lms = null, string? privateKeyPem = null)
    {
        var exam = Exam.Load(examJsonPath);
        var dir = Path.GetDirectoryName(Path.GetFullPath(examJsonPath))!;
        var files = new List<(string name, string path)> { ("exam.json", examJsonPath) };
        foreach (var t in exam.Projects.Where(p => p.Workbook == null && !string.IsNullOrWhiteSpace(p.Template)).Select(p => p.Template).Distinct())
        {
            var tp = Path.Combine(dir, t);
            if (!File.Exists(tp)) throw new FileNotFoundException("Thiếu file mẫu của đề: " + tp);
            files.Add((Path.GetFileName(t), tp));
        }
        var m = new PackageManifest { ExamId = exam.Id, Title = exam.TitleL(), Lms = lms, Version = lms?.Version ?? 1 };
        foreach (var (name, path) in files) m.Files.Add(new PackageFile { Name = name, Sha256 = Hex(SHA256.HashData(File.ReadAllBytes(path))) });
        if (!string.IsNullOrWhiteSpace(privateKeyPem))
        {
            using var ec = ECDsa.Create();
            ec.ImportFromPem(privateKeyPem);
            m.KeyId = KeyIdOf(ec.ExportSubjectPublicKeyInfoPem());
            m.Signature = Convert.ToBase64String(ec.SignData(CanonicalManifest(m), HashAlgorithmName.SHA256));
        }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
        if (File.Exists(outPath)) File.Delete(outPath);
        using var fs = File.Create(outPath);
        using var z = new ZipArchive(fs, ZipArchiveMode.Create);
        foreach (var (name, path) in files)
        {
            var e = z.CreateEntry(name, CompressionLevel.Optimal);
            using var es = e.Open();
            using var src = File.OpenRead(path);
            src.CopyTo(es);
        }
        var me = z.CreateEntry(ManifestName, CompressionLevel.Optimal);
        using (var w = new StreamWriter(me.Open(), new UTF8Encoding(false))) w.Write(JsonSerializer.Serialize(m, ExamJson.Write));
        return m;
    }

    /// <summary>Giải nén gói vào destDir (file đề đổi tên thành &lt;examId&gt;.json), kiểm tra mã băm và chữ ký.</summary>
    public static OpenedPackage Open(string packagePath, string destDir, IEnumerable<string>? trustedPublicKeys, out List<string> issues)
    {
        issues = new List<string>();
        Directory.CreateDirectory(destDir);
        PackageManifest manifest;
        var temp = new Dictionary<string, byte[]>();
        using (var z = ZipFile.OpenRead(packagePath))
        {
            var me = z.GetEntry(ManifestName) ?? throw new InvalidDataException("Không phải gói giao bài (thiếu manifest.json).");
            using (var r = new StreamReader(me.Open())) manifest = JsonSerializer.Deserialize<PackageManifest>(r.ReadToEnd(), ExamJson.Read) ?? throw new InvalidDataException("manifest.json không đọc được.");
            foreach (var e in z.Entries.Where(e => e.FullName != ManifestName && !string.IsNullOrEmpty(e.Name)))
            {
                using var es = e.Open(); using var ms = new MemoryStream(); es.CopyTo(ms);
                temp[Path.GetFileName(e.FullName)] = ms.ToArray();      // phẳng hoá tên: chặn zip-slip
            }
        }
        foreach (var f in manifest.Files)
        {
            if (!temp.TryGetValue(f.Name, out var data)) { issues.Add("Thiếu file trong gói: " + f.Name); continue; }
            if (!string.Equals(Hex(SHA256.HashData(data)), f.Sha256, StringComparison.OrdinalIgnoreCase)) issues.Add("File đã bị thay đổi: " + f.Name);
        }
        bool signed = !string.IsNullOrEmpty(manifest.Signature), trusted = false;
        if (signed)
        {
            foreach (var pem in trustedPublicKeys ?? Enumerable.Empty<string>())
            {
                try
                {
                    using var ec = ECDsa.Create();
                    ec.ImportFromPem(pem);
                    if (ec.VerifyData(CanonicalManifest(manifest), Convert.FromBase64String(manifest.Signature), HashAlgorithmName.SHA256)) { trusted = true; break; }
                }
                catch { /* khoá hỏng: thử khoá khác */ }
            }
            if (!trusted) issues.Add("Chữ ký không khớp với khoá tin cậy nào (đề có thể bị sửa hoặc do người lạ phát).");
        }
        if (issues.Any(i => i.StartsWith("Thiếu") || i.StartsWith("File đã bị"))) throw new InvalidDataException(string.Join("\n", issues));

        var examPath = "";
        foreach (var (name, data) in temp)
        {
            var target = name == "exam.json" ? ExamLibrary.Sanitize(manifest.ExamId) + ".json" : name;
            var full = Path.Combine(destDir, target);
            File.WriteAllBytes(full, data);
            if (name == "exam.json") examPath = full;
        }
        if (examPath == "") throw new InvalidDataException("Gói không chứa exam.json.");
        return new OpenedPackage { Manifest = manifest, ExamPath = examPath, Signed = signed, Trusted = trusted };
    }
}
