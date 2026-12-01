namespace Engine;

public static class Program
{
    public static void Main(string[] args)
    {
        string? capturePath = args.Length > 0 ? args[0] : null;
        bool rayTracedCapture = !(args.Length > 1
            && string.Equals(args[1], "raster", StringComparison.OrdinalIgnoreCase));
        EngineApp.Run(capturePath, rayTracedCapture);
    }
}
