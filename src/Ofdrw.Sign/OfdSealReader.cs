using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Reader;

namespace Ofdrw.Tool;

/// <summary>Decoded metadata summary for one electronic seal or digital signature inside an OFD package.</summary>
public sealed record OfdSealSummary(
    string Id,
    OfdSignatureType Type,
    string ContainerKind,
    string? SealId,
    string? SealName,
    string? PictureType,
    byte[]? PictureBytes,
    string? SignerSubject,
    IReadOnlyList<OfdStampAnnotSpec> StampAnnots,
    bool HasTimestamp);

/// <summary>Reader-level facade mirroring Java <c>SealOFDReader</c> for inspecting electronic seals
/// (SES v1/v4/v5) and digital signatures (GBT35275/CMS) alongside validation.</summary>
public sealed class OfdSealReader : IDisposable
{
    private readonly OfdPackage package;
    private readonly OfdReader reader;
    private readonly bool ownsPackage;

    public OfdSealReader(OfdPackage package, bool leaveOpen = true)
    {
        this.package = package ?? throw new ArgumentNullException(nameof(package));
        reader = OfdReader.Open(package);
        ownsPackage = !leaveOpen;
    }

    public static OfdSealReader Open(Stream stream, bool leaveOpen = true)
        => new(OfdPackage.Open(stream, leaveOpen: leaveOpen), leaveOpen: false);

    public static OfdSealReader Open(byte[] ofdBytes)
        => new(OfdPackage.Open(new MemoryStream(ofdBytes, writable: false), leaveOpen: false), leaveOpen: false);

    /// <summary>Returns decoded summaries for every declared signature/seal in the selected document.</summary>
    public IReadOnlyList<OfdSealSummary> GetSeals(int documentIndex = 0)
    {
        var meta = reader.ReadSignatureMetadata(documentIndex);
        if (meta.Count == 0) return Array.Empty<OfdSealSummary>();

        var result = new List<OfdSealSummary>(meta.Count);
        foreach (var item in meta)
        {
            var signedInfo = item.Description.ToXml().Element(OfdXml.Namespace + "SignedInfo");
            var stamps = (signedInfo?.Elements(OfdXml.Namespace + "StampAnnot") ?? [])
                .Select(s => new OfdStampAnnotSpec(
                    (string?)s.Attribute("ID") ?? "",
                    s.RequireAttribute("PageRef"),
                    Box.Parse(s.RequireAttribute("Boundary")),
                    s.Attribute("Clip") is { } ca ? Box.Parse(ca.Value) : null))
                .ToArray();

            var svBytes = package.ReadPart(item.SignedValuePart);
            if (item.Entry.Type == OfdSignatureType.Seal)
            {
                var ver = SesStructure.DetectSignatureVersion(svBytes);
                switch (ver)
                {
                    case SesVersion.V1:
                    {
                        var sig = SesStructure.ParseSignature(svBytes);
                        var seal = sig.ToSign.Seal;
                        var subj = TrySubject(sig.ToSign.CertDer);
                        result.Add(new OfdSealSummary(item.Entry.Id, OfdSignatureType.Seal, "SESv1",
                            seal.Info.EsId, seal.Info.Property.Name, seal.Info.Picture.Type, seal.Info.Picture.Data,
                            subj, stamps, HasTimestamp: false));
                        continue;
                    }
                    case SesVersion.V4:
                    {
                        var sig = SesStructure.ParseSignatureV4(svBytes);
                        var seal = sig.ToSign.Seal;
                        var subj = TrySubject(sig.CertDer);
                        result.Add(new OfdSealSummary(item.Entry.Id, OfdSignatureType.Seal, "SESv4",
                            seal.Info.EsId, seal.Info.Property.Name, seal.Info.Picture.Type, seal.Info.Picture.Data,
                            subj, stamps, HasTimestamp: sig.TimeStamp is { Length: > 0 }));
                        continue;
                    }
                    case SesVersion.V5:
                    {
                        var sig = SesStructure.ParseSignatureV5(svBytes);
                        var seal = sig.ToSign.Seal;
                        var subj = TrySubject(sig.CertDer);
                        result.Add(new OfdSealSummary(item.Entry.Id, OfdSignatureType.Seal, "SESv5",
                            seal.Info.EsId, seal.Info.Property.Name, seal.Info.Picture.Type, seal.Info.Picture.Data,
                            subj, stamps, HasTimestamp: sig.TimeStamp is { Length: > 0 }));
                        continue;
                    }
                }
            }

            // Digital signature (GBT35275 / international CMS)
            string? signerSubj = null;
            var cmsKind = "GBT35275";
            try
            {
                var env = SignedDataStructure.Parse(svBytes, new SignedDataLimits { AllowDetachedContent = true, AllowBer = true });
                cmsKind = OfdInternationalSigning.ClassifyCmsContainerKind(env);
                if (env.SignedData.Certificates.Count > 0)
                    signerSubj = TrySubject(env.SignedData.Certificates[0]);
            }
            catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { }

            result.Add(new OfdSealSummary(item.Entry.Id, item.Entry.Type, cmsKind,
                null, null, null, null, signerSubj, stamps, HasTimestamp: false));
        }
        return result.AsReadOnly();
    }

    /// <summary>Validates all signatures/seals in the selected document.</summary>
    public OfdDocumentValidateReport ValidateAll(OfdTrustVerificationOptions? trust = null, int documentIndex = 0)
        => OfdDocumentSigning.Validate(package, documentIndex, new OfdDocumentValidateOptions(Trust: trust) { AllowCompatibilityVariants = true });

    private static string? TrySubject(byte[] certDer)
    {
        try { return OfdCertificateTrust.FormatDn(X509Structure.ParseCertificate(certDer).Tbs.Subject); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException) { return null; }
    }

    public void Dispose()
    {
        reader.Dispose();
        if (ownsPackage) package.Dispose();
    }
}
