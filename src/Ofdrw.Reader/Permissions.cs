using Ofdrw.Core;
namespace Ofdrw.Reader;
public sealed partial class OfdReader
{
    /// <summary>Read the immutable declaration without claiming DRM or restricting raw package access.</summary>
    public OfdPermissions? GetPermissions(int documentIndex=0)=>GetDocument(documentIndex).Permissions;
    public void RequireUnrestrictedPermissions(int documentIndex,string operation)=>GetPermissions(documentIndex)?.RequireUnrestricted(operation);
}
