using System.IO;
using System.Text.Json;
using CODGuard.Application;

namespace CODGuard.Infrastructure;

public sealed class JsonFileLog(string directory) : ILocalLog
{
    private readonly object gate = new();
    public void Info(string eventName) => Write("Information", eventName, null);
    public void Error(string eventName, Exception exception) => Write("Error", eventName, exception);

    private void Write(string level, string eventName, Exception? exception)
    {
        try
        {
            lock (gate)
            {
                Directory.CreateDirectory(directory);
                // Avoid recording contact details, paths, SQL parameters or exception messages.
                var entry = JsonSerializer.Serialize(new
                {
                    utc = DateTime.UtcNow, level, eventName,
                    errorType = exception?.GetType().FullName,
                    stack = exception?.StackTrace?.Split('\n').Select(line => line.Split(" in ")[0])
                });
                File.AppendAllText(Path.Combine(directory, $"codguard-{DateTime.UtcNow:yyyy-MM-dd}.jsonl"), entry + Environment.NewLine);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
