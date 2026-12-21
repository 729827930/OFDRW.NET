using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD package integrity protection and verification container
/// (GM/T 0099-2020 §6.3 / §7.3, GB/T 35275 SignedData over <c>OFDEntries.xml</c>), mirroring
/// upstream <c>ofdrw-crypto</c> <c>OFDIntegrity</c> / <c>OFDIntegrityVerifier</c> /
/// <c>GMProtectSigner</c> / <c>GMProtectVerifier</c>.
///
/// <para>Composes the delivered and unchanged <see cref="OfdEntryManifest"/> (<c>OFDEntries.xml</c>),
/// <see cref="SignedDataSigner"/> (296), <see cref="SignedDataVerifier"/> (295), and
/// <see cref="OfdPackage"/> / <see cref="OfdPackageBuilder"/> / <see cref="PackagePath"/>.</para>
///
/// <para>Scope boundary: authenticates the GB/T 35275 SM2-with-SM3 <c>SignedData</c> signature over
/// <c>OFDEntries.xml</c> AND detects unexpected (smuggled), missing, or duplicated package entries.
/// Does NOT evaluate X.509 certificate chains, trust anchors, CRL/OCSP revocation or validity time;
/// <c>CertificateTrustStatus</c> is always <c>NOT_VERIFIED</c>. Synthetic keys/certs only; no network.</para></summary>
public static class OfdIntegrityProtection
{
    public const string ManifestPart = OfdEntryManifest.PartName;
    public const string DefaultSignedValueLocation = "/signedvalue.dat";

    /// <summary>Generate <c>OFDEntries.xml</c> and a GM/T 0099-2020 / GB/T 35275 SM2-with-SM3 integrity
    /// signature at <see cref="OfdIntegrityProtectOptions.SignedValueLocation"/> and return a deterministic
    /// protected OFD package.</summary>
    public static OfdIntegrityProtectResult Protect(
        OfdPackage sourcePackage,
        OfdIntegrityProtectOptions options,
        OfdIntegrityLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(sourcePackage);
        ArgumentNullException.ThrowIfNull(options);
        if (!sourcePackage.Contains("OFD.xml"))
            throw new InvalidDataException("OFD package is missing required OFD.xml.");
        if (options.PrivateKey is null || options.PrivateKey.Length != Sm2Signature.FieldSize)
            throw new ArgumentException("PrivateKey must be 32 bytes.", nameof(options));
        if (options.CertificateDer is null || options.CertificateDer.Length == 0)
            throw new ArgumentException("CertificateDer must be non-empty.", nameof(options));

        var signedValuePart = ResolveCanonicalLocation(options.SignedValueLocation, "SignedValueLocation");
        if (signedValuePart is "OFD.xml" or ManifestPart)
            throw new InvalidDataException("SignedValueLocation cannot target OFD.xml or OFDEntries.xml.");

        // Check if an existing integrity manifest declares a previous signedvalue location so re-protection cleanly replaces both.
        string? previousSignedValuePart = null;
        var replacedExisting = sourcePackage.Contains(ManifestPart);
        if (replacedExisting)
        {
            var prevBytes = ReadPartBounded(sourcePackage, ManifestPart, l.MaxManifestBytes);
            using var prevMs = new MemoryStream(prevBytes, writable: false);
            var prevDoc = OfdXml.Load(prevMs, 4 * 1024 * 1024);
            var prevManifest = OfdEntryManifest.Parse(prevDoc);
            previousSignedValuePart = ResolveCanonicalLocation(prevManifest.SignedValueLocation, "existing SignedValueLoc");
        }

        if (sourcePackage.Parts.Count > l.MaxParts)
            throw new InvalidDataException($"Package part count {sourcePackage.Parts.Count} exceeds MaxParts ({l.MaxParts}).");

        long work = 0;
        var parts = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in sourcePackage.Parts)
        {
            if (part == ManifestPart || part == signedValuePart || (previousSignedValuePart != null && part == previousSignedValuePart))
                continue;
            var data = ReadPartBounded(sourcePackage, part, l.MaxPartBytes);
            work = checked(work + data.Length);
            if (work > l.MaxWorkBytes)
                throw new InvalidDataException($"Aggregate package work bytes exceed MaxWorkBytes ({l.MaxWorkBytes}).");
            parts.Add(part, data);
        }

