# 不透明RGB背景的原生预览与PNG导出

可在绘制前指定RGB8底色，适合有透明图片、白色正文或需要统一底色的页面快照。
所有旧入口和默认白底输出保持；旧PNG/ZIP的字节及manifest字段顺序仍核对。

```csharp
var options = new CanvasPngOptions(PixelsPerMillimeter: 2.5)
{
    Background = new Rgba(242, 247, 255)
};
var pages = CanvasPngExporter.Build(reader, options);
var actualBackground = pages[0].Background; // owned page metadata, opaque Rgba
CanvasPngExporter.WriteArchive(reader, "new.zip", options);

var rgb = PageRasterizer.RenderOnBackground(reader, 1, 480, 360,
    new Rgba(242, 247, 255));
```

另有 `RenderAtPixelsPerMillimeterOnBackground`。新增方法名不占用旧重载的参数
位置；旧 `documentIndex`、`default` 字面量调用、CanvasPngOptions原7参数构造/
解构及PngPageInfo保持。原生方法可通过命名 `strokeBoundaries` 组合138可选边界
规则；批量PNG导出仍用默认device规则。

```sh
Ofdrw.Cli export-png input.ofd new.zip --ppm 2.5 --background F2F7FF
Ofdrw.Cli render input.ofd 1 480 360 new.png --background F2F7FF --stroke-boundaries source
```

颜色为六个ASCII十六进制字符，大小写均可；可选`#`前缀在shell中应写作
`--background '#F2F7FF'`。不接受三位缩写、八位alpha、非ASCII数字、重复或缺值
选项。目标文件必须不存在，父目录必须存在。

## 实际语义和拒绝范围

固定上游CanvasImageExporter在exportPage时把background交给CanvasSurface，
BufferedImageSurface先以AlphaComposite.Src填初值，随后绘制正文，最后做像素
旋转和编码。本子集保留这个顺序，只实现不透明RGB8底色。

每个子样本先初始化背景，再进行已有声明RGB域的source-over，最后8×8求均值
并量化。白色墨迹是真正绘制的白色，透明源alpha0保留背景；不是把最终图中的
白像素替换成另一种颜色。PhysicalBox小数尺寸的ceil存储余边、ApplicationBox
外、pattern空隙及空页均保留同一底色。四分之一转仍是完成图像的精确像素置换。

输出为不透明RGB8 PNG。`Background=null`、非255 alpha以及`default(Rgba)`明确
拒绝，**不支持透明或半透明底色**，也不暗中退回白色。黑底应使用`new Rgba(0,0,0)`。
不增加ICC、线性光、CMYK背景、颜色反转、自动提高文字对比度或全Java抗锯齿等价。
选底色不会更改OFD、PDF、对象颜色、页引用或签名状态。

custom archive的根manifest增加`BackgroundRGB:[242,247,255]`，以三个整数记录
实际matte。省略和显式白色均保留旧白底分支，没有该新增字段；Schema仍为
OFDRW.NET.PNG/1，既有Pages/Info、最终尺寸、pHYs、Bytes和SHA256含义不变。
Build返回页的只读Background直接给出实际颜色，Info原记录未增加字段。

既有1M/page、32次、4M合计像素、32MiB输出、64Miwork等上限不增加。custom
初始化在填充前按输出像素收费；这是固定64样本初始化的成本模型，不是CPU
指令或子样本写次数的精确计量。白色快路径和计费保持。整包先构建后写流，
失败不写部分页；最终目标流I/O失败仍可能部分输出，流保持调用方所有。

## 验证与未通过项

独立Fraction检查1430个物理页/应用框/pattern/白墨/alpha像素，以及32个多层
alpha和透明PNG像素。真实中文两页经过编辑/合并成为五页，PNG读取、重复选择、
四转、pHYs、CRC、SHA及PDF文字核对；无效背景和后页失败均不产生输出。

Java控制直接编译固定上游CanvasSurface/BufferedImageSurface原文件，使用当前
JDK21.0.12.1进行小型像素对齐操作。背景初始化和白墨吻合；彩底多层合成仍有
**12像素/12通道/max1**零差失败。白底控制也有12像素/16通道/max1，且本实现
白底输出与实际旧138发布的89B PNG原字节一致。数学控制吻合不等于JDK内部
唯一根因已证明，不能把这些比较算全通过或推广到所有Java版本。

默认画笔冻结40/self36、8ppm候选、SourceSpace冻结4和表示依赖8、其他旧视觉
失败及NOT_VERIFIED均保留。Windows/macOS、GUI、PDF/UA和广泛互操作仍未验。
PNG是栅格快照，不是OCR、可搜索正文、脱敏或密码学验签。

可复现的小型交付见 [样例](../samples/documents/png-background/README.md)。
