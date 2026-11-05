# 透明页块中的多笔画批注

一个手写或标记批注的多条笔画现在可以放在嵌套 `PageBlock` 中。固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/.../annotation/pageannot/Appearance.java` 继承 `CT_PageBlock`；`.../pageObj/layer/block/CT_PageBlock.java#getPageBlocks` 按 XML 顺序返回可嵌套的页块。本轮补齐这一组织方式，不宣称完整 Java 外观容器等价。

支持 `Type="Path"` 的2–64条既有实色路径，1–64个仅带ID的透明页块、最多8层；允许分支、直接兄弟路径和空页块。仍要求所有路径使用相同局部框与视口，沿用 RGB8、M/L/Q/B/C、2048命令、4096 XML节点及256Ki字符上限。深度优先绘制顺序、逐笔透明度/隐藏状态、全部页块与路径ID、批注元数据均保留；隐藏内容照常检查。混合图文、多文字/多图片、Composite、页块变换/样式/透明度及未知语义仍拒绝。

`GroupedAnnotation.Primitive` 可为 `PathCollectionAnnotation`；使用 `DrawingObjects`/`DrawingObjectCount` 获取全部笔画，`DefinitionIds` 包含批注、全部笔画和页块。集合的旧单对象 `DrawingObject` 明确抛出异常，`GraphicId` 只是第一笔身份。替换内容必须保留类型、每个ID与顺序，不能静默删掉后续笔画。

Reader、原生显示、PDF/SVG显式扁平化和 CLI `inspect-annots` 已接通；批注包装/解包/移动、整页裁剪、精确缩放和四向旋转、复制合并均保留全部内容。复制合并为每条笔画和每个页块重新分配ID。旧单路径、文字和图片分组继续走原有校验。高层自由手写创建器和任意笔画修改API仍未实现；裁剪不等于删除隐藏数据或脱敏。

## 复现和判定范围

```sh
# SDK环境先按HANDOFF配置，原工作区用env42与既有Home；禁证书生成。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_ROOT="$(python3 -c 'import pathlib,shutil; print(pathlib.Path(shutil.which("dotnet")).resolve().parent)')"
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-grouped-path-acceptance
python3 scripts/acceptance_grouped_path_annotations.py \
  --published /tmp/ofdrw-grouped-path-acceptance/published \
  --assets /tmp/ofdrw-grouped-path-acceptance/assets \
  --work-dir /tmp/ofdrw-grouped-path-reference --dotnet-root "$DOTNET_ROOT"
```

独立探针直接解析 ZIP/XML，按深度优先顺序去除透明页块，保留原始笔画，作为同后端控制。检查源文件、缩放旋转、裁剪复制、合并和解包的 Native/RSVG/Cairo 原始像素；独立数值公式核对控制点、线宽、颜色与透明度，pypdf 检查中文文字、页面尺寸和资源字节。此比较只证明透明分组不改变已支持外观，**不替代244的正文CTM控制，也不消除其6项默认严格失败**。245显式四象限选项及限制保持；旧77 PDF字节、LittleCMS和其他视觉/解码失败继续保留。

本轮源审查由主执行者完成，并以独立XML、pypdf、Pillow和外部渲染器核验；没有第二个AI审查。产品仍仅.NET，外部工具仅测试用。冷启动/HTML显示/Actions读取原限制未重试，Windows/macOS、GUI、PDF/UA及广泛互操作仍未验证；`NOT_VERIFIED`不是密码学验签，14模块映射不是完成率。

[中文样例](../samples/documents/grouped-path-annotations/README.md) · [实际测试记录](verification/increment-246-grouped-path-annotations.json) · [交接入口](../HANDOFF.md)
