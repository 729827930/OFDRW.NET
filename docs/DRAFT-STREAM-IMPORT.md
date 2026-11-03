# 把调用方输入流写入包草稿

`MutableDirectory.PutPartFromStream(name, input, maxBytes)` 将调用方持有的可读流
从当前位置读至 EOF，新增或替换一个直接子文件，并返回 `DraftPartImport` 的
Location、实际字节数、SHA256。适用于管道、网络层已交付的流或不可寻址的流；
库不会自行联网、取URL、执行内容、寻址、回卷或关闭输入流。

```csharp
var draft = reader.CreatePackageDraft(); // unsigned + unrestricted admission
var directory = draft.GetMutableDirectory("Doc_0/Res");
using var input = File.OpenRead("caller-owned.png");
var receipt = directory.PutPartFromStream("image-2.png", input, maxBytes: 1024 * 1024);
draft.Flush("new.ofd");
```

原有 span 版 PutPart 的方法名、返回链式调用、快照和输出格式保持；新方法用
不同名字，避免旧 `default` 等调用发生重载歧义。

## 范围与失败

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3` 的
`ofdrw-pkg/.../container/VirtualContainer.java`：`addRaw` 和 `putFile(InputStream)`
从当前输入位置复制原字节、覆盖旧目标，输入由调用方关闭；空输入保留空文件。
本轮实际编译这份原类，用短读流验证成功字节、空输入、所有权及读取中断。
上游读取中断会留下目标前缀，本草稿实现采用更严格的“完整读取后提交”，
**错误行为不宣称全等价**。不实现提取式文件容器、活 XML 缓存或局部 flush。

- 目标是现有草稿目录的一个直接子文件，不能把路径/URI当文件名。既有目录、
  碰撞、条目数、名称、深度和 UTF16 检查在读取输入前完成。
- 有效上限为调用方 cap、16MiB/part、64MiB/草稿剩余额度的最小值。替换时扣除
  旧目标后计算额度；上限为0仍允许空流。最多读取有效上限加1字节，以检测超限。
- 不访问 Length、Position、Seek；正确处理短读。按 .NET Stream 契约，Read
  返回0表示EOF。同步读取不提供超时/取消或任意调用方代码的执行时限保证。
- 原始字节和 SHA 在暂存完成后一次提交。读取、参数、预算失败保留原草稿；
  已消耗的输入位置及调用方回调的外部副作用不能回滚。输入从不由这个API关闭。
- 输入属性/Read 回调期间，同一个 builder 的新旧修改入口均拒绝重入；原有
  只读访问保持。不是线程安全、多线程事务或全应用副作用隔离保证。
- 这是内存缓冲草稿，仍保留已有part和源ZIP缓存；暂存/最终快照也占内存，
  不宣称恒定内存。Flush最终流I/O错误仍可能部分输出；文件目标沿现有同父目录
  临时文件完成后移动，父目录需由调用方信任。

SHA仅标识实际字节，不是与可信摘要比较、认证、文件内容安全或密码学验签。
新载荷不被当XML或图片自动解析；替换活跃正文/资源可能破坏其引用或语义。
原始包API不保证签名/权限；OFD应使用 reader 的 CreatePackageDraft 入口，
它拒绝声明签名和受限文档。不能把这项能力说成通用安全编辑、脱敏或完整容器。

## CLI

```sh
Ofdrw.Cli import-part input.ofd Doc_0/Res image-2.png replacement.png new.ofd --max-bytes 1048576
cat replacement.png | Ofdrw.Cli import-part input.ofd Doc_0/Res image-2.png - new.ofd
```

目录必须已存在，根目录传 `""`。`-`表示stdin；文件命名为`-`时可显式写`./-`。
只能新增目标OFD，不覆盖已有文件。CLI先做 unsigned/unrestricted 草稿准入；
输出明确标记 RAW_DRAFT_IMPORT、arbitraryOFDGraphValidated=false、
fileContentSafetyChecked=false、NOT_VERIFIED，不扩充成格式有效性证明。

[中文两页样例和复现命令](../samples/documents/draft-stream/README.md)。独立验收
核对stdin/文件重复的ZIP字节、长度/SHA/CRC、全部未改part与空目录、中文PDF文字
和图像数据、原生/Cairo/Splash原门槛色心、编辑旋转/重复和五页合并。
失败测试包括读取异常/回调重入/超限/坏目标，所有既有视觉失败与未验平台保留。
局部色心及功能测试通过不等于整页视觉或完整模块验收；本轮不推送部署。
