# PNG 灰度透明度与显式规范化

PNG3 §11.3.1.1把灰度tRNS定义为原样本值，低位深只使用对应有效位；
§13.12要求精确比较，并在降精度前判断透明度。现有.NET解码器先比较原样本再扩展RGBA8，
本轮没有证据支持修改此解码语义。依据为
[W3C PNG3固定2025-06-24版本](https://www.w3.org/TR/2025/REC-png-3-20250624/)。

原21个Adam7输入、手工RGBA及零差判定未改。Pillow12.3.0的2/4位灰度tRNS仍分别
36/9通道max255失败；Debian Java21.0.12.1的1/2/4位alpha仍72/36/9通道max255失败。
普通PNG具有相同差异；这不是Adam7pass重排引入的产品回归。其它版本、任意ColorModel
或所有PNG兼容性没有据此验证。

22个4×1最小控制覆盖位深1/2/4/8、透明键0/1/最大值（1位去重）、普通/Adam7。
每例保留原输入、原工具输出和手工预期，.NET `decode-png`输出精确匹配预期。
本机Java已安装类的只读javap反汇编显示：parse_tRNS原值入metadata，decodePass先用
LUT扩展样本，随后与未扩展的tRNS_gray比较。独立控制中这一顺序模型与全部实际alpha吻合。
Pillow已安装PngImagePlugin.py在mode1映射键到0/255，在modeL保留原值；Image.py将键
传给convert_transparent。对**另一个内存副本**仅按位深扩展透明键后，控制输出吻合；
该因果实验没有替换原输出或将原失败改成通过。Java字节码/Pillow来源仅作为诊断，
没有复制进产品实现或新增Java产品依赖。

真实用户可能遇到的影响：默认 `convert-images`保留原PNG，OFD资源仍可能被上述
受影响读取器错误解读。我们的native/PDF路径会自行正确解码，不能据此保证所有OFD查看器。
已有png-adam7样例的sources.ofd包含低灰度tRNS资源；其RGBA8 canvas样例不受此特定问题影响。

新增可选API `ImageConversionOptions.NormalizePng=true` 和CLI：

```sh
Ofdrw.Cli convert-images new.ofd gray.png other.png --normalize-png
```

此选项先完整验证/解码受支持PNG，再编码普通RGBA8PNG，保留所有解码码值、alpha及透明
像素RGB，丢弃源编码和附属元数据；不是色彩管理。ICC/gamma、16位、APNG等原拒绝项
不会被先剥掉再绕过验证。JPEG源字节不变，原BMP/GIF/TIFF规范化路径及限制不变。
这是.NET显式适配选项，固定Java ImageConverter没有此选项，不宣称上游API等价。

默认false保持原PNG/JPEG字节、自动DocID计算、旧位置构造/解构及CLI省略字段的JSON。
true在自动DocID前加入固定选项标记；仍按原输入hash和有序放置识别，像素相同但编码
不同的输入独立计费。调用者指定DocumentInfo时仍使用其ID。trace同时给原输入和实际
存储hash；PNG→PNG也明确标为转码。相同原输入只解码/编码/计生成字节一次，重复页
继续计输入字节与出现次数像素。编码工作先预收，生成字节在存入资源前受单项16MiB及
累计MaxTranscodedBytes限制；这不是编码器输出流限额、进程RSS或事务流保证。

新21种规范化资源用Pillow和Java原样读取均与手工RGBA逐字节一致，是**新输出**验收，
不是原五项失败已修复。原图/规范化22页PDF实际Do的RGB及SMask独立核验；native只对
代表性第2页以68×36像素比较，字节一致，不扩称全部22页native实测。另做23页编辑、
45页合并和中文3页模板/Composite实例。坏CRC、未支持解释chunk、
重复CLI选项、已有目标均拒绝。示例及重放见
[png-normalization](../samples/documents/png-normalization/README.md)。

旧视觉失败/原门槛、签名NOT_VERIFIED、复杂整形、Windows/macOS、GUI/HTML、PDF/UA
和广泛互操作未验保留；整体视觉没有全通过。14模块/570Java源码映射不作功能完成率。
本地保存，不推送、不部署。
