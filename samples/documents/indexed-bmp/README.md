# 索引BMP中文样例

本目录为程序自生成测试文档，非用户业务数据。8个BMP涵盖1/4/8位、正/负
行序、完整与短色表；非黑白默认色表也必须保留其实际RGB。没有新增字体、
外部图片或运行时依赖。生成的图像/计划/代码沿仓库MIT；OFD内嵌现有
`Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf`，受本目录原样保留的OFL.txt、
COPYRIGHT.txt约束，不把该字体归为MIT。

- `indexed-bmp.ofd`：两页中文页眉、共享模板、嵌套Composite、剪切/反射与裁剪。
- `indexed-bmp-control.ofd`：同一内容改用独立RGB24控制，图像像素必须相同。
- `indexed-bmp-refused.ofd`：非零RGBQUAD reserved故意错误，渲染/导出必须拒绝。
- `source.pdf`、`page-1/2.svg`、`page-1/2.png`：发布CLI实际输出。
- `table.ofd`、`table.pdf`、`table-input.json`：三页中文表格、图片单元格及重复表头。

已有发布CLI示例（新目标，不覆盖）：

```sh
Ofdrw.Cli decode-bmp indexed-1-bottom.bmp decoded.png
Ofdrw.Cli convert-pdf indexed-bmp.ofd result.pdf
Ofdrw.Cli render indexed-bmp.ofd 1 200 160 preview.png
Ofdrw.Cli export-svg indexed-bmp.ofd 1 2 page.svg
Ofdrw.Cli layout-table table-input.json rebuilt-table.ofd /absolute/path/to/OfdrwLayoutCJK-Regular.otf --image indexed-1-bottom.bmp --image indexed-8-short.bmp
```

若从源码运行，先source `/tmp/ofdrw-env42.sh`，显式保留
`DOTNET_GENERATE_ASPNET_CERTIFICATE=false`及既有CLI Home；完整独立验证入口为
`scripts/acceptance_bmp_indexed.py`，输入由 `BmpIndexedTests`生成。
新图像共用同后端对照：2页Native与2页Cairo均0通道差/容差0；PDF/SVG原字节
与RGB24控制一致，PDF原图像流也与独立palette查表一致。不是跨后端零差保证。
已有视觉失败、复杂文字/签章及平台未验保持；无OCR、脱敏、RLE或调色板Alpha。
完整移植未完成，本轮仅本地保存，不推送、不部署。
