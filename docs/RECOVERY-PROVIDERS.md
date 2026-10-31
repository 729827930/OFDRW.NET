# Bounded exact-container providers

Increment89 introduces an explicit storage adapter for the existing recovery data. It does not change the frozen v1/v2 files or any OFD runtime behavior. Hashes provide integrity, not authenticity. Large-point acceptance and final delivery are recorded separately in the local handoff; the small tests alone do not establish full recovery.

Two counts must remain distinct: physical provider ZIP files (cap128), and exact historical ZIP identities inside them (cap128, currently120). The latter identities and their original whole-container bytes/SHA, inner directory/CRC/reference/slice checks and raw-byte domains remain. Combining storage into approximately3 physical providers is not a claim that only3 historical ZIP identities exist or that historical validation work disappears.

Providers contain unencrypted regular ZIP_STORED chunks of at most64MiB, with at most512MiB per provider and32768 unique chunk payloads. A flat catalog maps each historical ZIP to at most8 ordered fixed-size chunks, without nested recipes or filesystem fallback. Each chunk SHA/CRC and each entire original ZIP SHA is verified. Direct new payload objects use the same flat chunks without minting new historical ZIP names; the storage primitive supports empty/duplicate payloads. A complete future closed-run writer is a separate API, not claimed by this primitive.

Provider chunk bytes and the combined original/direct recipe bytes each retain2GiB bounds. Original v1/v2 logical aliases50000, unique objects32768 and separate legacy/object raw2GiB domains remain. The adapter adds a stricter aggregate physical directory-index guard98304 (65536 legacy plus32768 unique); old per-ZIP32768 caps are unchanged. Virtual reads are bounded64MiB per call/512MiB per view, with a store-wide encoded-I/O charge of8×declared original/direct bytes+64MiB. Seek never resets work, closed owners cannot reopen views, concurrent views remain128 and all provider streams are checked/closed before success. This I/O counter is separate from the frozen512MiB schema2 slice reconstruction work cap.

The virtual adapter repeats original semantic closure through provider views, including supplementary original containers. The unchanged v1 reader still requires actual original files; it does not gain virtual support. An explicit export entry can reconstruct each original ZIP byte-for-byte for old tooling. Export must target an absent file; do not materialize all original containers simultaneously when the capacity plan allows only serial export. No tool here deletes inputs, runs SDK/network/hooks or alters certificates/authentication.

```sh
python3 -B scripts/capsule_store.py --store /saved/artifacts validate --catalog /saved/artifacts/checkpoints/capsule-89/containers/catalog.json
python3 -B scripts/capsule_recovery.py --store /saved/artifacts restore --point /saved/artifacts/checkpoints/capsule-89/point.json --output /new/recovered
```

Only hashes selected through a trusted handoff should be executed. Missing/conflicting/corrupt/unsafe/over-budget providers or metadata fail. Fresh restore output is exclusive, parents are checked again after long validation, and original evidence names/bytes remain unchanged. Frozen metadata stays byte-for-byte intact; stricter new adapter checks reject boolean sizes and unclosed supplementary references rather than rewriting old evidence.

Tests use real small Git bundles/ZIPs, remove their own original ZIP fixtures to prove no path fallback, reconstruct source/evidence and whole/slice sidecars, and exercise malformed catalogs, exact metadata, owner closure, races, resource limits and export bytes. Full migration and visual acceptance, other operating systems and cryptographic signature validation remain incomplete. SDK calls in the selected environment require the existing env42/Home and explicit DOTNET_GENERATE_ASPNET_CERTIFICATE=false.
