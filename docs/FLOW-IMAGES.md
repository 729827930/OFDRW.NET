# 显式尺寸的流式图片块

`FlowDocument.AddImageBlock(asset, width, height, alignment, after)` 在正文中加入
独占一行、不可拆分的图片。宽高分别为毫米，可有意改变原图比例；水平对齐
为现有 `FlowAlignment.Left/Center/Right`。图像推进正文位置，剩余高度不足时
整块移到下一页，支持已有手动分页、页眉页脚、后续段落和表格。

```csharp
var image = new FlowImageAsset(File.ReadAllBytes("caller-owned.png"));
var flow = new FlowDocument(new(120, 90, 10, 10, 10, 10));
flow.AddImageBlock(image, 40, 15, FlowAlignment.Center, after: 2);
flow.AddImageBlock(image, 30, 20, FlowAlignment.Right, after: 0);
flow.Build().Package.Write("new.ofd");
```

新入口不改变原 `AddImage(bytes, width, after)` 的自动等比缩小行为，也不改变
`AddPositionedImage` 的绝对位置和不推进正文语义。`FlowResult` 原构造/解构
保持，新增可空只读 `ImageBlocks` 轨迹，记录生成页、块序号、实际框、源像素
尺寸和对齐；旧结果/CLI JSON 不出现这个新字段。

`FlowImageAsset` 实际解码并快照指定字节，沿用现有有界 PNG/JPEG/BMP/GIF/TIFF
子集和明确拒绝，不增加任何格式能力。共享同一 asset 可跨图片块、定位图片
和表格图片复用资源ID。多个不同 asset 不按内容自动去重。

## 上游依据与范围

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：

- `ofdrw-layout/.../element/Img.java` 的显式宽高构造器不推算比例。
- `element/AFloat.java` 定义 left、right、center；`Segment.java` 获取段高度和占位。
- `engine/StreamingLayoutAnalyzer.java` 的单元素段在剩余正文框内左/中/右定位，
  不可拆分且可容纳的段整体换页；本轮实际编译原类核对四张图片的两页坐标。

这是单列、独占行子集，`after` 是生成器的块后间距，抵达正文下边界即耗尽，
不携带到下页；不是完整 Div 边距折叠、相对定位、多图并排、两侧文字环绕、
浮动 Clear 状态或全部 Java Img/Segment API 等价。上游超高不可拆段存在静默
舍弃分支，本实现明确拒绝，不能把这种差异说成完整行为一致。

宽高必须有限 0.001..5000mm，after 为 0..5000mm，且保留可表示的十进制
输出坐标。宽高必须在新页正文内；不会静默缩小、截断、裁剪或转到页边距。
居中半差及实际框用精确十进制边界检查，不能精确序列化则拒绝。
内部像素 alpha 原样保留；新图片块没有独立对象透明度选项。

源块数、图片数、二进制、累计解码像素、实际输出图片/像素、页数和布局工作
共用原预算，不因共享资源绕过每次放置计费。参数/源准入失败不提交块和计数。
Build 在内存构建，失败不生成部分目标文件；最终调用方流 I/O 出错仍可能部分
写入，不提供事务流保证或全程恒定内存。

## CLI 与样例

沿用 `layout-rich`，图片的 `flow` 与原 `position` 必须恰选一种：

```json
{"paragraphs":[{"image":{"file":"caller-owned.png",
  "flow":{"width":40,"height":15,"alignment":1,"after":2}}}]}
```

alignment 数字0/1/2分别左/中/右。图片排斥同块 text style/spans/box/position；
`flow` 下额外对象 alpha 非255明确拒绝。纯图片文档不需要字体；文字仍要显式
可用字体，不扫描系统、不替代缺字。只读调用方指定路径，不执行图片或外链。

[两页中文可复现样例](../samples/documents/flow-images/README.md)。验收包括
原 Java 四框、独立 XML/ZIP/原载荷、pypdf 的 JPEG 原流和 RGBA/soft mask、
原生/Cairo/Splash 3×3 色心、失败无输出、编辑旋转/重复和合并。局部色心通过
不等于整页视觉通过。既有默认旋转、8ppm、Java alpha 等原失败不改参考和阈值，
Windows/macOS、真实GUI、PDF/UA、复杂整形和广泛互操作仍未完成；签名保持
NOT_VERIFIED。本轮不推送或部署。
