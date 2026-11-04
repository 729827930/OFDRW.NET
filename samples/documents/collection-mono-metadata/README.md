# 集合字体中的普通字形

`source.ofd` 两页中文文档让两个字体声明共用一个含COLR0/CPAL0元数据的OTC，
按精确名称分别选择两个face；第二个face的A advance多40单位。`standalone-control.ofd`
使用对应单字体控制。模板、嵌套向量、裁剪和旋转文字使用普通字形。

源/控制PDF字节一致、两页SVG字节一致；原生与Cairo同后端的两页对照共4项像素零差。
FontTools独立核对两个face共1512个普通字形轮廓、cmap/metrics及提取表字节。
实际彩色字形仍不支持，`color-base-refused.ofd` 的中字符必须明确拒绝，不能静默黑白替代。

```sh
Ofdrw.Cli inspect-fonts source.ofd
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
```

这不是完整彩色字体、Java等价或跨后端视觉验收；旧失败保持原门槛。
[详细边界](../../../docs/COLLECTION-MONO-METADATA.md)。内嵌字体采用现有OFL派生，
[许可](../../../tests/Ofdrw.Tests/Fixtures/CollectionMonoMetadata/OFL.txt)、
[版权](../../../tests/Ofdrw.Tests/Fixtures/CollectionMonoMetadata/COPYRIGHT.txt)、
[来源与哈希](../../../tests/Ofdrw.Tests/Fixtures/CollectionMonoMetadata/provenance.json)保留。
字体不适用代码MIT或集合适配器Apache许可。无GUI/跨平台验证，未推送、未部署。
