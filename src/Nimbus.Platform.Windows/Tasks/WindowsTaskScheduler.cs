using System.Runtime.InteropServices;
using Nimbus.Engine.Abstractions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.System.TaskScheduler;
using Windows.Win32.System.Variant;

namespace Nimbus.Platform.Windows.Tasks;

/// <summary>
/// 작업 스케줄러 2.0 COM(ITaskService)으로 예약 작업을 읽고 사용 여부만 바꾼다. 작업 정의는 바꾸지 않는다(F-19 예약 정리 작업의 등록·삭제는 <see cref="ITaskRegistrar"/>).
/// 호출 스레드에서 COM을 초기화해 쓴다(이미 다른 아파트로 초기화돼 있으면 그대로 쓴다).
/// 실패는 <see cref="COMException"/>으로 올리고, 접근 거부(E_ACCESSDENIED)는 <see cref="UnauthorizedAccessException"/>으로 바꾼다.
/// </summary>
public sealed unsafe class WindowsTaskScheduler : ITaskSchedulerReader, ITaskSchedulerWriter, ITaskRegistrar
{
    private const int RpcEChangedMode = unchecked((int)0x80010106);
    private const int EAccessDenied = unchecked((int)0x80070005);
    private const int FileNotFound = unchecked((int)0x80070002);
    private const int PathNotFound = unchecked((int)0x80070003);
    private const int TaskEnumHidden = 1;
    private static readonly Guid TaskSchedulerClsid = new("0f87369f-a4e5-4cfc-bd3e-73e6154572dd");

    public IReadOnlyList<TaskInfo> Enumerate(bool includeHidden) => Run(() =>
    {
        using var scope = Connect();
        var visible = new List<TaskInfo>();
        CollectFolder(scope.Root, 0, visible);
        if (!includeHidden)
            return (IReadOnlyList<TaskInfo>)visible;

        // 숨김 작업은 열거 플래그를 켠 결과에만 나온다. 그 차이를 Hidden으로 표시한다.
        var all = new List<TaskInfo>();
        CollectFolder(scope.Root, TaskEnumHidden, all);
        var known = visible.Select(t => t.TaskPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. all.Select(t => known.Contains(t.TaskPath) ? t : t with { Hidden = true })];
    });

    public string? GetXml(string taskPath) => Run(() =>
    {
        using var scope = Connect();
        IRegisteredTask* task = FindTask(scope.Root, taskPath);
        if (task is null)
            return null;
        try
        {
            return TakeString(task->Xml);
        }
        finally
        {
            task->Release();
        }
    });

    public void SetEnabled(string taskPath, bool enabled) => Run<object?>(() =>
    {
        using var scope = Connect();
        IRegisteredTask* task = FindTask(scope.Root, taskPath);
        if (task is null)
            throw new COMException("예약 작업을 찾을 수 없습니다.", FileNotFound);
        try
        {
            task->Enabled = enabled ? VARIANT_BOOL.VARIANT_TRUE : VARIANT_BOOL.VARIANT_FALSE;
        }
        finally
        {
            task->Release();
        }

        return null;
    });

    /// <summary>작업을 XML로 만들거나 갱신한다. 폴더가 없으면 만든다. 로그온은 현재 사용자의 대화형 토큰이다.</summary>
    public void Register(string taskPath, string xml) => Run<object?>(() =>
    {
        int split = taskPath.LastIndexOf('\\');
        string folderPath = split <= 0 ? "\\" : taskPath[..split];
        string name = taskPath[(split + 1)..];
        using var scope = Connect();
        ITaskFolder* folder = null;
        try
        {
            try
            {
                folder = GetFolder(scope.Service, folderPath);
            }
            catch (Exception ex) when (ex.HResult is FileNotFound or PathNotFound)
            {
                folder = CreateFolder(scope.Root, folderPath.TrimStart('\\'));
            }

            IRegisteredTask* registered = null;
            VARIANT empty = default;
            fixed (char* pn = name)
            fixed (char* px = xml)
            {
                BSTR bName = PInvoke.SysAllocString(pn);
                BSTR bXml = PInvoke.SysAllocString(px);
                try
                {
                    folder->RegisterTask(bName, bXml, (int)TASK_CREATION.TASK_CREATE_OR_UPDATE, empty, empty,
                        TASK_LOGON_TYPE.TASK_LOGON_INTERACTIVE_TOKEN, empty, &registered);
                }
                finally
                {
                    PInvoke.SysFreeString(bName);
                    PInvoke.SysFreeString(bXml);
                    if (registered is not null)
                        registered->Release();
                }
            }
        }
        finally
        {
            if (folder is not null)
                folder->Release();
        }

        return null;
    });

    /// <summary>작업을 지운다. 이미 없으면 아무 일도 하지 않는다.</summary>
    public void Delete(string taskPath) => Run<object?>(() =>
    {
        int split = taskPath.LastIndexOf('\\');
        string folderPath = split <= 0 ? "\\" : taskPath[..split];
        string name = taskPath[(split + 1)..];
        using var scope = Connect();
        ITaskFolder* folder;
        try
        {
            folder = GetFolder(scope.Service, folderPath);
        }
        catch (Exception ex) when (ex.HResult is FileNotFound or PathNotFound)
        {
            return null;
        }

        try
        {
            fixed (char* pn = name)
            {
                BSTR bName = PInvoke.SysAllocString(pn);
                try
                {
                    folder->DeleteTask(bName, 0);
                }
                catch (Exception ex) when (ex.HResult is FileNotFound or PathNotFound)
                {
                }
                finally
                {
                    PInvoke.SysFreeString(bName);
                }
            }
        }
        finally
        {
            folder->Release();
        }

        return null;
    });

