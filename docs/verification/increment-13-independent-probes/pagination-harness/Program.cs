using System.Text.Json;
using Ofdrw.Core;
using Ofdrw.Layout;
using Ofdrw.Reader;
using Ofdrw.Writer;
using Ofdrw.Tool;
using Ofdrw.Converter;
var root=Path.GetFullPath(args[0]);var font=File.ReadAllBytes(args[1]);Directory.CreateDirectory(root);
var rng=new Random(120021);var reports=new List<object>();
foreach(var rich in new[]{false,true})
{
 int passed=0;var errors=new List<object>();
 for(int test=0;test<1200;test++)
 {
  var n=rng.Next(1,15);var sizes=Enumerable.Range(0,n).Select(_=>rich?1.5+rng.Next(1,7)*.5:3d).ToArray();var before=rng.Next(0,8)*.5;var orphans=rng.Next(1,6);var widows=rng.Next(1,6);var together=rng.Next(6)==0;var capacity=5+rng.Next(0,45)*.75;var prefix=rng.Next(2)==0;var after=rng.Next(0,5)*.5;
  FlowDocument Make(double h,int o,int w,bool k,double b,bool addPrefix)
  {
   var f=new FlowDocument(new(100,h+2,1,1,1,1));var id=f.AddFont("Owned OFL probe",font);
   if(addPrefix)f.AddParagraph("A",new(id,Size:2,After:after));
   var style=new ParagraphStyle(id,Size:3,Before:b,After:0,KeepTogether:k,OrphanLines:o,WidowLines:w);
   if(rich)f.AddRichParagraph(sizes.Select((s,i)=>new FlowSpan(i==n-1?"A":"A\n",Size:s)).ToArray(),style);else f.AddParagraph(string.Join('\n',Enumerable.Repeat("A",n)),style);return f;
  }
  var observed=Make(4998,1,1,false,0,false).Build().Lines.Select(l=>l.Height).ToArray();if(observed.Length!=n)throw new Exception("Calibration line count");
  var prefixHeight=prefix?new FlowDocument(new(100,100,1,1,1,1)):null;double initial=0;
  if(prefixHeight!=null){var id=prefixHeight.AddFont("Owned OFL probe",font);prefixHeight.AddParagraph("A",new(id,Size:2,After:after));initial=prefixHeight.Build().Lines.Single().Height+after;}
  var expected=new List<int>();var page=prefix?1:0;double used=initial;bool valid=true;
  bool Feasible(int at){if(at==n)return true;double sum=0;for(int end=at+1;end<=n;end++){sum+=observed[end-1];if(sum>capacity+1e-9)break;if(end==n){if(at==0||n-at>=widows)return true;}else if(end-at>=orphans&&Feasible(end))return true;}return false;}
  if(prefix&&initial-after>capacity+1e-9)valid=false;
  if(valid&&together){var total=before+observed.Sum();if(total>capacity+1e-9)valid=false;else{if(page==0||used+total>capacity+1e-9){page++;used=0;}expected.AddRange(Enumerable.Repeat(page,n));}}
  else if(valid)
  {
   if(before+observed[0]>capacity+1e-9)valid=false;
   else{if(page==0||used+before+observed[0]>capacity+1e-9){page++;used=0;}bool fresh=used<1e-9;used+=before;int at=0;
   while(at<n&&valid){double sum=0;int chosen=-1;for(int end=at+1;end<=n;end++){sum+=observed[end-1];if(used+sum>capacity+1e-9)break;if(end==n?(at==0||n-at>=widows):(end-at>=orphans&&Feasible(end)))chosen=end;}
    if(chosen<0){if(fresh){valid=false;break;}page++;used=at==0?before:0;fresh=true;continue;}
    for(int i=at;i<chosen;i++){expected.Add(page);used+=observed[i];}at=chosen;if(at<n){page++;used=0;fresh=true;}
   }}
  }
  try{var actual=Make(capacity,orphans,widows,together,before,prefix).Build();var got=actual.Lines.Where(l=>l.Block==(prefix?1:0)).Select(l=>l.Page).ToArray();if(!valid||!got.SequenceEqual(expected))errors.Add(new{test,n,capacity,before,orphans,widows,together,prefix,expected,got,valid});else passed++;}
  catch(NotSupportedException){if(valid)errors.Add(new{test,n,capacity,before,orphans,widows,together,prefix,expected,valid,error="UnexpectedUnsupported"});else passed++;}
 }
 var report=new{kind=rich?"rich":"plain",passed,mismatch=errors.Count,cases=1200,scope="Independent exhaustive suffix feasibility/page assignment using unconstrained measured line heights, not a second metrics implementation",errors};File.WriteAllText(Path.Combine(root,rich?"rich-pagination.json":"plain-pagination.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));reports.Add(report);
}
Console.WriteLine(JsonSerializer.Serialize(reports));
