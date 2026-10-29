# 多色段 Direct 画笔实际样例

`raw-control.pdf` 为独立手写的八页分段函数诊断：80个PDF后端色心中78个与产品相同，另外两个Cairo轴向点不同；它不是产品回退，也未证明所有后端差异的原因。

这些文件由本项目自行生成，不含个人数据。`source.ofd` / `source.pdf` 两页，含中文、四种 Extend、四个非等距色段、同端点但不同中间色、嵌套矢量/模板、剪切变换和带孔裁剪；`simple` 不含字体。`edited` 三页展示复制、90度旋转与裁剪；`object-edited` 保留页数并移动、调节一个对象的透明度。裁剪、删除页面或引用均不是脱敏。

仅支持内联 Path 的 Direct、2–16 个不透明 RGB8 色段；3+色段必须显式递增位置、端点0/1。中间位置缺省分配、重复/反射、变动色段Alpha、ICC、多叶注释外观、组透明度和通用签章未实现。运行时不需要 Java。

500 项套件、23 项干净发布目录检查通过；新85次CLI/外部调用达到预期退出。40个原生色心全部匹配60位Decimal的64子样本参考，但全部120项色心比较有24项PDF后端失败：轴向Splash12（最大9）、径向Cairo8（最大18）/Splash4（最大19），原容差0保持，见 `pixel-checks.json`。整体为 **passed:false**，不是全视觉通过。旧39径向9/48及历史失败仍保留；Windows/macOS、真实OFDGUI点击和PDF/UA未验。

从仓库根目录，在安装 .NET10 SDK 的系统执行：

```sh
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw40-published
mkdir /tmp/ofdrw40-demo
cd /tmp/ofdrw40-demo
```

将 `REPO` 设置为仓库绝对路径（下例使用本地现有目录），以下输出必须不存在：

```sh
REPO=/workspace/OFDRW.NET
APP=/tmp/ofdrw40-published/Ofdrw.Cli
FONT="$REPO/tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf"
"$APP" create-multistop-sample source.ofd "$FONT"
"$APP" convert-pdf source.ofd source.pdf --flatten-annotations --embed-attachments
"$APP" create-multistop-sample simple.ofd
"$APP" convert-pdf simple.ofd simple.pdf --flatten-annotations --embed-attachments
"$APP" edit-ofd "$REPO/samples/documents/multistop/page-plan.json" edited.ofd source.ofd
"$APP" convert-pdf edited.ofd edited.pdf --flatten-annotations --embed-attachments
"$APP" edit-ofd "$REPO/samples/documents/multistop/object-plan.json" object-edited.ofd source.ofd
"$APP" convert-pdf object-edited.ofd object-edited.pdf --flatten-annotations --embed-attachments
"$APP" render source.ofd 1 400 320 preview.png
"$APP" inspect-paints source.ofd
```

独立 pypdf 核对产品实际 ShadingType2/3、FunctionType3 Bounds/Encode/相邻Type2，文字仅提取一次“中文测试”、基线36/50mm。Java getter核对6组结构/default，PDFBox只独立构造FunctionType3并计算7个精确二进制中点；没有把它说成读取产品PDF或完整OFD参考。产品native/PDF保留矢量画笔与文字，没有使用整页位图替代绘制。

项目源码/自生成文档保留根 MIT（Copyright2020Quan guanyu）；嵌入的自有测试子集字体受 [OFL及来源说明](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json) 约束，相关OFL/COPYRIGHT随仓库保留。没有新第三方运行时依赖。样例范围和完整未实现项见 [增量40](../../../docs/INCREMENT-40.md)；旧样例链接及载荷保留。
