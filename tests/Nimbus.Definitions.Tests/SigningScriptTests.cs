using System.Diagnostics;
using Xunit;

namespace Nimbus.Definitions.Tests;

/// <summary>build\new-definition-key.ps1 → build\sign-definitions.ps1로 만든 서명을 로더가 받아들이는지, 개인 키가 저장소에 없는지 확인한다.</summary>
public sealed class SigningScriptTests : IDisposable
{
    private readonly string _work = Path.Combine(Path.GetTempPath(), "nimbus-sign-" + Guid.NewGuid().ToString("N"));

    public SigningScriptTests() => Directory.CreateDirectory(_work);

    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void 스크립트로_서명한_샘플을_로더가_받아들이고_변조하면_거부한다()
    {
        var pwsh = FindPwsh();
        Assert.SkipUnless(pwsh is not null, "PowerShell 7(pwsh)이 필요합니다.");

        var keys = Path.Combine(_work, "keys");
        var build = Path.Combine(AppContext.BaseDirectory, "build");
        Run(pwsh!, Path.Combine(build, "new-definition-key.ps1"), "-KeyId", "script-test", "-KeysDir", keys);

        var privatePem = Path.Combine(keys, "script-test.private.pem");
        var publicBase64 = File.ReadAllText(Path.Combine(keys, "script-test.public.txt"));
        Assert.True(File.Exists(privatePem));

        var definition = Path.Combine(_work, "cleanup-rules.json");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "data", "cleanup-rules.json"), definition);
        Run(pwsh!, Path.Combine(build, "sign-definitions.ps1"), "-Path", definition, "-KeyId", "script-test", "-KeysDir", keys);

        var ring = DefinitionKeyRing.FromBase64(new Dictionary<string, string> { ["script-test"] = publicBase64 });
        var loader = new DefinitionLoader(ring, new InMemoryHighWaterStore(), new Version(1, 0, 0));
        var candidate = new DefinitionCandidate("script", definition, definition + ".sig");

        Assert.Equal("2026.12.01", loader.Verify(candidate).Version);

        File.AppendAllText(definition, "\n");
        Assert.Equal(DefinitionRejection.SignatureInvalid, Assert.Throws<DefinitionRejectedException>(() => loader.Verify(candidate)).Reason);
    }

    [Fact]
    public void 개인_키_패턴이_gitignore에_있고_저장소에_개인_키가_없다()
    {
        var root = FindRepoRoot();
        Assert.SkipUnless(root is not null, "저장소 루트를 찾을 수 없습니다.");

        var ignore = File.ReadAllLines(Path.Combine(root!, ".gitignore")).Select(l => l.Trim()).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("keys/", ignore);
        Assert.Contains("*.pem", ignore);
        Assert.Contains("*.key", ignore);
        Assert.Contains("*.private.*", ignore);

        var marker = "PRIVATE " + "KEY-----";
        var offenders = new List<string>();
        foreach (var dir in new[] { "src", "tests", "build", "data", "docs", "tools", "installer" })
        {
            var full = Path.Combine(root!, dir);
            if (!Directory.Exists(full))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
            {
                if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                    || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                {
                    continue;
                }

                if (new FileInfo(file).Length < 1_000_000 && File.ReadAllText(file).Contains(marker, StringComparison.Ordinal))
                {
                    offenders.Add(file);
                }
            }
        }

        Assert.Empty(offenders);
        Assert.False(Directory.Exists(Path.Combine(root!, "keys")) && TrackedByGit(root!, "keys"), "keys\\ 아래 파일이 git에 추적되고 있습니다.");
    }

    private static bool TrackedByGit(string root, string subPath)
    {
        using var git = new Process
        {
            StartInfo = new ProcessStartInfo("git", $"ls-files -- {subPath}")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        try
        {
            git.Start();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }

        var output = git.StandardOutput.ReadToEnd();
        git.WaitForExit();
        return output.Trim().Length > 0;
    }

    private static void Run(string pwsh, string script, params string[] args)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(pwsh)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };
        foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-File", script }.Concat(args))
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.Start();
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"{Path.GetFileName(script)} 실패({process.ExitCode}): {output}{error.Result}");
    }

    private static string? FindPwsh()
    {
        var names = new[] { "pwsh.exe" };
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var name in names)
            {
                var candidate = Path.Combine(dir.Trim(), name);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static string? FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Nimbus.slnx")))
            {
                return dir.FullName;
            }
        }

        return null;
    }
}
