# 全量迁移执行队列（自管理）

维护方式：每个自动轮次只做一个条目，按 P0→P2 顺序；开工前先做最小复现与上游语义核对，完成后更新交接/证据并推送。`Pending 358` 不是未实现计数（部分已由现有通用模型覆盖），禁止按文件数虚报进度；模块状态保持 `Partial/Pending` 直到真实行为与独立验收等价。

## P0（下一批，真实文档高影响）

| 编号 | 内容 | 状态 | 证据/入口 |
|---|---|---|---|
| C2 | Stamp 注释静态外观 + `Annot.Subtype/Parameters` 有界保留 | **完成（255）** | `docs/STAMP-ANNOTATIONS.md`、`docs/verification/increment-255-stamp-annotations.json` |
| C1 | 直接宿主对象单个 CLICK `URI` 外部动作：读取/检查/PDF `/URI` 链接输出；GotoA/Sound/Movie/PO/DO/多动作仍拒绝；不执行不联网 | **完成（256）** | `src/Ofdrw.Core/ObjectLinks.cs`、`docs/INCREMENT-27.md` |
| C7 | 非 Goto 动作只读容错（下一轮 257）：GotoA/Sound/Movie/页面 PO/DO 至少不因页面加载整体抛错（只读报告，不执行不导出） | 待做 | [URI-ACTIONS.md](../URI-ACTIONS.md)、`ObjectLinks.cs:12-23,55` |
| C3 | 表格表头 RowSpan（下一轮 258） + split 模式正文 RowSpan/MinimumHeight（整组迁移，保持 Whole 字节） | 待做 | `src/Ofdrw.Layout/FlowDocument.cs:199-203`、`docs/MULTI-ROW-HEADERS.md` |
| C4 | 253 多源簇的 region（下一轮 259）/逐字符坐标保守子集（只返回整簇命中，不把输出字形间距冒充源坐标） | 待做 | `src/Ofdrw.Reader/TextRegions.cs:81-82`、`docs/OVERLAP-CLUSTER-TEXT.md` |
| C5 | OFD-A 预检引用闭包/自包含深度 | **完成（260，24规则）** | `src/Ofdrw.Tool/OfdArchivePreflight.cs`、`docs/INCREMENT-105.md` |
| C8 | `Extensions`/`Versions` 有界读取与保留（不解释扩展业务） | 待做 | `docs/inventory`、`src/Ofdrw.Core` |

## P1（核心能力缺口）

