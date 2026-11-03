# 中文逐页文字接收

复用现有三页[source.ofd](../source-search/source.ofd)与[source.pdf](../source-search/source.pdf)，
不重复保存文档和字体。source.ndjson是真实成功输出，含3条page记录及最终summary。
limited-plan.json将整遍历代码数限制为3：进程退出1，limited.ndjson保留已完成的
第一页，limited.stderr记录错误，没有summary；这不是完整文档成功。

仓库根运行（重定向目标由shell管理，请选择新路径）：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/text-traversal-published
/tmp/text-traversal-published/Ofdrw.Cli traverse-text samples/documents/source-search/source.ofd samples/documents/text-traversal/plan.json > /tmp/text-pages.ndjson
/tmp/text-traversal-published/Ofdrw.Cli traverse-text samples/documents/source-search/source.ofd samples/documents/text-traversal/limited-plan.json > /tmp/text-limited.ndjson
```

第二条遍历命令应退出1。务必检查退出码和成功summary，不把部分page前缀当全篇结果。
这是主页面源代码值，不是OCR、可见字形/阅读顺序或脱敏。
[预算、回调及Java前缀差异](../../../docs/TEXT-TRAVERSAL.md)。新代码、说明及NDJSON遵守
根[LICENSE](../../../LICENSE)及实际来源[NOTICE](../../../NOTICE)。原源文档的内嵌字体
继续遵守其[许可说明](../source-search/LICENSES.txt)、[OFL](../source-search/OFL.txt)
及相邻字体版权文件；没有新增字体复制或系统字体扫描。
