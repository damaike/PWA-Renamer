using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace PwaRename
{
    public class ShellLinkData
    {
        public string TargetPath { get; set; }
        public string Arguments { get; set; }
        public string WorkingDirectory { get; set; }
        public string Description { get; set; }
        public string IconPath { get; set; }
        public int IconIndex { get; set; }
    }

    public static class ShellLinkHelper
    {
        private const uint STGM_READ = 0x00000000;
        private const uint STGM_READWRITE = 0x00000002;
        private const uint SLGP_RAWPATH = 0x00000004;

        private const int SHCNE_ASSOCCHANGED = 0x08000000;
        private const int SHCNE_UPDATEDIR = 0x00001000;
        private const int SHCNE_UPDATEITEM = 0x00002000;
        private const uint SHCNF_IDLIST = 0x0000;
        private const uint SHCNF_PATHW = 0x0005;

        [ComImport]
        [Guid("00021401-0000-0000-C000-000000000046")]
        private class ShellLinkCoClass
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out ushort pwHotkey);
            void SetHotkey(ushort wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, string dwItem1, string dwItem2);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static void ApplyWindowTheme(IntPtr hwnd, bool isDark)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int darkVal = isDark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE = 20 (Windows 10 20H1+ / Windows 11), fallback 19
                if (DwmSetWindowAttribute(hwnd, 20, ref darkVal, sizeof(int)) != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref darkVal, sizeof(int));
                }
                // DWMWA_WINDOW_CORNER_PREFERENCE = 33 -> DWMWCP_ROUND = 2
                int corner = 2;
                DwmSetWindowAttribute(hwnd, 33, ref corner, sizeof(int));
            }
            catch
            {
                // Ignore on older Windows versions
            }
        }

        public static ShellLinkData ReadShortcut(string lnkPath)
        {
            if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath))
                return null;

            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLinkCoClass();
                IPersistFile persist = (IPersistFile)link;
                persist.Load(lnkPath, (int)STGM_READ);

                var sbTarget = new StringBuilder(1024);
                var sbArgs = new StringBuilder(4096);
                var sbWork = new StringBuilder(1024);
                var sbDesc = new StringBuilder(1024);
                var sbIcon = new StringBuilder(1024);
                int iconIndex;

                link.GetPath(sbTarget, sbTarget.Capacity, IntPtr.Zero, SLGP_RAWPATH);
                if (sbTarget.Length == 0)
                    link.GetPath(sbTarget, sbTarget.Capacity, IntPtr.Zero, 0);

                link.GetArguments(sbArgs, sbArgs.Capacity);
                link.GetWorkingDirectory(sbWork, sbWork.Capacity);
                link.GetDescription(sbDesc, sbDesc.Capacity);
                link.GetIconLocation(sbIcon, sbIcon.Capacity, out iconIndex);

                return new ShellLinkData
                {
                    TargetPath = Environment.ExpandEnvironmentVariables(sbTarget.ToString().Trim()),
                    Arguments = sbArgs.ToString().Trim(),
                    WorkingDirectory = sbWork.ToString().Trim(),
                    Description = sbDesc.ToString().Trim(),
                    IconPath = Environment.ExpandEnvironmentVariables(sbIcon.ToString().Trim()),
                    IconIndex = iconIndex
                };
            }
            catch
            {
                return null;
            }
            finally
            {
                if (link != null)
                    Marshal.FinalReleaseComObject(link);
            }
        }

        /// <summary>
        /// Modifies an existing .lnk in place via IPersistFile so all extra Shell properties
        /// (such as System.AppUserModel.ID for Taskbar grouping) are preserved intact.
        /// </summary>
        public static void UpdateShortcut(string lnkPath, string newIconPath, int iconIndex, string newDescription)
        {
            IShellLinkW link = null;
            try
            {
                link = (IShellLinkW)new ShellLinkCoClass();
                IPersistFile persist = (IPersistFile)link;
                persist.Load(lnkPath, (int)STGM_READWRITE);

                if (!string.IsNullOrEmpty(newIconPath))
                {
                    link.SetIconLocation(newIconPath, iconIndex);
                }
                if (newDescription != null)
                {
                    link.SetDescription(newDescription);
                }

                persist.Save(lnkPath, true);
            }
            finally
            {
                if (link != null)
                    Marshal.FinalReleaseComObject(link);
            }
        }

        public static void CreateShortcut(string lnkPath, ShellLinkData data)
        {
            IShellLinkW link = null;
            try
            {
                string dir = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                link = (IShellLinkW)new ShellLinkCoClass();
                if (!string.IsNullOrEmpty(data.TargetPath))
                    link.SetPath(data.TargetPath);
                if (!string.IsNullOrEmpty(data.Arguments))
                    link.SetArguments(data.Arguments);
                if (!string.IsNullOrEmpty(data.WorkingDirectory))
                    link.SetWorkingDirectory(data.WorkingDirectory);
                if (!string.IsNullOrEmpty(data.Description))
                    link.SetDescription(data.Description);
                if (!string.IsNullOrEmpty(data.IconPath))
                    link.SetIconLocation(data.IconPath, data.IconIndex);

                IPersistFile persist = (IPersistFile)link;
                persist.Save(lnkPath, true);
            }
            finally
            {
                if (link != null)
                    Marshal.FinalReleaseComObject(link);
            }
        }

        public static void NotifyItemUpdated(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                SHChangeNotify(SHCNE_UPDATEITEM, SHCNF_PATHW, path, null);
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    SHChangeNotify(SHCNE_UPDATEDIR, SHCNF_PATHW, dir, null);
            }
            catch { }
        }

        public static void NotifyShellAssocChanged()
        {
            try
            {
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST, IntPtr.Zero, IntPtr.Zero);
            }
            catch { }
        }
    }
}
