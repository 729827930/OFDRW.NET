using System.Globalization;
using System.Security.Cryptography;
using Ofdrw.Core;
using Ofdrw.Packaging;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD document encryption and decryption container orchestration per
/// GM/T 0099-2020 附录 C (mirrors upstream ofdrw-crypto OFDEncryptor / OFDDecryptor / ContainerPath /
/// ContainerFileFilter). Composes the delivered <see cref="Sm4BlockCipher"/> (289),
/// <see cref="OfdFekProtection"/> (298), <see cref="OfdDecryptSeed"/> (299), <see cref="OfdEncryptions"/> (300),
/// <see cref="OfdEntriesMap"/> (301) and <see cref="OfdPackage"/> / <see cref="OfdPackageBuilder"/> unchanged.
///
/// <para>Encryption protects selected package parts (all parts except OFD.xml and encryption metadata by
/// default) with SM4-CBC-PKCS#7 under a 16-byte FEK/IV, wraps the FEK for one or more password (1.1.1) or
/// certificate/SM2-public-key (1.1.2) recipients into decryptseed.dat, records Path -&gt; EPath mappings in
/// entriesmap.dat, and writes/appends Encryptions.xml (chaining via Relative when re-encrypting). Decryption
/// validates the Encryptions.xml Relative chain, unwraps each layer's FEK/IV in reverse chain order (including
/// per-entry DecryptSeedLoc overrides when present), SM4-CBC-decrypts every EPath back to its Path, strips
/// encryption metadata and restores a readable plaintext OFD package atomically.</para>
///
/// <para>Scope boundary: performs content SM4-CBC encryption/decryption and FEK wrapping/unwrapping, NOT
/// certificate-chain/trust-anchor/CRL/OCSP/validity-time validation, NOT PEM/PKCS#12 file loading, and NOT
/// OFD integrity signature containers (GMProtectSigner/OFDIntegrity). In certificate mode (1.1.2), userCert
/// is carried as an opaque DER blob and CertificateTrustStatus is always NOT_VERIFIED. Callers supply their
/// own synthetic keys/passwords; nothing here reads real private keys or certificates or accesses the network.</para></summary>
public static class OfdDocumentCrypto
{
    public const string EncryptionsPart = "Encryptions.xml";
    public const string OfdRootPart = "OFD.xml";

    /// <summary>Read-only inspection of an encrypted OFD package's Encryptions.xml, decryptseed.dat and
    /// entriesmap.dat metadata without requiring passwords or private keys. Validates Relative chain structure,
    /// part existence and budgets; performs NO decryption and NO certificate trust evaluation.</summary>
    public static OfdEncryptedPackageInspection Inspect(OfdPackage package, OfdDocumentCryptoLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(package);
        RequirePartExists(package, OfdRootPart);
        var encryptions = ParseEncryptions(package, l);
        var (orderedIndices, depths) = OrderAndValidateChain(encryptions, l);

        long totalWork = package.GetPartLength(EncryptionsPart);
        var usedMapParts = new HashSet<string>(StringComparer.Ordinal);
        var usedSeedParts = new HashSet<string>(StringComparer.Ordinal);
        var totalEntries = 0;

        // Walk in reverse chain order (outermost first) to verify every layer's EPath either exists
        // in the archive or is produced by decrypting an outer layer, then return layers in declaration order.
        var inspectionOrder = orderedIndices
            .Select((idx, pos) => (Index: idx, Depth: depths[encryptions.EncryptInfos[idx].Id], Pos: pos))
            .OrderByDescending(x => x.Depth)
            .ThenByDescending(x => x.Pos)
            .ToArray();

        var virtualParts = new HashSet<string>(package.Parts, StringComparer.Ordinal);
        var layersByIndex = new OfdEncryptedLayerInfo[encryptions.EncryptInfos.Count];

        foreach (var step in inspectionOrder)
        {
            var info = encryptions.EncryptInfos[step.Index];
            var seedPart = ResolvePackageLoc("", info.DecryptSeedLoc, "DecryptSeedLoc");
            var mapPart = ResolvePackageLoc("", info.EntriesMapLoc, "EntriesMapLoc");
            if (seedPart is OfdRootPart or EncryptionsPart || mapPart is OfdRootPart or EncryptionsPart)
                throw new InvalidDataException("DecryptSeedLoc/EntriesMapLoc must not target OFD.xml or Encryptions.xml.");
            if (seedPart == mapPart || usedSeedParts.Contains(mapPart) || usedMapParts.Contains(seedPart))
                throw new InvalidDataException("EncryptInfo DecryptSeedLoc and EntriesMapLoc must not alias.");
            if (!usedMapParts.Add(mapPart)) throw new InvalidDataException($"Duplicate/aliasing EntriesMapLoc: {mapPart}.");
            usedSeedParts.Add(seedPart);

            var mapBytes = ReadBoundedPart(package, mapPart, l.MaxPartBytes, l.MaxWorkBytes, ref totalWork);
            var map = OfdEntriesMap.Parse(mapBytes, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation));
            if (map.Id != info.Id) throw new InvalidDataException($"entriesmap.dat ID '{map.Id}' does not match EncryptInfo ID '{info.Id}'.");
            if (map.Entries.Count > l.MaxTotalEntries - totalEntries) throw new InvalidDataException("Total encrypted entry count budget exceeded.");
            totalEntries += map.Entries.Count;

            var seedBytes = ReadBoundedPart(package, seedPart, l.MaxPartBytes, l.MaxWorkBytes, ref totalWork);
            var seed = OfdDecryptSeed.Parse(seedBytes, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed));

