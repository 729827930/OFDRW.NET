#!/usr/bin/env python3
"""New renamed OFL subset for actual Chinese prose; original fixed source, no downloads."""
import pathlib,sys,json,hashlib
from fontTools import subset
from fontTools.ttLib import TTFont
import fontTools
assert fontTools.__version__=='4.61.1'
root=pathlib.Path(__file__).resolve().parents[2];source=pathlib.Path(sys.argv[1]);license=pathlib.Path(sys.argv[2]);dest=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(source)=='2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b'
assert sha(license)=='6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2'
text=(root/'samples/Ofdrw.Cli/Assets/layout-sample.txt').read_text()+'编号内容说明项目示例表格分页结束中文测试，。（）【】《》！？；：、你好世界．［］｛｝｟｠ｶﾞﾡﾾ'
options=subset.Options();options.layout_features=['*'];options.name_IDs=['*'];options.name_legacy=True;options.name_languages=['*'];options.recalc_timestamp=False
font=TTFont(source,recalcTimestamp=False);s=subset.Subsetter(options=options);s.populate(unicodes=list(range(32,127))+[160]+list(map(ord,text)));s.subset(font)
names={1:'Ofdrw Layout CJK',4:'Ofdrw Layout CJK Regular',6:'OfdrwLayoutCJK-Regular',16:'Ofdrw Layout CJK',17:'Regular'}
for rec in font['name'].names:
 if rec.nameID in names:rec.string=names[rec.nameID].encode(rec.getEncoding())
cff=font['CFF '].cff;cff.fontNames=['OfdrwLayoutCJK-Regular'];top=cff.topDictIndex[0];top.FullName='Ofdrw Layout CJK Regular';top.FamilyName='Ofdrw Layout CJK'
if hasattr(top,'FDArray'):
 for i,fd in enumerate(top.FDArray):fd.FontName='OfdrwLayoutCJK-Regular-FD'+str(i)
dest.mkdir(parents=True,exist_ok=True);target=dest/'OfdrwLayoutCJK-Regular.otf';font.save(target)
(dest/'OFL.txt').write_bytes(license.read_bytes());(dest/'COPYRIGHT.txt').write_text('Copyright 2014-2021 Adobe (http://www.adobe.com/).\nRenamed Noto Sans CJK SC derivative: Ofdrw Layout CJK; SIL OFL1.1, separate from code MIT.\n')
old=json.loads((root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/provenance.json').read_text());old.update({'derivative_sha256':sha(target),'unicode_ranges':['U+0020-007E','U+00A0'],'additional_text':text,'glyph_count':len(font.getGlyphOrder()),'reproduce':'python3 scripts/reference/prepare_layout_fixture.py <pinned-original.otf> <pinned-Sans-LICENSE>','derivative_name':'Ofdrw Layout CJK'})
(dest/'provenance.json').write_text(json.dumps(old,ensure_ascii=False,indent=2)+'\n');print(target,target.stat().st_size,sha(target))
