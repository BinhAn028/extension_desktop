using WifiManager.Core;
using static WifiManager.Core.Tests.TestNetworks;

namespace WifiManager.Core.Tests;

public class WifiConnectorTests
{
    private const uint PskMismatch = 0x48014;
    private static readonly AccessPoint Home = Ap("Nhà", "10:AA:BB:CC:DD:01", 6);

    private readonly FakeWlanClient _client = new();

    private Task Connect(AccessPoint ap, string? password) =>
        new WifiConnector(_client).ConnectAsync(FakeWlanClient.InterfaceId, ap, password, autoConnect: true, TestContext.Current.CancellationToken);

    private ProfileDocument Existing(string password, ProfileScope scope = ProfileScope.AllUsers)
    {
        var document = new ProfileDocument(
            WlanProfileXml.Create(Home.Ssid, Home.ConnectAs!, password, autoConnect: false), scope);
        _client.Profiles.Add(("Nhà", document));
        return document;
    }

    [Fact]
    public async Task Saves_the_profile_and_connects_with_the_given_password()
    {
        await Connect(Home, "matkhau123");

        Assert.Equal(["Nhà"], _client.ConnectAttempts);
        Assert.Equal("matkhau123", WlanProfileXml.ReadPlaintextKey(_client.Profiles.Single().Document.Xml));
    }

    [Fact]
    public async Task Removes_the_new_profile_when_the_password_is_wrong()
    {
        _client.ConnectError = new WlanConnectException(PskMismatch, "mismatch");

        var error = await Assert.ThrowsAsync<WlanConnectException>(() => Connect(Home, "saimatkhau"));

        Assert.True(error.IsWrongPassword);
        Assert.Empty(_client.Profiles);

        // Dọn dẹp thất bại không được che mất lý do thật, vì ứng dụng dựa vào đó để hỏi lại mật khẩu.
        _client.DeleteError = new WlanException(WlanException.AccessDenied, "denied");
        Assert.True((await Assert.ThrowsAsync<WlanConnectException>(() => Connect(Home, "saimatkhau"))).IsWrongPassword);
    }

    [Theory]
    [InlineData(ProfileScope.AllUsers)]
    [InlineData(ProfileScope.CurrentUser)]
    public async Task Restores_the_previous_profile_when_the_new_password_is_wrong(ProfileScope scope)
    {
        var before = Existing("matkhaucu", scope);
        _client.ConnectError = new WlanConnectException(PskMismatch, "mismatch");

        await Assert.ThrowsAsync<WlanConnectException>(() => Connect(Home, "saimatkhau"));

        Assert.Equal(before, _client.Profiles.Single().Document);
    }

    [Fact]
    public async Task Replaces_the_saved_password_in_the_same_scope_when_the_new_one_works()
    {
        Existing("matkhaucu", ProfileScope.CurrentUser);

        await Connect(Home, "matkhaumoi");

        var (_, document) = _client.Profiles.Single();
        Assert.Equal(("matkhaumoi", ProfileScope.CurrentUser), (WlanProfileXml.ReadPlaintextKey(document.Xml), document.Scope));
    }

    [Fact]
    public async Task Updates_the_existing_profile_even_when_its_name_differs_from_the_ssid()
    {
        await Connect(Home with { ProfileName = "Nhà 2" }, "matkhaumoi");

        Assert.Equal("Nhà 2", _client.Profiles.Single().Name);
        Assert.Equal(["Nhà 2"], _client.ConnectAttempts);
    }

    [Fact]
    public async Task Rolls_back_when_the_user_cancels()
    {
        _client.ConnectError = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Connect(Home, "matkhau123"));

        Assert.Empty(_client.Profiles);
    }

    [Fact]
    public async Task Open_networks_connect_without_a_password()
    {
        await Connect(Ap("Cà phê", "02:00:00:00:01:00", 1, security: WifiSecurity.Open), null);

        Assert.Equal(["Cà phê"], _client.ConnectAttempts);
    }

    [Fact]
    public async Task Refuses_an_invalid_password_before_touching_windows()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Connect(Home, "ngan"));

        Assert.Empty(_client.Profiles);
        Assert.Empty(_client.ConnectAttempts);
    }

    [Theory]
    [InlineData(PskMismatch, true)]
    [InlineData(0x38006u, true)]
    [InlineData(0x38007u, true)]
    [InlineData(0x48005u, true)]
    [InlineData(0x2800Bu, false)]
    [InlineData(0x38002u, false)]
    public void Tells_a_wrong_password_from_other_failures(uint reason, bool wrongPassword) =>
        Assert.Equal(wrongPassword, new WlanConnectException(reason, "").IsWrongPassword);
}
