using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Nimbus.Core.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace Nimbus.Platform.Windows.Files;

/// <summary>
/// <see cref="IRecycleBin"/>의 Windows 구현(modules.md 3.6.3절). IFileOperation(FOFX_RECYCLEONDELETE | FOF_ALLOWUNDO | FOFX_EARLYFAILURE)으로
/// 휴지통 이동만 한다. 진행 싱크의 PreDeleteItem에서 휴지통 이동 플래그(TSF_DELETE_RECYCLE_IF_POSSIBLE)가 없으면(= 영구 삭제가 될 상황) E_ABORT로 취소하고,
/// PostDeleteItem의 psiNewlyCreated에서 휴지통 항목 경로를 받는다.
/// </summary>
public sealed unsafe partial class WindowsRecycleBin : IRecycleBin
{
    private const int RpcEChangedMode = unchecked((int)0x80010106);
    private const int EAbort = unchecked((int)0x80004004);
    private const uint TsfDeleteRecycleIfPossible = 0x80;
    private static readonly Guid FileOperationClsid = new("3ad05575-8857-4850-9277-11b85bdb8e09");
    private static readonly Guid SinkIid = new("04b0f1a7-9490-44bc-96e1-4296a31252e2");

    /// <summary>PoC 확인용: 마지막 호출에서 PreDeleteItem이 받은 플래그(없으면 null).</summary>
    public uint? LastPreDeleteFlags { get; private set; }

    public RecycleResult MoveToRecycleBin(string fullPath)
    {
        var init = PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED | COINIT.COINIT_DISABLE_OLE1DDE);
        var uninitialize = init.Succeeded;
        if (init.Failed && init.Value != RpcEChangedMode)
            return new RecycleResult(init.Value, null);

