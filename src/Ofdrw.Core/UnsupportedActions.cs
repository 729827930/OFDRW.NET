namespace Ofdrw.Core;

/// <summary>One well-formed object action this bounded port does not execute or export. It is recorded
/// for inspection and preservation checks only; automatic events and GotoA/Sound/Movie/page PO/DO
/// have no execution, navigation or PDF/SVG output in this port.</summary>
public sealed record OfdUnsupportedAction(OfdId ObjectId,string OwnerKind,string Kind,string? Event=null);