            var seenPerEntrySeeds = new HashSet<string>(StringComparer.Ordinal) { seedPart };
            long cipherBytes = 0;
            var stepPlain = new List<string>(map.Entries.Count);
            var stepCipher = new List<string>(map.Entries.Count);
            foreach (var entry in map.Entries)
            {
                var plainPart = ResolveAbsoluteEntryPath(entry.Path, "Path");
                var cipherPart = ResolveAbsoluteEntryPath(entry.EPath, "EPath");
                if (plainPart == cipherPart) throw new InvalidDataException($"EncryptEntry Path and EPath must differ: {plainPart}.");
                if (plainPart is OfdRootPart or EncryptionsPart || cipherPart is OfdRootPart or EncryptionsPart || plainPart == mapPart || cipherPart == mapPart || plainPart == seedPart || cipherPart == seedPart)
                    throw new InvalidDataException("EncryptEntry must not target OFD.xml, Encryptions.xml or encryption metadata.");
                if (!virtualParts.Contains(cipherPart))
                    throw new FileNotFoundException($"Missing encrypted part: {cipherPart}.", cipherPart);
                if (package.Contains(cipherPart))
                    cipherBytes += package.GetPartLength(cipherPart);
                stepPlain.Add(plainPart);
                stepCipher.Add(cipherPart);
                if (entry.DecryptSeedLoc != null)
                {
                    var entrySeedPart = ResolvePackageLoc(PackagePath.Directory(mapPart), entry.DecryptSeedLoc, "Entry.DecryptSeedLoc");
                    if (entrySeedPart is OfdRootPart or EncryptionsPart || entrySeedPart == mapPart || usedMapParts.Contains(entrySeedPart))
                        throw new InvalidDataException("Entry DecryptSeedLoc must not target OFD.xml, Encryptions.xml or entriesmap.");
                    usedSeedParts.Add(entrySeedPart);
                    if (seenPerEntrySeeds.Add(entrySeedPart))
                    {
                        if (seenPerEntrySeeds.Count > l.MaxSeedsPerOperation) throw new InvalidDataException("Per-operation decryptseed count budget exceeded.");
                        var entrySeedBytes = ReadBoundedPart(package, entrySeedPart, l.MaxPartBytes, l.MaxWorkBytes, ref totalWork);
                        _ = OfdDecryptSeed.Parse(entrySeedBytes, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed));
                    }
                }
            }

            foreach (var c in stepCipher) virtualParts.Remove(c);
            foreach (var p in stepPlain) virtualParts.Add(p);

            layersByIndex[step.Index] = new OfdEncryptedLayerInfo(
                info.Id,
                info.Relative,
                depths[info.Id],
                info.Provider,
                info.EncryptScope,
                info.EncryptDate,
                "/" + seedPart,
                "/" + mapPart,
                seed.EncryptCaseId,
                Array.AsReadOnly(seed.UserInfos.Select(u => u.UserName).ToArray()),
                Array.AsReadOnly(seed.UserInfos.Select(u => u.UserType).ToArray()),
                map.Entries.Count,
                cipherBytes);
        }

        var layers = layersByIndex.ToList();

        var maxDepth = layers.Count == 0 ? 0 : layers.Max(x => x.ChainDepth);
        return new OfdEncryptedPackageInspection(OfdEncryptions.MaxId(encryptions), layers.Count, maxDepth, Array.AsReadOnly(layers.ToArray()), "ENCRYPTED_UNVERIFIED");
    }

    /// <summary>Encrypt selected parts of an OFD package with SM4-CBC-PKCS#7 and wrap the FEK for one or more
    /// recipients (password 1.1.1 or certificate 1.1.2). Supports fresh encryption and chained re-encryption
    /// (appending an EncryptInfo with Relative pointing to the latest prior operation).</summary>
    public static OfdEncryptResult Encrypt(OfdPackage sourcePackage, OfdEncryptOptions options, OfdDocumentCryptoLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(sourcePackage);
        ArgumentNullException.ThrowIfNull(options);
        RequirePartExists(sourcePackage, OfdRootPart);
        ValidateEncryptOptions(options, l);

        long work = 0;
        var existingParts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in sourcePackage.Parts)
            existingParts.Add(part, ReadBoundedPart(sourcePackage, part, l.MaxPartBytes, l.MaxWorkBytes, ref work));

        var protectedMetadata = new HashSet<string>(StringComparer.Ordinal) { OfdRootPart, EncryptionsPart };
        EncryptionsRecord? existingEncryptions = null;
        string? relativeId = null;
        if (existingParts.TryGetValue(EncryptionsPart, out var existingEncryptionsBytes))
        {
            existingEncryptions = OfdEncryptions.Parse(existingEncryptionsBytes, new EncryptionsLimits(MaxEncryptInfos: l.MaxEncryptInfos));
            if (existingEncryptions.EncryptInfos.Count >= l.MaxEncryptInfos)
                throw new InvalidDataException("EncryptInfo count budget exceeded.");
            _ = OrderAndValidateChain(existingEncryptions, l);
            foreach (var info in existingEncryptions.EncryptInfos)
            {
                var priorSeed = ResolvePackageLoc("", info.DecryptSeedLoc, "DecryptSeedLoc");
                var priorMap = ResolvePackageLoc("", info.EntriesMapLoc, "EntriesMapLoc");
                protectedMetadata.Add(priorSeed);
                protectedMetadata.Add(priorMap);
                if (existingParts.TryGetValue(priorMap, out var priorMapBytes))
                {
                    var parsedMap = OfdEntriesMap.Parse(priorMapBytes, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation));
                    foreach (var e in parsedMap.Entries)
                        if (e.DecryptSeedLoc != null)
                            protectedMetadata.Add(ResolvePackageLoc(PackagePath.Directory(priorMap), e.DecryptSeedLoc, "Entry.DecryptSeedLoc"));
                }
            }
            if (existingEncryptions.EncryptInfos.Count > 0)
                relativeId = existingEncryptions.EncryptInfos[^1].Id;
        }

        var nextNumericId = existingEncryptions is null ? 1 : OfdEncryptions.MaxId(existingEncryptions) + 1;
        if (nextNumericId <= 0) nextNumericId = 1;
        var id = nextNumericId.ToString(CultureInfo.InvariantCulture);
        if (existingEncryptions != null)
        {
            var existingIds = existingEncryptions.EncryptInfos.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
            while (existingIds.Contains(id))
            {
                nextNumericId++;
                id = nextNumericId.ToString(CultureInfo.InvariantCulture);
            }
        }

        var seedLocRaw = options.DecryptSeedLoc ?? $"/Encrypt_{id}/decryptseed.dat";
        var mapLocRaw = options.EntriesMapLoc ?? $"/Encrypt_{id}/entriesmap.dat";
        var seedPart = ResolvePackageLoc("", seedLocRaw, "DecryptSeedLoc");
        var mapPart = ResolvePackageLoc("", mapLocRaw, "EntriesMapLoc");
        if (seedPart == mapPart) throw new ArgumentException("DecryptSeedLoc and EntriesMapLoc must not point to the same part.");
        if (protectedMetadata.Contains(seedPart) || protectedMetadata.Contains(mapPart))
            throw new InvalidOperationException("DecryptSeedLoc/EntriesMapLoc collides with OFD.xml or existing encryption metadata.");
        if (existingParts.ContainsKey(seedPart) || existingParts.ContainsKey(mapPart))
            throw new InvalidOperationException("DecryptSeedLoc/EntriesMapLoc collides with an existing package part.");

        var selectedParts = new List<string>();
        foreach (var part in existingParts.Keys.OrderBy(p => p, StringComparer.Ordinal))
        {
            if (protectedMetadata.Contains(part)) continue;
            if (options.PartFilter != null && !options.PartFilter(part)) continue;
            selectedParts.Add(part);
        }
        if (selectedParts.Count == 0) throw new InvalidDataException("No package parts selected for encryption.");
        if (selectedParts.Count > l.MaxEntriesPerOperation) throw new InvalidDataException("Encrypted entry count exceeds MaxEntriesPerOperation.");

        var outputParts = new Dictionary<string, byte[]>(existingParts, StringComparer.Ordinal);
        var mapEntries = new List<EntriesMapEntry>(selectedParts.Count);
        var plannedCipherParts = new HashSet<string>(StringComparer.Ordinal);

        foreach (var plainPart in selectedParts)
        {
            var cipherPart = PackagePath.Resolve("", plainPart + options.CiphertextSuffix);
            if (cipherPart == plainPart || protectedMetadata.Contains(cipherPart) || cipherPart == seedPart || cipherPart == mapPart)
                throw new InvalidDataException($"Computed ciphertext path '{cipherPart}' collides with protected metadata or plaintext path.");
            if (!plannedCipherParts.Add(cipherPart))
                throw new InvalidDataException($"Duplicate computed ciphertext path '{cipherPart}'.");
            if (existingParts.ContainsKey(cipherPart) && !selectedParts.Contains(cipherPart))
                throw new InvalidOperationException($"Computed ciphertext path '{cipherPart}' collides with an existing unencrypted part.");
        }

        var fek = options.FixedFek != null ? (byte[])options.FixedFek.Clone() : RandomNumberGenerator.GetBytes(OfdFekProtection.FekSize);
        var iv = options.FixedIv != null ? (byte[])options.FixedIv.Clone() : RandomNumberGenerator.GetBytes(OfdFekProtection.IvSize);
        try
        {
            var wrappedUsers = WrapRecipients(options.Recipients, fek, iv);
            var hasMixed = options.Recipients.Any(r => r is OfdPasswordRecipient) && options.Recipients.Any(r => r is OfdCertRecipient);
            var extendParams = new List<DecryptSeedParameter>(options.ExtendParams ?? Array.Empty<DecryptSeedParameter>());
            if (options.EnableKeyCheckValue)
                extendParams.Add(new DecryptSeedParameter(KeyCheckValueParamName, ComputeKcvBase64(fek)));

            var primaryCase = hasMixed
                ? OfdFekProtection.PasswordCaseId
                : wrappedUsers[0].EncryptCaseId;
            var seedRecord = new DecryptSeedRecord(
                id,
                primaryCase,
                wrappedUsers.Select(u => new DecryptSeedUserInfo(u.UserName, u.UserType, u.UserCert, u.EncryptedWk, u.Iv)).ToArray(),
                extendParams);
            var seedBytes = hasMixed
                ? OfdDecryptSeed.ToXmlCompat(seedRecord, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed), allowMixed: true)
                : OfdDecryptSeed.ToXml(seedRecord, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed));

            for (var pIdx = 0; pIdx < selectedParts.Count; pIdx++)
            {
                var plainPart = selectedParts[pIdx];
                var plainBytes = existingParts[plainPart];
                var cipherPart = plainPart + options.CiphertextSuffix;
                string? entrySeedRel = null;
                byte[] partIv = iv;
                if (options.PerPartRandomIv)
                {
                    partIv = RandomNumberGenerator.GetBytes(OfdFekProtection.IvSize);
                    var partWrapped = WrapRecipients(options.Recipients, fek, partIv);
                    var partSeedRec = new DecryptSeedRecord(
                        id,
                        primaryCase,
                        partWrapped.Select(u => new DecryptSeedUserInfo(u.UserName, u.UserType, u.UserCert, u.EncryptedWk, u.Iv)).ToArray(),
                        extendParams);
                    var partSeedBytes = hasMixed
                        ? OfdDecryptSeed.ToXmlCompat(partSeedRec, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed), allowMixed: true)
                        : OfdDecryptSeed.ToXml(partSeedRec, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed));
                    entrySeedRel = $"seed_{pIdx + 1}.dat";
                    var partSeedPath = ResolvePackageLoc(PackagePath.Directory(mapPart), entrySeedRel, "Entry.DecryptSeedLoc");
                    outputParts[partSeedPath] = partSeedBytes;
                }
                var cipherBytes = Sm4BlockCipher.EncryptCbc(fek, partIv, plainBytes, new Sm4Limits(l.MaxPartBytes));
                outputParts.Remove(plainPart);
                outputParts[cipherPart] = cipherBytes;
                mapEntries.Add(new EntriesMapEntry("/" + plainPart, "/" + cipherPart, entrySeedRel));
            }

            var mapRecord = new EntriesMapRecord(id, mapEntries);
            var mapBytes = OfdEntriesMap.ToXml(mapRecord, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation));

            var provider = options.Provider ?? new EncryptionsProvider("ofdrw-crypto", "ofdrw.org", "2.5.0", null, null);
            var newInfo = new EncryptionsInfo(id, relativeId, provider, options.EncryptScope, options.Parameters, options.EncryptDate, seedLocRaw, mapLocRaw);
            var updatedInfos = new List<EncryptionsInfo>(existingEncryptions?.EncryptInfos ?? Array.Empty<EncryptionsInfo>()) { newInfo };
            var encryptionsBytes = OfdEncryptions.ToXml(new EncryptionsRecord(updatedInfos));

            outputParts[seedPart] = seedBytes;
            outputParts[mapPart] = mapBytes;
            outputParts[EncryptionsPart] = encryptionsBytes;

            var packageBytes = BuildDeterministicPackage(outputParts);
            var preservedCount = outputParts.Count - mapEntries.Count - 3; // exclude ciphertext entries + seed + map + Encryptions.xml
            return new OfdEncryptResult(
                packageBytes,
                id,
                relativeId,
                seedRecord.EncryptCaseId,
                newInfo.EncryptScope,
                seedLocRaw,
                mapLocRaw,
                mapEntries.Count,
                preservedCount,
                "ENCRYPTED_UNVERIFIED");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(fek);
            CryptographicOperations.ZeroMemory(iv);
        }
    }

    /// <summary>Decrypt all layers of an encrypted OFD package using a password credential (case 1.1.1).</summary>
    public static OfdDecryptResult DecryptWithPassword(OfdPackage encryptedPackage, string password, string? userName = null, OfdDocumentCryptoLimits? limits = null)
        => Decrypt(encryptedPackage, new OfdDecryptionCredential[] { new OfdPasswordCredential(password, userName) }, limits);

    /// <summary>Decrypt all layers of an encrypted OFD package using an SM2 private scalar credential (case 1.1.2).</summary>
    public static OfdDecryptResult DecryptWithPrivateKey(OfdPackage encryptedPackage, ReadOnlySpan<byte> privateKey, string? userName = null, OfdDocumentCryptoLimits? limits = null)
        => Decrypt(encryptedPackage, new OfdDecryptionCredential[] { new OfdPrivateKeyCredential(privateKey.ToArray(), userName) }, limits);

    /// <summary>Decrypt all encryption layers in reverse Relative-chain order using the supplied credentials,
    /// stripping encryption metadata and returning a restored plaintext OFD package. All validations and
    /// decryptions complete in memory before emitting output bytes.</summary>
    public static OfdDecryptResult Decrypt(OfdPackage encryptedPackage, IReadOnlyList<OfdDecryptionCredential> credentials, OfdDocumentCryptoLimits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(encryptedPackage);
        if (credentials is null || credentials.Count == 0)
            throw new ArgumentException("At least one decryption credential is required.", nameof(credentials));
        ValidateCredentials(credentials);
        RequirePartExists(encryptedPackage, OfdRootPart);

        var encryptions = ParseEncryptions(encryptedPackage, l);
        var (orderedIndices, depths) = OrderAndValidateChain(encryptions, l);

        long work = 0;
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var part in encryptedPackage.Parts)
            parts.Add(part, ReadBoundedPart(encryptedPackage, part, l.MaxPartBytes, l.MaxWorkBytes, ref work));

        // Decrypt outermost / deepest layers first: higher ChainDepth first, then later declaration order.
        var decryptionOrder = orderedIndices
            .Select((idx, pos) => (Index: idx, Depth: depths[encryptions.EncryptInfos[idx].Id], Pos: pos))
            .OrderByDescending(x => x.Depth)
            .ThenByDescending(x => x.Pos)
            .Select(x => encryptions.EncryptInfos[x.Index])
            .ToArray();

        // Pre-resolve every layer's metadata parts so we never delete metadata still needed by an earlier layer.
        var layerRefs = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var allMapParts = new HashSet<string>(StringComparer.Ordinal);
        var allSeedParts = new HashSet<string>(StringComparer.Ordinal);
        static bool LooksLikeXml(byte[] bytes)
        {
            var i = 0;
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) i = 3;
            while (i < bytes.Length && bytes[i] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n') i++;
            return i < bytes.Length && bytes[i] == (byte)'<';
        }
        DecryptSeedRecord ParseSeed(byte[] sBytes)
            => l.AllowJavaOfdrwInterop
                ? OfdDecryptSeed.ParseCompat(sBytes, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed), allowMixed: true)
                : OfdDecryptSeed.Parse(sBytes, new DecryptSeedLimits(MaxUserInfos: l.MaxUserInfosPerSeed));
        EntriesMapRecord ParseEntriesMap(byte[] mBytes, string sPart)
        {
            if (l.AllowJavaOfdrwInterop)
            {
                if (LooksLikeXml(mBytes))
                {
                    try { return OfdEntriesMap.Parse(mBytes, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation)); }
                    catch (Exception ex) when (ex is System.Xml.XmlException or InvalidDataException) { }
                }
                if (!parts.TryGetValue(sPart, out var sBytes))
                    throw new FileNotFoundException($"Missing decryptseed part: {sPart}.", sPart);
                var seed = ParseSeed(sBytes);
                var key = UnwrapSeed(sPart, seed, credentials);
                try
                {
                    var plainMap = Sm4BlockCipher.DecryptCbc(key.Fek, key.Iv, mBytes, new Sm4Limits(l.MaxPartBytes));
                    return OfdEntriesMap.Parse(plainMap, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(key.Fek);
                    CryptographicOperations.ZeroMemory(key.Iv);
                }
            }
            return OfdEntriesMap.Parse(mBytes, new EntriesMapLimits(MaxEntries: l.MaxEntriesPerOperation));
        }

        foreach (var info in decryptionOrder)
        {
            var refs = new HashSet<string>(StringComparer.Ordinal);
            var sPart = ResolvePackageLoc("", info.DecryptSeedLoc, "DecryptSeedLoc");
            var mPart = ResolvePackageLoc("", info.EntriesMapLoc, "EntriesMapLoc");
            if (sPart is OfdRootPart or EncryptionsPart || mPart is OfdRootPart or EncryptionsPart)
                throw new InvalidDataException("DecryptSeedLoc/EntriesMapLoc must not target OFD.xml or Encryptions.xml.");
            if (sPart == mPart || allSeedParts.Contains(mPart) || allMapParts.Contains(sPart))
                throw new InvalidDataException("EncryptInfo DecryptSeedLoc and EntriesMapLoc must not alias.");
            if (!allMapParts.Add(mPart))
                throw new InvalidDataException($"Duplicate/aliasing EntriesMapLoc: {mPart}.");
            allSeedParts.Add(sPart);
            refs.Add(sPart);
            refs.Add(mPart);
            if (!parts.TryGetValue(mPart, out var mBytes)) throw new FileNotFoundException($"Missing entriesmap part: {mPart}.", mPart);
            var parsedMap = ParseEntriesMap(mBytes, sPart);
            foreach (var entry in parsedMap.Entries)
            {
                if (entry.DecryptSeedLoc != null)
                {
                    var eSeed = ResolvePackageLoc(PackagePath.Directory(mPart), entry.DecryptSeedLoc, "Entry.DecryptSeedLoc");
                    if (eSeed is OfdRootPart or EncryptionsPart || eSeed == mPart || allMapParts.Contains(eSeed))
                        throw new InvalidDataException("Entry DecryptSeedLoc must not target OFD.xml, Encryptions.xml or entriesmap.");
                    allSeedParts.Add(eSeed);
                    refs.Add(eSeed);
                }
            }
            layerRefs[info.Id] = refs;
        }

        var restored = new List<string>();
        var totalDecryptedEntries = 0;

        for (var layerIdx = 0; layerIdx < decryptionOrder.Length; layerIdx++)
        {
            var info = decryptionOrder[layerIdx];
            var seedPart = ResolvePackageLoc("", info.DecryptSeedLoc, "DecryptSeedLoc");
            var mapPart = ResolvePackageLoc("", info.EntriesMapLoc, "EntriesMapLoc");

            if (!parts.TryGetValue(mapPart, out var mapBytes)) throw new FileNotFoundException($"Missing entriesmap part: {mapPart}.", mapPart);
            var map = ParseEntriesMap(mapBytes, seedPart);
            if (map.Id != info.Id) throw new InvalidDataException($"entriesmap.dat ID '{map.Id}' does not match EncryptInfo ID '{info.Id}'.");
            if (map.Entries.Count > l.MaxTotalEntries - totalDecryptedEntries) throw new InvalidDataException("Total decrypted entry count budget exceeded.");
            totalDecryptedEntries += map.Entries.Count;

            var seedCache = new Dictionary<string, FekUnwrapResult>(StringComparer.Ordinal);
            FekUnwrapResult ResolveKeyMaterial(string resolvedSeedPart)
            {
                if (seedCache.TryGetValue(resolvedSeedPart, out var cached)) return cached;
                if (seedCache.Count >= l.MaxSeedsPerOperation) throw new InvalidDataException("Per-operation decryptseed count budget exceeded.");
                if (!parts.TryGetValue(resolvedSeedPart, out var sBytes))
                    throw new FileNotFoundException($"Missing decryptseed part: {resolvedSeedPart}.", resolvedSeedPart);
                var seed = ParseSeed(sBytes);
                var unwrapped = UnwrapSeed(info.Id, seed, credentials);
                seedCache.Add(resolvedSeedPart, unwrapped);
                return unwrapped;
            }

            try
            {
                var defaultKey = ResolveKeyMaterial(seedPart);
                var plannedPlainParts = new HashSet<string>(StringComparer.Ordinal);
                var plannedCipherParts = new HashSet<string>(StringComparer.Ordinal);
                var staged = new List<(string PlainPart, string CipherPart, byte[] PlainBytes)>(map.Entries.Count);

                // Validate all entries before mutating parts.
                var operations = new List<(string PlainPart, string CipherPart, FekUnwrapResult KeyMaterial)>(map.Entries.Count);
                foreach (var entry in map.Entries)
                {
                    var plainPart = ResolveAbsoluteEntryPath(entry.Path, "Path");
                    var cipherPart = ResolveAbsoluteEntryPath(entry.EPath, "EPath");
                    if (plainPart == cipherPart) throw new InvalidDataException($"EncryptEntry Path and EPath must differ: {plainPart}.");
                    if (plainPart is OfdRootPart or EncryptionsPart || cipherPart is OfdRootPart or EncryptionsPart || allMapParts.Contains(plainPart) || allMapParts.Contains(cipherPart) || allSeedParts.Contains(plainPart) || allSeedParts.Contains(cipherPart))
                        throw new InvalidDataException("EncryptEntry must not target OFD.xml, Encryptions.xml or encryption metadata.");
                    if (!plannedPlainParts.Add(plainPart)) throw new InvalidDataException($"Duplicate decrypted Path in entriesmap: {plainPart}.");
                    if (!plannedCipherParts.Add(cipherPart)) throw new InvalidDataException($"Duplicate ciphertext EPath in entriesmap: {cipherPart}.");
                    if (!parts.ContainsKey(cipherPart)) throw new FileNotFoundException($"Missing encrypted part: {cipherPart}.", cipherPart);

                    var keyMaterial = entry.DecryptSeedLoc is null
                        ? defaultKey
                        : ResolveKeyMaterial(ResolvePackageLoc(PackagePath.Directory(mapPart), entry.DecryptSeedLoc, "Entry.DecryptSeedLoc"));
                    operations.Add((plainPart, cipherPart, keyMaterial));
                }

                foreach (var (plainPart, cipherPart, _) in operations)
                {
                    if (parts.ContainsKey(plainPart) && !plannedCipherParts.Contains(plainPart))
                        throw new InvalidDataException($"Decrypted Path '{plainPart}' collides with an existing package part.");
                }

                foreach (var (plainPart, cipherPart, keyMaterial) in operations)
                {
                    var cipherBytes = parts[cipherPart];
                    if (cipherBytes.Length > l.MaxPartBytes) throw new InvalidDataException($"Encrypted part '{cipherPart}' exceeds MaxPartBytes.");
                    if (cipherBytes.Length > l.MaxWorkBytes - work) throw new InvalidDataException("Decryption work budget exceeded.");
                    work += cipherBytes.Length;

                    var plainBytes = Sm4BlockCipher.DecryptCbc(keyMaterial.Fek, keyMaterial.Iv, cipherBytes, new Sm4Limits(l.MaxPartBytes));
                    staged.Add((plainPart, cipherPart, plainBytes));
                }

                foreach (var (_, cipherPart, _) in staged) parts.Remove(cipherPart);
                foreach (var (plainPart, _, plainBytes) in staged)
                {
                    parts[plainPart] = plainBytes;
                    restored.Add("/" + plainPart);
                }

                var remainingRefs = new HashSet<string>(StringComparer.Ordinal);
                for (var rem = layerIdx + 1; rem < decryptionOrder.Length; rem++)
                    foreach (var r in layerRefs[decryptionOrder[rem].Id]) remainingRefs.Add(r);

                foreach (var metaPart in layerRefs[info.Id])
                    if (!remainingRefs.Contains(metaPart)) parts.Remove(metaPart);
            }
            finally
            {
                foreach (var item in seedCache.Values)
                {
                    CryptographicOperations.ZeroMemory(item.Fek);
                    CryptographicOperations.ZeroMemory(item.Iv);
                }
            }
        }

        parts.Remove(EncryptionsPart);
        var outputBytes = BuildDeterministicPackage(parts);
        return new OfdDecryptResult(outputBytes, decryptionOrder.Length, totalDecryptedEntries, Array.AsReadOnly(restored.ToArray()), "NOT_VERIFIED");
    }

    private const string KeyCheckValueParamName = "OFDRW-KCV";

    private static string ComputeKcvBase64(ReadOnlySpan<byte> fek)
    {
        Span<byte> buf = stackalloc byte[12 + fek.Length];
        "OFDRW-KCV-V1"u8.CopyTo(buf);
        fek.CopyTo(buf[12..]);
        var hash = Sm3ReferenceDigest.HashData(buf);
        return Convert.ToBase64String(hash.AsSpan(0, 8));
    }

    private static bool VerifyKcvIfPresent(DecryptSeedRecord seed, ReadOnlySpan<byte> fek)
    {
        var kcvParam = seed.ExtendParams.FirstOrDefault(p => p.Name == KeyCheckValueParamName);
        if (kcvParam?.Value is null) return true;
        byte[] expected;
        try { expected = Convert.FromBase64String(kcvParam.Value); }
        catch (FormatException) { return false; }
        var actual = Convert.FromBase64String(ComputeKcvBase64(fek));
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    private static List<OfdFekUserInfo> WrapRecipients(IReadOnlyList<OfdEncryptionRecipient> recipients, byte[] fek, byte[] iv)
    {
        var wrapped = new List<OfdFekUserInfo>(recipients.Count);
        foreach (var recipient in recipients)
        {
            if (recipient is OfdPasswordRecipient pw)
                wrapped.Add(OfdFekProtection.PasswordWrap(pw.Password, fek, iv, pw.UserName, pw.UserType));
            else if (recipient is OfdCertRecipient cert)
                wrapped.Add(cert.FixedK is null
                    ? OfdFekProtection.CertWrap(cert.PublicKey, fek, iv, cert.UserCert, cert.UserName, cert.UserType)
                    : OfdFekProtection.CertWrapWithFixedK(cert.PublicKey, fek, iv, cert.FixedK, cert.UserCert, cert.UserName, cert.UserType));
            else
                throw new NotSupportedException("Unsupported OFD encryption recipient type.");
        }
        return wrapped;
    }

    private static FekUnwrapResult UnwrapSeed(string encryptInfoId, DecryptSeedRecord seed, IReadOnlyList<OfdDecryptionCredential> credentials)
    {
        foreach (var cred in credentials)
        {
            if (cred.EncryptInfoId != null && cred.EncryptInfoId != encryptInfoId) continue;

            foreach (var rawUser in seed.UserInfos)
            {
                var isCertUser = rawUser.UserCert is { Length: > 0 };
                if (cred is OfdPasswordCredential pw && !isCertUser)
                {
                    if (pw.UserName != null && rawUser.UserName != pw.UserName) continue;
                    var fekUser = new OfdFekUserInfo(OfdFekProtection.PasswordCaseId, rawUser.Iv!, rawUser.EncryptedWk, rawUser.UserName ?? "", rawUser.UserType, null);
                    try
                    {
                        var res = OfdFekProtection.PasswordUnwrap(pw.Password, fekUser);
                        if (VerifyKcvIfPresent(seed, res.Fek)) return res;
                    }
                    catch (InvalidDataException) { }
                }
                else if (cred is OfdPrivateKeyCredential pk && isCertUser)
                {
                    if (pk.UserName != null && rawUser.UserName != pk.UserName) continue;
                    var fekUser = new OfdFekUserInfo(OfdFekProtection.CertCaseId, rawUser.Iv!, rawUser.EncryptedWk, rawUser.UserName ?? "", rawUser.UserType, rawUser.UserCert);
                    try
                    {
                        var res = OfdFekProtection.CertUnwrap(pk.PrivateKey, fekUser);
                        if (VerifyKcvIfPresent(seed, res.Fek)) return res;
                    }
                    catch (InvalidDataException) { }
                }
            }
        }
        throw new InvalidDataException($"OFD decryption failed: no matching credential unwrapped EncryptInfo '{encryptInfoId}' (case {seed.EncryptCaseId}).");
    }

    private static OfdDocumentCryptoLimits ResolveLimits(OfdDocumentCryptoLimits? limits)
    {
        var l = limits ?? new OfdDocumentCryptoLimits();
        if (l.MaxEncryptInfos is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limits), "MaxEncryptInfos must be 1..256.");
        if (l.MaxEntriesPerOperation is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "MaxEntriesPerOperation must be 1..65536.");
        if (l.MaxTotalEntries is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "MaxTotalEntries must be 1..65536.");
        if (l.MaxUserInfosPerSeed is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "MaxUserInfosPerSeed must be 1..4096.");
        if (l.MaxPartBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxPartBytes must be 1..64MiB.");
        if (l.MaxWorkBytes is < 1 or > 256 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "MaxWorkBytes must be 1..256MiB.");
        if (l.MaxSeedsPerOperation is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(limits), "MaxSeedsPerOperation must be 1..4096.");
        return l;
    }

    private static void ValidateEncryptOptions(OfdEncryptOptions options, OfdDocumentCryptoLimits l)
    {
        if (options.Recipients is null || options.Recipients.Count == 0)
            throw new ArgumentException("At least one encryption recipient is required.", nameof(options));
        if (options.Recipients.Count > l.MaxUserInfosPerSeed)
            throw new InvalidDataException("Recipient count exceeds MaxUserInfosPerSeed.");
        var hasPassword = false;
        var hasCert = false;
        foreach (var recipient in options.Recipients)
        {
            if (recipient is null) throw new ArgumentException("Recipient must not be null.", nameof(options));
            if (recipient is OfdPasswordRecipient) hasPassword = true;
            else if (recipient is OfdCertRecipient) hasCert = true;
            else throw new NotSupportedException("Unsupported OFD encryption recipient type.");
        }
        if (hasPassword && hasCert && !options.AllowMixedRecipients)
            throw new ArgumentException("A single EncryptInfo operation cannot mix password (1.1.1) and certificate (1.1.2) recipients in one decryptseed.dat.", nameof(options));
        if (string.IsNullOrWhiteSpace(options.EncryptScope))
            throw new ArgumentException("EncryptScope must be non-empty.", nameof(options));
        if (string.IsNullOrEmpty(options.CiphertextSuffix) || options.CiphertextSuffix.Any(c => char.IsControl(c) || c is '/' or '\\' or ':' or '?' or '#') || options.CiphertextSuffix.Contains("..", StringComparison.Ordinal))
            throw new ArgumentException("CiphertextSuffix must be a non-empty relative suffix without path separators or traversal.", nameof(options));
        if (options.FixedFek != null && options.FixedFek.Length != OfdFekProtection.FekSize)
            throw new ArgumentException("FixedFek must be exactly 16 bytes.", nameof(options));
        if (options.FixedIv != null && options.FixedIv.Length != OfdFekProtection.IvSize)
            throw new ArgumentException("FixedIv must be exactly 16 bytes.", nameof(options));
    }

    private static void ValidateCredentials(IReadOnlyList<OfdDecryptionCredential> credentials)
    {
        foreach (var cred in credentials)
        {
            if (cred is null) throw new ArgumentException("Decryption credential must not be null.", nameof(credentials));
            if (cred is OfdPasswordCredential pw)
            {
                if (string.IsNullOrEmpty(pw.Password)) throw new ArgumentException("Password credential must be non-empty.", nameof(credentials));
            }
            else if (cred is OfdPrivateKeyCredential pk)
            {
                if (pk.PrivateKey is null || pk.PrivateKey.Length != Sm2Curve.FieldSize)
                    throw new ArgumentException("Private key credential must be a 32-byte SM2 scalar.", nameof(credentials));
            }
            else
            {
                throw new NotSupportedException("Unsupported decryption credential type.");
            }
        }
    }

    private static void RequirePartExists(OfdPackage package, string part)
    {
        if (!package.Contains(part)) throw new InvalidDataException($"OFD package is missing required part '{part}'.");
    }

    private static EncryptionsRecord ParseEncryptions(OfdPackage package, OfdDocumentCryptoLimits l)
    {
        if (!package.Contains(EncryptionsPart))
            throw new InvalidDataException("OFD package is not encrypted (missing Encryptions.xml).");
        var bytes = package.ReadPart(EncryptionsPart, l.MaxPartBytes);
        var record = OfdEncryptions.Parse(bytes, new EncryptionsLimits(MaxEncryptInfos: l.MaxEncryptInfos));
        if (record.EncryptInfos.Count == 0)
            throw new InvalidDataException("OFD Encryptions.xml contains no EncryptInfo entries.");
        if (record.EncryptInfos.Count > l.MaxEncryptInfos)
            throw new InvalidDataException("OFD Encryptions.xml EncryptInfo count exceeds budget.");
        return record;
    }

    private static (int[] OrderedIndices, Dictionary<string, int> Depths) OrderAndValidateChain(EncryptionsRecord record, OfdDocumentCryptoLimits l)
    {
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < record.EncryptInfos.Count; i++)
        {
            var id = record.EncryptInfos[i].Id;
            if (!byId.TryAdd(id, i)) throw new InvalidDataException($"Duplicate EncryptInfo ID '{id}' in Encryptions.xml.");
        }
        foreach (var info in record.EncryptInfos)
        {
            if (info.Relative is null) continue;
            if (info.Relative == info.Id) throw new NotSupportedException($"EncryptInfo '{info.Id}' Relative must not reference itself.");
            if (!byId.ContainsKey(info.Relative)) throw new InvalidDataException($"EncryptInfo '{info.Id}' Relative references undeclared ID '{info.Relative}'.");
        }
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        int Depth(string id)
        {
            if (depths.TryGetValue(id, out var cached)) return cached;
            if (!visiting.Add(id)) throw new NotSupportedException($"EncryptInfo Relative chain contains a cycle at '{id}'.");
            var rel = record.EncryptInfos[byId[id]].Relative;
            var d = rel is null ? 0 : Depth(rel) + 1;
            if (d > l.MaxEncryptInfos) throw new InvalidDataException("EncryptInfo Relative chain depth exceeded.");
            visiting.Remove(id);
            depths.Add(id, d);
            return d;
        }
        foreach (var info in record.EncryptInfos) _ = Depth(info.Id);
        var ordered = Enumerable.Range(0, record.EncryptInfos.Count).ToArray();
        return (ordered, depths);
    }

    private static string ResolvePackageLoc(string baseDirectory, string location, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(location) || location != location.Trim() || location.EndsWith('/'))
            throw new InvalidDataException($"Invalid OFD crypto package location for {fieldName}.");
        return PackagePath.Resolve(baseDirectory, location);
    }

    private static string ResolveAbsoluteEntryPath(string location, string fieldName)
    {
        if (string.IsNullOrEmpty(location) || !location.StartsWith('/'))
            throw new InvalidDataException($"OFD entriesmap {fieldName} must be an absolute package path starting with '/'.");
        var resolved = PackagePath.Resolve("", location);
        if (location != "/" + resolved)
            throw new InvalidDataException($"OFD entriesmap {fieldName} must be canonical: '{location}'.");
        return resolved;
    }

    private static byte[] ReadBoundedPart(OfdPackage package, string part, long maxPartBytes, long maxWorkBytes, ref long totalWork)
    {
        var len = package.GetPartLength(part);
        if (len > maxPartBytes) throw new InvalidDataException($"OFD package part '{part}' exceeds MaxPartBytes.");
        if (len > maxWorkBytes - totalWork) throw new InvalidDataException("OFD crypto total work budget exceeded.");
        var bytes = package.ReadPart(part, maxPartBytes);
        if (bytes.LongLength != len) throw new InvalidDataException($"OFD package part '{part}' length mismatch.");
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
}

