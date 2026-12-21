using System.Buffers.Binary;
using System.Collections.Concurrent;
using Ofdrw.Font;

namespace Ofdrw.Converter;

/// <summary>Resolved SFNT font payload returned by a PDF font resolver.</summary>
public sealed record PdfResolvedFont(
    byte[] FontBytes,
    string? FontName = null,
    string? FamilyName = null,
    bool IsDedicatedBoldFace = false,
    bool IsDedicatedItalicFace = false);

/// <summary>Maps PDF font references to embeddable standalone SFNT bytes from a directory or system fonts folder.</summary>
public static class PdfFontResolver
{
    private sealed record Candidate(
        string FileName,
        int FaceIndex,
        string CanonicalFontName,
        string CanonicalFamilyName,
        bool IsDedicatedBold = false,
        bool IsDedicatedItalic = false);

    public static Func<PdfFontReference, PdfResolvedFont?> FromSystemFonts()
    {
        var dirs = new List<string>();
        var sysFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        if (!string.IsNullOrWhiteSpace(sysFonts) && Directory.Exists(sysFonts)) dirs.Add(sysFonts);
        foreach (var extra in new[] { "/usr/share/fonts", "/usr/local/share/fonts" })
            if (Directory.Exists(extra) && !dirs.Contains(extra, StringComparer.OrdinalIgnoreCase)) dirs.Add(extra);
        if (dirs.Count == 0) return static _ => null;
        var resolvers = dirs.Select(FromDirectory).ToArray();
        return fontRef =>
        {
            foreach (var r in resolvers)
            {
                var found = r(fontRef);
                if (found is not null) return found;
            }
            return null;
        };
    }

    public static Func<PdfFontReference, PdfResolvedFont?> FromDirectory(string fontDirectory)
    {
        if (string.IsNullOrWhiteSpace(fontDirectory) || !Directory.Exists(fontDirectory))
            return static _ => null;
        var filesByLower = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var path in Directory.EnumerateFiles(fontDirectory, "*.*", SearchOption.AllDirectories))
            {
                var ext = Path.GetExtension(path);
                if (ext.Equals(".ttf", StringComparison.OrdinalIgnoreCase)
                    || ext.Equals(".ttc", StringComparison.OrdinalIgnoreCase)
                    || ext.Equals(".otf", StringComparison.OrdinalIgnoreCase)
                    || ext.Equals(".otc", StringComparison.OrdinalIgnoreCase))
                {
                    filesByLower.TryAdd(Path.GetFileName(path), path);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return static _ => null;
        }
        var cache = new ConcurrentDictionary<string, PdfResolvedFont?>(StringComparer.OrdinalIgnoreCase);
        return fontRef =>
        {
            if (fontRef is null) return null;
            var key = Normalize(string.IsNullOrWhiteSpace(fontRef.FamilyName) ? fontRef.RawName : fontRef.FamilyName);
            if (key.Length == 0) return null;
            foreach (var candidate in GetCandidates(key, fontRef.IsBold, fontRef.IsItalic))
            {
                if (!filesByLower.TryGetValue(candidate.FileName, out var fullPath)) continue;
                var cacheKey = $"{fullPath}#{candidate.FaceIndex}";
                var resolved = cache.GetOrAdd(cacheKey, _ => LoadCandidate(fullPath, candidate));
                if (resolved is not null) return resolved;
            }
            return null;
        };
    }

