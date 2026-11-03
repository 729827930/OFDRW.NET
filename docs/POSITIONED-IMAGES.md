# 当前页固定位置图片

`FlowDocument.AddPositionedImage(FlowImageAsset asset, Box content, byte alpha=255)`
把显式传入、已经有界解码并快照的 PNG/JPEG 放入新生成文档的当前页面。
适合表单标志、照片等固定图片区域；不是已有文档识别、签章或脱敏功能。

```csharp
var flow = new FlowDocument(new FlowPage(120, 90, 10, 10, 10, 10));
var image = new FlowImageAsset(File.ReadAllBytes("caller-owned.png"));
flow.AddPositionedImage(image, new Box(60, 20, 40, 10));
flow.Write("new.ofd");
```

宽、高是独立指定的毫米值，允许非等比拉伸。这对应固定上游
`Img(double width, double height, Path)`、`Div.Position.Absolute` 与
`ImgRender` 的内容矩形和 `[width 0 0 height 0 0]` 单位图片 CTM。
矩形 X/Y 相对物理页左上角；CTM 不再叠加它们。整个矩形必须在物理页内，
可以位于页边距；宽、高至少 .001 mm。沿用定位段落的精确 wire 数值域和
固定比例整数边界比较，不能把极小偏移舍去后假装放得下。

没有图片适配/裁剪/旋转、padding、边框或浮动环绕。没有自动自然尺寸。
尚无页面或显式分页待处理时才创建页面；正文恰好排满仍在当前页放置。
不推进正文 y；按调用顺序绘制，可能覆盖先前内容，随后内容也可覆盖图片。
页眉页脚仍在打开页面时先绘制。源 PNG alpha 与单独的对象 alpha 相乘；
本 API 只接受明确的整数 0..255，不复刻上游任意 double opacity 输入。

只有此新定位入口限制为 PNG/JPEG。`FlowImageAsset` 既有其他格式及表格/正文
图片能力没有删除，但不能把 BMP/GIF/TIFF 等 asset 用于新定位入口。
同一个不可变 asset 可与表格图片共享资源；每次摆放仍计入输入与输出数量、
像素和二进制预算，资源去重不免除绘制成本。一次 Add 验证失败不提交计数；
Build 中已经发生的工作仍计费，失败构建不输出半个文档。

`FlowResult.PositionedImages` 是独立可选 trace：页号（1-based）、块流索引
（0-based，含显式分页）、内容矩形、源像素宽高与对象 alpha。原三参数构造/
解构不变；没有定位图片时属性为 null，序列化省略。

`layout-rich` 的既有 `paragraphs` 有序流现在也接受独占图片块：

```json
{"image":{"file":"caller-owned.png","position":{"x":60,"y":20,"width":40,"height":10},"alpha":255}}
```

四个 position 字段与 file 必需。图片块不能同时提供文字 style/spans/box/position，
不会静默丢弃内容。pageBreakBefore/pageBreakAfter 可照常使用。文字块仍必须有
style 和 spans；无图片输入的 CLI 输出形状与以前相同。图片路径相对执行目录，
只读显式给出的文件，不扫描目录或下载资源；每文件至多 32 MiB，独立 asset
cache 至多 256 项/64 MiB，另受 Flow 总预算约束。首次读取后使用不可变快照。
JSON 仍有 1 MiB、深度、重复/未知字段拒绝。纯图片输入可不传字体；有文字时
仍须显式提供所引用字体，没有系统字体回退。失败或目标已存在时不留下新 OFD。

[中文两页表单与重现命令](../samples/documents/positioned-images/README.md)。
原编码字节、RGBA/SMask、JPEG 原始 DCT 流、独立页面几何/透明度、Java 原 renderer
控制及真正 CLI/native/PDF/旋转/复制/合并分别验收。没有声称完整 Img/Div/Java API、
所有图片格式、跨平台或整页视觉等价。旧视觉失败与134全页8ppm采样 false 继续保留；
签名仍为 NOT_VERIFIED，Windows/macOS、GUI、PDF/UA 和广泛互操作仍未验证。
