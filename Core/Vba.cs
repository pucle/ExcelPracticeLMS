using System.Text;
using System.Text.RegularExpressions;

namespace ExamEngine;

public sealed record VbaModule(string Name, string StreamName, bool IsDocument, string Code);
public sealed record VbaProcedure(string Module, string Name, string Kind);

/// <summary>
/// Đọc dự án VBA trong vbaProject.bin: mở file OLE (CFB), giải nén theo MS-OVBA, lấy mã nguồn từng module.
/// Dùng để chấm tên Sub/Function, nội dung macro. Không thực thi mã.
/// </summary>
public static class Vba
{
    // ============================ CFB (Compound File Binary) ============================
    sealed class Cfb
    {
        readonly byte[] _d;
        readonly int _secSize, _miniSecSize, _miniCutoff;
        readonly List<int> _fat = new();
        readonly List<int> _miniFat = new();
        byte[] _miniStream = Array.Empty<byte>();
        public readonly List<Entry> Entries = new();

        public sealed class Entry
        {
            public string Name = "";
            public int Type, Left, Right, Child, Start;
            public long Size;
            public int Index;
        }

        public Cfb(byte[] data)
        {
            _d = data;
            if (data.Length < 512 || BitConverter.ToUInt64(data, 0) != 0xE11AB1A1E011CFD0UL) throw new InvalidDataException("Không phải file OLE (vbaProject.bin).");
            _secSize = 1 << BitConverter.ToUInt16(data, 30);
            _miniSecSize = 1 << BitConverter.ToUInt16(data, 32);
            _miniCutoff = BitConverter.ToInt32(data, 56);
            int dirStart = BitConverter.ToInt32(data, 48);
            int miniFatStart = BitConverter.ToInt32(data, 60);
            int difatStart = BitConverter.ToInt32(data, 68);
            int difatCount = BitConverter.ToInt32(data, 72);

            var fatSectors = new List<int>();
            for (int i = 0; i < 109; i++)
            {
                int s = BitConverter.ToInt32(data, 76 + i * 4);
                if (s >= 0) fatSectors.Add(s);
            }
            int next = difatStart;
            for (int k = 0; k < difatCount && next >= 0; k++)
            {
                int off = SectorOffset(next);
                int per = _secSize / 4 - 1;
                for (int i = 0; i < per; i++)
                {
                    int s = BitConverter.ToInt32(data, off + i * 4);
                    if (s >= 0) fatSectors.Add(s);
                }
                next = BitConverter.ToInt32(data, off + per * 4);
            }
            foreach (var fs in fatSectors)
            {
                int off = SectorOffset(fs);
                for (int i = 0; i < _secSize / 4; i++) _fat.Add(BitConverter.ToInt32(data, off + i * 4));
            }

            var dir = ReadChain(dirStart, long.MaxValue);
            for (int i = 0; i + 128 <= dir.Length; i += 128)
            {
                int nameLen = BitConverter.ToUInt16(dir, i + 64);
                Entries.Add(new Entry
                {
                    Index = i / 128,
                    Name = nameLen >= 2 ? Encoding.Unicode.GetString(dir, i, Math.Min(nameLen, 64) - 2) : "",
                    Type = dir[i + 66],
                    Left = BitConverter.ToInt32(dir, i + 68),
                    Right = BitConverter.ToInt32(dir, i + 72),
                    Child = BitConverter.ToInt32(dir, i + 76),
                    Start = BitConverter.ToInt32(dir, i + 116),
                    Size = BitConverter.ToUInt32(dir, i + 120)
                });
            }

            if (miniFatStart >= 0)
            {
                var mf = ReadChain(miniFatStart, long.MaxValue);
                for (int i = 0; i + 4 <= mf.Length; i += 4) _miniFat.Add(BitConverter.ToInt32(mf, i));
            }
            var root = Entries.FirstOrDefault(e => e.Type == 5);
            if (root != null && root.Start >= 0) _miniStream = ReadChain(root.Start, root.Size);
        }

        int SectorOffset(int sector) => (sector + 1) * _secSize;

        byte[] ReadChain(int start, long size)
        {
            using var ms = new MemoryStream();
            int s = start, guard = 0;
            while (s >= 0 && s < _fat.Count + 1 && guard++ < 1_000_000)
            {
                int off = SectorOffset(s);
                if (off + _secSize > _d.Length) break;
                ms.Write(_d, off, _secSize);
                if (s >= _fat.Count) break;
                s = _fat[s];
                if (ms.Length >= size && size != long.MaxValue) break;
            }
            var arr = ms.ToArray();
            return size == long.MaxValue || arr.Length <= size ? arr : arr.AsSpan(0, (int)size).ToArray();
        }

        byte[] ReadMini(int start, long size)
        {
            using var ms = new MemoryStream();
            int s = start, guard = 0;
            while (s >= 0 && s < _miniFat.Count + 1 && guard++ < 1_000_000)
            {
                int off = s * _miniSecSize;
                if (off + _miniSecSize > _miniStream.Length) break;
                ms.Write(_miniStream, off, _miniSecSize);
                if (s >= _miniFat.Count) break;
                s = _miniFat[s];
            }
            var arr = ms.ToArray();
            return arr.Length <= size ? arr : arr.AsSpan(0, (int)size).ToArray();
        }

