# 中文文档页集源搜索

复用现有三页 [source.ofd](../source-search/source.ofd) 和
[source.pdf](../source-search/source.pdf)，不重复保存文档或字体。
selected-plan.json 按[3,1,3]选择，实际返回升序页[1,3]；expanded-plan.json 搜索
全部页面及支持的模板/Composite。对应JSON为真实CLI输出，replay保存输入/输出SHA。

在仓库根运行：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/page-search-published
/tmp/page-search-published/Ofdrw.Cli search-source-pages samples/documents/source-search/source.ofd samples/documents/page-search/selected-plan.json > /tmp/page-search-selected.json
/tmp/page-search-published/Ofdrw.Cli search-source-pages samples/documents/source-search/source.ofd samples/documents/page-search/expanded-plan.json > /tmp/page-search-expanded.json
```

这是源基线、同Code匹配，不是字形框、可见文字/OCR、跨Code拼接或脱敏。
[API和失败/预算边界](../../../docs/SOURCE-PAGE-SEARCH.md)。旧视觉失败和平台未验保持。
新代码、说明、JSON遵守根[LICENSE](../../../LICENSE)与实际来源[NOTICE](../../../NOTICE)。
复用源文档的嵌入字体仍遵守其[许可说明](../source-search/LICENSES.txt)、
[OFL](../source-search/OFL.txt)及相邻两份字体版权文件，不增加字体复制或扫描。
