# 中文表单文件清单

`form.ofd`在已有两页中文定位表单上增加了`OFDEntries.xml`、一个空文件和一个**假签名占位文件**。
它只展示声明清单检查，绝不是签名样本。`OFDEntries.xml`也单独保留便于查看。

```sh
Ofdrw.Cli inspect-entries form.ofd
Ofdrw.Cli convert-pdf form.ofd new.pdf
```

第一条预期exit0、`DeclaredFileSetMatches=true`且始终`CryptographicSignatureStatus=NOT_VERIFIED`。
额外增加文件或移除清单内文件会exit2；不支持的路径、损坏清单或超预算会exit1。
编辑、合并及语义草稿拒绝保护声明，不会重新签名。导出PDF不保留OFD签名保证。

重放：`python3 scripts/acceptance_entry_manifest.py --published <发布目录> --work-dir <新目录> --java-output <EntryManifestOracle输出>`。
检查器不打开签名值或其他载荷；包本身仍缓存原ZIP字节。
原Java日期setter/getter不一致、旧视觉失败和跨平台/GUI未验范围保留。

自生成样例/源码MIT；内嵌测试字体来源和OFL见根`NOTICE`及
`tests/Ofdrw.Tests/Fixtures/LicensedFonts`中的许可文件。没有真实密钥或证书。