归档转换器 handler 子集；`gm` ASN.1/SES v1/v4/v5 + X.509证书 + SM3/SHA/SM4/SM2 已知答案（285/286/287已交付SES v1/v4/v5只读结构解析、288已交付X.509证书只读结构解析、289已交付SM4分组密码原语KAT、290已交付SM2-with-SM3签名/验签原语KAT+OpenSSL互操作、291已交付SM2加密C1C3C2原语KAT+OpenSSL互操作、292已交付ASN.1 SM2Cipher(GB/T 35276)结构封装KAT+OpenSSL互操作、293已交付GB/T 35275 SignedData/ContentInfo只读结构解析KAT+OpenSSL CMS互操作、294已交付GB/T 35275 SignedData写入路径(逐字节复现293 KAT+独立Python重算)、295已交付GB/T 35275 SignedData验证容器(签名/摘要一致性,SM3+SM2验签+OpenSSL SM2互操作,非证书信任)、296已交付GB/T 35275 SignedData签名生产容器(GBT35275DSContainer.sign主约定,SM3+SM2签名+raw→DER桥接+OpenSSL双向互操作,合成私钥非证书信任)、297已交付SES v4/v5电子印章/签章写入路径(逐字节复现286/287只读KAT+独立Python重算,纯结构非密码学)，SES v1写入(只读模型有损)/SM2密钥交换/证书链/信任/CRL/OCSP/完整OFD文档签名流程(SignedValue/SignedInfo XML读写/印章外观/签名包写入)/带信任真实文档验签仍缺）；`sign` 签名/验证容器接口（293已交付SignedData/ContentInfo只读结构解析、294已交付SignedData写入路径、295已交付SignedData验证容器(签名/摘要一致性非证书信任,不碰私钥)、296已交付SignedData签名生产容器(GBT35275DSContainer.sign主约定,调用方合成私钥签名生产非证书信任,与290 Sm2Signature.Sign一致)，完整OFD文档签名流程(SignedValue/SignedInfo XML读写/印章外观/签名包写入)与证书链信任验签仍缺）；`crypto` 文档加解密分阶段（289已交付SM4/CBC/PKCS7原语、290已交付SM2签名原语、291已交付SM2加密C1C3C2裸原语、292已交付SM2Cipher ASN.1结构封装（纯结构层非文档容器）、298已交付OFD FEK包装/解包密码原语(口令SM3-KDF+SM4-CBC 1.1.1/证书SM2+SM2Cipher DER 1.1.2,原样组合289/291/292原语不变,独立Python重算+OpenSSL双向互操作,OfdFekUserInfo内存载体非XML,userCert不透明不解析)、299已交付decryptseed.dat密钥描述XML结构读写(DecyptSeed/UserInfo/ExtendParams/Parameter,组合OfdXml+298 FEK载体桥接,独立Python规范XML逐字节重算+xml.etree重解析,纯结构层非容器不做密码学)、300已交付Encryptions.xml解密入口描述符XML结构读写(Encryptions/EncryptInfo/Provider/Parameters/Parameter,组合OfdXml,独立Python规范XML逐字节重算+xml.etree重解析,纯结构层非容器不做密码学)、301已交付entriesmap.dat明密文映射表XML结构读写(EncryptEntries/EncryptEntry,组合OfdXml,独立Python规范XML逐字节重算+xml.etree重解析,纯结构层非容器不做密码学,属性值逐字携带不Trim无MaxId)、302已交付OFDEncryptor/OFDDecryptor文档加解密容器编排(`OfdDocumentCrypto`组合289/298/299/300/301与OfdPackage/OfdPackageBuilder,实现SM4-CBC包加密/多用户1.1.1与1.1.2/链式Relative多层/每条目DecryptSeedLoc覆盖/只读Inspect/CLI encrypt-ofd,decrypt-ofd,inspect-encrypted-ofd,独立Python+OpenSSL 3.5.9双向验证)，OFD加密完整性保护(`GMProtectSigner`/`OFDIntegrity`/`ProtectSigner`)与证书信任校验仍缺）；PDF 输入转换（L；284已交付仅文本最小子集，图形/图像/字体/加密/版式重建仍缺）；字体子集化与系统发现（L，禁静默 fallback）；JBIG2/JPEG2000/CMYK JPEG 等有界编解码；真实电子签章外观 C6（L，需合法样例与格式/许可证据）；reader 关键词位置模型 API。

## P2（决策/环境）
| N1 | 跨目录发布二进制位级可复现性调查（PathMap/PDB/编译器路径影响） | 待调查（267发现23/27不同） | [FRESH-CLONE.md](../FRESH-CLONE.md) |



`pkg` Java 父子容器 API；`layout` 完整引擎策略；`graphics2d`/`gv`/`full` 聚合模块决策；`tool` 低层合并 API；平台与历史视觉失败（依赖 Linux 渲染器，`BLOCKED-BY-ENV`，不得无新假设重跑）；迁移清单/backlog 维护。

## 每轮固定流程

1. `git status`/`git log`/交接文档核对，保护未提交内容；
2. 选一项，写最小复现并保留原始输入/失败判定（失败不许抹除或改阈值）；
3. 实现真实行为 + 上限/原子拒绝；新测试（专项 4–8 项）+ 受影响回归；
4. 全套独立测试程序 + `dotnet publish` + 空 PATH CLI + `scripts/acceptance.py`；必要时新增独立 Python 验收脚本；
5. 更新 `HANDOFF.md`、`STATUS.md`、`KNOWN-ISSUES.md`、`NEXT-AI.md`、范围文档与验证 JSON；
6. 提交、正常快进推送 `origin/main`，fetch/API 核对；失败保留本地提交并如实报告。

## 约束

- 不虚称完成、不改冻结失败/阈值、不强推、不部署/发包、不读真实私钥与无关业务数据；
- Windows 本机可用的独立工具：Python 3.12 + FontTools 4.61.1 + Pillow 12.3.0、Java 21、PowerShell；Linux 专属渲染器（Poppler/RSVG/Cairo/HarfBuzz）本轮未验；
- 生成文档跨平台字节约定见 `docs/handoff/windows-cold-start.json`，不要回改。
