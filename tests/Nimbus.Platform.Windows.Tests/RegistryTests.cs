using System.Text;
using Nimbus.Core.Platform;
using Nimbus.Platform.Windows.Registry;
using Xunit;

namespace Nimbus.Platform.Windows.Tests;

/// <summary>HKCU 임시 키에서 쓰기→읽기→삭제를 검증한다. 테스트 후 키를 항상 정리한다.</summary>
public sealed class RegistryTests : IDisposable
{
    private const string TestParent = @"Software\Nimbus.Tests";

    private readonly WindowsRegistry _registry = new();
    private readonly string _root = TestParent + @"\" + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        _registry.DeleteKeyTree(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root);
        // 다른 테스트 인스턴스가 쓰는 중일 수 있으므로 부모는 비었을 때만 지운다.
        if (!HasSubKeys())
            _registry.DeleteKeyTree(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, TestParent);
    }

    private bool HasSubKeys()
    {
        using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(TestParent);
        return key is not null && key.SubKeyCount > 0;
    }

    private static byte[] Utf16(string s) => Encoding.Unicode.GetBytes(s + "\0");

    [Fact]
    public void WriteReadDelete_RoundTrip()
    {
        _registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "Name", RegistryValueType.String, Utf16("hello"));

        RegistryValue read = _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "Name");
        Assert.True(read.Exists);
        Assert.Equal(RegistryValueType.String, read.Kind);
        Assert.Equal(Utf16("hello"), read.Bytes);

        Assert.True(_registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "Name"));
        Assert.Equal(RegistryReadStatus.ValueNotFound,
            _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "Name").Status);

        Assert.True(_registry.DeleteKeyTree(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root));
        Assert.False(_registry.KeyExists(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root));
    }

    [Theory]
    [InlineData(RegistryValueType.String)]
    [InlineData(RegistryValueType.ExpandString)]
    [InlineData(RegistryValueType.MultiString)]
    [InlineData(RegistryValueType.Binary)]
    [InlineData(RegistryValueType.DWord)]
    [InlineData(RegistryValueType.QWord)]
    public void ValueKind_IsPreserved(RegistryValueType kind)
    {
        byte[] data = kind switch
        {
            RegistryValueType.String => Utf16(@"%TEMP%\x"),
            RegistryValueType.ExpandString => Utf16(@"%TEMP%\x"),
            RegistryValueType.MultiString => Encoding.Unicode.GetBytes("a\0b\0\0"),
            RegistryValueType.DWord => BitConverter.GetBytes(0x01020304),
            RegistryValueType.QWord => BitConverter.GetBytes(0x0102030405060708L),
            _ => [1, 2, 3, 0, 255],
        };

        _registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "v", kind, data);
        RegistryValue read = _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "v");

        Assert.Equal(kind, read.Kind);
        Assert.Equal(data, read.Bytes); // 확장 문자열도 환경 변수를 펼치지 않고 원본 그대로 읽는다.
    }

    [Fact]
    public void MissingKey_And_MissingValue_AreDistinguished()
    {
        Assert.Equal(RegistryReadStatus.KeyNotFound,
            _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "x").Status);

        _registry.SetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "present", RegistryValueType.DWord, BitConverter.GetBytes(1));

        Assert.Equal(RegistryReadStatus.ValueNotFound,
            _registry.GetValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "absent").Status);
        Assert.False(_registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root, "absent"));
        Assert.False(_registry.DeleteValue(RegistryHiveId.CurrentUser, RegistryViewId.Registry64, _root + "_none", "absent"));
    }

    [Fact]
    public void Views_ReturnDifferentValues_ForRedirectedLocalMachineKey()
    {
        // HKLM\SOFTWARE는 WOW64에서 32비트 뷰로 리디렉션되어 ProgramFilesDir 값이 뷰마다 다르다(읽기 전용).
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion";
        string v64 = Encoding.Unicode.GetString(_registry.GetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry64, key, "ProgramFilesDir").Bytes).TrimEnd('\0');
        string v32 = Encoding.Unicode.GetString(_registry.GetValue(RegistryHiveId.LocalMachine, RegistryViewId.Registry32, key, "ProgramFilesDir").Bytes).TrimEnd('\0');

        Assert.EndsWith("Program Files", v64);
        Assert.EndsWith("Program Files (x86)", v32);
    }
}
