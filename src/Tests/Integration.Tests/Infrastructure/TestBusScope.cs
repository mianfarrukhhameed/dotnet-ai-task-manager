namespace Fistix.TaskManager.Integration.Tests.Infrastructure;

internal static class TestBusScope
{
    private static readonly AsyncLocal<string?> Prefix = new();

    public static string CurrentPrefix => Prefix.Value ?? "itest";

    public static void Begin() => Prefix.Value = "t" + Guid.NewGuid().ToString("N")[..10];

    public static void End() => Prefix.Value = null;
}
