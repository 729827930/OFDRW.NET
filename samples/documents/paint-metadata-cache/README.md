# 共享绘制参数元数据样例

自生成中文两页文档，复用轴向/径向DrawParam、Relative、模板与Composite。
`source.ofd`的六处色标Value带200个前/后空格；`control.ofd`是规范写法，其余
ZIP内容与声明相同。解析缓存应减少重复工作，外观和失败规则保持。

`source.pdf`、`page-1/2.svg/png`为实际发布CLI输出；PNG是原生预览。
`merged.ofd/pdf`和`edit.json`展示复制、90度旋转、五页合并及源文字保留。
没有用户业务数据或新格式支持。

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 preview.png
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli edit-ofd edit.json edited.ofd source.ofd
Ofdrw.Cli merge-ofd new-merged.ofd source.ofd edited.ofd
```

新目标不覆盖。源码SDK调用须先source `/tmp/ofdrw-env42.sh`，保留禁证书生成和
既有CLI Home。`scripts/acceptance_paint_metadata_cache.py`检查原始ZIP/XML只
有六处Value空白变化，实际两页Native/Cairo源与控制均0通道差、容差0，PDF
及两页SVG原字节一致，Repeat及缺失色空间即使填充Alpha0仍拒绝。

诊断数据仅测同一不可变OfdColor的元数据读取：在已测.NET10/Linux六组
2/3/16色标各512次暖读取中，旧实现分配4.17..22.09MB，缓存后均0B。
这不包括颜色构造，也不表示整份文档转换零分配、内存峰值或跨平台速度。
原生/PDF/SVG跨后端视觉未据此宣称通过，旧失败和未验边界保持。

文档、图像和代码由本项目生成，沿仓库MIT；内嵌既有LayoutFont下的
OfdrwLayoutCJK-Regular.otf受原样保留的OFL.txt、COPYRIGHT.txt约束，不属于
MIT字体。没有新字体/依赖/浏览器调用。完整移植未完成；本轮未推送、未部署。