    private static PdfResolvedFont? LoadCandidate(string path, Candidate candidate)
    {
        try
        {
            var raw = File.ReadAllBytes(path);
            byte[] sfnt;
            if (raw.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian(raw) == 0x74746366u)
            {
                var collection = SfntFontCollection.Load(raw);
                if (candidate.FaceIndex < 0 || candidate.FaceIndex >= collection.Count) return null;
                sfnt = collection.ExtractFace(candidate.FaceIndex, stripBitmapTables: true);
            }
            else
            {
                sfnt = SfntFontCollection.StripOptionalBitmapTables(raw);
            }
            var parsed = SfntFont.Load(sfnt);
            if (!parsed.CanEmbedOutlines) return null;
            return new PdfResolvedFont(
                sfnt,
                candidate.CanonicalFontName,
                candidate.CanonicalFamilyName,
                candidate.IsDedicatedBold,
                candidate.IsDedicatedItalic);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    private static IEnumerable<Candidate> GetCandidates(string normalizedKey, bool bold, bool italic)
    {
        switch (normalizedKey)
        {
            case "宋体" or "simsun" or "stsong" or "songti" or "song":
                yield return new("simsun.ttc", 0, "宋体", "SimSun");
                yield return new("simsunb.ttf", 0, "宋体", "SimSun");
                yield break;
            case "新宋体" or "nsimsun":
                yield return new("simsun.ttc", 1, "新宋体", "NSimSun");
                yield return new("simsun.ttc", 0, "宋体", "SimSun");
                yield break;
            case "黑体" or "simhei" or "stheiti" or "heiti":
                yield return new("simhei.ttf", 0, "黑体", "SimHei");
                yield break;
            case "楷体" or "kaiti" or "kaitigb2312" or "stkaiti" or "楷体gb2312":
                yield return new("simkai.ttf", 0, "楷体", "KaiTi");
                yield break;
            case "仿宋" or "fangsong" or "fangsonggb2312" or "stfangsong" or "仿宋gb2312":
                yield return new("simfang.ttf", 0, "仿宋", "FangSong");
                yield break;
            case "微软雅黑" or "microsoftyahei" or "msyh":
                if (bold)
                    yield return new("msyhbd.ttc", 0, "微软雅黑", "Microsoft YaHei", IsDedicatedBold: true);
                yield return new("msyh.ttc", 0, "微软雅黑", "Microsoft YaHei");
                yield break;
            case "等线" or "dengxian":
                if (bold)
                    yield return new("Dengb.ttf", 0, "等线", "DengXian", IsDedicatedBold: true);
                yield return new("Deng.ttf", 0, "等线", "DengXian");
                yield break;
            case "arial" or "helvetica":
                if (bold && italic) yield return new("arialbi.ttf", 0, "Arial", "Arial", IsDedicatedBold: true, IsDedicatedItalic: true);
                if (bold) yield return new("arialbd.ttf", 0, "Arial", "Arial", IsDedicatedBold: true);
                if (italic) yield return new("ariali.ttf", 0, "Arial", "Arial", IsDedicatedItalic: true);
                yield return new("arial.ttf", 0, "Arial", "Arial");
                yield break;
            case "timesnewroman" or "timesnewromanps" or "timesnewromanpsmt" or "times":
                if (bold && italic) yield return new("timesbi.ttf", 0, "Times New Roman", "Times New Roman", IsDedicatedBold: true, IsDedicatedItalic: true);
                if (bold) yield return new("timesbd.ttf", 0, "Times New Roman", "Times New Roman", IsDedicatedBold: true);
                if (italic) yield return new("timesi.ttf", 0, "Times New Roman", "Times New Roman", IsDedicatedItalic: true);
                yield return new("times.ttf", 0, "Times New Roman", "Times New Roman");
                yield break;
            case "couriernew" or "couriernewps" or "courier":
                if (bold && italic) yield return new("courbi.ttf", 0, "Courier New", "Courier New", IsDedicatedBold: true, IsDedicatedItalic: true);
                if (bold) yield return new("courbd.ttf", 0, "Courier New", "Courier New", IsDedicatedBold: true);
                if (italic) yield return new("couri.ttf", 0, "Courier New", "Courier New", IsDedicatedItalic: true);
                yield return new("cour.ttf", 0, "Courier New", "Courier New");
                yield break;
        }
    }

    private static string Normalize(string value)
    {
        var chars = new List<char>(value.Length);
        foreach (var ch in value)
        {
            if (ch is ' ' or '_' or '-' or ',' or '\t') continue;
            chars.Add(char.ToLowerInvariant(ch));
        }
        return new string(chars.ToArray());
    }
}
