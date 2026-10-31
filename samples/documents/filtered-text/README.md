# 按对象筛选源文字

源OFD复用[plain-text/source.ofd](../plain-text/source.ofd)的7页自生成中文表单，不另复制字体。MIT代码/自生成内容，字体OFL见tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt，实际第三方来源见项目NOTICE；无个人数据。

```sh
python3 -B scripts/replay_filtered_text_sample.py --published /absolute/published --dotnet-root /workspace/.toolchains/dotnet --work-dir /absolute/new/sample
```

4命令/4原始输出哈希：all.txt为完整源code；selected.txt选择对象4和11；ordered.txt按2/1/2页输出；empty.txt无匹配对象，为0字节。CLI `export-text source.ofd new.txt --objects 4,11`；可加`--document N`，页号一基，文件不覆盖。样例在已验Linux/.NET10下可重放，完整边界见docs/INCREMENT-85.md。

API以`new TextExportOptions{Filter=(text,code)=>条件?code.Text:null}`设置可信回调。null/ASCII trim空结果丢弃，其余字符串原样返回；不等同可见字形/OCR/脱敏，不修改原OFD。filter受每Reader累计128次查询限制，原普通导出页选择仍最多1000。原图片零差差异保持false；Windows/macOS/GUI/PDFUA未验，完整移植未完成。
