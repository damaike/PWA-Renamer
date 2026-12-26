using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PwaRename.Tests
{
    public static class RunTests
    {
        [STAThread]
        public static int Main()
        {
            string tempRoot = Path.Combine(Path.GetTempPath(), "pwa-rename-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tempRoot);

            try
            {
                Console.WriteLine("=== Running PWA-Rename Automated Tests ===");

                // 1. Setup synthetic Chrome & Edge environments
                string edgeUserData = Path.Combine(tempRoot, "Edge", "User Data");
                string chromeUserData = Path.Combine(tempRoot, "Chrome", "User Data");
                string startMenu = Path.Combine(tempRoot, "StartMenu");
                string desktop = Path.Combine(tempRoot, "Desktop");
                string taskbar = Path.Combine(tempRoot, "Taskbar");

                Directory.CreateDirectory(Path.Combine(edgeUserData, "Default", "Web Applications", "_crx_edgeapp123"));
                Directory.CreateDirectory(Path.Combine(edgeUserData, "Default", "Web Applications", "Manifest Resources", "edgeapp123", "Icons"));
                Directory.CreateDirectory(Path.Combine(chromeUserData, "Profile 1", "Web Applications", "_crx_chromeapp456"));
                Directory.CreateDirectory(Path.Combine(startMenu, "Chrome Apps"));
                Directory.CreateDirectory(desktop);
                Directory.CreateDirectory(taskbar);

                // Write Local State with friendly profile names
                File.WriteAllText(Path.Combine(edgeUserData, "Local State"),
                    "{\"profile\":{\"info_cache\":{\"Default\":{\"name\":\"个人\"}}}}");
                File.WriteAllText(Path.Combine(chromeUserData, "Local State"),
                    "{\"profile\":{\"info_cache\":{\"Profile 1\":{\"name\":\"工作\"}}}}");

                // Generate original icons (blue for Edge app, green for Chrome app)
                var blueBmp = CreateSolidBitmap(Colors.DodgerBlue, 128);
                var greenBmp = CreateSolidBitmap(Colors.MediumSeaGreen, 128);
                var redBmp = CreateSolidBitmap(Colors.Crimson, 256);

                string edgeOrigIco = Path.Combine(edgeUserData, "Default", "Web Applications", "_crx_edgeapp123", "YouTube.ico");
                IconHelper.SaveAsMultiSizeIco(blueBmp, edgeOrigIco);
                string edgeManifest128 = Path.Combine(edgeUserData, "Default", "Web Applications", "Manifest Resources", "edgeapp123", "Icons", "128.png");
                IconHelper.SaveSquarePng(blueBmp, 128, edgeManifest128);

                string chromeOrigIco = Path.Combine(chromeUserData, "Profile 1", "Web Applications", "_crx_chromeapp456", "Notion.ico");
                IconHelper.SaveAsMultiSizeIco(greenBmp, chromeOrigIco);

                // Create real Windows .lnk shortcuts via COM IShellLinkW
                string edgeStartLnk = Path.Combine(startMenu, "YouTube.lnk");
                string edgeDesktopLnk = Path.Combine(desktop, "YouTube.lnk");
                string edgeTaskbarLnk = Path.Combine(taskbar, "YouTube.lnk");
                string chromeStartLnk = Path.Combine(startMenu, "Chrome Apps", "Notion.lnk");

                ShellLinkHelper.CreateShortcut(edgeStartLnk, new ShellLinkData
                {
                    TargetPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge_proxy.exe",
                    Arguments = "--profile-directory=Default --app-id=edgeapp123",
                    IconPath = edgeOrigIco,
                    Description = "YouTube"
                });
                ShellLinkHelper.CreateShortcut(edgeDesktopLnk, new ShellLinkData
                {
                    TargetPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge_proxy.exe",
                    Arguments = "--profile-directory=Default --app-id=edgeapp123",
                    IconPath = edgeOrigIco,
                    Description = "YouTube"
                });
                ShellLinkHelper.CreateShortcut(edgeTaskbarLnk, new ShellLinkData
                {
                    TargetPath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge_proxy.exe",
                    Arguments = "--profile-directory=Default --app-id=edgeapp123",
                    IconPath = edgeOrigIco,
                    Description = "YouTube"
                });
                ShellLinkHelper.CreateShortcut(chromeStartLnk, new ShellLinkData
                {
                    TargetPath = @"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe",
                    Arguments = "--profile-directory=\"Profile 1\" --app-id=chromeapp456",
                    IconPath = chromeOrigIco,
                    Description = "Notion"
                });

                var env = new PwaEnvironment
                {
                    Browsers = new List<BrowserUserDataSpec>
                    {
                        new BrowserUserDataSpec { Browser = BrowserKind.Edge, ChannelName = "Edge", UserDataPath = edgeUserData },
                        new BrowserUserDataSpec { Browser = BrowserKind.Chrome, ChannelName = "Chrome", UserDataPath = chromeUserData }
                    },
                    StartMenuProgramsDir = startMenu,
                    DesktopDir = desktop,
                    TaskbarPinnedDir = taskbar,
                    StartPinnedDir = Path.Combine(tempRoot, "StartPinned"),
                    FallbackIconsRoot = Path.Combine(tempRoot, "FallbackIcons"),
                    MsixBackupRoot = Path.Combine(tempRoot, "MsixBackups"),
                    UseWindowsRegistry = false,
                    ScanMsixPackages = false,
                    TriggerShellNotifications = false
                };

                var service = new PwaService(env);

                // Test 1: Discovery
                var apps = service.DiscoverAllApps();
                Assert(apps.Count == 2, "Expected 2 apps, got " + apps.Count);
                var yt = apps.FirstOrDefault(a => a.AppId == "edgeapp123");
                var notion = apps.FirstOrDefault(a => a.AppId == "chromeapp456");
                Assert(yt != null, "Edge YouTube app not discovered");
                Assert(notion != null, "Chrome Notion app not discovered");
                Assert(yt.Name == "YouTube", "Expected YouTube, got " + yt.Name);
                Assert(yt.ProfileDisplayName == "个人", "Expected profile display name '个人', got " + yt.ProfileDisplayName);
                Assert(yt.Shortcuts.Count == 3, "Expected 3 shortcuts for YouTube, got " + yt.Shortcuts.Count);
                Assert(notion.ProfileDirName == "Profile 1" && notion.ProfileDisplayName == "工作", "Chrome Profile 1 parsing failed");
                Console.WriteLine("[PASS] Test 1: Discovery & profile parsing");

                // Test 2: Rename + Icon replacement from PNG
                string newPngPath = Path.Combine(tempRoot, "new_icon.png");
                IconHelper.SaveSquarePng(redBmp, 256, newPngPath);
                var loadedNewPng = IconHelper.LoadBitmapFromFile(newPngPath);
                Assert(loadedNewPng != null, "Failed to load new PNG icon");

                string applyMsg = service.ApplyChanges(yt, "油管视频", loadedNewPng, newPngPath);
                Console.WriteLine("  ApplyChanges: " + applyMsg);

                Assert(yt.Name == "油管视频", "App name not updated in memory");
                Assert(yt.HasBackup, "Backup should be created");
                Assert(File.Exists(Path.Combine(startMenu, "油管视频.lnk")), "Start menu shortcut not renamed");
                Assert(!File.Exists(edgeStartLnk), "Old start menu shortcut should be gone");
                Assert(File.Exists(Path.Combine(desktop, "油管视频.lnk")), "Desktop shortcut not renamed");
                Assert(File.Exists(Path.Combine(taskbar, "油管视频.lnk")), "Taskbar shortcut not renamed");

                var updatedLnkData = ShellLinkHelper.ReadShortcut(Path.Combine(startMenu, "油管视频.lnk"));
                Assert(updatedLnkData.Arguments.Contains("--app-id=edgeapp123"), "Shortcut arguments lost!");
                Assert(updatedLnkData.IconPath.Contains("custom_icon_"), "Shortcut icon path not updated to cache-busted ico");
                Assert(File.Exists(updatedLnkData.IconPath), "New .ico file does not exist");

                // Verify Manifest Resources PNG was updated to red
                var updatedManifestPng = IconHelper.LoadBitmapFromFile(edgeManifest128);
                Assert(IsCenterPixelCloseTo(updatedManifestPng, Colors.Crimson), "Manifest Resources PNG was not updated to new icon");
                Console.WriteLine("[PASS] Test 2: Rename, multi-size ICO, shortcut & manifest PNG updates");

                // Test 3: Re-discover after modification
                var rediscovered = service.DiscoverAllApps();
                var yt2 = rediscovered.First(a => a.AppId == "edgeapp123");
                Assert(yt2.Name == "油管视频", "Rediscovered name mismatch: " + yt2.Name);
                Assert(yt2.HasBackup, "Rediscovered HasBackup should be true");
                Console.WriteLine("[PASS] Test 3: Re-discovery after edits");

                // Test 4: Restore Original
                string restoreMsg = service.RestoreOriginal(yt2);
                Console.WriteLine("  RestoreOriginal: " + restoreMsg);
                Assert(yt2.Name == "YouTube", "Name not restored: " + yt2.Name);
                Assert(!yt2.HasBackup, "Backup flag should be cleared after restore");
                Assert(File.Exists(edgeStartLnk), "Original Start Menu shortcut not restored");
                var restoredManifestPng = IconHelper.LoadBitmapFromFile(edgeManifest128);
                Assert(IsCenterPixelCloseTo(restoredManifestPng, Colors.DodgerBlue), "Manifest PNG not restored to original blue");
                Console.WriteLine("[PASS] Test 4: Restore original name & icons");

                // Test 5: Edge MSIX Manifest Parsing & Pure-C# MSIX Packaging
                string fakeMsixDir = Path.Combine(tempRoot, "FakeMsixPkg");
                Directory.CreateDirectory(Path.Combine(fakeMsixDir, "Images"));
                IconHelper.SaveSquarePng(blueBmp, 150, Path.Combine(fakeMsixDir, "Images", "Square150x150Logo.png"));
                IconHelper.SaveSquarePng(blueBmp, 256, Path.Combine(fakeMsixDir, "Images", "Square44x44Logo.targetsize-256.png"));
                File.WriteAllText(Path.Combine(fakeMsixDir, "AppxManifest.xml"),
                    "<?xml version=\"1.0\"?><Package xmlns=\"http://schemas.microsoft.com/appx/manifest/foundation/windows10\" xmlns:uap=\"http://schemas.microsoft.com/appx/manifest/uap/windows10\" xmlns:uap3=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/3\" xmlns:uap10=\"http://schemas.microsoft.com/appx/manifest/uap/windows10/10\">" +
                    "<Identity Name=\"gemini.google.com-D0A8E439\" Publisher=\"CN=gemini.google.com, OID.2.25.311729368913984317654407730594956997722=1\" Version=\"1.0.0.1\" ProcessorArchitecture=\"neutral\"/>" +
                    "<Properties><DisplayName>Gemini</DisplayName><PublisherDisplayName>gemini.google.com</PublisherDisplayName><Logo>Images\\Square150x150Logo.png</Logo></Properties>" +
                    "<Dependencies><uap10:HostRuntimeDependency Name=\"Microsoft.MicrosoftEdge.Stable\"/></Dependencies>" +
                    "<Applications><Application Id=\"App\" uap10:HostId=\"PWA\" uap10:Parameters=\"--app-id=gdfaincndogidkdcdkhapmbffkckdkhn --ip-edge-aumid=Microsoft.MicrosoftEdge.Stable_8wekyb3d8bbwe!MSEDGE\">" +
                    "<uap:VisualElements DisplayName=\"Gemini\" Description=\"Gemini\"/>" +
                    "<Extensions><uap3:Extension Category=\"windows.appExtension\"><uap3:AppExtension Name=\"com.ms.webapp.internals.4\" Id=\"gemini.google.com-D0A8E439\" Description=\"parameters?--app-id=gdfaincndogidkdcdkhapmbffkckdkhn;profile-directory?Profile 1;start-url?https://gemini.google.com/app\"/></uap3:Extension></Extensions>" +
                    "</Application></Applications></Package>", new System.Text.UTF8Encoding(false));

                var parsedMsix = MsixHelper.TryParseManifest("gemini.google.com-D0A8E439_1.0.0.1_neutral__vn3jms8s81tkg", fakeMsixDir);
                Assert(parsedMsix != null, "MSIX manifest parsing failed");
                Assert(parsedMsix.DisplayName == "Gemini", "MSIX DisplayName mismatch: " + parsedMsix.DisplayName);
                Assert(parsedMsix.AppId == "gdfaincndogidkdcdkhapmbffkckdkhn", "MSIX AppId mismatch: " + parsedMsix.AppId);
                Assert(parsedMsix.ProfileDirName == "Profile 1", "MSIX Profile mismatch: " + parsedMsix.ProfileDirName);
                Assert(parsedMsix.StartUrl == "https://gemini.google.com/app", "MSIX StartUrl mismatch");

                string outMsix = Path.Combine(tempRoot, "test.msix");
                MsixHelper.BuildMsixPackage(fakeMsixDir, outMsix);
                Assert(File.Exists(outMsix) && new FileInfo(outMsix).Length > 500, "Generated .msix archive invalid");
                Console.WriteLine("[PASS] Test 5: Edge MSIX manifest parsing & pure-C# .msix packaging");

                // Test 6: Export current icon to PNG and ICO
                string exportedPng = Path.Combine(tempRoot, "exported.png");
                string exportedIco = Path.Combine(tempRoot, "exported.ico");
                IconHelper.ExportIconToFile(yt2.Icon as BitmapSource, yt2.IconPath, exportedPng);
                IconHelper.ExportIconToFile(yt2.Icon as BitmapSource, yt2.IconPath, exportedIco);
                Assert(File.Exists(exportedPng) && IconHelper.LoadBitmapFromFile(exportedPng) != null, "Exported PNG invalid");
                Assert(File.Exists(exportedIco) && IconHelper.LoadBitmapFromFile(exportedIco) != null, "Exported ICO invalid");
                Console.WriteLine("[PASS] Test 6: Export existing icon to PNG & ICO");

                // Test 7: Instantiate MainWindow UI & test ThemeManager (Light + Dark) without showing
                var wpfApp = new Application();
                var win = new MainWindow(service);
                ThemeManager.ApplyTheme(win.Resources, true);
                ThemeManager.ApplyTheme(win.Resources, false);
                Console.WriteLine("[PASS] Test 7: MainWindow WPF layout & theme initialization");

                Console.WriteLine("=== ALL 7 TESTS PASSED ===");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("[FAIL] " + ex);
                return 1;
            }
            finally
            {
                try { Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static BitmapSource CreateSolidBitmap(Color color, int size)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, size, size));
            }
            var rtb = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(visual);
            rtb.Freeze();
            return rtb;
        }

        private static bool IsCenterPixelCloseTo(BitmapSource bmp, Color expected)
        {
            var bgra = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
            byte[] pixel = new byte[4];
            bgra.CopyPixels(new Int32Rect(bgra.PixelWidth / 2, bgra.PixelHeight / 2, 1, 1), pixel, 4, 0);
            return Math.Abs(pixel[2] - expected.R) < 15 &&
                   Math.Abs(pixel[1] - expected.G) < 15 &&
                   Math.Abs(pixel[0] - expected.B) < 15;
        }

        private static void Assert(bool cond, string message)
        {
            if (!cond) throw new Exception("Assertion failed: " + message);
        }
    }
}
