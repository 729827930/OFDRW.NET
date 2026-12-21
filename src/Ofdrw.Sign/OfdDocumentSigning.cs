using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD document signing and cryptographic signature validation container
/// (GM/T 0099-2020 §7.2, GB/T 35275-2017, GB/T 38540-2020 SES v4, GM/T 0031-2025 SES v5), mirroring
/// upstream ofdrw-sign OFDSigner / OFDValidator / GBT35275DSContainer / SESV4Container / SESV5Container /
/// GBT35275ValidateContainer / SESV4ValidateContainer / SESV5ValidateContainer.
///
/// <para>Composes the delivered and unchanged <see cref="Sm3ReferenceDigest"/>, <see cref="Sm2Signature"/>,
/// <see cref="SignedDataSigner"/> (296), <see cref="SignedDataVerifier"/> (295), <see cref="SesStructure"/>
/// (286/287), <see cref="SesStructureBuilder"/> (297), <see cref="X509Structure"/> (288),
/// <see cref="OfdSignatureIndex"/> / <see cref="OfdSignatureDescription"/> / <see cref="OfdSignatureReferences"/>
/// and <see cref="OfdPackage"/> / <see cref="OfdPackageBuilder"/>.</para>
///
/// <para>Scope boundary: performs real SM3/SHA-256 package reference digest computation/checking,
/// real GB/T 35275 SignedData signing/verification over Signature.xml, and real SES v4/v5 SES_Signature +
/// SESeal SM2-with-SM3 signing/verification. Does NOT evaluate X.509 certificate chains, trust anchors,
/// CRL/OCSP revocation or validity time, and does NOT load PEM/PKCS#12 private-key files.
/// CertificateTrustStatus is always NOT_VERIFIED. Synthetic keys/certificates only; no network.</para></summary>
public static class OfdDocumentSigning
{
    public const string Sm2WithSm3Oid = "1.2.156.10197.1.501";
    public const string OfdRootPart = "OFD.xml";

    /// <summary>Create and SM2-sign an SES v1 electronic seal (<c>SESeal</c>, GM/T 0031-2014) over
    /// <c>SES_SealInfo</c> DER using <paramref name="makerPrivateKey"/> and <paramref name="makerCertDer"/>.
    /// Supply <paramref name="fixedK"/> only for deterministic known-answer tests.</summary>
    public static byte[] CreateSignedSealV1(
        SesSealInfo info,
        byte[] makerCertDer,
        byte[] makerPrivateKey,
        byte[]? fixedK = null,
        SesBuilderLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(makerCertDer);
        ArgumentNullException.ThrowIfNull(makerPrivateKey);
        var l = limits ?? new SesBuilderLimits();
        var sealInfoDer = SesStructureBuilder.SealInfoV1(info, l);
        var rawSig = fixedK is null
            ? Sm2Signature.Sign(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId, fixedK);
        var sigDer = EncodeDerSignature(rawSig);
        var seal = new SesSeal(info, new SesSignInfo((byte[])makerCertDer.Clone(), Sm2WithSm3Oid, sigDer));
        return SesStructureBuilder.BuildSealV1(seal, l);
    }

    /// <summary>Create and SM2-sign an SES v4 electronic seal (<c>SESeal</c>, GB/T 38540-2020) over
    /// <c>SES_SealInfo</c> DER using <paramref name="makerPrivateKey"/> and <paramref name="makerCertDer"/>.
    /// Supply <paramref name="fixedK"/> only for deterministic known-answer tests.</summary>
    public static byte[] CreateSignedSealV4(
        SesV4SealInfo info,
        byte[] makerCertDer,
        byte[] makerPrivateKey,
        byte[]? fixedK = null,
        SesBuilderLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(makerCertDer);
        ArgumentNullException.ThrowIfNull(makerPrivateKey);
        var l = limits ?? new SesBuilderLimits();
        var sealInfoDer = SesStructureBuilder.SealInfoV4(info, l);
        var rawSig = fixedK is null
            ? Sm2Signature.Sign(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId, fixedK);
        var sigDer = EncodeDerSignature(rawSig);
        var seal = new SesV4Seal(info, (byte[])makerCertDer.Clone(), Sm2WithSm3Oid, sigDer);
        return SesStructureBuilder.BuildSealV4(seal, l);
    }

    /// <summary>Create and SM2-sign an SES v5 electronic seal (<c>SESeal</c>, GM/T 0031-2025) over
    /// <c>SES_SealInfo</c> DER using <paramref name="makerPrivateKey"/> and <paramref name="makerCertDer"/>.
    /// Supply <paramref name="fixedK"/> only for deterministic known-answer tests.</summary>
    public static byte[] CreateSignedSealV5(
        SesV5SealInfo info,
        byte[] makerCertDer,
        byte[] makerPrivateKey,
        byte[]? timeStamp = null,
        byte[]? fixedK = null,
        SesBuilderLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(makerCertDer);
        ArgumentNullException.ThrowIfNull(makerPrivateKey);
        var l = limits ?? new SesBuilderLimits();
        var sealInfoDer = SesStructureBuilder.SealInfoV5(info, l);
        var rawSig = fixedK is null
            ? Sm2Signature.Sign(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(makerPrivateKey, sealInfoDer, Sm2Signature.DefaultUserId, fixedK);
        var sigDer = EncodeDerSignature(rawSig);
        var seal = new SesV5Seal(info, (byte[])makerCertDer.Clone(), Sm2WithSm3Oid, sigDer, timeStamp is null ? null : (byte[])timeStamp.Clone());
        return SesStructureBuilder.BuildSealV5(seal, l);
    }

    /// <summary>Sign an OFD package (fresh or appending a chained signature) and return the deterministic
    /// signed OFD package bytes plus metadata. Supports GB/T 35275 SignedData (<see cref="OfdDigitalSignContainerOptions"/>)
    /// and SES v4/v5 electronic seals (<see cref="OfdSesSignContainerOptions"/>).</summary>
    public static OfdDocumentSignResult Sign(
        OfdPackage sourcePackage,
        OfdDocumentSignOptions options,
        OfdDocumentSigningLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(sourcePackage);
        ArgumentNullException.ThrowIfNull(options);
        if (!sourcePackage.Contains(OfdRootPart))
            throw new InvalidDataException("OFD package is missing required OFD.xml.");
        if (options.Container is null)
            throw new ArgumentException("Signing container options are required.", nameof(options));
        if (string.IsNullOrWhiteSpace(options.ProviderName))
            throw new ArgumentException("ProviderName must be non-empty.", nameof(options));
        if (options.CheckMethod is not ("SM3" or "SHA256" or "SHA-256" or "SHA1" or "SHA-1" or "SHA384" or "SHA-384" or "SHA512" or "SHA-512"))
            throw new NotSupportedException("CheckMethod must be SM3, SHA1, SHA256, SHA384, or SHA512.");

        long work = 0;
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in sourcePackage.Parts)
            parts.Add(part, ReadBoundedPart(sourcePackage, part, l.MaxPartBytes, l.MaxWorkBytes, ref work));

        var ofdRoot = ParseOfdRoot(parts[OfdRootPart], l);
        if (options.DocumentIndex < 0 || options.DocumentIndex >= ofdRoot.Documents.Count)
            throw new ArgumentOutOfRangeException(nameof(options), "DocumentIndex out of range.");

        var body = ofdRoot.Documents[options.DocumentIndex];
        var docRootPart = PackagePath.Resolve("", body.DocumentRoot);
        if (!parts.ContainsKey(docRootPart))
            throw new InvalidDataException($"DocumentRoot '{docRootPart}' does not exist in package.");
        var docDir = PackagePath.Directory(docRootPart);

        // Protect cross-document signature part aliasing when multiple DocBody entries exist.
        var otherDocSignatureParts = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < ofdRoot.Documents.Count; i++)
        {
            if (i == options.DocumentIndex) continue;
            var otherSig = ofdRoot.Documents[i].Signatures;
            if (otherSig != null)
            {
                var otherIdx = PackagePath.Resolve("", otherSig);
                otherDocSignatureParts.Add(otherIdx);
                if (parts.TryGetValue(otherIdx, out var otherIdxBytes))
                {
                    var parsedOther = OfdSignatureIndex.Parse(LoadXmlRoot(otherIdxBytes, "Signatures", l), l.MaxSignatures);
                    foreach (var entry in parsedOther.Entries)
                    {
                        var desc = PackagePath.Resolve(PackagePath.Directory(otherIdx), entry.BaseLocation);
                        otherDocSignatureParts.Add(desc);
                        if (parts.TryGetValue(desc, out var descBytes))
                        {
                            var d = OfdSignatureDescription.Parse(LoadXmlRoot(descBytes, "Signature", l), l.MaxReferencesPerSignature);
                            otherDocSignatureParts.Add(PackagePath.Resolve(PackagePath.Directory(desc), d.SignedValue));
                        }
                    }
                }
            }
        }

