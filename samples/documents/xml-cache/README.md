# 中文活XML缓存样例

`source.ofd` 是虚构两页中文表单。`updated.ofd` 通过guarded CreatePackageDraft和显式活XML缓存修改标题、第一页正文及字号/显式DeltaX；未变页面、资源和字体部件保留原字节。`updated.pdf` 与 `preview.png` 是实际输出。OFL中文子集许可见OFL.txt/COPYRIGHT.txt；无真实业务或个人资料。

`initial-spacing-failure.ofd/pdf` 保留首轮示例：Size从4改6但DeltaX仍为4，pypdf（实际版本见证据）提取为“中 文 表 单”，原严格正文比较失败。后续修正调用方把DeltaX同步为6，不是缓存引擎自动排版，也不改变原失败文件。具体pypdf版本以[紧凑记录](../../../docs/verification/increment-222-xml-cache.json)为准。

测试类XmlCacheTests.Workflow可再生旋转及合并样例；独立脚本从原包构造预期XML修改，并检查原始部件和显示。命令见[功能文档](../../../docs/LIVE-XML-CACHE.md)。历史与跨平台未验边界不变。
