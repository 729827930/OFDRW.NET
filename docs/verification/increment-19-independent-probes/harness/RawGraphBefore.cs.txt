using Ofdrw.Reader;using System.Text.Json;
var result=new Dictionary<string,object?>();using(var r=OfdReader.Open(args[0],resourceLimits:new(MaxDefinitionVisits:1))){try{result["annotations"]=r.GetAnnotations().Count;result["accepted"]=true;}catch(Exception e){result["accepted"]=false;result["exception"]=e.GetType().Name;result["message"]=e.Message;}result["usage"]=r.ResourceUsage;}
Console.WriteLine(JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