        var files = new List<OfdEntryFile>();
        var idx = 1;
        foreach (var partName in parts.Keys)
        {
            if (partName != "OFD.xml" && options.PartFilter != null && !options.PartFilter(partName))
                throw new NotSupportedException($"PartFilter cannot exclude package part '{partName}' while leaving it in the protected archive.");
            files.Add(new OfdEntryFile($"f{idx}", "/" + partName));
            idx++;
        }

        if (files.Count == 0)
            throw new InvalidDataException("Integrity manifest must cover at least one package entry.");
        if (files.Count > 4096)
            throw new InvalidDataException("Integrity manifest exceeds maximum 4096 File entries.");

        var manifestId = string.IsNullOrWhiteSpace(options.ManifestId) ? "1" : options.ManifestId.Trim();
        var creationDate = options.CreationDate ?? DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        var manifest = new OfdEntryManifest(
            id: manifestId,
            signedValueLocation: "/" + signedValuePart,
            files: files,
            creatorName: options.CreatorName,
            version: options.Version,
            creationDate: creationDate);

        var manifestBytes = OfdXml.Serialize(manifest.ToXml());
        if (manifestBytes.Length > l.MaxManifestBytes)
            throw new InvalidDataException($"Serialized OFDEntries.xml size {manifestBytes.Length} exceeds MaxManifestBytes ({l.MaxManifestBytes}).");

        var maxOrig = (int)Math.Clamp(l.MaxManifestBytes, 1, 64L * 1024 * 1024);
        var maxCert = (int)Math.Clamp(l.MaxSignedValueBytes, 1, 64L * 1024 * 1024);
        var signerLimits = new SignedDataSignerLimits(MaxOriginalBytes: maxOrig, MaxCertificateBytes: maxCert);
        var signedValueBytes = options.FixedK is null
            ? SignedDataSigner.Sign(manifestBytes, options.PrivateKey, options.CertificateDer, options.EnableFileHashBase64, signerLimits)
            : SignedDataSigner.SignWithFixedK(manifestBytes, options.PrivateKey, options.CertificateDer, options.FixedK, options.EnableFileHashBase64, signerLimits);

        if (signedValueBytes.Length > l.MaxSignedValueBytes)
            throw new InvalidDataException($"SignedValue size {signedValueBytes.Length} exceeds MaxSignedValueBytes ({l.MaxSignedValueBytes}).");

        parts[ManifestPart] = manifestBytes;
        parts[signedValuePart] = signedValueBytes;

        var builder = new OfdPackageBuilder();
        foreach (var (name, bytes) in parts)
            builder.AddPart(name, bytes);
        using var outMs = new MemoryStream();
        builder.Write(outMs);

