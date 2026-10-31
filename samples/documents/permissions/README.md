# 中文权限声明样例（4 / 5 / 9 页）

这些是自生成的中文表格、图片和固定文字，不含个人数据。`permissions.json` 添加六个 true 和无限打印份数，`edit.json` 复制并旋转第二页，再合并成九页。声明只作为元数据；不是 DRM、打印计数、系统截图控制、认证或 PDF 加密。

在仓库根目录使用已有 .NET 10 SDK：

```sh
# 本执行容器还须先 source /tmp/ofdrw-env42.sh，保持已有 CLI Home。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-published
python3 scripts/replay_permissions_sample.py --published /tmp/ofdrw-published --dotnet-root "$DOTNET_ROOT" --work-dir /tmp/ofdrw-permissions-replay
```

目录必须全新。`replay.json` 列出九条实际 CLI 命令及九个输出的 SHA256；基底是相邻 `../planar-tiff/source.ofd`，该文件不可遗漏。Python 验证需 Pillow、pypdf；产品运行不依赖这些工具或 Java。直接用发布目录的 `Ofdrw.Cli inspect-permissions source.ofd` 查看声明。

`source.pdf` / `edited.pdf` / `merged.pdf` 是真实可搜索矢量文字 PDF，权限 XML 按文档记录于 Info 元数据 `/OfdPermissionsN`；不是 PDF 安全权限。PNG 是原生预览，不能代替完整视觉兼容验收。

受限布尔值、有限打印份数、任意 ValidPeriod（包括空节点）均使当前渲染、PDF、源文字提取和编辑合并明确 Unsupported。已有受限声明不能通过此编辑器清除或放宽。日期只读写真实、无时区、整秒的本地时间，不执行时钟策略。原始 XML/包 API 仍可读取，不能当作访问控制。删除/裁剪也不是脱敏。

样例及计划由本项目生成，沿仓库 MIT；内嵌 CJK 字体来自测试夹具的 OFL 字体，许可见 [字体 OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)。字体说明和来源见同目录上级样例的许可说明以及仓库 NOTICE；第三方 Apache 来源只适用于明确列出的移植文件。没有捆绑商业字体。

仅 Debian Linux x64、SDK 10.0.403 / runtime 10.0.14 实测。Windows、macOS、GUI、PDF/UA、复杂整形、真实签章和完整库兼容未验；原 TIFF/GIF/Splash 等失败保留原门槛。
