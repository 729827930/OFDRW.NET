# 真实失败与未验证事项

本页是可执行的分流清单，不是所有历史断言的穷举。旧结果记录当时版本；没有新回放不能断言旧差异在当前二进制仍完全相同。不得修改阈值、输入或参考来“变绿”，也不能把预期exit1算作全视觉通过。

| 项目 | 已确认状态和证据 | 下一步/边界 |
|---|---|---|
| legacy kern覆盖字距 | [214 JSON](../verification/increment-214-legacy-kern.json)：18规范/FontTools一致，HarfBuzz10.2.0为14一致/4不同。AV规范覆盖后1175units，参考1055符合累加；[源码与数值依据](../LEGACY-KERN.md) | 保留原失败；不要让产品违背覆盖语义去适配参考。没有新版本/新假设无需重复整轮实验 |
| RLE4奇数原始索引段 | [215 JSON](../verification/increment-215-rle-bmp.json)：44产品/自生成/JDK21.0.12.1一致；Pillow12.3.0为39一致/5异常。已安装Python解码路径对字节数向下取整漏最后半字节 | 原文件和探针exit1保留。只限定该版本/路径，不泛化所有Pillow，不修改系统库掩盖失败 |
| 当前原始105 Cairo170/max187案例 | [VISUAL-STATUS](../VISUAL-STATUS.md)记录160用原输入重放已经零差；只移除Glyph Group的独立对照会恢复170/max187 | **不要再把该特定当前版本案例写成仍未修复**。旧冻结PDF仍保留旧失败；不等于任意裁剪/透明已解决 |
| 默认8ppm端帽/边缘精度 | [VISUAL-PRECISION](../VISUAL-PRECISION.md)、[STROKE-BOUNDARIES](../STROKE-BOUNDARIES.md) | 默认路径与可选SourceSpace存在明确限制；局部修复不等于全页原参考通过 |
| 圆点线PDF | [ROUND-DOTS](../ROUND-DOTS.md)、[PDF-SOURCE-DOTS](../PDF-SOURCE-DOTS.md)、[PDF-CURVE-DOTS](../PDF-CURVE-DOTS.md) | 可选source circles/显式曲线flatness关闭特定Cairo差异，默认literal dash及Splash差异不能随之改判 |
| SVG文字裁剪/渐变 | [SVG-TEXT-CLIPS](../SVG-TEXT-CLIPS.md)、[SVG-DIAGONAL-EXTENTS](../SVG-DIAGONAL-EXTENTS.md) | 独立SVG对照与跨Native/PDF比较不同；既有2070/2152等及小通道差异只按各自输入/版本解释 |
| JPEG/PNG/TIFF/GIF参考差异 | [JPEG-EXPORT](../JPEG-EXPORT.md)、[PNG16](../PNG16.md)、[PNG-NORMALIZATION](../PNG-NORMALIZATION.md)、[TIFF-PALETTE](../TIFF-PALETTE.md)、[INCREMENT-69](../INCREMENT-69.md)、[INCREMENT-73](../INCREMENT-73.md) | 保留IDCT、色键/量化、Java交错和灰度等限定结论；例如211的Java调色板139通道/max1仍失败。部分更早原始载荷已删除，不能承诺每条都能复放 |

当前216显式UVS和217显式启用的普通段落UVS自动换行/分页通过；220已显式接入富文本/表格UVS；完整IVD注册表/复杂文字整形及跨span选择仍未实现。该局部通过不重分类上表历史失败。

## 不可写成已验收

- 本次新克隆的首次SDK构建因NuGet-Migrations命名互斥锁目录EROFS失败，未完成冷测试/publish；不得以原环境1602项通过代替。见 [冷启动记录](cold-start.json)。

- Windows/macOS、GUI、广泛OFD厂商互操作、PDF/UA没有本次完整验收。
- HTML实际显示曾被浏览器管理员策略拒绝。静态结构/资源检查不等于显示通过；不能换地址、协议、工具或环境来绕过该拒绝。未来需要正常获准的验收条件。
- Actions读取被拒，不能换API/凭据绕路。工作流文件存在、Git推送成功都不能推导远端CI成功。
- 原环境曾拒绝受限进程元数据、特定缓存/规范/源文件访问；不要为清理或诊断重新探测/绕过。正常新环境的权限以其明确配置为准，不能把新克隆当绕过旧目标限制的方法。
- SHA256/SM3摘要一致仅证明所比较字节一致，不证明签名、身份、信任链或时间；输出仍NOT_VERIFIED。
- 普通文本源提取/对象删除不是可见字形提取、OCR或不可逆脱敏。

每次处理差异，先冻结输入SHA256、源码提交、参考工具版本和原判定；再做一个独立控制区分产品缺陷/比较条件/外部实现。仅有数值拟合不能冒充源码证明。缺原输入时标“历史记录，当前未复现”，不要伪造恢复。

218显式多页TIFF扫描件通过所列独立页链/像素控制；默认单图API仍拒绝多页，SubIFDs/共享范围/BigTIFF/tiles/ICC/alpha仍未覆盖。多页归档标签不保证完整原始扫描文档，转换不做OCR。此前参考版本差异未重跑或重分类。

219显式附件命名空间合并通过有界验收；`merge-ofd`/编辑器未自动启用该政策，同名书签冲突和附件内部业务引用仍需调用方明确处理。新样例首轮因字体子集缺“二”失败，已改用其支持的数字标签且保留初始记录，不是放宽字体缺字或视觉门槛。旧严格失败与平台/CI/冷启动未知状态不变。

220新增测试曾有分页构造不足及文化敏感StartsWith误判选择符的问题，已保留失败并针对性修正测试，未改产品阈值或冻结参考。当前6专项和独立控制通过，但单字形控制复用输出位置，不能替代所有布局的独立证明；同后端零差不消除旧跨后端差异。

221书签命名空间的XML/PDF跳转和同后端外观核验通过；未消除旧跨后端失败。首轮新测试编译CS8604警告已修正测试注解，日志摘要保留；没有修改视觉门槛。独立工具验证与主会话审查不等于第二位AI审核。

221提交后空PATH探针首轮遗漏DOTNET_ROOT而未找到已安装运行时，未产生输出；明确指向既有安装目录后重跑成功且OFD原字节一致。属于调用环境错误，不是安装/权限或产品缺陷；记录在221完成证据中。
