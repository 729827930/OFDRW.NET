# PNG透明裁剪与跨渲染器差异调查

本轮调查第145批的原始输入和零差判定，不增加产品功能、改变坐标/采样或修改
C#运行时。**确认修复的产品缺陷为0；原Java裁剪失败和四个全页失败全部保留。**
独立控制收窄了原因范围，不能据此宣布全面兼容或全视觉通过。

## Java裁剪：复制与合成是不同操作

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/DrawContext.java:603–614`
创建空的 `TYPE_INT_ARGB` 图，再用 `Graphics2D.drawImage` 裁剪。第145批已实际
编译并执行原方法；本轮另以公共API控制操作，不复制JDK内部实现。

同一6×4输入、同一(1,1,3,2)源框，在本环境Java 21.0.12.1中：

|操作|相对源RGBA直接裁剪的不同通道 / 最大差|
|---|---:|
|逐像素getRGB/setRGB、getSubimage、显式AlphaComposite.Src|各0 / 0|
|默认SRC_OVER、预乘目标缓冲的SRC_OVER|各9 / 255|

默认SRC_OVER结果与原上游方法的原失败输出逐像素相同：6个通道是alpha=0处
隐藏RGB归零，另3个是非零alpha的RGB差1。因此不是源框索引取错；当前.NET API
声明的完整RGBA复制语义也没有被这个控制推翻。原上游透明裁剪RGBA等价仍失败。

额外65536像素的alpha/颜色遍历证明SRC仍完整保留RGBA，SRC_OVER改变97920个
RGBA通道且alpha没有改变。简单8位预乘/反预乘近似模型有966个通道不吻合，
不能把原六样本的吻合推广成JDK内部量化算法证明，更不能推广所有Java版本。

## 四个原始全页零差判定

原始中文两页OFD、PDF、PNG与原门槛没有改写。原生与默认PDF后端的400×360比较：

|页面|后端|不同通道 / 最大差|原零差通过|
|---|---|---:|---|
|1|Cairo|5861 / 29|否|
|2|Cairo|2289 / 21|否|
|1|Splash|12632 / 222|否|
|2|Splash|4002 / 187|否|

从原OFD只删除指定绘制对象，保持资源、坐标、样式和页面不变，分别重放标题、
非文字、仅图片和仅路径控制；不是用这些控制替换原验收文档。

- 页2 Cairo的全部2289通道/max21来自中文标题；图片区域逐像素一致。标题的可见
  PDF内容是Glyph矢量Form，并非把差异简单归为字体hinting。原生曲线离散和
  PDF路径覆盖之间的具体数值原因未全部定位。
- 页1去掉标题后Cairo仍3572/max29、Splash仍10412/max222；页2去掉标题后
  Splash仍1782/max187。去掉底色/路径会改变合成，不能将所有控制计数机械相加。
- 页1原坐标(136,144)的独立Fraction几何与8×8样本参考，源单元命中数为
  (0,1):16、(1,0):8、(1,1):40，按原127对象Alpha覆盖蓝底后得到(113,82,142)，
  与原生相同；Cairo为(134,78,113)，与该点中心源单元的合成吻合。此结论只限
  这个原始点，没有证明所有不同像素都由相同机制产生。
- 页1原坐标(256,229)在恢复状态后的整图内部，Splash提前进入下一源行。
  独立手写PDF控制保留原MediaBox和毫米→PDF矩阵；RGB/带SMask、直接Image/
  隔离Form四种组合都复现该行界现象。整数像素域的对应控制没有提前换行，
  Cairo两种坐标域也没有该现象。隔离组和SMask不是必要原因；仅证明已测位置
  对坐标表达敏感，尚无后端源码证明其唯一内部根因。没有删除产品透明组，
  没有挪毫米坐标，也没有用控制的像素坐标替换产品输出。

因此目前没有证据支持安全修改裁剪器、CTM或PDF透明组。本轮没有把后端复现
当作产品免检，也没有把仍失败项目标绿；完整跨后端视觉兼容仍未解决。

## 可复现实验与继承证据

`tests/reference/canvas_image_diagnostics.py` 使用显式指定的已验收发布CLI，
生成5份对象分层文档、20组全页比较、8份手写PDF的16次渲染，以及Java公共API
和数值控制。固定输入来自 `samples/documents/canvas-images`。

```sh
python3 -B tests/reference/canvas_image_diagnostics.py \
  --out /tmp/a-new-private-diagnostic-directory \
  --published-cli /absolute/path/to/validated/published/Ofdrw.Cli \
  --publication-manifest /absolute/path/to/preserved/publication-files.json \
  --original-java-crop /absolute/path/to/preserved/original-java-crop.png
```

需要既有 `/usr/bin/java` 的compiler模块、Pillow、pypdf、pdftocairo和pdftoppm，
不下载工具。CLI必须以已保留的27文件清单在运行前后全部逐字节哈希绑定，不能
只凭apphost本体的哈希识别程序集。它不是SDK构建入口，不安装证书或修改CLI
Home。`--reuse`不重生成控制文件，但仍写本次diagnostic-report.json，不是只读
命令；`--strict-visual-gate`明确以exit1保留原零差失败。默认exit0
表示控制关系断言成立，**不表示全页视觉通过**。

本轮无C#或构建配置变化：第145批实跑的1162项测试、23项发布检查、中文模板/
编辑/合并及同提交/SDK10.0.403/Linux的27文件原字节复现证据明确继承，未冒充
本轮重跑或新提交跨平台复现。新增诊断脚本需实际重放，并从本轮源码bundle全新
恢复重放核对；使用原已验收CLI为外部前提，不等于恢复整个历史机器或工具链。

14个模块仍0完整/9部分/5未开始，570个主源码文件映射仍208部分/362待迁移，
不是功能完成率。旧视觉失败、签名NOT_VERIFIED非密码学验签、复杂整形缺口和
Windows/macOS、GUI/HTML、PDF/UA及广泛互操作未验边界不变。不推送、不部署。
