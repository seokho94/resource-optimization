// 설계 근거: docs/design/modules.md 3.6.2절. 폴더를 하나씩 읽어(ILargeFileSystem) 폴더 크기 트리와 상위 N개 파일(최소 힙)을 함께 만든다.
// 재분석 지점은 따라가지 않고, 시스템 폴더는 크기만 집계하며, 온라인 전용 파일은 로컬 용량에서 뺀다.
using System.Collections.Immutable;
using Nimbus.Core.Platform;
using Nimbus.Engine.Abstractions;

namespace Nimbus.Modules.LargeFiles;

public sealed class LargeFileScanner(ILargeFileSystem fs, IClock clock)
{
    // FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS(0x400000)는 FileAttributes에 이름이 없다.
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;
    private const FileAttributes RecallOnOpen = (FileAttributes)0x40000;

    public static bool IsCloudOnly(FileAttributes a) => (a & (RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline)) != 0;

    public LargeFileSnapshot Scan(LargeFileScanOptions options, IProgress<LargeFileSnapshot>? partial, CancellationToken ct)
    {
        var root = Normalize(options.Root ?? fs.DefaultRoot);
        var systemFolders = fs.SystemFolders.Select(Normalize).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rootNode = new Node(NameOf(root), root);
        var top = new PriorityQueue<LargeFileInfo, (long, string)>();
        var state = new State();
        var lastReport = clock.UtcNow;

        // 깊이 우선. 시스템 폴더 안은 Node 없이 크기만 합친다.
        var stack = new Stack<(Node? Node, string Path, bool InSystem)>();
        stack.Push((rootNode, root, systemFolders.Contains(root)));
        while (stack.Count > 0)
        {
            if (ct.IsCancellationRequested)
            {
                state.Cancelled = true;
                break;
            }

            var (node, path, inSystem) = stack.Pop();
            var listing = fs.ListDirectory(path);
            state.Folders++;
            if (listing.AccessDenied)
            {
                state.Denied++;
                continue;
            }

            foreach (var e in listing.Entries)
            {
                var full = Join(path, e.Name);
                if ((e.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    state.Reparse++; // 파일이든 폴더든 따라가지 않는다.
                    continue;
                }

                if (e.IsDirectory)
                {
                    var childSystem = inSystem || systemFolders.Contains(full);
                    var child = childSystem ? null : node!.Child(e.Name, full);
                    stack.Push((child, full, childSystem));
                    continue;
                }

                if (IsCloudOnly(e.Attributes))
                {
                    state.CloudFiles++;
                    state.CloudBytes += e.Size;
                    if (!inSystem && e.Size >= options.MinBytes)
                        Offer(top, options, new LargeFileInfo(full, e.Size, e.LastWriteUtc, FileTypeGroups.Of(e.Name), true));
                    continue;
                }

                state.TotalFiles++;
                state.TotalBytes += e.Size;
                if (inSystem)
                {
                    state.SystemBytes += e.Size;
                    state.SystemFiles++;
                    continue;
                }

                node!.Add(e.Size);
                if (e.Size >= options.MinBytes)
                    Offer(top, options, new LargeFileInfo(full, e.Size, e.LastWriteUtc, FileTypeGroups.Of(e.Name), false));
            }

            var now = clock.UtcNow;
            if (partial is not null && now - lastReport >= options.PartialInterval)
            {
                lastReport = now;
                partial.Report(Build(root, rootNode, top, state, options, isFinal: false, options.PartialTreeDepth));
            }
        }

        return Build(root, rootNode, top, state, options, isFinal: !state.Cancelled, int.MaxValue);
    }

    private static void Offer(PriorityQueue<LargeFileInfo, (long, string)> top, LargeFileScanOptions options, LargeFileInfo file)
    {
        if (options.TopCount <= 0)
            return;
        // 최소 힙: 가장 작은 것이 맨 위. 크기가 같으면 경로 순으로 내보내 결과가 결정적이다.
        top.Enqueue(file, (file.Size, file.FullPath));
        if (top.Count > options.TopCount)
            top.Dequeue();
    }

    private static LargeFileSnapshot Build(string root, Node rootNode, PriorityQueue<LargeFileInfo, (long, string)> top, State s,
        LargeFileScanOptions options, bool isFinal, int depth)
    {
        var files = top.UnorderedItems.Select(i => i.Element)
            .OrderByDescending(f => f.Size).ThenBy(f => f.FullPath, StringComparer.OrdinalIgnoreCase).ToArray();
        return new LargeFileSnapshot(root, rootNode.ToRecord(depth), files, new SystemFolderGroup(s.SystemBytes, s.SystemFiles),
            s.TotalBytes, s.TotalFiles, s.CloudFiles, s.CloudBytes, s.Denied, s.Reparse, isFinal, s.Cancelled, s.Folders);
    }

    private static string Normalize(string path) => path.Length > 3 ? path.TrimEnd('\\', '/') : path;

    private static string Join(string dir, string name) => dir.EndsWith('\\') ? dir + name : dir + "\\" + name;

    private static string NameOf(string path) => Path.GetFileName(path) is { Length: > 0 } n ? n : path;

    private sealed class State
    {
        public long TotalBytes, TotalFiles, CloudFiles, CloudBytes, SystemBytes, SystemFiles;
        public int Denied, Reparse, Folders;
        public bool Cancelled;
    }

    private sealed class Node(string name, string path)
    {
        private readonly List<Node> _children = [];
        private long _bytes, _files;

        public Node Child(string childName, string childPath)
        {
            var n = new Node(childName, childPath);
            n.Parent = this;
            _children.Add(n);
            return n;
        }

        private Node? Parent { get; set; }

        public void Add(long size)
        {
            for (var n = this; n is not null; n = n.Parent)
            {
                n._bytes += size;
                n._files++;
            }
        }

        public FolderNode ToRecord(int depth) => new(name, path, _bytes, _files,
            depth <= 0
                ? ImmutableArray<FolderNode>.Empty
                : [.. _children.OrderByDescending(c => c._bytes).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).Select(c => c.ToRecord(depth - 1))]);

        private string Name => name;
    }
}
