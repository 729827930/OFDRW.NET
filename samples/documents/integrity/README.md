# 中文表单：完整单号和标签

这是项目自生成、无个人数据的代表样例。`input.json` 中 `integrity:true`
让单号 `123456789` 和短中文标签保持完整；表格自动分页、重复表头，
同时包括普通富文本格和按顺序排列的内容格。页眉页脚的数字生成后是普通
固定文字，复制、旋转、合并保留原字面值，不自动重新编号。

在仓库根目录使用 SDK 10.0.403 构建发布：

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/published
python3 scripts/replay_integrity_sample.py --published artifacts/published \
  --dotnet-root /path/to/dotnet --work-dir /tmp/ofdrw-integrity-replay
```

工作目录必须不存在；依赖 Python pypdf，`replay.json` 列出全部九条 CLI
命令和九个原始文件 SHA256。发布应用可直接用 `layout-table input.json new.ofd
<有使用权的字体>`，随后 `convert-pdf new.ofd new.pdf`；没有 Java 运行时依赖。
本环境 SDK 调用还必须 source `/tmp/ofdrw-env42.sh` 并显式设置
`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`，使用既有 CLI Home。

`source.ofd/pdf` 是自动布局表单；`edited` 复制并旋转第一页；`merged`
合并编辑稿和原稿。`preview.png`/`merged-preview.png` 是原生显示示例。
超宽不可拆片段、缺字、复杂整形明确失败，不会为了塞进格子而丢掉文字。
限制和独立验证见 [本轮说明](../../../docs/INCREMENT-71.md)。

源码采用根目录 [LICENSE](../../../LICENSE) MIT，第三方信息见
[NOTICE](../../../NOTICE)。样例内嵌的重命名字体子集来自仓库
`tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，
版权及 SIL OFL 1.1 分别见该目录 `COPYRIGHT.txt` 和 `OFL.txt`；
字体许可嵌入 OFD/PDF 中保留，未另复制重复字体。不是全字体/复杂脚本支持。
