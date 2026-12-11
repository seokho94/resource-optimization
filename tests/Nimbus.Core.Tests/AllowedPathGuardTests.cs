using Nimbus.Core.Paths;
using Xunit;

namespace Nimbus.Core.Tests;

public class AllowedPathGuardTests
{
    private static readonly AllowedRootSet Roots = AllowedRootSet.Create(new Dictionary<AllowedRootId, IReadOnlyList<string>>
    {
        [AllowedRootId.UserTemp] = [@"C:\Users\u\AppData\Local\Temp"],
    });

    [Theory]
    [InlineData(@"C:\Users\u\AppData\Local\Temp")]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\a\b.tmp")]
    [InlineData(@"c:/users/u/appdata/local/temp/./a/../b")]
    public void InsideRoot_IsOk(string path) =>
        Assert.True(AllowedPathGuard.Check(Roots, AllowedRootId.UserTemp, path).IsOk);

    [Theory]
    [InlineData(@"C:\Users\u\AppData\Local\Temp2\a")]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\..\Secret")]
    [InlineData(@"D:\Users\u\AppData\Local\Temp\a")]
    [InlineData(@"C:\Windows\System32")]
    public void OutsideRoot_IsRejected(string path) =>
        Assert.Equal(PathGuardStatus.OutsideAllowedRoot, AllowedPathGuard.Check(Roots, AllowedRootId.UserTemp, path).Status);

    [Fact]
    public void OtherRootId_IsRejected() =>
        Assert.Equal(PathGuardStatus.OutsideAllowedRoot,
            AllowedPathGuard.Check(Roots, AllowedRootId.WindowsTemp, @"C:\Users\u\AppData\Local\Temp\a").Status);

    [Theory]
    [InlineData(null, PathRejection.Empty)]
    [InlineData(@"relative\path", PathRejection.NotRooted)]
    [InlineData(@"\\server\share\x", PathRejection.Unc)]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\a*", PathRejection.Wildcard)]
    [InlineData(@"C:\Users\u\AppData\Local\Temp\a.txt:stream", PathRejection.AlternateStream)]
    public void InvalidPath_IsRejectedWithReason(string? path, PathRejection reason)
    {
        var result = AllowedPathGuard.Check(Roots, AllowedRootId.UserTemp, path);
        Assert.Equal(PathGuardStatus.InvalidPath, result.Status);
        Assert.Equal(reason, result.Rejection);
    }

    [Fact]
    public void ChainFromRoot_ListsEachStep() =>
        Assert.Equal(
            [@"C:\Users\u\AppData\Local\Temp", @"C:\Users\u\AppData\Local\Temp\a", @"C:\Users\u\AppData\Local\Temp\a\b"],
            AllowedPathGuard.ChainFromRoot(Roots, AllowedRootId.UserTemp, @"C:\Users\u\AppData\Local\Temp\a\b"));
}
