using System.Text;
using Nimbus.Engine.Abstractions;
using Nimbus.Testing.Fakes;

namespace Nimbus.Modules.Tests;

/// <summary>F-06 테스트 공용: 키 경로·초기 바이트·시드 도우미.</summary>
internal static class StartupSeeds
{
    public const string RunUserKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string RunMachine64Key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    public const string RunMachine32Key = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
    public const string ApprovedRunKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public const string ApprovedRun32Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";

    /// <summary>작업 관리자가 '사용'으로 기록하는 형식(첫 DWORD 2, 시각 0).</summary>
    public static readonly byte[] Enabled = [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    /// <summary>다른 도구가 남겼을 법한 비표준 값(06 = 사용). 롤백 후 바이트가 그대로여야 한다.</summary>
    public static readonly byte[] EnabledVariant = [6, 0, 0, 0, 0xAA, 0xBB, 0xCC, 0xDD, 1, 2, 3, 4];

    public static byte[] Command(string text) => Encoding.Unicode.GetBytes(text + "\0");

    public static void SeedUser(ModuleTestEnvironment env)
    {
        env.Registry.Seed("HKCU", "64", RunUserKey, "Alpha", "REG_SZ", Command(@"C:\Alpha\alpha.exe"));
        env.Registry.Seed("HKCU", "64", RunUserKey, "Beta", "REG_SZ", Command(@"C:\Beta\beta.exe"));
        env.Registry.Seed("HKCU", "64", ApprovedRunKey, "Alpha", "REG_BINARY", EnabledVariant);
        // Beta는 승인 값이 없다(= 사용). 롤백하면 값이 다시 사라져야 한다.
        env.Registry.Seed("HKCU", "64", @"Software\Unrelated", "Other", "REG_SZ", [5, 0]);
    }

    public static void SeedMachine(ModuleTestEnvironment env)
    {
        env.Host = HostKind.Elevated;
        env.Scope = ChangeScope.Machine;
        env.Registry.Seed("HKLM", "64", RunMachine64Key, "Contoso", "REG_SZ", Command(@"C:\Contoso\c.exe"));
        env.Registry.Seed("HKLM", "64", RunMachine32Key, "Fabrikam", "REG_SZ", Command(@"C:\Fabrikam\f.exe"));
        env.Registry.Seed("HKLM", "64", ApprovedRunKey, "Contoso", "REG_BINARY", Enabled);
        env.Registry.Seed("HKLM", "64", ApprovedRun32Key, "Fabrikam", "REG_BINARY", EnabledVariant);
    }
}
