# OFD FEK wrap/unwrap known-answer samples

`ofd-fek-kat.json` is a synthetic model emitted by `scripts/acceptance_ofd_fek_wrap.py --emit-samples` and
re-checked by `tests/Ofdrw.Tests/OfdFekProtectionTests.cs`. It records the two GM/T 0099-2020 附录 C protection
cases over a 16-byte file-encryption key (FEK):

- `Password` (case `1.1.1`): `Kek = SM3-KDF(password_UTF8, 16)` and
  `EncryptedWk = SM4-CBC-PKCS#7(Kek, Iv, Fek[16])` (32 bytes). The password `ofd-fek-password`, FEK, IV,
  `UserName="alice"` and `UserType="Owner"` are invented synthetic placeholders.
- `Certificate` (case `1.1.2`): `EncryptedWk = SM2Cipher DER` (GB/T 35276-2017 7.2) of
  `SM2-encrypt(PublicKey, Fek[16])` in raw C1C3C2 layout with a fixed nonce; only the 16-byte FEK is encrypted
  and the IV is carried in plaintext. The private key
  `1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0` and nonce
  `4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f` are the public standard example inputs
  (GB/T 32918.4-2016 Appendix A.2); the FEK, IV and `UserName="bob"` are invented placeholders.

`UserCert` (`3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274`, 34 bytes) is a **synthetic
opaque carrier placeholder, NOT a real certificate** — the primitive carries it verbatim into `UserInfo.UserCert`
and never parses it, extracts a public key from it, or checks that `PublicKey` corresponds to it. Every value is
independently re-derived in pure Python (SM3 + SM4-CBC + SM2 + GB/T 32918.3 KDF + SM2Cipher DER) and OpenSSL-verified.
No real key, certificate, private key or document is included; nothing here encrypts an OFD package, serializes
`UserInfo`/`DecyptSeed` XML, or evaluates certificate trust. `CryptographicStatus` is `SYNTHETIC_KAT`.

Inspect with the published CLI:

```
Ofdrw.Cli fek-kat
Ofdrw.Cli fek-wrap password ofd-fek-password 000102030405060708090a0b0c0d0e0f 101112131415161718191a1b1c1d1e1f alice Owner
Ofdrw.Cli fek-unwrap password ofd-fek-password 101112131415161718191a1b1c1d1e1f 23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167
Ofdrw.Cli fek-wrap cert 04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119 0f0e0d0c0b0a09080706050403020100 1f1e1d1c1b1a19181716151413121110 3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274 bob --k=4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f
Ofdrw.Cli fek-unwrap cert 1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0 1f1e1d1c1b1a19181716151413121110 3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717
```

`fek-kat` independently recomputes both blocks, reports each match boolean (`KekMatches`, `EncryptedWkMatches`,
`UnwrapMatches` for password; `PublicKeyMatches`, `EncryptedWkMatches`, `UnwrapMatches` for certificate), and exits
0 only when all known answers match. `fek-wrap password`/`fek-wrap cert` produce the `EncryptedWK` carrier;
`fek-wrap cert` uses a random nonce by default (non-deterministic, `Nonce="random"`, `K=null`) or a caller-fixed
nonce with `--k=` (`Nonce="fixed"`) for standard known-answer tests **only** — a fixed or reused nonce leaks the
shared secret, so never use it with real keys. `fek-unwrap password`/`fek-unwrap cert` recover the 16-byte FEK and
the carried IV. Every command states in `Scope` that it is a bounded OFD FEK wrap/unwrap primitive
(GM/T 0099-2020 附录 C), **not** the OFD document encryption container, `UserInfo`/`DecyptSeed` XML, package
integration or integrity protection.

The CLI refuses an empty password or userName, a FEK/IV that is not 16 bytes, a malformed or off-curve public key,
an empty userCert, a wrong-length or out-of-range private key/nonce, a wrong password (PKCS#7 failure), a tampered
or malformed `EncryptedWK`, a wrong private key (SM2 C3 mismatch), and malformed hex — all with exit code 1.
`scripts/acceptance_ofd_fek_wrap.py` re-derives every report field with an independent Python SM3 + SM4-CBC + SM2 +
KDF + SM2Cipher DER implementation and requires exact JSON equality, re-checks the committed model, cross-checks a
second independent password (UTF-8) and certificate fixture, independently decrypts the random-nonce certificate
wrap, and — when OpenSSL 3.x with SM2/SM3 is available — cross-verifies bidirectionally: the CLI certificate
`EncryptedWK` decrypts under OpenSSL to the FEK, an OpenSSL-produced FEK ciphertext unwraps under the CLI, and
OpenSSL SM3 matches the independent SM3.