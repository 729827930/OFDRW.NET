# Unicode TXT → OFD → PDF / source TXT

自生成中文/英文，无个人数据，MIT；实际嵌入字体来自仓库测试夹具`tests/Ofdrw.Tests/Fixtures/LayoutFont`，许可OFL-1.1与版权在该目录。根NOTICE及实际Apache来源说明继续适用，无新增第三方库或Java服务。

input.txt为UTF8 BOM/CRLF，le.txt、be.txt为UTF16LE/BE BOM。3输入31逻辑行→source7页；缩窄9页；旋转复制8页；合并15页。15命令/17输出原SHA可从replay.json重放；源码属性明确保留TXT的BOM和换行原字节。

本环境独立发布／回放（新绝对输出目录）：

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ROOT=/workspace/.toolchains/dotnet
export MSBUILDDISABLENODEREUSE=1 DOTNET_CLI_USE_MSBUILD_SERVER=0 UseSharedCompilation=false
dotnet publish samples/Ofdrw.Cli -c Release -o /absolute/new/published
python3 -B scripts/replay_plain_text_sample.py --published /absolute/new/published --dotnet-root "$DOTNET_ROOT" --work-dir /absolute/new/replay
```

直接命令：`convert-text licensed-font new.ofd utf-text.txt [more.txt...] [--page W H] [--size mm]`、`export-text source.ofd new.txt [pages1,2,...] [--document N]`。只使用调用者许可字体；严格UTF8或带BOM UTF16，不猜ANSI，不支持tab stops/复杂整形，空总输入明确拒绝。文件不覆盖，输出目录须已存在。

TXT导出是当前host/PageBlock源TextCode顺序，一code一LF，保留指定页序及重复；不是OCR、视觉阅读顺序、模板/注释提取、原输入TXT字节恢复或脱敏。原PDF／带签编辑及活动业务标引边界不变；被动提取正文不验证签章，始终NOT_VERIFIED。仅Linux实测，Windows/macOS/GUI/PDFUA未验；全库完整移植及旧视觉失败尚未解决。