    private static ITaskFolder* CreateFolder(ITaskFolder* root, string name)
    {
        ITaskFolder* created = null;
        VARIANT empty = default;
        fixed (char* p = name)
        {
            BSTR bName = PInvoke.SysAllocString(p);
            try
            {
                root->CreateFolder(bName, empty, &created);
            }
            finally
            {
                PInvoke.SysFreeString(bName);
            }
        }

        return created;
    }

    /// <summary>COM 초기화와 오류 변환을 맡는다.</summary>
    private static T Run<T>(Func<T> body)
    {
        HRESULT init = PInvoke.CoInitializeEx(null, COINIT.COINIT_MULTITHREADED | COINIT.COINIT_DISABLE_OLE1DDE);
        if (init.Failed && init.Value != RpcEChangedMode)
            Marshal.ThrowExceptionForHR(init.Value);

        try
        {
            return body();
        }
        catch (COMException ex) when (ex.HResult == EAccessDenied)
        {
            throw new UnauthorizedAccessException(ex.Message, ex);
        }
        finally
        {
            if (init.Succeeded)
                PInvoke.CoUninitialize();
        }
    }

    private static ServiceScope Connect()
    {
        ITaskService* service = null;
        ITaskFolder* root = null;
        try
        {
            PInvoke.CoCreateInstance(in TaskSchedulerClsid, null, CLSCTX.CLSCTX_INPROC_SERVER, out service).ThrowOnFailure();
            VARIANT empty = default;
            service->Connect(empty, empty, empty, empty);
            root = GetFolder(service, "\\");
            return new ServiceScope(service, root);
        }
        catch
        {
            if (root is not null)
                root->Release();
            if (service is not null)
                service->Release();
            throw;
        }
    }

    /// <summary>연결한 서비스와 루트 폴더. 해제할 때 둘 다 Release한다.</summary>
    private readonly struct ServiceScope : IDisposable
    {
        private readonly ITaskService* _service;

        public ServiceScope(ITaskService* service, ITaskFolder* root)
        {
            _service = service;
            Root = root;
        }

        public ITaskService* Service => _service;
        public ITaskFolder* Root { get; }

        public void Dispose()
        {
            Root->Release();
            _service->Release();
        }
    }

    private static ITaskFolder* GetFolder(ITaskService* service, string path)
    {
        ITaskFolder* folder = null;
        fixed (char* p = path)
        {
            BSTR name = PInvoke.SysAllocString(p);
            try
            {
                service->GetFolder(name, &folder);
            }
            finally
            {
                PInvoke.SysFreeString(name);
            }
        }

        return folder;
    }

    private static void CollectFolder(ITaskFolder* folder, int flags, List<TaskInfo> into)
    {
        IRegisteredTaskCollection* tasks = null;
        try
        {
            folder->GetTasks(flags, &tasks);
            int count = tasks->Count;
            for (int i = 1; i <= count; i++)
            {
                IRegisteredTask* task = null;
                try
                {
                    tasks->get_Item(IndexVariant(i), &task);
                    into.Add(new TaskInfo(TakeString(task->Path) ?? "", task->Enabled == VARIANT_BOOL.VARIANT_TRUE, false));
                }
                finally
                {
                    if (task is not null)
                        task->Release();
                }
            }
        }
        finally
        {
            if (tasks is not null)
                tasks->Release();
        }

        ITaskFolderCollection* subFolders = null;
        try
        {
            folder->GetFolders(0, &subFolders);
            int count = subFolders->Count;
            for (int i = 1; i <= count; i++)
            {
                ITaskFolder* sub = null;
                try
                {
                    subFolders->get_Item(IndexVariant(i), &sub);
                    CollectFolder(sub, flags, into);
                }
                finally
                {
                    if (sub is not null)
                        sub->Release();
                }
            }
        }
        finally
        {
            if (subFolders is not null)
                subFolders->Release();
        }
    }

    /// <summary>경로로 작업 하나를 찾는다. 없으면 null. 반환된 포인터는 호출자가 Release한다.</summary>
    private static IRegisteredTask* FindTask(ITaskFolder* root, string taskPath)
    {
        IRegisteredTask* task = null;
        fixed (char* p = taskPath)
        {
            BSTR name = PInvoke.SysAllocString(p);
            try
            {
                root->GetTask(name, &task);
            }
            catch (Exception ex) when (ex.HResult is FileNotFound or PathNotFound)
            {
                return null;
            }
            finally
            {
                PInvoke.SysFreeString(name);
            }
        }

        return task;
    }

    private static VARIANT IndexVariant(int index)
    {
        VARIANT v = default;
        v.Anonymous.Anonymous.vt = VARENUM.VT_I4;
        v.Anonymous.Anonymous.Anonymous.lVal = index;
        return v;
    }

    private static string? TakeString(BSTR value)
    {
        try
        {
            return value.Length == 0 ? null : value.ToString();
        }
        finally
        {
            PInvoke.SysFreeString(value);
        }
    }
}
