using Nimbus.Core.Paths;
using Xunit;

namespace Nimbus.Core.Tests;

public class PathNormalizerTests
{
    [Theory]
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp")]
    [InlineData(@"c:\Windows\Temp", @"C:\Windows\Temp")]                    // 드라이브 문자 대문자화
    [InlineData(@"C:\Windows\Temp\", @"C:\Windows\Temp")]                   // 후행 구분자
    [InlineData(@"C:\Windows\Temp\\\", @"C:\Windows\Temp")]                 // 후행 구분자 여러 개
    [InlineData(@"C:\Windows\\Temp", @"C:\Windows\Temp")]                   // 중복 구분자
    [InlineData(@"C:/Windows/Temp", @"C:\Windows\Temp")]                    // 슬래시
    [InlineData(@"C:\Windows\.\Temp", @"C:\Windows\Temp")]                  // 현재 폴더
    [InlineData(@"C:\Windows\System32\..\Temp", @"C:\Windows\Temp")]        // .. 제거
    [InlineData(@"C:\a\b\c\..\..\d", @"C:\a\d")]
    [InlineData(@"C:\a\..", @"C:\")]                                        // 루트로 복귀
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:", null)]                                              // 드라이브 상대 경로
    [InlineData(@"\\?\C:\Windows\Temp", @"C:\Windows\Temp")]               // \\?\ 접두사
    [InlineData(@"\\?\c:\Windows\Temp\", @"C:\Windows\Temp")]
    [InlineData(@"C:\Users\Jo Kim\AppData\Local\Temp", @"C:\Users\Jo Kim\AppData\Local\Temp")] // 공백
    [InlineData(@"C:\Temp\file~.tmp", @"C:\Temp\file~.tmp")]              // ~ 뒤에 숫자 없음
    public void Normalize_ValidInputs(string input, string? expected)
    {
        var result = PathNormalizer.Normalize(input);
        if (expected is null)
        {
            Assert.False(result.IsValid);
        }
        else
        {
            Assert.True(result.IsValid, result.Rejection.ToString());
            Assert.Equal(expected, result.Path);
        }
    }

    [Theory]
    [InlineData(null, PathRejection.Empty)]
    [InlineData("", PathRejection.Empty)]
    [InlineData("   ", PathRejection.Empty)]
    [InlineData(@"C:\..", PathRejection.EscapesRoot)]                        // .. 로 루트 탈출
    [InlineData(@"C:\Windows\..\..\Temp", PathRejection.EscapesRoot)]
    [InlineData(@"C:\a\..\..\..\Windows", PathRejection.EscapesRoot)]
    [InlineData(@"\\server\share\x", PathRejection.Unc)]                    // UNC
    [InlineData(@"\\?\UNC\server\share\x", PathRejection.Unc)]
    [InlineData(@"//server/share/x", PathRejection.Unc)]
    [InlineData(@"\\.\C:\Windows", PathRejection.Device)]                   // 장치 경로
    [InlineData(@"\\.\PhysicalDrive0", PathRejection.Device)]
    [InlineData(@"\\?\GLOBALROOT\Device\HarddiskVolume1", PathRejection.Device)]
    [InlineData(@"\\?\Volume{12345678-1234-1234-1234-123456789012}\x", PathRejection.Device)]
    [InlineData(@"\??\C:\Windows", PathRejection.Device)]
    [InlineData(@"C:\Temp\CON", PathRejection.Device)]                      // 예약 장치 이름
    [InlineData(@"C:\Temp\nul.txt", PathRejection.Device)]
    [InlineData(@"C:\Temp\com1", PathRejection.Device)]
    [InlineData(@"Windows\Temp", PathRejection.NotRooted)]                  // 상대 경로
    [InlineData(@"\Windows\Temp", PathRejection.NotRooted)]
    [InlineData(@"C:Windows\Temp", PathRejection.NotRooted)]
    [InlineData(@".\Temp", PathRejection.NotRooted)]
    [InlineData(@"C:\PROGRA~1\App", PathRejection.ShortName)]               // 8.3 짧은 이름
    [InlineData(@"C:\Users\LONGUS~2\AppData", PathRejection.ShortName)]
    [InlineData(@"C:\Temp\file.txt:stream", PathRejection.AlternateStream)] // 대체 데이터 스트림
    [InlineData(@"C:\Temp\file::$DATA", PathRejection.AlternateStream)]
    [InlineData(@"C:\Temp\a*", PathRejection.Wildcard)]
    [InlineData(@"C:\Temp\a?.txt", PathRejection.Wildcard)]
    [InlineData(@"C:\Temp\a|b", PathRejection.InvalidCharacter)]
    [InlineData(@"C:\Temp\a<b", PathRejection.InvalidCharacter)]
    [InlineData(@"C:\Temp\x.", PathRejection.TrailingDotOrSpace)]           // 후행 점·공백
    [InlineData("C:\\Temp\\x ", PathRejection.TrailingDotOrSpace)]
    [InlineData(@"C:\Temp\...", PathRejection.TrailingDotOrSpace)]
    [InlineData("C:\\Temp\\a\0b", PathRejection.InvalidCharacter)]          // 제어 문자
    public void Normalize_RejectsWithReason(string? input, PathRejection expected)
    {
        var result = PathNormalizer.Normalize(input);
        Assert.False(result.IsValid);
        Assert.Null(result.Path);
        Assert.Equal(expected, result.Rejection);
    }

    [Theory]
    [InlineData(@"C:\Windows\Temp", @"C:\windows\TEMP", true)]
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp\", true)]
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp2", false)]
    [InlineData(@"C:\Windows\Temp", @"D:\Windows\Temp", false)]
    public void AreEqual_IgnoresCaseAndTrailingSeparator(string a, string b, bool expected) =>
        Assert.Equal(expected, PathComparer.AreEqual(a, b));

    [Theory]
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp\a\b", false, true)]
    [InlineData(@"C:\Windows\Temp", @"C:\WINDOWS\temp\A", false, true)]        // 대소문자
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp", false, false)]         // 루트 자체 제외
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp", true, true)]
    [InlineData(@"C:\Windows\Temp", @"C:\Windows\Temp2\a", false, false)]      // 접두 문자열만 같음
    [InlineData(@"C:\Windows\Temp", @"C:\Windows", false, false)]              // 상위
    [InlineData(@"C:\Windows\Temp", @"D:\Windows\Temp\a", false, false)]       // 다른 드라이브
    public void IsUnder_IsSegmentBased(string parent, string child, bool includeSelf, bool expected) =>
        Assert.Equal(expected, PathComparer.IsUnder(parent, child, includeSelf));
}
