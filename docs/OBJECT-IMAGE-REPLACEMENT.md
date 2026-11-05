# 单个页面图片对象替换

`OfdEditor.ReplaceImage(page, objectId, imageBytes)` 只替换指定原始 host `ImageObject` 的内容。与 `OfdImageReplacementEditor` 修改共享声明不同，此接口生成独立图片声明和新载荷，其他对象、页面和模板继续使用原图。

```csharp
var editor = new OfdEditor(reader, modificationDate: new DateOnly(2026, 11, 5));
editor.ReplaceImage(1, objectId, pngOrJpegBytes);
editor.RotatePage(1, 90);
editor.Write("new.ofd");
```

先用 `inspect-objects input.ofd 1` 查询原始 host 对象 ID，再通过 `edit-ofd`：

```json
{
  "modificationDate": "2026-11-05",
  "operations": [
    { "action": "replace-image", "page": 1, "object": 9, "file": "replacement.png" }
  ]
}
```

`file` 相对计划文件所在目录解析，也接受调用者明确提供的绝对本地路径；不下载或发现资源。使用 `edit-ofd plan.json new.ofd input.ofd`，不覆盖已有输出。

- 输入限定现有 PNG/JPEG 解码子集，完整解码后快照字节。保持原 Boundary、CTM、裁剪、透明度/可见性及已有链接；新图按原几何映射，**不自动保持新图宽高比**。
- PNG 自带透明度支持；默认显式 `ImageMask` 拒绝。现可用四参数重载明确保留同尺寸二值蒙版，见 [蒙版替换](MASKED-IMAGE-REPLACEMENT.md)。Substitution 仍拒绝，不猜测替代策略。
- 选择使用原始页 host ID，包括既有支持的 host 层结构；不直接选模板/Composite 内部，也不猜测叠加后的混合来源。需要时先 Build、重新打开并检查。
- 编辑快照可复制、旋转、裁剪、叠加、移页；复制后再改一份不修改另一份。删除对象会移除其待应用替换。原资源可能保留，**不是脱敏或删除旧图保证**。
- 沿现有 unsigned/权限/导航准入；不能保持密码学签名有效性，不是任意格式安全认证。
- 新 EditLimits init 属性保留原构造器签名：单图默认8MiB/4M像素、最多16次尝试（可设1..32）、累计尝试输入32MiB。失败选择消费图片尝试数，失败解码消费输入预算，已有成功快照不变。普通编辑操作/节点/资源/部件/二进制输出预算继续适用。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/.../image/CT_Image.java` 定义 ResourceID、Substitution 和 ImageMask，其中掩码要求同尺寸二值图；`.../basicStructure/res/CT_MultiMedia.java` 定义资源/载荷。本接口是这些语义与 .NET 编辑流水线的显式整合，不声称上游完整 tool/graphics 等价。

## 验证与接续

按 [SETUP](handoff/SETUP.md) 设置已有 SDK 环境；原环境必须 source `/tmp/ofdrw-env42.sh`、原 CLI Home、`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`。新机器的便携入口和冷启动未验限制见交接。

```bash
OFDRW_TEST_ASSET_DIR=/tmp/my-object-image/assets dotnet run --project tests/Ofdrw.Tests -c Release -- /tmp/my-object-image/tests.xml --class ObjectImageTests
python3 scripts/acceptance.py --work-dir /tmp/my-object-image-acceptance
python3 scripts/acceptance_object_image.py --published /tmp/my-object-image-acceptance/published --assets /tmp/my-object-image-acceptance/assets --work-dir /tmp/my-object-image-independent --dotnet-root /actual/dotnet/root
```

输出目录须全新。独立工具 Pillow、pypdf、RSVG helper、pdftocairo 只用于验证，不是纯.NET产品依赖。探针在原始 XML 中独立复制资源、重绑单个对象，再检查同后端像素；另用 Pillow JPEG 核对 PDF 原始 DCT 流。不是跨后端全视觉保证。

[中文样例](../samples/documents/object-image/README.md)、[紧凑证据](verification/increment-233-object-image.json)保留真实失败/修正。旧视觉失败、NOT_VERIFIED、冷启动/HTML/Actions/平台边界保持。
