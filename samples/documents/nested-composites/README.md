# 有界嵌套矢量资源

`source.ofd/pdf` 是两页自生成中文/图片文档：三个共享定义形成三级引用，包含透明PageBlock、模板、非零原点、90度变换、最近包装样式及裁剪；`edited.ofd/pdf` 是三页复制/旋转/裁剪结果。`simple.ofd/pdf` 无字体版本；`flat.ofd/pdf` 是独立Python Fraction几何/样式展开对照，非产品降级输出；`preview.png` 是原生第一页。无个人数据，代码/文档MIT，内嵌字体为已有OFL子集，许可在 `tests/Ofdrw.Tests/Fixtures/LayoutFont`。

支持文档作用域无环引用，每条路径最多8个矢量定义；单定义64成员/64块、PageBlock深8；包装Alpha必须255、CTM轴对齐且可逆，不进行Boundary自动缩放。保留每层Boundary、名义尺寸与Clips相交、深度优先次序、逐字段最近包装样式和资源身份。循环、深度/实例/叶/XML/累积裁剪超预算、页级资源遮蔽、动作、组透明度、通用注释外观明确拒绝。资源缓存按定义，展开配额按每个实际使用位置计费。

从仓库根目录运行，所有输出路径须不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli create-nested-composite artifacts/nested-simple.ofd
artifacts/user-cli/Ofdrw.Cli create-nested-composite artifacts/nested-cjk.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
artifacts/user-cli/Ofdrw.Cli inspect-composites samples/documents/nested-composites/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/nested-composites/source.ofd artifacts/nested-source.pdf
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/nested-composites/page-plan.json artifacts/nested-edited.ofd samples/documents/nested-composites/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/nested-edited.ofd artifacts/nested-edited.pdf
artifacts/user-cli/Ofdrw.Cli render samples/documents/nested-composites/source.ofd 1 240 200 artifacts/nested-preview.png
```

本轮482项测试与23项干净发布检查通过。65次CLI/外部工具调用达到预期退出状态，独立PDF读取核对Unicode次序/位置、图像以及混合合并的附件和导航；这不等于所有视觉通过。独立Fraction展开参考与原生/Cairo两页全buffer一致；Splash第一页最大通道差9超过容差1，第二页一致，`pixel-checks.json`保留失败，整体脚本返回1。没有改变坐标、原始参考或容差。旧9/24透明度及16/48渐变后端失败继续保留。

```bash
python3 scripts/acceptance_nested_composites.py --published artifacts/user-cli --dotnet-root /path/to/dotnet --test-assets artifacts/acceptance/assets --work-dir artifacts/nested-check
```

先按主README运行发布验收生成测试资产。实际平台Debian13linux-x64/.NET10.0.14；Windows/macOS/真实OFD GUI/完整视觉/PDFUA未验。签章、复杂整形等完整范围仍未完成；删除/裁剪/移除引用不是脱敏。见[增量38](../../../docs/INCREMENT-38.md)及 `manifest.json`。
