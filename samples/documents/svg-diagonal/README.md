# 斜向轴向渐变：有界 SVG 导出

自生成中文两页表单，带模板、嵌套Composite、裁剪、透明度和独立描边。
`edited.ofd`含重复及旋转页；`merged.ofd`含5页。6个simple样例覆盖Extend0/1/2
及反向轴。使用已有CLI：

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 160 120 new.png
```

目标必须不存在。SVG导出新增斜轴Extend0/1/2，未新增Repeat、Reflect、渐变文字
或完整Batik等价。保留输出、工作量和坐标限制。

有限参考6组简单像素零差通过；10组中文/组合页面仍失败，普通页1通道/max1，
旋转页4通道/max1。原超长参考16组失败保留，不能称整体视觉通过。
`clip-10000.svg/png`与`clip-32.svg/png`是无产品代码的裁剪数值范围控制，
`proof.json`说明两个远离边缘点的精确内外关系和实测结果。完整说明见
[SVG-DIAGONAL-EXTENTS](../../../docs/SVG-DIAGONAL-EXTENTS.md)。

所有文档自生成，无业务资料；代码/生成数据MIT，嵌入字体另适用本目录
[OFL.txt](OFL.txt)和[COPYRIGHT.txt](COPYRIGHT.txt)。
