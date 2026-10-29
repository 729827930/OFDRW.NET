# 高精度透明度与包装对象样式

`source.ofd/pdf` 是四页自生成样例：正文/模板共享的中文、PNG 和分组矢量，独立矩形注释、两个附件与内部大纲；第三页是65层极低透明度叠画，第四页是两次半透明叠画。`edited.ofd/pdf` 为复制、旋转、裁剪后的五页版本，`preview.png` 是第一页原生预览。`simple.ofd/pdf` 不使用字体。内容不含个人数据；代码/样例为 MIT，嵌入字体适用仓库已核 OFL，不被 MIT 替代。

包装对象支持文档资源 DrawParam 和通用线型字段。每个字段依次选择：叶对象内联 → 叶 DrawParam/Relative → 包装对象内联 → 包装 DrawParam/Relative → Layer → 默认值。颜色整体替换；包装对象不能直接声明 FillColor/StrokeColor，图片不被画笔染色。Alpha255的包装对象、透明 PageBlock、既有裁剪可用；组透明度、嵌套 Composite、PageRes-only/遮蔽闭包等明确拒绝。

在仓库根目录执行，输出必须尚不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli create-precision-sample artifacts/precision-simple.ofd
artifacts/user-cli/Ofdrw.Cli inspect-styles samples/documents/precision/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/precision/source.ofd artifacts/precision-source.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/precision/page-plan.json artifacts/precision-edited.ofd samples/documents/precision/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/precision-edited.ofd artifacts/precision-edited.pdf --flatten-annotations --embed-attachments
artifacts/user-cli/Ofdrw.Cli render samples/documents/precision/source.ofd 1 480 450 artifacts/precision-preview.png
```

生成命令可追加自行获权、含所需汉字的字体路径。上述命令已在空工作目录、无 Java 的发布程序环境执行；本次仅 Debian13 linux-x64/.NET10.0.14 验收。Windows/macOS、GUI和 PDF/UA 未验。签名编辑拒绝；裁剪、删页、移除注释或引用不构成脱敏。

精度策略是声明 RGB 空间中的连续 source-over，保留颜色Alpha×对象Alpha的整数乘积/65025，原生仅在最终采样输出转换 RGB8。它不是已证明的完整规范/ICC/线性光/组透明度行为。独立分数参考：颜色(20,160,80)、Alpha200×128得到(162,218,186)；65层黑色Alpha1得到灰198；两次(20,160,80)Alpha128得到(78,184,123)。原生均精确匹配，PDF保留对应常量与独立图片软蒙版。

**整体视觉验收未通过。** 24个零容差色心中原生8/8通过；Cairo4/8、Splash3/8通过。PDF后端65层得到灰190；两次叠画绿通道183，另有1通道差。`raw-alpha.pdf` 和 `raw-diagnosis.json` 使用独立手写无OFD/字体/组/图片 PDF 隔离后端观察，不能证明内部算法或全部互操作。`centre-checks.json` 保留实际失败，原参考和容差未放宽。

```bash
python3 scripts/acceptance_precision.py --published artifacts/user-cli --dotnet-root /path/to/dotnet --test-assets artifacts/acceptance/assets --work-dir artifacts/precision-check
python3 scripts/diagnose_precision.py --work-dir artifacts/raw-precision-check
```

前一个脚本需先按项目 README 生成测试资产；后端严格门槛失败时两脚本均返回1，功能完成字段与视觉失败分开。需要已核版本 pypdf/Pillow/Poppler。历史35样例保留旧8位输出，当前导出在其中两个样例改变精确 Alpha；历史失败不因此转为通过。完整范围及恢复证据见[增量36](../../../docs/INCREMENT-36.md)，文件 SHA-256 见 `manifest.json`。
