namespace KoikatuMCP.Services;

/// <summary>
/// Raised when KKStudioSocket answers with {"type":"error","code":"...","message":"..."} instead of
/// a typed success payload, so original tools surface the plugin's error code instead of a JSON
/// deserialization failure.
/// </summary>
public class StudioCommandException : Exception
{
    public string? Code { get; }

    public StudioCommandException(string? code, string message)
        : base(string.IsNullOrEmpty(code) ? message : $"{code}: {message}")
    {
        Code = code;
    }
}
