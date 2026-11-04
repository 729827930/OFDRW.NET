using System.Runtime.CompilerServices;

// Converter already depends on Graphics. Share the bounded source-space pen
// implementation internally; this does not create a public stroke API.
[assembly: InternalsVisibleTo("Ofdrw.Converter")]
