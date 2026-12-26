using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;

namespace PwaRename
{
    public enum BrowserKind
    {
        Edge,
        Chrome
    }

    public enum ShortcutLocation
    {
        StartMenu,
        Desktop,
        Taskbar,
        StartPinned,
        Startup,
        Other
    }

    public class PwaShortcut
    {
        public string FilePath { get; set; }
        public ShortcutLocation Location { get; set; }
        public string TargetPath { get; set; }
        public string Arguments { get; set; }
        public string IconLocation { get; set; }
        public string Description { get; set; }

        public string LocationLabel
        {
            get
            {
                switch (Location)
                {
                    case ShortcutLocation.StartMenu: return "开始菜单";
                    case ShortcutLocation.Desktop: return "桌面";
                    case ShortcutLocation.Taskbar: return "任务栏固定";
                    case ShortcutLocation.StartPinned: return "开始屏幕固定";
                    case ShortcutLocation.Startup: return "开机启动";
                    default: return "其他快捷方式";
                }
            }
        }

        public string FileName
        {
            get { return string.IsNullOrEmpty(FilePath) ? "" : Path.GetFileName(FilePath); }
        }
    }

    public class PwaBackupMeta
    {
        public string OriginalName { get; set; }
        public string OriginalIconFileName { get; set; }
        public string OriginalRegistryDisplayName { get; set; }
        public string OriginalRegistryDisplayIcon { get; set; }
        public bool IsMsixPwa { get; set; }
        public string OriginalMsixVersion { get; set; }
    }

    public class PwaApp : INotifyPropertyChanged
    {
        private string _name;
        private ImageSource _icon;
        private string _iconPath;
        private bool _hasBackup;

        public string Key
        {
            get { return BrowserChannel + "|" + ProfileDirName + "|" + AppId; }
        }

        public BrowserKind Browser { get; set; }
        public string BrowserChannel { get; set; } // e.g. "Edge", "Edge Beta", "Chrome", "Chrome Canary"
        public string ProfileDirName { get; set; } // e.g. "Default", "Profile 1"
        public string ProfileDisplayName { get; set; } // e.g. "个人", "Work"
        public string AppId { get; set; }
        public string StartUrl { get; set; }

        // Edge MSIX Hosted App fields
        public bool IsMsixPwa { get; set; }
        public string MsixPackageFullName { get; set; }
        public string MsixPackageFamilyName { get; set; }
        public string MsixIdentityName { get; set; }
        public string MsixVersion { get; set; }
        public string MsixInstallLocation { get; set; }

        public string Name
        {
            get { return _name; }
            set
            {
                if (_name != value)
                {
                    _name = value;
                    OnPropertyChanged("Name");
                }
            }
        }

        public string CrxDirectory { get; set; } // ...\Web Applications\_crx_<AppId>
        public string ManifestResourcesAppDir { get; set; } // ...\Web Applications\Manifest Resources\<AppId>
        public string ManifestIconsDirectory { get; set; } // ...\Web Applications\Manifest Resources\<AppId>\Icons
        public string UninstallRegistrySubKey { get; set; } // subkey name under HKCU\...\Uninstall
        public string UninstallDisplayName { get; set; }
        public string UninstallDisplayIcon { get; set; }

        public string IconPath
        {
            get { return _iconPath; }
            set
            {
                if (_iconPath != value)
                {
                    _iconPath = value;
                    OnPropertyChanged("IconPath");
                }
            }
        }

        public ImageSource Icon
        {
            get { return _icon; }
            set
            {
                if (_icon != value)
                {
                    _icon = value;
                    OnPropertyChanged("Icon");
                }
            }
        }

        public bool HasBackup
        {
            get { return _hasBackup; }
            set
            {
                if (_hasBackup != value)
                {
                    _hasBackup = value;
                    OnPropertyChanged("HasBackup");
                }
            }
        }

        public List<PwaShortcut> Shortcuts { get; set; }

        public PwaApp()
        {
            Shortcuts = new List<PwaShortcut>();
        }

        public string BrowserBadgeText
        {
            get { return string.IsNullOrEmpty(BrowserChannel) ? Browser.ToString() : BrowserChannel; }
        }

        public string SubtitleText
        {
            get
            {
                string prof = string.IsNullOrEmpty(ProfileDisplayName) || ProfileDisplayName == ProfileDirName
                    ? ProfileDirName
                    : ProfileDisplayName;
                int count = Shortcuts != null ? Shortcuts.Count : 0;
                if (IsMsixPwa)
                {
                    return count > 0
                        ? prof + " · MSIX + " + count + " 快捷方式"
                        : prof + " · MSIX 应用";
                }
                if (count > 0)
                    return prof + " · " + count + " 个快捷方式";
                return prof + " · 仅本地注册项";
            }
        }

        public string PreferredOpenDirectory
        {
            get
            {
                if (IsMsixPwa && !string.IsNullOrEmpty(MsixInstallLocation) && Directory.Exists(MsixInstallLocation))
                    return MsixInstallLocation;
                if (!string.IsNullOrEmpty(CrxDirectory) && Directory.Exists(CrxDirectory))
                    return CrxDirectory;
                if (!string.IsNullOrEmpty(ManifestResourcesAppDir) && Directory.Exists(ManifestResourcesAppDir))
                    return ManifestResourcesAppDir;
                return null;
            }
        }

        public void NotifyMetadataChanged()
        {
            OnPropertyChanged("SubtitleText");
            OnPropertyChanged("Shortcuts");
            OnPropertyChanged("MsixVersion");
            OnPropertyChanged("MsixInstallLocation");
            OnPropertyChanged("PreferredOpenDirectory");
        }

        public event PropertyChangedEventHandler PropertyChanged;
        protected void OnPropertyChanged(string propName)
        {
            var handler = PropertyChanged;
            if (handler != null)
                handler(this, new PropertyChangedEventArgs(propName));
        }
    }
}
