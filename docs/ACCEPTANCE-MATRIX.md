# 平台与互操作验收矩阵

本轮不新增 API，只把第 256–265 轮的真实能力用**已发布产物**在 Windows 隔离环境做一次可复现的交叉验收。

## 环境

- Windows 11 x64；隔离 .NET SDK 10.0.403；`dotnet publish` 框架依赖产物（非自包含）。
- 每次运行使用独立 `HOME`/`USERPROFILE`/`TMP`/`DOTNET_CLI_HOME` 与**空 PATH**；仅显式 `DOTNET_ROOT` 指向隔离 SDK；禁用证书生成与遥测。
- 同一脚本在独立 `run-1`/`run-2` 目录各执行一遍，逐项比较生成文件/JSON 输出的 SHA256，任何差异即失败。

## 覆盖矩阵（29 项命令 × 2 次运行）

| 能力组 | 命令与校验 |
|---|---|
| URI 动作（256） | `convert-pdf` 与提交 `flat.pdf` 字节一致；`export-svg --omit-object-links` 与 `omitted.svg` 一致；`inspect-links` JSON 数组 |
| Stamp 注释（255） | `convert-pdf --flatten-annotations` 与 `flat.pdf` 一致；两页 `export-svg --flatten-annotations` 与提交 SVG 一致 |
| Extensions/Versions（261） | `convert-pdf/export-svg --omit-document-extensions` 与提交字节一致；`export-html --omit-document-extensions` 输出完整 HTML |
| 表头 RowSpan（258） | `convert-pdf` 与 `source.pdf`、`export-svg` 与 `page-1.svg` 一致 |
| 多源簇区域（259） | `convert-pdf` 与 `source.pdf` 一致 |
| 非 Goto/URI 动作（257） | `convert-pdf` 与 `flat.pdf`、默认 `export-svg` 与 `page-1.svg` 一致 |
| 多源簇文本（253）/多行表头（250） | `convert-pdf` 分别与 `overlap-cluster-text/source.pdf`、`multi-header-table/source.pdf` 一致 |
| OFD-A 引用闭包（260） | `inspect-archive --rules REFERENCE_CLOSURE`：clean=Passed(0)、broken=Violated(2)、orphan=Warning(0) |
| 签名链诊断（262/263） | `inspect-signature-chains` 3 签名/深度 0,1,2/NOT_VERIFIED；extra 字段摘要存在；broken Relative 退出 1；`inspect-signatures` 3 条 |
| 摘要链（264/265） | `compare-signature-reference-digests` 成功=匹配/NOT_VERIFIED，mismatch=退出2/false，broken Relative=退出1，多文档选 2 成功、alias/越界=退出1 |

## 独立校验

- 19 个输入 OFD 用 Python 标准库复核 ZIP CRC（`testzip`）并解析全部 XML 部件；
- 生成 PDF 检查 `%PDF-` 头与 `/Type /Page` 数量；SVG 解析根元素；HTML 检查完整文档；JSON 检查规则状态/签名状态/链深/签名数；
- 25 个生成输出逐字节与已提交参考比对，且两次隔离运行哈希一致；
- 不使用项目自身 reader 推断互操作，不访问网络，不部署/发包，不读取无关数据。

## 限制

只覆盖上表列出的能力组与 Windows x64；Linux 专属渲染器（Poppler/RSVG/Cairo/HarfBuzz）、GUI、PDF/UA、完整签名验证、加密/归档全一致性仍未验证。矩阵通过不代表任意真实文档或任意平台通过，也不提升模块/源码完成率。
