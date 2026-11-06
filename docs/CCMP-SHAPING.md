# 简单整形的前置 ccmp 阶段

252更新：[单标量多字形输出](EXPANDED-SCALAR-TEXT.md)已接通Writer/Flow/PDF及保守源查询；下文是原阶段历史范围，不能覆盖最新支持。

后续251已加入字体层GSUB2及显式簇模型，最终多字形簇仍拒绝OFD输出，见[新边界](DECOMPOSITION-CLUSTERS.md)。以下249原测试与限制是历史记录。

显式`SfntFont.ShapeSimpleHorizontal`现在先执行所选脚本的`ccmp`，再执行`liga`和既有位置调整。支持既有GSUB单字形替换类型1（格式1/2）、连字类型4及类型7扩展封装；保留原文UTF16簇位置/长度，替换后才读取目标字形度量。固定位置写入、显式整形段落及已有整形表格共享这一入口，普通AddText/AddParagraph不启用整形。

这补齐了会在字体中用ccmp选择字形的Latin/Han文档，但不是完整ccmp。类型2一对多分解、上下文查找、非零lookup flags、组合附标、BiDi、locl、复杂脚本、可变字体及Unicode归一化仍不支持。选中不支持的查找现在在读取其专属结构前明确拒绝，不能因当前字形未覆盖而静默忽略。不再忽略ccmp，所以先前仅依赖liga但含复杂ccmp的字体可能转为明确拒绝；不能将这类字体宣称支持。

[OpenType官方ccmp定义](https://learn.microsoft.com/en-us/typography/opentype/spec/features_ae#tag-ccmp)规定ccmp应先于其他特性，本实现只完成上述可验证子集。固定Java上游字体及布局代码依赖Java字体环境；本轮是现有纯.NET整形能力的有界补齐，不声称其API或复杂字体行为等价。

默认与调用者指定的查找工作量上限不变；两阶段的脚本/特性/查找扫描和替换均计费，精确预算的数值可能因此增加。连字仍合并原有完整簇，不能拆开换行；行尾重新整形、UTF16/字形/输出及段落预算沿用。未新增系统字体搜索、静默字体替换或产品运行依赖。

独立核验使用FontTools解析字体与hmtx度量、HarfBuzz计算字形/簇/advance/offset，并对中文多页源OFD中的实际CGTransform和相对位置逐项核对。独立HB坐标控制用于Native/RSVG/Cairo同后端零差，另实际旋转、复制、合并和PDF原文检查。旧HarfBuzz kern4项、LittleCMS、参考解码、Cairo/Splash及77PDF字节失败均继承，不以本轮通过抹除。

```sh
# SDK环境先按HANDOFF配置；原工作区env42、既有Home、禁开发证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-ccmp-acceptance
python3 scripts/acceptance_ccmp.py --published /tmp/ofdrw-ccmp-acceptance/published \
 --assets /tmp/ofdrw-ccmp-acceptance/assets --work-dir /tmp/ofdrw-ccmp-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

FontTools/HarfBuzz/pypdf/Pillow/RSVG/Cairo是独立测试工具，产品仅.NET。本轮没有第二AI审查；源码审查由主执行者完成，独立引擎另核验。跨平台、冷启动、受限HTML、CI、PDF/UA与广泛互操作仍未验证，NOT_VERIFIED不是密码学验签。

[中文样例](../samples/documents/composition-shaping/README.md) · [实际验证](verification/increment-249-ccmp-shaping.json)
