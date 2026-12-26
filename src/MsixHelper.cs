using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Xml;

namespace PwaRename
{
    public class MsixPwaInfo
    {
        public string PackageFullName { get; set; }
        public string PackageFamilyName { get; set; }
        public string IdentityName { get; set; }
        public string Publisher { get; set; }
        public string Version { get; set; }
        public string InstallLocation { get; set; }
        public string DisplayName { get; set; }
        public string AppId { get; set; }
        public string ProfileDirName { get; set; }
        public string StartUrl { get; set; }
        public string BrowserChannel { get; set; }
        public string HostRuntimeName { get; set; }
        public string BestLogoPath { get; set; }
    }

    public static class MsixHelper
    {
        private const int BlockSize = 65536;
        private static readonly uint[] Crc32Table = BuildCrc32Table();

        private static readonly Regex AppIdRegex = new Regex(@"--app-id=(?:""([^""]+)""|([^\s"";]+))", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ProfileRegex = new Regex(@"profile-directory\?([^;""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex StartUrlRegex = new Regex(@"start-url\?([^;""]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TargetSizeRegex = new Regex(@"targetsize-(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Parses an installed Edge MSIX PWA's AppxManifest.xml. Returns null if not an Edge/Chrome PWA package.
        /// </summary>
        public static MsixPwaInfo TryParseManifest(string packageFullName, string installLocation)
        {
            if (string.IsNullOrEmpty(installLocation)) return null;
            string manifestPath = Path.Combine(installLocation, "AppxManifest.xml");
            if (!File.Exists(manifestPath)) return null;

            string rawXml;
            try { rawXml = File.ReadAllText(manifestPath, Encoding.UTF8); }
            catch { return null; }

            if (rawXml.IndexOf("HostId=\"PWA\"", StringComparison.OrdinalIgnoreCase) < 0 &&
                rawXml.IndexOf("com.ms.webapp.internals", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            try
            {
                var doc = new XmlDocument();
                doc.LoadXml(rawXml);

                var nsmgr = new XmlNamespaceManager(doc.NameTable);
                nsmgr.AddNamespace("def", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
                nsmgr.AddNamespace("uap", "http://schemas.microsoft.com/appx/manifest/uap/windows10");
                nsmgr.AddNamespace("uap3", "http://schemas.microsoft.com/appx/manifest/uap/windows10/3");
                nsmgr.AddNamespace("uap10", "http://schemas.microsoft.com/appx/manifest/uap/windows10/10");

                var identityNode = doc.SelectSingleNode("/def:Package/def:Identity", nsmgr);
                if (identityNode == null || identityNode.Attributes == null) return null;

                string idName = GetAttr(identityNode, "Name");
                string publisher = GetAttr(identityNode, "Publisher");
                string version = GetAttr(identityNode, "Version");

                var propsDisplay = doc.SelectSingleNode("/def:Package/def:Properties/def:DisplayName", nsmgr);
                var visualEl = doc.SelectSingleNode("/def:Package/def:Applications/def:Application/uap:VisualElements", nsmgr);
                string displayName = propsDisplay != null ? propsDisplay.InnerText.Trim() : null;
                if (string.IsNullOrEmpty(displayName) && visualEl != null)
                    displayName = GetAttr(visualEl, "DisplayName");

                var appNode = doc.SelectSingleNode("/def:Package/def:Applications/def:Application", nsmgr);
                string appParams = appNode != null ? GetAttr(appNode, "Parameters") : "";

                string extDesc = "";
                var extNodes = doc.SelectNodes("//uap3:AppExtension", nsmgr);
                if (extNodes != null)
                {
                    foreach (XmlNode en in extNodes)
                    {
                        string extName = GetAttr(en, "Name");
                        if (!string.IsNullOrEmpty(extName) && extName.StartsWith("com.ms.webapp.internals", StringComparison.OrdinalIgnoreCase))
                        {
                            extDesc = GetAttr(en, "Description") ?? "";
                            break;
                        }
                    }
                }

                string appId = ExtractGroup(AppIdRegex, appParams);
                if (string.IsNullOrEmpty(appId))
                    appId = ExtractGroup(AppIdRegex, extDesc);
                if (string.IsNullOrEmpty(appId))
                    appId = idName;

                string profileDir = ExtractGroup(ProfileRegex, extDesc);
                if (string.IsNullOrEmpty(profileDir))
                    profileDir = "Default";

                string startUrl = ExtractGroup(StartUrlRegex, extDesc);

                // Detect Edge channel from HostRuntimeDependency
                var hostDep = doc.SelectSingleNode("/def:Package/def:Dependencies/uap10:HostRuntimeDependency", nsmgr);
                string hostName = hostDep != null ? (GetAttr(hostDep, "Name") ?? "") : "";
                string channel = "Edge";
                if (hostName.IndexOf("Beta", StringComparison.OrdinalIgnoreCase) >= 0) channel = "Edge Beta";
                else if (hostName.IndexOf("Dev", StringComparison.OrdinalIgnoreCase) >= 0) channel = "Edge Dev";
                else if (hostName.IndexOf("Canary", StringComparison.OrdinalIgnoreCase) >= 0) channel = "Edge Canary";

                string familyName = DerivePackageFamilyName(packageFullName, idName);
                string bestLogo = FindBestLogoInPackage(installLocation);

                return new MsixPwaInfo
                {
                    PackageFullName = packageFullName,
                    PackageFamilyName = familyName,
                    IdentityName = idName,
                    Publisher = publisher,
                    Version = version,
                    InstallLocation = installLocation,
                    DisplayName = displayName ?? idName,
                    AppId = appId,
                    ProfileDirName = profileDir,
                    StartUrl = startUrl,
                    BrowserChannel = channel,
                    HostRuntimeName = hostName,
                    BestLogoPath = bestLogo
                };
            }
            catch
            {
                return null;
            }
        }

        public static string FindBestLogoInPackage(string installLocation)
        {
            string imagesDir = Path.Combine(installLocation, "Images");
            if (!Directory.Exists(imagesDir)) return null;

            string[] preferred = new string[]
            {
                "Square44x44Logo.targetsize-256_altform-unplated.png",
                "Square44x44Logo.targetsize-256.png",
                "Square150x150Logo.png",
                "StoreLogo.png",
                "Square44x44Logo.targetsize-48.png",
                "SmallTile.png"
            };
            foreach (string name in preferred)
            {
                string p = Path.Combine(imagesDir, name);
                if (File.Exists(p)) return p;
            }
            try
            {
                string[] any = Directory.GetFiles(imagesDir, "*.png");
                return any.Length > 0 ? any[0] : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// Repackages an installed unsigned Edge MSIX PWA with a new DisplayName and/or new icon bitmap,
        /// increments its version, builds a valid AppxBlockMap.xml + [Content_Types].xml + ZIP (.msix),
        /// and updates the package in place via Add-AppxPackage -AllowUnsigned.
        /// </summary>
        public static string UpdateMsixPwaInPlace(
            string sourceInstallDir,
            string newDisplayName,
            BitmapSource newIconBitmap,
            bool bumpVersion = true)
        {
            if (string.IsNullOrEmpty(sourceInstallDir) || !Directory.Exists(sourceInstallDir))
                throw new DirectoryNotFoundException("找不到 MSIX 应用安装目录: " + sourceInstallDir);

            string tempWork = Path.Combine(Path.GetTempPath(), "pwa-msix-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string stagingDir = Path.Combine(tempWork, "staging");
            string msixPath = Path.Combine(tempWork, "update.msix");

            try
            {
                Directory.CreateDirectory(stagingDir);
                CopyDirectoryExcludingMetadata(sourceInstallDir, stagingDir);

                // 1. Update AppxManifest.xml (DisplayName, Description, Version)
                string manifestPath = Path.Combine(stagingDir, "AppxManifest.xml");
                string newVersion = UpdateManifestXml(manifestPath, newDisplayName, bumpVersion);

                // 2. Replace all PNG icons in Images\ with exact pixel dimensions matching original files
                if (newIconBitmap != null)
                {
                    string imagesDir = Path.Combine(stagingDir, "Images");
                    if (Directory.Exists(imagesDir))
                    {
                        foreach (string pngPath in Directory.GetFiles(imagesDir, "*.png"))
                        {
                            int targetSize = DetermineTargetImageSize(pngPath);
                            IconHelper.SaveSquarePng(newIconBitmap, targetSize, pngPath);
                        }
                    }
                }

                // 3. Build valid .msix archive with AppxBlockMap.xml and [Content_Types].xml
                BuildMsixPackage(stagingDir, msixPath);

                // 4. Deploy in-place using Windows PowerShell Add-AppxPackage -AllowUnsigned
                DeployUnsignedMsix(msixPath);

                return newVersion;
            }
            finally
            {
                try { Directory.Delete(tempWork, true); } catch { }
            }
        }

        /// <summary>
        /// Builds a valid .msix package from a staging directory containing AppxManifest.xml, resources.pri, Images\*, etc.
        /// Automatically generates AppxBlockMap.xml (SHA256 per 64KB block + exact LfhSize) and [Content_Types].xml.
        /// </summary>
        public static void BuildMsixPackage(string stagingDir, string outputMsixPath)
        {
            var payloadFiles = new List<string>();
            CollectFilesRecursive(stagingDir, stagingDir, payloadFiles);
            payloadFiles.Sort(StringComparer.OrdinalIgnoreCase);

            var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var zipEntries = new List<ZipEntryRecord>();
            var blockMapSb = new StringBuilder();
            blockMapSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\r\n");
            blockMapSb.Append("<BlockMap xmlns=\"http://schemas.microsoft.com/appx/2010/blockmap\" HashMethod=\"http://www.w3.org/2001/04/xmlenc#sha256\">");

            using (var sha = SHA256.Create())
            {
                foreach (string relPathBackslash in payloadFiles)
                {
                    if (string.Equals(relPathBackslash, "AppxBlockMap.xml", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(relPathBackslash, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(relPathBackslash, "AppxSignature.p7x", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string fullPath = Path.Combine(stagingDir, relPathBackslash);
                    byte[] rawBytes = File.ReadAllBytes(fullPath);

                    string ext = Path.GetExtension(relPathBackslash).TrimStart('.').ToLowerInvariant();
                    if (!string.IsNullOrEmpty(ext))
                        extensions.Add(ext);

                    string zipName = relPathBackslash.Replace('\\', '/');
                    byte[] zipNameBytes = Encoding.UTF8.GetBytes(zipName);
                    int lfhSize = 30 + zipNameBytes.Length;

                    // Compress in 64KB independent Deflate blocks (Wait: or Store method 0!)
                    // Using Store (method 0) is valid per OPC/AppX spec and avoids deflate framing ambiguity;
                    // for uncompressed entries in AppxBlockMap, <Block Hash="..."/> omits Size attribute.
                    blockMapSb.AppendFormat("<File Name=\"{0}\" Size=\"{1}\" LfhSize=\"{2}\">",
                        EscapeXmlAttr(relPathBackslash), rawBytes.Length, lfhSize);

                    if (rawBytes.Length == 0)
                    {
                        string emptyHash = Convert.ToBase64String(sha.ComputeHash(rawBytes));
                        blockMapSb.AppendFormat("<Block Hash=\"{0}\"/>", emptyHash);
                    }
                    else
                    {
                        for (int offset = 0; offset < rawBytes.Length; offset += BlockSize)
                        {
                            int len = Math.Min(BlockSize, rawBytes.Length - offset);
                            byte[] hash = sha.ComputeHash(rawBytes, offset, len);
                            blockMapSb.AppendFormat("<Block Hash=\"{0}\"/>", Convert.ToBase64String(hash));
                        }
                    }
                    blockMapSb.Append("</File>");

                    zipEntries.Add(new ZipEntryRecord
                    {
                        ZipPath = zipName,
                        NameBytes = zipNameBytes,
                        UncompressedData = rawBytes,
                        StoredData = rawBytes,
                        CompressionMethod = 0, // Store
                        Crc32 = ComputeCrc32(rawBytes)
                    });
                }
            }

            blockMapSb.Append("</BlockMap>");
            byte[] blockMapBytes = Encoding.UTF8.GetBytes(blockMapSb.ToString());
            zipEntries.Add(CreateStoredEntry("AppxBlockMap.xml", blockMapBytes));

            byte[] contentTypesBytes = Encoding.UTF8.GetBytes(BuildContentTypesXml(extensions));
            zipEntries.Add(CreateStoredEntry("[Content_Types].xml", contentTypesBytes));

            WriteDeterministicZip(outputMsixPath, zipEntries);
        }

        public static void DeployUnsignedMsix(string msixPath)
        {
            string escaped = msixPath.Replace("'", "''");
            string script = "Add-AppxPackage -Path '" + escaped + "' -AllowUnsigned -ForceUpdateFromAnyVersion -ErrorAction Stop";

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + script + "\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (var proc = Process.Start(psi))
            {
                string stdout = proc.StandardOutput.ReadToEnd();
                string stderr = proc.StandardError.ReadToEnd();
                proc.WaitForExit(30000);

                if (proc.ExitCode != 0)
                {
                    string err = !string.IsNullOrWhiteSpace(stderr) ? stderr.Trim() : stdout.Trim();
                    throw new InvalidOperationException("更新 Edge MSIX 应用包失败: " + err);
                }
            }
        }

        private static string UpdateManifestXml(string manifestPath, string newDisplayName, bool bumpVersion)
        {
            var doc = new XmlDocument { PreserveWhitespace = true };
            doc.Load(manifestPath);

            var nsmgr = new XmlNamespaceManager(doc.NameTable);
            nsmgr.AddNamespace("def", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
            nsmgr.AddNamespace("uap", "http://schemas.microsoft.com/appx/manifest/uap/windows10");

            string resultVersion = "1.0.0.1";
            var identityNode = doc.SelectSingleNode("/def:Package/def:Identity", nsmgr);
            if (identityNode != null && identityNode.Attributes != null)
            {
                var verAttr = identityNode.Attributes["Version"];
                if (verAttr != null)
                {
                    resultVersion = bumpVersion ? IncrementVersion(verAttr.Value) : verAttr.Value;
                    verAttr.Value = resultVersion;
                }
            }

            if (!string.IsNullOrWhiteSpace(newDisplayName))
            {
                var propsDisplay = doc.SelectSingleNode("/def:Package/def:Properties/def:DisplayName", nsmgr);
                if (propsDisplay != null)
                    propsDisplay.InnerText = newDisplayName;

                var visualEl = doc.SelectSingleNode("/def:Package/def:Applications/def:Application/uap:VisualElements", nsmgr);
                if (visualEl != null && visualEl.Attributes != null)
                {
                    if (visualEl.Attributes["DisplayName"] != null)
                        visualEl.Attributes["DisplayName"].Value = newDisplayName;
                    if (visualEl.Attributes["Description"] != null)
                        visualEl.Attributes["Description"].Value = newDisplayName;
                }
            }

            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = false,
                OmitXmlDeclaration = false
            };
            using (var xw = XmlWriter.Create(manifestPath, settings))
            {
                doc.Save(xw);
            }
            return resultVersion;
        }

        private static string IncrementVersion(string version)
        {
            try
            {
                string[] parts = (version ?? "1.0.0.0").Split('.');
                int[] nums = new int[4];
                for (int i = 0; i < Math.Min(4, parts.Length); i++)
                {
                    int v;
                    int.TryParse(parts[i], out v);
                    nums[i] = v;
                }
                if (nums[3] < 65000) nums[3]++;
                else { nums[3] = 0; nums[2]++; }
                return string.Format("{0}.{1}.{2}.{3}", nums[0], nums[1], nums[2], nums[3]);
            }
            catch
            {
                return "1.0.0.1";
            }
        }

        private static int DetermineTargetImageSize(string pngPath)
        {
            // First try reading existing PNG pixel width
            try
            {
                var existing = IconHelper.LoadBitmapFromFile(pngPath);
                if (existing != null && existing.PixelWidth >= 16 && existing.PixelWidth <= 1024)
                    return existing.PixelWidth;
            }
            catch { }

            // Fallback to filename conventions
            string name = Path.GetFileName(pngPath);
            var m = TargetSizeRegex.Match(name);
            if (m.Success)
            {
                int sz;
                if (int.TryParse(m.Groups[1].Value, out sz)) return sz;
            }
            if (name.IndexOf("150x150", StringComparison.OrdinalIgnoreCase) >= 0) return 150;
            if (name.IndexOf("SmallTile", StringComparison.OrdinalIgnoreCase) >= 0) return 71;
            if (name.IndexOf("StoreLogo", StringComparison.OrdinalIgnoreCase) >= 0) return 50;
            return 256;
        }

        private static void CopyDirectoryExcludingMetadata(string srcDir, string dstDir)
        {
            foreach (string file in Directory.GetFiles(srcDir))
            {
                string name = Path.GetFileName(file);
                if (string.Equals(name, "AppxBlockMap.xml", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "[Content_Types].xml", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "AppxSignature.p7x", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                File.Copy(file, Path.Combine(dstDir, name), true);
            }
            foreach (string sub in Directory.GetDirectories(srcDir))
            {
                string subName = Path.GetFileName(sub);
                if (string.Equals(subName, "AppxMetadata", StringComparison.OrdinalIgnoreCase))
                    continue;
                string subDst = Path.Combine(dstDir, subName);
                Directory.CreateDirectory(subDst);
                CopyDirectoryExcludingMetadata(sub, subDst);
            }
        }

        private static void CollectFilesRecursive(string rootDir, string currentDir, List<string> results)
        {
            foreach (string file in Directory.GetFiles(currentDir))
            {
                string rel = file.Substring(rootDir.Length).TrimStart('\\', '/');
                results.Add(rel);
            }
            foreach (string sub in Directory.GetDirectories(currentDir))
            {
                CollectFilesRecursive(rootDir, sub, results);
            }
        }

        private static string BuildContentTypesXml(HashSet<string> extensions)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
            sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
            foreach (string ext in extensions)
            {
                string ct = "application/octet-stream";
                if (ext == "png") ct = "image/png";
                else if (ext == "ico") ct = "image/x-icon";
                else if (ext == "jpg" || ext == "jpeg") ct = "image/jpeg";
                else if (ext == "xml") ct = "application/vnd.ms-appx.manifest+xml";
                else if (ext == "pri") ct = "application/octet-stream";
                sb.AppendFormat("<Default Extension=\"{0}\" ContentType=\"{1}\"/>", EscapeXmlAttr(ext), ct);
            }
            if (!extensions.Contains("xml"))
                sb.Append("<Default Extension=\"xml\" ContentType=\"application/vnd.ms-appx.manifest+xml\"/>");
            sb.Append("<Override PartName=\"/AppxBlockMap.xml\" ContentType=\"application/vnd.ms-appx.blockmap+xml\"/>");
            sb.Append("</Types>");
            return sb.ToString();
        }

        private class ZipEntryRecord
        {
            public string ZipPath;
            public byte[] NameBytes;
            public byte[] UncompressedData;
            public byte[] StoredData;
            public ushort CompressionMethod;
            public uint Crc32;
            public uint LocalHeaderOffset;
        }

        private static ZipEntryRecord CreateStoredEntry(string zipPath, byte[] data)
        {
            return new ZipEntryRecord
            {
                ZipPath = zipPath,
                NameBytes = Encoding.UTF8.GetBytes(zipPath),
                UncompressedData = data,
                StoredData = data,
                CompressionMethod = 0,
                Crc32 = ComputeCrc32(data)
            };
        }

        private static void WriteDeterministicZip(string outputPath, List<ZipEntryRecord> entries)
        {
            using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                ushort dosTime = 0;
                ushort dosDate = (ushort)(((2026 - 1980) << 9) | (1 << 5) | 1);

                // Local file headers + data (extra field = 0 -> LfhSize == 30 + NameBytes.Length)
                foreach (var e in entries)
                {
                    e.LocalHeaderOffset = (uint)fs.Position;
                    bw.Write((uint)0x04034B50); // Local file header signature
                    bw.Write((ushort)20);       // Version needed to extract (2.0)
                    bw.Write((ushort)0x0800);   // General purpose bit flag: UTF-8 filename
                    bw.Write(e.CompressionMethod);
                    bw.Write(dosTime);
                    bw.Write(dosDate);
                    bw.Write(e.Crc32);
                    bw.Write((uint)e.StoredData.Length);
                    bw.Write((uint)e.UncompressedData.Length);
                    bw.Write((ushort)e.NameBytes.Length);
                    bw.Write((ushort)0);        // Extra field length = 0
                    bw.Write(e.NameBytes);
                    bw.Write(e.StoredData);
                }

                uint centralDirOffset = (uint)fs.Position;

                // Central directory headers
                foreach (var e in entries)
                {
                    bw.Write((uint)0x02014B50); // Central directory signature
                    bw.Write((ushort)20);       // Version made by
                    bw.Write((ushort)20);       // Version needed
                    bw.Write((ushort)0x0800);   // UTF-8 flag
                    bw.Write(e.CompressionMethod);
                    bw.Write(dosTime);
                    bw.Write(dosDate);
                    bw.Write(e.Crc32);
                    bw.Write((uint)e.StoredData.Length);
                    bw.Write((uint)e.UncompressedData.Length);
                    bw.Write((ushort)e.NameBytes.Length);
                    bw.Write((ushort)0);        // Extra field length
                    bw.Write((ushort)0);        // Comment length
                    bw.Write((ushort)0);        // Disk number start
                    bw.Write((ushort)0);        // Internal file attributes
                    bw.Write((uint)0);          // External file attributes
                    bw.Write(e.LocalHeaderOffset);
                    bw.Write(e.NameBytes);
                }

                uint centralDirSize = (uint)fs.Position - centralDirOffset;

                // End of central directory record
                bw.Write((uint)0x06054B50);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((ushort)entries.Count);
                bw.Write((ushort)entries.Count);
                bw.Write(centralDirSize);
                bw.Write(centralDirOffset);
                bw.Write((ushort)0);
            }
        }

        private static uint[] BuildCrc32Table()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int j = 0; j < 8; j++)
                    c = ((c & 1) != 0) ? (0xEDB88320u ^ (c >> 1)) : (c >> 1);
                table[i] = c;
            }
            return table;
        }

        private static uint ComputeCrc32(byte[] data)
        {
            uint crc = 0xFFFFFFFFu;
            for (int i = 0; i < data.Length; i++)
                crc = Crc32Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc ^ 0xFFFFFFFFu;
        }

        private static string DerivePackageFamilyName(string packageFullName, string identityName)
        {
            if (string.IsNullOrEmpty(packageFullName)) return identityName;
            int lastUnderscore = packageFullName.LastIndexOf("__", StringComparison.Ordinal);
            if (lastUnderscore > 0 && !string.IsNullOrEmpty(identityName))
                return identityName + "_" + packageFullName.Substring(lastUnderscore + 2);
            return packageFullName;
        }

        private static string GetAttr(XmlNode node, string localName)
        {
            if (node == null || node.Attributes == null) return null;
            foreach (XmlAttribute attr in node.Attributes)
            {
                if (string.Equals(attr.LocalName, localName, StringComparison.OrdinalIgnoreCase))
                    return attr.Value;
            }
            return null;
        }

        private static string ExtractGroup(Regex regex, string input)
        {
            if (string.IsNullOrEmpty(input)) return null;
            var m = regex.Match(input);
            if (!m.Success) return null;
            for (int i = 1; i < m.Groups.Count; i++)
            {
                if (!string.IsNullOrEmpty(m.Groups[i].Value))
                    return m.Groups[i].Value.Trim();
            }
            return null;
        }

        private static string EscapeXmlAttr(string value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }
    }
}
