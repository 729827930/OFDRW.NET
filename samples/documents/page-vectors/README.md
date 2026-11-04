# 页面和模板资源中的矢量

自生成两页中文样例：`source.ofd`将字体、Relative画笔和嵌套矢量放在页面/
模板共享的PageRes，图片保留在DocumentRes。`control.ofd`保持等价文档资源声明。
两者实际PDF与两页SVG输出逐字节一致；第一页native/Cairo为零差对照，不能
扩大成全部页面或整个项目视觉通过。`source.pdf`两页，`native-1.png`为实际预览。

```sh
Ofdrw.Cli convert-pdf source.ofd new.pdf
Ofdrw.Cli export-svg source.ofd 1 2 new.svg
Ofdrw.Cli render source.ofd 1 200 160 new.png
```

输出须不存在。可读写/转换及编辑合并采用有界作用域，不允许重名遮蔽、
循环或借用其他页面资源。固定Java资源加载器忽略PageRes，未声称Java等价。
具体范围、测试和旧视觉失败见[功能说明](../../../docs/PAGE-VECTOR-RESOURCES.md)。

数据自生成，无业务资料；源码和自生成数据MIT。嵌入字体另适用OFL：
[OFL.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)、
[COPYRIGHT.txt](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/COPYRIGHT.txt)、
[provenance.json](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/provenance.json)
及根[NOTICE](../../../NOTICE)。未推送、未部署。
