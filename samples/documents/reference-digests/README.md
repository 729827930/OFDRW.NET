# 中文 OFD 原始字节摘要对照（4 / 5 / 9 页）

这是**无签名、无证书、无私钥**的自生成中文表单及外部 SHA-256 清单。用途是定位包内资源字节差异，不是签名／签章真实性验证。所有 JSON 结果即使匹配也明确为 `NOT_VERIFIED`；攻击者若能同时改内容和未认证清单，仍可得到摘要匹配。

在仓库根目录使用已有 .NET 10 SDK：

```sh
# 本执行容器须先 source /tmp/ofdrw-env42.sh，保持已有 CLI Home。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
# 设置为实际 .NET 安装目录；本容器为以下路径。
export DOTNET_ROOT=/workspace/.toolchains/dotnet
dotnet publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-published
python3 scripts/replay_reference_sample.py --published /tmp/ofdrw-published --dotnet-root "$DOTNET_ROOT" --work-dir /tmp/ofdrw-reference-replay
```

输出目录必须全新。`replay.json` 有十一条实际 CLI 命令、十一项输出原字节 SHA256，以及五项输入校验。Python 验证需 Pillow/pypdf；产品只需 .NET。source.ofd 是输入，不会被比对修改；复制／旋转后五页，再合并为九页，每个阶段分别比较 XML 清单、导出 PDF 和预览。

直接命令为 `Ofdrw.Cli compare-reference-digests source.ofd source-references.xml`：匹配 exit0，不匹配 exit2（输出结构化差异），不支持／损坏／预算错误 exit1且无成功 JSON。两种比较结果都不是签名有效结论。只支持清单中明确写出的 SHA256 或 SHA-256；不默认为 MD5，不处理 SM3/其他算法。FileRef 必须唯一、规范、包内绝对路径，比较原始成员字节，不做 XML 规范化。

`inspect-signatures` 可只读查看已有声明元数据；`compare-signature-reference-digests` 只处理单文档、无 Relative 链的有限声明范围，不主动打开声明 SignedValue，证书／密钥路径不参与比较。没有任何生成签名、签名值解析、证书信任或有效性 API。带签编辑、原生显示和 PDF 仍拒绝，不能据摘要匹配绕过。测试目录中的非密码学声明载荷只用于拒绝边界，未充当本样例的签名或实现。

文档、清单、图片与计划由本项目生成，沿仓库 MIT；内嵌 CJK 字体的 [OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt) 和实际 Apache 来源代码 NOTICE 单独保留，不将整仓许可混说。无个人数据、真实密钥或证书。

仅 Debian13 Linux x64 / SDK10.0.403 / runtime10.0.14 实测。Windows/macOS、GUI、PDF/UA、完整整形及完整密码学签章未验／未实现。旧 TIFF/GIF/Splash 等失败与原门槛保留。
