using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PwaRename
{
    public class BrowserUserDataSpec
    {
        public BrowserKind Browser { get; set; }
        public string ChannelName { get; set; }
        public string UserDataPath { get; set; }
    }

    /// <summary>
    /// Encapsulates filesystem and registry roots so PwaService can run against
    /// either the live Windows environment or an isolated test directory.
    /// </summary>
    public class PwaEnvironment
    {
        public List<BrowserUserDataSpec> Browsers { get; set; }
        public string StartMenuProgramsDir { get; set; }
        public string DesktopDir { get; set; }
        public string SecondaryDesktopDir { get; set; }
        public string TaskbarPinnedDir { get; set; }
        public string StartPinnedDir { get; set; }
        public string ImplicitPinnedDir { get; set; }
        public string FallbackIconsRoot { get; set; }
        public string MsixBackupRoot { get; set; }
        public bool UseWindowsRegistry { get; set; }
        public bool ScanMsixPackages { get; set; }
        public bool TriggerShellNotifications { get; set; }

        public static PwaEnvironment CreateDefault()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string desktopDir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string profileDesktop = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop");

            return new PwaEnvironment
            {
                Browsers = new List<BrowserUserDataSpec>
                {
                    new BrowserUserDataSpec { Browser = BrowserKind.Edge, ChannelName = "Edge", UserDataPath = Path.Combine(localAppData, @"Microsoft\Edge\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Edge, ChannelName = "Edge Beta", UserDataPath = Path.Combine(localAppData, @"Microsoft\Edge Beta\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Edge, ChannelName = "Edge Dev", UserDataPath = Path.Combine(localAppData, @"Microsoft\Edge Dev\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Edge, ChannelName = "Edge Canary", UserDataPath = Path.Combine(localAppData, @"Microsoft\Edge SxS\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Chrome, ChannelName = "Chrome", UserDataPath = Path.Combine(localAppData, @"Google\Chrome\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Chrome, ChannelName = "Chrome Beta", UserDataPath = Path.Combine(localAppData, @"Google\Chrome Beta\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Chrome, ChannelName = "Chrome Dev", UserDataPath = Path.Combine(localAppData, @"Google\Chrome Dev\User Data") },
                    new BrowserUserDataSpec { Browser = BrowserKind.Chrome, ChannelName = "Chrome Canary", UserDataPath = Path.Combine(localAppData, @"Google\Chrome SxS\User Data") },
                },
                StartMenuProgramsDir = Path.Combine(appData, @"Microsoft\Windows\Start Menu\Programs"),
                DesktopDir = desktopDir,
                SecondaryDesktopDir = string.Equals(desktopDir, profileDesktop, StringComparison.OrdinalIgnoreCase) ? null : profileDesktop,
                TaskbarPinnedDir = Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"),
                StartPinnedDir = Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\StartMenu"),
                ImplicitPinnedDir = Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\ImplicitAppShortcuts"),
                FallbackIconsRoot = Path.Combine(localAppData, @"PWA-Rename\Icons"),
                MsixBackupRoot = Path.Combine(localAppData, @"PWA-Rename\MsixBackups"),
                UseWindowsRegistry = true,
                ScanMsixPackages = true,
                TriggerShellNotifications = true
            };
        }
    }

    public class PwaService
    {
        private const string BackupDirName = ".pwa-rename-backup";
        private const string BackupMetaFileName = "meta.json";
        private const string CustomIconPrefix = "custom_icon_";
        private const string UninstallRegPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string AppModelPackagesRegPath = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

        private static readonly string[] ManifestIconSubDirs = new string[] { "Icons", "Icons Maskable", "Trusted Icons" };
        private static readonly Regex AppIdRegex = new Regex(@"--(?:uninstall-)?app-id=(?:""([^""]+)""|([^\s""]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ProfileDirRegex = new Regex(@"--profile-directory=(?:""([^""]+)""|([^\s""]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly PwaEnvironment _env;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();

        public PwaService(PwaEnvironment env = null)
        {
            _env = env ?? PwaEnvironment.CreateDefault();
        }

        public List<PwaApp> DiscoverAllApps()
        {
            var apps = new Dictionary<string, PwaApp>(StringComparer.OrdinalIgnoreCase);
            var profileDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // 1. Scan Browser User Data profiles & Web Applications\_crx_* folders
            foreach (var spec in _env.Browsers)
            {
                if (string.IsNullOrEmpty(spec.UserDataPath) || !Directory.Exists(spec.UserDataPath))
                    continue;

                LoadProfileDisplayNames(spec, profileDisplayNames);

                string[] profileDirs;
                try { profileDirs = Directory.GetDirectories(spec.UserDataPath); }
                catch { continue; }

                foreach (string profilePath in profileDirs)
                {
                    string profileName = Path.GetFileName(profilePath);
                    string webAppsDir = Path.Combine(profilePath, "Web Applications");
                    if (!Directory.Exists(webAppsDir))
                        continue;

                    string[] subDirs;
                    try { subDirs = Directory.GetDirectories(webAppsDir, "_crx_*"); }
                    catch { continue; }

                    foreach (string crxDir in subDirs)
                    {
                        string folderName = Path.GetFileName(crxDir);
                        if (string.IsNullOrEmpty(folderName) || folderName.Length <= 5)
                            continue;

                        // Chromium uses both _crx_<id> and _crx__<id>
                        string appId = folderName.Substring(5).TrimStart('_');
                        if (string.IsNullOrEmpty(appId)) continue;

                        var app = GetOrCreateApp(apps, spec.Browser, spec.ChannelName, profileName, appId, profileDisplayNames);
                        app.CrxDirectory = crxDir;
                        AttachManifestResourcesDirs(app, webAppsDir);

                        string icoFile = FindBestIcoInDirectory(crxDir);
                        if (!string.IsNullOrEmpty(icoFile))
                        {
                            if (string.IsNullOrEmpty(app.IconPath))
                                app.IconPath = icoFile;

                            if (string.IsNullOrEmpty(app.Name))
                            {
                                string baseName = Path.GetFileNameWithoutExtension(icoFile);
                                if (!baseName.StartsWith(CustomIconPrefix, StringComparison.OrdinalIgnoreCase))
                                    app.Name = baseName;
                            }
                        }
                    }
                }
            }

            // 2. Scan modern Edge MSIX Hosted PWAs (Windows 10/11 AppModel Repository)
            if (_env.ScanMsixPackages)
            {
                ScanEdgeMsixPwas(apps, profileDisplayNames);
            }

            // 3. Scan Windows Uninstall Registry entries (HKCU) for classic Chrome/Edge PWAs
            if (_env.UseWindowsRegistry)
            {
                ScanUninstallRegistry(apps, profileDisplayNames);
            }

            // 4. Scan Windows Shortcuts (.lnk) across Start Menu, Desktop, Taskbar, Start Pinned, ImplicitAppShortcuts
            ScanShortcutsDirectory(_env.StartMenuProgramsDir, ShortcutLocation.StartMenu, true, apps, profileDisplayNames);
            ScanShortcutsDirectory(_env.DesktopDir, ShortcutLocation.Desktop, false, apps, profileDisplayNames);
            if (!string.IsNullOrEmpty(_env.SecondaryDesktopDir))
                ScanShortcutsDirectory(_env.SecondaryDesktopDir, ShortcutLocation.Desktop, false, apps, profileDisplayNames);
            ScanShortcutsDirectory(_env.TaskbarPinnedDir, ShortcutLocation.Taskbar, false, apps, profileDisplayNames);
            ScanShortcutsDirectory(_env.StartPinnedDir, ShortcutLocation.StartPinned, false, apps, profileDisplayNames);
            ScanShortcutsDirectory(_env.ImplicitPinnedDir, ShortcutLocation.Taskbar, true, apps, profileDisplayNames);

            // 5. Filter, finalize display names, resolve icons, and sort
            var result = new List<PwaApp>();
            foreach (var app in apps.Values)
            {
                bool hasShortcuts = app.Shortcuts.Count > 0;
                bool hasUninstall = !string.IsNullOrEmpty(app.UninstallRegistrySubKey);
                bool hasCrxIco = !string.IsNullOrEmpty(app.CrxDirectory) && !string.IsNullOrEmpty(FindBestIcoInDirectory(app.CrxDirectory));

                if (!app.IsMsixPwa && !hasShortcuts && !hasUninstall && !hasCrxIco)
                    continue;

                PopulateBrowserDirsIfMissing(app);
                app.HasBackup = HasBackupForApp(app);

                // Determine best display name
                if (app.IsMsixPwa)
                {
                    // For MSIX PWAs, the package DisplayName in AppxManifest.xml is authoritative
                    if (string.IsNullOrWhiteSpace(app.Name))
                        app.Name = app.MsixIdentityName ?? app.AppId;
                }
                else
                {
                    var preferredShortcut = app.Shortcuts
                        .OrderBy(s => GetLocationPriority(s.Location))
                        .FirstOrDefault();

                    if (preferredShortcut != null)
                    {
                        string lnkName = Path.GetFileNameWithoutExtension(preferredShortcut.FilePath);
                        if (!string.IsNullOrWhiteSpace(lnkName))
                            app.Name = lnkName;
                    }
                    else if (!string.IsNullOrWhiteSpace(app.UninstallDisplayName))
                    {
                        app.Name = app.UninstallDisplayName;
                    }
                    else if (string.IsNullOrWhiteSpace(app.Name))
                    {
                        app.Name = app.AppId;
                    }
                }

                ResolveAppIcon(app);
                result.Add(app);
            }

            return result
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(a => a.BrowserChannel, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void ScanEdgeMsixPwas(Dictionary<string, PwaApp> apps, Dictionary<string, string> profileDisplayNames)
        {
            try
            {
                using (var repoKey = Registry.CurrentUser.OpenSubKey(AppModelPackagesRegPath, false))
                {
                    if (repoKey == null) return;

                    foreach (string pkgFullName in repoKey.GetSubKeyNames())
                    {
                        try
                        {
                            string rootFolder;
                            using (var pkgKey = repoKey.OpenSubKey(pkgFullName, false))
                            {
                                if (pkgKey == null) continue;
                                rootFolder = pkgKey.GetValue("PackageRootFolder") as string;
                            }

                            if (string.IsNullOrEmpty(rootFolder)) continue;

                            var info = MsixHelper.TryParseManifest(pkgFullName, rootFolder);
                            if (info == null) continue;

                            var app = GetOrCreateApp(apps, BrowserKind.Edge, info.BrowserChannel, info.ProfileDirName, info.AppId, profileDisplayNames);
                            app.IsMsixPwa = true;
                            app.MsixPackageFullName = info.PackageFullName;
                            app.MsixPackageFamilyName = info.PackageFamilyName;
                            app.MsixIdentityName = info.IdentityName;
                            app.MsixVersion = info.Version;
                            app.MsixInstallLocation = info.InstallLocation;
                            app.StartUrl = info.StartUrl;
                            app.Name = info.DisplayName;
                            if (!string.IsNullOrEmpty(info.BestLogoPath))
                                app.IconPath = info.BestLogoPath;
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void RefreshMsixPackageLocation(PwaApp app)
        {
            if (app == null || !app.IsMsixPwa || string.IsNullOrEmpty(app.MsixIdentityName)) return;
            try
            {
                using (var repoKey = Registry.CurrentUser.OpenSubKey(AppModelPackagesRegPath, false))
                {
                    if (repoKey == null) return;
                    string prefix = app.MsixIdentityName + "_";
                    foreach (string pkgFullName in repoKey.GetSubKeyNames())
                    {
                        if (!pkgFullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                            continue;

                        using (var pkgKey = repoKey.OpenSubKey(pkgFullName, false))
                        {
                            if (pkgKey == null) continue;
                            string rootFolder = pkgKey.GetValue("PackageRootFolder") as string;
                            var info = MsixHelper.TryParseManifest(pkgFullName, rootFolder);
                            if (info != null)
                            {
                                app.MsixPackageFullName = info.PackageFullName;
                                app.MsixPackageFamilyName = info.PackageFamilyName;
                                app.MsixVersion = info.Version;
                                app.MsixInstallLocation = info.InstallLocation;
                                if (!string.IsNullOrEmpty(info.BestLogoPath))
                                    app.IconPath = info.BestLogoPath;
                                break;
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private int GetLocationPriority(ShortcutLocation loc)
        {
            switch (loc)
            {
                case ShortcutLocation.StartMenu: return 0;
                case ShortcutLocation.Desktop: return 1;
                case ShortcutLocation.Taskbar: return 2;
                case ShortcutLocation.StartPinned: return 3;
                case ShortcutLocation.Startup: return 4;
                default: return 5;
            }
        }

        private void PopulateBrowserDirsIfMissing(PwaApp app)
        {
            var spec = _env.Browsers.FirstOrDefault(b =>
                string.Equals(b.ChannelName, app.BrowserChannel, StringComparison.OrdinalIgnoreCase));
            if (spec == null) return;

            string webAppsDir = Path.Combine(spec.UserDataPath, app.ProfileDirName, "Web Applications");
            if (string.IsNullOrEmpty(app.CrxDirectory))
            {
                string crx1 = Path.Combine(webAppsDir, "_crx_" + app.AppId);
                string crx2 = Path.Combine(webAppsDir, "_crx__" + app.AppId);
                if (Directory.Exists(crx1)) app.CrxDirectory = crx1;
                else if (Directory.Exists(crx2)) app.CrxDirectory = crx2;
            }
            AttachManifestResourcesDirs(app, webAppsDir);
        }

        private void AttachManifestResourcesDirs(PwaApp app, string webAppsDir)
        {
            string appResDir = Path.Combine(webAppsDir, "Manifest Resources", app.AppId);
            if (Directory.Exists(appResDir))
            {
                app.ManifestResourcesAppDir = appResDir;
                string iconsDir = Path.Combine(appResDir, "Icons");
                if (Directory.Exists(iconsDir))
                    app.ManifestIconsDirectory = iconsDir;
            }
        }

        private void ResolveAppIcon(PwaApp app)
        {
            var candidates = new List<string>();

            // Priority 1: MSIX package logo (if MSIX PWA)
            if (app.IsMsixPwa && !string.IsNullOrEmpty(app.MsixInstallLocation))
            {
                string msixLogo = MsixHelper.FindBestLogoInPackage(app.MsixInstallLocation);
                if (!string.IsNullOrEmpty(msixLogo))
                    candidates.Add(msixLogo);
            }

            // Priority 2: shortcut IconLocation
            foreach (var sc in app.Shortcuts.OrderBy(s => GetLocationPriority(s.Location)))
            {
                string cleanPath = StripIconIndex(sc.IconLocation);
                if (!string.IsNullOrEmpty(cleanPath) && File.Exists(cleanPath))
                    candidates.Add(cleanPath);
            }

            // Priority 3: Uninstall registry DisplayIcon
            string regIcon = StripIconIndex(app.UninstallDisplayIcon);
            if (!string.IsNullOrEmpty(regIcon) && File.Exists(regIcon))
                candidates.Add(regIcon);

            // Priority 4: Best .ico in _crx_<id>
            if (!string.IsNullOrEmpty(app.CrxDirectory) && Directory.Exists(app.CrxDirectory))
            {
                string crxIco = FindBestIcoInDirectory(app.CrxDirectory);
                if (!string.IsNullOrEmpty(crxIco))
                    candidates.Add(crxIco);
            }

            // Priority 5: Largest .png in Manifest Resources\<id>\Icons
            if (!string.IsNullOrEmpty(app.ManifestIconsDirectory) && Directory.Exists(app.ManifestIconsDirectory))
            {
                string bestPng = FindLargestPngInDirectory(app.ManifestIconsDirectory);
                if (!string.IsNullOrEmpty(bestPng))
                    candidates.Add(bestPng);
            }

            foreach (string path in candidates)
            {
                var bmp = IconHelper.LoadBitmapFromFile(path);
                if (bmp != null)
                {
                    app.IconPath = path;
                    app.Icon = bmp;
                    return;
                }
            }

            app.Icon = IconHelper.CreateFallbackIcon(app.Name, app.Browser);
        }

        private void LoadProfileDisplayNames(BrowserUserDataSpec spec, Dictionary<string, string> map)
        {
            string localStatePath = Path.Combine(spec.UserDataPath, "Local State");
            if (!File.Exists(localStatePath)) return;

            try
            {
                string text = File.ReadAllText(localStatePath, Encoding.UTF8);
                var root = _json.DeserializeObject(text) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("profile")) return;

                var profileObj = root["profile"] as Dictionary<string, object>;
                if (profileObj == null || !profileObj.ContainsKey("info_cache")) return;

                var infoCache = profileObj["info_cache"] as Dictionary<string, object>;
                if (infoCache == null) return;

                foreach (var kv in infoCache)
                {
                    var entry = kv.Value as Dictionary<string, object>;
                    if (entry != null && entry.ContainsKey("name"))
                    {
                        string displayName = entry["name"] as string;
                        if (!string.IsNullOrWhiteSpace(displayName))
                        {
                            map[spec.ChannelName + "|" + kv.Key] = displayName.Trim();
                        }
                    }
                }
            }
            catch { }
        }

        private void ScanUninstallRegistry(Dictionary<string, PwaApp> apps, Dictionary<string, string> profileDisplayNames)
        {
            try
            {
                using (var uninstallKey = Registry.CurrentUser.OpenSubKey(UninstallRegPath, false))
                {
                    if (uninstallKey == null) return;

                    foreach (string subKeyName in uninstallKey.GetSubKeyNames())
                    {
                        try
                        {
                            using (var sub = uninstallKey.OpenSubKey(subKeyName, false))
                            {
                                if (sub == null) continue;
                                string uninstallStr = sub.GetValue("UninstallString") as string;
                                if (string.IsNullOrEmpty(uninstallStr)) continue;

                                if (uninstallStr.IndexOf("--uninstall-app-id=", StringComparison.OrdinalIgnoreCase) < 0)
                                    continue;

                                BrowserKind browser;
                                string channel;
                                if (!DetectBrowserFromCommand(uninstallStr, out browser, out channel))
                                    continue;

                                string appId = ExtractRegexGroup(AppIdRegex, uninstallStr);
                                if (string.IsNullOrEmpty(appId)) continue;

                                string profile = ExtractRegexGroup(ProfileDirRegex, uninstallStr);
                                if (string.IsNullOrEmpty(profile)) profile = "Default";

                                var app = GetOrCreateApp(apps, browser, channel, profile, appId, profileDisplayNames);
                                app.UninstallRegistrySubKey = subKeyName;
                                app.UninstallDisplayName = sub.GetValue("DisplayName") as string;
                                app.UninstallDisplayIcon = sub.GetValue("DisplayIcon") as string;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
        }

        private void ScanShortcutsDirectory(
            string rootDir,
            ShortcutLocation defaultLocation,
            bool recursive,
            Dictionary<string, PwaApp> apps,
            Dictionary<string, string> profileDisplayNames)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                return;

            var dirsToScan = new Queue<string>();
            dirsToScan.Enqueue(rootDir);

            while (dirsToScan.Count > 0)
            {
                string currentDir = dirsToScan.Dequeue();
                string[] files;
                try { files = Directory.GetFiles(currentDir, "*.lnk"); }
                catch { continue; }

                foreach (string lnkPath in files)
                {
                    var data = ShellLinkHelper.ReadShortcut(lnkPath);
                    if (data == null || string.IsNullOrEmpty(data.TargetPath) || string.IsNullOrEmpty(data.Arguments))
                        continue;

                    if (data.Arguments.IndexOf("--app-id=", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    BrowserKind browser;
                    string channel;
                    if (!DetectBrowserFromCommand(data.TargetPath, out browser, out channel))
                        continue;

                    string appId = ExtractRegexGroup(AppIdRegex, data.Arguments);
                    if (string.IsNullOrEmpty(appId)) continue;

                    string profile = ExtractRegexGroup(ProfileDirRegex, data.Arguments);
                    if (string.IsNullOrEmpty(profile)) profile = "Default";

                    var location = defaultLocation;
                    if (defaultLocation == ShortcutLocation.StartMenu &&
                        currentDir.IndexOf(@"\Startup", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        location = ShortcutLocation.Startup;
                    }

                    var app = GetOrCreateApp(apps, browser, channel, profile, appId, profileDisplayNames);
                    if (!app.Shortcuts.Any(s => string.Equals(s.FilePath, lnkPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        app.Shortcuts.Add(new PwaShortcut
                        {
                            FilePath = lnkPath,
                            Location = location,
                            TargetPath = data.TargetPath,
                            Arguments = data.Arguments,
                            IconLocation = data.IconPath,
                            Description = data.Description
                        });
                    }
                }

                if (recursive)
                {
                    try
                    {
                        foreach (string subDir in Directory.GetDirectories(currentDir))
                            dirsToScan.Enqueue(subDir);
                    }
                    catch { }
                }
            }
        }

        private PwaApp GetOrCreateApp(
            Dictionary<string, PwaApp> apps,
            BrowserKind browser,
            string channel,
            string profileDir,
            string appId,
            Dictionary<string, string> profileDisplayNames)
        {
            string key = channel + "|" + profileDir + "|" + appId;
            PwaApp app;
            if (!apps.TryGetValue(key, out app))
            {
                string displayProf;
                if (!profileDisplayNames.TryGetValue(channel + "|" + profileDir, out displayProf))
                    displayProf = profileDir;

                app = new PwaApp
                {
                    Browser = browser,
                    BrowserChannel = channel,
                    ProfileDirName = profileDir,
                    ProfileDisplayName = displayProf,
                    AppId = appId
                };
                apps[key] = app;
            }
            return app;
        }

        /// <summary>
        /// Applies name and/or icon changes for BOTH Edge MSIX PWAs and classic Chrome/Edge shortcut PWAs.
        /// </summary>
        public string ApplyChanges(PwaApp app, string newName, BitmapSource newIconBitmap, string newIconSourcePath)
        {
            if (app == null) throw new ArgumentNullException("app");

            newName = (newName ?? "").Trim();
            if (string.IsNullOrEmpty(newName))
                throw new ArgumentException("应用名称不能为空。");

            bool nameChanged = !string.Equals(app.Name, newName, StringComparison.Ordinal);
            bool iconChanged = newIconBitmap != null;

            if (!nameChanged && !iconChanged)
                return "未检测到需要保存的修改。";

            if (app.IsMsixPwa)
            {
                return ApplyMsixPwaChanges(app, newName, newIconBitmap, newIconSourcePath, nameChanged, iconChanged);
            }

            return ApplyClassicShortcutPwaChanges(app, newName, newIconBitmap, newIconSourcePath, nameChanged, iconChanged);
        }

        private string ApplyMsixPwaChanges(
            PwaApp app,
            string newName,
            BitmapSource newIconBitmap,
            string newIconSourcePath,
            bool nameChanged,
            bool iconChanged)
        {
            // 1. Create backup of original MSIX package + Manifest Resources before first modification
            EnsureMsixBackupCreated(app);

            // 2. Repackage and update the unsigned Edge MSIX package in place!
            try
            {
                MsixHelper.UpdateMsixPwaInPlace(app.MsixInstallLocation, newName, iconChanged ? newIconBitmap : null, true);
            }
            catch (Exception ex)
            {
                if (ex.Message.IndexOf("0x80073D02", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("该 PWA 正在运行中，请先关闭其窗口后再点击保存。");
                throw;
            }

            // 3. Refresh MSIX package path & version from Windows registry
            RefreshMsixPackageLocation(app);

            // 4. Also update Edge Manifest Resources icons (so the running PWA window icon updates too)
            int updatedManifestIcons = 0;
            if (iconChanged)
            {
                updatedManifestIcons = UpdateManifestResourcesIcons(app, newIconBitmap);
            }

            // 5. Update any classic .lnk shortcuts linked to this app (if user created any)
            int updatedShortcuts = 0;
            if (app.Shortcuts.Count > 0)
            {
                string safeFileName = SanitizeFileName(newName);
                string icoPathForLnk = null;
                if (iconChanged)
                {
                    string fallbackDir = Path.Combine(_env.FallbackIconsRoot, app.AppId);
                    Directory.CreateDirectory(fallbackDir);
                    icoPathForLnk = Path.Combine(fallbackDir, CustomIconPrefix + DateTime.Now.ToString("yyyyMMddHHmmss") + ".ico");
                    IconHelper.SaveAsMultiSizeIco(newIconBitmap, icoPathForLnk);
                }

                foreach (var sc in app.Shortcuts)
                {
                    if (!File.Exists(sc.FilePath)) continue;
                    try
                    {
                        string targetPath = sc.FilePath;
                        if (nameChanged && !string.IsNullOrEmpty(safeFileName))
                        {
                            string desiredPath = Path.Combine(Path.GetDirectoryName(sc.FilePath), safeFileName + ".lnk");
                            targetPath = MoveFileSafely(sc.FilePath, desiredPath);
                            sc.FilePath = targetPath;
                        }
                        ShellLinkHelper.UpdateShortcut(targetPath, icoPathForLnk, 0, nameChanged ? newName : null);
                        if (_env.TriggerShellNotifications)
                            ShellLinkHelper.NotifyItemUpdated(targetPath);
                        updatedShortcuts++;
                    }
                    catch { }
                }
            }

            app.Name = newName;
            if (iconChanged)
            {
                app.Icon = (!string.IsNullOrEmpty(app.IconPath) ? IconHelper.LoadBitmapFromFile(app.IconPath) : null) ?? newIconBitmap;
            }
            app.HasBackup = HasBackupForApp(app);
            app.NotifyMetadataChanged();

            if (_env.TriggerShellNotifications)
            {
                ShellLinkHelper.NotifyShellAssocChanged();
                if (iconChanged)
                    TriggerExplorerIconRefresh();
            }

            var parts = new List<string> { "Edge MSIX 应用包 (v" + app.MsixVersion + ")" };
            if (updatedManifestIcons > 0) parts.Add(updatedManifestIcons + " 个窗口图标");
            if (updatedShortcuts > 0) parts.Add(updatedShortcuts + " 个快捷方式");
            return "已保存修改（更新了 " + string.Join("、", parts) + "）";
        }

        private string ApplyClassicShortcutPwaChanges(
            PwaApp app,
            string newName,
            BitmapSource newIconBitmap,
            string newIconSourcePath,
            bool nameChanged,
            bool iconChanged)
        {
            string safeFileName = SanitizeFileName(newName);
            if (string.IsNullOrEmpty(safeFileName))
                throw new ArgumentException("应用名称包含过多无效字符，请重新输入。");

            string iconDir = app.CrxDirectory;
            if (string.IsNullOrEmpty(iconDir))
            {
                iconDir = Path.Combine(_env.FallbackIconsRoot, app.AppId);
                app.CrxDirectory = iconDir;
            }
            if (!Directory.Exists(iconDir))
                Directory.CreateDirectory(iconDir);

            EnsureClassicBackupCreated(app, iconDir);

            string effectiveIconPath = app.IconPath;
            int updatedManifestIcons = 0;

            if (iconChanged)
            {
                string stamp = DateTime.Now.ToString("yyyyMMddHHmmss");
                string cacheBustedIcoPath = Path.Combine(iconDir, CustomIconPrefix + stamp + ".ico");

                bool isDirectIco = !string.IsNullOrEmpty(newIconSourcePath)
                    && File.Exists(newIconSourcePath)
                    && string.Equals(Path.GetExtension(newIconSourcePath), ".ico", StringComparison.OrdinalIgnoreCase);

                if (isDirectIco)
                    File.Copy(newIconSourcePath, cacheBustedIcoPath, true);
                else
                    IconHelper.SaveAsMultiSizeIco(newIconBitmap, cacheBustedIcoPath);

                foreach (string existingIco in SafeGetFiles(iconDir, "*.ico"))
                {
                    if (string.Equals(existingIco, cacheBustedIcoPath, StringComparison.OrdinalIgnoreCase))
                        continue;

                    string fname = Path.GetFileName(existingIco);
                    if (fname.StartsWith(CustomIconPrefix, StringComparison.OrdinalIgnoreCase))
                        TryDeleteFile(existingIco);
                    else
                    {
                        try { File.Copy(cacheBustedIcoPath, existingIco, true); }
                        catch { }
                    }
                }

                updatedManifestIcons = UpdateManifestResourcesIcons(app, newIconBitmap);

                effectiveIconPath = cacheBustedIcoPath;
                app.IconPath = effectiveIconPath;
                app.Icon = IconHelper.LoadBitmapFromFile(effectiveIconPath) ?? newIconBitmap;
            }

            int updatedShortcuts = 0;
            var warnings = new List<string>();

            foreach (var sc in app.Shortcuts)
            {
                if (!File.Exists(sc.FilePath)) continue;

                try
                {
                    string targetPath = sc.FilePath;
                    if (nameChanged)
                    {
                        string dir = Path.GetDirectoryName(sc.FilePath);
                        string desiredPath = Path.Combine(dir, safeFileName + ".lnk");
                        targetPath = MoveFileSafely(sc.FilePath, desiredPath);
                        sc.FilePath = targetPath;
                    }

                    string iconToSet = iconChanged ? effectiveIconPath : null;
                    string descToSet = nameChanged ? newName : null;
                    if (iconToSet != null || descToSet != null)
                    {
                        ShellLinkHelper.UpdateShortcut(targetPath, iconToSet, 0, descToSet);
                        if (iconToSet != null) sc.IconLocation = iconToSet;
                        if (descToSet != null) sc.Description = descToSet;
                    }

                    if (_env.TriggerShellNotifications)
                        ShellLinkHelper.NotifyItemUpdated(targetPath);

                    updatedShortcuts++;
                }
                catch (Exception ex)
                {
                    warnings.Add(sc.LocationLabel + "更新失败: " + ex.Message);
                }
            }

            bool updatedRegistry = false;
            if (_env.UseWindowsRegistry && !string.IsNullOrEmpty(app.UninstallRegistrySubKey))
            {
                try
                {
                    using (var sub = Registry.CurrentUser.OpenSubKey(UninstallRegPath + "\\" + app.UninstallRegistrySubKey, true))
                    {
                        if (sub != null)
                        {
                            if (nameChanged)
                            {
                                sub.SetValue("DisplayName", newName, RegistryValueKind.String);
                                app.UninstallDisplayName = newName;
                            }
                            if (iconChanged && !string.IsNullOrEmpty(effectiveIconPath))
                            {
                                sub.SetValue("DisplayIcon", effectiveIconPath, RegistryValueKind.String);
                                app.UninstallDisplayIcon = effectiveIconPath;
                            }
                            updatedRegistry = true;
                        }
                    }
                }
                catch (Exception ex)
                {
                    warnings.Add("注册表更新失败: " + ex.Message);
                }
            }

            app.Name = newName;
            app.HasBackup = HasBackupForApp(app);
            app.NotifyMetadataChanged();

            if (_env.TriggerShellNotifications)
            {
                ShellLinkHelper.NotifyShellAssocChanged();
                if (iconChanged)
                    TriggerExplorerIconRefresh();
            }

            var summary = new List<string>();
            if (updatedShortcuts > 0) summary.Add(updatedShortcuts + " 个快捷方式");
            if (updatedRegistry) summary.Add("系统应用列表");
            if (updatedManifestIcons > 0) summary.Add(updatedManifestIcons + " 个窗口图标");

            string msg = summary.Count > 0
                ? "已保存修改（更新了 " + string.Join("、", summary) + "）"
                : "已保存修改";

            if (warnings.Count > 0)
                msg += "；注意：" + string.Join("；", warnings);

            return msg;
        }

        public string RestoreOriginal(PwaApp app)
        {
            if (app == null) throw new ArgumentNullException("app");
            if (app.IsMsixPwa)
                return RestoreMsixPwaOriginal(app);
            return RestoreClassicPwaOriginal(app);
        }

        private string RestoreMsixPwaOriginal(PwaApp app)
        {
            string backupDir = GetMsixBackupDir(app);
            string metaPath = Path.Combine(backupDir, BackupMetaFileName);
            string origPkgDir = Path.Combine(backupDir, "original_package");
            if (!File.Exists(metaPath) || !Directory.Exists(origPkgDir))
                throw new InvalidOperationException("找不到此 MSIX 应用的原始备份。");

            var meta = _json.Deserialize<PwaBackupMeta>(File.ReadAllText(metaPath, Encoding.UTF8));
            string origName = (meta != null && !string.IsNullOrWhiteSpace(meta.OriginalName)) ? meta.OriginalName : app.Name;

            // Repack original assets & DisplayName with a version bumped above current installed version
            string tempWork = Path.Combine(Path.GetTempPath(), "pwa-msix-restore-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string staging = Path.Combine(tempWork, "staging");
            string msixPath = Path.Combine(tempWork, "restore.msix");
            try
            {
                Directory.CreateDirectory(staging);
                CopyDirectoryRecursive(origPkgDir, staging);

                // Ensure version in restored manifest is higher than currently installed version
                string manifestPath = Path.Combine(staging, "AppxManifest.xml");
                if (!string.IsNullOrEmpty(app.MsixVersion))
                {
                    var doc = new System.Xml.XmlDocument { PreserveWhitespace = true };
                    doc.Load(manifestPath);
                    var nsmgr = new System.Xml.XmlNamespaceManager(doc.NameTable);
                    nsmgr.AddNamespace("def", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
                    var idNode = doc.SelectSingleNode("/def:Package/def:Identity", nsmgr);
                    if (idNode != null && idNode.Attributes != null && idNode.Attributes["Version"] != null)
                        idNode.Attributes["Version"].Value = app.MsixVersion;
                    doc.Save(manifestPath);
                }

                // UpdateMsixPwaInPlace bumps version from staging + deploys
                MsixHelper.UpdateMsixPwaInPlace(staging, origName, null, true);
            }
            catch (Exception ex)
            {
                if (ex.Message.IndexOf("0x80073D02", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new InvalidOperationException("该 PWA 正在运行中，请先关闭其窗口后再点击恢复。");
                throw;
            }
            finally
            {
                try { Directory.Delete(tempWork, true); } catch { }
            }

            // Restore Manifest Resources PNGs
            string backupManifestDir = Path.Combine(backupDir, "manifest_icons");
            RestoreManifestResourcesFromBackup(app, backupManifestDir);

            // Remove backup directory
            try { Directory.Delete(backupDir, true); } catch { }

            RefreshMsixPackageLocation(app);
            app.Name = origName;
            app.Icon = (!string.IsNullOrEmpty(app.IconPath) ? IconHelper.LoadBitmapFromFile(app.IconPath) : null)
                ?? IconHelper.CreateFallbackIcon(origName, app.Browser);
            app.HasBackup = false;
            app.NotifyMetadataChanged();

            if (_env.TriggerShellNotifications)
            {
                ShellLinkHelper.NotifyShellAssocChanged();
                TriggerExplorerIconRefresh();
            }

            return "已恢复默认名称与图标。";
        }

        private string RestoreClassicPwaOriginal(PwaApp app)
        {
            if (string.IsNullOrEmpty(app.CrxDirectory))
                throw new InvalidOperationException("找不到此应用的备份信息。");

            string metaPath = GetClassicBackupMetaPath(app.CrxDirectory);
            if (!File.Exists(metaPath))
                throw new InvalidOperationException("此应用尚未创建原始备份。");

            var meta = _json.Deserialize<PwaBackupMeta>(File.ReadAllText(metaPath, Encoding.UTF8));
            if (meta == null)
                throw new InvalidOperationException("备份元数据损坏。");

            string backupDir = Path.Combine(app.CrxDirectory, BackupDirName);
            string backupIcoDir = Path.Combine(backupDir, "ico");
            string backupManifestDir = Path.Combine(backupDir, "manifest_icons");

            foreach (string ico in SafeGetFiles(app.CrxDirectory, CustomIconPrefix + "*.ico"))
                TryDeleteFile(ico);

            string restoredIcoPath = null;
            if (Directory.Exists(backupIcoDir))
            {
                foreach (string origIco in SafeGetFiles(backupIcoDir, "*.ico"))
                {
                    string dest = Path.Combine(app.CrxDirectory, Path.GetFileName(origIco));
                    File.Copy(origIco, dest, true);
                    if (string.Equals(Path.GetFileName(origIco), meta.OriginalIconFileName, StringComparison.OrdinalIgnoreCase))
                        restoredIcoPath = dest;
                    if (restoredIcoPath == null)
                        restoredIcoPath = dest;
                }
            }

            RestoreManifestResourcesFromBackup(app, backupManifestDir);

            string origName = !string.IsNullOrWhiteSpace(meta.OriginalName) ? meta.OriginalName : app.Name;
            string safeOrigName = SanitizeFileName(origName);

            foreach (var sc in app.Shortcuts)
            {
                if (!File.Exists(sc.FilePath)) continue;
                try
                {
                    string dir = Path.GetDirectoryName(sc.FilePath);
                    string desiredPath = Path.Combine(dir, safeOrigName + ".lnk");
                    string finalPath = MoveFileSafely(sc.FilePath, desiredPath);
                    sc.FilePath = finalPath;

                    ShellLinkHelper.UpdateShortcut(finalPath, restoredIcoPath, 0, origName);
                    if (!string.IsNullOrEmpty(restoredIcoPath))
                        sc.IconLocation = restoredIcoPath;
                    sc.Description = origName;

                    if (_env.TriggerShellNotifications)
                        ShellLinkHelper.NotifyItemUpdated(finalPath);
                }
                catch { }
            }

            if (_env.UseWindowsRegistry && !string.IsNullOrEmpty(app.UninstallRegistrySubKey))
            {
                try
                {
                    using (var sub = Registry.CurrentUser.OpenSubKey(UninstallRegPath + "\\" + app.UninstallRegistrySubKey, true))
                    {
                        if (sub != null)
                        {
                            if (!string.IsNullOrEmpty(meta.OriginalRegistryDisplayName))
                            {
                                sub.SetValue("DisplayName", meta.OriginalRegistryDisplayName, RegistryValueKind.String);
                                app.UninstallDisplayName = meta.OriginalRegistryDisplayName;
                            }
                            if (!string.IsNullOrEmpty(meta.OriginalRegistryDisplayIcon))
                            {
                                sub.SetValue("DisplayIcon", meta.OriginalRegistryDisplayIcon, RegistryValueKind.String);
                                app.UninstallDisplayIcon = meta.OriginalRegistryDisplayIcon;
                            }
                        }
                    }
                }
                catch { }
            }

            try { Directory.Delete(backupDir, true); } catch { }

            app.Name = origName;
            app.IconPath = restoredIcoPath;
            app.Icon = !string.IsNullOrEmpty(restoredIcoPath)
                ? (IconHelper.LoadBitmapFromFile(restoredIcoPath) ?? IconHelper.CreateFallbackIcon(origName, app.Browser))
                : IconHelper.CreateFallbackIcon(origName, app.Browser);
            app.HasBackup = false;
            app.NotifyMetadataChanged();

            if (_env.TriggerShellNotifications)
            {
                ShellLinkHelper.NotifyShellAssocChanged();
                TriggerExplorerIconRefresh();
            }

            return "已恢复默认名称与图标。";
        }

        private int UpdateManifestResourcesIcons(PwaApp app, BitmapSource newIconBitmap)
        {
            int count = 0;
            if (string.IsNullOrEmpty(app.ManifestResourcesAppDir) || !Directory.Exists(app.ManifestResourcesAppDir))
                return 0;

            foreach (string subName in ManifestIconSubDirs)
            {
                string dir = Path.Combine(app.ManifestResourcesAppDir, subName);
                if (!Directory.Exists(dir)) continue;

                foreach (string pngPath in SafeGetFiles(dir, "*.png"))
                {
                    string baseName = Path.GetFileNameWithoutExtension(pngPath);
                    int size;
                    if (int.TryParse(baseName, out size) && size >= 16 && size <= 1024)
                    {
                        try
                        {
                            IconHelper.SaveSquarePng(newIconBitmap, size, pngPath);
                            count++;
                        }
                        catch { }
                    }
                }
            }
            return count;
        }

        private void BackupManifestResources(PwaApp app, string backupManifestRoot)
        {
            if (string.IsNullOrEmpty(app.ManifestResourcesAppDir) || !Directory.Exists(app.ManifestResourcesAppDir))
                return;

            foreach (string subName in ManifestIconSubDirs)
            {
                string srcDir = Path.Combine(app.ManifestResourcesAppDir, subName);
                if (!Directory.Exists(srcDir)) continue;
                string dstDir = Path.Combine(backupManifestRoot, subName);
                Directory.CreateDirectory(dstDir);
                foreach (string png in SafeGetFiles(srcDir, "*.png"))
                {
                    try { File.Copy(png, Path.Combine(dstDir, Path.GetFileName(png)), true); }
                    catch { }
                }
            }
        }

        private void RestoreManifestResourcesFromBackup(PwaApp app, string backupManifestRoot)
        {
            if (string.IsNullOrEmpty(app.ManifestResourcesAppDir) || !Directory.Exists(backupManifestRoot))
                return;

            // Handle both new subfolder structure and legacy flat structure
            foreach (string subName in ManifestIconSubDirs)
            {
                string srcDir = Path.Combine(backupManifestRoot, subName);
                string dstDir = Path.Combine(app.ManifestResourcesAppDir, subName);
                if (Directory.Exists(srcDir) && Directory.Exists(dstDir))
                {
                    foreach (string png in SafeGetFiles(srcDir, "*.png"))
                    {
                        try { File.Copy(png, Path.Combine(dstDir, Path.GetFileName(png)), true); }
                        catch { }
                    }
                }
            }

            if (!string.IsNullOrEmpty(app.ManifestIconsDirectory) && Directory.Exists(app.ManifestIconsDirectory))
            {
                foreach (string png in SafeGetFiles(backupManifestRoot, "*.png"))
                {
                    try { File.Copy(png, Path.Combine(app.ManifestIconsDirectory, Path.GetFileName(png)), true); }
                    catch { }
                }
            }
        }

        private void EnsureMsixBackupCreated(PwaApp app)
        {
            string backupDir = GetMsixBackupDir(app);
            string metaPath = Path.Combine(backupDir, BackupMetaFileName);
            if (File.Exists(metaPath)) return;

            string origPkgDir = Path.Combine(backupDir, "original_package");
            Directory.CreateDirectory(origPkgDir);
            CopyDirectoryRecursive(app.MsixInstallLocation, origPkgDir);
            BackupManifestResources(app, Path.Combine(backupDir, "manifest_icons"));

            var meta = new PwaBackupMeta
            {
                OriginalName = app.Name,
                IsMsixPwa = true,
                OriginalMsixVersion = app.MsixVersion
            };
            File.WriteAllText(metaPath, _json.Serialize(meta), Encoding.UTF8);
        }

        private void EnsureClassicBackupCreated(PwaApp app, string iconDir)
        {
            string metaPath = GetClassicBackupMetaPath(iconDir);
            if (File.Exists(metaPath)) return;

            string backupDir = Path.Combine(iconDir, BackupDirName);
            string backupIcoDir = Path.Combine(backupDir, "ico");
            Directory.CreateDirectory(backupIcoDir);

            string origIconFileName = null;
            foreach (string ico in SafeGetFiles(iconDir, "*.ico"))
            {
                string fname = Path.GetFileName(ico);
                if (fname.StartsWith(CustomIconPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;
                try
                {
                    File.Copy(ico, Path.Combine(backupIcoDir, fname), true);
                    if (origIconFileName == null)
                        origIconFileName = fname;
                }
                catch { }
            }

            BackupManifestResources(app, Path.Combine(backupDir, "manifest_icons"));

            var meta = new PwaBackupMeta
            {
                OriginalName = app.Name,
                OriginalIconFileName = origIconFileName,
                OriginalRegistryDisplayName = app.UninstallDisplayName,
                OriginalRegistryDisplayIcon = app.UninstallDisplayIcon
            };
            File.WriteAllText(metaPath, _json.Serialize(meta), Encoding.UTF8);

            try
            {
                var attrs = File.GetAttributes(backupDir);
                File.SetAttributes(backupDir, attrs | FileAttributes.Hidden);
            }
            catch { }
        }

        private bool HasBackupForApp(PwaApp app)
        {
            if (app.IsMsixPwa)
            {
                string meta = Path.Combine(GetMsixBackupDir(app), BackupMetaFileName);
                return File.Exists(meta);
            }
            return !string.IsNullOrEmpty(app.CrxDirectory) && File.Exists(GetClassicBackupMetaPath(app.CrxDirectory));
        }

        private string GetMsixBackupDir(PwaApp app)
        {
            string key = SanitizeFileName(app.MsixPackageFamilyName ?? app.MsixIdentityName ?? app.AppId);
            return Path.Combine(_env.MsixBackupRoot, key);
        }

        private static string GetClassicBackupMetaPath(string crxDir)
        {
            return Path.Combine(crxDir, BackupDirName, BackupMetaFileName);
        }

        public static void TriggerExplorerIconRefresh()
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "ie4uinit.exe",
                    Arguments = "-show",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                Process.Start(psi);
            }
            catch { }
        }

        private static void CopyDirectoryRecursive(string srcDir, string dstDir)
        {
            if (!Directory.Exists(dstDir)) Directory.CreateDirectory(dstDir);
            foreach (string file in Directory.GetFiles(srcDir))
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, "AppxBlockMap.xml", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "AppxSignature.p7x", StringComparison.OrdinalIgnoreCase))
                    continue;
                File.Copy(file, Path.Combine(dstDir, name), true);
            }
            foreach (string sub in Directory.GetDirectories(srcDir))
            {
                string name = Path.GetFileName(sub);
                if (string.Equals(name, "AppxMetadata", StringComparison.OrdinalIgnoreCase))
                    continue;
                CopyDirectoryRecursive(sub, Path.Combine(dstDir, name));
            }
        }

        private static string MoveFileSafely(string sourcePath, string desiredPath)
        {
            if (string.Equals(sourcePath, desiredPath, StringComparison.Ordinal))
                return sourcePath;

            if (string.Equals(sourcePath, desiredPath, StringComparison.OrdinalIgnoreCase))
            {
                string tempPath = sourcePath + ".tmp_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                File.Move(sourcePath, tempPath);
                File.Move(tempPath, desiredPath);
                return desiredPath;
            }

            string finalPath = desiredPath;
            if (File.Exists(finalPath))
            {
                string dir = Path.GetDirectoryName(desiredPath);
                string stem = Path.GetFileNameWithoutExtension(desiredPath);
                string ext = Path.GetExtension(desiredPath);
                int idx = 2;
                while (File.Exists(finalPath))
                {
                    finalPath = Path.Combine(dir, stem + " (" + idx + ")" + ext);
                    idx++;
                }
            }

            File.Move(sourcePath, finalPath);
            return finalPath;
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            char[] invalid = Path.GetInvalidFileNameChars();
            var sb = new StringBuilder(name.Length);
            foreach (char c in name.Trim())
            {
                sb.Append(Array.IndexOf(invalid, c) >= 0 ? '_' : c);
            }
            return sb.ToString().Trim().TrimEnd('.');
        }

        private static bool DetectBrowserFromCommand(string text, out BrowserKind browser, out string channel)
        {
            browser = BrowserKind.Edge;
            channel = "Edge";
            if (string.IsNullOrEmpty(text)) return false;

            string lower = text.ToLowerInvariant();
            if (lower.Contains("msedge_proxy.exe") || lower.Contains("msedge.exe"))
            {
                browser = BrowserKind.Edge;
                if (lower.Contains(@"\edge beta\")) channel = "Edge Beta";
                else if (lower.Contains(@"\edge dev\")) channel = "Edge Dev";
                else if (lower.Contains(@"\edge sxs\")) channel = "Edge Canary";
                else channel = "Edge";
                return true;
            }
            if (lower.Contains("chrome_proxy.exe") || lower.Contains("chrome.exe"))
            {
                browser = BrowserKind.Chrome;
                if (lower.Contains(@"\chrome beta\")) channel = "Chrome Beta";
                else if (lower.Contains(@"\chrome dev\")) channel = "Chrome Dev";
                else if (lower.Contains(@"\chrome sxs\")) channel = "Chrome Canary";
                else channel = "Chrome";
                return true;
            }
            return false;
        }

        private static string ExtractRegexGroup(Regex regex, string input)
        {
            var m = regex.Match(input ?? "");
            if (!m.Success) return null;
            return !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value : m.Groups[2].Value;
        }

        private static string StripIconIndex(string iconLocation)
        {
            if (string.IsNullOrWhiteSpace(iconLocation)) return null;
            string s = iconLocation.Trim().Trim('"');
            int comma = s.LastIndexOf(',');
            if (comma > 0)
            {
                int idx;
                if (int.TryParse(s.Substring(comma + 1).Trim(), out idx))
                    s = s.Substring(0, comma).Trim().Trim('"');
            }
            return s;
        }

        private static string FindBestIcoInDirectory(string dir)
        {
            var files = SafeGetFiles(dir, "*.ico");
            if (files.Length == 0) return null;
            return files
                .OrderByDescending(f => Path.GetFileName(f).StartsWith(CustomIconPrefix, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(f => File.GetLastWriteTimeUtc(f))
                .FirstOrDefault();
        }

        private static string FindLargestPngInDirectory(string dir)
        {
            var files = SafeGetFiles(dir, "*.png");
            if (files.Length == 0) return null;
            return files
                .OrderByDescending(f =>
                {
                    int n;
                    return int.TryParse(Path.GetFileNameWithoutExtension(f), out n) ? n : 0;
                })
                .FirstOrDefault();
        }

        private static string[] SafeGetFiles(string dir, string pattern)
        {
            try { return Directory.GetFiles(dir, pattern); }
            catch { return new string[0]; }
        }

        private static void TryDeleteFile(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch { }
        }
    }
}
