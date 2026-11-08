# 全新克隆冷启动验收（Windows）

本轮不新增 API，只验证**已推送树在全新克隆中自包含可构建/测试/发布/验收**。

## 过程

1. `git clone --depth 1 --branch main https://github.com/729827930/OFDRW.NET.git D:\work\cold-267`，克隆提交 `027105f6d841064176f4d36e5d956fe4c2bcc9ec`，与 `origin/main` 一致；不含原工作树的 `artifacts/`、`bin/`、`obj/` 或 CLI Home。
2. 尝试在克隆内用官方 `dotnet-install.ps1` 安装 SDK 10.0.403；下载/安装进程超过 20 分钟无进展后取消（网络到构建资产站点受限）。**回退**：使用本机既有隔离 SDK `D:\work\OFDRW.NET\artifacts\dotnet-sdk`（10.0.403，`dotnet --version` 通过）。这是本轮的限制：SDK 引导未在克隆内独立完成。
3. 在克隆内 source 仓库跟踪的 `scripts/dev-env.ps1`，设置克隆内 `DOTNET_CLI_HOME`/测试资产目录/`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`，执行 build、全套测试、publish、平台矩阵与常规 acceptance；Python 使用本机 Python 3.12 + FontTools 4.61.1 + Pillow 12.3.0。

## 结果

| 步骤 | 结果 |
|---|---|
| 冷构建 | 退出 0，0 警告 0 错误，10.01s，Restore 无用户源 |
| 全套测试 | **1882/1882 通过**，53.72s |
| 发布 | 27 文件；Licenses 与 Linux 253 记录一致（`045d2ad6…` NOTICE、`fd91fde8…` APACHE） |
| 平台矩阵 | **58/58 检查通过**，29 命令 × 2 运行，19 输入 OFD，25 输出/次 |
| 常规 acceptance | 23/23 通过；文档输出与提交参考逐字节一致 |

## 发现的限制（已记录为已知问题）

- 克隆内官方 SDK 下载/安装超时（网络受限），本轮使用既有隔离 SDK 回退，未完成“克隆内独立 SDK 引导”的最后一步。
- 同一源码在**不同根目录**构建的发布二进制并非逐字节一致：27 个发布文件中 23 个（DLL/PDB/exe）与主工作树同提交产物不同，4 个 Licenses 文件一致；而 CLI **生成的文档/PDF/SVG 输出**仍与提交参考逐字节一致。跨目录二进制可复现性（PathMap/PDB 路径影响）需单独调查，不得在未解决前宣称跨目录二进制复现。
- 仅 Windows x64；Linux/macOS、Linux 专属渲染器、GUI、PDF/UA 与完整签名验证仍未验证。

## 判定

已推送树在全新克隆中可仅依赖跟踪文件完成构建、测试、发布与全部矩阵/acceptance；实现自包含性通过。本轮为验证增量，模块/源码完成率不变（0/9/5、0/212/358）。
