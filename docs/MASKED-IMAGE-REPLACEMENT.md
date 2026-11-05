# 保留二值蒙版的单对象图片替换

用于更新已有裁切标志、照片等：新图片保持原对象的几何、外观和 `ImageMask` 引用，其他对象继续使用旧图片。显式启用：

```csharp
editor.ReplaceImage(page, objectId, pngOrJpegBytes,
    ImageReplacementMaskMode.PreserveBinary);
```

原三参数重载保持不变，默认 `Reject` 仍拒绝带 `ImageMask` 的对象。`PreserveBinary` 要求原对象确有蒙版，避免错误选择被静默接受。

CLI `edit-ofd plan.json output.ofd source.ofd` 的操作：

```json
{"action":"replace-image","page":1,"object":9,"file":"replacement.png","mask":"preserve-binary"}
```

用 `inspect-objects` 获得实际对象 ID。`mask` 仅接受 `reject` / `preserve-binary`，省略等同 `reject`；不下载资源，输出文件必须不存在。

## 真实范围

- 新图限已有 PNG/JPEG 子集；原蒙版限 PNG、至多8位、完全不透明的精确黑/白像素，尺寸与新图严格相同。白保留新图 RGBA，黑清空；不重采样、不接受软/彩色/半透明/16位蒙版。
- 使用原页资源作用域，页内同 ID 遮蔽正确解析。校验前检查资源类型、声明格式及载荷长度；完整解码新图和蒙版后才更新编辑状态。
- 保留蒙版原载荷和引用，不把结果烘焙为新 PNG。复制、旋转、裁剪及合并继续通过已有 composition/资源重绑定管线。只选原始直接 host 对象；模板/Composite 内部或混合来源须先物化再打开。
- `Substitution` 仍拒绝，没有隐含的主图/替代图编辑策略。不是任意 Java 编辑 API 等价，也不验证未选中对象能否正常转换。
- 原资源可能仍在包内；**不是脱敏或清除旧图保证**。签名声明和权限仍沿已有拒绝边界，`NOT_VERIFIED` 不是验签。

## 预算与失败

`EditLimits` 原构造器/属性兼容。尝试数默认16、最多32；新图和蒙版分别受 `MaxReplacementImageBytes`（默认/最大8MiB）限制。每次读蒙版的编码长度与新图共同计入 `MaxReplacementImageBytesTotal`（默认/最大32MiB），失败解码也不退还。每对图像至多4M像素、固定64Mi工作单位，三像素缓冲区在解码前计费。尺寸或内容拒绝不替换已有成功快照；流写入本身不是事务保证，CLI仍采用原子输出路径。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：`ofdrw-core/src/main/java/org/ofdrw/core/image/CT_Image.java` 明确 `ImageMask` 为与主图同尺寸的二值图。本功能将这一语义接入已有 .NET 单对象编辑，未宣称上游存在同名策略 API。

## 复现

按 [SETUP](handoff/SETUP.md) 设置 SDK；原环境须 env42、原 CLI Home、禁生成证书。产品仅使用 BCL；Pillow/pypdf/RSVG/Cairo 是独立验证工具。

```bash
OFDRW_TEST_ASSET_DIR=/tmp/masked-replace-assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/masked-replace-tests.xml --class MaskedImageReplacementTests
python3 scripts/acceptance.py --work-dir /tmp/masked-replace-acceptance
python3 scripts/acceptance_masked_image_replacement.py --published /tmp/masked-replace-acceptance/published --assets /tmp/masked-replace-acceptance/assets --work-dir /tmp/masked-replace-independent --dotnet-root /actual/dotnet/root
```

独立探针用 Python XML 新建仅选中对象的资源对照，用 Pillow 计算蒙版后的精确 RGBA，并直接检查 PDF RGB/SMask 流；同时核对中文文字、旋转/合并及同后端像素。不是跨后端全视觉通过。[中文样例](../samples/documents/masked-image-replacement/README.md)、[证据](verification/increment-238-masked-image-replacement.json)。旧失败及冷启动/HTML/Actions边界保持。
