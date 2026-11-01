# 中文 OFD 的 SM3 原始引用比较

四页自生成中英文 OFD、逐包内部件的外部 `SM3` 摘要清单、真实可搜索 PDF，
以及实际 CLI JSON。没有个人数据、真实签名、证书或密钥。

**摘要匹配不是验签或身份认证。** `references.xml` 是不受信任的外部声明；攻击者
可以同时修改文件和重算清单。即使全部匹配，结果始终 `NOT_VERIFIED`。
源 OFD 是无签名文档；本样例没有伪装成有效签名的 SignedValue。

在新目录发布后，从任意干净工作目录运行：

```sh
DOTNET_GENERATE_ASPNET_CERTIFICATE=false dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/ofdrw-sm3-published
/tmp/ofdrw-sm3-published/Ofdrw.Cli compare-reference-digests samples/documents/sm3-references/source.ofd samples/documents/sm3-references/references.xml
/tmp/ofdrw-sm3-published/Ofdrw.Cli convert-pdf samples/documents/sm3-references/source.ofd /tmp/sm3-reference.pdf
```

在本工程执行环境，所有 SDK 调用还须先 `source /tmp/ofdrw-env42.sh`，沿用已有
CLI Home，明确保留 `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`。PDF 输出路径须不存在。
比较退出码0表示列出的摘要匹配，2表示发现不匹配，1表示输入/范围错误；均不表示签名有效。
原始文件哈希和页数见 `expected-outputs.json`。

只接受精确 `SM3`，不猜测缺省值、大小写、空格或OID别名。既有 `SHA256`/`SHA-256`
继续支持。保留原始XML字节，不做XML规范化。包路径、CRC、引用数、逐部件、唯一字节
及逐引用工作预算仍检查；声明的 SignedValue、证书/密钥后缀引用仍拒绝。
带签输入依然不能通过摘要匹配绕过编辑/原生显示/PDF转换拒绝。

内容与新代码遵循仓库 MIT；嵌入的自制测试字形来源和
[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt) 保持，第三方 Apache 来源见仓库 NOTICE。
没有新增运行时依赖。独立测试使用已安装 OpenSSL（Python hashlib），不是成品依赖。
Linux/SDK10.0.403 为实测范围；Windows/macOS、GUI、PDF/UA和完整签章未验收。
完整移植未完成，见[第96批范围](../../../docs/INCREMENT-96.md)。