public sealed record OfdDocumentCryptoLimits(
    int MaxEncryptInfos = 64,
    int MaxEntriesPerOperation = 4096,
    int MaxTotalEntries = 16384,
    int MaxUserInfosPerSeed = 256,
    long MaxPartBytes = 16 * 1024 * 1024,
    long MaxWorkBytes = 128 * 1024 * 1024,
    int MaxSeedsPerOperation = 256)
{
    /// <summary>Opt-in compatibility mode for Java <c>ofdrw-crypto</c> packages (omitted <c>EncryptCaseId</c>
    /// in <c>decryptseed.dat</c> and SM4-CBC-encrypted <c>entriesmap.dat</c>).</summary>
    public bool AllowJavaOfdrwInterop { get; init; }
}

public abstract record OfdEncryptionRecipient;

public sealed record OfdPasswordRecipient(string Password, string UserName, string? UserType = null) : OfdEncryptionRecipient;

public sealed record OfdCertRecipient(byte[] PublicKey, byte[] UserCert, string UserName, string? UserType = null, byte[]? FixedK = null) : OfdEncryptionRecipient;

public sealed record OfdEncryptOptions(
    IReadOnlyList<OfdEncryptionRecipient> Recipients,
    string EncryptScope = "All",
    EncryptionsProvider? Provider = null,
    IReadOnlyList<EncryptionsParameter>? Parameters = null,
    IReadOnlyList<DecryptSeedParameter>? ExtendParams = null,
    string? EncryptDate = null,
    string CiphertextSuffix = ".enc",
    string? DecryptSeedLoc = null,
    string? EntriesMapLoc = null,
    byte[]? FixedFek = null,
    byte[]? FixedIv = null,
    Func<string, bool>? PartFilter = null)
{
    /// <summary>When true, writes an SM3-based Key Check Value parameter (<c>OFDRW-KCV</c>) into
    /// <c>decryptseed.dat/ExtendParams</c> to reject wrong-password PKCS#7 false positives.</summary>
    public bool EnableKeyCheckValue { get; init; }
    /// <summary>When true, generates a fresh random 16-byte IV per encrypted part stored in per-entry seed files.</summary>
    public bool PerPartRandomIv { get; init; }
    /// <summary>When true, allows mixing password and certificate recipients in a single <c>EncryptInfo</c>.</summary>
    public bool AllowMixedRecipients { get; init; }
}

