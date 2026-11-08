# 新环境启动、构建和测试

以下是从仓库根目录执行的 Linux/Bash 路线。已验证的具体冷克隆结果在 [cold-start.json](cold-start.json)；Windows x64 的完整冷克隆、构建、全套测试、publish、空 PATH CLI 与 `scripts/acceptance.py` 已在 2026-11-08 实际执行，结果见 [windows-cold-start.json](windows-cold-start.json)。macOS 尚无本次实测，不能把 CI 配置矩阵当平台通过。

## 本次冷克隆的实际结果

已从已提交源码用 `git clone --no-local` 建立独立克隆；没有复制旧 artifacts、bin/obj 或 CLI Home。新脚本下 `dotnet --version` 为10.0.403，但首次 `dotnet build` 在 NuGet 初始化中失败：`NuGet-Migrations` 命名互斥锁尝试在 `/home/agent/.dotnet/corefx/Runtime/SharedMemory` 下创建目录，返回 `EROFS`。该动作已停止，没有改权限、改互斥锁路径或提权重试；**新Home的构建、全套测试和publish尚未通过**。继续该项需要正常受支持且用户目录可写的SDK环境，不能绕过当前限制。以下命令是接续步骤，不是本次全部通过的声明。

新Home下两项应用探针已经实际执行，但输入是原环境已成功构建的发布文件：RLE功能通过/严格5项失败，kern功能通过/严格4项失败。它们证明探针不再硬编码旧Home，不能代替冷启动SDK验收。完整条件、结果和发布文件哈希见 [cold-start.json](cold-start.json)。

## 所需环境

- Git；**.NET SDK 10.0.403**。`global.json` 禁止版本滚动，`Directory.Build.props` 为 `net10.0`、警告视为错误、确定性构建。运行发布程序需.NET10运行时；当前实测10.0.14。SDK的获取/安装由新环境按正常权限处理，本仓库不内置SDK。
- 产品项目仅使用 .NET 库和仓库项目引用，没有 `PackageReference`。`NuGet.Config` 清空包源，restore不会使用用户订阅源。SDK本身须包含目标框架包，不能因错误便删除NuGet限制或访问私人feed。
- 核心构建/测试不要求Python、Java、浏览器或上游Java工作树。字体和小型测试输入已经跟踪；不必下载系统字体。
- 独立参考验收额外用 Python3、FontTools4.61.1、Pillow12.3.0；最新BMP/字距探针还用 pypdf6.10.0、Java21.0.12.1（BMP）、HarfBuzz10.2.0（字距）、Poppler `pdftocairo`、librsvg/Cairo等系统库。它们是**可选测试工具，不是产品运行依赖**。新版本需单独记录差异，不能默认等价或把缺工具记成通过。普通 `scripts/acceptance.py` 只要求上述固定FontTools/Pillow，不需要这些额外渲染器。

## Windows（2026-11-08 首次实测）

Windows 路线与 Linux 等价，命令在 PowerShell 中执行；完整结果、哈希和限制见 [windows-cold-start.json](windows-cold-start.json)。

1. **固定 SDK 10.0.403**：`global.json` 不允许版本滚动。系统未安装该版本时，用官方脚本把它装到被 Git 忽略的本地目录，不改 `global.json`、不做机器级安装、不提权：

   ```powershell
   Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile artifacts\tools\dotnet-install.ps1
   & .\artifacts\tools\dotnet-install.ps1 -Version 10.0.403 -InstallDir "$PWD\artifacts\dotnet-sdk" -NoPath
   $env:PATH = "$PWD\artifacts\dotnet-sdk;$env:PATH"
   dotnet --version                    # 必须是10.0.403
   ```

2. **隔离环境**：若执行策略禁止脚本，只在本进程放开后加载 Windows 版 `scripts/dev-env.ps1`。它导出与 `dev-env.sh` 相同的 `DOTNET_GENERATE_ASPNET_CERTIFICATE=false`、遥测关闭、`DOTNET_CLI_HOME`、`OFDRW_TEST_ASSET_DIR`（Windows 不使用 `XDG_DATA_HOME`，仅为对齐保留），并创建被忽略的目录；已显式配置的值不会被替换：

   ```powershell
   Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
   . .\scripts\dev-env.ps1
   ```

