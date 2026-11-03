# 为已有声明补入内嵌字体

`OfdFontEmbeddingEditor.GetDeclarations()` 返回文档、页面和模板的原始字体声明，
包括被同 ID 局部声明覆盖的条目。调用者按精确 `ResourcePart + Id + FontName`
选择没有 `FontFile` 的声明，调用 `Embed(part, id, expectedName, licensedBytes)`，
再 `Build()` 写出新 OFD。输入字节先复制；同一编辑器中完全相同的字体载荷只保存
一份。原字体 ID、声明属性、文字、字形映射、间距、坐标和其他原始包部件不变，
仅选中的资源 XML 增加 `FontFile`，包中增加原始字体字节。

这是显式绑定适配器。调用者必须选择正确字体并持有许可；声明名称匹配只是并发
修改前提检查，不能证明提供的文件就是原字体。错误选字库仍可能改变字形或导致
缺字；本操作不重新排版、不修复既有 CGTransform/字形 ID，也不证明可视外观等价。
没有系统字体扫描、自动下载、模糊替代或静默回退。已有、空的或无法读取的
`FontFile` 均不替换。未绑定的其他字体仍可能使原生/PDF 转换明确失败。

```sh
source /tmp/ofdrw-env42.sh
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
dotnet publish samples/Ofdrw.Cli -c Release --self-contained false -o /tmp/font-published
/tmp/font-published/Ofdrw.Cli inspect-font-bindings samples/documents/font-embedding/source.ofd
/tmp/font-published/Ofdrw.Cli embed-fonts samples/documents/font-embedding/bind.json /tmp/bound.ofd samples/documents/font-embedding/source.ofd
/tmp/font-published/Ofdrw.Cli convert-pdf /tmp/bound.ofd /tmp/bound.pdf --flatten-annotations --embed-attachments --embed-custom-tags
/tmp/font-published/Ofdrw.Cli render /tmp/bound.ofd 1 480 360 /tmp/bound.png
```

计划严格使用小写字段，字体文件相对于**计划文件所在目录**解析：

```json
{"bindings":[{"resourcePart":"Doc_0/PublicRes.xml","font":1,"expectedFontName":"Ofdrw Test CJK","file":"licensed.otf"}]}
```

实际选择值必须来自输入检查结果；示例路径和 ID 不能套用于任意文件。
CLI 可用 `maxInputBytes` 降低默认 32 MiB 累计字体文件读取上限，最小 1 B，
最大 32 MiB；每次打开/读取前先检查剩余额度。JSON 最多 512 KiB，未知、重复、
null 字段及错误名称、重复绑定、已有输出明确失败。所有绑定和完成包校验通过后
才原子写出新文件。API 失败操作消耗操作/输入工作预算，先前成功提案不回滚；
最终写入设备失败仍按包写入 API 的实际保证处理。

只接收独立 SFNT 的静态 `glyf` TTF 或 CFF1 OTF；检查目录、cmap、度量、OS/2
内嵌标志及 glyph0 轮廓。这不是全字形有效性或字体许可证鉴定。TTC/OTC、可变、
CFF2、颜色/SVG/位图字体和受限内嵌标志拒绝；既有集合字体读取支持没有被取消。
输入需规范 2016 命名空间、单 DocBody、无签章且无编辑限制。歧义/未知资源数据
字段、选中字体未知属性、资源部件兼作正文/附件/业务数据/字体图片 ICC 等情况拒绝。
新路径避开实际部件和已声明但缺失的载荷路径，不会意外修补其他引用。

API 默认上限：32 次成功绑定、128 次操作、每字体 16 MiB、唯一字体总计 32 MiB、
输入工作 128 MiB、完成包 64 MiB/10000 部件；调用者只能降低。XML 序列化、失败
尝试及完成包读取在相关分配/工作前计费。这个预算不是全部 CPU、Reader I/O 或
峰值内存的测量；各上限不能保证同时达到。页/模板、XML、SFNT 和资源固有限制仍在。

上游依据为固定提交 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-layout/.../engine/ResManager.addFontRet`（复制调用者字体并设置 FontFile）及
`ofdrw-core/.../text/font/CT_Font`。上游注册新字体的 API 不等同于这里的原包保留
编辑器；不声称完整 ResManager、FontLoader 或字体模块等价。原 MIT、实际 Apache
来源 NOTICE、测试字体 OFL/COPYRIGHT 保留，无新增运行时依赖。

`FontEmbeddingTests` 涵盖正文/模板/注释/附件、相同 ID 不同资源范围、已有及部分
绑定、输入快照、坏字体、缺失路径碰撞、重复字段、失败预算和旋转/合并/绘制顺序。
`tests/reference/font_embedding_probe.py` 在干净发布目录以真实中文两页文件检查
ZIP/CRC、原始未改部件字节、FontTools、原 Java 资源读取、pypdf 源基线坐标和
不重复 Unicode、导航/附件/业务 XML，以及原生/Cairo/Splash 的不透明图片内部
零差和有文字像素。这些有限像素检查不是整页或跨后端视觉等价。

旧视觉失败和原门槛保持；签名仍 NOT_VERIFIED，复杂整形、Windows/macOS、GUI、
PDF/UA 和广泛互操作未验。管理员限制的 HTML 显示没有重试，相关本地链不推送。
14 模块仍 0 Complete/9 Partial/5 Pending，570 主源码映射仍
0 Complete/204 Partial/366 Pending；这不是功能完成率。

旧 18 个历史 carrier 已按具体用户决定退役，不是当前构建/运行依赖。
相应旧历史归档/失败回放无法完整恢复；原冻结清单保留，仅追加退役记录。
本轮交付使用独立源码 bundle、当前实测证据及实际全新构建验证，不承诺已退役历史链可用。
