using Ofdrw.Core;
namespace Ofdrw.Reader;
public sealed partial class OfdReader
{
    public OfdViewPreferences? GetViewPreferences(int documentIndex=0)=>GetDocument(documentIndex).ViewPreferences;
}
