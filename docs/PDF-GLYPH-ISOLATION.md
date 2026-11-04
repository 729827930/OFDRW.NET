# 不透明可见字形的PDF表示兼容修复

第148版Canvas文字原OFD/PDF保持不变：Cairo正文/模板两页零差检查失败2234通道、
max148。第149版在原输入和400×360原零门槛下，当前导出两页Cairo、Splash均零差。
独立FontTools读同字体轮廓并手写PDF，不经OFD/.NET/Type3/search，也复现原非隔离
表示2273/max148；仅逐字形隔离后零差。支持范围限实际测过的pdftocairo25.03.0、
pdftoppm26.05.0/Linux组合；这是表示兼容改善，不是后端内部源码缺陷证明。

实现只改PdfFonts可见填充Glyph Form：当解析后的Fill颜色Alpha×对象Alpha恰为
255×255，增加隔离、非knockout、DeviceRGB的Transparency Group。每个字形仍
独立Do且仅一次compound fill；不将整run分组，不修改原BBox、路径、填充规则、
矩阵、外部SMask/clip或绘制顺序。描边文字和不可见Unicode搜索层保持原路径。
这不是OFD组透明度功能，也不引入硬裁剪或放大BBox来遮掩差异。

缓存身份包含字体对象、glyph ID和opaque状态。同字形可在不透明及半透明调用
间混用，不能把一种Form误用于另一种。总可见Form variant限制4096，不提高原
唯一轮廓或PDF对象/输出上限；新增字典和复制沿128Mi工作预算预收费。大型混用
可能比原单variant更早拒绝，不静默删字。输出流I/O仍可能部分输出，文件写入沿
既有完成Build后再原子安装，不承诺整个writer/流事务。

为何不把全部文字隔离：独立颜色×Alpha乘积控制中，全隔离给Cairo另添一个蓝色
量化差1。因此非opaque保留旧Form；当前修复后的绿色半透明ROI与旧PDF在两个
后端逐像素相同。独立精确Fraction预期[171,205,191]的旧Cairo[172,205,191]、
Splash[170,205,190]仍未零，原判定不改、不将其算通过。孔洞、裁剪外像素和两个
逐次Alpha128/255重叠glyph的127/63灰度内点均实测正确。

当前新样例PDF单独命名canvas-149.pdf，旧canvas.pdf、OFD和PNG保留；replay.json
明确当前参照及原文件SHA，原失败不会被新版本覆盖。新探针逐34次glyph Do核对
opaque选择，以字形路径/BBox哈希归一资源名后，页面内容的原数值、clip、alpha、
矩阵和搜索语句逐字串相等。原PDF实际渲染仍复现2234/max148，当前PDF使用同一
原门槛比较。Native、字体宽度/Unicode、模板、旋转编辑合并及旧功能仍须回归。

原PNG Java9/max255、其它跨后端/8ppm/旋转/字体/GIF/TIFF等失败和原门槛保留；
颜色量化及其它PDF输入没有全验收承诺。当前原页对旧图仅Cairo第一页2通道/max1变化，Splash两页均零差；不将此扩大为所有输入像素不变。签名NOT_VERIFIED不是验签，复杂整形、
Windows/macOS、GUI/HTML、PDF/UA及广泛互操作未验/未完。源码仍只在本地，
不推送部署。Adobe PDF1.7全文访问因代理403停止，未重试或改路；不将未读取的
规范/后端源码当作已证实的因果依据。结论来自保留原输入及独立实测控制。

未复制新第三方源码或增加包。代码沿根LICENSE，实际Apache来源NOTICE及CJK
字体OFL/COPYRIGHT/provenance分别保留；独立控制的轮廓来自同一许可字体。
14模块/570源码映射仍为部分能力清单，不是完成功能率。

第149版的旋转组合仍有限：当时90°/270° Cairo各1728通道/max3，180°零差；对应旧版3327/max191、3300/max159、2221/max158均未零。Native/Splash三角度均零差。新旋转门槛原值仍0，广泛strict探针完整报告后退出1；角度0的Canvas文字strict表示检查退出0。两者范围不能混同，原旋转OFD/旧PDF已按SHA冻结供全新恢复独立复现，不依赖旧版二进制。

第150版进一步[省略已证明几何冗余的矩形mask使用](PDF-RECTANGLE-CLIPS.md)，关闭这份输入90/270的边缘差异；旧失败不覆盖，全视觉仍未验收。
