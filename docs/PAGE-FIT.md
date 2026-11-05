# 页面等比适配纸张

`OfdEditor.FitPage(page, targetBox)` 把当前 PhysicalBox 等比缩放并居中到目标纸张，供不同大小的表单、票据和扫描页统一纸幅。目标单位为毫米；不会重新排版文字、拉伸比例或改变图片原始像素。页码从1开始。

```csharp
using var source = OfdReader.Open("source.ofd");
new OfdEditor(source, modificationDate: new(2026, 11, 5))
    .FitPage(1, new(0, 0, 210, 297))
    .Write("a4.ofd");
```

CLI：`Ofdrw.Cli edit-ofd plan.json new.ofd source.ofd`。例如：

```json
{"modificationDate":"2026-11-05","operations":[
  {"action":"fit-page","page":1,"box":[0,0,210,297]},
  {"action":"fit-page","page":2,"box":[0,0,210,297]}
]}
```

已有对象、模板、PageBlock、受支持Composite、文字和图片的坐标及CTM一起变换；线宽和图片与内容同尺度。ApplicationBox/ContentBox/BleedBox变换到新坐标，PhysicalBox采用目标纸张。先裁剪再适配会保留原裁剪视口，不能因新增白边重新暴露裁掉的绘制内容。源字节和资源仍保留，**不是脱敏**。旋转、对象变换、叠加、复制及合并可组合，仍遵守各自的限制。

已有受支持书签/目录/默认边界CLICK链接的源矩形和目标坐标同步映射；XYZ数字Zoom原值保留，不保证相同屏幕阅读倍率。FitH/FitV/FitR按已有坐标映射规则处理，移除/裁掉目标仍拒绝，不自动丢导航。

边界：

- 页框各维 `.01..5000 mm`，有限坐标；单次比例 `.001..1000`，累积矩阵与最多128源视口受限。编辑操作和工作预算保持；验证失败不消耗操作额度。
- 228已补齐[受支持注释的等比缩放](ANNOTATION-PAGE-FIT.md)，带精确路径/线宽/范围限制；显式Region链接的非平移源变换仍拒绝。未知/签名/受限内容维持原拒绝，不生成假签名有效性。
- 未支持任意表单重排、任意复杂注释缩放、交互执行、OCR或打印驱动行为。PDF对超出PhysicalBox的ContentBox/BleedBox原拒绝保持；不能把OFD保持页框视为PDF接受全部印刷语义。
- 226原探针未指定已有OmitNavigation，默认拒绝文档导航；其独立SVG图像比较使用显式无导航的同正文样例，PDF和原生检查使用带导航文档。227另新增[对象链接显式省略](SVG-OBJECT-LINK-OMISSION.md)，不改写226原结果。未绕过受限HTML浏览器。

## 实际核验

[紧凑证据](verification/increment-226-page-fit.json)，[中文两页样例](../samples/documents/page-fit/README.md)。

- 初轮完整套件1660项通过；增加PageBlock/Composite和可选页框案例，修正其既有PDF拒绝预期，并补上对象累积矩阵守卫后，最终全套1661/1661通过（78.905261秒），其中7项本轮专项。
- 23项常规发布检查、36次实际CLI调用、20页PDF尺寸/文字/导航/原始图片流及编辑合并通过。独立格式工具为pypdf，不仅本项目读写往返。
- 12项同后端源页面+白边控制中11项零差；裁剪适配的**RSVG仍145通道/max2，独立脚本exit1**。原输入、差值和门槛均保留。
- 不含OFD/本项目代码的直接图片和嵌套矩阵SVG，均复现完全相同的145个带符号通道差值。证据限于librsvg2.60.0/Cairo1.18.4；不是对所有后端/版本的证明，也不是把原失败重判通过。原生与PDF/Cairo对应裁剪控制为零差。
- 主会话源码审查加独立工具验证；没有声称第二位AI审查。旧视觉失败、冷启动EROFS、CI未知和跨平台等未验均继承。

复现（先按[SETUP](handoff/SETUP.md)配置环境，原工作区用env42；必须禁证书生成）：

```sh
OFDRW_TEST_ASSET_DIR=/tmp/page-fit-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/page-fit-tests.xml --class PageFitTests
python3 scripts/acceptance.py --work-dir /tmp/page-fit-published
python3 scripts/acceptance_page_fit.py --published /tmp/page-fit-published/published --assets /tmp/page-fit-assets --work-dir /tmp/page-fit-reference --dotnet-root "$DOTNET_ROOT"
```

独立脚本要求全新work-dir及已有Pillow/pypdf/librsvg/Cairo/Poppler；它们仅验收依赖，产品仍是BCL纯.NET。不下载工具、不运行浏览器；当前参考版本严格脚本预期exit1并保存JSON。

## 上游关系

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/.../basicStructure/doc/CT_PageArea.java` 声明页框、`pageDescription/CT_GraphicUnit.java` 存储CTM、`action/actionType/actionGoto/CT_Dest.java`描述目标坐标。`ofdrw-tool/.../merge/OFDMerger.java`已有页选择/复制。此便利API为明确.NET编辑适配，**不冒称上游存在相同FitPage方法或Tool已等价**；14模块/570源码状态计数不变。
