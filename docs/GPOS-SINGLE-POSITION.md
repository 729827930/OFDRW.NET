# 显式简单整形的 GPOS 单字形定位

当前 `SfntFont.ShapeSimpleHorizontal` 已支持所选`kern`特性中的SinglePos类型1格式1/2，以及类型9扩展封装；现有PairPos类型2、GSUB liga、默认脚本/DFLT选择和lookup顺序保持。单字形位置调整现在覆盖最后一个字形和整个输入只有一个字形的情况；旧实现的pair循环会跳过它们。字体指定的X/Y placement及水平advance在设计单位计算，再按字号缩放。

无需新产品入口：已有`font-probe font.ttf "AVA" --shape`、`FixedPageBuilder.AddShapedText`及`AddOrientedShapedText`直接受益。普通未整形文字、Flow段落与Canvas FillText不隐式启用整形。文件中出现这些定位表不等于任意脚本都会自动正确排版。

按[OpenType GPOS规范](https://learn.microsoft.com/en-us/typography/opentype/spec/gpos#lookup-type-1-subtable-single-adjustment-positioning)，格式1给覆盖字形共享调整，格式2按覆盖索引选值；格式2的记录数必须与Coverage字形数一致。已匹配子表即停止当前lookup，即使ValueFormat为0也不会继续应用后续重叠子表。后续lookup仍能叠加调整。原PairPos第二ValueRecord的相邻对推进规则保持。

## 验证

- 同一组专项在修改前1通过/4失败，修改后5通过，原失败信息保存在[紧凑证据](verification/increment-225-single-position.json)，未改输入/容差让失败变绿。
- 全套1654通过；随后补充Coverage格式2、精确数量一致及真实工作预算专项再跑5通过。未因纯测试扩充重跑无变化全套；产品代码相同。
- 5份自有矩形字体，30组FontTools解析/数学控制及HarfBuzz定位一致；保留各引擎原始advance/offset，比较字形原点与总前进，不伪造相同表示。旧legacy-kern四项HarfBuzz失败仍独立保留。
- 实际发布CLI80次；中文模板表单2页、旋转复制3页、合并5页，产品与显式坐标控制共20PDF页原文，以及Native/RSVG/Cairo共30组**同后端**零差。不是跨后端视觉验收。
- 错误格式、Coverage数量、lookup flags、每字节截断、缺字、超长、设备/垂直ValueRecord拒绝；单字形失败不会追加writer文字对象。所有执行沿原SDK安全环境，未接触证书。

## 真实边界

仅现有Latin/Han简单水平整形，`kern`中无lookup flags的SinglePos/PairPos及其扩展。YPlacement可用；YAdvance、设备/VariationIndex、上下文/链式/marks/cursive、ccmp/locl/BiDi、变量字体与通用语言选择仍未支持。不是完整HarfBuzz、OpenType或固定Java字体模块等价。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-font/src/main/java/org/ofdrw/converter/font/TrueTypeFont.java#getAdvanceWidth` 及 `HorizontalMetricsTable.java` 提供名义度量；本项是规范驱动的.NET显式整形依赖扩充，不能以该Java度量API宣称整形等价。

## 复现和许可

```
# 先按AGENTS.md/handoff SETUP配置SDK，显式禁用开发证书生成
python3 tests/reference/generate_single_position_fonts.py
python3 scripts/acceptance.py --work-dir /tmp/new-acceptance
python3 scripts/acceptance_single_position.py \
 --published /tmp/new-acceptance/published --assets /tmp/new-acceptance/assets \
 --work-dir /tmp/new-gpos-check --dotnet-root /path/to/dotnet
```

生成器/矩形字形是本仓库MIT自有素材；中文页头使用LayoutFont的OFL字体，许可见[样例](../samples/documents/single-position/README.md)。产品仍仅BCL；FontTools、Pillow、pypdf、HarfBuzz、librsvg、Poppler是独立验收工具。原环境已实跑，冷启动EROFS、Actions访问拒绝、HTML管理员限制、Windows/macOS、GUI、PDF/UA及广泛互操作未验状态保持。独立工具核验与主会话审查不冒称第二个AI审核。
