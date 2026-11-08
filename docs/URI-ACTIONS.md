# CLICK URI 外部对象链接

## 上游与规范依据

- OFD 页面对象（`TextObject`/`PathObject`/`ImageObject`）可带 `Actions`，其中 `Action Event="CLICK"` 可包含 `Goto` 或 `URI`（`URI` 必选属性、`Base` 可选属性）；本移植的既有内部链接子集见 `src/Ofdrw.Core/ObjectLinks.cs`。
- 固定上游 `ofdrw/ofdrw@cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core` 动作模型（`Actions`/`CT_Action`/`actionType/URI`）仅作为结构参考；本轮的读取/PDF 输出是本仓库的有界 .NET 适配，不声称与 Java 转换器或 AWT/PDF 后端等价。
- 不执行、不解析、不联网：URI 只做字符串级校验与输出。

## 支持范围

- 直接宿主 `TextObject`/`PathObject`/`ImageObject` 上**一个** `Actions`，其中**一个** `Action Event="CLICK"`，且唯一动作是 `Goto` 或 `URI`；`Region` 至多一个（复用现有对象局部矩形语义）。
- `URI`/`Base`：1..4096 个可打印 ASCII 字符，无首尾空白；允许 `http:`/`https:`/`mailto:` 或相对引用；`Base` 若存在必须是绝对 `http:`/`https:`；拒绝 `javascript:`/`data:`/`file:` 等未知 scheme、`//` 协议相对引用、控制字符与非 ASCII。
- 页面模型不再因这类动作整体抛错；新增只读 API：
  - `OfdPage.ExternalLinks`
  - `OfdReader.GetPageExternalLinks(page, documentIndex)`（返回 `ResolvedExternalObjectLink`：`Boundary`/`Uri`/`Base`/来源 page/template 实例/`HasExplicitRegion`）
  - `OfdReader.ExternalObjectLinkUsage` 与 `ValidateAllLinks` 覆盖
- PDF：`convert-pdf`/`PdfExporter` 自动为外部链接输出 `/Subtype /Link` + `/A << /S /URI /URI (...) /Base (...) >>` 注释；无 `/Dest`。内部 Goto 链接输出保持不变。
- 编辑/合并：模板首层实例、页面旋转/复制/裁剪、`OfdMerger` 合并保留可表示的 URI 链接；`OfdLinkEditor`（内部 Goto 编辑器）遇到外部 URI 宿主明确拒绝，不静默改写。
- SVG：仍不导出交互链接。`export-svg` 无显式 `--omit-object-links` 时拒绝；显式省略时输出静态外观，不生成 `<a>` 锚点，省略计数沿用既有链路。

## 明确拒绝

自动事件（`Event` 非 `CLICK`）、多动作、`Goto`+`URI` 混合、`GotoA`/`Sound`/`Movie`/页面 `PO`/`DO`、未知动作元素、Actions 不在直接宿主上、隐藏宿主、重复 Actions/重复链接对象 ID、`Region` 越出宿主或不可表示、URI/Base 超长或不合法、模板嵌套引用等。

## 未验证

未实际执行点击/浏览器或 PDF 阅读器跳转，未验证 GUI 命中、跨应用 URI 策略、百分号/IDN 规范化、重定向、签名/权限交互；输出仍不改变 `NOT_VERIFIED` 的交互与密码学边界。SVG/HTML 交互链接仍不支持。

## 证据

- `tests/Ofdrw.Tests/UriActionTests.cs`（7 专项）
- `samples/documents/uri-actions/`
- `scripts/acceptance_uri_actions.py`
- `docs/verification/increment-256-uri-actions.json`
