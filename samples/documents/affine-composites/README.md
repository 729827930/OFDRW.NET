# 一般仿射可复用矢量样例

由本项目自行生成，不含个人数据。`source.ofd` / `source.pdf` 两页，含真实中文、PNG、三层共享Composite、模板、剪切、非直角旋转和斜向反射；颜色/线型逐字段继承，Boundary、资源名义视口和逐层裁剪保留。`simple` 无字体。`edited` 三页展示复制、90度旋转和裁剪；`object-edited` 对原host Composite进行一般世界坐标旋转，保留原Boundary四边形，没有放大为新的可见包围框。删除/裁剪/隐藏不是脱敏。

支持有界非奇异CTM和既有Path/Text/Image资源，深度仍最多8。wrapper Alpha仍必须255；仅TransformObject允许选原host Composite，资源子对象、模板选择、Composite外观/文字编辑及签名输入仍拒绝。复杂脚本、完整ICC/签章和组透明度尚未实现。

507项套件和23项干净发布检查通过。新75次调用达到预期退出；源两页在native/Cairo/Splash与独立Fraction参考全buffer逐字节一致，文字与图片坐标独立核验。对象旋转的native也完全一致，但PDF一处公共裁剪顶点保持失败：Cairo1像素/3通道最大4、Splash2像素/5通道最大5，原容差1未变，见`pixel-checks.json`。相对精确64子样本的边缘误差更大，不能用产品与参考差较小来称视觉通过。整体 **passed:false**；Win/mac、真实OFDGUI、PDF/UA未验。

第40轮复杂渐变1824/5632失败/max25保留。`raw-control.pdf` 是独立17页原始PDF诊断，不含OFD/font/clip/SMask/group：880个内部Splash像素与产品一致，opaque仍有最大63误差，支持着色采样敏感性；Cairo仍有83处不同点，未断言一个统一后端原因。它不是运行时回退或完整互操作证明。

从仓库根安装.NET10 SDK后发布：

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw41-published
mkdir /tmp/ofdrw41-demo
cd /tmp/ofdrw41-demo
```

设置仓库绝对路径；下列目标必须不存在（Linux已验）：

```sh
REPO=/workspace/OFDRW.NET
APP=/tmp/ofdrw41-published/Ofdrw.Cli
FONT="$REPO/tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"
"$APP" create-affine-composite source.ofd "$FONT"
"$APP" convert-pdf source.ofd source.pdf --flatten-annotations --embed-attachments
"$APP" create-affine-composite simple.ofd
"$APP" convert-pdf simple.ofd simple.pdf --flatten-annotations --embed-attachments
"$APP" edit-ofd "$REPO/samples/documents/affine-composites/page-plan.json" edited.ofd source.ofd
"$APP" convert-pdf edited.ofd edited.pdf --flatten-annotations --embed-attachments
"$APP" edit-ofd "$REPO/samples/documents/affine-composites/object-plan.json" object-edited.ofd source.ofd
"$APP" convert-pdf object-edited.ofd object-edited.pdf --flatten-annotations --embed-attachments
"$APP" render source.ofd 1 240 200 preview.png
"$APP" inspect-composites source.ofd
```

MIT版权/许可保留在根LICENSE（Copyright2020Quan guanyu）。内嵌自有字体子集的[OFL来源与版权](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)随仓库保留；PNG和诊断图为自生成，没有新第三方运行时依赖。完整范围、真实ID修复及剩余失败见[增量41](../../../docs/INCREMENT-41.md)。
