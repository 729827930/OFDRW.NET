"""Independent owned no-font PDF source-over controls. Test-only pypdf; no product runtime dependency."""
from pypdf import PdfWriter
from pypdf.generic import DictionaryObject,NameObject,NumberObject,FloatObject,ArrayObject,DecodedStreamObject,BooleanObject

def write_controls(work):
 for mode in ['body','plain','soft','hard','outside-group','inside-group']:
  writer=PdfWriter();writer.pdf_header="%PDF-1.7";page=writer.add_blank_page(width=100,height=100);res=DictionaryObject();page[NameObject('/Resources')]=res
  alpha=DictionaryObject({NameObject('/Type'):NameObject('/ExtGState'),NameObject('/ca'):FloatObject(160/255)});states=DictionaryObject({NameObject('/A'):writer._add_object(alpha)});res[NameObject('/ExtGState')]=states
  mask=DecodedStreamObject();mask.set_data(b'1 g 0 0 100 100 re f\n');mask.update({NameObject('/Type'):NameObject('/XObject'),NameObject('/Subtype'):NameObject('/Form'),NameObject('/BBox'):ArrayObject(map(NumberObject,[0,0,100,100])),NameObject('/Group'):DictionaryObject({NameObject('/S'):NameObject('/Transparency'),NameObject('/CS'):NameObject('/DeviceGray'),NameObject('/I'):BooleanObject(True)})})
  states[NameObject('/M')]=writer._add_object(DictionaryObject({NameObject('/SMask'):DictionaryObject({NameObject('/S'):NameObject('/Alpha'),NameObject('/G'):writer._add_object(mask)})}))
  states[NameObject('/B')]=writer._add_object(DictionaryObject({NameObject('/ca'):FloatObject(150/255)}))
  content='q /B gs 0.0392156862745098 0.0784313725490196 0.11764705882352941 rg 0 0 100 100 re f Q\n0 0 0 rg 0 0 m 100 33.37 l 0 100 l h f\n'
  if mode in ['outside-group','inside-group']:
   form=DecodedStreamObject();form.set_data((('/A gs 'if mode=='inside-group'else'')+'0.9411764705882353 0.39215686274509803 0.0784313725490196 rg 0 0 100 100 re f').encode());form.update({NameObject('/Type'):NameObject('/XObject'),NameObject('/Subtype'):NameObject('/Form'),NameObject('/BBox'):ArrayObject(map(NumberObject,[0,0,100,100])),NameObject('/Group'):DictionaryObject({NameObject('/S'):NameObject('/Transparency'),NameObject('/CS'):NameObject('/DeviceRGB'),NameObject('/I'):BooleanObject(True)}),NameObject('/Resources'):DictionaryObject({NameObject('/ExtGState'):states})});res[NameObject('/XObject')]=DictionaryObject({NameObject('/X'):writer._add_object(form)});content+='q '+('/A gs 'if mode=='outside-group'else'')+'/X Do Q\n'
  elif mode!='body':content+='q\n'+('/M gs\n'if mode=='soft'else'0 0 100 100 re W n\n'if mode=='hard'else'')+'/A gs 0.9411764705882353 0.39215686274509803 0.0784313725490196 rg 0 0 100 100 re f Q\n'
  stream=DecodedStreamObject();stream.set_data(content.encode());page[NameObject('/Contents')]=writer._add_object(stream)
  with open(work/(mode+'.pdf'),'wb')as f:writer.write(f)
