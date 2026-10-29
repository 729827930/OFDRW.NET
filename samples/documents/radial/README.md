# 同心圆径向渐变

实际自生成文件：`source.ofd/pdf` 两页中文、四种延伸、双层Composite/模板、剪切产生的椭圆及带孔裁剪；`edited.ofd/pdf` 三页复制/旋转/裁剪；`object-edited.ofd/pdf` 移动一个环形对象并修改透明度；`simple.ofd/pdf` 无字体版本；`preview.png` 为原生第一页。`raw-control.pdf` 是独立手写四页PDF诊断，无OFD/字体/显式clip/SMask/group，非产品回退。无个人数据，MIT代码/样例，内嵌字体来自已有审计OFL子集，许可在 `tests/Ofdrw.Tests/Fixtures/LayoutFont`。

仅支持Path内联FillColor、Direct、同心圆、两opaque directRGB8色标、位置缺省或0/1。0≤StartRadius<EndRadius≤1e6且gap≥1e-6mm；StartRadius/Eccentricity/Angle缺省0，Extend缺省0。Extend1向内、2向外、3两侧，未延伸区域不绘制。色标使用自己ColorSpace或文档DefaultCS，外层CS另验。非均匀CTM和剪切在原始局部圆上生效，不能按Boundary拟合半径。椭圆参数/偏心/缩小半径、非零Angle、Repeat/Reflect/MapUnit、多色标/可变色标Alpha、DrawParam/Text/Stroke/注释渐变及组透明度明确Unsupported；它们不因此成为非法OFD。

仓库根目录运行，输出路径必须不存在：

```bash
dotnet publish samples/Ofdrw.Cli -c Release -o artifacts/user-cli
artifacts/user-cli/Ofdrw.Cli create-radial-sample artifacts/radial-simple.ofd
artifacts/user-cli/Ofdrw.Cli create-radial-sample artifacts/radial-cjk.ofd tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf
artifacts/user-cli/Ofdrw.Cli inspect-paints samples/documents/radial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf samples/documents/radial/source.ofd artifacts/radial-source.pdf
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/radial/page-plan.json artifacts/radial-edited.ofd samples/documents/radial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/radial-edited.ofd artifacts/radial-edited.pdf
artifacts/user-cli/Ofdrw.Cli edit-ofd samples/documents/radial/object-plan.json artifacts/radial-object-edited.ofd samples/documents/radial/source.ofd
artifacts/user-cli/Ofdrw.Cli convert-pdf artifacts/radial-object-edited.ofd artifacts/radial-object-edited.pdf
artifacts/user-cli/Ofdrw.Cli render samples/documents/radial/source.ofd 1 400 320 artifacts/radial-preview.png
```

492项测试和23项干净发布检查通过；95次功能调用达到预期退出状态，不等于所有视觉通过。独立60位Decimal计算每个原生像素的64个采样点，16/16色心通过；Cairo5/16、Splash4/16失败（最大18、6；容差0），整体验收返回1。独立原始PDF复现完全相同的32个外部RGB，未改变参考/产品坐标或容差。另1408个70位Decimal64剪切/彩色背景/透明度/孔洞控制全部通过，共享4096画笔成功、4097无输出拒绝。旧9/24透明度、16/48轴向及Splash9/32等失败保留。

```bash
python3 scripts/acceptance_radial.py --published artifacts/user-cli --dotnet-root /path/to/dotnet --test-assets artifacts/acceptance/assets --work-dir artifacts/radial-check
```

先按主README运行发布验收生成测试资产。本轮Debian13linux-x64/.NET10.0.14实际运行；Windows/macOS/真实GUI/PDFUA及完整视觉/字体/签章/模块兼容未验。PDF为真正Type3 Shading及原有可搜索Unicode/矢量轮廓；不是原字体嵌入或全页位图。裁剪/删页/删除引用不是脱敏。见[增量39](../../../docs/INCREMENT-39.md)和 `manifest.json`。
