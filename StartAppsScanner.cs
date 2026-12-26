using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace CustomDock;

internal sealed class StartAppDto
{
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public string Icon { get; set; } = string.Empty;
    public bool IsFolder { get; set; }
    public bool IsNew { get; set; }
    public List<StartAppDto>? Children { get; set; }
}

internal sealed class StartMenuDataDto
{
    public string UserName { get; set; } = string.Empty;
    public List<StartAppDto> Recent { get; set; } = new();
    public List<StartAppDto> Entries { get; set; } = new();
}

internal static class StartAppsScanner
{
    private const uint SHGFI_ICON = 0x000000100;
    private const uint SHGFI_LARGEICON = 0x000000000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath, uint dwFileAttributes,
        ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Dictionary<string, string> IconCache =
        new(StringComparer.OrdinalIgnoreCase);

    public static StartMenuDataDto Scan()
    {
        string commonDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
            "Programs");
        string userDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            "Programs");

        var rootApps = new Dictionary<string, (StartAppDto Dto, DateTime Created)>(
            StringComparer.OrdinalIgnoreCase);
        var folders = new Dictionary<string, Dictionary<string, (StartAppDto Dto, DateTime Created)>>(
            StringComparer.OrdinalIgnoreCase);
        var allApps = new List<(StartAppDto Dto, DateTime Created)>();

        DateTime newThreshold = DateTime.UtcNow.AddDays(-7);

        foreach (string baseDir in new[] { commonDir, userDir })
        {
            if (!Directory.Exists(baseDir)) continue;

            ScanFiles(baseDir, rootApps, allApps, newThreshold);

            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(baseDir))
                {
                    string folderName = Path.GetFileName(subDir);
                    if (string.IsNullOrWhiteSpace(folderName)) continue;
                    if (folderName.Equals("Startup", StringComparison.OrdinalIgnoreCase)) continue;

                    if (!folders.TryGetValue(folderName, out var map))
                    {
                        map = new Dictionary<string, (StartAppDto, DateTime)>(
                            StringComparer.OrdinalIgnoreCase);
                        folders[folderName] = map;
                    }

                    ScanFolderRecursive(subDir, map, allApps, newThreshold);
                }
            }
            catch { }
        }

        var entries = new List<StartAppDto>();
        foreach (var kv in rootApps.Values)
            entries.Add(kv.Dto);

        foreach (var (folderName, childMap) in folders)
        {
            if (childMap.Count == 0) continue;
            var children = childMap.Values
                .Select(x => x.Dto)
                .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            entries.Add(new StartAppDto
            {
                Name = folderName,
                IsFolder = true,
                Children = children
            });
        }

        entries.Sort((a, b) =>
            StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));

        var recent = allApps
            .GroupBy(x => x.Dto.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Created).First())
            .OrderByDescending(x => x.Created)
            .Take(8)
            .Select(x => x.Dto)
            .ToList();

        return new StartMenuDataDto
        {
            UserName = Environment.UserName,
            Recent = recent,
            Entries = entries
        };
    }

    private static void ScanFiles(
        string dir,
        Dictionary<string, (StartAppDto, DateTime)> target,
        List<(StartAppDto, DateTime)> allApps,
        DateTime newThreshold)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                string ext = Path.GetExtension(file);
                if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) &&
                    !ext.Equals(".url", StringComparison.OrdinalIgnoreCase))
                    continue;

                string name = Path.GetFileNameWithoutExtension(file).Trim();
                if (string.IsNullOrWhiteSpace(name)) continue;

                DateTime created = File.GetCreationTimeUtc(file);
                var dto = new StartAppDto
                {
                    Name = name,
                    Path = file,
                    Icon = ExtractIcon(file),
                    IsFolder = false,
                    IsNew = created >= newThreshold
                };

                if (!target.ContainsKey(name))
                    target[name] = (dto, created);

                allApps.Add((dto, created));
            }
        }
        catch { }
    }

    private static void ScanFolderRecursive(
        string dir,
        Dictionary<string, (StartAppDto, DateTime)> target,
        List<(StartAppDto, DateTime)> allApps,
        DateTime newThreshold)
    {
        ScanFiles(dir, target, allApps, newThreshold);
        try
        {
            foreach (string sub in Directory.EnumerateDirectories(dir))
                ScanFolderRecursive(sub, target, allApps, newThreshold);
        }
        catch { }
    }

    private static string ExtractIcon(string filePath)
    {
        if (IconCache.TryGetValue(filePath, out string? cached))
            return cached;

        string encoded = string.Empty;
        try
        {
            var shinfo = new SHFILEINFO();
            IntPtr res = SHGetFileInfo(
                filePath, 0, ref shinfo,
                (uint)Marshal.SizeOf<SHFILEINFO>(),
                SHGFI_ICON | SHGFI_LARGEICON);

            if (res != IntPtr.Zero && shinfo.hIcon != IntPtr.Zero)
            {
                try
                {
                    using var ico = Icon.FromHandle(shinfo.hIcon);
                    using var bmp = ico.ToBitmap();
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    encoded = "data:image/png;base64," + Convert.ToBase64String(ms.ToArray());
                }
                finally
                {
                    DestroyIcon(shinfo.hIcon);
                }
            }
        }
        catch { }

        IconCache[filePath] = encoded;
        return encoded;
    }
}