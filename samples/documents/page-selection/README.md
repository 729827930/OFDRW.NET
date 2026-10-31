# 按页选择合并

自生成中文样例，无个人数据。复用[七页源文档](../plain-text/source.ofd)，第二份 `other.ofd` 保留其合法字体/布局、将文字替换为Z并加标题，用于检查相同资源ID在不同输入中正确隔离。`selection.json` 按顺序选源1第3、1页，源2第2页，再选源1第3页；输出4页，重复页保留，显式取第二份源的元数据。不是按文件名缓存。

```sh
Ofdrw.Cli merge-pages selection.json new.ofd ../plain-text/source.ofd other.ofd
Ofdrw.Cli convert-pdf new.ofd new.pdf
```

计划只允许数字输入索引、文档号、页码，均从1开始；不从JSON读取文件路径。`pages`省略、null、空数组表示所选文档全部页；`metadataSource`须指向计划实际选择的文档。目标必须不存在；最多16个显式文件、128行选择、1000页次、256KiB计划和128MiB压缩输入。现有资源、字体、页面区域、注释、附件、导航预算及拒绝边界继续有效。

`navigation.json` 对[矩形导航源](../rectangle-navigation/source.ofd)选第2、1、2页：既有链接/书签重绑定至首次保留目标页，附件只复制一次。PDF导出须明确同意 `--flatten-annotations --embed-attachments`；丢失导航目标、带签、业务标引及其他不支持组合明确拒绝，不伪保有效签名，也不是脱敏。

```sh
python3 scripts/replay_page_merge_sample.py --published /absolute/publish --dotnet-root /absolute/dotnet --work-dir /new/temporary/directory
```

五条命令逐字节复现五个输出；PDF使用既有矢量字形/Unicode子集，不宣称嵌入原字体或完整视觉兼容。源码/新文档采用根[MIT](../../../LICENSE)，原字体的[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)和[版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)保留。完整移植及Windows/macOS/GUI验收未完成；[本轮说明](../../../docs/INCREMENT-87.md)。
