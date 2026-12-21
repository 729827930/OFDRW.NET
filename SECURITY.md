# 安全策略（Security Policy）

## 支持版本

目前 **OFDRW.NET** 处于 `0.1.x` 持续维护阶段，仅对 `main` 分支的最新提交提供安全修复。

## 安全设计说明

本项目在处理外部不可信文件与密码学原语时采取了以下防护措施：

- **解析器资源预算**：ZIP 条目数/总字节/路径穿越检查、XML 深度与字符限制（禁用 DTD/外部实体）、图像像素/解码工作量限制、PDF/字体流大小限制。
- **密码学加固**：
  - SM2 标量乘法采用蒙哥马利阶梯（Montgomery Ladder）常量时间实现；
  - SM4 CBC PKCS#7 填充校验与 SM2 C3/摘要校验采用常量时间比较（`CryptographicOperations.FixedTimeEquals`）；
  - 敏感私钥与中间缓冲区使用 `CryptographicOperations.ZeroMemory` 清零。
- **签章完整性保护**：对已签章的 OFD 默认拒绝结构性修改（合并、删页、水印、归档修复），避免静默破坏签名摘要。

> **合规提示**：`Ofdrw.Gm`、`Ofdrw.Crypto` 与 `Ofdrw.Sign` 为纯托管软件开源实现，不构成国家商用密码检测认证或硬件密码模块（HSM）替代品。高安全等级生产环境建议通过 `OfdExternalSm2SignContainerOptions` 接入具备合规资质的硬件加密机或 UKey。

## 报告安全漏洞

如果你发现了安全漏洞（例如解析器 DoS、路径穿越、密码学实现缺陷或签章校验绕过），请**不要**直接在公开 Issue 中披露完整利用细节。

请通过 GitHub 仓库的 **Security → Report a vulnerability**（Private Vulnerability Reporting）私密提交，并提供：
- 受影响的模块与提交版本
- 漏洞复现步骤或最小脱敏 PoC
- 潜在影响评估及修复建议（如有）

我们会在收到报告后尽快确认、排查并发布修复说明。
