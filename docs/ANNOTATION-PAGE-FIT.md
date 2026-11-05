# 带注释的表单统一纸幅

`OfdEditor.FitPage` / `edit-ofd` 的 `fit-page` 现在可同步等比缩放现有受支持的注释外观：矩形填色、图片/纯文字 Watermark、实色 Path 和 Highlight，以及这些单图元的透明 PageBlock 包装。此前非单位比例一律拒绝；无需删除批注或水印再统一纸张。

```json
{"modificationDate":"2026-11-05","operations":[
  {"action":"fit-page","page":1,"box":[0,0,200,160]},
  {"action":"fit-page","page":2,"box":[0,0,200,160]},
  {"action":"rotate","page":2,"degrees":90}
]}
```

运行 `Ofdrw.Cli edit-ofd plan.json new.ofd source.ofd`。转换 PDF/SVG 仍需分别显式 `--flatten-annotations`，OFD 编辑本身保留独立注释和元数据，不把注释静默压平。

## 实际范围

- Appearance Boundary、既有矩形 viewport 与页面裁剪一起变换。图片原始编码不重采样，CTM 映射到新边界；文字字号、基线和所有 DeltaX 同比例变化，四向文字方向保持。
- Path/Highlight 的 M/L/Q/B/C 控制坐标和有描边路径的线宽一起缩放，颜色与原始两层 Alpha、MiterLimit、Cap/Join 不因缩放改写。透明分组及新的定义 ID 保持有效。
- 支持与90/180/270°旋转、裁剪、复制及合并组合；不因新纸白边重新显示此前裁掉内容。源输入不变，不是脱敏，也不保证OCR、可见字形提取或交互行为。
- 比例限 `.001..1000`，保持现有累计矩阵、帧/字号/线宽/节点/操作预算。Path/Highlight 要求边界、坐标和描边缩放结果可精确表示为 binary64；不能表示时整个操作拒绝，不采用舍入几何兜底。比如有曲线批注的1.3倍适配可能拒绝，不能声称任意纸幅都接受。
- NoZoom/NoRotate、未知类型/外观、非等比或剪切、混合复杂外观及既有显式链接Region的非平移限制不变。可打印静态外观范围不等于真实电子签章，`NOT_VERIFIED`不是验签。

## 验证和复现

[中文样例](../samples/documents/annotation-fit/README.md)由[测试生成器](../tests/Ofdrw.Tests/AnnotationFitTests.cs)生成；正文对照把相同外观明确作为页面对象绘制。独立验收使用原始XML核对边界、字号/基线/步进、线宽、颜色/Alpha和分组数量，pypdf核对文字和页框，Native/RSVG/Cairo分别做同后端零容差对照。


[紧凑实测证据](verification/increment-228-annotation-fit.json)：最终1674全套、6专项、23发布检查通过。独立62CLI、22PDF页、10份注释原始几何检查和33同后端零差通过。初轮12项零差失败完整保留：仅消除非单位变换后、完全覆盖Boundary的冗余裁剪，最终原输入与零容差不变，较小裁剪仍有效。主会话审查及独立工具核验，不声称另一位AI审查。

先按[SETUP](handoff/SETUP.md)配置环境和禁证书生成；原工作区仍用env42及已有CLI Home：

```sh
OFDRW_TEST_ASSET_DIR=/tmp/annotation-fit-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/annotation-fit-tests.xml --class AnnotationFitTests
python3 scripts/acceptance.py --work-dir /tmp/annotation-fit-publish
python3 scripts/acceptance_annotation_fit.py --published /tmp/annotation-fit-publish/published --assets /tmp/annotation-fit-assets --work-dir /tmp/annotation-fit-reference --dotnet-root "$DOTNET_ROOT"
```

参考工具仅验收依赖，产品仍纯.NET。独立脚本遇零差失败保留JSON并退出1；不能以功能通过替代视觉判定。旧裁剪SVG145/max2、其他视觉失败、冷启动EROFS、HTML管理员限制、远端CI未知、Windows/macOS/GUI/PDFUA和广泛互操作未验保持。

## 上游依据

固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的 `ofdrw-core/src/main/java/org/ofdrw/core/annotation/pageannot/Appearance.java` 用Boundary和页面块描述静态外观；`Annot.java`声明NoZoom/NoRotate，默认false。本实现只扩展已解析的外观模型，继续拒绝未处理标志；不宣称上游有同名FitPage API或完整Java注释模块已等价。
