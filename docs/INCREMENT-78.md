# Increment78：文档权限声明与安全变换准入

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的 `ofdrw-core/src/main/java/org/ofdrw/core/basicStructure/doc/permission/{CT_Permission,Print,ValidPeriod}.java` 是本轮依据。该切片填补原来完全拒绝 Permissions 的 reader/tool/converter 缺口；不是完成整个权限或安全模块。

`OfdPermissions` 是有界、不可变 XML 快照；`OfdDocument.Permissions`、`OfdReader.GetPermissions`、`FixedDocumentBuilder.Permissions` 提供读写。`OfdPermissionsEditor` 保留其他包成员原字节，支持在单个无签文档新增或修改声明、清除已有效无限制的声明。CLI `inspect-permissions` 支持明确一基文档号，`edit-permissions` 用严格小型 JSON；完整计划在打开源前验证。带签、多文档、未知根语义、附加文件别名 Document.xml 和资源超限明确拒绝。

原 Java 三个类实际编译运行28项，加12项 Unicode Copies 对照，不依赖 Java 服务。缺省/Java ASCII trim空的布尔值为 true，其他按 Boolean.parseBoolean 原串，`TRUE` 为真、` true ` 和 `1` 为假；Copies 缺省/ASCII空为 -1，负值无限制，支持 Java BMP 十进制数字和 ASCII 正负号，Int32 溢出、空白包裹、补充平面数字拒绝。日期采用有说明的严格子集：真实 `yyyy-MM-dd'T'HH:mm:ss` 本地整秒，无偏移，无 SMART 回滚或24时，不接受倒置范围；原 Java SMART 能把非法日期/24时归整，不宣称此项全等价。

XML 最多64节点、8192字符、深度4；严格已知 QName/属性、唯一字段、文本、Unicode。读取保留原 presence 和词法值，ToXml 返回隔离副本；不保证命名空间排版或 ZIP 整包字节不变。

保守准入只允许六个有效布尔值都 true、Printable true（若存在）且 Copies<0，以及 **ValidPeriod 节点不存在**。其余全部 Unsupported，绝不自动放宽声明；任何空有效期也拒绝转换。原生显示、PDF、选定源文字导出、页面/注释/附件/导航编辑、合并统一接入。全无限制声明在复制、旋转、合并时保留，PDF 按文档存于 `/OfdPermissionsN` Info XML，聚合最多1MiB；没有 `/Encrypt`。这不是 DRM、认证、OS 截图控制、打印计数或有效期执行；原始包/模型读取仍然可用，不是安全边界。

[中文4/5/9页及九条命令](../samples/documents/permissions/README.md)可复现。`scripts/acceptance_permissions.py` 独立读取 ZIP/XML 和 pypdf 的文本/附件/导航/权限元数据，比较18组原生与12组 Poppler/Cairo 同后端严格零差控制，包括注释+附件+导航组合；这些控制不能推导跨渲染器完全视觉相等。原始旧精度阈值和失败不改。附件 ID 冲突仍须显式处理，首轮组合重复同 ID 的测试确实拒绝；组合验收用无附件尾文档，未更改合并冲突策略。

旧 Seventh/TwentyFourth/TwentySixth 的空 Permissions 拒绝已被新能力替代：保留历史源码及证据，负例现在使用真正 Edit=false，新增空节点成功控制。不是把有效受限断言删掉凑通过。独立审查还发现并修正 pre-source plan 与 BMP Copies 词法两问题；独立消费者76 API控制及5 CLI失败控制实际通过。

整库仍未完成。14实际模块为0完整/7部分/7待做；570主Java源码映射中3个本轮新映射为Partial，总144Partial/426Pending/0Complete，不能换算成模块完成率。复杂限制执行、完整Java API、系统安全策略、签章、Windows/macOS/GUI/PDFUA和完整视觉互操作不在本轮已验范围。历史TIFF14、GIF20、PackBits Java13/Magick9、Splash等失败及各自已测版本归因继续保留。

验证入口：完整 solution build、standalone suite、`scripts/acceptance.py`、新权限 workflow/sample、独立消费者、`scripts/replay_recovery_regressions.py`、完整证据恢复和同提交 SDK10.0.403/Linux 27发布文件原字节一致。每个实际 SDK 调用均用 env42，禁开发证书生成、既有CLIHome；不操作证书或权限。具体运行结果和恢复哈希由本地封存报告记录，功能测试通过不等于旧视觉失败通过。
