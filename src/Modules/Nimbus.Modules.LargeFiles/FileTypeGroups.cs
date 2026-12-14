namespace Nimbus.Modules.LargeFiles;

internal static class FileTypeGroups
{
    private static readonly Dictionary<string, FileTypeGroup> ByExtension = Build();

    public static FileTypeGroup Of(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return ByExtension.GetValueOrDefault(ext, FileTypeGroup.Other);
    }

    private static Dictionary<string, FileTypeGroup> Build()
    {
        var map = new Dictionary<string, FileTypeGroup>(StringComparer.OrdinalIgnoreCase);
        void Add(FileTypeGroup g, params string[] exts)
        {
            foreach (var e in exts) map[e] = g;
        }

        Add(FileTypeGroup.Video, ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm", ".m4v", ".ts");
        Add(FileTypeGroup.Audio, ".mp3", ".wav", ".flac", ".aac", ".m4a", ".ogg", ".wma");
        Add(FileTypeGroup.Image, ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".psd", ".raw", ".heic");
        Add(FileTypeGroup.Archive, ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".cab");
        Add(FileTypeGroup.DiskImage, ".iso", ".img", ".vhd", ".vhdx", ".vmdk", ".wim", ".esd", ".bin");
        Add(FileTypeGroup.Document, ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".csv");
        return map;
    }
}
