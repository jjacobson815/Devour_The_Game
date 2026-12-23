using System.Runtime.Versioning;

[assembly: SupportedOSPlatform("browser")]

namespace Accretion.WebWasm;

public static class Program
{
    public static void Main()
    {
        // Entry point intentionally idle; browser JS invokes [JSExport] methods on WebSimBridge.
    }
}
