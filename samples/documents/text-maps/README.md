# 中文表单整码批量替换（2／2／3／5页）

自生成、无个人数据的中文／英文多TextCode文档，含模板、路径和图片。`map.json` 将完整码“中文”→“测试”、“测试”→“A”，故非级联；“ABC”不是“ABC123”的完整码，所以回报未命中并保留原有非均匀间距。只替换当前主页面，不替换模板或独立注释。

在仓库根目录、已有 .NET 10 SDK 下：

```sh
# 本容器须先source /tmp/ofdrw-env42.sh，保留已有CLI Home。
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_ROOT=/workspace/.toolchains/dotnet # 换为实际 .NET 安装目录
"$DOTNET_ROOT/dotnet" publish samples/Ofdrw.Cli -c Release -o /tmp/ofdrw-published
python3 -B scripts/replay_text_map_sample.py --published /tmp/ofdrw-published --dotnet-root "$DOTNET_ROOT" --work-dir /tmp/ofdrw-text-map-replay
```

输出目录须全新。十一条实际命令／十二项输出SHA256在`replay.json`；2页源输入→2页映射→旋转复制后3页→合并为5页，分别生成真实PDF和PNG。独立重放检查需要Pillow/pypdf，产品只需.NET。没有系统字体fallback，新文字须由原嵌入字体支持并能装入原Boundary，超限明确失败；不做重排／整形。需要必填校验时可在计划设置`requireEveryKey: true`，此时须移除演示中未命中的ABC键。

`map-text plan.json new.ofd source.ofd` 默认选择第一输入文档，`document`是一基号；输出仅该选定文档，其他DocBody不会隐含携带。`pages`为可选的一基唯一页号数组；缺省全部页，空数组不替换，匹配／未匹配数由JSON回报。整批失败不留部分输出，不覆盖已有目标。已有文字编辑／混合页须先生成重新打开；先前模板物化后在重开包中可能是普通host文本。不是子串搜索、OCR或脱敏，带签／限制性权限不支持。

文档和计划沿项目MIT；嵌入字体沿[OFL](../../../tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt)，实际Apache来源NOTICE保持独立。只实测Linux x64/SDK10.0.403/runtime10.0.14；旧视觉失败及原阈值仍保留，Windows/macOS/GUI/PDFUA未验。全文见[功能边界](../../../docs/INCREMENT-81.md)。
