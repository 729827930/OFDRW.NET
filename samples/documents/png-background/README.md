# 自定义PNG底色样例

自生成、无个人资料。底色为`F2F7FF`（242,247,255），源OFD复用已有样例，不
重复字体或原始归档。`physical.zip`包含非零原点、小数页边的26×11 PNG；
`chinese-pages.zip`按第1、2、1页保留中文、透明图片和叠加次序。两个preview
文件是对应ZIP第一页的原始PNG字节，保留pHYs。

在仓库根、已有.NET10 SDK和CLI Home下执行。当前执行环境须先
`source /tmp/ofdrw-env42.sh`；所有SDK调用保持禁用开发证书生成。

```sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/png-background-published
/tmp/png-background-published/Ofdrw.Cli export-png samples/documents/png-export/physical.ofd /tmp/png-background-physical.zip --ppm 2.5 --background F2F7FF
/tmp/png-background-published/Ofdrw.Cli export-png samples/documents/positioned-images/form.ofd /tmp/png-background-chinese.zip --pages 1,2,1 --index-base sequence --ppm 4 --background F2F7FF
```

目标须不存在；输出ZIP中的manifest记录实际底色、页序、尺寸、密度和PNG哈希。
默认或显式`FFFFFF`保留旧白底字节。只支持不透明RGB8；透明底、alpha颜色、未知
选项、越界及后页不支持内容明确拒绝。参见[真实功能与失败范围](../../../docs/PNG-BACKGROUND.md)。

这里是栅格快照，不保留搜索文字、链接、附件或认证，不是脱敏。源码/文档
采用根[MIT](../../../LICENSE)，来源见[NOTICE](../../../NOTICE)。中文源和字体
许可见[原样例](../positioned-images/README.md)、[OFL](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/OFL.txt)
和[版权](../../../tests/Ofdrw.Tests/Fixtures/LicensedFonts/COPYRIGHT.txt)。
