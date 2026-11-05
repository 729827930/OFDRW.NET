# 圆端帽、圆连接的四向采样选项

**默认的6项严格视觉失败仍在，不是默认渲染已全部修复。** 244原输入、编辑操作、2ppm及零差门槛没有改变。新增显式原生四象限采样模式：`PageRasterOptions.QuadrantRoundStrokes=true`；CLI `render ... --round-strokes quadrants`。默认false/`legacy`保留既有输出。只影响原生路径、文字轮廓及裁剪的圆形细分，不修改PDF/SVG或PNG/JPEG批量导出默认值。本轮新模式独立视觉验收集中于路径批注；文字描边和裁剪的新模式尚未做独立视觉对照。

## 原生根因与兼容选择

`StrokeGeometry.Circle`原先按0.15像素细分界算出任意边数。此输入为14边，旋转90度相当于3.5个顶点间隔，原坐标+CTM与已变换坐标的多边形采样相位不同。新模式只向上取到4的倍数（此例16），使四象限细分一致。不减小细分精度，不改变16384段、工作量及点数限制。原输入90/180/270度针对性回归及13组独立原生对照零差。任意角度、所有浮点输入和跨后端不作保证。

直接更改默认细分曾使一份137冻结画笔逐字节参考失败；失败记录、原图和原断言全部保留。因此采用显式选项，未用新图替换旧预期。默认39项严格比较依旧33通过/6失败；新模式单独13项原生比较通过，不替代默认判定。

单改细分曾触发既有4MiB精确扫描预算，未提高上限。`ExactStrokeScan`改为第一遍求公分母，第二遍仅保留一个有理数轮廓缓冲；两遍运算、清空缓冲、源几何和累计边表均计费，精度/内存限制不变。全部源轮廓仍存在，不是全程恒定内存或无限复杂路径保证。新模式增加顶点，其他复杂输入仍可能触发既有工作/段数上限。

## 外部严格失败

默认原生在编辑及合并页仍各20通道/max2；RSVG和Cairo仍各24/max2。独立最小SVG不经过OFD或产品转换，在本机librsvg2.60.0/Cairo1.18.4复现圆端帽/连接CTM与已变换坐标差异：4个圆笔样本严格失败，2个平端帽/斜接控制零差。支持本组合存在外部圆笔表示敏感性的限定结论，未审查该后端源码，不证明全部原因、所有版本或全面排除产品缺陷。

```sh
# SDK按HANDOFF配置；原环境env42、既有CLI Home，禁开发证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-phase-acceptance
python3 scripts/acceptance_round_strokes.py \
 --published /tmp/ofdrw-phase-acceptance/published \
 --assets samples/documents --work-dir /tmp/ofdrw-phase-reference --dotnet-root "$DOTNET_ROOT"
# 新模式检查通过；内部原始严格探针仍退出1，并完整记录在result.json。
python3 scripts/diagnose_round_stroke_phase.py --work-dir /tmp/ofdrw-phase-svg
# 最小SVG严格比较退出1，保留全部结果。
Ofdrw.Cli render samples/documents/multi-path-annotations/edited.ofd 1 320 400 new.png --round-strokes quadrants
```

[原始中文样例](../samples/documents/multi-path-annotations/README.md) · [本轮证据](verification/increment-245-round-stroke-phase.json) · [244冻结记录](verification/increment-244-multi-path-annotations.json)。未新增通用批注或密码学能力；旧PDF字节差异、NOT_VERIFIED、冷启动/HTML/CI/平台未验范围继续保持。
