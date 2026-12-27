# PWA 管理器 (Edge & Chrome)

轻量、零第三方依赖的 Windows 小工具，用于统一列出 Microsoft Edge 与 Google Chrome 安装的所有 PWA 网页应用，并支持修改应用名称和图标。

## 界面预览

![PWA 管理器界面截图](docs/screenshot.png)

## 特性

- **极简零依赖**：基于 Windows 内置 .NET Framework 4.x + WPF，无需安装额外运行库、Windows SDK 或第三方包，单文件可执行程序仅 ~144 KB。
- **全面扫描（同时支持新版 Edge MSIX 与传统快捷方式模式）**：
  - **Edge MSIX 托管应用**：自动扫描 Windows `AppModel\Repository\Packages` 中由 Edge 注册的 MSIX PWA（`HostId="PWA"`），解析显示名称、图标、所属配置文件与来源网址。
  - **Chrome / Edge 传统快捷方式 PWA**：自动扫描 Edge / Chrome（含 Stable / Beta / Dev / Canary 及多配置文件），整合开始菜单、桌面（含 OneDrive 重定向桌面）、任务栏固定、`ImplicitAppShortcuts`、`Web Applications\_crx_*` 目录及注册表卸载项。
- **完整同步修改**：
  - **Edge MSIX 应用**：内置纯 C# 无依赖 MSIX 打包器（自动生成 `AppxBlockMap.xml` 与 `[Content_Types].xml`），原地更新无签名 MSIX 包的显示名称与全套多尺寸 PNG 图标，无需管理员权限，并同步更新 `Manifest Resources` 窗口图标。
  - **传统快捷方式应用**：自动重命名所有关联 `.lnk` 快捷方式（使用 COM `IShellLinkW` + `IPersistFile` 原地修改，保留任务栏分组所需的 `AppUserModelID`），生成 `16–256px` 多分辨率 32 位 `.ico`，并同步更新窗口图标及系统应用列表。
- **一键恢复默认**：首次修改时自动备份原始名称与图标，随时可点击“恢复默认”无损还原。
- **简洁现代界面**：支持浅色 / 深色主题自动跟随系统及手动切换、实时搜索、按浏览器筛选、点击关联快捷方式直接在资源管理器定位。

## 使用与编译

- **直接运行**：前往 [Releases](https://github.com/damaike/PWA-Renamer/releases) 页面下载最新版本的 `PWA-Rename.exe`，双击运行即可。
- **重新编译**（使用 Windows 自带 `csc.exe`，无需安装 Visual Studio 或 .NET SDK）：
  ```powershell
  powershell -ExecutionPolicy Bypass -File .\build.ps1
  ```