public abstract record OfdDecryptionCredential(string? EncryptInfoId = null);

public sealed record OfdPasswordCredential(string Password, string? UserName = null, string? EncryptInfoId = null) : OfdDecryptionCredential(EncryptInfoId);

public sealed record OfdPrivateKeyCredential(byte[] PrivateKey, string? UserName = null, string? EncryptInfoId = null) : OfdDecryptionCredential(EncryptInfoId);

public sealed record OfdEncryptResult(
    byte[] PackageBytes,
    string EncryptInfoId,
    string? Relative,
    string EncryptCaseId,
    string EncryptScope,
    string DecryptSeedLoc,
    string EntriesMapLoc,
    int EncryptedEntryCount,
    int PreservedPartCount,
    string CryptographicStatus);

public sealed record OfdDecryptResult(
    byte[] PackageBytes,
    int DecryptedLayerCount,
    int DecryptedEntryCount,
    IReadOnlyList<string> RestoredParts,
    string CertificateTrustStatus);

public sealed record OfdEncryptedLayerInfo(
    string Id,
    string? Relative,
    int ChainDepth,
    EncryptionsProvider Provider,
    string EncryptScope,
    string? EncryptDate,
    string DecryptSeedLoc,
    string EntriesMapLoc,
    string EncryptCaseId,
    IReadOnlyList<string?> UserNames,
    IReadOnlyList<string?> UserTypes,
    int EntryCount,
    long TotalCiphertextBytes);

public sealed record OfdEncryptedPackageInspection(
    int MaxId,
    int LayerCount,
    int MaxChainDepth,
    IReadOnlyList<OfdEncryptedLayerInfo> Layers,
    string CryptographicStatus);
