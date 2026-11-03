# 正文对象绘制顺序编辑

`OfdObjectOrderEditor.GetContainers(page)` 列出原始正文的 Layer/PageBlock ID
及其直接子项 ID；`Reorder(page, containerId, children)` 按完整列表重排同一父项
内的子项，列表从后景到前景。`Build()` 返回新包。ID、父子关系、坐标、资源、
动作、注释和所有其他包部件保持；只有选中页面 XML 的子项顺序改变。
文字的源顺序和 PDF 文字层顺序也会随之改变。这不是几何阅读顺序、OCR 或脱敏。

```sh
# 所有 SDK 调用先使用本工作区已验证环境。
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/order-published
/tmp/order-published/Ofdrw.Cli inspect-object-order samples/documents/object-order/before.ofd 1
/tmp/order-published/Ofdrw.Cli edit-object-order samples/documents/object-order/reverse.json /tmp/reordered.ofd samples/documents/object-order/before.ofd
/tmp/order-published/Ofdrw.Cli convert-pdf /tmp/reordered.ofd /tmp/reordered.pdf --embed-custom-tags --embed-attachments
```

计划字段严格为小写 `operations/page/container/order`，例如：

```json
{"operations":[{"page":1,"container":6,"order":[10,9,8,7]}]}
```

这里的数字仅说明格式；实际 ID 必须来自输入的 `inspect-object-order`。
缺项、重复项、其他父项的 ID、非法页码、未知字段和已有输出均报错，失败不覆盖输出。
API 中失败操作计入 1024 次操作上限，尝试读取或复制的输入先计入累计 128 MiB
工作限制；这不是全部 Reader I/O 或内存分配量的测量。包输入/输出最多 64 MiB，
每个列表最多 4096 子项，另外沿用结构深度、XML、资源和读取预算。

当前只支持规范 2016 命名空间、单 DocBody、无签章且无编辑限制的有界正文结构。
选择器仅沿 `Content/Layer/PageBlock`；模板、Composite 资源内容及注释外观不在选择
范围内，仍可作为未改部件保留。匿名/重复 ID、未知结构、嵌入图形内部的伪分组、
资源数据字段歧义，以及页面被其他页、模板、附件、业务 XML 或字体/图片/ICC 数据
复用的情况明确拒绝。页操作/合并遇到不透明业务 XML 仍不会猜测重绑定关系。

依据固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`CT_PageBlock.addPageBlock/getPageBlocks` 和 `CT_Layer`：直接元素的 XML 顺序就是
有序子列表。这里新增的是受限保留编辑适配器，不是上游同名编辑器或完整可变 DOM
API。MIT、实际 Apache 来源 NOTICE 和测试字体 OFL 均保持，无新增运行时依赖。

`ObjectOrderTests` 覆盖实际重叠像素/文字、嵌套与空组、重复编辑、注释/导航/附件、
旋转合并、异常、别名和预算。`tests/reference/object_order_probe.py` 用真实发布目录
生成两页中文文件，以独立 ZIP/XML、原 Java typed `getPageBlocks`、pypdf 和原生/
Cairo/Splash 核对顺序、位置、字面文字不重复、附件和页内目标。像素验收限定为
不透明重叠内部的零通道差和重叠边界外原生像素不变；不声称整页或所有渲染器等价。
实际执行日志与全新源码恢复、同提交/SDK/Linux 的 27 发布文件字节比较保存在本地
本轮恢复清单。代码或测试脚本存在本身不代表这些检查已执行。

旧 Cairo/Splash/TTF/GIF/TIFF 失败和原容差不变；签章仍为 NOT_VERIFIED。
Windows/macOS、GUI、PDF/UA 和广泛互操作未验。HTML 显示仍被管理员限制，
含该未验祖先的本地提交链不推送。完整移植未完成：固定 14 模块仍为
0 Complete / 9 Partial / 5 Pending，570 主源码映射仍为
0 Complete / 204 Partial / 366 Pending；这些不是功能完成率。
