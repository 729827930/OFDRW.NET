# 精确作用域的共享图片替换

`OfdImageReplacementEditor` 对单份无签名、无限制权限的规范OFD文档，显式替换已有 `MultiMedia Type="Image"` 声明。适合更换多页表单共用标识或扫描底图。选择键是**资源XML部件路径＋ID**，而非全包某个数字ID；`GetDeclarations()` 包括文档、页面和模板的原始声明，不把被遮蔽的同ID资源合并。

```csharp
using var reader = OfdReader.Open("source.ofd");
var editor = new OfdImageReplacementEditor(reader);
var item = editor.GetDeclarations().Single(d =>
    d.ResourcePart == "Doc_0/Res.xml" && d.Id.Value == 5);
editor.Replace(item.ResourcePart, item.Id, item.DataPath,
    File.ReadAllBytes("licensed-replacement.png"));
editor.Build().Write("new.ofd");
```

路径/ID例子应替换成实际检查结果。`expectedDataPath` 是精确旧路径前提，不是文件摘要或真实性保证。替换会影响**解析到这条声明的全部引用**，包括重复页、模板或其他既有绘制内容；它不是单对象图片编辑。

输入由现有纯托管PNG/JPEG解码器完整验证，再原字节保存在新的不冲突部件路径；所选声明的MediaFile与Format更新。其他声明、页面、模板、坐标、CTM、裁剪、文字及旧载荷保留。不同像素宽高仍使用原对象几何，可能拉伸；不自动裁剪、适配、重排或调整Mask关系。共享旧载荷的另一声明保持原图，不删除旧数据，因此**不是脱敏或安全删除**。源文档ID/日期原字节保留，不伪造编辑时间。

## CLI

```
inspect-image-bindings source.ofd
replace-images plan.json new.ofd source.ofd
```

计划示例（字段区分大小写，未知和重复字段拒绝）：

```json
{"replacements":[{"resourcePart":"Doc_0/Res.xml","image":5,"expectedDataPath":"Doc_0/Res/image.png","file":"replacement.png"}],"maxInputBytes":33554432}
```

输入路径相对计划文件解析，都是调用方明确提供的本地文件；不搜索目录、访问外部资源或执行图片内容。CLI最多16项，单文件8MiB，累计最多32MiB；新输出不得存在。计划任一项拒绝不会创建输出；底层文件系统/目标流I/O故障不保证事务恢复。

## 安全与真实支持范围

- 默认最多32个成功替换、128次操作、16次解码尝试。失败操作/解码照样消耗相应额度；重复替换同一声明拒绝，需Build后重新打开继续。
- 单图8MiB、4Mi像素；JPEG沿现有解码子集，系数缓存32MiB、每次32Mi工作上限；PNG沿现有解码和分配上限。累计输入/复制工作256MiB，包64MiB/10000部件；均可显式调低。工作量不是CPU时间或解压内存的精确测量。
- 先限额、解码、快照和精确输出总量检查，再提交内存变更。坏图片、路径前提不符、资源角色别名、重复字段、未知所选声明属性/子元素、非Image拒绝，已有成功变更不丢失。
- 独立新载荷名称也避开其他声明中尚不存在的载荷路径，避免意外修复另一个缺失引用。不原地覆盖旧共享字节。
- 只修改已有受支持资源声明。GIF/BMP/TIFF替换入口、任意ICC/CMYK/JBIG2、动画/视频、任意厂商扩展、多文档、签章保持与密码学验签均不属于本项。PNG/JPEG具体拒绝范围沿解码器，不扩大为任意图片安全认证。
- Build重开核对改动声明和新载荷摘要；它不是完整文档有效性或全部外观验证，其他未改内容仍可能被转换器拒绝。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/src/main/java/org/ofdrw/core/basicStructure/res/CT_MultiMedia.java` 定义ID、Type、Format、MediaFile，`ofdrw-core/src/main/java/org/ofdrw/core/image/CT_Image.java` 通过ResourceID引用。此为这些已有资源语义的显式.NET编辑适配，非宣称上游有同名完整替换工具或模块等价。

## 验证及复现

[中文多页样例](../samples/documents/image-replacement/README.md)、[本轮紧凑证据](verification/increment-231-image-replacement.json)。专项覆盖共享旧路径隔离、局部资源ID遮蔽、模板/重复页、PNG透明与JPEG、调用方数组快照、坏尾部及未知格式、签名与角色别名拒绝、失败操作/解码预算、输出容量和编辑合并。独立Python直接从原XML构造参考，Pillow核对4个原始RGBA像素并生成JPEG，pypdf核对中文和原始JPEG流，Native/RSVG/Cairo各自同后端零差；不能把同后端通过当跨后端一致。

```sh
# 先遵守AGENTS.md/SETUP的SDK环境和禁证书生成要求
OFDRW_TEST_ASSET_DIR=/tmp/new-image-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/new-image-tests.xml --class ImageReplacementTests
python3 scripts/acceptance.py --work-dir /tmp/new-image-acceptance
python3 scripts/acceptance_image_replacement.py --published /tmp/new-image-acceptance/published --assets /tmp/new-image-acceptance/assets --work-dir /tmp/new-image-control --dotnet-root /path/to/dotnet
```

独立工具核验与主会话源代码/预算审查，不冒称另一位AI审查。产品仍仅BCL。旧视觉失败、NOT_VERIFIED、冷启动EROFS、HTML策略限制、Actions未知及平台/GUI/PDFUA/广泛互操作未验保持。
