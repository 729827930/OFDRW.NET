# OFDRW.NET v0.1.0 开源发布说明（Release Notes Draft）

> 可直接复制到 GitHub **Releases → Draft a new release**（Tag 建议：`v0.1.0`）。

---

## 🎉 首个开源里程碑：OFDRW.NET v0.1.0

**OFDRW.NET** 是向 Java 生态优秀开源项目 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw)（上游基线 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`，Maven `2.5.0`）致敬并基于其设计蓝本独立重写的纯 .NET **OFD（GB/T 33190-2016）** 开发套件。

运行时**零第三方 NuGet 依赖**（纯 .NET BCL，无需 JVM/AWT/PDFBox/SkiaSharp/BouncyCastle），默认面向 **`net8.0;net10.0`**，覆盖 **.NET 8 / 9 / 10 / 11**，遵循与上游一致的 **MIT License**。

### ✨ 核心亮点

- **一站式门面 SDK（`Ofdrw.Net`）**
  - 通过 `OfdToolkit`、`OfdFontLoader`、`OfdStampPosition` 提供简洁的 .NET API，覆盖读取、关键词检索（支持跨 `TextCode`）、导出、导入、合并旋转、水印叠加、国密签章验签、加解密与归档修复。
- **模块化 15 项目架构**
  - 独立拆分为 `Ofdrw.Core`、`Ofdrw.Packaging`、`Ofdrw.Font`、`Ofdrw.Imaging`、`Ofdrw.Graphics`、`Ofdrw.Reader`、`Ofdrw.Writer`、`Ofdrw.Layout`、`Ofdrw.Gm`（零内部依赖）、`Ofdrw.Crypto`、`Ofdrw.Sign`、`Ofdrw.Archive`、`Ofdrw.Tool`、`Ofdrw.Converter` 与 `Ofdrw.Net`。
- **格式互转与 PDF → OFD 字体/字重保真**
  - OFD → PDF（支持可选内嵌 TrueType 可搜索文字）、PNG / JPEG / BMP、SVG（轮廓或可选 `<text>`）、HTML、纯文本。
  - PDF → OFD 纯托管深度引擎：多过滤器流水线、CCITT G3/G4、标准加密解密、`W`/`W*` 裁剪、`/ExtGState`、色彩空间、内联图像、Type0 `/GBK-EUC-H` 解码、内嵌 `/FontFile2` 提取、GBK 字体名解码、`PdfFontResolver` 多字体自动匹配、按需剥离 Windows 宋体（`simsun.ttc`）屏幕点阵表、`Weight`/`Italic` 保真及 `2 Tr` 伪粗体支持（默认输出纯填充 `Weight="700"` 避免阅读器双重加粗）。
- **国密原语、电子签章与加密加固**
  - 纯托管 SM2 / SM3 / SM4（蒙哥马利阶梯常量时间标量乘、常量时间 PKCS#7 与 C3/摘要校验、`ZeroMemory` 私钥内存清零）。
  - GB/T 35275 SignedData、GM/T 0031 SES v1/v4/v5、PKCS#12（含 SM3/PBMAC1/RC2-CBC）、PEM、外部 HSM/UKey 回调、续签 `ContinueSign`、骑缝章与关键词盖章、离线证书信任链、RFC 3161/GM/T 0033 时间戳。
  - GM/T 0099-2020 口令与 SM2 证书加解密、KCV 校验与分片随机 IV。
- **OFD-A 归档预检与规范化修复**
  - 24 项预检规则与 `OfdAStrict` 自动修复（元数据、权限、非 Goto 动作、音视频、附件、资源迁移、批注、`PageBlock` 展平、BMP/GIF/TIFF→PNG 转换、嵌入 TTF 子集化、孤儿清理）。

### ✅ 验证情况

- Windows `.NET 10.0.16` 与 `.NET 8.0.34` 全量测试：**`2,195 / 2,195` 通过**（`0` 警告 / `0` 错误）
- OpenSSL 4.1.0 SM2 / SM3 / SM4 交叉校验：**`4 / 4` 通过**
- 全套 15 个本地 `.nupkg` 打包与离线 `ConsumerSmokeTest`：**通过**
- GitHub Actions 双系统（Ubuntu + Windows）双框架（`net8.0` + `net10.0`）CI 工作流已就绪

### 📌 已知边界

- 不依赖 PDFBox / HarfBuzz / SkiaSharp；PDF → OFD 暂不支持 Type3 字体、XFA 表单、Mesh 渐变及复杂软蒙版/混合模式。
- 字体引擎暂不支持可变字体（`fvar`）、彩色位图字形与复杂脚本整形。
- 当前 Windows 环境尚未重跑 Java 21 + Linux Poppler/RSVG/Cairo/HarfBuzz 跨实现视觉对照矩阵，历史严格像素比对状态见 `docs/VISUAL-STATUS.md`。
- 软件国密实现不替代商用密码检测认证或硬件加密卡，高安全场景建议通过 `OfdExternalSm2SignContainerOptions` 对接合规 HSM/UKey。

### 🚀 快速使用

```xml
<ProjectReference Include="path\to\OFDRW.NET\src\Ofdrw.Net\Ofdrw.Net.csproj" />
```

完整调用教程请见 **[docs/USAGE.md](../docs/USAGE.md)**；英文说明见 **[README.en.md](../README.en.md)**。

### 🙏 致谢

衷心感谢 [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) 作者 `Quan guanyu` 及全体社区贡献者为国产 OFD 开源生态做出的杰出贡献！

---

## English Summary

**OFDRW.NET v0.1.0** is the first open-source milestone of a pure managed .NET (`net8.0;net10.0`, zero runtime dependencies) port and rewrite inspired by and built with deep respect for [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) (baseline `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`, Maven `2.5.0`, MIT License).

### Highlights
- **15 modular projects** with the unified **`Ofdrw.Net` (`OfdToolkit`)** facade.
- **OFD ↔ PDF / PNG / JPEG / BMP / SVG / HTML / Text** including a bounded pure-managed **PDF → OFD** engine with `PdfFontResolver`, `/FontFile2` extraction, GBK font-name decoding, opt-in `simsun.ttc` bitmap-table stripping, and standard `Weight`/`Italic` preservation.
- **Hardened pure-managed GM crypto, signing & encryption** (SM2/SM3/SM4 with constant-time operations and `ZeroMemory`), SES v1/v4/v5, external HSM/UKey callbacks, `ContinueSign`, timestamps, and GM/T 0099-2020.
- **OFD-A 24-rule preflight & `OfdAStrict` repair**.

### Verification
- Windows `.NET 10.0.16` & `.NET 8.0.34`: **`2,195 / 2,195` tests passed**, `0` warnings / `0` errors.
- OpenSSL 4.1.0 SM2/SM3/SM4 cross-check: **`4 / 4` passed**.
- All 15 local NuGet packages built & verified via `ConsumerSmokeTest`.

Licensed under **MIT** — see `LICENSE` and `NOTICE`. Sincere thanks to [**ofdrw/ofdrw**](https://github.com/ofdrw/ofdrw) and all its contributors.