3. **构建、测试、发布**：入口与 Linux 相同。

   ```powershell
   dotnet build OFDRW.NET.sln -c Release --nologo
   dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
   dotnet publish samples/Ofdrw.Cli -c Release --no-restore --self-contained false -o artifacts\published
   ```

4. **跨平台字节约定**：PDF 内容流固定 LF、SVG 序列化固定 LF、ZIP 中央目录固定提交参考中的 Unix 元数据（`0x0314`、文件 `0x81A40000`、目录 `0x41ED0000`）以及固定时间戳。`samples/documents/**/*.svg` 与 `src/Ofdrw.Font/Licenses/**` 在 `.gitattributes` 中按字节引用检出，避免 Windows 换行改写提交字节。因此同输入生成的 OFD/PDF/SVG/PNG/BMP/JPEG 在各平台的字节相同（随机 DocID 等显式非确定输入除外）；**程序集/PDB/`Ofdrw.Cli.exe`/`deps.json` 是平台构建产物，不作跨平台字节等价声明**。

5. **独立验收**：Windows 实测组合为 Python 3.12.10 + FontTools 4.61.1 + Pillow 12.3.0，以下命令通过（23 项检查）：

   ```powershell
   python scripts/acceptance.py --dotnet "$PWD\artifacts\dotnet-sdk\dotnet.exe" --work-dir "$PWD\artifacts\acceptance-win"
   ```

   Poppler/RSVG/Cairo/HarfBuzz/Java 等 Linux 侧渲染对照本轮未在 Windows 上运行；既有跨后端视觉失败与 `NOT_VERIFIED` 边界保持，不能用本机通过替代。

## 冷启动

先以用户正常仓库权限取得代码；不在命令里写令牌：

```bash
git clone https://github.com/729827930/OFDRW.NET.git
cd OFDRW.NET
git status --short
git log -1 --oneline
source scripts/dev-env.sh
dotnet --version                    # 必须是10.0.403
dotnet build OFDRW.NET.sln -c Release --nologo
dotnet run --project tests/Ofdrw.Tests -c Release --no-build -- artifacts/test-results.xml
```

`dev-env.sh` 不安装工具、不操作证书、不调用SDK；设置 `DOTNET_GENERATE_ASPNET_CERTIFICATE=false` 和关闭遥测，默认将 CLI Home、XDG 数据、测试资产放在本克隆的忽略目录 `artifacts/`。已经明确设置的 Home/XDG/测试目录会保留，不会被脚本替换。不得使用 `DOTNET_SKIP_FIRST_TIME_EXPERIENCE` 代替禁用证书生成。原管理工作树仍沿原env42及既有Home运行；新克隆不用复制 `/tmp/ofdrw-env42.sh` 或任何旧证书、凭据、SDK缓存。

如果继承了失效的旧路径，应在**新克隆的独立shell**中明确选择新的本地目录；不要在原环境中清空或替换正在使用的Home：

```bash
export DOTNET_CLI_HOME="$PWD/artifacts/dotnet-home"
export XDG_DATA_HOME="$PWD/artifacts/xdg-data"
export OFDRW_TEST_ASSET_DIR="$PWD/artifacts/test-assets"
source scripts/dev-env.sh
```

测试入口是独立可执行程序，**`dotnet test` 不是本仓库套件入口**。小范围迭代可筛选确切类名，最终仍跑受影响回归；不改阈值：

```bash
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/rle-tests.xml --class RleBmpTests
dotnet run --project tests/Ofdrw.Tests -c Release -- artifacts/kern-tests.xml --class LegacyKernTests
```

## 发布CLI与独立验收

本地publish只是产生测试文件，不是部署或发包：

