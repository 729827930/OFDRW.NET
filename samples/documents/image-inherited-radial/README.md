# 径向图层图片样例

程序自生成的中文文档，无用户业务数据。两页共享RGBA图片、模板、嵌套
Composite和径向绘制参数，同时包含实际径向Path、图片局部裁剪与剪切CTM。
图片不受填充颜色或填充Alpha染色，只使用自身像素/Alpha和对象Alpha。

- `source.ofd`：图片继承有界径向填充，旧实现会错误拒绝。
- `control.ofd`：仅在图片最近DrawParam用透明基础填充覆盖；图片像素相同，
  真正绘制的径向Path保持原样。
- `source.pdf`、`page-1/2.svg`、`page-1/2.png`：发布CLI实际输出。
- `merged.ofd/pdf`、`edit.json`：复制第1页后旋转，并合并为五页，文字保留。
- `bad-pixels.ofd`：故意截断PNG，且继承填充Alpha0；转换仍必须拒绝，不应
  以透明填充为理由忽略图片错误。

示例（新目标，不覆盖）：

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 preview.png
Ofdrw.Cli export-svg source.ofd 1 2 page.svg
Ofdrw.Cli edit-ofd edit.json edited.ofd source.ofd
Ofdrw.Cli merge-ofd new-merged.ofd source.ofd edited.ofd
```

若从源码调用SDK，须先source `/tmp/ofdrw-env42.sh`，保留禁证书生成和既有
CLI Home。独立验证入口 `scripts/acceptance_image_inherited_radial.py` 解析
原始OFD继承，Pillow检查原RGBA，pypdf检查RGB/软遮罩字节。两页Native和
两页Cairo分别与基础控制零通道差/容差0，PDF和两页SVG原字节相同；这不是
跨后端视觉全通过。坏PNG、Repeat、坏引用/几何等拒绝边界保持。

图像/文档/代码为仓库MIT下的自生成材料；内嵌原有
`Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，字体受本目录原样保留的
OFL.txt、COPYRIGHT.txt约束，不将其归为MIT。没有新字体或运行时依赖。
复杂渐变/整形/签章、平台和GUI等仍有未实现或未验范围。所有旧视觉失败
及原门槛保留；本轮仅本地保存，不推送、不部署。
