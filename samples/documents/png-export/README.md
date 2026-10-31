# 按密度批量导出 PNG

自生成、无个人数据。`physical.ofd` 使用非零 PhysicalBox 原点和小数尺寸，蓝色矩形故意越出物理页面；`preview.png` 为26×11像素，保留50%末列、25%末行的8×采样覆盖，页面外为白色。`physical.zip` 包含该 PNG 和尺寸/密度/哈希清单。

`chinese-pages.zip` 复用[已有中文源文件](../plain-text/source.ofd)，按第3、1、3页顺序导出，顺时针90°，每毫米1.5像素，序号命名避免重复页文件冲突。只存小型栅格交付，不重复字体或全量归档。

```sh
Ofdrw.Cli export-png samples/documents/png-export/physical.ofd physical.zip --ppm 2.5
Ofdrw.Cli export-png samples/documents/plain-text/source.ofd chinese-pages.zip --pages 3,1,3 --index-base sequence --ppm 1.5 --rotation 90
python3 scripts/replay_png_export_sample.py --published /absolute/publish --dotnet-root /absolute/dotnet --work-dir /new/temporary/directory
```

目标ZIP必须不存在，父目录必须已存在。CLI页码/文档号从1开始；API及ZIP清单的PageIndex/DocumentIndex和文件名从0开始。默认每毫米2像素；每页最多1M像素、32页次、合计4M像素、32MiB输出，既有原生绘制预算也有效。PNG为不透明RGB8，pHYs单位为像素/米；仅0/90/180/270°旋转。不支持的绘制、带签输入、限制声明、超预算明确失败，不自动降密度或取部分页。

源文件/新代码采用根[MIT](../../../LICENSE)。中文源使用OFL字体，许可、来源及真实版权路径见[源样例说明](../plain-text/README.md)、[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)和[字体版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)。这里输出是栅格快照，不保留搜索文字、交互链接、附件或签名验证；不是脱敏。完整移植及全部视觉/跨平台验收尚未完成，详见[本轮范围](../../../docs/INCREMENT-86.md)。
