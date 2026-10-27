#!/usr/bin/env python3
"""Reproducible, renamed OFL test subset. No font download or tool installation."""
import hashlib, json, pathlib, sys
import fontTools
from fontTools import subset
from fontTools.ttLib import TTFont
assert fontTools.__version__ == '4.61.1'
source=pathlib.Path(sys.argv[1]); license_path=pathlib.Path(sys.argv[2]); destination=pathlib.Path(sys.argv[3])
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert sha(source)=='2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b'
text='中文绘制测试你好世界排版轮廓，。'
options=subset.Options(); options.layout_features=['*']; options.name_IDs=['*']; options.name_legacy=True; options.name_languages=['*']; options.recalc_timestamp=False
font=TTFont(source,recalcTimestamp=False); sub=subset.Subsetter(options=options); sub.populate(unicodes=list(range(32,127))+list(map(ord,text))+[0xe9]); sub.subset(font)
for rec in font['name'].names:
 if rec.nameID in (1,4,6,16,17):
  names={1:'Ofdrw Test CJK',4:'Ofdrw Test CJK Regular',6:'OfdrwTestCJK-Regular',16:'Ofdrw Test CJK',17:'Regular'}
  rec.string=names[rec.nameID].encode(rec.getEncoding())
cff=font['CFF '].cff; cff.fontNames=['OfdrwTestCJK-Regular']; top=cff.topDictIndex[0]; top.FullName='Ofdrw Test CJK Regular'; top.FamilyName='Ofdrw Test CJK'
if hasattr(top,'FDArray'):
 for index,fd in enumerate(top.FDArray): fd.FontName='OfdrwTestCJK-Regular-FD'+str(index)
destination.mkdir(parents=True,exist_ok=True); target=destination/'OfdrwTestCJK-Regular.otf'; font.save(target)
(destination/'OFL.txt').write_bytes(license_path.read_bytes())
(destination/'COPYRIGHT.txt').write_text('Copyright 2014-2021 Adobe (http://www.adobe.com/).\nDerived test subset of Noto Sans CJK SC; renamed Ofdrw Test CJK.\nFont asset is SIL OFL 1.1, separately from the repository MIT code.\n',encoding='utf-8')
(destination/'provenance.json').write_text(json.dumps({'source_commit':'f8d157532fbfaeda587e826d4cd5b21a49186f7c','source_url':'https://raw.githubusercontent.com/notofonts/noto-cjk/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf','license_url':'https://raw.githubusercontent.com/notofonts/noto-cjk/f8d157532fbfaeda587e826d4cd5b21a49186f7c/Sans/LICENSE','source_sha256':sha(source),'license_sha256':sha(license_path),'derivative_sha256':sha(target),'fonttools_version':fontTools.__version__,'unicode_ranges':['U+0020-007E','U+00E9'],'additional_text':text,'glyph_count':len(font.getGlyphOrder()),'reproduce':'python3 scripts/reference/prepare_cjk_fixture.py <pinned-original.otf> <pinned-Sans-LICENSE> tests/Ofdrw.Tests/Fixtures/LicensedFonts'},ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
print(target, target.stat().st_size, sha(target))
