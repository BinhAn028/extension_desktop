using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using DeviceManager.Core.Optimize;

namespace DeviceManager.Core.Windows;

/// <summary>
/// Chuyển tệp vào Thùng rác bằng IFileOperation. Hàm đơn giản hơn (SHFileOperation) âm thầm xóa vĩnh viễn khi ổ không có
/// Thùng rác, nên ở đây kiểm tra cờ ngay trước khi xóa và từ chối nếu Windows không thể đưa vào Thùng rác.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class RecycleBin
{
    private const uint Silent = 0x4, NoConfirmation = 0x10, AllowUndo = 0x40, NoErrorUi = 0x400, WantNukeWarning = 0x4000,
        AddUndoRecord = 0x20000000, RecycleOnDelete = 0x80000, EarlyFailure = 0x100000;

    public static Task<(ActionOutcome Outcome, string? RecycledPath)> MoveAsync(string path)
    {
        var done = new TaskCompletionSource<(ActionOutcome, string?)>();
        var thread = new Thread(() =>
        {
            try { done.SetResult(Move(path)); }
            catch (Exception e) { done.SetResult((new ActionOutcome(File.Exists(path) ? ActionStatus.Failed : ActionStatus.Unverified, e.Message), null)); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); // Shell yêu cầu STA.
        thread.Start();
        return done.Task;
    }

    private static (ActionOutcome, string?) Move(string path)
    {
        var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
        try
        {
            operation.SetOperationFlags(Silent | NoConfirmation | AllowUndo | NoErrorUi | WantNukeWarning | AddUndoRecord | RecycleOnDelete | EarlyFailure);
            var item = SHCreateItemFromParsingName(path, 0, typeof(IShellItem).GUID);
            var sink = new Sink();
            operation.DeleteItem(item, sink);
            var result = operation.PerformOperations();

            if (sink.NotRecyclable) return (new ActionOutcome(ActionStatus.Skipped, "Ổ này không có Thùng rác hoặc tệp quá lớn để khôi phục được, nên tệp được giữ nguyên."), null);
            if (File.Exists(path))
                return (new ActionOutcome(ActionStatus.Failed, Marshal.GetExceptionForHR(result < 0 ? result : sink.Result)?.Message ?? "Windows không chuyển được tệp, có thể tệp đang được dùng."), null);
            return sink.RecycledPath is { } recycled
                ? (new ActionOutcome(ActionStatus.Done, "Đã chuyển vào Thùng rác. Dung lượng trống chỉ tăng khi bạn dọn Thùng rác."), recycled)
                : (new ActionOutcome(ActionStatus.Unverified, "Tệp đã rời vị trí cũ nhưng Windows không xác nhận vị trí trong Thùng rác."), null);
        }
        finally
        {
            Marshal.FinalReleaseComObject(operation);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern IShellItem SHCreateItemFromParsingName(string path, nint context, in Guid id);

    [ComVisible(true)]
    private sealed class Sink : IFileOperationProgressSink
    {
        private const uint DeleteRecycleIfPossible = 0x80;
        private const int Abort = unchecked((int)0x80004004);

        public bool NotRecyclable { get; private set; }
        public string? RecycledPath { get; private set; }
        public int Result { get; private set; }

        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & DeleteRecycleIfPossible) != 0) return 0;
            NotRecyclable = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created)
        {
            Result = result;
            if (result >= 0 && created is not null) RecycledPath = created.GetDisplayName(0x80058000); // SIGDN_FILESYSPATH
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint flags, nint item, nint name) => 0;
        public int PostRenameItem(uint flags, nint item, nint name, int result, nint created) => 0;
        public int PreMoveItem(uint flags, nint item, nint folder, nint name) => 0;
        public int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
        public int PreCopyItem(uint flags, nint item, nint folder, nint name) => 0;
        public int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created) => 0;
        public int PreNewItem(uint flags, nint folder, nint name) => 0;
        public int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created) => 0;
        public int UpdateProgress(uint total, uint soFar) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(nint context, in Guid handler, in Guid id, out nint result);
        IShellItem GetParent();
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetDisplayName(uint form);
        uint GetAttributes(uint mask);
        int Compare(IShellItem other, uint hint);
    }

    // Thứ tự hàm phải đúng với shobjidl_core.h.
    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint flags, nint item, nint name);
        [PreserveSig] int PostRenameItem(uint flags, nint item, nint name, int result, nint created);
        [PreserveSig] int PreMoveItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostMoveItem(uint flags, nint item, nint folder, nint name, int result, nint created);
        [PreserveSig] int PreCopyItem(uint flags, nint item, nint folder, nint name);
        [PreserveSig] int PostCopyItem(uint flags, nint item, nint folder, nint name, int result, nint created);
        [PreserveSig] int PreDeleteItem(uint flags, IShellItem item);
        [PreserveSig] int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? created);
        [PreserveSig] int PreNewItem(uint flags, nint folder, nint name);
        [PreserveSig] int PostNewItem(uint flags, nint folder, nint name, nint template, uint attributes, int result, nint created);
        [PreserveSig] int UpdateProgress(uint total, uint soFar);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }

    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        uint Advise(IFileOperationProgressSink sink);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint owner);
        void ApplyPropertiesToItem(nint item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(nint item, nint name, nint sink);
        void RenameItems(nint items, nint name);
        void MoveItem(nint item, nint folder, nint name, nint sink);
        void MoveItems(nint items, nint folder);
        void CopyItem(nint item, nint folder, nint name, nint sink);
        void CopyItems(nint items, nint folder);
        void DeleteItem(IShellItem item, IFileOperationProgressSink sink);
        void DeleteItems(nint items);
        void NewItem(nint folder, uint attributes, nint name, nint template, nint sink);
        [PreserveSig] int PerformOperations();
        [return: MarshalAs(UnmanagedType.Bool)] bool GetAnyOperationsAborted();
    }
}
