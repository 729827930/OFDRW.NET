# OFD 文档加解密容器样例（合成）

本目录是**有界 OFD 文档加解密容器**（GM/T 0099-2020 附录 C：`OFDEncryptor`/`OFDDecryptor`）的合成夹具，
对应 `Ofdrw.Tool.OfdDocumentCrypto` 与 CLI `inspect-encrypted-ofd` / `encrypt-ofd` / `decrypt-ofd`。

- `source.ofd`：`create-drawing` 生成的明文示例 OFD（未加密，包含内嵌字体、中文文字、路径与图片）。
- `encrypted-password.ofd`：口令模式（`1.1.1`）加密后的 OFD（`OFD.xml` 未加密，`Encryptions.xml`、`Encrypt_1/decryptseed.dat`、`Encrypt_1/entriesmap.dat` 与 `.enc` 密文）。
- `encrypted-cert.ofd`：证书/SM2 公钥模式（`1.1.2`）加密后的 OFD（使用公开示例私钥与合成占位 `UserCert`，`CertificateTrustStatus=NOT_VERIFIED`）。
- `ofd-document-crypto-kat.json`：合成样例字节数、SHA-256 与合成测试向量摘要。