        public byte[] ReadStream(Entry e) => e.Size < _miniCutoff ? ReadMini(e.Start, e.Size) : ReadChain(e.Start, e.Size);

        public Entry? Find(string path)
        {
            var cur = Entries.FirstOrDefault(e => e.Type == 5);
            foreach (var part in path.Split('/'))
            {
                if (cur == null) return null;
                cur = FindChild(cur.Child, part);
            }
            return cur;
        }

        Entry? FindChild(int idx, string name)
        {
            var stack = new Stack<int>();
            var seen = new HashSet<int>();
            if (idx >= 0) stack.Push(idx);
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                if (i < 0 || i >= Entries.Count || !seen.Add(i)) continue;
                var e = Entries[i];
                if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) return e;
                stack.Push(e.Left);
                stack.Push(e.Right);
            }
            return null;
        }
    }

    // ============================ MS-OVBA: giải nén ============================
    public static byte[] Decompress(byte[] data, int start = 0)
    {
        if (start >= data.Length || data[start] != 1) throw new InvalidDataException("Dữ liệu VBA nén không hợp lệ.");
        var output = new List<byte>(data.Length * 3);
        int pos = start + 1;
        while (pos + 1 < data.Length)
        {
            int header = data[pos] | (data[pos + 1] << 8);
            int size = (header & 0x0FFF) + 3;
            bool compressed = ((header >> 15) & 1) == 1;
            int chunkEnd = Math.Min(pos + size, data.Length);
            int chunkOutStart = output.Count;
            pos += 2;
            if (!compressed)
            {
                int n = Math.Min(4096, data.Length - pos);
                for (int i = 0; i < n; i++) output.Add(data[pos + i]);
                pos += n;
                continue;
            }
            while (pos < chunkEnd)
            {
                int flags = data[pos++];
                for (int bit = 0; bit < 8 && pos < chunkEnd; bit++)
                {
                    if (((flags >> bit) & 1) == 0) { output.Add(data[pos++]); continue; }
                    if (pos + 1 >= chunkEnd + 1) break;
                    int token = data[pos] | (data[pos + 1] << 8);
                    pos += 2;
                    int diff = output.Count - chunkOutStart;
                    int bitCount = 4;
                    while ((1 << bitCount) < diff) bitCount++;
                    int lengthMask = 0xFFFF >> bitCount;
                    int length = (token & lengthMask) + 3;
                    int offset = ((token & ~lengthMask & 0xFFFF) >> (16 - bitCount)) + 1;
                    int from = output.Count - offset;
                    if (from < 0) throw new InvalidDataException("Token sao chép VBA không hợp lệ.");
                    for (int i = 0; i < length; i++) output.Add(output[from + i]);
                }
            }
            pos = chunkEnd;
        }
        return output.ToArray();
    }

    // ============================ đọc dự án ============================
    public static List<VbaModule> Read(byte[] vbaProjectBin)
    {
        var cfb = new Cfb(vbaProjectBin);
        var dirEntry = cfb.Find("VBA/dir") ?? throw new InvalidDataException("Không thấy VBA/dir trong dự án VBA.");
        var dir = Decompress(cfb.ReadStream(dirEntry));

        var modules = new List<VbaModule>();
        string? name = null, streamName = null;
        uint offset = 0;
        bool isDoc = false;
        int p = 0;
        while (p + 6 <= dir.Length)
        {
            int id = BitConverter.ToUInt16(dir, p);
            int size = BitConverter.ToInt32(dir, p + 2);
            p += 6;
            if (id == 0x0009) { p += 6; continue; }                // PROJECTVERSION: Reserved(4) + Major(4) + Minor(2)
            if (size < 0 || p + size > dir.Length) break;
            switch (id)
            {
                case 0x0019: name = Encoding.Latin1.GetString(dir, p, size); break;
                case 0x001A: streamName = Encoding.Latin1.GetString(dir, p, size); break;
                case 0x0031: offset = BitConverter.ToUInt32(dir, p); break;
                case 0x0021: isDoc = false; break;
                case 0x0022: isDoc = true; break;
                case 0x002B:
                    if (name != null)
                    {
                        var se = cfb.Find("VBA/" + (streamName ?? name));
                        string code = "";
                        if (se != null)
                        {
                            try { code = Encoding.Latin1.GetString(Decompress(cfb.ReadStream(se), (int)offset)); }
                            catch { code = ""; }
                        }
                        modules.Add(new VbaModule(name, streamName ?? name, isDoc, code));
                    }
                    name = streamName = null; offset = 0; isDoc = false;
                    break;
            }
            p += size;
        }
        return modules;
    }

    static readonly Regex ProcRe = new(@"^\s*(?:(?:Public|Private|Friend)\s+)?(?:Static\s+)?(Sub|Function)\s+([A-Za-z_]\w*)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public static List<VbaProcedure> Procedures(IEnumerable<VbaModule> modules)
    {
        var list = new List<VbaProcedure>();
        foreach (var m in modules)
        {
            var code = string.Join("\n", m.Code.Replace("\r", "").Split('\n').Where(l => !l.TrimStart().StartsWith("'")));
            foreach (Match x in ProcRe.Matches(code)) list.Add(new VbaProcedure(m.Name, x.Groups[2].Value, x.Groups[1].Value));
        }
        return list;
    }
}
