# 参与贡献指南

感谢你关注并愿意参与 **OFDRW.NET** 的维护与建设！无论是提交 Bug 报告、补充脱敏测试样张、完善文档，还是贡献代码，都非常欢迎。

## 核心原则

1. **零第三方运行时依赖**：`src/` 下的全部库项目仅依赖 .NET BCL（`net8.0;net10.0`），不引入 Java 桥接、PDFBox、SkiaSharp、ImageSharp 或 BouncyCastle 等外部运行时包。
2. **诚实边界，拒绝静默降级**：未支持的规范特性应明确抛出 `NotSupportedException` 或 `InvalidDataException`，不要静默丢弃文字、图形、签章或权限声明。
3. **安全与预算优先**：解析外部 OFD/PDF/图片/字体时必须遵守边界与工作量预算；密码学相关代码应保持常量时间比较与私钥内存清零。
4. **隐私与版权合规**：
   - **严禁**提交真实病历、发票、个人身份信息、私钥、证书密码或任何未脱敏的业务文件；
   - **严禁**提交未经授权的系统或商业字体文件；
   - 所有新增或适配代码需遵循仓库 **MIT License** 及 [NOTICE](NOTICE) 中的署名与许可证要求。

## 开发与测试

```powershell
# 1. 编译全解决方案（启用 TreatWarningsAsErrors，需 0 警告 0 错误）
dotnet build OFDRW.NET.sln -c Release

# 2. 运行双框架独立测试套件（注意：不是 dotnet test）
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release -- artifacts/test-results-net10.xml
dotnet run --project tests/Ofdrw.Tests -f net8.0 -c Release -- artifacts/test-results-net8.xml

# 3. 打包本地 NuGet 并验证消费端冒烟
powershell -ExecutionPolicy Bypass -File scripts/pack-local.ps1
dotnet run --project samples/ConsumerSmokeTest/ConsumerSmokeTest.csproj -c Release -f net10.0
```

只运行单个测试类时可使用：

```powershell
dotnet run --project tests/Ofdrw.Tests -f net10.0 -c Release --no-build -- artifacts/single.xml --class PdfFontFidelityTests
```

## Pull Request 清单

- [ ] 改动已通过 `dotnet build OFDRW.NET.sln -c Release`（0 警告 / 0 错误）
- [ ] 新增功能或 Bug 修复附带对应单元测试，并在 `net8.0` 与 `net10.0` 全量通过
- [ ] 如涉及公共 API 或行为变化，已同步更新 `docs/USAGE.md` / `README.md`
- [ ] 未将 `artifacts/`、临时测试输出或任何敏感/未授权资源提交至 Git
- [ ] Commit 信息清晰简洁（推荐 Conventional Commits，如 `feat(converter): ...`、`fix(font): ...`、`docs: ...`）

## 问题反馈

提交 Issue 时，建议附带：
- `.NET` 版本与操作系统（例如 `.NET 10 / Windows 11` 或 `Linux Docker`）
- 复现代码片段与完整异常堆栈
- 若涉及解析或转换差异，请提供**已完全脱敏**的最小复现文件或结构说明
