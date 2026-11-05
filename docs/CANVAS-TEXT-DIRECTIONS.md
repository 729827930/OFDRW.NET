# Canvas 四向文字与字距

`SetTextDirection(readDirection, charDirection = 0)` 使显式字体的 `FillText` 支持0/90/180/270度阅读方向与字形方向的16种组合。`SetTextLetterSpacing(mm)` 设置字符标量之间的毫米字距，有限负值依固定上游夹到0；非有限值或绝对值大于1,000,000拒绝。Save/Restore及每个paint保存独立状态。默认0/0及零字距保留旧路径、原文及输出字节。

适用于中文竖排标签、旋转表头、反向阅读基线。按固定上游`TextMeasureTool.measureWithWith`的宽/高偏移、首字基线修正计算，Start/Left、Center、End/Right沿阅读轴对齐，180/270反转对齐位移符号。先在局部空间定位再应用CTM；不把字体旋转等同阅读方向。返回的Advance为阅读轴正向总长度，含相邻字距但无末尾字距；不是墨迹框。

```csharp
var font = new CanvasFontAsset("Caller licensed CJK", fontBytes);
var canvas = new VectorCanvas(new Box(0, 0, 100, 100));
canvas.SetTextDirection(90, 0).SetTextLetterSpacing(.5)
      .SetTextAlign(CanvasTextAlignment.Center)
      .FillText("中文测试", font, 4, 20, 50);
canvas.DrawTo(page);
```

仅显式字体的可打印Latin/Han标量；补充平面汉字按一个Unicode标量计数，固定Java原方法按UTF16 char计数，两者并非全面等价。不支持BiDi、marks、自动字体回退、竖排GSUB/vmtx、复杂整形、自动换行、字形墨迹对齐或合成粗斜体。原操作/字符/字体/工作预算保持，方向扩展额外计费，非零DeltaY按实际数字序列预算。失败不追加paint或字体，已接受的工作计费不退还。writer输出仍有既有资源分配/事务边界，不宣称完整Canvas或FontSetting移植。

固定上游 `cfff87a210109080fbdf2bdf4025da5c3a70d3a3`：
- `ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas/TextMeasureTool.java`、`MeasureBody.java`
- 同目录`DrawContext.fillText/textFloatFactor`及`FontSetting.setLetterSpacing/setReadDirection/setCharDirection`。

## 实际核验与复现

5专项及全套1649通过。独立参考直接编译上述固定Java测量源码（未修改），注入已知字体宽度的最小FontSetting测试替身，不调用AWT字体搜索：80方向/对齐组合一致。真实中文样例用FontTools读取嵌入字体宽度，32对象坐标、方向及Delta序列与Java一致。真实CLI创建/读取/转换/旋转/复制/合并；9PDF页原文检查、14组同后端Native或Cairo比较零差。旧151水平对齐OFD与冻结文件字节相同。

原Java方法使用的字体宽度来源由替身隔离，因此这不验证完整Java FontSetting/AWT字体加载。独立工具及主会话审查不是另一个AI审核。旧视觉失败未重跑或重新分类；同后端通过不等于Native/Cairo跨后端通过。冷启动、Windows/macOS、GUI、HTML、PDF/UA及广泛互操作仍未验证。

```
# SDK先按AGENTS.md / handoff/SETUP.md配置，显式禁用证书生成
python3 scripts/acceptance.py --work-dir /tmp/new-acceptance
python3 scripts/acceptance_canvas_directions.py \
  --published /tmp/new-acceptance/published \
  --matrix /tmp/new-acceptance/assets/canvas-directions/matrix.json \
  --upstream /path/to/pinned-ofdrw \
  --font tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf \
  --work-dir /tmp/new-direction-check --dotnet-root /path/to/dotnet
```

参考需要Java21编译器模块、FontTools、Pillow、pypdf、pdftocairo；不是BCL产品运行依赖。无需旧云盘、Maven、浏览器或网络。目录必须是新的；只清理自己已结束且有可重建证据的工作目录。
