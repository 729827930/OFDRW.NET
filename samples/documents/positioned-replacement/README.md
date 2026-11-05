# 中文固定字位替换

`positioned.ofd` 是两页原始表单，包含四种阅读方向、独立字符方向、二维间距、空段锚点及共享中文模板。`replace.json` 将正文四字字段从“中文表单”换成“单表文中”，保留每段字符数及全部原始字位；模板标题保持不变。

`replaced.ofd/pdf`、`merged-actual.ofd/pdf` 和PNG/SVG记录发布版CLI实测结果。`literal-control.ofd` 由独立Python仅改文字值生成；没有修改参考像素。`positioned-control.ofd` 是单元测试的另一个显式控制。`scalar.ofd` 与 `owned-han.ttf` 是独立构造的2scalar/3UTF16检查，补充汉字码位使用本项目原创方块字形，不是完整汉字库。原始 `synthetic.ttf` 也保留，供重现该独立变体。

中文主样例字体采用已有 Ofdrw Layout CJK OFL衍生字体，见 `OFL.txt`、`COPYRIGHT.txt`；SyntheticFont为本项目MIT原创资产。无业务数据或凭据。

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
python3 scripts/acceptance_positioned_replacement.py --published /path/to/published --dotnet-root /workspace/.toolchains/dotnet --assets samples/documents/positioned-replacement --ordinary-assets samples/documents/positioned-replacement --work-dir /tmp/ofdrw-positioned-fresh
```

需要已有FontTools、Pillow、pypdf、Cairo及librsvg测试工具；不使用浏览器、不下载字体。`validation.json` 保留53次命令、27组零差对照及精确字位检查。`count/script/legacy/pending.json` 是拒绝样例，`preserved.ofd` 是保留输出的哨兵文件，并非有效OFD。

[支持边界](../../../docs/POSITION-PRESERVING-REPLACEMENT.md)：新旧每段scalar数量必须一致，不推断纵排间距，不处理剪裁/显式字形映射/描边，不改变旧自动替换API，不是脱敏，也不代表整库视觉验收通过。
