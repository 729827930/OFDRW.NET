# 多路径批注外观

后续246已补齐透明嵌套页块中的多路径，见[最新分组范围](GROUPED-PATH-ANNOTATIONS.md)。下述244测试和限制是历史记录，原6项视觉失败未撤销。

真实手写和多笔画标记可在一个 `Type="Path"` 批注中包含多条直接 `PathObject`。固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/.../annotation/pageannot/Appearance.java` 继承 `CT_PageBlock`；`.../pageObj/layer/block/CT_PageBlock.java#getPageBlocks` 按XML顺序返回全部页块。本实现扩展既有单路径支持，但不声称完整外观容器等价。

支持2–64条既有RGB8实色矩形或 M/L/Q/B/C 路径，全部使用同一个局部零原点外观框和同一个矩形视口。保留顺序、每条路径的颜色/透明度/隐藏状态、批注元数据。贯通Reader、原生显示、显式PDF/SVG扁平化，以及整批注移动/删除、精确缩放、四向旋转、裁剪、复制和合并。每条笔画都有独立ID，导入时全部重分配。

API：`PathCollectionAnnotation.Parse`、`Paths`、`DrawingObjects`、`DrawingObjectCount`、`CommandCount`、`DefinitionIds`。旧单对象 `DrawingObject` 对集合抛出异常；`GraphicId`仅为首路径的兼容身份，不代表全部ID。`inspect-annots`返回 `AppearanceKind=PathCollection`、`PathCount`和总命令数。旧高层添加单路径API没有新增多路径构造器；可以读取实际XML或通过Core解析，不会假称支持高层自由手写编辑器。

限制：每外观2048路径命令、4096 XML节点和256Ki字符，Reader累计4096图形定义；场景/编辑预算按实际路径计费。隐藏内容同样检查。不同局部框/裁剪、混合图文、PageBlock包裹多路径、CTM、弧线、虚线、任意画笔与未知语义拒绝。不是OCR、脱敏、签章或复杂整形。裁剪并不删除隐藏源内容。

验证：本轮全套1770项通过；独立Python直接读取ZIP/XML生成正文控制，对源文件、精确适配旋转、裁剪复制、合并进行Native、RSVG及Cairo同后端严格比较：33通过、6失败，原阈值0。失败为缩放旋转第一页及合并后对应页：Native20通道/max2、RSVG24/max2、Cairo24/max2。额外已变换坐标的正文控制通过，未替代原CTM控制，根因未完全定位；不能归结为外部后端缺陷。另以数值公式核对每个控制点、线宽、透明度与资源定义，pypdf检查中文文字和页面物理尺寸。旧批注纸幅适配参考重新运行；旧参考解码、跨后端视觉及77 PDF字节失败不改。不是全库视觉或跨平台保证。

```sh
# 原受管环境：source /tmp/ofdrw-env42.sh；新环境按HANDOFF的scripts/dev-env.sh。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-multi-path-acceptance
python3 scripts/acceptance_multi_path_annotations.py \
  --published /tmp/ofdrw-multi-path-acceptance/published \
  --assets /tmp/ofdrw-multi-path-acceptance/assets \
  --work-dir /tmp/ofdrw-multi-path-reference --dotnet-root "$DOTNET_ROOT"
```

输出目录必须不存在。产品仅.NET；独立对照需要Pillow、pypdf、RSVG与Poppler，见[环境](handoff/SETUP.md)。[中文样例](../samples/documents/multi-path-annotations/README.md) · [精确验证记录](verification/increment-244-multi-path-annotations.json) · [接续入口](../HANDOFF.md)。
