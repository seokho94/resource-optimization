using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;

namespace Nimbus.Platform.Windows.Files;

/// <summary>
/// IFileOperation으로 파일을 휴지통으로 옮긴다. 호출 전에 <see cref="HandleFileDeleter"/>와 같은 핸들 기반 검사를 마친
/// 최종 경로만 넘긴다(셸 API는 경로 문자열을 받으므로 검사와 이동 사이의 틈은 검사 직전 핸들의 최종 경로로 좁힌다).
/// STA 스레드가 아니어도 COM을 초기화해 호출한다(스레드가 이미 다른 아파트로 초기화돼 있으면 그대로 쓴다).
/// </summary>
internal static unsafe class RecycleBinMover
{
    private const int RpcEChangedMode = unchecked((int)0x80010106);

    /// <returns>성공하면 0, 아니면 HRESULT.</returns>
    public static int Recycle(string finalPath)
    {
        HRESULT init = PInvoke.CoInitializeEx(null, COINIT.COINIT_APARTMENTTHREADED | COINIT.COINIT_DISABLE_OLE1DDE);
        bool uninitialize = init.Succeeded;
        if (init.Failed && init.Value != RpcEChangedMode)
            return init.Value;

        try
        {
            return RecycleCore(finalPath);
        }
        finally
        {
            if (uninitialize)
                PInvoke.CoUninitialize();
        }
    }

    private static readonly Guid FileOperationClsid = new("3ad05575-8857-4850-9277-11b85bdb8e09");

    private static int RecycleCore(string path)
    {
        IFileOperation* operation = null;
        IShellItem* item = null;
        try
        {
            PInvoke.CoCreateInstance(in FileOperationClsid, null, CLSCTX.CLSCTX_INPROC_SERVER, out operation).ThrowOnFailure();
            operation->SetOperationFlags(
                FILEOPERATION_FLAGS.FOF_ALLOWUNDO | FILEOPERATION_FLAGS.FOF_NOCONFIRMATION |
                FILEOPERATION_FLAGS.FOF_NOERRORUI | FILEOPERATION_FLAGS.FOF_SILENT);

            Guid iid = IShellItem.IID_Guid;
            void* raw;
            fixed (char* p = path)
            {
                PInvoke.SHCreateItemFromParsingName(new PCWSTR(p), null, &iid, &raw).ThrowOnFailure();
            }

            item = (IShellItem*)raw;
            operation->DeleteItem(item, null);
            operation->PerformOperations();

            BOOL aborted;
            operation->GetAnyOperationsAborted(&aborted);
            return aborted ? unchecked((int)0x80004004) : 0; // E_ABORT
        }
        catch (COMException ex)
        {
            return ex.HResult;
        }
        finally
        {
            if (item is not null)
                item->Release();
            if (operation is not null)
                operation->Release();
        }
    }
}