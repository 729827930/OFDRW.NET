using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Ofdrw.Medical;
using Ofdrw.Packaging;

internal static class M08StreamingZip64Tests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M08: Streaming ZIP64 writer/reader interoperate bidirectionally with System.IO.Compression.ZipArchive", InteropWithBclZipArchive),
        ("M08: Streaming ZIP64 handles 66,000 entries (>65,535 Classic limit) with ZIP64 EOCD/Locator", Over65535EntriesRoundTrip),
        ("M08: Streaming ZIP64 enforces forced headers, SHA-256, GBK names, traversal, duplicate, and zip-bomb guards", SecurityAndClassicPreservation),
        ("M08: OfdHPackager.PackageLargeArchiveStreaming streams file-to-file with §7.4.c large-media advisory", OfdHLargeArchiveStreaming)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static void Refuse(Action action, string msg)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return; }
        throw new Exception(msg);
    }

    static void InteropWithBclZipArchive()
    {
        var payloadA = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("OFDRW.NET ZIP64 streaming payload.\n", 200)));
        var payloadB = new byte[4096];
        RandomNumberGenerator.Fill(payloadB);

        // Direction 1: StreamingZip64Writer (forced ZIP64 headers) -> BCL ZipArchive
        using var ms = new MemoryStream();
        byte[] shaA;
        using (var writer = new StreamingZip64Writer(ms, new Zip64WriteOptions(ForceZip64Headers: true), leaveOpen: true))
        {
            shaA = writer.WriteEntry("Doc_0/a.txt", payloadA).Sha256;
            writer.WriteEntry("Doc_0/Res/b.bin", payloadB, CompressionLevel.NoCompression);
            writer.Finish();
        }
        ms.Position = 0;
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: true))
        {
            Eq(2, zip.Entries.Count);
            using var s = zip.GetEntry("Doc_0/a.txt")!.Open();
            using var copy = new MemoryStream();
            s.CopyTo(copy);
            Yes(copy.ToArray().AsSpan().SequenceEqual(payloadA), "BCL read mismatch for ZIP64 entry a.txt.");
        }

        // Direction 2: StreamingZip64Reader verifies SHA-256 and Classic refusal intact
        ms.Position = 0;
        using (var reader = StreamingZip64Reader.Open(ms, leaveOpen: true))
        {
            Yes(reader.IsZip64Archive, "Expected IsZip64Archive=true.");
            Eq(2, reader.Entries.Count);
            Yes(reader.ComputeEntrySha256("Doc_0/a.txt").AsSpan().SequenceEqual(shaA), "SHA-256 mismatch.");
            Yes(reader.ComputeEntrySha256("Doc_0/Res/b.bin").AsSpan().SequenceEqual(SHA256.HashData(payloadB)), "Stored binary SHA-256 mismatch.");
        }

        // Classic OfdPackage.Open MUST still refuse ZIP64 by default!
        ms.Position = 0;
        Refuse(() => OfdPackage.Open(ms, leaveOpen: true), "Classic OfdPackage.Open must continue rejecting ZIP64.");

        // Direction 3: BCL ZipArchive -> StreamingZip64Reader
        using var ms2 = new MemoryStream();
        using (var zip = new ZipArchive(ms2, ZipArchiveMode.Create, leaveOpen: true))
        {
            var e = zip.CreateEntry("OFD.xml");
            using var s = e.Open();
            s.Write("<OFD/>"u8);
        }
        ms2.Position = 0;
        using (var r2 = StreamingZip64Reader.Open(ms2, leaveOpen: true))
        {
            Eq(1, r2.Entries.Count);
            using var s = r2.OpenEntryStream("OFD.xml");
            using var copy = new MemoryStream();
            s.CopyTo(copy);
            Eq("<OFD/>", Encoding.UTF8.GetString(copy.ToArray()));
        }
    }

    static void Over65535EntriesRoundTrip()
    {
        const int count = 66_000;
        var tmpFile = Path.Combine(Path.GetTempPath(), $"ofdrw-m08-{Guid.NewGuid():N}.zip");
        try
        {
            using (var fs = new FileStream(tmpFile, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var writer = new StreamingZip64Writer(fs, new Zip64WriteOptions(CompressionLevel.NoCompression), leaveOpen: true))
            {
                var one = new[] { (byte)'x' };
                for (var i = 0; i < count; i++)
                    writer.WriteEntry($"p/{i}.t", one, CompressionLevel.NoCompression);
                writer.Finish();
            }

            // Read back with StreamingZip64Reader
            using (var reader = StreamingZip64Reader.Open(tmpFile))
            {
                Yes(reader.IsZip64Archive, "Expected ZIP64 archive for 66,000 entries.");
                Eq(count, reader.Entries.Count);
                using var s = reader.OpenEntryStream($"p/{count - 1}.t");
                Eq((int)'x', s.ReadByte());
            }

            // Verify independent BCL ZipArchive also reads all 66,000 entries cleanly!
            using (var fs = File.OpenRead(tmpFile))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                Eq(count, zip.Entries.Count);
            }
        }
        finally
        {
            if (File.Exists(tmpFile)) File.Delete(tmpFile);
        }
    }

    static void SecurityAndClassicPreservation()
    {
        // Path traversal & duplicate entry rejection on write
        using (var ms = new MemoryStream())
        using (var w = new StreamingZip64Writer(ms))
        {
            Refuse(() => w.WriteEntry("../evil.xml", "x"u8), "Traversal entry must be refused.");
            w.WriteEntry("a.txt", "1"u8);
            Refuse(() => w.WriteEntry("a.txt", "2"u8), "Duplicate entry must be refused.");
        }

        // GBK filename round-trip opt-in
        using (var gbkMs = new MemoryStream())
        {
            using (var w = new StreamingZip64Writer(gbkMs, new Zip64WriteOptions(ForceZip64Headers: true, UseGbkEncoding: true), leaveOpen: true))
            {
                w.WriteEntry("病历/说明.txt", "OK"u8);
                w.Finish();
            }
            gbkMs.Position = 0;
            using var r = StreamingZip64Reader.Open(gbkMs, new Zip64ReadOptions(AllowGbkEncoding: true), leaveOpen: true);
            Eq("病历/说明.txt", r.Entries[0].Name);
        }

        // Zip-bomb compression ratio guard (2 MB of zeros compresses to ~2 KB -> ~1000x ratio)
        using (var bombMs = new MemoryStream())
        {
            using (var w = new StreamingZip64Writer(bombMs, new Zip64WriteOptions(CompressionLevel.SmallestSize, ForceZip64Headers: true), leaveOpen: true))
            {
                w.WriteEntry("bomb.bin", new byte[2 * 1024 * 1024]);
                w.Finish();
            }
            bombMs.Position = 0;
            Refuse(() => StreamingZip64Reader.Open(bombMs, new Zip64ReadOptions(MaxCompressionRatio: 50.0), leaveOpen: true),
                "High-ratio zip-bomb must be rejected.");
        }
    }

    static void OfdHLargeArchiveStreaming()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ofdrw-m08-ofdh-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var src = Path.Combine(dir, "src.ofd");
            var dst = Path.Combine(dir, "dst.ofd");
            using (var fs = File.Create(src))
            using (var w = new StreamingZip64Writer(fs, new Zip64WriteOptions(CompressionLevel.NoCompression)))
            {
                w.WriteEntry("OFD.xml", "<OFD/>"u8);
                w.WriteEntry("Doc_0/Res/video.mp4", new byte[2048], CompressionLevel.NoCompression);
                w.Finish();
            }
            var advisories = OfdHPackager.PackageLargeArchiveStreaming(src, dst, largeMediaAdvisoryBytes: 1024);
            Yes(advisories.Any(a => a.Contains("§7.4.c", StringComparison.Ordinal)), "Expected §7.4.c large media advisory.");
            using var r = StreamingZip64Reader.Open(dst);
            Yes(r.IsZip64Archive, "Expected ZIP64 output archive.");
            Eq(2, r.Entries.Count);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
