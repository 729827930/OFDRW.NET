# 非 Goto/URI 对象动作只读容错

## 背景

OFD 页面对象 Actions 可承载多种动作类型。本移植此前只支持单个 CLICK `Goto` 与（256 起）单个 CLICK `URI`，其余动作（`GotoA`/`Sound`/`Movie`/页面 `PO`/`DO`、非 CLICK 自动事件、未知动作）会让页面加载整体失败。真实文档出现一个不支持的自动动作就被整体拒绝，代价过大。

## 本轮范围

- 页面模型**容忍并记录**结构合法的未支持动作，不再整体抛错：
  - `OfdPage.UnsupportedActions`：`OfdUnsupportedAction(ObjectId, OwnerKind, Kind, Event)`。
  - `OfdReader.GetPageUnsupportedActions(page, documentIndex)`：含页面与首层模板实例，返回 `ResolvedUnsupportedAction`（含来源路径/模板实例）。
  - `OfdReader.UnsupportedActionUsage` 与 `ValidateAllLinks` 覆盖。
- Kind：已知动作名（`GotoA`/`Sound`/`Movie`/`PO`/`DO`）、`Event:<名称>`（非 CLICK 事件）、`Unknown(<本地名>)`（OFD 命名空间未知动作元素）。
- 只读语义：**不执行、不联网、不导航、不生成 PDF 注释、不生成 SVG/HTML 交互**。这些动作在 PDF/SVG 静态输出中自然省略，页面仍可 inspect/render/convert。
- SVG 默认静态导出：页面只有未支持动作时可无 `--omit-object-links` 成功；含已支持 Goto/URI 时仍要求显式省略（原契约不变）。
- CLI `inspect-links` 输出新增 `UnsupportedActions` 数组（有界预留）。

## 明确拒绝（不可保留则失败，不静默丢弃）

- 合并/页面组合（`OfdMerger`/`OfdEditor` 构建）遇到未支持动作：明确 `NotSupportedException`，因为其执行/导航/引用重绑定语义不可保留。
- `OfdLinkEditor` 打开含未支持动作的文档：明确拒绝（不允许在被忽略动作的页面上改写链接）。
- 结构非法仍拒绝：重复/多个 Actions、Actions 不在直接宿主、隐藏宿主、Actions 子动作同一层多个、Action 缺少 Event 或属性非法、动作元素使用非 OFD 命名空间、重复宿主 ID、边界非法、超过 256 个对象动作。
- 未支持动作不参与 `GetPageLinks`/`GetPageExternalLinks`，不能冒充已支持链接。

## 未验证

未执行任何动作；GotoA/Sound/Movie/页面切换的真实语义、PDF 阅读器行为、GUI 交互、附件/媒体资源解析与权限交互均 `NOT_VERIFIED`。PDF/SVG/HTML 仍不声明交互能力。

## 证据

- `tests/Ofdrw.Tests/UnsupportedActionTests.cs`（5 专项）
- `samples/documents/unsupported-actions/`
- `scripts/acceptance_unsupported_actions.py`
- `docs/verification/increment-257-unsupported-actions.json`