        try
        {
            return Run(fullPath);
        }
        finally
        {
            if (uninitialize)
                PInvoke.CoUninitialize();
        }
    }

    private RecycleResult Run(string path)
    {
        IFileOperation* operation = null;
        IShellItem* item = null;
        var sink = new Sink();
        var comWrappers = new StrategyBasedComWrappers();
        nint unknown = 0, sinkPtr = 0;
        uint cookie = 0;
        var advised = false;
        try
        {
            PInvoke.CoCreateInstance(in FileOperationClsid, null, CLSCTX.CLSCTX_INPROC_SERVER, out operation).ThrowOnFailure();
            operation->SetOperationFlags(
                FILEOPERATION_FLAGS.FOF_ALLOWUNDO | FILEOPERATION_FLAGS.FOF_NOCONFIRMMKDIR | FILEOPERATION_FLAGS.FOF_WANTNUKEWARNING |
                FILEOPERATION_FLAGS.FOF_NOERRORUI | FILEOPERATION_FLAGS.FOF_SILENT |
                (FILEOPERATION_FLAGS)0x00080000 /* FOFX_RECYCLEONDELETE */ | (FILEOPERATION_FLAGS)0x00100000 /* FOFX_EARLYFAILURE */);

            unknown = comWrappers.GetOrCreateComInterfaceForObject(sink, CreateComInterfaceFlags.None);
            var iid = SinkIid;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in iid, out sinkPtr));
            operation->Advise((IFileOperationProgressSink*)sinkPtr, out cookie);
            advised = true;

            var shellItemIid = IShellItem.IID_Guid;
            void* raw;
            fixed (char* p = path)
            {
                PInvoke.SHCreateItemFromParsingName(new PCWSTR(p), null, &shellItemIid, &raw).ThrowOnFailure();
            }

            item = (IShellItem*)raw;
            operation->DeleteItem(item, null);
            operation->PerformOperations();
            LastPreDeleteFlags = sink.PreDeleteFlags;

            if (sink.AbortedPermanentDelete)
                return new RecycleResult(EAbort, null, true);
            return new RecycleResult(sink.DeleteResult, sink.RecycledPath);
        }
        catch (COMException ex)
        {
            return new RecycleResult(ex.HResult, null);
        }
        finally
        {
            if (advised)
                operation->Unadvise(cookie);
            if (item is not null)
                item->Release();
            if (operation is not null)
                operation->Release();
            if (sinkPtr != 0)
                Marshal.Release(sinkPtr);
            if (unknown != 0)
                Marshal.Release(unknown);
        }
    }

    /// <summary>IFileOperationProgressSink. 삭제 외 메서드는 모두 성공을 돌려준다.</summary>
    [GeneratedComClass]
    internal sealed partial class Sink : ISink
    {
        public uint? PreDeleteFlags { get; private set; }
        public bool AbortedPermanentDelete { get; private set; }
        public int DeleteResult { get; private set; } = EAbort;
        public string? RecycledPath { get; private set; }

        public int StartOperations() => 0;
        public int FinishOperations(int hrResult) => 0;
        public int PreRenameItem(uint flags, nint item, nint newName) => 0;
        public int PostRenameItem(uint flags, nint item, nint newName, int hrRename, nint newlyCreated) => 0;
        public int PreMoveItem(uint flags, nint item, nint destFolder, nint newName) => 0;
        public int PostMoveItem(uint flags, nint item, nint destFolder, nint newName, int hrMove, nint newlyCreated) => 0;
        public int PreCopyItem(uint flags, nint item, nint destFolder, nint newName) => 0;
        public int PostCopyItem(uint flags, nint item, nint destFolder, nint newName, int hrCopy, nint newlyCreated) => 0;

        public int PreDeleteItem(uint flags, nint item)
        {
            PreDeleteFlags = flags;
            if ((flags & TsfDeleteRecycleIfPossible) == 0)
            {
                AbortedPermanentDelete = true; // 영구 삭제가 될 상황 → 항상 취소.
                return EAbort;
            }

            return 0;
        }

        public int PostDeleteItem(uint flags, nint item, int hrDelete, nint newlyCreated)
        {
            DeleteResult = hrDelete >= 0 ? 0 : hrDelete; // COPYENGINE_S_*(0x0027xxxx)는 성공 코드다.
            if (hrDelete >= 0 && newlyCreated != 0)
                RecycledPath = PathOf((IShellItem*)newlyCreated);
            return 0;
        }

        public int PreNewItem(uint flags, nint destFolder, nint newName) => 0;
        public int PostNewItem(uint flags, nint destFolder, nint newName, nint templateName, uint attributes, int hrNew, nint newItem) => 0;
        public int UpdateProgress(uint work, uint total) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;

        private static string? PathOf(IShellItem* shellItem)
        {
            PWSTR name;
            try
            {
                shellItem->GetDisplayName(SIGDN.SIGDN_FILESYSPATH, &name);
            }
            catch (COMException)
            {
                return null;
            }

            try
            {
                return name.ToString();
            }
            finally
            {
                Marshal.FreeCoTaskMem((nint)name.Value);
            }
        }
    }

    [GeneratedComInterface]
    [Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2")]
    internal partial interface ISink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int hrResult);
        [PreserveSig] int PreRenameItem(uint flags, nint item, nint newName);
        [PreserveSig] int PostRenameItem(uint flags, nint item, nint newName, int hrRename, nint newlyCreated);
        [PreserveSig] int PreMoveItem(uint flags, nint item, nint destFolder, nint newName);
        [PreserveSig] int PostMoveItem(uint flags, nint item, nint destFolder, nint newName, int hrMove, nint newlyCreated);
        [PreserveSig] int PreCopyItem(uint flags, nint item, nint destFolder, nint newName);
        [PreserveSig] int PostCopyItem(uint flags, nint item, nint destFolder, nint newName, int hrCopy, nint newlyCreated);
        [PreserveSig] int PreDeleteItem(uint flags, nint item);
        [PreserveSig] int PostDeleteItem(uint flags, nint item, int hrDelete, nint newlyCreated);
        [PreserveSig] int PreNewItem(uint flags, nint destFolder, nint newName);
        [PreserveSig] int PostNewItem(uint flags, nint destFolder, nint newName, nint templateName, uint attributes, int hrNew, nint newItem);
        [PreserveSig] int UpdateProgress(uint work, uint total);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
