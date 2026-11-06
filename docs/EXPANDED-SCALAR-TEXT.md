# 单字符多字形：Writer、Flow、源查询与PDF

253更新：[不等计数多源簇输出](OVERLAP-CLUSTER-TEXT.md)已贯通；等计数歧义及非名义定位守卫保持。下文保留原阶段范围。

一个完整Unicode标量（BMP或非BMP）可由一个完整TextCode映射为2–256个字形，保留原文一次。CGTransform的CodePosition/CodeCount仍为UTF16索引；GlyphCount是输出字形数。TextCode必须显式X/Y，DeltaX为每两个输出字形间的字面量间隔；可省略的DeltaY等于零。横向CharDirection/ReadDirection=0，DeltaX必须逐项精确等于该嵌入字体名义字宽×字号×HScale；无猜测或容差。全对象最多1024声明/代码、16384输出字形，原工作、坐标和字形缓存预算保持。无定位、非名义GPOS、非零offset、竖向、多源字符重叠簇仍明确拒绝。

固定Writer根据源簇发出一次原文及完整字形列表，全部验证后才分配图形ID。Flow把整个簇作为不可分割换行单位，合并所有字形的墨迹边界、宽度和实际输出字形计费；超窄行/输出预算不足拒绝。原单输出与一对一批量映射保持旧契约；旧混合多码单字形＋一对一批量的歧义输入仍拒绝。原生、SVG与PDF绘出所有字形。PDF使用已有轮廓外观，另以一次源标量ToUnicode编码及合计名义宽度提供不可见可搜索文字；额外字形不产生假字符或额外文字。不是ActualText或PDF/UA保证。

Reader的源区域查询新增保守子集：对象含此类扩展，所有TextCode各为一个完整标量、显式原点和全段映射，方向横向。区域选择仍依据源字符第一基线点，不按各输出字形墨迹、裁剪或可见性选择；不加载字体/执行绘制来决定源查询。其他旧CGTransform区域查询拒绝不变，不是OCR或脱敏。

固定上游cfff87a210109080fbdf2bdf4025da5c3a70d3a3的ofdrw-core/.../text/CT_CGTransform.java区分CodeCount与GlyphCount；ofdrw-converter/.../AWTMaker.java按字形序列与DeltaX/Y绘制、按CodeCount推进源偏移。本轮只读核对这些真实语义，未执行Java整包，也不复制其缺字fallback或声称任意多对多/完整Java等价。纯.NET产品无新增原生运行依赖；FontTools、HarfBuzz、pypdf、Poppler、Pillow和RSVG仅为可选独立对照。

## 已运行验证

6专项及旧批量8项通过；完整1806项和发布23项通过。最后补充HScale1.5像素断言后重跑6专项通过，完整套件记录是该断言补充前的相同产品源码。首次完整1805/1806暴露旧歧义输入意外接受，已修复并重跑完整套件；原断言没删。初始编译局部名冲突及源区域守卫拒绝也保留在紧凑证据中。旧251针对单标量扩展的拒绝被此明确能力替代；新拒绝测试使用原overlap/AV，不改原字体字节或冻结旧记录。

独立脚本直接从ZIP/XML构建名义VV对照，用FontTools hmtx核对43个映射；66次实际发布CLI、20页PDF、30组Native/RSVG/Cairo各自同后端零差。pypdf与Poppler对20页分别核对各自源原文一次，包括纯扩展PDF、非BMP、中文多页、旋转及合并。不是不同后端互相零差。旧字体簇探针再跑23组HB/FontTools、8对象、92CLI/28PDF页/42零差；只把已替代的Writer负例改为仍不支持的重叠多字符源簇，旧记录保留。

```sh
# 环境依HANDOFF；原机器SDK调用须env42、已有Home及禁证书生成。
python3 scripts/acceptance.py --work-dir /tmp/ofdrw-expanded-acceptance
python3 scripts/acceptance_expanded_scalar_text.py --published /tmp/ofdrw-expanded-acceptance/published \
 --assets /tmp/ofdrw-expanded-acceptance/assets --work-dir /tmp/ofdrw-expanded-reference \
 --dotnet-root /absolute/path/to/dotnet-sdk
```

未完成：一般多源字符/多字形簇、任意定位/附标/上下文、BiDi/复杂脚本、完整OpenType与Java等价；rich跨span整形仍缺。旧默认画笔、LittleCMS、HB kern、参考解码、Cairo/Splash和77PDF字节失败继续保留。跨平台、冷启动、受限HTML、Actions、GUI、PDFUA和广泛互操作未验证，NOT_VERIFIED非密码学验签。没有第二AI审查；主执行者逐消费者源码审核，加独立外部工具验证。

[样例](../samples/documents/expanded-scalar-text/README.md) · [证据](verification/increment-252-expanded-scalar-text.json)
