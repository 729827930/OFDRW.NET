#!/usr/bin/env python3
"""Separate integer-mode conversion from PNG16 decoding; preserve original strict comparisons.
No product or Pillow files are changed. Original PNGs and expected pixels remain immutable.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,struct
from pathlib import Path
from PIL import Image,__version__ as pillow_version
p=argparse.ArgumentParser();p.add_argument('--samples',type=Path,required=True);p.add_argument('--raw-reference-dir',type=Path,required=True);p.add_argument('--previous-report',type=Path,required=True);p.add_argument('--work-dir',type=Path,required=True);a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False)
h=lambda b:hashlib.sha256(b).hexdigest();report=dict(pillowVersion=pillow_version,originalComparisons=[],decomposition=[],controls=[],alignedGrayReferences=[],productDefectEstablished=False,allPNGFormatsVerified=False,referenceInputsChanged=False)
try:
 # Exhaust all65536 unsigned values in both endian integer modes, WITHOUT a PNG parser.
 words=list(range(65536));model=bytes(v for word in words for v in(min(word,255),)*3+(255,));upper=bytes(v for word in words for v in(word>>8,)*3+(255,))
 for mode,endian in [('I;16','<'),('I;16B','>')]:
  raw=struct.pack(endian+'65536H',*words);im=Image.frombytes(mode,(256,256),raw);assert list(im.getdata())==words;converted=im.convert('RGBA').tobytes();assert converted==model
  report['controls'].append(dict(name='PNG-free full U16 domain '+mode,count=65536,rawSHA256=h(raw),rgbaSHA256=h(converted),exactClampModelMatched=True,highBytePolicyDifferentPixels=sum(converted[i]!=upper[i]for i in range(0,len(converted),4))))
 # A full16-bit key and its high-byte key on identical RGB8 pixels cannot recover [0,255].
 key=(0x12ab,0x34cd,0x56ef);hi=tuple(v>>8 for v in key);rgb=Image.new('RGB',(2,1));rgb.putdata([hi,hi]);rgb.info['transparency']=key;full=rgb.convert('RGBA');rgb.info['transparency']=hi;shifted=rgb.convert('RGBA');full_alpha=[full.getpixel((i,0))[3]for i in range(2)];shifted_alpha=[shifted.getpixel((i,0))[3]for i in range(2)];assert full_alpha==[255,255]and shifted_alpha==[0,0]
 report['controls'].append(dict(name='PNG-free RGB8 key metadata cannot reconstruct original different low bytes',originalRedWords=[4779,4780],RGB8=[list(hi),list(hi)],fullWordKeyAlpha=full_alpha,incorrectShiftedKeyAlpha=shifted_alpha,requiredOriginalWordAlpha=[0,255],bothNaiveReferencesRejected=True))
 for mode,endian in [('I;16','<'),('I;16B','>')]:
  im=Image.frombytes(mode,(2,1),struct.pack(endian+'2H',4779,4780));im.info['transparency']=4779;pixels=list(im.convert('RGBA').getdata());report['controls'].append(dict(name='PNG-free gray key '+mode,actualRGBA=[list(v)for v in pixels],requiredUpperRGBA=[[18,18,18,0],[18,18,18,255]],matchesOriginalObservedSurface=pixels==[(255,255,255,255)]*2));assert pixels==[(255,255,255,255)]*2
 previous=json.loads(a.previous_report.read_text());old={x['label']:x for x in previous['pillowSurfaceObservations']}
 for row in previous['rawReferences']:
  label=row['label'];src=a.samples/(label+'.png');before=src.read_bytes();raw=(a.raw_reference_dir/(label+'.rgba64be')).read_bytes();assert h(raw)==row['rawRGBA64Sha256'];expected=raw[::2];typ=int(label.split('-')[1])
  with Image.open(src)as im:
   mode=im.mode;trns=im.info.get('transparency');surface=im.convert('RGBA');actual=surface.tobytes();d=[abs(x-y)for x,y in zip(expected,actual)];observation=dict(label=label+' Pillow convertRGBA',differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0);assert observation==old[observation['label']];report['originalComparisons'].append(observation)
   rgb_diff=sum(expected[i]!=actual[i]for i in range(len(expected))if i%4!=3);alpha_diff=sum(expected[i]!=actual[i]for i in range(3,len(expected),4));report['decomposition'].append(dict(label=label,sourceMode=mode,originalTransparency=trns,rgbDifferentChannels=rgb_diff,alphaDifferentPixels=alpha_diff,firstObservedRGBA=list(actual[:4]),firstRequiredUpperRGBA=list(expected[:4])))
   if typ==0:
    values=list(im.getdata());assert values==list(struct.unpack('>'+'H'*(len(raw)//2),raw))[::4];aligned=bytes(v for value in values for v in(value>>8,)*3+((0 if value==trns else 255),));assert aligned==expected;Image.frombytes('RGBA',im.size,aligned).save(w/(label+'-aligned-raw.png'));report['alignedGrayReferences'].append(dict(label=label,exact=True,scope='Explicit raw16-word + original key, then declared high-byte policy; distinct from original convertRGBA surface.'))
   surface.save(w/(label+'-original-surface.png'))
  assert src.read_bytes()==before
 failed=[v for v in report['originalComparisons']if v['differentChannels']];assert len(failed)==6
 report.update(originalSixFailuresUnchanged=True,originalStrictSurfacePassed=False,classification='Observed default Pillow integer-mode/surface conversion is not the declared high-byte PNG16 display normalization. Gray mismatch reproduced for every U16 value without PNG; key mismatches reproduce without PNG, and shifting the key is independently rejected. Raw16 words/full-word keys remain necessary. No confirmed .NET pixel defect in these six cases; not proof of arbitrary PNG/Pillow/C implementation correctness.',passed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(dict(diagnosisPassed=report['passed'],unchangedOriginalFailures=6,fullDomainControls=2,grayAlignedReferences=4)))
