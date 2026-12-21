using System.Buffers.Binary;
using System.Text;

namespace Ofdrw.Medical;

/// <summary>Result of byte-level audio/video container and codec header inspection per GB/T 48666-2026 §7.2.e/f.</summary>
/// <param name="IsValid">True when the container structure, codecs, extension, and expected media kind all pass checks.</param>
/// <param name="DetectedContainer">Detected container identifier (<c>MP4</c>, <c>WAV</c>, <c>MP3</c>, <c>FLAC</c>, <c>OGG</c>, or <c>UNKNOWN</c>).</param>
/// <param name="MediaKind">Inferred media kind (<c>Video</c>, <c>Audio</c>, or <c>Unknown</c>).</param>
/// <param name="Codecs">List of codec identifiers discovered inside the container header.</param>
/// <param name="Summary">Human-readable inspection summary.</param>
/// <param name="Issues">Detailed compliance or structural issues found during inspection.</param>
public sealed record OfdHMediaInspectionResult(
    bool IsValid,
    string DetectedContainer,
    string MediaKind,
    IReadOnlyList<string> Codecs,
    string Summary,
    IReadOnlyList<string> Issues);

/// <summary>
/// Pure managed, bounded byte-level container and codec header inspector for OFD-H audio/video assets
/// (GB/T 48666-2026 §7.2.e/f). Validates real container signatures and codec identifiers rather than
/// trusting file extensions alone, without throwing unhandled exceptions on malformed or truncated inputs.
/// </summary>
public static class OfdHMediaInspector
{
    private const int MaxMp4Depth = 16;
    private const int MaxMp4Boxes = 512;
    private const int MaxStsdEntries = 64;
    private const int MaxRiffChunks = 256;
    private const int MaxMp3ScanWindow = 4096;

    private static readonly HashSet<string> AllowedMp4VideoCodecs = new(StringComparer.Ordinal)
    {
        "avc1", "avc3", "hvc1", "hev1", "mp4v"
    };

    private static readonly HashSet<string> AllowedMp4AudioCodecs = new(StringComparer.Ordinal)
    {
        "mp4a"
    };

    private static readonly HashSet<string> TopLevelMp4Boxes = new(StringComparer.Ordinal)
    {
        "ftyp", "moov", "mdat", "free", "wide", "skip"
    };

    private static readonly HashSet<string> ContainerMp4Boxes = new(StringComparer.Ordinal)
    {
        "moov", "trak", "mdia", "minf", "stbl"
    };

