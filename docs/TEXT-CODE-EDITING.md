# 创建与更新显式多段文字批注

`OfdAnnotationEditor.AddTextCodes(page, codes)`和`UpdateTextCodes(page,id,codes)`支持2–32个显式定位、同样式的TextCode，合计最多4096个UTF16单位。每段沿用既有Latin/Han、单段1024UTF16/512scalar、嵌入字体度量、字形和框内适配检查，自动计算各自DeltaX。没有自动换行、复杂整形或混合样式；单段入口继续使用AddText/UpdateText，更新不能静默改变单/多段类型。

各段须具有相同字体、字号、框、颜色、旋转、视口和元数据，只有文字和X/Y可以不同。更新保留批注及图形ID、透明页块，允许改变段数；发生验证/输出预算失败时不发布草稿状态或分配新资源ID，已发生的编辑工作计费不回退。源字体和无关部件保持。只读批注、带签及已有保护拒绝继续生效；不是脱敏。

CLI `edit-annots`支持`add-text-codes`和`update-text-codes`。共同字段沿用文字操作，但不能传顶层Text/X/Y；必须提供Codes数组，每项有Text/X/Y。字段名区分大小写，未知字段、缺失坐标、混用单段和多段参数、其他操作夹带Codes明确拒绝。

```json
{"ModificationDate":"2026-11-06","Operations":[{"Action":"add-text-codes","Page":1,"Boundary":[10,15,60,30],"Color":[10,30,80,255],"Creator":"owned","LastModDate":"2026-11-06","ReadOnly":false,"Font":1,"Size":4,"Codes":[{"Text":"中文","X":1,"Y":7},{"Text":"表单","X":1,"Y":17}]}]}
```

Font必须替换为输入文档中实际嵌入字体ID。固定上游`cfff87a210109080fbdf2bdf4025da5c3a70d3a3`的`ofdrw-core/.../basicStructure/pageObj/layer/block/TextObject.java`继承`text/text/CT_Text.java`支持多个TextCode，.NET本轮补齐已有有界多段外观的高层编辑入口，不声称Java编辑器或完整模块等价。

```sh
# 先按HANDOFF配置，原工作区env42/既有Home/禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-codes-acceptance
python3 scripts/acceptance_text_code_editing.py --published /tmp/ofdrw-codes-acceptance/published \
 --assets /tmp/ofdrw-codes-acceptance/assets --work-dir /tmp/ofdrw-codes-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

独立探针直接修改ZIP/XML，用FontTools计算字距，核对同后端Native/RSVG/Cairo原始像素、PDF中文文字和物理尺寸，实际CLI检查增段、添加、未知/无效输入及输出原子拒绝。本轮未解决此前视觉/参考解码/旧77PDF字节失败；NOT_VERIFIED不是验签，平台/冷启动/受限HTML/CI未验边界保持。[样例](../samples/documents/text-code-editing/README.md) · [验证](verification/increment-248-text-code-editing.json)。
