# 完整多源字符簇的有界输出

Writer/Flow现在可接纳整形后覆盖多个源字符、包含多个输出字形的簇，条件是源UTF16长度与输出字形数不相等，源段完整占有一个TextCode且最多256UTF16单位；输出仍2–256字形。CGTransform保存整个源范围一次，DeltaX是输出字形之间的显式字面间隔，严格等于嵌入字体名义字宽×字号×HScale，DeltaY为零，CharDirection/ReadDirection为零。原1024声明、16384输出、工作/坐标/缓存预算保持。原始OFD也接受该有限契约的多码到较少字形映射。不是所有GSUB、复杂脚本或任意多对多输出。

**为什么保留等计数拒绝：** 一段BMP多字符TextCode若UTF16长度正好等于输出字形数，其原始声明与旧的一对一批量映射相同。既有TextGlyphMappings.Read仍把后者展开为逐字符条目；本轮不改变这个公开契约，也不凭字体或来源猜测簇所有权。原始等计数批量映射继续按旧语义绘制；Writer/Flow对整形后等计数多源簇仍拒绝。单个非BMP标量的特殊情况沿252已验证契约支持。非名义GPOS/非零offset仍拒绝：完整末尾advance、offset和PDF搜索宽度的传递尚未设计验证，不用推测值取消守卫。

Flow汇总整个源簇的轮廓范围和advance，在簇边界换行，并按实际输出字形计费；超窄行明确拒绝，不能拆出半个源簇。固定Writer在验证全部声明后才发布ID。原生和SVG/PDF既有扩展计划消费者可绘出完整序列；PDF把完整源段编码为一次ToUnicode映射并用字形总名义宽度承载搜索层，附加可见字形不携带假字符。Reader原始GetPageText保留源文；多源字符的区域/逐字符基线查询继续拒绝，因为不能把输出字形间距冒充源字符坐标。不是OCR、可见性推断、脱敏或PDF/UA保证。

固定上游cfff87a210109080fbdf2bdf4025da5c3a70d3a3的CT_CGTransform.java明确区分CodeCount和GlyphCount；AWTMaker.java按GlyphCount绘出字形、CodeCount推进Java字符偏移；PointUtil.java另有转换坐标处理。本轮依据这一实际关系实现有界纯.NET契约，未运行Java整包，也未引入系统字体fallback。许可证不变；新字体为自有MIT，FontTools/HarfBuzz/pypdf/Poppler/Pillow/RSVG只作独立测试依赖。

## 验证与接续

5专项通过，最终完整1811项、23发布检查通过，包含旧批量歧义拒绝与252单标量回归。完整套件覆盖初始专项之后补充的六源到四字形映射、256源UTF16接受及257拒绝。独立HarfBuzz5组验证GSUB分解/部分重组后的字形、UTF16源范围、advance和offset；FontTools核对19个实际OFD映射。77次发布CLI、22页PDF、33组Native/RSVG/Cairo各自同后端零差；pypdf和Poppler均逐页按忽略排版空白的口径核对各自完整源文一次，包含非BMP、中文多页、旋转、合并及压缩映射。另外6项最小源/对照原文检查只移除首尾空白，内部不消空白。原始输入和零差门槛不改，不等于不同后端间零差。首个独立探针因Python变量覆盖HarfBuzz函数导致TypeError，修复变量名后另目录重跑，原失败保留。

```sh
# SDK环境依HANDOFF；原机器env42、已有Home、显式禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-overlap-acceptance
python3 scripts/acceptance_overlap_cluster_text.py --published /tmp/ofdrw-overlap-acceptance/published \
 --assets /tmp/ofdrw-overlap-acceptance/assets --work-dir /tmp/ofdrw-overlap-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

下一步须设计兼容旧批量API的等计数簇身份与原文坐标表示，再处理非名义定位和复杂整形；不能只删除这些拒绝。旧默认244画笔、LittleCMS、HB kern、参考解码、Cairo/Splash及77PDF字节失败继承，未无假设重跑。跨平台/冷启动/受限HTML/Actions/GUI/PDFUA/广泛互操作未验，NOT_VERIFIED非密码学验签。主执行者逐消费者源码审核加独立外部工具验证，没有第二AI审查；模块/源码映射不升级为完成率。

[样例](../samples/documents/overlap-cluster-text/README.md) · [紧凑证据](verification/increment-253-overlap-cluster-text.json)
