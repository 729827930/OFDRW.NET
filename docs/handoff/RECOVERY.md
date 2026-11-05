# 代码恢复、证据、磁盘和推送

## 当前交接保留策略

**当前可用恢复基础是Git源码/历史、入库的小型Fixtures/生成器/样例/许可和紧凑验证JSON。** 不要求每轮另存完整源码bundle、累计测试ZIP、展开恢复工作树或历史provider链。旧 [RECOVERY-CHAIN](../RECOVERY-CHAIN.md)、[RECOVERY-PROVIDERS](../RECOVERY-PROVIDERS.md) 是历史方案/格式说明，不是新机器启动步骤。

之前用户明确授权删除18个约1.42GB独有历史载荷，删除后那些历史归档/失败样例不能回放。它们不是当前构建、运行或最新必要测试的依赖。不能声称Git包含全部历史大体积证据，也不能在新克隆里强行调用缺组件的旧链。独有剩余文件不能因旧清理授权自动永久删除；先核实实际归属、作用与具体授权。

`artifacts/`、`bin/`、`obj/` 均被忽略。历史文档中的 `artifacts/...` 路径可能仅属于旧机器，甚至已删除。新交接入口的关键证据均直接链接到Git跟踪文件；旧路径只能作为历史记录。最新可复现所需源码、原始小型BMP/PNG/字体、生成器、测试类、独立探针、OFD/PDF样例及许可均已入库。无需上传旧SDK、NuGet缓存、用户Home、凭据、证书、受限内容或无关私人笔记。

## 开始/结束检查

```bash
git status --short
git log -3 --oneline
git remote -v
git branch --show-current
df -B1 . "${TMPDIR:-/tmp}"
```

保护未提交改动和未推送提交；不要 `reset --hard`、`clean -fdx` 或盲删 artifacts。需要试验恢复时只创建一个有明确生命周期的临时克隆，验证后释放；记录何时关闭、哪些文件保存在Git或可重建。校验失败就停止清理。未知占用目录、唯一资料、证书/认证、系统和无关项目均不碰；不探测已拒绝的进程信息。

原环境两盘各保留128MiB最低安全量，同时预估真实工作峰值；这不是128MiB就足够构建的承诺。新环境按实际磁盘/配额预检并留更合理余量。临时盘释放不能称持久盘扩容；分别记录开始/结束空闲、毛回收和净占用。当前大空间已恢复，无需继续执行旧低容量审计脚本。

## 每轮交付与正常推送

使用已存在的项目远程，先验证精确地址和分支。完成必要测试、独立证据和许可/敏感文件检查后提交源码及小型必要资料，不把整个artifacts加入Git。

```bash
git diff --check
git status --short
git remote get-url origin           # 应为 https://github.com/729827930/OFDRW.NET.git
git branch --show-current           # 应为 main
git fetch origin main
git merge-base --is-ancestor origin/main HEAD
# 若返回非0，先审查分叉并正常整合，不能force。
git push origin main
git fetch origin main
git rev-parse HEAD origin/main      # 两行应一致
git status --short
```

推送失败就保留本地提交并报告目标、原因和状态，不声称已远程备份。结果不确定先只读核对，不能盲目重复写入。权限拒绝不能换渠道绕过。此项目授权不适用于其他项目；无部署、Release/NuGet发布、改认证/仓库权限许可。

## 维护证据

为每项功能保留：具体支持/拒绝范围、源码提交、可复现输入及生成器、测试入口、实际结果/失败、参考版本、许可。只跑受影响回归和必要全套，不以测试/批次计数衡量完成率。`git show <commit>:<path>`的字节读回可验证代码保存；它不等于运行恢复、二进制复现或所有历史材料仍存在。需要其中哪一种证明就执行哪一种并分别报告。
