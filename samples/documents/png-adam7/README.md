# Adam7 PNG 与中文复用文档

`source-adam7.png`/`source-plain.png`是同一手工RGBA样本的两种编码。`sources.ofd/.pdf`展示11种支持的颜色/位深组合，OFD保留原隔行PNG。`canvas.ofd/.pdf`为中文caption及Path/图片/模板/嵌套Composite3页；预览400×360。图片不是OCR文字。

`Ofdrw.Cli decode-png source-adam7.png new.png`可完整解码；`convert-images new.ofd source-adam7.png --page 17 9 --ppm 1`生成图像页。用`create-reusable-canvas new.ofd source-adam7.png tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf`回放中文3页，再`convert-pdf new.ofd new.pdf`。文件必须使用新路径。

图样和示例代码为自生成MIT，根[LICENSE](../../../LICENSE)、实际第三方[NOTICE](../../../NOTICE)各自保留。中文字体沿既有[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)、[COPYRIGHT](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)、[provenance](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json)。replay.json记录实际字节与SHA。

Pillow/Java灰度透明度差异及其它视觉失败保留，不宣称全视觉、任意Java或跨平台兼容。16位/APNG/色彩管理未支持，签名未验，不推送部署。