        return new OfdIntegrityProtectResult(
            PackageBytes: outMs.ToArray(),
            ManifestPart: "/" + ManifestPart,
            SignedValuePart: "/" + signedValuePart,
            ManifestId: manifestId,
            DeclaredFileCount: files.Count,
            ReplacedExistingManifest: replacedExisting,
            ContainerKind: "GMProtectSigner-GBT35275",
            CertificateTrustStatus: "NOT_VERIFIED");
    }

    /// <summary>Verify <c>OFDEntries.xml</c> cryptographic <c>SignedData</c> signature and reconcile every
    /// package entry against the signed manifest (detecting unexpected smuggled files, missing declared
    /// files, and duplicate IDs/locations).</summary>
    public static OfdIntegrityVerifyReport Verify(OfdPackage package, OfdIntegrityLimits? limits = null)
        => Verify(package, null, limits);

    public static OfdIntegrityVerifyReport Verify(
        OfdPackage package,
        OfdTrustVerificationOptions? trust,
        OfdIntegrityLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(package);
        if (!package.Contains("OFD.xml"))
            throw new InvalidDataException("OFD package is missing required OFD.xml.");
        if (package.Parts.Count > l.MaxParts)
            throw new InvalidDataException($"Package part count {package.Parts.Count} exceeds MaxParts ({l.MaxParts}).");

        if (!package.Contains(ManifestPart))
        {
            return new OfdIntegrityVerifyReport(
                HasIntegrityManifest: false,
                SignatureValid: false,
                DigestMatches: false,
                CompleteMatch: false,
                AllValid: false,
                ManifestPart: "/" + ManifestPart,
                SignedValuePart: "",
                ManifestId: null,
                PackageFileCount: package.Parts.Count,
                DeclaredFileCount: 0,
                UnexpectedFiles: Array.Empty<string>(),
                MissingFiles: Array.Empty<string>(),
                DuplicateIds: Array.Empty<string>(),
                DuplicateLocations: Array.Empty<string>(),
                SignerSubject: null,
                Hit: "Package does not contain OFDEntries.xml integrity manifest.",
                CertificateTrustStatus: "NOT_VERIFIED",
                Scope: VerificationScope);
        }

        var manifestBytes = ReadPartBounded(package, ManifestPart, l.MaxManifestBytes);
        XDocument manifestDoc;
        using (var ms = new MemoryStream(manifestBytes, writable: false))
            manifestDoc = OfdXml.Load(ms, 4 * 1024 * 1024);
        var manifest = OfdEntryManifest.Parse(manifestDoc);

        var signedValuePart = ResolveCanonicalLocation(manifest.SignedValueLocation, "SignedValueLoc");
        if (signedValuePart is "OFD.xml" or ManifestPart)
            throw new InvalidDataException("SignedValueLoc cannot target OFD.xml or OFDEntries.xml.");
        if (!package.Contains(signedValuePart))
            throw new FileNotFoundException($"Declared integrity SignedValue missing: {signedValuePart}.", signedValuePart);

        var signedValueBytes = ReadPartBounded(package, signedValuePart, l.MaxSignedValueBytes);
        var verifyRes = SignedDataVerifier.Verify(manifestBytes, signedValueBytes, new SignedDataVerifyLimits(
            MaxOriginalBytes: (int)Math.Min(int.MaxValue, l.MaxManifestBytes),
            MaxSignedValueBytes: (int)Math.Min(int.MaxValue, l.MaxSignedValueBytes)));

        var digestMatches = verifyRes.ContentMatchesDigest || verifyRes.ContentIsBase64Digest;
        var sigValid = verifyRes.Info.Result;
        var signerSubject = verifyRes.Signers.FirstOrDefault(s => s.CertificateFound)?.CertificateSubject;

        // Audit file set against actual ZIP entries (excluding OFDEntries.xml and SignedValueLoc).
        var actualProtectedParts = new HashSet<string>(StringComparer.Ordinal);
        long work = manifestBytes.Length + signedValueBytes.Length;
        foreach (var part in package.Parts)
        {
            if (part == ManifestPart || part == signedValuePart)
                continue;
            actualProtectedParts.Add(part);
            var partLen = package.GetPartLength(part);
            if (partLen > l.MaxPartBytes)
                throw new InvalidDataException($"Package part '{part}' size {partLen} exceeds MaxPartBytes ({l.MaxPartBytes}).");
            work = checked(work + partLen);
            if (work > l.MaxWorkBytes)
                throw new InvalidDataException($"Aggregate package work bytes exceed MaxWorkBytes ({l.MaxWorkBytes}).");
        }

        var declaredParts = new HashSet<string>(StringComparer.Ordinal);
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var dupIds = new List<string>();
        var dupLocs = new List<string>();

        foreach (var file in manifest.Files)
        {
            if (!seenIds.Add(file.Id))
                dupIds.Add(file.Id);
            var resolved = ResolveCanonicalLocation(file.FileLocation, $"File[@ID='{file.Id}']/@FileLoc");
            if (!declaredParts.Add(resolved))
                dupLocs.Add("/" + resolved);
        }

        var unexpected = actualProtectedParts
            .Where(p => !declaredParts.Contains(p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => "/" + p)
            .ToArray();

        var missing = declaredParts
            .Where(p => !actualProtectedParts.Contains(p))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => "/" + p)
            .ToArray();

        var completeMatch = unexpected.Length == 0 && missing.Length == 0 && dupIds.Count == 0 && dupLocs.Count == 0;
        var allValid = sigValid && digestMatches && completeMatch;

        var hit = !sigValid || !digestMatches
            ? (string.IsNullOrEmpty(verifyRes.Info.Hit) ? "Integrity SignedData verification failed." : verifyRes.Info.Hit)
            : unexpected.Length > 0 ? $"Unexpected package entries not listed in OFDEntries.xml: {string.Join(", ", unexpected)}"
            : missing.Length > 0 ? $"Missing package entries listed in OFDEntries.xml: {string.Join(", ", missing)}"
            : (dupIds.Count > 0 || dupLocs.Count > 0) ? "Duplicate IDs or FileLocs in OFDEntries.xml."
            : "";

        var certStatus = "NOT_VERIFIED";
        if (trust is { TrustAnchors.Count: > 0 })
        {
            var maxSv = (int)Math.Clamp(l.MaxSignedValueBytes, 1, 64L * 1024 * 1024);
            var env = SignedDataStructure.Parse(signedValueBytes, new SignedDataLimits(MaxInputBytes: maxSv, MaxContentBytes: maxSv, MaxEncryptedDigestBytes: maxSv));
            if (env.SignedData.Certificates.Count == 0)
            {
                certStatus = "UNTRUSTED";
                allValid = false;
                if (string.IsNullOrEmpty(hit)) hit = "Integrity SignedData contains no embedded certificate.";
            }
            else
            {
                var signerIndices = new HashSet<int>();
                for (var i = 0; i < env.SignedData.Certificates.Count; i++)
                {
                    X509Certificate parsed;
                    try { parsed = X509Structure.ParseCertificate(env.SignedData.Certificates[i]); }
                    catch (Exception e) when (e is InvalidDataException or NotSupportedException) { continue; }
                    var issuerDn = OfdCertificateTrust.FormatDn(parsed.Tbs.Issuer);
                    if (env.SignedData.SignerInfos.Any(si =>
                        string.Equals(OfdCertificateTrust.FormatDn(si.Issuer), issuerDn, StringComparison.Ordinal) &&
                        SerialsMatch(si.SerialNumber, parsed.Tbs.SerialNumber)))
                    {
                        signerIndices.Add(i);
                    }
                }
                var leafCerts = signerIndices.Count == 0
                    ? env.SignedData.Certificates
                    : env.SignedData.Certificates.Where((_, i) => signerIndices.Contains(i)).ToArray();
                var embeddedInters = signerIndices.Count == 0
                    ? Array.Empty<byte[]>()
                    : env.SignedData.Certificates.Where((_, i) => !signerIndices.Contains(i)).ToArray();
                var mergedInters = embeddedInters.Length > 0
                    ? (trust.IntermediateCertificates is { Count: > 0 }
                        ? trust.IntermediateCertificates.Concat(embeddedInters).ToArray()
                        : embeddedInters)
                    : trust.IntermediateCertificates;
                var effectiveTrust = trust with { IntermediateCertificates = mergedInters };

                foreach (var certDer in leafCerts)
                {
                    var rep = OfdCertificateTrust.VerifyChain(certDer, effectiveTrust);
                    if (!rep.Trusted)
                    {
                        certStatus = rep.Status;
                        allValid = false;
                        if (string.IsNullOrEmpty(hit)) hit = rep.Hit;
                        break;
                    }
                    certStatus = rep.Status;
                }
            }
        }

        return new OfdIntegrityVerifyReport(
            HasIntegrityManifest: true,
            SignatureValid: sigValid,
            DigestMatches: digestMatches,
            CompleteMatch: completeMatch,
            AllValid: allValid,
            ManifestPart: "/" + ManifestPart,
            SignedValuePart: "/" + signedValuePart,
            ManifestId: manifest.Id,
            PackageFileCount: actualProtectedParts.Count,
            DeclaredFileCount: manifest.Files.Count,
            UnexpectedFiles: Array.AsReadOnly(unexpected),
            MissingFiles: Array.AsReadOnly(missing),
            DuplicateIds: Array.AsReadOnly(dupIds.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray()),
            DuplicateLocations: Array.AsReadOnly(dupLocs.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray()),
            SignerSubject: signerSubject,
            Hit: hit,
            CertificateTrustStatus: certStatus,
            Scope: VerificationScope);
    }

    private static bool SerialsMatch(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var ai = 0; while (ai < a.Length - 1 && a[ai] == 0) ai++;
        var bi = 0; while (bi < b.Length - 1 && b[bi] == 0) bi++;
        return a[ai..].SequenceEqual(b[bi..]);
    }

    private static string ResolveCanonicalLocation(string raw, string label)
    {
        if (string.IsNullOrWhiteSpace(raw) || raw.Length > 1024 || raw != raw.Trim() || raw.EndsWith('/'))
            throw new InvalidDataException($"Invalid canonical location for {label}.");
        var resolved = PackagePath.Resolve("", raw);
        var expected = "/" + resolved;
        if (raw != expected && raw != resolved)
            throw new InvalidDataException($"Non-canonical path segments in {label}: '{raw}'.");
        return resolved;
    }

    private static byte[] ReadPartBounded(OfdPackage package, string part, long maxBytes)
    {
        var declared = package.GetPartLength(part);
        if (declared > maxBytes)
            throw new InvalidDataException($"Part '{part}' size {declared} exceeds limit {maxBytes}.");
        var bytes = package.ReadPart(part);
        if (bytes.Length > maxBytes)
            throw new InvalidDataException($"Part '{part}' materialized size {bytes.Length} exceeds limit {maxBytes}.");
        return bytes;
    }

    private static OfdIntegrityLimits ResolveLimits(OfdIntegrityLimits? limits)
    {
        var l = limits ?? new OfdIntegrityLimits();
        if (l.MaxParts is < 1 or > 100_000) throw new ArgumentOutOfRangeException(nameof(limits), "MaxParts must be 1..100000.");
        if (l.MaxManifestBytes is < 1 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxManifestBytes must be 1..16MiB.");
        if (l.MaxSignedValueBytes is < 1 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxSignedValueBytes must be 1..16MiB.");
        if (l.MaxPartBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxPartBytes must be 1..64MiB.");
        if (l.MaxWorkBytes is < 1 or > 256 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxWorkBytes must be 1..256MiB.");
        return l;
    }

    private const string VerificationScope = "Bounded OFD integrity verification (GM/T 0099-2020 / GB/T 35275 SignedData over OFDEntries.xml): verifies SM3/SM2 cryptographic signature over OFDEntries.xml and checks complete entry coverage (unexpected/smuggled, missing, and duplicate entries). Does NOT verify X.509 certificate chains, trust anchors, CRL/OCSP revocation or validity time; CertificateTrustStatus is always NOT_VERIFIED.";
}

public sealed record OfdIntegrityLimits(
    int MaxParts = 10_000,
    long MaxManifestBytes = 2 * 1024 * 1024,
    long MaxSignedValueBytes = 16 * 1024 * 1024,
    long MaxPartBytes = 16 * 1024 * 1024,
    long MaxWorkBytes = 128 * 1024 * 1024);

public sealed record OfdIntegrityProtectOptions(
    byte[] PrivateKey,
    byte[] CertificateDer,
    string SignedValueLocation = OfdIntegrityProtection.DefaultSignedValueLocation,
    string? ManifestId = null,
    string? CreatorName = "ofdrw-crypto",
    string? Version = "2.5.0",
    string? CreationDate = null,
    bool EnableFileHashBase64 = false,
    byte[]? FixedK = null,
    Func<string, bool>? PartFilter = null);

public sealed record OfdIntegrityProtectResult(
    byte[] PackageBytes,
    string ManifestPart,
    string SignedValuePart,
    string ManifestId,
    int DeclaredFileCount,
    bool ReplacedExistingManifest,
    string ContainerKind,
    string CertificateTrustStatus);

public sealed record OfdIntegrityVerifyReport(
    bool HasIntegrityManifest,
    bool SignatureValid,
    bool DigestMatches,
    bool CompleteMatch,
    bool AllValid,
    string ManifestPart,
    string SignedValuePart,
    string? ManifestId,
    int PackageFileCount,
    int DeclaredFileCount,
    IReadOnlyList<string> UnexpectedFiles,
    IReadOnlyList<string> MissingFiles,
    IReadOnlyList<string> DuplicateIds,
    IReadOnlyList<string> DuplicateLocations,
    string? SignerSubject,
    string Hit,
    string CertificateTrustStatus,
    string Scope);
