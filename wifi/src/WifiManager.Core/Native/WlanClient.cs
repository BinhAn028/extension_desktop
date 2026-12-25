using System.ComponentModel;
using System.Runtime.Versioning;

namespace WifiManager.Core.Native;

/// <summary>Bản <see cref="IWlanClient"/> thật, gọi Native WLAN API. An toàn khi dùng từ nhiều luồng.</summary>
[SupportedOSPlatform("windows")]
public sealed class WlanClient : IWlanClient
{
    private const uint InvalidHandle = 6;
    private const uint RpcServerUnavailable = 1722;
    private const uint InvalidState = 5023;
    private const uint BadProfile = 1206;
    private const uint UnknownReason = 0x10001;

    // Chuẩn chứng nhận của Windows yêu cầu driver quét xong trong 4 giây.
    private static readonly TimeSpan ScanTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(30);

    private readonly object _gate = new();

    // Windows giữ con trỏ tới hàm này nên phải có tham chiếu để GC không thu hồi.
    private readonly WlanNotificationCallback _callback;
    private SafeWlanHandle? _handle;
    private bool _disposed;

    public unsafe WlanClient() => _callback = OnNotification;

    public event Action<WlanNotification>? Notified;

    /// <summary>Mở khi cần, để ứng dụng vẫn khởi động được lúc dịch vụ WLAN chưa chạy và tự hoạt động lại khi nó chạy.</summary>
    private SafeWlanHandle Handle
    {
        get
        {
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                if (_handle is null)
                {
                    Check(WlanApi.WlanOpenHandle(2, 0, out _, out var handle));
                    var error = WlanApi.WlanRegisterNotification(handle, WlanApi.WLAN_NOTIFICATION_SOURCE_ACM, 0, _callback, 0, 0, 0);
                    if (error != 0)
                    {
                        handle.Dispose();
                        Check(error);
                    }

                    _handle = handle;
                }

                return _handle;
            }
        }
    }

    public unsafe IReadOnlyList<WlanInterface> GetInterfaces()
    {
        WLAN_INTERFACE_INFO_LIST* list = null;
        try
        {
            Check(WlanApi.WlanEnumInterfaces(Handle, 0, &list));
            return WlanReader.ReadInterfaces(list);
        }
        finally
        {
            Free(list);
        }
    }

    public Task ScanAsync(Guid interfaceId, CancellationToken cancellationToken = default) => RunAsync(
        () => Check(WlanApi.WlanScan(Handle, interfaceId, 0, 0, 0)),
        n => n.InterfaceId == interfaceId && n.Event == WlanEvent.ScanFinished,
        ScanTimeout,
        cancellationToken);

    public unsafe IReadOnlyList<AccessPoint> GetAccessPoints(Guid interfaceId)
    {
        WLAN_BSS_LIST* bssList = null;
        WLAN_AVAILABLE_NETWORK_LIST* networkList = null;
        try
        {
            Check(WlanApi.WlanGetNetworkBssList(Handle, interfaceId, 0, WlanApi.DOT11_BSS_TYPE_ANY, 0, 0, &bssList));
            Check(WlanApi.WlanGetAvailableNetworkList(Handle, interfaceId, 0, 0, &networkList));
            return WlanReader.ReadAccessPoints(bssList, networkList);
        }
        finally
        {
            Free(bssList);
            Free(networkList);
        }
    }

    public unsafe WifiConnection? GetConnection(Guid interfaceId)
    {
        void* data = null;
        void* rssi = null;
        try
        {
            var error = WlanApi.WlanQueryInterface(Handle, interfaceId, WlanApi.WLAN_INTF_OPCODE_CURRENT_CONNECTION, 0, out _, &data, 0);
            if (error == InvalidState)
            {
                return null;
            }

            Check(error);
            var attributes = (WLAN_CONNECTION_ATTRIBUTES*)data;
            if (attributes->isState != WlanApi.WLAN_INTERFACE_STATE_CONNECTED)
            {
                return null;
            }

            // Không phải driver nào cũng hỗ trợ RSSI trực tiếp; nếu lỗi thì suy ra từ phần trăm chất lượng.
            var hasRssi = WlanApi.WlanQueryInterface(Handle, interfaceId, WlanApi.WLAN_INTF_OPCODE_RSSI, 0, out _, &rssi, 0) == 0;
            return WlanReader.ReadConnection(attributes, hasRssi ? *(int*)rssi : null);
        }
        finally
        {
            Free(data);
            Free(rssi);
        }
    }

    public IReadOnlyList<SavedProfile> GetSavedProfiles(Guid interfaceId)
    {
        var result = new List<SavedProfile>();
        foreach (var (name, scope) in GetProfileNames(interfaceId))
        {
            try
            {
                result.Add(FindProfile(interfaceId, name) is { } document ? WlanProfileXml.Parse(name, document with { Scope = scope }) : Unreadable());
            }
            catch (WlanException e) when (e.Code == WlanException.AccessDenied)
            {
                result.Add(Unreadable());
            }

            // Vẫn giữ chỗ: vị trí trong danh sách chính là thứ tự ưu tiên, bỏ một mục thì mọi mục sau bị lệch.
            SavedProfile Unreadable() => new(name, null, HasSharedKey: false, AutoConnect: false, scope);
        }

        return result;
    }

    public ProfileDocument? FindProfile(Guid interfaceId, string name)
    {
        var flags = 0u;
        var error = GetProfile(interfaceId, name, ref flags, out var xml);
        if (error == WlanException.NotFound)
        {
            return null;
        }

        Check(error);
        return new ProfileDocument(xml!, WlanReader.ToScope(flags));
    }

    /// <summary>
    /// Mật khẩu dạng rõ của một profile, qua cờ WLAN_PROFILE_GET_PLAINTEXT_KEY của Windows.
    /// Trả về null nếu mạng không có khóa chung hoặc tiến trình không có quyền: Windows không báo lỗi mà chỉ trả khóa đã mã hóa.
    /// </summary>
    public string? ReadPassword(Guid interfaceId, string profileName)
    {
        var flags = WlanApi.WLAN_PROFILE_GET_PLAINTEXT_KEY;
        Check(GetProfile(interfaceId, profileName, ref flags, out var xml));
        return WlanProfileXml.ReadPlaintextKey(xml!);
    }

    public void SetProfile(Guid interfaceId, ProfileDocument profile, bool overwrite)
    {
        var flags = profile.Scope switch
        {
            ProfileScope.CurrentUser => WlanApi.WLAN_PROFILE_USER,
            ProfileScope.GroupPolicy => WlanApi.WLAN_PROFILE_GROUP_POLICY,
            _ => 0u,
        };
        var error = WlanApi.WlanSetProfile(Handle, interfaceId, flags, profile.Xml, null, overwrite, 0, out var reason);
        if (error == BadProfile)
        {
            throw new WlanException(error, $"Windows không chấp nhận cấu hình mạng này: {DescribeReason(reason)}");
        }

        Check(error);
    }

    public void DeleteProfile(Guid interfaceId, string name) =>
        Check(WlanApi.WlanDeleteProfile(Handle, interfaceId, name, 0));

    public void MoveProfile(Guid interfaceId, string name, int position) =>
        Check(WlanApi.WlanSetProfilePosition(Handle, interfaceId, name, (uint)position, 0));

    public async Task ConnectAsync(Guid interfaceId, string profileName, CancellationToken cancellationToken = default)
    {
        var lastFailure = 0u;
        var result = await RunAsync(
            () => Connect(interfaceId, profileName),
            n =>
            {
                if (n.InterfaceId != interfaceId || n.ProfileName != profileName)
                {
                    return false;
                }

                // Windows có thể thử vài lần; chỉ ConnectionCompleted mới là kết quả cuối cùng.
                if (n.Event == WlanEvent.ConnectionAttemptFailed)
                {
                    lastFailure = n.ReasonCode;
                }

                return n.Event == WlanEvent.ConnectionCompleted;
            },
            ConnectTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result is { ReasonCode: 0 })
        {
            return;
        }

        var reason = result?.ReasonCode ?? lastFailure;
        throw reason == 0
            ? new WlanConnectException(UnknownReason, "Hết thời gian chờ: router không phản hồi.")
            : new WlanConnectException(reason, DescribeReason(reason));
    }

    public void Disconnect(Guid interfaceId) => Check(WlanApi.WlanDisconnect(Handle, interfaceId, 0));

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _handle?.Dispose();
            _handle = null;
        }
    }

    private static unsafe void Free(void* memory)
    {
        if (memory != null)
        {
            WlanApi.WlanFreeMemory(memory);
        }
    }

    private static unsafe string DescribeReason(uint reason)
    {
        const int length = 1024;
        var buffer = stackalloc char[length];
        return WlanApi.WlanReasonCodeToString(reason, length, buffer, 0) == 0 ? new string(buffer) : $"mã lý do 0x{reason:X}";
    }

    private unsafe IReadOnlyList<(string Name, ProfileScope Scope)> GetProfileNames(Guid interfaceId)
    {
        WLAN_PROFILE_INFO_LIST* list = null;
        try
        {
            Check(WlanApi.WlanGetProfileList(Handle, interfaceId, 0, &list));
            return WlanReader.ReadProfiles(list);
        }
        finally
        {
            Free(list);
        }
    }

    private unsafe uint GetProfile(Guid interfaceId, string name, ref uint flags, out string? xml)
    {
        char* text = null;
        try
        {
            var error = WlanApi.WlanGetProfile(Handle, interfaceId, name, 0, &text, ref flags, 0);
            xml = error == 0 ? new string(text) : null;
            return error;
        }
        finally
        {
            Free(text);
        }
    }

    private unsafe void Connect(Guid interfaceId, string profileName)
    {
        fixed (char* profile = profileName)
        {
            var parameters = new WLAN_CONNECTION_PARAMETERS
            {
                wlanConnectionMode = WlanApi.WLAN_CONNECTION_MODE_PROFILE,
                strProfile = profile,
                dot11BssType = WlanApi.DOT11_BSS_TYPE_INFRASTRUCTURE,
            };
            Check(WlanApi.WlanConnect(Handle, interfaceId, &parameters, 0));
        }
    }

    /// <summary>Đăng ký nhận thông báo trước rồi mới gọi API, để không bỏ lỡ kết quả đến sớm. Trả về null khi hết giờ.</summary>
    private async Task<WlanNotification?> RunAsync(
        Action start, Func<WlanNotification, bool> isFinished, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var finished = new TaskCompletionSource<WlanNotification>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnNotified(WlanNotification notification)
        {
            if (isFinished(notification))
            {
                finished.TrySetResult(notification);
            }
        }

        Notified += OnNotified;
        try
        {
            start();
            return await finished.Task.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return null;
        }
        finally
        {
            Notified -= OnNotified;
        }
    }

    /// <summary>Chạy trên luồng của Windows. Gọi lại API WLAN tại đây có thể gây deadlock nên chỉ sao chép dữ liệu rồi trả về ngay.</summary>
    private unsafe void OnNotification(WLAN_NOTIFICATION_DATA* data, nint context)
    {
        var notification = WlanReader.ReadNotification(data);
        ThreadPool.QueueUserWorkItem(_ => Notified?.Invoke(notification));
    }

    private void Check(uint error)
    {
        if (error == 0)
        {
            return;
        }

        // Dịch vụ WLAN đã dừng hoặc khởi động lại: bỏ handle cũ để lần gọi sau mở lại.
        if (error is InvalidHandle or RpcServerUnavailable or WlanException.ServiceNotActive)
        {
            lock (_gate)
            {
                _handle?.Dispose();
                _handle = null;
            }
        }

        throw new WlanException(error, error switch
        {
            WlanException.AccessDenied => "Windows từ chối quyền truy cập.",
            WlanException.AlreadyExists => "Đã có một mạng trùng tên được lưu ở phạm vi người dùng khác.",
            WlanException.NotFound => "Mạng hoặc card Wi-Fi này không còn tồn tại.",
            WlanException.ServiceNotActive or RpcServerUnavailable => "Dịch vụ WLAN AutoConfig của Windows chưa chạy.",
            WlanException.RadioOff => "Wi-Fi đang tắt.",
            _ => $"{new Win32Exception(unchecked((int)error)).Message} (mã {error})",
        });
    }
}
