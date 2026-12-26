using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PwaRename
{
    public class MainWindow : Window
    {
        private readonly PwaService _service;
        private List<PwaApp> _allApps = new List<PwaApp>();
        private readonly ObservableCollection<PwaApp> _filteredApps = new ObservableCollection<PwaApp>();

        private PwaApp _selectedApp;
        private BitmapSource _pendingIconBitmap;
        private string _pendingIconSourcePath;
        private bool _isDark;
        private string _browserFilter = "ALL"; // ALL, EDGE, CHROME
        private bool _isLoadingSelection;

        // UI Controls
        private TextBox _searchBox;
        private TextBlock _searchPlaceholder;
        private RadioButton _filterAll;
        private RadioButton _filterEdge;
        private RadioButton _filterChrome;
        private ListBox _appListBox;
        private TextBlock _listEmptyText;
        private Button _themeBtn;

        private Grid _editorPanel;
        private StackPanel _emptyStatePanel;
        private Border _iconDropBorder;
        private Image _editorIconImage;
        private Border _iconHintBorder;
        private TextBlock _editorTitleText;
        private Border _editorBrowserBadge;
        private TextBlock _editorBrowserBadgeText;
        private TextBlock _editorProfileText;
        private TextBox _nameInput;
        private TextBlock _nameHint;
        private Button _saveBtn;
        private Button _restoreBtn;
        private Button _discardBtn;
        private Button _exportIconBtn;
        private Button _openFolderBtn;
        private StackPanel _locationsStack;
        private TextBlock _appIdText;
        private bool _isBusy;

        private Border _toastBanner;
        private TextBlock _toastText;
        private DispatcherTimer _toastTimer;

        public MainWindow(PwaService service)
        {
            _service = service ?? new PwaService();

            Title = "PWA 管理器 — Edge & Chrome";
            Width = 900;
            Height = 640;
            MinWidth = 760;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable, Segoe UI, Microsoft YaHei UI");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

            // Load styles & theme
            Resources.MergedDictionaries.Add(ThemeManager.BuildControlStyles());
            _isDark = ThemeManager.IsSystemDarkTheme();
            ThemeManager.ApplyTheme(Resources, _isDark);
            SetResourceReference(BackgroundProperty, "CanvasBg");
            SetResourceReference(ForegroundProperty, "TextPrimary");

            BuildLayout();
            SetWindowAppIcon();

            SourceInitialized += (s, e) =>
            {
                var hwnd = new WindowInteropHelper(this).Handle;
                ShellLinkHelper.ApplyWindowTheme(hwnd, _isDark);
            };

            Loaded += async (s, e) => await ReloadAppsAsync(null);
        }

        private void SetWindowAppIcon()
        {
            try
            {
                // Draw a crisp minimal vector-style app icon for the window & taskbar
                var visual = new DrawingVisual();
                using (var dc = visual.RenderOpen())
                {
                    var bg = new LinearGradientBrush(
                        Color.FromRgb(37, 99, 235),
                        Color.FromRgb(14, 165, 233), 45);
                    dc.DrawRoundedRectangle(bg, null, new Rect(4, 4, 56, 56), 14, 14);

                    var whitePen = new Pen(Brushes.White, 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    // Minimal 2x2 app grid motif
                    dc.DrawRoundedRectangle(Brushes.White, null, new Rect(16, 16, 13, 13), 3.5, 3.5);
                    dc.DrawRoundedRectangle(Brushes.White, null, new Rect(35, 16, 13, 13), 3.5, 3.5);
                    dc.DrawRoundedRectangle(Brushes.White, null, new Rect(16, 35, 13, 13), 3.5, 3.5);
                    dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)), null, new Rect(35, 35, 13, 13), 3.5, 3.5);
                }
                var rtb = new RenderTargetBitmap(64, 64, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(visual);
                rtb.Freeze();
                Icon = rtb;
            }
            catch { }
        }

        private void BuildLayout()
        {
            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // ===== TOP HEADER BAR =====
            var headerBorder = new Border
            {
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 0, 16, 0)
            };
            headerBorder.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            headerBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var logoDot = new Border
            {
                Width = 26,
                Height = 26,
                CornerRadius = new CornerRadius(7),
                Margin = new Thickness(0, 0, 10, 0),
                Background = new LinearGradientBrush(Color.FromRgb(37, 99, 235), Color.FromRgb(14, 165, 233), 45),
                Child = new TextBlock
                {
                    Text = "P",
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 13.5,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            titleStack.Children.Add(logoDot);

            var titleTexts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleTexts.Children.Add(new TextBlock
            {
                Text = "PWA 管理器",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold
            });
            var subtitle = new TextBlock
            {
                Text = "Edge & Chrome 网页应用重命名与图标自定义",
                FontSize = 11.5,
                Margin = new Thickness(0, 1, 0, 0)
            };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            titleTexts.Children.Add(subtitle);
            titleStack.Children.Add(titleTexts);

            var actionsStack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

            var refreshBtn = new Button
            {
                Content = "↻ 刷新列表",
                Style = (Style)Resources["GhostButton"],
                ToolTip = "重新扫描 Edge 与 Chrome 的 PWA 应用"
            };
            refreshBtn.Click += async (s, e) =>
            {
                string keepKey = _selectedApp != null ? _selectedApp.Key : null;
                await ReloadAppsAsync(keepKey);
                ShowToast("已重新扫描所有 PWA 应用。", false);
            };
            actionsStack.Children.Add(refreshBtn);

            var cacheBtn = new Button
            {
                Content = "✦ 刷新系统图标",
                Style = (Style)Resources["GhostButton"],
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = "通知 Windows 刷新桌面与开始菜单图标缓存"
            };
            cacheBtn.Click += (s, e) =>
            {
                ShellLinkHelper.NotifyShellAssocChanged();
                PwaService.TriggerExplorerIconRefresh();
                ShowToast("已发送系统图标刷新通知。", false);
            };
            actionsStack.Children.Add(cacheBtn);

            _themeBtn = new Button
            {
                Content = _isDark ? "☀ 浅色" : "☾ 深色",
                Style = (Style)Resources["GhostButton"],
                Margin = new Thickness(4, 0, 0, 0),
                ToolTip = "切换浅色 / 深色界面主题"
            };
            _themeBtn.Click += (s, e) => ToggleTheme();
            actionsStack.Children.Add(_themeBtn);

            Grid.SetColumn(titleStack, 0);
            Grid.SetColumn(actionsStack, 1);
            headerGrid.Children.Add(titleStack);
            headerGrid.Children.Add(actionsStack);
            headerBorder.Child = headerGrid;

            Grid.SetRow(headerBorder, 0);
            root.Children.Add(headerBorder);

            // ===== MAIN CONTENT (LEFT LIST + RIGHT DETAIL) =====
            var bodyGrid = new Grid();
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(325) });
            bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // --- Left Sidebar ---
            var sidebarBorder = new Border
            {
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(14, 14, 14, 10)
            };
            sidebarBorder.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            sidebarBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

            var sidebarGrid = new Grid();
            sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            sidebarGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Search box with placeholder
            var searchHost = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            _searchBox = new TextBox
            {
                Style = (Style)Resources["ModernTextBox"],
                Padding = new Thickness(10, 7, 10, 7),
                FontSize = 13
            };
            _searchBox.TextChanged += (s, e) =>
            {
                _searchPlaceholder.Visibility = string.IsNullOrEmpty(_searchBox.Text) ? Visibility.Visible : Visibility.Collapsed;
                ApplyFilter();
            };

            _searchPlaceholder = new TextBlock
            {
                Text = "搜索应用名称、配置文件或 ID...",
                FontSize = 12.5,
                IsHitTestVisible = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _searchPlaceholder.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            searchHost.Children.Add(_searchBox);
            searchHost.Children.Add(_searchPlaceholder);
            Grid.SetRow(searchHost, 0);
            sidebarGrid.Children.Add(searchHost);

            // Filter pills
            var filterPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 10)
            };
            _filterAll = new RadioButton { Content = "全部", IsChecked = true, Style = (Style)Resources["FilterPill"], GroupName = "BrowserFilter" };
            _filterEdge = new RadioButton { Content = "Edge", Style = (Style)Resources["FilterPill"], GroupName = "BrowserFilter", Margin = new Thickness(4, 0, 0, 0) };
            _filterChrome = new RadioButton { Content = "Chrome", Style = (Style)Resources["FilterPill"], GroupName = "BrowserFilter", Margin = new Thickness(4, 0, 0, 0) };

            _filterAll.Checked += (s, e) => { _browserFilter = "ALL"; ApplyFilter(); };
            _filterEdge.Checked += (s, e) => { _browserFilter = "EDGE"; ApplyFilter(); };
            _filterChrome.Checked += (s, e) => { _browserFilter = "CHROME"; ApplyFilter(); };

            filterPanel.Children.Add(_filterAll);
            filterPanel.Children.Add(_filterEdge);
            filterPanel.Children.Add(_filterChrome);
            Grid.SetRow(filterPanel, 1);
            sidebarGrid.Children.Add(filterPanel);

            // App list
            var listHost = new Grid();
            _appListBox = new ListBox
            {
                ItemsSource = _filteredApps,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                ItemContainerStyle = (Style)Resources["AppListItemStyle"],
                ItemTemplate = BuildAppItemTemplate(),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(_appListBox, ScrollBarVisibility.Disabled);
            _appListBox.SelectionChanged += (s, e) => OnAppSelectionChanged();

            _listEmptyText = new TextBlock
            {
                Text = "未找到匹配的 PWA 应用",
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _listEmptyText.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            listHost.Children.Add(_appListBox);
            listHost.Children.Add(_listEmptyText);
            Grid.SetRow(listHost, 2);
            sidebarGrid.Children.Add(listHost);

            sidebarBorder.Child = sidebarGrid;
            Grid.SetColumn(sidebarBorder, 0);
            bodyGrid.Children.Add(sidebarBorder);

            // --- Right Detail Pane ---
            var rightHost = new Grid { Margin = new Thickness(24, 20, 24, 20) };

            // Empty state
            _emptyStatePanel = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            var emptyCircle = new Border
            {
                Width = 64,
                Height = 64,
                CornerRadius = new CornerRadius(18),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 14),
                Child = new TextBlock
                {
                    Text = "❖",
                    FontSize = 26,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            emptyCircle.SetResourceReference(Border.BackgroundProperty, "SurfaceBg");
            emptyCircle.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            emptyCircle.BorderThickness = new Thickness(1);
            ((TextBlock)emptyCircle.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            var emptyTitle = new TextBlock
            {
                Text = "选择一个 PWA 应用进行编辑",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            var emptyDesc = new TextBlock
            {
                Text = "支持自定义名称、拖拽或选择任意 PNG / JPG / ICO / WEBP 图片作为图标",
                FontSize = 12.5,
                Margin = new Thickness(0, 6, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptyDesc.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            _emptyStatePanel.Children.Add(emptyCircle);
            _emptyStatePanel.Children.Add(emptyTitle);
            _emptyStatePanel.Children.Add(emptyDesc);
            rightHost.Children.Add(_emptyStatePanel);

            // Editor panel
            _editorPanel = new Grid { Visibility = Visibility.Collapsed, MaxWidth = 560 };
            _editorPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _editorPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var editorScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };

            var editorStack = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };

            // Card 1: Icon + Basic Edit Card
            var mainCard = CreateCard();
            var cardStack = new StackPanel();

            // Hero row: Drag-and-drop icon + Title + Change Icon button
            var heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _iconDropBorder = new Border
            {
                Width = 92,
                Height = 92,
                CornerRadius = new CornerRadius(18),
                BorderThickness = new Thickness(1.5),
                AllowDrop = true,
                Cursor = Cursors.Hand,
                ToolTip = "点击选择新图标，或直接将图片拖放到此处"
            };
            _iconDropBorder.SetResourceReference(Border.BackgroundProperty, "InputBg");
            _iconDropBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");

            var iconOverlayGrid = new Grid();
            _editorIconImage = new Image
            {
                Width = 64,
                Height = 64,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(_editorIconImage, BitmapScalingMode.HighQuality);

            var iconHintBadge = new TextBlock
            {
                Text = "新图标",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
                Padding = new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _iconHintBorder = new Border
            {
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 5, 5, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Visibility = Visibility.Collapsed,
                Child = iconHintBadge
            };
            _iconHintBorder.SetResourceReference(Border.BackgroundProperty, "AccentBrush");

            iconOverlayGrid.Children.Add(_editorIconImage);
            iconOverlayGrid.Children.Add(_iconHintBorder);
            _iconDropBorder.Child = iconOverlayGrid;

            _iconDropBorder.MouseLeftButtonUp += (s, e) => PickNewIconFile();
            _iconDropBorder.DragEnter += IconDrop_DragEnter;
            _iconDropBorder.DragLeave += (s, e) => _iconDropBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            _iconDropBorder.Drop += IconDrop_Drop;

            var iconCtxMenu = new ContextMenu();
            var ctxChange = new MenuItem { Header = "更换图标…" };
            ctxChange.Click += (s, e) => PickNewIconFile();
            var ctxSave = new MenuItem { Header = "保存当前图标…" };
            ctxSave.Click += (s, e) => ExportCurrentIcon();
            iconCtxMenu.Items.Add(ctxChange);
            iconCtxMenu.Items.Add(ctxSave);
            _iconDropBorder.ContextMenu = iconCtxMenu;

            var heroRight = new StackPanel
            {
                Margin = new Thickness(18, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };

            _editorTitleText = new TextBlock
            {
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            var metaRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 12) };
            _editorBrowserBadge = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 8, 0)
            };
            _editorBrowserBadgeText = new TextBlock { FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            _editorBrowserBadge.Child = _editorBrowserBadgeText;

            _editorProfileText = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            };
            _editorProfileText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            metaRow.Children.Add(_editorBrowserBadge);
            metaRow.Children.Add(_editorProfileText);

            var iconBtnRow = new WrapPanel { Orientation = Orientation.Horizontal };
            var pickIconBtn = new Button
            {
                Content = "更换图标…",
                Style = (Style)Resources["SecondaryButton"],
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 6, 4)
            };
            pickIconBtn.Click += (s, e) => PickNewIconFile();

            _exportIconBtn = new Button
            {
                Content = "保存图标…",
                Style = (Style)Resources["SecondaryButton"],
                Padding = new Thickness(12, 5, 12, 5),
                FontSize = 12.5,
                Margin = new Thickness(0, 0, 4, 4),
                ToolTip = "将当前图标导出保存为 PNG 或 ICO 文件"
            };
            _exportIconBtn.Click += (s, e) => ExportCurrentIcon();

            _openFolderBtn = new Button
            {
                Content = "打开应用目录",
                Style = (Style)Resources["GhostButton"],
                Margin = new Thickness(0, 0, 0, 4),
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 12.5
            };
            _openFolderBtn.Click += (s, e) => OpenAppFolder();

            iconBtnRow.Children.Add(pickIconBtn);
            iconBtnRow.Children.Add(_exportIconBtn);
            iconBtnRow.Children.Add(_openFolderBtn);

            heroRight.Children.Add(_editorTitleText);
            heroRight.Children.Add(metaRow);
            heroRight.Children.Add(iconBtnRow);

            Grid.SetColumn(_iconDropBorder, 0);
            Grid.SetColumn(heroRight, 1);
            heroGrid.Children.Add(_iconDropBorder);
            heroGrid.Children.Add(heroRight);
            cardStack.Children.Add(heroGrid);

            // Name input section
            var nameLabel = new TextBlock
            {
                Text = "应用名称",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            cardStack.Children.Add(nameLabel);

            _nameInput = new TextBox
            {
                Style = (Style)Resources["ModernTextBox"]
            };
            _nameInput.TextChanged += (s, e) => UpdateEditorButtonsState();
            _nameInput.KeyDown += async (s, e) =>
            {
                if (e.Key == Key.Enter && _saveBtn.IsEnabled && !_isBusy)
                {
                    e.Handled = true;
                    await SaveCurrentChangesAsync();
                }
            };
            cardStack.Children.Add(_nameInput);

            _nameHint = new TextBlock
            {
                Text = "提示：支持直接拖入 PNG / JPG / ICO / WEBP / EXE 图片到左侧图标框；保存后自动同步更新快捷方式、窗口图标及系统应用列表。",
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 16)
            };
            _nameHint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            cardStack.Children.Add(_nameHint);

            // Action Buttons Row
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            _saveBtn = new Button
            {
                Content = "保存修改",
                Style = (Style)Resources["PrimaryButton"],
                IsEnabled = false
            };
            _saveBtn.Click += async (s, e) => await SaveCurrentChangesAsync();

            _discardBtn = new Button
            {
                Content = "取消更改",
                Style = (Style)Resources["SecondaryButton"],
                Margin = new Thickness(8, 0, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _discardBtn.Click += (s, e) => ResetUnsavedEdits();

            _restoreBtn = new Button
            {
                Content = "恢复默认",
                Style = (Style)Resources["SecondaryButton"],
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = "恢复首次修改前的原始名称与默认图标"
            };
            _restoreBtn.Click += async (s, e) => await RestoreCurrentAppAsync();

            btnRow.Children.Add(_saveBtn);
            btnRow.Children.Add(_discardBtn);
            btnRow.Children.Add(_restoreBtn);
            cardStack.Children.Add(btnRow);

            mainCard.Child = cardStack;
            editorStack.Children.Add(mainCard);

            // Card 2: Linked Locations & Technical Info
            var infoCard = CreateCard();
            infoCard.Margin = new Thickness(0, 14, 0, 0);
            var infoStack = new StackPanel();

            var locHeader = new TextBlock
            {
                Text = "关联位置",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 10)
            };
            infoStack.Children.Add(locHeader);

            _locationsStack = new StackPanel();
            infoStack.Children.Add(_locationsStack);

            var divider = new Border
            {
                Height = 1,
                Margin = new Thickness(0, 12, 0, 10)
            };
            divider.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
            infoStack.Children.Add(divider);

            var idRow = new Grid();
            idRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            idRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var idLabel = new TextBlock { Text = "App ID：", FontSize = 11.5 };
            idLabel.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            _appIdText = new TextBlock
            {
                FontSize = 11.5,
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _appIdText.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            Grid.SetColumn(idLabel, 0);
            Grid.SetColumn(_appIdText, 1);
            idRow.Children.Add(idLabel);
            idRow.Children.Add(_appIdText);
            infoStack.Children.Add(idRow);

            infoCard.Child = infoStack;
            editorStack.Children.Add(infoCard);

            editorScroll.Content = editorStack;
            Grid.SetRow(editorScroll, 0);
            _editorPanel.Children.Add(editorScroll);

            // Inline Toast Notification Banner
            _toastBanner = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(0, 12, 0, 0),
                Visibility = Visibility.Collapsed
            };
            _toastText = new TextBlock
            {
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap
            };
            _toastBanner.Child = _toastText;
            Grid.SetRow(_toastBanner, 1);
            _editorPanel.Children.Add(_toastBanner);

            rightHost.Children.Add(_editorPanel);
            Grid.SetColumn(rightHost, 1);
            bodyGrid.Children.Add(rightHost);

            Grid.SetRow(bodyGrid, 1);
            root.Children.Add(bodyGrid);

            Content = root;

            _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _toastTimer.Tick += (s, e) =>
            {
                _toastTimer.Stop();
                _toastBanner.Visibility = Visibility.Collapsed;
            };
        }

        private Border CreateCard()
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(18)
            };
            card.SetResourceReference(Border.BackgroundProperty, "CardBg");
            card.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            return card;
        }

        private DataTemplate BuildAppItemTemplate()
        {
            const string xaml = @"
<DataTemplate xmlns=""http://schemas.microsoft.com/winfx/2006/xaml/presentation""
              xmlns:x=""http://schemas.microsoft.com/winfx/2006/xaml"">
    <Grid>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width=""Auto""/>
            <ColumnDefinition Width=""*""/>
            <ColumnDefinition Width=""Auto""/>
        </Grid.ColumnDefinitions>

        <Border Grid.Column=""0"" Width=""38"" Height=""38"" CornerRadius=""9""
                Background=""{DynamicResource InputBg}"" Margin=""0,0,11,0"">
            <Image Source=""{Binding Icon}"" Width=""28"" Height=""28"" Stretch=""Uniform""
                   RenderOptions.BitmapScalingMode=""HighQuality""/>
        </Border>

        <StackPanel Grid.Column=""1"" VerticalAlignment=""Center"" Margin=""0,0,6,0"">
            <TextBlock Text=""{Binding Name}"" FontSize=""13.5"" FontWeight=""SemiBold""
                       Foreground=""{DynamicResource TextPrimary}""
                       TextTrimming=""CharacterEllipsis""/>
            <TextBlock Text=""{Binding SubtitleText}"" FontSize=""11.5"" Margin=""0,2,0,0""
                       Foreground=""{DynamicResource TextSecondary}""
                       TextTrimming=""CharacterEllipsis""/>
        </StackPanel>

        <Border Grid.Column=""2"" CornerRadius=""5"" Padding=""6,2"" VerticalAlignment=""Center"">
            <Border.Style>
                <Style TargetType=""Border"">
                    <Setter Property=""Background"" Value=""{DynamicResource EdgeBadgeBg}""/>
                    <Style.Triggers>
                        <DataTrigger Binding=""{Binding Browser}"" Value=""Chrome"">
                            <Setter Property=""Background"" Value=""{DynamicResource ChromeBadgeBg}""/>
                        </DataTrigger>
                    </Style.Triggers>
                </Style>
            </Border.Style>
            <TextBlock Text=""{Binding BrowserBadgeText}"" FontSize=""10.5"" FontWeight=""SemiBold"">
                <TextBlock.Style>
                    <Style TargetType=""TextBlock"">
                        <Setter Property=""Foreground"" Value=""{DynamicResource EdgeBadgeFg}""/>
                        <Style.Triggers>
                            <DataTrigger Binding=""{Binding Browser}"" Value=""Chrome"">
                                <Setter Property=""Foreground"" Value=""{DynamicResource ChromeBadgeFg}""/>
                            </DataTrigger>
                        </Style.Triggers>
                    </Style>
                </TextBlock.Style>
            </TextBlock>
        </Border>
    </Grid>
</DataTemplate>";

            return (DataTemplate)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private async Task ReloadAppsAsync(string selectKey)
        {
            var discovered = await RunOnStaThreadAsync(() => _service.DiscoverAllApps());
            _allApps = discovered;

            int edgeCount = _allApps.Count(a => a.Browser == BrowserKind.Edge);
            int chromeCount = _allApps.Count(a => a.Browser == BrowserKind.Chrome);
            _filterAll.Content = "全部 (" + _allApps.Count + ")";
            _filterEdge.Content = "Edge (" + edgeCount + ")";
            _filterChrome.Content = "Chrome (" + chromeCount + ")";

            ApplyFilter(selectKey);
        }

        private void ApplyFilter(string preferSelectKey = null)
        {
            string query = (_searchBox.Text ?? "").Trim();
            string keepKey = preferSelectKey ?? (_selectedApp != null ? _selectedApp.Key : null);

            _filteredApps.Clear();
            foreach (var app in _allApps)
            {
                if (_browserFilter == "EDGE" && app.Browser != BrowserKind.Edge) continue;
                if (_browserFilter == "CHROME" && app.Browser != BrowserKind.Chrome) continue;

                if (!string.IsNullOrEmpty(query))
                {
                    bool match =
                        (app.Name != null && app.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.ProfileDisplayName != null && app.ProfileDisplayName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.ProfileDirName != null && app.ProfileDirName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.AppId != null && app.AppId.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.StartUrl != null && app.StartUrl.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.MsixIdentityName != null && app.MsixIdentityName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) ||
                        (app.BrowserChannel != null && app.BrowserChannel.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);

                    if (!match) continue;
                }

                _filteredApps.Add(app);
            }

            _listEmptyText.Visibility = _filteredApps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (!string.IsNullOrEmpty(keepKey))
            {
                var found = _filteredApps.FirstOrDefault(a => a.Key == keepKey);
                if (found != null)
                {
                    _appListBox.SelectedItem = found;
                    return;
                }
            }

            if (_filteredApps.Count > 0 && _appListBox.SelectedItem == null)
            {
                _appListBox.SelectedIndex = 0;
            }
            else if (_filteredApps.Count == 0)
            {
                _appListBox.SelectedItem = null;
                OnAppSelectionChanged();
            }
        }

        private void OnAppSelectionChanged()
        {
            _selectedApp = _appListBox.SelectedItem as PwaApp;
            _pendingIconBitmap = null;
            _pendingIconSourcePath = null;

            if (_selectedApp == null)
            {
                _editorPanel.Visibility = Visibility.Collapsed;
                _emptyStatePanel.Visibility = Visibility.Visible;
                return;
            }

            _isLoadingSelection = true;
            try
            {
                _emptyStatePanel.Visibility = Visibility.Collapsed;
                _editorPanel.Visibility = Visibility.Visible;

                _editorIconImage.Source = _selectedApp.Icon;
                _iconHintBorder.Visibility = Visibility.Collapsed;
                _editorTitleText.Text = _selectedApp.Name;

                _editorBrowserBadgeText.Text = _selectedApp.BrowserBadgeText;
                if (_selectedApp.Browser == BrowserKind.Chrome)
                {
                    _editorBrowserBadge.SetResourceReference(Border.BackgroundProperty, "ChromeBadgeBg");
                    _editorBrowserBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "ChromeBadgeFg");
                }
                else
                {
                    _editorBrowserBadge.SetResourceReference(Border.BackgroundProperty, "EdgeBadgeBg");
                    _editorBrowserBadgeText.SetResourceReference(TextBlock.ForegroundProperty, "EdgeBadgeFg");
                }

                string profText = string.IsNullOrEmpty(_selectedApp.ProfileDisplayName) || _selectedApp.ProfileDisplayName == _selectedApp.ProfileDirName
                    ? "配置文件：" + _selectedApp.ProfileDirName
                    : "配置文件：" + _selectedApp.ProfileDisplayName + " (" + _selectedApp.ProfileDirName + ")";
                _editorProfileText.Text = profText;

                _nameInput.Text = _selectedApp.Name;
                _nameHint.Text = _selectedApp.IsMsixPwa
                    ? "提示：此为 Edge MSIX 应用，支持直接拖入 PNG / JPG / ICO / WEBP 图片到左侧图标框；保存后将原地更新系统应用包（首次修改自动备份，可随时恢复默认）。"
                    : "提示：支持直接拖入 PNG / JPG / ICO / WEBP / EXE 图片到左侧图标框；保存后自动同步更新快捷方式、窗口图标及系统应用列表。";
                _appIdText.Text = _selectedApp.AppId;
                _openFolderBtn.IsEnabled = !string.IsNullOrEmpty(_selectedApp.PreferredOpenDirectory);

                RebuildLocationsList(_selectedApp);
            }
            finally
            {
                _isLoadingSelection = false;
            }

            UpdateEditorButtonsState();
        }

        private void RebuildLocationsList(PwaApp app)
        {
            _locationsStack.Children.Clear();

            if (app.IsMsixPwa)
            {
                string pkgLabel = (app.MsixIdentityName ?? app.MsixPackageFullName) +
                    (string.IsNullOrEmpty(app.MsixVersion) ? "" : " (v" + app.MsixVersion + ")");
                AddClickableLocationRow("MSIX 应用包", pkgLabel, app.MsixInstallLocation, true);

                if (!string.IsNullOrEmpty(app.StartUrl))
                {
                    AddStaticLocationRow("来源网址", app.StartUrl);
                }
            }

            if (app.Shortcuts != null && app.Shortcuts.Count > 0)
            {
                foreach (var sc in app.Shortcuts)
                {
                    AddClickableLocationRow(sc.LocationLabel, sc.FileName, sc.FilePath, false);
                }
            }

            if (!string.IsNullOrEmpty(app.UninstallRegistrySubKey))
            {
                AddStaticLocationRow("系统应用列表", "Windows 设置 → 已安装的应用");
            }

            if (_locationsStack.Children.Count == 0)
            {
                var none = new TextBlock
                {
                    Text = "仅检测到浏览器本地 Web Applications 目录（暂无快捷方式）",
                    FontSize = 12
                };
                none.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
                _locationsStack.Children.Add(none);
            }
        }

        private void AddClickableLocationRow(string label, string value, string targetPath, bool openAsFolder)
        {
            var rowBtn = new Button
            {
                Style = (Style)Resources["GhostButton"],
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(-8, 1, -8, 1),
                ToolTip = "在资源管理器中打开：" + targetPath
            };

            var rowGrid = new Grid();
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var tag = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.Medium };
            tag.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var file = new TextBlock { Text = value, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            file.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            var arrow = new TextBlock { Text = "↗", FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
            arrow.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

            Grid.SetColumn(tag, 0);
            Grid.SetColumn(file, 1);
            Grid.SetColumn(arrow, 2);
            rowGrid.Children.Add(tag);
            rowGrid.Children.Add(file);
            rowGrid.Children.Add(arrow);

            rowBtn.Content = rowGrid;
            rowBtn.Click += (s, e) =>
            {
                if (openAsFolder) OpenFolderPath(targetPath);
                else RevealInExplorer(targetPath);
            };
            _locationsStack.Children.Add(rowBtn);
        }

        private void AddStaticLocationRow(string label, string value)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var tag = new TextBlock { Text = label, FontSize = 12, FontWeight = FontWeights.Medium };
            tag.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

            var detail = new TextBlock { Text = value, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

            Grid.SetColumn(tag, 0);
            Grid.SetColumn(detail, 1);
            row.Children.Add(tag);
            row.Children.Add(detail);
            _locationsStack.Children.Add(row);
        }

        private void UpdateEditorButtonsState()
        {
            if (_isLoadingSelection || _selectedApp == null) return;

            string typedName = (_nameInput.Text ?? "").Trim();
            bool nameChanged = !string.IsNullOrEmpty(typedName) && !string.Equals(typedName, _selectedApp.Name, StringComparison.Ordinal);
            bool iconChanged = _pendingIconBitmap != null;
            bool isDirty = nameChanged || iconChanged;

            _saveBtn.IsEnabled = !_isBusy && isDirty && !string.IsNullOrEmpty(typedName);
            _discardBtn.IsEnabled = !_isBusy;
            _discardBtn.Visibility = isDirty ? Visibility.Visible : Visibility.Collapsed;
            _restoreBtn.IsEnabled = !_isBusy && _selectedApp.HasBackup;
            _restoreBtn.Visibility = _selectedApp.HasBackup ? Visibility.Visible : Visibility.Collapsed;
        }

        private void PickNewIconFile()
        {
            if (_selectedApp == null) return;

            var dlg = new OpenFileDialog
            {
                Title = "选择新图标",
                Filter = "图标与图片文件|*.ico;*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif;*.exe;*.dll|图标文件 (*.ico)|*.ico|图片文件 (*.png;*.jpg;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.webp;*.bmp|所有文件 (*.*)|*.*"
            };

            if (dlg.ShowDialog(this) == true)
            {
                LoadPendingIcon(dlg.FileName);
            }
        }

        private void ExportCurrentIcon()
        {
            if (_selectedApp == null) return;

            var currentBmp = (_pendingIconBitmap ?? (_selectedApp.Icon as BitmapSource));
            string sourcePath = _pendingIconBitmap != null ? _pendingIconSourcePath : _selectedApp.IconPath;

            if (currentBmp == null && (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath)))
            {
                ShowToast("当前应用没有可导出的图标。", true);
                return;
            }

            string defaultName = PwaService.SanitizeFileName(_selectedApp.Name);
            if (string.IsNullOrEmpty(defaultName)) defaultName = "pwa-icon";

            var dlg = new SaveFileDialog
            {
                Title = "保存当前图标",
                FileName = defaultName,
                DefaultExt = ".png",
                Filter = "PNG 图片 (*.png)|*.png|Windows 图标 (*.ico)|*.ico"
            };

            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    IconHelper.ExportIconToFile(currentBmp, sourcePath, dlg.FileName);
                    ShowToast("✓ 已保存图标：" + Path.GetFileName(dlg.FileName), false);
                }
                catch (Exception ex)
                {
                    ShowToast("保存图标失败：" + ex.Message, true);
                }
            }
        }

        private void IconDrop_DragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _iconDropBorder.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void IconDrop_Drop(object sender, DragEventArgs e)
        {
            _iconDropBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Length > 0)
            {
                LoadPendingIcon(files[0]);
            }
        }

        private void LoadPendingIcon(string filePath)
        {
            var bmp = IconHelper.LoadBitmapFromFile(filePath);
            if (bmp == null)
            {
                ShowToast("无法读取所选图标文件，请选择有效的 PNG / JPG / ICO / WEBP / BMP / EXE 文件。", true);
                return;
            }

            _pendingIconBitmap = bmp;
            _pendingIconSourcePath = filePath;
            _editorIconImage.Source = bmp;
            _iconHintBorder.Visibility = Visibility.Visible;
            UpdateEditorButtonsState();
        }

        private void ResetUnsavedEdits()
        {
            if (_selectedApp == null) return;
            _pendingIconBitmap = null;
            _pendingIconSourcePath = null;
            _editorIconImage.Source = _selectedApp.Icon;
            _iconHintBorder.Visibility = Visibility.Collapsed;
            _nameInput.Text = _selectedApp.Name;
            UpdateEditorButtonsState();
        }

        private async Task SaveCurrentChangesAsync()
        {
            if (_selectedApp == null || _isBusy) return;

            var app = _selectedApp;
            string targetName = _nameInput.Text;
            var iconBmp = _pendingIconBitmap;
            string iconPath = _pendingIconSourcePath;

            SetBusyState(true, "正在保存…");
            try
            {
                string msg = await RunOnStaThreadAsync(() => _service.ApplyChanges(app, targetName, iconBmp, iconPath));

                _pendingIconBitmap = null;
                _pendingIconSourcePath = null;
                _iconHintBorder.Visibility = Visibility.Collapsed;
                _editorTitleText.Text = app.Name;
                _editorIconImage.Source = app.Icon;
                _openFolderBtn.IsEnabled = !string.IsNullOrEmpty(app.PreferredOpenDirectory);
                RebuildLocationsList(app);

                ShowToast("✓ " + msg, false);
            }
            catch (Exception ex)
            {
                ShowToast("保存失败：" + ex.Message, true);
            }
            finally
            {
                SetBusyState(false, "保存修改");
            }
        }

        private async Task RestoreCurrentAppAsync()
        {
            if (_selectedApp == null || !_selectedApp.HasBackup || _isBusy) return;

            var app = _selectedApp;
            SetBusyState(true, "正在恢复…");
            try
            {
                string msg = await RunOnStaThreadAsync(() => _service.RestoreOriginal(app));

                _pendingIconBitmap = null;
                _pendingIconSourcePath = null;
                _iconHintBorder.Visibility = Visibility.Collapsed;
                _editorTitleText.Text = app.Name;
                _editorIconImage.Source = app.Icon;
                _nameInput.Text = app.Name;
                _openFolderBtn.IsEnabled = !string.IsNullOrEmpty(app.PreferredOpenDirectory);
                RebuildLocationsList(app);

                ShowToast("✓ " + msg, false);
            }
            catch (Exception ex)
            {
                ShowToast("恢复失败：" + ex.Message, true);
            }
            finally
            {
                SetBusyState(false, "保存修改");
            }
        }

        private void SetBusyState(bool busy, string saveButtonText)
        {
            _isBusy = busy;
            _saveBtn.Content = saveButtonText;
            _appListBox.IsEnabled = !busy;
            _nameInput.IsEnabled = !busy;
            _iconDropBorder.IsEnabled = !busy;
            UpdateEditorButtonsState();
        }

        private static Task<T> RunOnStaThreadAsync<T>(Func<T> func)
        {
            var tcs = new TaskCompletionSource<T>();
            var thread = new Thread(() =>
            {
                try { tcs.SetResult(func()); }
                catch (Exception ex) { tcs.SetException(ex); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = true;
            thread.Start();
            return tcs.Task;
        }

        private void OpenAppFolder()
        {
            if (_selectedApp == null) return;
            OpenFolderPath(_selectedApp.PreferredOpenDirectory);
        }

        private void OpenFolderPath(string folderPath)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + folderPath + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        private void RevealInExplorer(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + filePath + "\"") { UseShellExecute = true });
            }
            catch { }
        }

        private void ToggleTheme()
        {
            _isDark = !_isDark;
            ThemeManager.ApplyTheme(Resources, _isDark);
            _themeBtn.Content = _isDark ? "☀ 浅色" : "☾ 深色";

            var hwnd = new WindowInteropHelper(this).Handle;
            ShellLinkHelper.ApplyWindowTheme(hwnd, _isDark);
        }

        private void ShowToast(string message, bool isWarning)
        {
            _toastText.Text = message;
            _toastBanner.SetResourceReference(Border.BackgroundProperty, isWarning ? "WarningBg" : "SuccessBg");
            _toastText.SetResourceReference(TextBlock.ForegroundProperty, isWarning ? "WarningFg" : "SuccessFg");
            _toastBanner.Visibility = Visibility.Visible;

            _toastTimer.Stop();
            _toastTimer.Start();
        }
    }
}
