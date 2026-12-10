namespace Nimbus.Storage;

/// <summary>임시 파일 → flush → 원자 교체 쓰기.</summary>
public static class AtomicFile
{
    /// <param name="beforeCommit">임시 파일을 다 쓴 뒤 교체 직전에 호출된다. 테스트에서 예외를 주입하는 용도.</param>
    public static void WriteAllBytes(string path, ReadOnlySpan<byte> content, Action<string>? beforeCommit = null)
    {
        var dir = Path.GetDirectoryName(path) ?? throw new ArgumentException("디렉터리가 없는 경로입니다.", nameof(path));
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            {
                fs.Write(content);
                fs.Flush(flushToDisk: true);
            }

            beforeCommit?.Invoke(temp);

            if (File.Exists(path))
            {
                File.Replace(temp, path, destinationBackupFileName: null);
            }
            else
            {
                File.Move(temp, path);
            }
        }
        catch
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
