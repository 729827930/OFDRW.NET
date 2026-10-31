using System.Security.Cryptography;
using System.Text.Json;
using Ofdrw.Imaging;
var assembly=typeof(TiffDecoder).Assembly.Location;
var rows=new List<object>();
foreach(var file in File.ReadAllLines(args[0])) {
 try {var b=File.ReadAllBytes(file);var d=TiffDecoder.Decode(b);bool exact=true,below=false,mutate=true;
 if(args[1]=="budgets") {exact=TiffDecoder.Decode(b,new(MaxWork:d.WorkUnits)).Rgba.SequenceEqual(d.Rgba);try{TiffDecoder.Decode(b,new(MaxWork:d.WorkUnits-1));}catch(InvalidDataException){below=true;}var snapshot=b.ToArray();d.Rgba.AsSpan().Clear();mutate=b.SequenceEqual(snapshot);d=TiffDecoder.Decode(b);}
 rows.Add(new{file,passed=true,d.Width,d.Height,d.WorkUnits,rgba=Convert.ToHexString(d.Rgba),exactBudget=exact,belowBudgetRefused=below,callerBytesUnchanged=mutate});
 }catch(Exception e){rows.Add(new{file,passed=false,error=e.GetType().Name});}
}
Console.WriteLine(JsonSerializer.Serialize(new{assemblySHA256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly))),rows}));
