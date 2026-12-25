using WifiManager.App.Services;
using WifiManager.Core;

namespace WifiManager.App.Tests;

internal sealed class FakeUser : IUserInteraction
{
    /// <summary>Các lần nhập mật khẩu sẽ trả lời; hết thì coi như bấm Hủy.</summary>
    public Queue<string> Passwords { get; } = new();

    public List<string?> PromptErrors { get; } = [];

    public List<(string Title, bool IsError)> Notifications { get; } = [];

    public bool Confirm { get; set; }

    public Task<ConnectRequest?> AskConnectAsync(AccessPoint accessPoint, string? error)
    {
        PromptErrors.Add(error);
        return Task.FromResult(Passwords.TryDequeue(out var password) ? new ConnectRequest(password, true) : null);
    }

    public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(Confirm);

    public void Notify(string title, string message, bool isError = false) => Notifications.Add((title, isError));

    public void OpenSettings(string uri) => throw new InvalidOperationException(uri);
}

internal sealed class FakeRevealer(bool approve) : IPasswordRevealer
{
    public List<string> Requests { get; } = [];

    public Task<bool> RevealAsync(Guid interfaceId, string profileName)
    {
        Requests.Add(profileName);
        return Task.FromResult(approve);
    }
}

internal sealed class FakeProbe(params double?[] latencies) : ILatencyProbe
{
    private int _next;

    public int Calls => _next;

    public Task<(bool Sent, double? Milliseconds)> MeasureAsync(Guid interfaceId) =>
        Task.FromResult((true, latencies[_next++ % latencies.Length]));
}