        string signaturesPart;
        var existingEntries = new List<OfdSignatureEntry>();
        var ofdXmlUpdated = false;

        if (body.Signatures != null)
        {
            signaturesPart = ResolveLocation("", body.Signatures, "OFD/DocBody/Signatures");
            if (!signaturesPart.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Signatures index part must end with .xml.");
            if (signaturesPart == OfdRootPart || otherDocSignatureParts.Contains(signaturesPart))
                throw new InvalidDataException("Signatures index aliases OFD.xml or another document's signature part.");
            if (!parts.TryGetValue(signaturesPart, out var existingIndexBytes))
                throw new FileNotFoundException($"Declared Signatures index missing: {signaturesPart}.", signaturesPart);
            var existingIndex = OfdSignatureIndex.Parse(LoadXmlRoot(existingIndexBytes, "Signatures", l), l.MaxSignatures);
            if (existingIndex.Entries.Count >= l.MaxSignatures)
                throw new InvalidDataException("Signature count limit exceeded.");
            existingEntries.AddRange(existingIndex.Entries);
        }
        else
        {
            signaturesPart = string.IsNullOrEmpty(docDir) ? "Signs/Signatures.xml" : $"{docDir}/Signs/Signatures.xml";
            var suffixCounter = 1;
            while (parts.ContainsKey(signaturesPart) || otherDocSignatureParts.Contains(signaturesPart))
            {
                suffixCounter++;
                signaturesPart = string.IsNullOrEmpty(docDir) ? $"Signs_{suffixCounter}/Signatures.xml" : $"{docDir}/Signs_{suffixCounter}/Signatures.xml";
            }
            var updatedDocs = ofdRoot.Documents.ToArray();
            updatedDocs[options.DocumentIndex] = body with { Signatures = "/" + signaturesPart };
            var updatedRoot = new OfdRoot(updatedDocs, ofdRoot.Version, ofdRoot.DocType);
            parts[OfdRootPart] = OfdXml.Serialize(updatedRoot.ToXml());
            ofdXmlUpdated = true;
        }

        var existingIds = existingEntries.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);
        string sigId;
        if (options.SignatureId != null)
        {
            sigId = options.SignatureId;
            if (sigId.Length is < 1 or > 64) throw new ArgumentException("SignatureId must be 1..64 characters.", nameof(options));
            XmlConvert.VerifyNCName(sigId);
            if (existingIds.Contains(sigId)) throw new InvalidDataException($"Duplicate signature ID '{sigId}'.");
        }
        else
        {
            var seq = existingEntries.Count + 1;
            do
            {
                sigId = $"s{seq:D3}";
                seq++;
            } while (existingIds.Contains(sigId));
        }

        string? relativeId = null;
        if (existingEntries.Count > 0 && options.ChainToPrevious)
        {
            relativeId = options.ExplicitRelativeId ?? existingEntries[^1].Id;
            if (!existingIds.Contains(relativeId))
                throw new InvalidDataException($"ExplicitRelativeId '{relativeId}' does not exist in Signatures.xml.");
        }
        else if (options.ExplicitRelativeId != null)
        {
            if (!existingIds.Contains(options.ExplicitRelativeId))
                throw new InvalidDataException($"ExplicitRelativeId '{options.ExplicitRelativeId}' does not exist in Signatures.xml.");
            relativeId = options.ExplicitRelativeId;
        }

        var signsDir = PackagePath.Directory(signaturesPart);
        var signSlot = existingEntries.Count + 1;
        string signSubDir;
        string descriptionPart;
        string signedValuePart;
        while (true)
        {
            signSubDir = string.IsNullOrEmpty(signsDir) ? $"Sign_{signSlot}" : $"{signsDir}/Sign_{signSlot}";
            descriptionPart = $"{signSubDir}/Signature.xml";
            signedValuePart = $"{signSubDir}/SignedValue.dat";
            if (!parts.ContainsKey(descriptionPart) && !parts.ContainsKey(signedValuePart)
                && !otherDocSignatureParts.Contains(descriptionPart) && !otherDocSignatureParts.Contains(signedValuePart))
                break;
            signSlot++;
        }

        // Validate StampAnnots (if any) reference real Page IDs in this document.
        if (options.StampAnnots != null && options.StampAnnots.Count > 0)
        {
            var doc = OfdDocument.Parse(OfdXml.Document(LoadXmlRoot(parts[docRootPart], "Document", l)));
            var validPageIds = doc.Pages.Select(p => p.Id.ToString()).ToHashSet(StringComparer.Ordinal);
            foreach (var stamp in options.StampAnnots)
            {
                if (stamp is null) throw new ArgumentException("StampAnnot must not be null.", nameof(options));
                if (string.IsNullOrWhiteSpace(stamp.Id)) throw new ArgumentException("StampAnnot Id must be non-empty.", nameof(options));
                if (!validPageIds.Contains(stamp.PageRef))
                    throw new InvalidDataException($"StampAnnot PageRef '{stamp.PageRef}' does not match any page in Document.xml.");
                stamp.Boundary.Validate();
                stamp.Clip?.Validate();
            }
        }

        // Compute Reference digests over protected package parts (excluding Signatures.xml, descriptionPart, signedValuePart).
        var excluded = new HashSet<string>(StringComparer.Ordinal) { signaturesPart, descriptionPart, signedValuePart };
        if (options.SignMode == OfdSignMode.ContinueSign)
        {
            // ContinueSign excludes OFD.xml (so future Signatures.xml declaration updates don't invalidate prior sig)
            // and excludes other signature metadata parts when appending chained signatures.
            excluded.Add(OfdRootPart);
        }
        var protectedParts = new List<string>();
        foreach (var part in parts.Keys.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (excluded.Contains(part)) continue;
            if (options.PartFilter != null && !options.PartFilter(part)) continue;
            protectedParts.Add(part);
        }
        if (protectedParts.Count == 0)
            throw new InvalidDataException("No package parts selected for signature reference protection.");
        if (protectedParts.Count > l.MaxReferencesPerSignature)
            throw new InvalidDataException("Protected reference count exceeds MaxReferencesPerSignature.");

        var refElements = new List<XElement>(protectedParts.Count);
        foreach (var part in protectedParts)
        {
            var digest = ComputeDigest(parts[part], options.CheckMethod);
            refElements.Add(OfdXml.Element("Reference",
                new XAttribute("FileRef", "/" + part),
                OfdXml.Element("CheckValue", Convert.ToBase64String(digest))));
        }

        var providerElement = OfdXml.Element("Provider", new XAttribute("ProviderName", options.ProviderName));
        if (options.ProviderVersion != null) providerElement.SetAttributeValue("Version", options.ProviderVersion);
        if (options.ProviderCompany != null) providerElement.SetAttributeValue("Company", options.ProviderCompany);
        if (options.ProviderProtocolVer != null) providerElement.SetAttributeValue("ProtocolVer", options.ProviderProtocolVer);

