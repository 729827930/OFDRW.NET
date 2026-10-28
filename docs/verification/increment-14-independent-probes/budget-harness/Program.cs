using System.Reflection;
using System.Text.Json;
using Ofdrw.Graphics;
using Ofdrw.Reader;
var output=Path.GetFullPath(args[0]);using var reader=OfdReader.Open(args[1]);var flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;var type=typeof(PageRasterizer);var stateType=type.GetNestedType("PageState",BindingFlags.NonPublic)!;var canvasType=type.GetNestedType("Canvas",BindingFlags.NonPublic)!;var state=stateType.GetConstructors(flags).Single().Invoke([reader,1,0,400*300*64/32]);var pixels=new byte[400*300*64*3];var result=new byte[400*300*3];var rows=new List<object>();
long Field(string name)=>Convert.ToInt64(stateType.GetField(name,flags)!.GetValue(state));
for(int pass=1;pass<=4;pass++){
 string? error=null;try{var canvas=canvasType.GetConstructors(flags).Single().Invoke([state,400,300,0,0,400,300,pixels]);canvasType.GetMethod("Draw",flags)!.Invoke(canvas,[result]);}catch(TargetInvocationException e){error=e.InnerException?.Message??e.Message;}
 rows.Add(new{pass,cumulativeWork=Field("Work"),cumulativeSegments=Field("Segments"),cumulativeIntersections=Field("Intersections"),error});if(error!=null)break;
}
File.WriteAllText(Path.Combine(output,"four-pass-budget-estimate.json"),JsonSerializer.Serialize(new{scope="Test-only reflection against frozen13privatePageState/Canvas. Four repeated legacy joint draws share state/cache/budgets and buffer; cost estimate only, not unimplemented phased sampler correctness/work proof.",passes=rows,hardCaps=new{work=64*1024*1024,segments=200000,intersections=2000000}},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(rows));
