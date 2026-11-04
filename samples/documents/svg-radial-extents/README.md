# 径向外圆范围样例

自生成中文两页文档，包含缺省Extend0、内端延伸Extend1、零起始半径Extend2，
各自保留描边、独立填充/对象Alpha、模板、Composite、剪切和对象裁剪。
填充不向外延伸时，仅圆内有色；外面的描边仍完整。不是用户业务数据。

- `source.ofd/pdf`：实际源文件与发布CLI的PDF，源文字保留。
- `page-1/2.svg/png`：实际SVG及本地librsvg预览。
- `native-1/2.png`：实际原生预览，与SVG预览分别保存，不声称跨后端零差。
- `merged.ofd/pdf/svg`、`edit.json`：复制、90度旋转、合并五页后的真实输出。

```sh
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli render source.ofd 1 200 160 native.png
Ofdrw.Cli edit-ofd edit.json edited.ofd source.ofd
Ofdrw.Cli merge-ofd new-merged.ofd source.ofd edited.ofd
```

输出必须用新路径。若从源码运行SDK，先source `/tmp/ofdrw-env42.sh`，保留
禁证书生成及既有CLI Home。独立验证入口为
`scripts/acceptance_svg_radial_extents.py`，raw OFD/Fraction/FontTools生成
独立SVG，两个源页和旋转合并页三组200×160/160×200比较均0通道差，容差0。
CLI确认外圆之外白色填充区、完整描边和Extend1内圆色心；需要挖内孔的
正起始半径Extend0/2仍明确拒绝。

文档、绘制及图像由仓库代码生成，遵循MIT；内嵌原有LayoutFont中的
OfdrwLayoutCJK-Regular.otf，受原样保留的OFL.txt/COPYRIGHT.txt约束，不归为
MIT字体。没有新增字体、运行时依赖、浏览器/HTML调用或外部资源。
旧视觉失败及原门槛保留，完整移植、跨平台、GUI、PDF/UA与广泛互操作仍
未完成或未验；签名NOT_VERIFIED非密码学验签。本轮未推送、未部署。