    /// <summary>Inspects raw audio/video bytes and optionally cross-checks against expected OFD media type and filename extension.</summary>
    /// <param name="bytes">Raw container bytes to inspect.</param>
    /// <param name="expectedMediaType">Optional OFD <c>MultiMedia/@Type</c> (<c>Audio</c> or <c>Video</c>).</param>
    /// <param name="fileName">Optional relative path or filename used to detect disguised extensions.</param>
    /// <returns>An <see cref="OfdHMediaInspectionResult"/> describing container validity, codecs, and any issues.</returns>
    public static OfdHMediaInspectionResult Inspect(ReadOnlySpan<byte> bytes, string? expectedMediaType = null, string? fileName = null)
    {
        if (bytes.Length == 0)
            return Invalid("UNKNOWN", "Unknown", [], "媒体数据为空。");

        var ext = NormalizeExtension(fileName);
        OfdHMediaInspectionResult core;

        if (LooksLikeMp4(bytes))
            core = InspectMp4(bytes);
        else if (LooksLikeWav(bytes))
            core = InspectWav(bytes);
        else if (LooksLikeFlac(bytes))
            core = InspectFlac(bytes);
        else if (LooksLikeOgg(bytes))
            core = InspectOgg(bytes);
        else if (LooksLikeMp3(bytes))
            core = InspectMp3(bytes);
        else if (ext is "MP4" or "M4A")
            return Invalid("UNKNOWN", "Unknown", [], $"文件声明为 .{ext.ToLowerInvariant()}，但头部不符合 MP4/ISO BMFF 容器签名（疑似伪装或损坏文件）。");
        else if (ext == "WAV")
            return Invalid("UNKNOWN", "Unknown", [], "文件声明为 .wav，但头部不符合 RIFF/WAVE 签名（疑似伪装或损坏文件）。");
        else if (ext == "FLAC")
            return Invalid("UNKNOWN", "Unknown", [], "文件声明为 .flac，但头部不符合 fLaC 签名（疑似伪装或损坏文件）。");
        else if (ext == "OGG")
            return Invalid("UNKNOWN", "Unknown", [], "文件声明为 .ogg，但头部不符合 OggS 签名（疑似伪装或损坏文件）。");
        else if (ext == "MP3")
            return Invalid("UNKNOWN", "Unknown", [], "文件声明为 .mp3，但未检测到合法 ID3v2/MPEG Layer III 帧同步头（疑似伪装或损坏文件）。");
        else
            return Invalid("UNKNOWN", "Unknown", [], "未识别的音视频容器格式签名。");

        var issues = new List<string>(core.Issues);

        // Cross-check extension against detected container to catch disguised files (e.g. WAV renamed to .mp3).
        if (!string.IsNullOrEmpty(ext))
        {
            var expectedContainer = ext switch
            {
                "MP4" or "M4A" => "MP4",
                "MP3" => "MP3",
                "WAV" => "WAV",
                "FLAC" => "FLAC",
                "OGG" => "OGG",
                _ => null
            };
            if (expectedContainer is not null && !string.Equals(core.DetectedContainer, expectedContainer, StringComparison.Ordinal))
                issues.Add($"扩展名 .{ext.ToLowerInvariant()} 与实际容器格式 {core.DetectedContainer} 不一致（疑似伪装后缀）。");
        }

        // Cross-check expected OFD MultiMedia/@Type.
        if (!string.IsNullOrWhiteSpace(expectedMediaType))
        {
            if (expectedMediaType.Equals("Video", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.Equals(core.DetectedContainer, "MP4", StringComparison.Ordinal))
                    issues.Add($"视频资源要求 MP4 容器，实际检测到 {core.DetectedContainer}。");
                else if (!core.Codecs.Any(c => AllowedMp4VideoCodecs.Contains(c)))
                    issues.Add($"视频 MP4 容器未包含允许的视频编码轨（avc1/avc3/hvc1/hev1/mp4v）。");
            }
            else if (expectedMediaType.Equals("Audio", StringComparison.OrdinalIgnoreCase))
            {
                if (core.DetectedContainer is not ("MP3" or "WAV" or "FLAC" or "OGG" or "MP4"))
                    issues.Add($"不支持的音频容器类型: {core.DetectedContainer}。");
                else if (string.Equals(core.DetectedContainer, "MP4", StringComparison.Ordinal))
                {
                    if (!core.Codecs.Any(c => AllowedMp4AudioCodecs.Contains(c)))
                        issues.Add("音频 MP4/M4A 容器未包含允许的 mp4a 音轨。");
                    else if (core.Codecs.Any(c => AllowedMp4VideoCodecs.Contains(c)))
                        issues.Add("声明为音频的资源包含视频编码轨。");
                }
            }
        }

        if (issues.Count == core.Issues.Count)
            return core;

        return new OfdHMediaInspectionResult(
            IsValid: false,
            core.DetectedContainer,
            core.MediaKind,
            core.Codecs,
            issues[0],
            Array.AsReadOnly(issues.ToArray()));
    }

