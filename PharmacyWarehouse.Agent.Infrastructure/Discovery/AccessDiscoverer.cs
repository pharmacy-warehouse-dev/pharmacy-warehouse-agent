using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

/// <param name="Path">Folder to start from.</param>
/// <param name="MaxDepth">0 = only this folder, 1 = plus its sub-folders, and so on.</param>
public sealed record SearchRoot(string Path, int MaxDepth);

public sealed class AccessDiscoveryOptions
{
    public IReadOnlyList<SearchRoot> Roots { get; init; } = DefaultRoots();

    /// <summary>Stop after this many files, so a huge disk can never produce a huge list.</summary>
    public int MaxResults { get; init; } = 200;

    /// <summary>Sub-folders with these names are never entered (system, program and cache folders).</summary>
    public IReadOnlySet<string> ExcludedFolderNames { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Windows", "Program Files", "Program Files (x86)", "$Recycle.Bin", "System Volume Information",
        "Recovery", "AppData", "node_modules", ".git", "Templates"
    };

    public IReadOnlySet<string> Extensions { get; init; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".accdb", ".mdb"
    };

    /// <summary>
    /// Where pharmacy systems usually keep their files: user folders, ProgramData, and a shallow look at each fixed drive.
    /// Nothing here is guaranteed to exist; missing folders are skipped. The Worker runs as SYSTEM, which can read C:\Users\*.
    /// </summary>
    public static IReadOnlyList<SearchRoot> DefaultRoots()
    {
        var roots = new List<SearchRoot>();

        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
        if (!string.IsNullOrEmpty(systemRoot))
        {
            var users = Path.Combine(systemRoot, "Users");
            if (Directory.Exists(users))
            {
                try
                {
                    foreach (var profile in Directory.EnumerateDirectories(users))
                    {
                        roots.Add(new SearchRoot(Path.Combine(profile, "Documents"), 6));
                        roots.Add(new SearchRoot(Path.Combine(profile, "Desktop"), 4));
                        roots.Add(new SearchRoot(Path.Combine(profile, "Downloads"), 3));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // can't list user profiles: the other roots still work
                }
            }
        }

        roots.Add(new SearchRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), 4));
        roots.Add(new SearchRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonDocuments), 5));

        try
        {
            foreach (var drive in DriveInfo.GetDrives())
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                    roots.Add(new SearchRoot(drive.RootDirectory.FullName, 3));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // drive list unavailable: skip it
        }

        return roots;
    }
}

/// <summary>
/// Looks for .accdb/.mdb files in the configured folders only (never the whole disk).
/// Folders it can't open are skipped silently: that is normal, not a failure.
/// The CancellationToken is checked before every folder, so the scan stops quickly when the time limit hits.
/// </summary>
public sealed class AccessDiscoverer : IServerDiscoverer
{
    private readonly AccessDiscoveryOptions _options;

    public AccessDiscoverer(AccessDiscoveryOptions? options = null) =>
        _options = options ?? new AccessDiscoveryOptions();

    public DatabaseProvider Provider => DatabaseProvider.Access;

    public Task<IReadOnlyList<DiscoveryCandidate>> DiscoverAsync(CancellationToken ct)
    {
        var found = new Dictionary<string, DiscoveryCandidate>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in _options.Roots)
        {
            ct.ThrowIfCancellationRequested();
            if (found.Count >= _options.MaxResults) break;
            if (!Directory.Exists(root.Path)) continue;

            ScanRoot(root, found, ct);
        }

        return Task.FromResult<IReadOnlyList<DiscoveryCandidate>>(found.Values.ToList());
    }

    private void ScanRoot(SearchRoot root, Dictionary<string, DiscoveryCandidate> found, CancellationToken ct)
    {
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((root.Path, 0));

        while (pending.Count > 0 && found.Count < _options.MaxResults)
        {
            ct.ThrowIfCancellationRequested();
            var (folder, depth) = pending.Pop();

            try
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                {
                    if (found.Count >= _options.MaxResults) return;
                    if (!IsAccessFile(file)) continue;

                    found.TryAdd(file, new DiscoveryCandidate(
                        DatabaseProvider.Access,
                        DisplayName: Path.GetFileName(file),
                        Location: file,
                        State: CandidateState.FileFound,
                        Credentials: CredentialRequirement.Unknown)); // a database password can't be detected without opening it
                }

                if (depth >= root.MaxDepth) continue;

                foreach (var sub in Directory.EnumerateDirectories(folder))
                {
                    if (_options.ExcludedFolderNames.Contains(Path.GetFileName(sub))) continue;
                    if (IsLink(sub)) continue; // junctions/symlinks can loop forever

                    pending.Push((sub, depth + 1));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                // Folder is protected, was deleted while scanning, or is on a disconnected drive: skip it.
            }
        }
    }

    private bool IsAccessFile(string path)
    {
        var name = Path.GetFileName(path);
        if (name.StartsWith("~$", StringComparison.Ordinal)) return false; // lock/temp files

        return _options.Extensions.Contains(Path.GetExtension(name));
    }

    private static bool IsLink(string folder)
    {
        try { return new DirectoryInfo(folder).Attributes.HasFlag(FileAttributes.ReparsePoint); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return true; }
    }
}
