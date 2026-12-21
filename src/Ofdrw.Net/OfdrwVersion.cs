using System.Reflection;

namespace Ofdrw.Net;

/// <summary>
/// Provides version and standard metadata for the unified <c>Ofdrw.Net</c> SDK package.
/// </summary>
public static class OfdrwVersion
{
    /// <summary>
    /// Gets the primary OFD specification targeted by this SDK.
    /// </summary>
    public const string OfdStandard = "GB/T 33190-2016";

    /// <summary>
    /// Gets the informational version of the <c>Ofdrw.Net</c> assembly.
    /// </summary>
    public static string InformationalVersion { get; } =
        typeof(OfdrwVersion).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(OfdrwVersion).Assembly.GetName().Version?.ToString()
        ?? "0.1.0";

    /// <summary>
    /// Gets the assembly file version of <c>Ofdrw.Net</c>.
    /// </summary>
    public static string AssemblyVersion { get; } =
        typeof(OfdrwVersion).Assembly.GetName().Version?.ToString() ?? "0.1.0.0";

    /// <summary>
    /// Gets the current .NET runtime description hosting this SDK.
    /// </summary>
    public static string RuntimeDescription =>
        System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
}
