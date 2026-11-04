# 中文PNG源图裁剪画布

source.png为自生成6×4 RGBA像素图，plan.json指定整数源框(1,1,3,2)、
目标毫米框、剪切CTM、全局alpha及矩形裁剪。canvas.ofd/pdf为真实两页输出，
第二页复用模板；preview.png为原生第一页预览，不是全视觉通过。

仓库根目录执行，输出须不存在：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/canvas-images-published
dotnet /tmp/canvas-images-published/Ofdrw.Cli.dll create-image-canvas /tmp/canvas-images-new.ofd samples/documents/canvas-images/source.png samples/documents/canvas-images/plan.json tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf
dotnet /tmp/canvas-images-published/Ofdrw.Cli.dll convert-pdf /tmp/canvas-images-new.ofd /tmp/canvas-images-new.pdf
```

API和预算见[说明](../../../docs/CANVAS-IMAGES.md)。这是源图像素裁剪后放置，
不声称文档脱敏、OCR、原图文件元数据或原Java全透明像素/单位等价。原生与
PDF后端严格零差仍有失败，预览不能代替所有阅读器验收。本轮不推送部署。
代码、说明、自生成像素图沿根[LICENSE](../../../LICENSE)和实际来源[NOTICE](../../../NOTICE)。
嵌入字体另按[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、
[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)及
[provenance](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)保留。
replay.json绑定实际输入、字体及输出SHA，不复制额外字体文件。

第149批仅完全不透明可见字形的PDF表示兼容修复后，当前转换原字节参照为canvas-149.pdf；原canvas.pdf及OFD/PNG保持原字节，原失败记录未改。replay.json分别记录两版。非不透明文字、描边和搜索层不改；不是全视觉通过。

第150批当前转换参照为canvas-150.pdf，仅省略已严格证明几何冗余的矩形clip软蒙版使用；所有验证、蒙版对象、原Boundary及绘制几何保持。前两版PDF和原OFD/PNG保留。该样例四个角度的表示比较仍须按本轮实跑报告判断，不能推断全视觉或全部格式等价。