    private static bool LooksLikeMp4(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 8) return false;
        var type = TryReadFourCc(bytes.Slice(4, 4));
        return type is not null && TopLevelMp4Boxes.Contains(type);
    }

    private static bool LooksLikeWav(ReadOnlySpan<byte> bytes)
        => bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes.Slice(8, 4).SequenceEqual("WAVE"u8);

    private static bool LooksLikeFlac(ReadOnlySpan<byte> bytes)
        => bytes.Length >= 4 && bytes[..4].SequenceEqual("fLaC"u8);

    private static bool LooksLikeOgg(ReadOnlySpan<byte> bytes)
        => bytes.Length >= 4 && bytes[..4].SequenceEqual("OggS"u8);

    private static bool LooksLikeMp3(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[..3].SequenceEqual("ID3"u8)) return true;
        return bytes.Length >= 4 && bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0;
    }

    private static OfdHMediaInspectionResult InspectMp4(ReadOnlySpan<byte> bytes)
    {
        var issues = new List<string>();
        var codecs = new List<string>();
        var codecSeen = new HashSet<string>(StringComparer.Ordinal);
        var hasFtyp = false;
        var hasMoov = false;
        var boxCount = 0;

        ParseMp4Boxes(bytes, 0, bytes.Length, depth: 0, ref boxCount, ref hasFtyp, ref hasMoov, codecs, codecSeen, issues);

        if (!hasFtyp)
            issues.Add("MP4 容器缺少必需的 ftyp 类型声明盒。");
        if (!hasMoov)
            issues.Add("MP4 容器缺少必需的 moov 元数据盒（文件可能截断或损坏）。");
        if (hasMoov && codecs.Count == 0 && issues.Count == 0)
            issues.Add("MP4 容器未包含任何可识别的 stsd 编解码轨定义。");

        var hasVideo = codecs.Any(c => AllowedMp4VideoCodecs.Contains(c));
        var hasAudio = codecs.Any(c => AllowedMp4AudioCodecs.Contains(c));
        var mediaKind = hasVideo ? "Video" : hasAudio ? "Audio" : "Unknown";
        var ok = issues.Count == 0;
        var summary = ok
            ? $"MP4 容器校验通过（轨道编码: {string.Join(", ", codecs)}）。"
            : issues[0];
        return new OfdHMediaInspectionResult(ok, "MP4", mediaKind, Array.AsReadOnly(codecs.ToArray()), summary, Array.AsReadOnly(issues.ToArray()));
    }

    private static void ParseMp4Boxes(
        ReadOnlySpan<byte> data,
        long start,
        long end,
        int depth,
        ref int boxCount,
        ref bool hasFtyp,
        ref bool hasMoov,
        List<string> codecs,
        HashSet<string> codecSeen,
        List<string> issues)
    {
        if (depth > MaxMp4Depth)
        {
            issues.Add($"MP4 容器嵌套层级超过上限 {MaxMp4Depth}。");
            return;
        }

        var pos = start;
        while (pos < end)
        {
            if (++boxCount > MaxMp4Boxes)
            {
                issues.Add($"MP4 容器盒数量超过上限 {MaxMp4Boxes}。");
                return;
            }
            if (end - pos < 8)
            {
                issues.Add($"MP4 容器在偏移 {pos} 处存在截断的 box 头部。");
                return;
            }

            var size32 = BinaryPrimitives.ReadUInt32BigEndian(data.Slice((int)pos, 4));
            var type = TryReadFourCc(data.Slice((int)pos + 4, 4));
            if (type is null)
            {
                issues.Add($"MP4 容器在偏移 {pos} 处存在非打印 box 类型标识。");
                return;
            }

            long headerSize = 8;
            long boxSize;
            if (size32 == 1)
            {
                if (end - pos < 16)
                {
                    issues.Add($"MP4 box '{type}' 缺少 64 位扩展长度字段。");
                    return;
                }
                var largeSize = BinaryPrimitives.ReadUInt64BigEndian(data.Slice((int)pos + 8, 8));
                if (largeSize < 16 || largeSize > (ulong)(end - pos))
                {
                    issues.Add($"MP4 box '{type}' 的 64 位长度越界或非法。");
                    return;
                }
                boxSize = (long)largeSize;
                headerSize = 16;
            }
            else if (size32 == 0)
            {
                boxSize = end - pos;
            }
            else
            {
                if (size32 < 8)
                {
                    issues.Add($"MP4 box '{type}' 长度 {size32} 小于最小头长度 8。");
                    return;
                }
                boxSize = size32;
            }

            if (boxSize > end - pos)
            {
                issues.Add($"MP4 box '{type}' 长度 {boxSize} 超出容器边界（剩余 {end - pos} 字节）。");
                return;
            }

            var payloadStart = pos + headerSize;
            var boxEnd = pos + boxSize;

            if (depth == 0 && type == "ftyp")
            {
                if (boxSize < 16)
                    issues.Add($"MP4 ftyp 盒长度 {boxSize} 小于最小有效长度 16。");
                else
                    hasFtyp = true;
            }
            else if (type == "moov")
            {
                hasMoov = true;
                ParseMp4Boxes(data, payloadStart, boxEnd, depth + 1, ref boxCount, ref hasFtyp, ref hasMoov, codecs, codecSeen, issues);
            }
            else if (ContainerMp4Boxes.Contains(type))
            {
                ParseMp4Boxes(data, payloadStart, boxEnd, depth + 1, ref boxCount, ref hasFtyp, ref hasMoov, codecs, codecSeen, issues);
            }
            else if (type == "stsd")
            {
                ParseStsd(data, payloadStart, boxEnd, codecs, codecSeen, issues);
            }

            pos = boxEnd;
        }
    }

    private static void ParseStsd(
        ReadOnlySpan<byte> data,
        long start,
        long end,
        List<string> codecs,
        HashSet<string> codecSeen,
        List<string> issues)
    {
        if (end - start < 8)
        {
            issues.Add("MP4 stsd 盒长度不足（缺少 version/flags 或 entry_count）。");
            return;
        }

        var entryCount = BinaryPrimitives.ReadUInt32BigEndian(data.Slice((int)start + 4, 4));
        if (entryCount > MaxStsdEntries)
        {
            issues.Add($"MP4 stsd entry_count ({entryCount}) 超过安全上限 {MaxStsdEntries}。");
            return;
        }

        var pos = start + 8;
        for (uint i = 0; i < entryCount; i++)
        {
            if (end - pos < 8)
            {
                issues.Add("MP4 stsd 样本描述条目被截断。");
                return;
            }
            var entrySize = BinaryPrimitives.ReadUInt32BigEndian(data.Slice((int)pos, 4));
            var codec = TryReadFourCc(data.Slice((int)pos + 4, 4));
            if (entrySize < 8 || entrySize > end - pos)
            {
                issues.Add($"MP4 stsd 条目长度 {entrySize} 非法或越界。");
                return;
            }
            if (codec is null)
            {
                issues.Add("MP4 stsd 条目包含非法的编码 FourCC。");
                return;
            }
            if (codecSeen.Add(codec)) codecs.Add(codec);
            if (!AllowedMp4VideoCodecs.Contains(codec) && !AllowedMp4AudioCodecs.Contains(codec))
                issues.Add($"MP4 检测到不支持/未列入白名单的编解码格式 '{codec}'（仅允许 avc1/avc3/hvc1/hev1/mp4v/mp4a）。");
            pos += entrySize;
        }
    }

    private static OfdHMediaInspectionResult InspectWav(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 12)
            return Invalid("WAV", "Audio", [], "WAV 文件长度不足 12 字节。");

        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(4, 4));
        if (riffSize < 4)
            return Invalid("WAV", "Audio", [], $"WAV RIFF 块长度非法 ({riffSize})。");

        var hasFmt = false;
        var hasData = false;
        string? codec = null;
        var issues = new List<string>();
        var pos = 12L;
        var chunkCount = 0;

        while (pos < bytes.Length && chunkCount < MaxRiffChunks)
        {
            if (bytes.Length - pos < 8)
            {
                issues.Add($"WAV 在偏移 {pos} 处存在截断的 chunk 头部。");
                break;
            }
            chunkCount++;
            var id = TryReadFourCc(bytes.Slice((int)pos, 4));
            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice((int)pos + 4, 4));
            var dataStart = pos + 8;
            if (id is null)
            {
                issues.Add($"WAV 在偏移 {pos} 处存在非法 chunk ID。");
                break;
            }
            if (size > bytes.Length - dataStart)
            {
                issues.Add($"WAV chunk '{id}' 声明长度 {size} 超出可用字节数 {bytes.Length - dataStart}。");
                break;
            }

            if (id == "fmt ")
            {
                hasFmt = true;
                if (size < 16)
                {
                    issues.Add($"WAV 'fmt ' 块长度 {size} 小于最小 16 字节。");
                }
                else
                {
                    var f = bytes.Slice((int)dataStart, (int)size);
                    var formatTag = BinaryPrimitives.ReadUInt16LittleEndian(f[..2]);
                    var channels = BinaryPrimitives.ReadUInt16LittleEndian(f.Slice(2, 2));
                    var sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(f.Slice(4, 4));
                    var byteRate = BinaryPrimitives.ReadUInt32LittleEndian(f.Slice(8, 4));
                    var blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(f.Slice(12, 2));
                    var bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(f.Slice(14, 2));

                    if (channels is < 1 or > 32)
                        issues.Add($"WAV 声道数非法: {channels}。");
                    if (sampleRate is < 8000 or > 384000)
                        issues.Add($"WAV 采样率超出常规范围: {sampleRate} Hz。");
                    if (byteRate == 0 || blockAlign == 0)
                        issues.Add("WAV byteRate 或 blockAlign 不能为 0。");

                    codec = formatTag switch
                    {
                        0x0001 when bitsPerSample is 8 or 16 or 24 or 32 => $"PCM-{bitsPerSample}",
                        0x0003 when bitsPerSample is 32 or 64 => $"IEEE_FLOAT-{bitsPerSample}",
                        0x0006 when bitsPerSample == 8 => "G711-ALAW",
                        0x0007 when bitsPerSample == 8 => "G711-MULAW",
                        0xFFFE when size >= 40 => "WAVE_EXTENSIBLE",
                        _ => null
                    };
                    if (codec is null)
                        issues.Add($"WAV 编码标签 0x{formatTag:X4}（位深 {bitsPerSample}）不受支持或参数不合法。");
                }
            }
            else if (id == "data")
            {
                hasData = true;
            }

            pos = dataStart + size + (size & 1);
        }

        if (!hasFmt) issues.Add("WAV 缺少必需的 'fmt ' 块。");
        if (!hasData) issues.Add("WAV 缺少必需的 'data' 块。");

        var codecs = codec is null ? Array.Empty<string>() : new[] { codec };
        return issues.Count == 0
            ? new OfdHMediaInspectionResult(true, "WAV", "Audio", Array.AsReadOnly(codecs), $"WAV 音频校验通过（编码: {codec}）。", [])
            : Invalid("WAV", "Audio", codecs, issues);
    }

    private static OfdHMediaInspectionResult InspectMp3(ReadOnlySpan<byte> bytes)
    {
        var scanStart = 0;
        if (bytes.Length >= 3 && bytes[..3].SequenceEqual("ID3"u8))
        {
            if (bytes.Length < 10)
                return Invalid("MP3", "Audio", [], "MP3 ID3v2 头部被截断。");
            if (bytes[3] == 0xFF || bytes[4] == 0xFF)
                return Invalid("MP3", "Audio", [], "MP3 ID3v2 版本号字节非法。");
            var flags = bytes[5];
            var s0 = bytes[6];
            var s1 = bytes[7];
            var s2 = bytes[8];
            var s3 = bytes[9];
            if ((s0 | s1 | s2 | s3) >= 0x80)
                return Invalid("MP3", "Audio", [], "MP3 ID3v2 synchsafe 长度字段包含非法高位字节。");
            var tagSize = (s0 << 21) | (s1 << 14) | (s2 << 7) | s3;
            scanStart = 10 + tagSize + ((flags & 0x10) != 0 ? 10 : 0);
            if (scanStart + 4 > bytes.Length)
                return Invalid("MP3", "Audio", [], "MP3 ID3v2 标签后缺少音频帧数据（文件可能截断）。");
        }

        var scanEnd = Math.Min(bytes.Length - 4, scanStart + MaxMp3ScanWindow);
        for (var i = scanStart; i <= scanEnd; i++)
        {
            var b0 = bytes[i];
            var b1 = bytes[i + 1];
            var b2 = bytes[i + 2];
            if (b0 != 0xFF || (b1 & 0xE0) != 0xE0) continue;
            var versionBits = (b1 >> 3) & 0x03;
            var layerBits = (b1 >> 1) & 0x03;
            var bitrateIndex = (b2 >> 4) & 0x0F;
            var sampleRateIndex = (b2 >> 2) & 0x03;
            if (versionBits != 0x01 && layerBits == 0x01 && bitrateIndex is > 0x00 and < 0x0F && sampleRateIndex != 0x03)
                return new OfdHMediaInspectionResult(true, "MP3", "Audio", ["MP3"], "MP3 音频帧头校验通过。", []);
        }

        return Invalid("MP3", "Audio", [], "未在预期范围内检测到合法的 MPEG Layer III（MP3）音频帧同步头。");
    }

    private static OfdHMediaInspectionResult InspectFlac(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 42)
            return Invalid("FLAC", "Audio", [], "FLAC 文件长度不足（缺少完整 STREAMINFO 元数据块）。");
        var blockType = bytes[4] & 0x7F;
        var blockLength = (bytes[5] << 16) | (bytes[6] << 8) | bytes[7];
        if (blockType != 0 || blockLength != 34)
            return Invalid("FLAC", "Audio", [], $"FLAC 首个元数据块应为 34 字节 STREAMINFO（实际 type={blockType}, length={blockLength}）。");

        var sampleRate = (bytes[18] << 12) | (bytes[19] << 4) | (bytes[20] >> 4);
        var bitsPerSample = (((bytes[20] & 0x01) << 4) | (bytes[21] >> 4)) + 1;
        if (sampleRate <= 0 || bitsPerSample is < 4 or > 32)
            return Invalid("FLAC", "Audio", [], $"FLAC STREAMINFO 参数非法（sampleRate={sampleRate}, bitsPerSample={bitsPerSample}）。");

        return new OfdHMediaInspectionResult(true, "FLAC", "Audio", ["FLAC"], $"FLAC 音频校验通过（{sampleRate} Hz, {bitsPerSample}-bit）。", []);
    }

    private static OfdHMediaInspectionResult InspectOgg(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < 28)
            return Invalid("OGG", "Audio", [], "OGG 文件长度不足 28 字节。");
        if (bytes[4] != 0)
            return Invalid("OGG", "Audio", [], $"不支持的 OGG 流版本号: {bytes[4]}。");
        if ((bytes[5] & 0x02) == 0)
            return Invalid("OGG", "Audio", [], "OGG 首页缺少 BOS（Beginning of Stream）标志。");

        var pageSegments = bytes[26];
        var headerEnd = 27 + pageSegments;
        if (headerEnd > bytes.Length)
            return Invalid("OGG", "Audio", [], "OGG 段表被截断。");

        var bodyLen = 0;
        for (var i = 27; i < headerEnd; i++)
            bodyLen += bytes[i];
        if (headerEnd + bodyLen > bytes.Length)
            return Invalid("OGG", "Audio", [], $"OGG 首页体数据被截断（期望 {bodyLen} 字节，实际剩余 {bytes.Length - headerEnd} 字节）。");

        var body = bytes.Slice(headerEnd, bodyLen);
        string? codec = null;
        if (body.Length >= 7 && body[..7].SequenceEqual("\x01vorbis"u8)) codec = "Vorbis";
        else if (body.Length >= 8 && body[..8].SequenceEqual("OpusHead"u8)) codec = "Opus";
        else if (body.Length >= 5 && body[..5].SequenceEqual("\x7FFLAC"u8)) codec = "FLAC";

        if (codec is null)
            return Invalid("OGG", "Audio", [], "OGG 容器首页未识别到支持的音频编码头（Vorbis/Opus/FLAC）。");

        return new OfdHMediaInspectionResult(true, "OGG", "Audio", [codec], $"OGG 音频校验通过（编码: {codec}）。", []);
    }

    private static string? TryReadFourCc(ReadOnlySpan<byte> span)
    {
        if (span.Length != 4) return null;
        for (var i = 0; i < 4; i++)
        {
            if (span[i] is < 0x20 or > 0x7E) return null;
        }
        return Encoding.ASCII.GetString(span);
    }

    private static string NormalizeExtension(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return "";
        try { return Path.GetExtension(fileName).TrimStart('.').ToUpperInvariant(); }
        catch (ArgumentException) { return ""; }
    }

    private static OfdHMediaInspectionResult Invalid(string container, string kind, IReadOnlyList<string> codecs, string issue)
        => new(false, container, kind, codecs, issue, [issue]);

    private static OfdHMediaInspectionResult Invalid(string container, string kind, IReadOnlyList<string> codecs, List<string> issues)
        => new(false, container, kind, codecs, issues[0], Array.AsReadOnly(issues.ToArray()));
}