```bash
dotnet publish samples/Ofdrw.Cli -c Release --no-restore --self-contained false -o artifacts/published
# 在克隆根目录运行以下CLI时，输出必须尚不存在：
dotnet artifacts/published/Ofdrw.Cli.dll inspect samples/documents/rle-bmp/source.ofd
dotnet artifacts/published/Ofdrw.Cli.dll convert-pdf samples/documents/rle-bmp/source.ofd artifacts/rle.pdf
dotnet artifacts/published/Ofdrw.Cli.dll render samples/documents/rle-bmp/source.ofd 1 160 120 artifacts/rle.png
```

普通本地验收会自己构建、跑全套、publish，再在空PATH中运行CLI。`--work-dir` 必须是新目录；不要重复覆盖旧证据：

```bash
python3 scripts/acceptance.py --work-dir "$PWD/artifacts/acceptance-new"
# DOTNET_ROOT应是实际安装目录，例如包含dotnet可执行文件及shared子目录的根。
# 设置为新机器的真实安装目录，不抄旧云机路径。
python3 scripts/acceptance_rle_bmp.py \
  --published "$PWD/artifacts/acceptance-new/published" \
  --assets "$PWD/artifacts/acceptance-new/assets" \
  --work-dir "$PWD/artifacts/rle-probe-new" --dotnet-root "$DOTNET_ROOT"
python3 scripts/acceptance_legacy_kern.py \
  --published "$PWD/artifacts/acceptance-new/published" \
  --assets "$PWD/artifacts/acceptance-new/assets" \
  --work-dir "$PWD/artifacts/kern-probe-new" --dotnet-root "$DOTNET_ROOT"
```

BMP/legacy kern两个探针已解除旧CLI Home路径绑定，仍强制禁生成证书和绝对Home。其严格独立判定在已测参考版本下预期退出1；必须读取JSON区分产品流程完成与参考差异，不能将exit1自动忽略。更早的历史脚本可能仍含旧路径或依赖本地材料，先读脚本参数和对应文档，不批量运行整个 scripts 目录。

固定工具版本是记录实测条件，不是用户必须获得某种订阅；新机器缺工具时先做BCL构建/测试并明确剩余未验。安装或网络被拒就停止相应动作，不提权或更换接口绕过。

当前新增UVS探针使用相同环境、发布目录和资产参数：

```bash
python3 scripts/acceptance_variation_cmap.py \
  --published "$PWD/artifacts/acceptance-new/published" \
  --assets "$PWD/artifacts/acceptance-new/assets" \
  --work-dir "$PWD/artifacts/uvs-probe-new" --dotnet-root "$DOTNET_ROOT"
```

在记录的Linux版本组合下本探针exit0；这不改变BMP/legacy kern保留的exit1，也不解决新Home SDK初始化阻塞。

段落UVS使用相同参数，输入资产由完整测试程序或VariationFlowTests生成：

```bash
python3 scripts/acceptance_variation_flow.py \
  --published "$PWD/artifacts/acceptance-new/published" \
  --assets "$PWD/artifacts/acceptance-new/assets" \
  --work-dir "$PWD/artifacts/uvs-flow-probe-new" --dotnet-root "$DOTNET_ROOT"
```

记录环境下exit0，检查FontTools度量、中文两页、原文、旋转合并和同后端像素。该脚本不调用SDK、不绑定旧CLI Home路径；需要已有可用发布文件及显式禁证书生成。原环境通过不代替冷构建。

多页扫描件的独立验收使用同一构建产物和参数：

```bash
python3 scripts/acceptance_tiff_documents.py \
  --published "$PWD/artifacts/acceptance-new/published" \
  --assets "$PWD/artifacts/acceptance-new/assets" \
  --work-dir "$PWD/artifacts/tiff-documents-probe-new" --dotnet-root "$DOTNET_ROOT"
```

本轮记录组合exit0；Pillow/libTIFF、pypdf、RSVG和Poppler仅用于独立检查，产品不依赖它们。不因此改判历史Pillow/HarfBuzz失败或冷启动阻塞。