        var sigMethod = options.SignatureMethod
            ?? OfdInternationalSigning.TryResolveSignatureMethodOid(options.Container)
            ?? Sm2WithSm3Oid;
        var sigDate = options.SignatureDateTime ?? DateTime.Now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);

        var signedInfo = OfdXml.Element("SignedInfo",
            providerElement,
            OfdXml.Element("SignatureMethod", sigMethod),
            OfdXml.Element("SignatureDateTime", sigDate),
            OfdXml.Element("References", new XAttribute("CheckMethod", options.CheckMethod), refElements));

        if (options.StampAnnots != null)
        {
            foreach (var stamp in options.StampAnnots)
            {
                var sa = OfdXml.Element("StampAnnot",
                    new XAttribute("ID", stamp.Id),
                    new XAttribute("PageRef", stamp.PageRef),
                    new XAttribute("Boundary", stamp.Boundary.ToString()));
                if (stamp.Clip is { } clip) sa.SetAttributeValue("Clip", clip.ToString());
                signedInfo.Add(sa);
            }
        }

        var signatureDoc = OfdXml.Document(OfdXml.Element("Signature", signedInfo, OfdXml.Element("SignedValue", "SignedValue.dat")));
        var descriptionBytes = OfdXml.Serialize(signatureDoc);
        // Ensure our serialized Signature.xml passes the existing strict bounded parser.
        _ = OfdSignatureDescription.Parse(LoadXmlRoot(descriptionBytes, "Signature", l), l.MaxReferencesPerSignature);

        OfdSignatureType sigType;
        string containerKind;
        byte[] signedValueBytes;

        if (options.Container is OfdDigitalSignContainerOptions ds)
        {
            sigType = OfdSignatureType.Sign;
            containerKind = "GBT35275";
            var signerLimits = new SignedDataSignerLimits(
                MaxOriginalBytes: (int)Math.Clamp(l.MaxPartBytes, 1, 64L * 1024 * 1024),
                MaxCertificateBytes: (int)Math.Clamp(l.MaxSignedValueBytes, 1, 64L * 1024 * 1024));
            signedValueBytes = ds.FixedK is null
                ? SignedDataSigner.Sign(descriptionBytes, ds.PrivateKey, ds.CertificateDer, ds.EnableFileHashBase64, signerLimits)
                : SignedDataSigner.SignWithFixedK(descriptionBytes, ds.PrivateKey, ds.CertificateDer, ds.FixedK, ds.EnableFileHashBase64, signerLimits);
        }
        else if (options.Container is OfdSesSignContainerOptions ses)
        {
            sigType = OfdSignatureType.Seal;
            var sesVersion = SesStructure.DetectSealVersion(ses.SealDer);
            if (sesVersion is not (SesVersion.V1 or SesVersion.V4 or SesVersion.V5))
                throw new NotSupportedException($"OFD document SES signing supports v1/v4/v5 seals only; detected v{(int)sesVersion}.");

            var dataHash = ComputeDigest(descriptionBytes, options.CheckMethod);
            var propertyInfo = "/" + descriptionPart;
            var timeInfo = ses.TimeInfo ?? DateTime.UtcNow.ToString("yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture);

            if (sesVersion == SesVersion.V1)
            {
                if (ses.TimeStamp is not null)
                    throw new NotSupportedException("SES v1 signatures do not support timeStamp.");
                containerKind = "SESv1";
                var seal = SesStructure.ParseSeal(ses.SealDer);
                var tbs = new SesTbsSign(1, seal, Encoding.ASCII.GetBytes(timeInfo), dataHash, propertyInfo, (byte[])ses.SignerCertificateDer.Clone(), Sm2WithSm3Oid);
                var tbsDer = SesStructureBuilder.TbsV1(tbs, new SesBuilderLimits());
                var rawSig = ses.FixedK is null
                    ? Sm2Signature.Sign(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId)
                    : Sm2Signature.SignWithFixedK(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId, ses.FixedK);
                var sigDer = EncodeDerSignature(rawSig);
                var sesSig = new SesSignature(tbs, sigDer);
                signedValueBytes = SesStructureBuilder.BuildSignatureV1(sesSig);
            }
            else if (sesVersion == SesVersion.V4)
            {
                containerKind = "SESv4";
                var seal = SesStructure.ParseSealV4(ses.SealDer);
                var tbs = new SesV4TbsSign(4, seal, timeInfo, dataHash, propertyInfo, Array.Empty<SesExtData>());
                var tbsDer = SesStructureBuilder.TbsV4(tbs, new SesBuilderLimits());
                var rawSig = ses.FixedK is null
                    ? Sm2Signature.Sign(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId)
                    : Sm2Signature.SignWithFixedK(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId, ses.FixedK);
                var sigDer = EncodeDerSignature(rawSig);
                var tsBytes = ses.TimeStamp is not null
                    ? (byte[])ses.TimeStamp.Clone()
                    : (ses.TimestampTokenProvider is not null
                        ? OfdTimestampTools.ExtractTokenFromResponse(ses.TimestampTokenProvider(OfdTimestampTools.CreateTimeStampRequest(tbsDer)))
                        : null);
                var sesSig = new SesV4Signature(tbs, (byte[])ses.SignerCertificateDer.Clone(), Sm2WithSm3Oid, sigDer, tsBytes);
                signedValueBytes = SesStructureBuilder.BuildSignatureV4(sesSig);
            }
            else
            {
                containerKind = "SESv5";
                var seal = SesStructure.ParseSealV5(ses.SealDer);
                var tbs = new SesV5TbsSign(5, seal, timeInfo, dataHash, propertyInfo, Array.Empty<SesExtData>());
                var tbsDer = SesStructureBuilder.TbsV5(tbs, new SesBuilderLimits());
                var rawSig = ses.FixedK is null
                    ? Sm2Signature.Sign(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId)
                    : Sm2Signature.SignWithFixedK(ses.SignerPrivateKey, tbsDer, Sm2Signature.DefaultUserId, ses.FixedK);
                var sigDer = EncodeDerSignature(rawSig);
                var tsBytes = ses.TimeStamp is not null
                    ? (byte[])ses.TimeStamp.Clone()
                    : (ses.TimestampTokenProvider is not null
                        ? OfdTimestampTools.ExtractTokenFromResponse(ses.TimestampTokenProvider(OfdTimestampTools.CreateTimeStampRequest(tbsDer)))
                        : null);
                var sesSig = new SesV5Signature(tbs, (byte[])ses.SignerCertificateDer.Clone(), Sm2WithSm3Oid, sigDer, tsBytes);
                signedValueBytes = SesStructureBuilder.BuildSignatureV5(sesSig);
            }
        }
        else if (options.Container is OfdExternalSignContainerOptions ext)
        {
            ArgumentNullException.ThrowIfNull(ext.CertificateDer);
            ArgumentNullException.ThrowIfNull(ext.BuildSignedValue);
            sigType = ext.SignatureType;
            containerKind = string.IsNullOrWhiteSpace(ext.ContainerKind) ? "EXTERNAL" : ext.ContainerKind.Trim();
            signedValueBytes = ext.BuildSignedValue((byte[])descriptionBytes.Clone())
                ?? throw new InvalidDataException("External signer returned null SignedValue bytes.");
            if (signedValueBytes.Length == 0 || signedValueBytes.Length > l.MaxSignedValueBytes)
                throw new InvalidDataException("External signer SignedValue byte count is empty or exceeds MaxSignedValueBytes.");
        }
        else if (options.Container is OfdExternalSm2SignContainerOptions extSm2)
        {
            ArgumentNullException.ThrowIfNull(extSm2.CertificateDer);
            ArgumentNullException.ThrowIfNull(extSm2.SignDigest);
            sigType = OfdSignatureType.Sign;
            containerKind = "GBT35275";
            var digest = Sm3ReferenceDigest.HashData(descriptionBytes);
            var attached = extSm2.EnableFileHashBase64
                ? Encoding.ASCII.GetBytes(Convert.ToBase64String(digest))
                : digest;
            var rawOrDerSig = extSm2.SignDigest((byte[])attached.Clone())
                ?? throw new InvalidDataException("External SM2 signer returned null signature bytes.");
            var sigDer = rawOrDerSig.Length == Sm2Signature.SignatureSize
                ? EncodeDerSignature(rawOrDerSig)
                : rawOrDerSig;
            var builderLimits = new SignedDataBuilderLimits(
                MaxPlaintextBytes: (int)Math.Clamp(l.MaxPartBytes, 1, 64L * 1024 * 1024),
                MaxCertificateBytes: (int)Math.Clamp(l.MaxSignedValueBytes, 1, 64L * 1024 * 1024));
            signedValueBytes = SignedDataBuilder.Build(
                attached,
                [new CertSig(sigDer, extSm2.CertificateDer)],
                extSm2.ExtraCertificates,
                builderLimits);
        }
        else if (options.Container is OfdRsaSignContainerOptions or OfdEcdsaSignContainerOptions or OfdExternalCmsSignContainerOptions)
        {
            sigType = OfdSignatureType.Sign;
            (containerKind, signedValueBytes) = OfdInternationalSigning.SignDescription(descriptionBytes, options.Container, l);
        }
        else
        {
            throw new NotSupportedException("Unsupported signing container options.");
        }

        // Build updated Signatures.xml
        var baseLocForIndex = RelativeBaseLoc(PackagePath.Directory(signaturesPart), descriptionPart);
        var updatedEntries = new List<OfdSignatureEntry>(existingEntries)
        {
            new OfdSignatureEntry(sigId, baseLocForIndex, sigType, relativeId)
        };
        var indexRoot = OfdXml.Element("Signatures", OfdXml.Element("MaxSignId", sigId));
        foreach (var e in updatedEntries)
        {
            var el = OfdXml.Element("Signature",
                new XAttribute("ID", e.Id),
                new XAttribute("Type", e.Type == OfdSignatureType.Seal ? "Seal" : "Sign"),
                new XAttribute("BaseLoc", e.BaseLocation));
            if (e.Relative != null) el.SetAttributeValue("Relative", e.Relative);
            indexRoot.Add(el);
        }
        var indexBytes = OfdXml.Serialize(OfdXml.Document(indexRoot));
        _ = OfdSignatureIndex.Parse(LoadXmlRoot(indexBytes, "Signatures", l), l.MaxSignatures);

        parts[signaturesPart] = indexBytes;
        parts[descriptionPart] = descriptionBytes;
        parts[signedValuePart] = signedValueBytes;

        var packageBytes = BuildDeterministicPackage(parts);
        return new OfdDocumentSignResult(
            packageBytes,
            sigId,
            relativeId,
            sigType,
            containerKind,
            "/" + signaturesPart,
            "/" + descriptionPart,
            "/" + signedValuePart,
            protectedParts.Count,
            ofdXmlUpdated,
            "NOT_VERIFIED");
    }

    /// <summary>Cryptographically validate all signatures declared on the selected document inside an OFD package:
    /// checks Relative chains, cross-document aliasing, SM3/SHA-256 reference digests against actual package bytes,
    /// and verifies each SignedValue (GB/T 35275 SignedData or SES v4/v5 SES_Signature + SESeal).
    /// CertificateTrustStatus is always NOT_VERIFIED.</summary>
    public static OfdDocumentValidateReport Validate(
        OfdPackage package,
        int documentIndex = 0,
        OfdDocumentValidateOptions? options = null,
        OfdDocumentSigningLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        var opts = options ?? new OfdDocumentValidateOptions();
        ArgumentNullException.ThrowIfNull(package);
        if (!package.Contains(OfdRootPart))
            throw new InvalidDataException("OFD package is missing required OFD.xml.");

        var ofdRoot = ParseOfdRoot(ReadPartBounded(package, OfdRootPart, l.MaxPartBytes), l);
        if (documentIndex < 0 || documentIndex >= ofdRoot.Documents.Count)
            throw new ArgumentOutOfRangeException(nameof(documentIndex));

        var body = ofdRoot.Documents[documentIndex];
        var docRootPart = PackagePath.Resolve("", body.DocumentRoot);
        if (body.Signatures is null)
        {
            return new OfdDocumentValidateReport(
                IsSigned: false,
                AllValid: false,
                DocumentNumber: documentIndex + 1,
                SignatureCount: 0,
                MaxChainDepth: 0,
                Signatures: Array.Empty<OfdSignatureValidationItem>(),
                CertificateTrustStatus: "NOT_VERIFIED",
                Scope: ValidationScope,
                Message: "Document has no declared signatures.");
        }

        // Read selected document's signature index & descriptions, plus cross-document aliasing check.
        var xmlPaths = new HashSet<string>(StringComparer.Ordinal) { OfdRootPart };
        var selectedIndexPart = ResolveLocation("", body.Signatures, "OFD/DocBody/Signatures");
        if (!selectedIndexPart.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Signatures index part must end with .xml.");
        xmlPaths.Add(selectedIndexPart);
        var selectedIndex = OfdSignatureIndex.Parse(LoadXmlRoot(ReadPartBounded(package, selectedIndexPart, l.MaxPartBytes), "Signatures", l), l.MaxSignatures);

        if (ofdRoot.Documents.Count > 1)
        {
            var selectedSet = new HashSet<string>(StringComparer.Ordinal) { selectedIndexPart };
            foreach (var e in selectedIndex.Entries)
            {
                var descPart = ResolveLocation(PackagePath.Directory(selectedIndexPart), e.BaseLocation, "Signature/@BaseLoc");
                selectedSet.Add(descPart);
                var desc = OfdSignatureDescription.Parse(LoadXmlRoot(ReadPartBounded(package, descPart, l.MaxPartBytes), "Signature", l), l.MaxReferencesPerSignature);
                selectedSet.Add(ResolveLocation(PackagePath.Directory(descPart), desc.SignedValue, "Signature/SignedValue"));
            }
            for (var other = 0; other < ofdRoot.Documents.Count; other++)
            {
                if (other == documentIndex) continue;
                var otherSig = ofdRoot.Documents[other].Signatures;
                if (otherSig is null) continue;
                var otherIdxPart = ResolveLocation("", otherSig, "OFD/DocBody/Signatures");
                if (selectedSet.Contains(otherIdxPart))
                    throw new NotSupportedException("Cross-document signature index aliasing is unsupported.");
                var otherIdx = OfdSignatureIndex.Parse(LoadXmlRoot(ReadPartBounded(package, otherIdxPart, l.MaxPartBytes), "Signatures", l), l.MaxSignatures);
                foreach (var e in otherIdx.Entries)
                {
                    var otherDesc = ResolveLocation(PackagePath.Directory(otherIdxPart), e.BaseLocation, "Signature/@BaseLoc");
                    var parsedDesc = OfdSignatureDescription.Parse(LoadXmlRoot(ReadPartBounded(package, otherDesc, l.MaxPartBytes), "Signature", l), l.MaxReferencesPerSignature);
                    var otherVal = ResolveLocation(PackagePath.Directory(otherDesc), parsedDesc.SignedValue, "Signature/SignedValue");
                    if (selectedSet.Contains(otherDesc) || selectedSet.Contains(otherVal))
                        throw new NotSupportedException("Cross-document signature part aliasing is unsupported.");
                }
            }
        }

        if (selectedIndex.Entries.Count == 0)
        {
            return new OfdDocumentValidateReport(
                IsSigned: false,
                AllValid: false,
                DocumentNumber: documentIndex + 1,
                SignatureCount: 0,
                MaxChainDepth: 0,
                Signatures: Array.Empty<OfdSignatureValidationItem>(),
                CertificateTrustStatus: "NOT_VERIFIED",
                Scope: ValidationScope,
                Message: "Signatures.xml declares zero Signature entries.");
        }

        // Validate Relative chain.
        var byId = new Dictionary<string, OfdSignatureEntry>(StringComparer.Ordinal);
        foreach (var e in selectedIndex.Entries)
        {
            if (!byId.TryAdd(e.Id, e)) throw new InvalidDataException($"Duplicate signature ID '{e.Id}'.");
        }
        foreach (var e in selectedIndex.Entries)
        {
            if (e.Relative is null) continue;
            if (e.Relative == e.Id) throw new NotSupportedException($"Signature '{e.Id}' Relative must not reference itself.");
            if (!byId.ContainsKey(e.Relative)) throw new InvalidDataException($"Signature '{e.Id}' Relative references undeclared ID '{e.Relative}'.");
        }
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        int Depth(string id)
        {
            if (depths.TryGetValue(id, out var cached)) return cached;
            if (!visiting.Add(id)) throw new NotSupportedException($"Signature Relative chain contains a cycle at '{id}'.");
            var rel = byId[id].Relative;
            var d = rel is null ? 0 : Depth(rel) + 1;
            if (d > l.MaxChainDepth) throw new InvalidDataException("Signature Relative chain depth exceeds MaxChainDepth.");
            visiting.Remove(id);
            depths.Add(id, d);
            return d;
        }
        foreach (var e in selectedIndex.Entries) _ = Depth(e.Id);

        // Pre-scan description/value parts for duplicate/aliasing prevention.
        var descriptions = new HashSet<string>(StringComparer.Ordinal);
        var values = new HashSet<string>(StringComparer.Ordinal);
        var itemsMeta = new List<(OfdSignatureEntry Entry, string DescriptionPart, byte[] DescriptionBytes, OfdSignatureDescription Description, string SignedValuePart)>();
        foreach (var entry in selectedIndex.Entries)
        {
            var descPart = ResolveLocation(PackagePath.Directory(selectedIndexPart), entry.BaseLocation, "Signature/@BaseLoc");
            if (!descPart.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                throw new NotSupportedException("Signature description part must end with .xml.");
            if (!descriptions.Add(descPart) || xmlPaths.Contains(descPart) || values.Contains(descPart))
                throw new InvalidDataException("Signature description path alias/duplicate.");
            var descBytes = ReadPartBounded(package, descPart, l.MaxPartBytes);
            var desc = OfdSignatureDescription.Parse(LoadXmlRoot(descBytes, "Signature", l), l.MaxReferencesPerSignature);
            var valPart = ResolveLocation(PackagePath.Directory(descPart), desc.SignedValue, "Signature/SignedValue");
            if (xmlPaths.Contains(valPart) || descriptions.Contains(valPart) || !values.Add(valPart))
                throw new InvalidDataException("SignedValue path aliases metadata or another SignedValue.");
            itemsMeta.Add((entry, descPart, descBytes, desc, valPart));
        }

        long totalWork = 0;
        var partDigestCache = new Dictionary<(string Part, string Method), byte[]>();
        var results = new List<OfdSignatureValidationItem>(itemsMeta.Count);
        string? trustStatusOverall = null;
        var anyTrustVerified = false;

        foreach (var (entry, descPart, descBytes, desc, valPart) in itemsMeta)
        {
            var checkMethod = desc.References.CheckMethod switch
            {
                "SM3" => "SM3",
                "SHA256" or "SHA-256" => desc.References.CheckMethod,
                "1.2.156.10197.1.401" when opts.AllowCompatibilityVariants => "SM3",
                "2.16.840.1.101.3.4.2.1" when opts.AllowCompatibilityVariants => "SHA-256",
                "SHA1" or "SHA-1" or "1.3.14.3.2.26" when opts.AllowCompatibilityVariants => "SHA-1",
                "SHA384" or "SHA-384" or "2.16.840.1.101.3.4.2.2" when opts.AllowCompatibilityVariants => "SHA-384",
                "SHA512" or "SHA-512" or "2.16.840.1.101.3.4.2.3" when opts.AllowCompatibilityVariants => "SHA-512",
                _ => throw new NotSupportedException("Signature verification requires explicit CheckMethod SM3, SHA256 or SHA-256.")
            };

            var seenRefs = new HashSet<string>(StringComparer.Ordinal);
            var refMatched = 0;
            var refMismatches = new List<string>();
            foreach (var r in desc.References.References)
            {
                var refPart = PackagePath.Resolve("", r.FileRef);
                if (r.FileRef != "/" + refPart || !seenRefs.Add(refPart))
                    throw new InvalidDataException($"Reference FileRef must be unique and canonical: '{r.FileRef}'.");
                if (refPart == descPart || refPart == valPart)
                    throw new NotSupportedException("Reference FileRef must not reference its own Signature.xml or SignedValue.");
                var expectedDigest = Convert.FromBase64String(r.CheckValueBase64);
                var expectedDigestLen = checkMethod switch
                {
                    "SHA-1" or "SHA1" => 20,
                    "SHA-384" or "SHA384" => 48,
                    "SHA-512" or "SHA512" => 64,
                    _ => 32
                };
                if (expectedDigest.Length != expectedDigestLen)
                    throw new InvalidDataException($"Reference CheckValue must be {expectedDigestLen} bytes.");

                if (!partDigestCache.TryGetValue((refPart, checkMethod), out var actualDigest))
                {
                    var len = package.GetPartLength(refPart);
                    if (len > l.MaxPartBytes || len > l.MaxWorkBytes - totalWork)
                        throw new InvalidDataException("Reference verification work budget exceeded.");
                    var partBytes = package.ReadPart(refPart, l.MaxPartBytes);
                    totalWork += partBytes.LongLength;
                    actualDigest = ComputeDigest(partBytes, checkMethod);
                    partDigestCache[(refPart, checkMethod)] = actualDigest;
                }

                if (CryptographicOperations.FixedTimeEquals(expectedDigest, actualDigest))
                    refMatched++;
                else
                    refMismatches.Add("/" + refPart);
            }

            var allRefsMatch = refMismatches.Count == 0 && refMatched == desc.References.References.Count;
            var coversOfdXml = seenRefs.Contains(OfdRootPart);
            var coversDocRoot = seenRefs.Contains(docRootPart);

            var svLen = package.GetPartLength(valPart);
            if (svLen > l.MaxSignedValueBytes || svLen > l.MaxWorkBytes - totalWork)
                throw new InvalidDataException("SignedValue byte/work budget exceeded.");
            var svBytes = package.ReadPart(valPart, l.MaxSignedValueBytes);
            totalWork += svBytes.LongLength;

            var cryptoOutcome = VerifySignedValue(entry.Type, descPart, descBytes, svBytes, checkMethod, opts.VerifySealSignature, opts.AllowCompatibilityVariants, l);
            var itemValid = allRefsMatch
                && cryptoOutcome.DigestMatches
                && cryptoOutcome.PropertyInfoMatches
                && cryptoOutcome.SignatureValid
                && (!opts.VerifySealSignature || (cryptoOutcome.SealSignatureValid ?? true))
                && (!opts.RequireOfdXmlAndDocRootCoverage || (coversOfdXml && coversDocRoot));

            var hit = !allRefsMatch ? $"Reference digest mismatch: {string.Join(", ", refMismatches)}"
                : !itemValid && string.IsNullOrEmpty(cryptoOutcome.Hit) && opts.RequireOfdXmlAndDocRootCoverage && !(coversOfdXml && coversDocRoot) ? "Missing OFD.xml or DocumentRoot reference coverage."
                : cryptoOutcome.Hit;

            if (opts.Trust is { TrustAnchors.Count: > 0 } trustOpts)
            {
                var mergedIntermediates = cryptoOutcome.EmbeddedIntermediatesDer is { Count: > 0 }
                    ? (trustOpts.IntermediateCertificates is { Count: > 0 }
                        ? trustOpts.IntermediateCertificates.Concat(cryptoOutcome.EmbeddedIntermediatesDer).ToArray()
                        : cryptoOutcome.EmbeddedIntermediatesDer)
                    : trustOpts.IntermediateCertificates;
                var effectiveTrustOpts = trustOpts with { IntermediateCertificates = mergedIntermediates };

                if (cryptoOutcome.SignerCertsDer.Count == 0)
                {
                    itemValid = false;
                    trustStatusOverall ??= "UNTRUSTED";
                    if (string.IsNullOrEmpty(hit)) hit = "No matching signer certificate embedded in SignedValue.";
                }
                else
                {
                    foreach (var certDer in cryptoOutcome.SignerCertsDer)
                    {
                        var certTrust = OfdCertificateTrust.VerifyChain(certDer, effectiveTrustOpts);
                        if (!certTrust.Trusted)
                        {
                            itemValid = false;
                            trustStatusOverall ??= certTrust.Status;
                            if (string.IsNullOrEmpty(hit)) hit = certTrust.Hit;
                        }
                        else
                        {
                            anyTrustVerified = true;
                        }
                    }
                }
                if (opts.VerifySealSignature && cryptoOutcome.SealCertDer != null)
                {
                    var sealTrust = OfdCertificateTrust.VerifyChain(cryptoOutcome.SealCertDer, effectiveTrustOpts);
                    if (!sealTrust.Trusted)
                    {
                        itemValid = false;
                        trustStatusOverall ??= sealTrust.Status;
                        if (string.IsNullOrEmpty(hit)) hit = sealTrust.Hit;
                    }
                    else
                    {
                        anyTrustVerified = true;
                    }
                }
            }

            results.Add(new OfdSignatureValidationItem(
                entry.Id,
                entry.Type,
                entry.Relative,
                depths[entry.Id],
                "/" + descPart,
                "/" + valPart,
                cryptoOutcome.ContainerKind,
                checkMethod,
                desc.References.References.Count,
                refMatched,
                allRefsMatch,
                coversOfdXml,
                coversDocRoot,
                cryptoOutcome.DigestMatches,
                cryptoOutcome.PropertyInfoMatches,
                cryptoOutcome.SignatureValid,
                cryptoOutcome.SealSignatureValid,
                cryptoOutcome.SignerSubject,
                itemValid,
                hit,
                Array.AsReadOnly(refMismatches.ToArray())));
        }

        var allValid = results.All(x => x.Valid);
        var maxDepth = depths.Count == 0 ? 0 : depths.Values.Max();
        var certStatus = (opts.Trust is { TrustAnchors.Count: > 0 })
            ? (trustStatusOverall ?? (anyTrustVerified ? "VERIFIED" : "UNTRUSTED"))
            : "NOT_VERIFIED";
        return new OfdDocumentValidateReport(
            IsSigned: true,
            AllValid: allValid,
            DocumentNumber: documentIndex + 1,
            SignatureCount: results.Count,
            MaxChainDepth: maxDepth,
            Signatures: Array.AsReadOnly(results.ToArray()),
            CertificateTrustStatus: certStatus,
            Scope: ValidationScope,
            Message: allValid ? "All declared signature references and cryptographic signatures verified." : "One or more signature checks failed.");
    }

    private sealed record CryptoVerifyOutcome(
        string ContainerKind,
        bool DigestMatches,
        bool PropertyInfoMatches,
        bool SignatureValid,
        bool? SealSignatureValid,
        string? SignerSubject,
        string Hit,
        IReadOnlyList<byte[]> SignerCertsDer,
        byte[]? SealCertDer = null,
        IReadOnlyList<byte[]>? EmbeddedIntermediatesDer = null);

    private static (IReadOnlyList<byte[]> SignerCerts, IReadOnlyList<byte[]> Intermediates) PartitionSignedDataCerts(SignedDataInfo signedData)
    {
        var signerIndices = new HashSet<int>();
        for (var i = 0; i < signedData.Certificates.Count; i++)
        {
            X509Certificate parsed;
            try { parsed = X509Structure.ParseCertificate(signedData.Certificates[i]); }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException) { continue; }
            var certDn = OfdCertificateTrust.FormatDn(parsed.Tbs.Issuer);
            if (signedData.SignerInfos.Any(si =>
                string.Equals(OfdCertificateTrust.FormatDn(si.Issuer), certDn, StringComparison.Ordinal) &&
                SerialBytesEqual(si.SerialNumber, parsed.Tbs.SerialNumber)))
            {
                signerIndices.Add(i);
            }
        }
        if (signerIndices.Count == 0)
            return (signedData.Certificates, Array.Empty<byte[]>());
        var signers = new List<byte[]>(signerIndices.Count);
        var inters = new List<byte[]>(signedData.Certificates.Count - signerIndices.Count);
        for (var i = 0; i < signedData.Certificates.Count; i++)
        {
            if (signerIndices.Contains(i)) signers.Add(signedData.Certificates[i]);
            else inters.Add(signedData.Certificates[i]);
        }
        return (signers, inters);
    }

    private static bool SerialBytesEqual(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b)
    {
        var ai = 0; while (ai < a.Length - 1 && a[ai] == 0) ai++;
        var bi = 0; while (bi < b.Length - 1 && b[bi] == 0) bi++;
        return a[ai..].SequenceEqual(b[bi..]);
    }

    private static CryptoVerifyOutcome VerifySignedValue(
        OfdSignatureType declaredType,
        string descriptionPart,
        byte[] descriptionBytes,
        byte[] signedValueBytes,
        string checkMethod,
        bool verifySeal,
        bool allowCompatVariants,
        OfdDocumentSigningLimits l)
    {
        if (signedValueBytes.Length == 0)
            return new CryptoVerifyOutcome(declaredType == OfdSignatureType.Seal ? "SES" : "GBT35275", false, false, false, null, null, "SignedValue is empty.", Array.Empty<byte[]>());

        if (declaredType == OfdSignatureType.Sign)
        {
            var maxOrig = (int)Math.Clamp(l.MaxPartBytes, 1, 64L * 1024 * 1024);
            var maxSv = (int)Math.Clamp(l.MaxSignedValueBytes, 1, 64L * 1024 * 1024);
            var verifyLimits = new SignedDataVerifyLimits(MaxOriginalBytes: maxOrig, MaxSignedValueBytes: maxSv, MaxCertificateBytes: maxSv, AllowCompatibilityVariants: allowCompatVariants);
            var parseLimits = new SignedDataLimits(MaxInputBytes: maxSv, MaxContentBytes: maxSv, MaxEncryptedDigestBytes: maxSv)
            {
                AllowDetachedContent = allowCompatVariants,
                AllowBer = allowCompatVariants
            };
            var res = SignedDataVerifier.Verify(descriptionBytes, signedValueBytes, verifyLimits);
            var digestOk = res.ContentMatchesDigest || res.ContentIsBase64Digest;
            var sigOk = res.Info.Result;
            var subject = res.Signers.FirstOrDefault(s => s.CertificateFound)?.CertificateSubject;
            var env = SignedDataStructure.Parse(signedValueBytes, parseLimits);
            var (signerCerts, intermediates) = PartitionSignedDataCerts(env.SignedData);
            return new CryptoVerifyOutcome(OfdInternationalSigning.ClassifyCmsContainerKind(env), digestOk, true, sigOk, null, subject, res.Info.Hit, signerCerts, null, intermediates);
        }

        // Electronic Seal (SES v1 / v4 / v5)
        var version = SesStructure.DetectSignatureVersion(signedValueBytes);
        var sigOuterChildren = SliceOuterSequenceChildren(signedValueBytes);
        if ((version == SesVersion.V1 && sigOuterChildren.Count != 2) || (version != SesVersion.V1 && sigOuterChildren.Count < 4))
            throw new InvalidDataException("Malformed SES_Signature DER structure.");
        var rawTbsSign = sigOuterChildren[0];
        var tbsChildren = SliceOuterSequenceChildren(rawTbsSign);
        if ((version == SesVersion.V1 && tbsChildren.Count != 7) || (version != SesVersion.V1 && tbsChildren.Count < 5))
            throw new InvalidDataException("Malformed TBS_Sign DER structure.");
        var rawSeal = tbsChildren[1];
        var sealChildren = SliceOuterSequenceChildren(rawSeal);
        if ((version == SesVersion.V1 && sealChildren.Count != 2) || (version != SesVersion.V1 && sealChildren.Count < 4))
            throw new InvalidDataException("Malformed SESeal DER structure.");
        var rawSealInfo = sealChildren[0];

        byte[] dataHash;
        string propertyInfo;
        byte[] signerCertDer;
        byte[] sigDer;
        byte[] sealCertDer;
        byte[] sealSigDer;

        if (version == SesVersion.V1)
        {
            var sesSig = SesStructure.ParseSignature(signedValueBytes);
            dataHash = sesSig.ToSign.DataHash;
            propertyInfo = sesSig.ToSign.PropertyInfo;
            signerCertDer = sesSig.ToSign.CertDer;
            sigDer = sesSig.SignatureValue;
            sealCertDer = sesSig.ToSign.Seal.SignInfo.CertDer;
            sealSigDer = sesSig.ToSign.Seal.SignInfo.SignData;
        }
        else if (version == SesVersion.V4)
        {
            var sesSig = SesStructure.ParseSignatureV4(signedValueBytes);
            dataHash = sesSig.ToSign.DataHash;
            propertyInfo = sesSig.ToSign.PropertyInfo;
            signerCertDer = sesSig.CertDer;
            sigDer = sesSig.SignatureValue;
            sealCertDer = sesSig.ToSign.Seal.CertDer;
            sealSigDer = sesSig.ToSign.Seal.SignedValue;
        }
        else if (version == SesVersion.V5)
        {
            var sesSig = SesStructure.ParseSignatureV5(signedValueBytes);
            dataHash = sesSig.ToSign.DataHash;
            propertyInfo = sesSig.ToSign.PropertyInfo;
            signerCertDer = sesSig.CertDer;
            sigDer = sesSig.SignatureValue;
            sealCertDer = sesSig.ToSign.Seal.CertDer;
            sealSigDer = sesSig.ToSign.Seal.SignedValue;
        }
        else
        {
            throw new NotSupportedException($"Unsupported SES signature version {version}.");
        }

        var expectedHash = ComputeDigest(descriptionBytes, checkMethod);
        var digestMatches = dataHash.AsSpan().SequenceEqual(expectedHash);
        var propertyInfoMatches = propertyInfo == "/" + descriptionPart;

        var (signerPub, signerSubject) = ExtractSm2PublicKeyAndSubject(signerCertDer);
        var sigValid = VerifyDerSm2Signature(signerPub, rawTbsSign, sigDer, allowCompatVariants);

        bool? sealSigValid = null;
        if (verifySeal)
        {
            var (sealPub, _) = ExtractSm2PublicKeyAndSubject(sealCertDer);
            sealSigValid = VerifyDerSm2Signature(sealPub, rawSealInfo, sealSigDer, allowCompatVariants);
        }

        var hit = !digestMatches ? "SES TBS_Sign dataHash mismatch with Signature.xml."
            : !propertyInfoMatches ? $"SES TBS_Sign propertyInfo '{propertyInfo}' does not match '/{descriptionPart}'."
            : !sigValid ? "SES_Signature cryptographic signature verification failed."
            : (verifySeal && sealSigValid == false) ? "SESeal inner signature verification failed."
            : "";

        return new CryptoVerifyOutcome($"SESv{(int)version}", digestMatches, propertyInfoMatches, sigValid, sealSigValid, signerSubject, hit, [signerCertDer], sealCertDer);
    }

    private static (byte[] PublicKey, string Subject) ExtractSm2PublicKeyAndSubject(byte[] certDer)
    {
        var cert = X509Structure.ParseCertificate(certDer);
        var spki = cert.Tbs.SubjectPublicKeyInfo;
        if (spki.Algorithm.Algorithm is not (SignedDataVerifier.IdEcPublicKey or SignedDataVerifier.Sm2CurveOid))
            throw new InvalidDataException("Signing certificate public key is not an SM2/EC key (id-ecPublicKey or sm2).");
        var pub = spki.PublicKey;
        if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
            throw new InvalidDataException("Signing certificate SM2 public key must be a 65-byte uncompressed point (0x04||X||Y).");
        var rdns = new List<string>();
        foreach (var rdn in cert.Tbs.Subject.Rdns)
            rdns.Add(string.Join("+", rdn.Attributes.Select(a => (a.Name ?? a.Type) + "=" + a.Value)));
        return (pub, string.Join(",", rdns));
    }

    private static bool VerifyDerSm2Signature(byte[] publicKey, byte[] message, byte[] derSig, bool allowEmptyUserId = false)
    {
        if (!SignedDataVerifier.TryParseSignature(derSig, out var rawSig)) return false;
        try
        {
            if (Sm2Signature.Verify(publicKey, message, rawSig, Sm2Signature.DefaultUserId))
                return true;
            return allowEmptyUserId && Sm2Signature.Verify(publicKey, message, rawSig, ReadOnlySpan<byte>.Empty);
        }
        catch (Exception e) when (e is ArgumentException or InvalidDataException) { return false; }
    }

    /// <summary>Extract the exact DER TLV byte slices of the immediate children of a DER SEQUENCE.</summary>
    private static List<byte[]> SliceOuterSequenceChildren(byte[] sequenceDer)
    {
        if (sequenceDer.Length < 2 || sequenceDer[0] != 0x30)
            throw new InvalidDataException("Expected DER SEQUENCE.");
        var (_, headerLen, contentLen) = ReadTlvHeader(sequenceDer, 0);
        if (headerLen + contentLen != sequenceDer.Length)
            throw new InvalidDataException("Unexpected trailing bytes after DER SEQUENCE.");
        var result = new List<byte[]>();
        var pos = headerLen;
        var end = headerLen + contentLen;
        while (pos < end)
        {
            var (_, hLen, cLen) = ReadTlvHeader(sequenceDer, pos);
            var total = hLen + cLen;
            if (pos + total > end) throw new InvalidDataException("Truncated DER child element.");
            result.Add(sequenceDer.AsSpan(pos, total).ToArray());
            pos += total;
        }
        return result;
    }

    private static (byte Tag, int HeaderLen, int ContentLen) ReadTlvHeader(byte[] data, int offset)
    {
        if (offset + 2 > data.Length) throw new InvalidDataException("Truncated DER TLV header.");
        var tag = data[offset];
        var lenByte = data[offset + 1];
        if ((lenByte & 0x80) == 0)
            return (tag, 2, lenByte);
        var count = lenByte & 0x7F;
        if (count is 0 or > 4 || offset + 2 + count > data.Length)
            throw new InvalidDataException("Invalid or indefinite DER length.");
        var len = 0;
        for (var i = 0; i < count; i++)
            len = (len << 8) | data[offset + 2 + i];
        if (len < 0) throw new InvalidDataException("Negative DER length.");
        return (tag, 2 + count, len);
    }

    private static byte[] EncodeDerSignature(byte[] raw64)
        => DerWriter.Sequence(
            DerWriter.Integer(raw64.AsSpan(0, Sm2Signature.FieldSize)),
            DerWriter.Integer(raw64.AsSpan(Sm2Signature.FieldSize)));

    private static byte[] ComputeDigest(byte[] data, string checkMethod) => checkMethod switch
    {
        "SM3" => Sm3ReferenceDigest.HashData(data),
        "SHA1" or "SHA-1" => SHA1.HashData(data),
        "SHA256" or "SHA-256" => SHA256.HashData(data),
        "SHA384" or "SHA-384" => SHA384.HashData(data),
        "SHA512" or "SHA-512" => SHA512.HashData(data),
        _ => throw new NotSupportedException($"Unsupported CheckMethod: {checkMethod}.")
    };

    private static OfdRoot ParseOfdRoot(byte[] bytes, OfdDocumentSigningLimits l)
        => OfdRoot.Parse(OfdXml.Document(LoadXmlRoot(bytes, "OFD", l)));

    private static XElement LoadXmlRoot(byte[] bytes, string expectedLocalName, OfdDocumentSigningLimits l)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        var doc = OfdXml.Load(ms, l.MaxXmlCharacters);
        return OfdXml.RequireRoot(doc, expectedLocalName);
    }

    private static string ResolveLocation(string baseDir, string raw, string label)
    {
        if (string.IsNullOrEmpty(raw) || raw.Length > 1024 || raw != raw.Trim() || raw.EndsWith('/'))
            throw new InvalidDataException($"Invalid package location for {label}.");
        return PackagePath.Resolve(baseDir, raw);
    }

    private static string RelativeBaseLoc(string baseDir, string targetPart)
    {
        if (string.IsNullOrEmpty(baseDir)) return targetPart;
        var prefix = baseDir + "/";
        return targetPart.StartsWith(prefix, StringComparison.Ordinal) ? targetPart[prefix.Length..] : "/" + targetPart;
    }

    private static byte[] ReadPartBounded(OfdPackage package, string part, long maxBytes)
    {
        var len = package.GetPartLength(part);
        if (len > maxBytes) throw new InvalidDataException($"OFD part '{part}' exceeds MaxPartBytes.");
        return package.ReadPart(part, maxBytes);
    }

    private static byte[] ReadBoundedPart(OfdPackage package, string part, long maxPartBytes, long maxWorkBytes, ref long totalWork)
    {
        var len = package.GetPartLength(part);
        if (len > maxPartBytes) throw new InvalidDataException($"OFD part '{part}' exceeds MaxPartBytes.");
        if (len > maxWorkBytes - totalWork) throw new InvalidDataException("OFD document signing total work budget exceeded.");
        var bytes = package.ReadPart(part, maxPartBytes);
        if (bytes.LongLength != len) throw new InvalidDataException($"OFD part '{part}' length mismatch.");
        totalWork += bytes.LongLength;
        return bytes;
    }

    private static byte[] BuildDeterministicPackage(IReadOnlyDictionary<string, byte[]> parts)
    {
        var builder = new OfdPackageBuilder();
        foreach (var (name, bytes) in parts.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            builder.AddPart(name, bytes);
        using var output = new MemoryStream();
        builder.Write(output);
        return output.ToArray();
    }

    private static OfdDocumentSigningLimits ResolveLimits(OfdDocumentSigningLimits? limits)
    {
        var l = limits ?? new OfdDocumentSigningLimits();
        if (l.MaxSignatures is < 1 or > 128) throw new ArgumentOutOfRangeException(nameof(limits), "MaxSignatures must be 1..128.");
        if (l.MaxChainDepth is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(limits), "MaxChainDepth must be 1..64.");
        if (l.MaxReferencesPerSignature is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "MaxReferencesPerSignature must be 1..4096.");
        if (l.MaxPartBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxPartBytes must be 1..64MiB.");
        if (l.MaxSignedValueBytes is < 1 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxSignedValueBytes must be 1..16MiB.");
        if (l.MaxWorkBytes is < 1 or > 256 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxWorkBytes must be 1..256MiB.");
        if (l.MaxXmlCharacters is < 1 or > OfdXml.DefaultMaxCharacters) throw new ArgumentOutOfRangeException(nameof(limits), "MaxXmlCharacters must be 1..16MiB.");
        return l;
    }

    private const string ValidationScope = "Bounded OFD document signature validation (GM/T 0099-2020, GB/T 35275, SES v4/v5): verifies Relative chains, SM3/SHA-256 package reference digests and cryptographic SignedValue signatures. Does NOT verify X.509 certificate chains, trust anchors, CRL/OCSP revocation or validity time; CertificateTrustStatus is always NOT_VERIFIED.";
}

public sealed record OfdDocumentSigningLimits(
    int MaxSignatures = 64,
    int MaxChainDepth = 16,
    int MaxReferencesPerSignature = 4096,
    long MaxPartBytes = 16 * 1024 * 1024,
    long MaxSignedValueBytes = 16 * 1024 * 1024,
    long MaxWorkBytes = 128 * 1024 * 1024,
    long MaxXmlCharacters = 4 * 1024 * 1024);

public sealed record OfdStampAnnotSpec(string Id, string PageRef, Box Boundary, Box? Clip = null);

public abstract record OfdSignContainerOptions;

public sealed record OfdDigitalSignContainerOptions(
    byte[] PrivateKey,
    byte[] CertificateDer,
    bool EnableFileHashBase64 = false,
    byte[]? FixedK = null) : OfdSignContainerOptions;

/// <summary>Signing protection policy mirroring Java <c>SignMode</c>.</summary>
public enum OfdSignMode
{
    /// <summary>Protect all document parts including <c>OFD.xml</c> (excluding signature index/description/value).</summary>
    WholeProtected = 0,
    /// <summary>Allow subsequent chained signatures without invalidating prior references by omitting <c>OFD.xml</c>.</summary>
    ContinueSign = 1
}

public sealed record OfdSesSignContainerOptions(
    byte[] SealDer,
    byte[] SignerPrivateKey,
    byte[] SignerCertificateDer,
    string? TimeInfo = null,
    byte[]? FixedK = null,
    byte[]? TimeStamp = null) : OfdSignContainerOptions
{
    /// <summary>Optional RFC 3161 / GM/T 0033 TSA callback receiving DER <c>TimeStampReq</c> and returning DER <c>TimeStampResp</c>.</summary>
    public Func<byte[], byte[]>? TimestampTokenProvider { get; init; }
}

/// <summary>Pluggable external signer container accepting pre-built DER <c>SignedValue.dat</c> bytes from an
/// HSM, UKey, KMS, or remote signing service without exposing a raw private key to <see cref="OfdDocumentSigning"/>.</summary>
public sealed record OfdExternalSignContainerOptions(
    byte[] CertificateDer,
    Func<byte[], byte[]> BuildSignedValue,
    OfdSignatureType SignatureType = OfdSignatureType.Sign,
    string ContainerKind = "EXTERNAL") : OfdSignContainerOptions;

/// <summary>Pluggable external SM2 signer container that delegates signing of the attached SM3 digest
/// (or its Base64 ASCII representation) to an HSM/UKey/remote callback returning either raw 64-byte
/// <c>r||s</c> or DER <c>SEQUENCE { r, s }</c>, and wraps the result into a GB/T 35275 <c>SignedData</c> envelope.</summary>
public sealed record OfdExternalSm2SignContainerOptions(
    byte[] CertificateDer,
    Func<byte[], byte[]> SignDigest,
    bool EnableFileHashBase64 = false,
    IReadOnlyList<byte[]>? ExtraCertificates = null) : OfdSignContainerOptions;

public sealed record OfdDocumentSignOptions(
    OfdSignContainerOptions Container,
    string ProviderName = "ofdrw-sign",
    string? ProviderVersion = "2.5.0",
    string? ProviderCompany = "ofdrw.org",
    string? ProviderProtocolVer = null,
    string CheckMethod = "SM3",
    string? SignatureMethod = null,
    string? SignatureDateTime = null,
    string? SignatureId = null,
    bool ChainToPrevious = true,
    string? ExplicitRelativeId = null,
    int DocumentIndex = 0,
    IReadOnlyList<OfdStampAnnotSpec>? StampAnnots = null,
    Func<string, bool>? PartFilter = null)
{
    /// <summary>Signature protection mode (<see cref="OfdSignMode.WholeProtected"/> by default).</summary>
    public OfdSignMode SignMode { get; init; } = OfdSignMode.WholeProtected;
}

public sealed record OfdDocumentSignResult(
    byte[] PackageBytes,
    string SignatureId,
    string? Relative,
    OfdSignatureType SignatureType,
    string ContainerKind,
    string SignaturesPart,
    string DescriptionPart,
    string SignedValuePart,
    int ProtectedPartCount,
    bool OfdXmlUpdated,
    string CertificateTrustStatus);

public sealed record OfdDocumentValidateOptions(
    bool VerifySealSignature = true,
    bool RequireOfdXmlAndDocRootCoverage = true,
    OfdTrustVerificationOptions? Trust = null,
    bool AllowCompatibilityVariants = false);

public sealed record OfdSignatureValidationItem(
    string Id,
    OfdSignatureType Type,
    string? Relative,
    int ChainDepth,
    string DescriptionPart,
    string SignedValuePart,
    string ContainerKind,
    string CheckMethod,
    int ReferenceCount,
    int MatchedReferences,
    bool AllReferencesMatch,
    bool CoversOfdXml,
    bool CoversDocRoot,
    bool DigestMatches,
    bool PropertyInfoMatches,
    bool SignatureValid,
    bool? SealSignatureValid,
    string? SignerSubject,
    bool Valid,
    string Hit,
    IReadOnlyList<string> MismatchedReferences);

public sealed record OfdDocumentValidateReport(
    bool IsSigned,
    bool AllValid,
    int DocumentNumber,
    int SignatureCount,
    int MaxChainDepth,
    IReadOnlyList<OfdSignatureValidationItem> Signatures,
    string CertificateTrustStatus,
    string Scope,
    string Message);
