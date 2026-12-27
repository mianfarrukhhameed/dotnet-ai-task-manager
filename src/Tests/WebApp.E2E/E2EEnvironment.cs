namespace Fistix.TaskManager.WebApp.E2E;

internal static class E2EEnvironment
{
    public static string BaseUrl =>
        Environment.GetEnvironmentVariable("E2E_BASE_URL")?.TrimEnd('/')
        ?? "https://localhost:5002";

    public static string ApiUrl =>
        Environment.GetEnvironmentVariable("E2E_API_URL")?.TrimEnd('/')
        ?? "https://localhost:5001";

    public static string? UserA => Environment.GetEnvironmentVariable("E2E_AUTH0_USER");
    public static string? PasswordA => Environment.GetEnvironmentVariable("E2E_AUTH0_PASSWORD");
    public static string? UserB => Environment.GetEnvironmentVariable("E2E_AUTH0_USER_B");
    public static string? PasswordB => Environment.GetEnvironmentVariable("E2E_AUTH0_PASSWORD_B");

    public static string AuthDirectory =>
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".auth");

    public static string StorageStateA => Path.GetFullPath(Path.Combine(AuthDirectory, "user-a.json"));
    public static string StorageStateB => Path.GetFullPath(Path.Combine(AuthDirectory, "user-b.json"));

    public static bool HasUserA =>
        !string.IsNullOrWhiteSpace(UserA) && !string.IsNullOrWhiteSpace(PasswordA);

    public static bool HasUserB =>
        !string.IsNullOrWhiteSpace(UserB) && !string.IsNullOrWhiteSpace(PasswordB);

    public static async Task<bool> IsReachableAsync(string url)
    {
        try
        {
            using var handler = new HttpClientHandler
            {
                ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
            };
            using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
            using var response = await client.GetAsync(url);
            return (int)response.StatusCode < 500;
        }
        catch
        {
            return false;
        }
    }
}
