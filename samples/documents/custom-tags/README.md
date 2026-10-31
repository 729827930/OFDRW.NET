# 中文自定义标引 XML 与 PDF 保全

全部为项目自生成数据，不含个人业务资料、证书或私钥。原2页OFD含中文、模板、路径和图像，加入普通附件与两条相同TypeID标引，再新增第三条业务XML。原图元ID保留；Schema中example.invalid引用只是原XML内容，工具不编译或访问它。

目录下`replay.json`记录15条实际CLI命令及15项输出SHA：普通附件→标引新增→独立inspect/原字节提取→目录更新→显式保全PDF→清空活动目录→旋转复制3页→合并5页。Tagged/updated各2页PDF；edited3页/merged5页。源XML、UTF16 Schema与计划亦提供。

```sh
# 本容器先source /tmp/ofdrw-env42.sh，使用现有CLI Home。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_ROOT=/workspace/.toolchains/dotnet # 改为实际 .NET 安装目录
"$DOTNET_ROOT/dotnet" publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-published
python3 -B scripts/replay_custom_tag_sample.py --published /tmp/ofdrw-published --dotnet-root "$DOTNET_ROOT" --work-dir /tmp/ofdrw-custom-tag-replay
```

输出目录须全新。额外的Python/Pillow/pypdf只用于独立验收；产品只需.NET。`edit-custom-tags`中的payload/schema是显式文件列表的一基索引；TypeID可重复，用条目顺序选择提取，不按名称猜文件。默认PDF不丢标引，须`--embed-custom-tags`；有普通附件还需`--embed-attachments`。PDF中XML只是可取回的附件，原ID未重绑定到PDF，不是PDF/UA结构标签、验签或Schema验证。

通用页面编辑/合并拒绝带活动标引的源，避免改坏未知ID引用。示例的clear操作只删除活动指针，保留旧未引用载荷，**不是脱敏**。没有自动系统字体替代、外链执行、Schema下载或Java服务；带签/受限源拒绝修改。完整范围见[Increment82](../../../docs/INCREMENT-82.md)。

文档/计划/XML沿项目MIT，嵌入字体沿[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，实际Apache来源NOTICE独立保留。仅Linux/SDK10.0.403/runtime10.0.14实测；旧视觉失败原阈值保留，Windows/macOS/GUI附件打开/PDFUA未验。
