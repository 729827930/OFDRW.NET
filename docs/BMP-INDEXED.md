# 索引 BMP 图像

有界解码现在接受 Windows 40 字节 BITMAPINFOHEADER、BI_RGB 的1/4/8位
索引 BMP，适用于黑白扫描件和调色板图像。与已有24位 BGR、32位不透明
BGRX 共用 `BmpDecoder`，没有增加运行时依赖、目录扫描或外部下载。

`biClrUsed=0`要求完整的2^bits色表，否则使用显式1..2^bits个RGBQUAD；
蓝/绿/红转换为不透明RGBA，reserved必须0，不推断透明度。`biClrImportant`
只检查不超过色表，不会删色、重排或量化。1位先高位、4位先高半字节，8位
直接索引；正高度bottom-up、负高度top-down，行按DWORD对齐。尾部未用位及
行padding不产生像素，未用位/字节内容不参与调色板范围检查。

色表必须紧邻DIB，像素紧邻色表，长度和biSizeImage严格匹配（BI_RGB允许0）。
色表截断、越界索引、非法色数/重要色数、非零reserved和字节/像素/工作预算
不足明确拒绝。输入最多32MiB、4Mi像素、默认64Mi工作单位；工作仍为输入
长度加4×像素数，先准入再遍历调色板/分配RGBA，不代表精确CPU或RSS上限。
调用方可进一步降低现有 `BmpDecodeLimits`。不支持RLE、16位、CORE/V4/V5、
BITFIELDS、ICC、间隙、尾随数据或色表Alpha扩展；不静默按其他格式解码。

现有 Writer 注册、原生渲染、PDF、SVG、Flow 图片/表格、图片转OFD共享新解码。
直接Writer资源保留原BMP；ImageConverter沿原策略显式归一化PNG并保留输入/
存储格式与摘要。VectorCanvas直接图片仍要求PNG；可先明确归一化，不能将
本项描述成Canvas直接BMP、OCR、可搜索扫描件或脱敏。语义拒绝在流写入前；
最终调用方流I/O错误仍可能有部分输出，文件仍按原无覆盖提交。

依据固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：
`ofdrw-reader/src/main/java/org/ofdrw/reader/ResourceManage.java#getImage`
对非JBIG2资源调用 `ImageIO.read`；本项为纯.NET的有界适配，没有运行完整
Java OFD读取器。调色板、位序和行序依据
[Microsoft BITMAPINFOHEADER](https://learn.microsoft.com/en-us/previous-versions/dd183376(v=vs.85))、
[BITMAPINFO](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-bitmapinfo)；
reserved语义依据[RGBQUAD](https://learn.microsoft.com/en-us/windows/win32/api/wingdi/ns-wingdi-rgbquad)。
说明与实现独立撰写，没有复制平台源码。

验证入口 `scripts/acceptance_bmp_indexed.py`：原始bit-string解码、Pillow、
实际JDK ImageIO及发布CLI四方检查；pypdf读取PDF原始图像流，比较索引图与
独立RGB24控制的原生/PDF/SVG，并覆盖模板、嵌套Composite、仿射/反射裁剪、
编辑/合并与中文多页重复表头。样例与命令见
[indexed-bmp](../samples/documents/indexed-bmp/README.md)。相同后端输入控制零差
不等于原生/PDF/SVG相互零差；已有视觉失败、原门槛和参考版本归因保持。
Windows/macOS、GUI/HTML、PDF/UA、广泛互操作及完整ImageIO/API/模块等价未验。
签名NOT_VERIFIED不等于密码学验签，完整移植仍未完成；本轮不推送、不部署。
