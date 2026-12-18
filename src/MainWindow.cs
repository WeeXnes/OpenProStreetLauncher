using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Path = System.IO.Path;

namespace OpenProStreetLauncher
{
    public class MainWindow : Window
    {
        const double Pad = 28;

        readonly Steam m_steam = Steam.Find();
        string m_gameDir = Program.InitialGameDir ?? Game.FindGameDir();
        Build m_latest;
        bool m_latestFailed, m_busy, m_syncingMods, m_updateOffered;
        Task m_activeModSync;

        readonly Button m_navHome, m_navInstall, m_navMods, m_navSettings;
        readonly ContentControl m_page = new ContentControl();
        Control m_homePage, m_installPage, m_modsPage, m_settingsPage;

        // Sidebar context
        TextBlock m_sidebarFolderText, m_sidebarStatusText;
        Border m_sidebarStatusPill;
        SegmentedControl m_sidebarTheme, m_settingsTheme;

        // Dashboard
        TextBlock m_folder, m_status, m_headerVersionText;
        Border m_headerVersionPill;
        Ellipse m_statusDot;
        ProgressBar m_footerProgress;
        ComponentCard m_cardGame, m_cardLoader, m_cardMultiFix, m_cardClient, m_cardControllers, m_cardHdReflections, m_cardTextures, m_cardDxvk, m_cardSteam;
        Button m_play, m_admin, m_steamPlay, m_uninstallGame;
        Border m_footer, m_branchBanner, m_conflictBanner;
        TextBlock m_branchBannerText, m_conflictBannerText;
        Button m_returnToMaster, m_conflictDisableBtn;
        string m_conflictPath;
        bool m_vcRuntimeMissing;
        StackPanel m_homeReady, m_homeEmpty;

        // Disc install (Linux)
        TextBox m_iso, m_patch, m_nocd, m_extExe;
        TextBlock m_nocdNote, m_stepText, m_installNote, m_extExeNote;
        ComboBox m_tool;
        ProgressBar m_progress;
        StackPanel m_stepLog;
        Border m_installLogCard;
        Button m_installButton, m_runExeButton;

        // Mods
        TextBlock m_modsFolder, m_modsNote;
        ProgressBar m_modsProgress;
        CheckBox m_autoSyncMods;
        StackPanel m_serverModsList;
        readonly List<ModCard> m_modCards = new List<ModCard>();

        // Settings shell + categories
        readonly List<Button> m_catButtons = new List<Button>();
        readonly List<Control> m_catPanels = new List<Control>();
        readonly List<bool> m_catNeedsGame = new List<bool>();
        Control m_settingsNoGameBanner;
        Control m_settingsGameContent;
        int m_activeSettingsCat;

        // Settings fields
        SegmentedControl m_serverMode, m_shiftStyle, m_atmosphereLook;
        CheckBox m_useEaNation;
        Control m_customServerPanel;
        TextBox m_address, m_port, m_eaNationPort, m_eaNationHttpPort, m_username, m_password;
        CheckBox m_autoLogin;
        CheckBox m_reshifted, m_shiftMemory, m_shiftCoast, m_shiftQuick, m_shiftSkip, m_shiftIndicator;
        Slider m_shortShift, m_sportShift, m_ecoThrottle, m_sportThrottle, m_quickShiftTime;
        StackPanel m_shiftOptions, m_shiftAdaptiveOptions;
        Control m_quickShiftTimeRow;
        CheckBox m_tank, m_speed, m_borderless, m_vibration, m_console, m_uncap;
        CheckBox m_overlay, m_notifications, m_scoreboard, m_overlayPing, m_overlayChat, m_overlayLobbyCars, m_overlayPaceBar;
        ComboBox m_overlayPosition, m_overlayToggleKey, m_overlayScoreboardKey, m_overlaySettingsKey;
        Slider m_overlayScale;
        StackPanel m_overlayOptions;
        CheckBox m_atmosphere;
        StackPanel m_atmosphereOptions;
        CheckBox m_discordInvites;
        CheckBox m_rightStickOrbit, m_orbitBlockShift, m_orbitInvertX, m_orbitInvertY;
        Slider m_orbitDeadzone, m_orbitSnapTime, m_orbitBackTime;
        StackPanel m_cameraOptions;
        CheckBox m_verbose, m_colour, m_dumpEvents;
        ComboBox m_clientBranch;
        TextBox m_clientBranchCustom;
        TextBlock m_clientBranchNote;
        Dictionary<string, BranchBuild> m_branchBuilds = new Dictionary<string, BranchBuild>(StringComparer.OrdinalIgnoreCase);
        TextBlock m_settingsNote, m_diagnosticsNote;
        TextBlock m_installText;
        Button m_installButton2, m_uninstallButton;

        public MainWindow()
        {
            // The VC++ runtime is installed outside the launcher, so recheck when the user comes back to the window.
            Activated += (_, _) =>
            {
                if (m_vcRuntimeMissing && Game.IsGameDir(m_gameDir) && !Game.VcRuntimeX86Missing(m_gameDir)) RefreshHome();
            };
            Title = "OpenProStreet Launcher";
            Width = 1120;
            Height = 740;
            MinWidth = 840;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenProStreetLauncher/assets/logo.png"))); } catch (Exception) { }
            if (Program.ScreenshotDir == null && !string.IsNullOrEmpty(m_gameDir) && !Game.IsGameDir(m_gameDir))
                m_gameDir = null;

            m_navHome = SideNav("Dashboard", Icons.Home, () => ShowPage(m_homePage));
            m_navMods = SideNav("Mods", Icons.Package, () => ShowPage(m_modsPage));
            m_navInstall = SideNav("Disc Install", Icons.Download, () => ShowPage(m_installPage));
            m_navInstall.IsVisible = !OperatingSystem.IsWindows();
            m_navSettings = SideNav("Settings", Icons.Sliders, () => ShowPage(m_settingsPage));

            m_homePage = BuildHome();
            m_installPage = BuildInstall();
            m_modsPage = BuildMods();
            m_settingsPage = BuildSettings();

            Control sidebar = BuildSidebar();

            // Right workspace: Launch dock at bottom + active page filling remaining space.
            DockPanel stage = new DockPanel { LastChildFill = true };

            m_statusDot = new Ellipse { Width = 6, Height = 6, VerticalAlignment = VerticalAlignment.Center };
            Ui.Bind(m_statusDot, Shape.FillProperty, "TextMutedBrush");
            m_status.VerticalAlignment = VerticalAlignment.Center;
            m_footerProgress = new ProgressBar { Minimum = 0, Maximum = 1, IsIndeterminate = true, Width = 140, IsVisible = false, VerticalAlignment = VerticalAlignment.Center };

            StackPanel statusLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                VerticalAlignment = VerticalAlignment.Center,
            };
            statusLeft.Children.Add(m_statusDot);
            statusLeft.Children.Add(m_status);
            statusLeft.Children.Add(m_footerProgress);

            StackPanel footerButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right };
            if (m_admin != null) footerButtons.Children.Add(m_admin);
            if (OperatingSystem.IsWindows()) footerButtons.Children.Add(m_steamPlay);
            footerButtons.Children.Add(m_play);

            Grid footerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(Pad, 12, Pad, 12) };
            footerGrid.Children.Add(statusLeft);
            Grid.SetColumn(footerButtons, 1);
            footerGrid.Children.Add(footerButtons);

            m_footer = new Border { Child = footerGrid, BorderThickness = new Thickness(0, 1, 0, 0) };
            Ui.Bind(m_footer, Border.BackgroundProperty, "Surface1Brush");
            Ui.Bind(m_footer, Border.BorderBrushProperty, "DividerBrush");
            DockPanel.SetDock(m_footer, Dock.Bottom);
            stage.Children.Add(m_footer);
            stage.Children.Add(m_page);

            Grid shell = new Grid { ColumnDefinitions = new ColumnDefinitions("244,*") };
            shell.Children.Add(sidebar);
            Grid.SetColumn(stage, 1);
            shell.Children.Add(stage);
            Content = shell;

            ShowPage(m_homePage);
            Opened += async (s, e) =>
            {
                if (Program.ScreenshotDir == null && Game.IsGameDir(m_gameDir) && LauncherSettings.GameDir != m_gameDir) LauncherSettings.GameDir = m_gameDir;
                RefreshHome();
                if (Program.ScreenshotDir != null)
                {
                    await SaveScreenshots(Program.ScreenshotDir);
                    Close();
                    return;
                }
                await CheckForUpdate();
                await CheckLauncherUpdate();
                await SyncServerModsAsync(respectToggle: true);
            };
        }

        Control BuildSidebar()
        {
            // Brand header
            Image logo = new Image { Width = 26, Height = 26, VerticalAlignment = VerticalAlignment.Center };
            try { logo.Source = new Bitmap(AssetLoader.Open(new Uri("avares://OpenProStreetLauncher/assets/logo.png"))); } catch (Exception) { }

            Border tag = new Border { Child = Ui.Text("Launcher", "badge"), VerticalAlignment = VerticalAlignment.Center };
            tag.Classes.Add("chip");

            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Margin = new Thickness(6, 4, 0, 18) };
            brandRow.Children.Add(logo);
            TextBlock brandTitle = Ui.Text("OpenProStreet", "card-title");
            brandTitle.VerticalAlignment = VerticalAlignment.Center;
            brandRow.Children.Add(brandTitle);
            brandRow.Children.Add(tag);

            // Navigation groups
            TextBlock playLabel = Ui.Micro("Play");
            playLabel.Margin = new Thickness(12, 0, 0, 4);
            TextBlock cfgLabel = Ui.Micro("Configure");
            cfgLabel.Margin = new Thickness(12, 16, 0, 4);

            StackPanel navStack = new StackPanel { Spacing = 3 };
            navStack.Children.Add(playLabel);
            navStack.Children.Add(m_navHome);
            navStack.Children.Add(m_navMods);
            navStack.Children.Add(m_navInstall);
            navStack.Children.Add(cfgLabel);
            navStack.Children.Add(m_navSettings);

            // Bottom context card: active game folder + theme toggle
            m_sidebarFolderText = Ui.Text("No folder chosen", "row-text");
            m_sidebarFolderText.TextWrapping = TextWrapping.NoWrap;
            m_sidebarFolderText.TextTrimming = TextTrimming.CharacterEllipsis;
            m_sidebarStatusPill = Ui.StatusPill(out m_sidebarStatusText, "Unset", "Surface3Brush", "TextSecondaryBrush");

            Grid ctxTop = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            ctxTop.Children.Add(Ui.Icon(Icons.Folder, 14, "TextSecondaryBrush"));
            TextBlock ctxCaption = Ui.Text("Game folder", "compact-hint");
            ctxCaption.Margin = new Thickness(8, 0, 0, 0);
            ctxCaption.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ctxCaption, 1);
            ctxTop.Children.Add(ctxCaption);
            Grid.SetColumn(m_sidebarStatusPill, 2);
            ctxTop.Children.Add(m_sidebarStatusPill);

            Button changeBtn = Ui.CompactButton("Change folder", false, async () => await ChooseFolder());
            changeBtn.HorizontalAlignment = HorizontalAlignment.Stretch;

            Border contextCard = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Child = Ui.Stack(8, ctxTop, m_sidebarFolderText, changeBtn),
            };
            Ui.Bind(contextCard, Border.BackgroundProperty, "Surface1Brush");
            Ui.Bind(contextCard, Border.BorderBrushProperty, "DividerBrush");

            m_sidebarTheme = new SegmentedControl(new[] { "Dark", "Light", "System" }, ThemeIndex(LauncherSettings.Theme));
            m_sidebarTheme.HorizontalAlignment = HorizontalAlignment.Stretch;
            m_sidebarTheme.SelectionChanged += idx => SetLauncherTheme(IndexTheme(idx));

            StackPanel bottom = Ui.Stack(10,
                contextCard,
                Ui.Stack(5, Ui.Micro("Theme"), m_sidebarTheme));

            DockPanel sideDock = new DockPanel { LastChildFill = true, Margin = new Thickness(16) };
            DockPanel.SetDock(brandRow, Dock.Top);
            sideDock.Children.Add(brandRow);
            DockPanel.SetDock(bottom, Dock.Bottom);
            sideDock.Children.Add(bottom);
            sideDock.Children.Add(navStack);

            Border side = new Border { Child = sideDock, BorderThickness = new Thickness(0, 0, 1, 0) };
            Ui.Bind(side, Border.BackgroundProperty, "BackgroundBrush");
            Ui.Bind(side, Border.BorderBrushProperty, "DividerBrush");
            return side;
        }

        static int ThemeIndex(string theme) =>
            string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase) ? 1
            : string.Equals(theme, "System", StringComparison.OrdinalIgnoreCase) ? 2
            : 0;

        static string IndexTheme(int index) => index == 1 ? "Light" : index == 2 ? "System" : "Dark";

        void SetLauncherTheme(string theme)
        {
            LauncherSettings.Theme = theme;
            App.ApplyTheme(theme);
            int idx = ThemeIndex(theme);
            if (m_sidebarTheme != null) m_sidebarTheme.SelectedIndex = idx;
            if (m_settingsTheme != null) m_settingsTheme.SelectedIndex = idx;
        }

        static Button SideNav(string text, string iconData, Action click)
        {
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            content.Children.Add(Ui.Icon(iconData, 18, "TextSecondaryBrush"));
            TextBlock label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center };
            content.Children.Add(label);

            Button b = new Button { Content = content };
            b.Classes.Add("sidenav");
            b.Click += (s, e) => click();
            return b;
        }

        void ShowPage(Control page)
        {
            m_page.Content = page;
            m_navHome.Classes.Set("active", page == m_homePage);
            m_navInstall.Classes.Set("active", page == m_installPage);
            m_navMods.Classes.Set("active", page == m_modsPage);
            m_navSettings.Classes.Set("active", page == m_settingsPage);
            if (page == m_homePage) RefreshHome();
            else UpdateFooterVisibility();
            if (page == m_modsPage) RefreshMods();
            if (page == m_settingsPage) LoadSettings();
            if (page == m_installPage) RefreshTools();
        }

        void UpdateFooterVisibility()
        {
            if (m_footer == null) return;
            bool have = Game.IsGameDir(m_gameDir);
            m_footer.IsVisible = have && (m_page.Content == m_homePage || m_busy || m_syncingMods);
            m_footerProgress.IsVisible = m_busy || m_syncingMods;
        }

        void SetFooterProgress(bool visible, double fraction = -1)
        {
            if (m_footerProgress == null) return;
            if (!visible)
            {
                m_footerProgress.IsVisible = false;
                m_footerProgress.IsIndeterminate = true;
                m_footerProgress.Value = 0;
                return;
            }
            m_footerProgress.IsVisible = true;
            if (fraction < 0)
            {
                m_footerProgress.IsIndeterminate = true;
            }
            else
            {
                m_footerProgress.IsIndeterminate = false;
                m_footerProgress.Value = Math.Clamp(fraction, 0.0, 1.0);
            }
        }

        static ScrollViewer ScrollablePage(Control content) => new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        };

        static StackPanel Page() => new StackPanel { Margin = new Thickness(Pad, 22, Pad, Pad), Spacing = 0 };

        // ---- Home / Dashboard ----

        Control BuildHome()
        {
            StackPanel page = Page();

            // Empty onboarding state: card-based choices instead of a plain list.
            if (OperatingSystem.IsWindows())
            {
                m_homeEmpty = Ui.Stack(20,
                    Ui.EmptyStateCard(
                        Icons.Folder,
                        "Select Need for Speed: ProStreet folder",
                        "Pick the folder containing nfs.exe. The launcher verifies your game files, installs OpenProStreet, and keeps updates current.",
                        "Choose game folder",
                        () => _ = ChooseFolder()));
                m_homeEmpty.Margin = new Thickness(0, 40, 0, 0);
            }
            else
            {
                Border headerCard = Ui.EmptyStateCard(
                    Icons.Disc,
                    "Set up Need for Speed: ProStreet",
                    "Runs in Steam via Proton. Install cleanly from your DVD image, or point the launcher to an existing game folder.");

                Border discCard = Ui.SectionCard("Install from disc image", Icons.Download,
                    Ui.Text("Runs the official installer, 1.1 patch and No-CD exe in Proton, then adds ASI Loader, MultiFix, client and Steam shortcut.", "compact"),
                    Spaced(Ui.Button("Start disc setup", true, () => ShowPage(m_installPage)), 6, 0));

                Border existingCard = Ui.SectionCard("Use existing game folder", Icons.Folder,
                    Ui.Text("Already have an unpacked Need for Speed: ProStreet folder? Select nfs.exe and the launcher configures Proton and plugins.", "compact"),
                    Spaced(Ui.Button("Choose folder", false, () => _ = ChooseFolder()), 6, 0));

                Grid choices = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
                choices.Children.Add(discCard);
                Grid.SetColumn(existingCard, 2);
                choices.Children.Add(existingCard);

                m_homeEmpty = Ui.Stack(18, headerCard, choices);
                m_homeEmpty.MaxWidth = 760;
                m_homeEmpty.HorizontalAlignment = HorizontalAlignment.Center;
                m_homeEmpty.Margin = new Thickness(0, 24, 0, 0);
            }
            page.Children.Add(m_homeEmpty);

            // Dashboard ready state
            m_folder = Ui.Text("", "mono");
            m_headerVersionPill = Ui.StatusPill(out m_headerVersionText, "Client", "Surface3Brush", "TextSecondaryBrush");

            StackPanel titleLeft = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
            titleLeft.Children.Add(Ui.Text("Dashboard", "h1"));
            titleLeft.Children.Add(m_headerVersionPill);

            m_uninstallGame = Ui.DangerButton("Uninstall", true, async () => await UninstallGame());
            m_uninstallGame.IsVisible = false;
            Button change = Ui.CompactButton("Change folder", false, async () => await ChooseFolder());
            StackPanel headerActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
            headerActions.Children.Add(m_uninstallGame);
            headerActions.Children.Add(change);

            Grid dashHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            dashHead.Children.Add(titleLeft);
            Grid.SetColumn(headerActions, 1);
            dashHead.Children.Add(headerActions);

            Border folderStrip = Ui.SourceChip(Icons.Folder, "Game folder:", m_folder);

            // Conditional alerts (hidden unless needed)
            m_branchBannerText = Ui.Text("", "compact");
            m_returnToMaster = Ui.CompactButton("Return to master", true, async () => await ReturnToMaster());
            m_branchBanner = Ui.DangerCard("Experimental update branch", m_branchBannerText, m_returnToMaster);
            m_branchBanner.IsVisible = false;

            m_conflictBannerText = Ui.Text("", "compact");
            m_conflictDisableBtn = Ui.DangerButton("Disable plugin", true, async () =>
            {
                if (!string.IsNullOrEmpty(m_conflictPath)) await Disable(m_conflictPath);
            });
            m_conflictBanner = Ui.DangerCard("Conflicting plugin detected", m_conflictBannerText, m_conflictDisableBtn);
            m_conflictBanner.IsVisible = false;

            // Core runtime cards
            m_cardGame = new ComponentCard("Game (nfs.exe)", Icons.Shield);
            m_cardClient = new ComponentCard("OpenProStreet client", Icons.Wifi);
            m_cardLoader = new ComponentCard("Ultimate ASI Loader", Icons.Layers);
            m_cardMultiFix = new ComponentCard("XNFSPS MultiFix", Icons.Wrench);

            // Enhancements & platform cards
            m_cardControllers = new ComponentCard("Controller support", Icons.Gamepad);
            m_cardHdReflections = new ComponentCard("HD reflections", Icons.Sparkles);
            m_cardTextures = new ComponentCard("Texture packs", Icons.Image);
            m_cardSteam = new ComponentCard(OperatingSystem.IsWindows() ? "Steam shortcut" : "Steam and Proton", Icons.Terminal);
            m_cardDxvk = new ComponentCard("DXVK (Vulkan)", Icons.Cpu);
            m_cardDxvk.IsVisible = OperatingSystem.IsWindows();

            // Footer controls
            m_status = Ui.Text("Ready to launch", "compact");
            m_admin = Ui.Button("Restart as admin", false, RestartAsAdmin);
            m_admin.IsVisible = false;
            m_steamPlay = Ui.Button("Add to Steam", false, async () => await SteamPlay());
            m_steamPlay.IsVisible = false;

            StackPanel playContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            playContent.Children.Add(Ui.Icon(Icons.Play, 14, "OnPrimaryBrush"));
            playContent.Children.Add(new TextBlock { Text = "Play", VerticalAlignment = VerticalAlignment.Center });
            m_play = new Button { Content = playContent, MinWidth = 116 };
            m_play.Classes.Add("primary");
            m_play.Click += async (s, e) => await Play();

            Control coreGrid = TwoColumnGrid(m_cardGame, m_cardClient, m_cardLoader, m_cardMultiFix);
            List<Control> extraCards = new List<Control> { m_cardControllers, m_cardHdReflections, m_cardTextures, m_cardSteam };
            if (OperatingSystem.IsWindows()) extraCards.Add(m_cardDxvk);
            Control extraGrid = TwoColumnGrid(extraCards.ToArray());

            m_homeReady = Ui.Stack(14,
                dashHead,
                folderStrip,
                m_branchBanner,
                m_conflictBanner,
                Spaced(Ui.Micro("Core runtime"), 6, 0),
                coreGrid,
                Spaced(Ui.Micro("Enhancements & platform"), 6, 0),
                extraGrid);
            page.Children.Add(m_homeReady);

            return ScrollablePage(page);
        }

        static StackPanel TwoColumnGrid(params Control[] cards)
        {
            StackPanel rows = new StackPanel { Spacing = 12 };
            for (int i = 0; i < cards.Length; i += 2)
            {
                Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,12,*") };
                row.Children.Add(cards[i]);
                if (i + 1 < cards.Length)
                {
                    Grid.SetColumn(cards[i + 1], 2);
                    row.Children.Add(cards[i + 1]);
                }
                rows.Children.Add(row);
            }
            return rows;
        }

        static T Spaced<T>(T c, double top, double bottom) where T : Control
        {
            c.Margin = new Thickness(0, top, 0, bottom);
            return c;
        }

        string Scripts => Game.ScriptsDir(m_gameDir);

        void SetStatus(string text, IBrush colour = null)
        {
            m_status.Text = string.IsNullOrEmpty(text) ? "Ready" : text;
            if (colour != null)
            {
                m_status.Foreground = colour;
                m_statusDot.Fill = colour;
            }
            else
            {
                Ui.Bind(m_status, TextBlock.ForegroundProperty, "TextSecondaryBrush");
                Ui.Bind(m_statusDot, Shape.FillProperty, "SuccessBrush");
            }
        }

        void RefreshHome()
        {
            bool have = Game.IsGameDir(m_gameDir);
            m_homeEmpty.IsVisible = !have;
            m_homeReady.IsVisible = have;

            if (m_sidebarFolderText != null)
            {
                m_sidebarFolderText.Text = have ? Path.GetFileName(m_gameDir.TrimEnd('/', '\\')) : "Not selected";
                ToolTip.SetTip(m_sidebarFolderText, have ? m_gameDir : "Choose your Need for Speed: ProStreet folder");
                Ui.SetPill(m_sidebarStatusPill, m_sidebarStatusText, have ? "Ready" : "Unset", have ? StatusLevel.Ok : StatusLevel.Neutral);
            }

            UpdateFooterVisibility();
            if (!have) return;

            m_folder.Text = m_gameDir;
            ToolTip.SetTip(m_folder, m_gameDir);
            Framerate.FixOnce(m_gameDir);
            m_uninstallGame.IsVisible = OperatingSystem.IsLinux() && GameUninstall.IsInLauncherPrefix(m_gameDir);
            m_uninstallGame.IsEnabled = !m_busy;
            m_play.IsEnabled = !m_busy && !m_syncingMods;
            m_steamPlay.IsEnabled = !m_busy && !m_syncingMods;
            string exe = Game.ExePath(m_gameDir);

            if (!Game.HasGameData(m_gameDir))
                m_cardGame.Set(StatusLevel.Error, "No game data",
                    Game.IsDiscCopy(m_gameDir)
                        ? "This folder is a copy of the DVD (Group*.cab), not an installed game: GLOBAL, CARS and TRACKS are missing, so the game crashes at start. Install the game and choose the installed folder."
                        : "GLOBAL\\GlobalMemoryFile.bin is missing, so the game crashes at start. Choose the folder the game is installed in.",
                    "Change folder", ChooseFolder);
            else if (OperatingSystem.IsLinux() && Game.IsSupportedExe(exe) && ExeFix.Needed(exe))
                m_cardGame.Set(StatusLevel.Warn, "Needs fix", "nfs.exe v1.1 crashes in Proton until its section headers are fixed.", "Fix exe",
                    () => Run("Fixing nfs.exe for Proton...", () => ExeFix.Apply(exe)));
            else if (Game.IsSupportedExe(exe))
                m_cardGame.Set(StatusLevel.Ok, "Ready", OperatingSystem.IsWindows() ? "Unpacked nfs.exe version 1.1 verified." : "Unpacked nfs.exe v1.1 ready for Proton.");
            else
                m_cardGame.Set(StatusLevel.Error, "Unsupported", "This nfs.exe can't be patched. Use the unpacked 1.1 No-CD exe.", "Replace...", ReplaceExe);

            if (Game.LoaderUsable(m_gameDir))
                m_cardLoader.Set(StatusLevel.Ok, "Installed", "Ultimate ASI Loader is present next to nfs.exe.");
            else if (Game.FindFile(m_gameDir, Game.Loader) != null)
                m_cardLoader.Set(StatusLevel.Error, "Wrong version", "This dinput8.dll isn't the 32-bit (Win32) Ultimate ASI Loader, so the game can't load it and no plugin runs.", "Replace",
                    () => Run("Installing the ASI loader...", () => Downloads.InstallLoader(m_gameDir)));
            else
                m_cardLoader.Set(StatusLevel.Error, "Missing", "Without Ultimate ASI Loader, scripts/*.asi plugins won't load.", "Install",
                    () => Run("Installing the ASI loader...", () => Downloads.InstallLoader(m_gameDir)));

            bool mfAsi = Game.FindFile(Scripts, Game.MultiFixAsi) != null, mfIni = Game.FindFile(Scripts, Game.MultiFixIni) != null;
            m_vcRuntimeMissing = mfAsi && Game.VcRuntimeX86Missing(m_gameDir);
            if (m_vcRuntimeMissing)
                m_cardMultiFix.Set(StatusLevel.Error, "Needs runtime",
                    "MultiFix needs the 32-bit (x86) Visual C++ 2015-2022 runtime, which isn't installed, so it won't load and its crash fixes don't run. Install vc_redist.x86.exe (the x64 one is not enough).",
                    "Download", () => { OpenExternal(Game.VcRedistX86Url); return Task.CompletedTask; });
            else if (mfAsi && mfIni)
                m_cardMultiFix.Set(StatusLevel.Ok, "Installed", "XNFSPS MultiFix and its configuration file are present.");
            else
                m_cardMultiFix.Set(StatusLevel.Error, "Missing", mfAsi ? "XNFSPS-MultiFix.ini is missing." : "Required companion plugin for OpenProStreet.", "Install",
                    () => Run("Installing XNFSPS MultiFix...", () => Downloads.InstallMultiFix(Scripts)));

            string branch = LauncherSettings.ClientBranch;
            bool featureBranch = !Downloads.IsDefaultBranch(branch);
            string clientAsi = Game.FindFile(Scripts, Game.ClientAsi);
            Version installed = Game.FileVersionOf(clientAsi);
            string installedProduct = Game.ProductVersionOf(clientAsi);
            string shownInstalled = !string.IsNullOrEmpty(installedProduct) && installedProduct.Contains("-fb-", StringComparison.OrdinalIgnoreCase)
                ? installedProduct
                : Game.Show(installed);
            Version latest = m_latest != null ? Downloads.ParseVersion(m_latest.Version) : null;
            bool sdk = Game.FindFile(Scripts, Game.DiscordSdk) != null;
            bool hasFbInstalled = Downloads.IsFeatureVersion(installedProduct);
            UpdateBranchBanner(branch, featureBranch, installed != null && hasFbInstalled ? installedProduct : null);

            if (installed == null)
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "Client missing", StatusLevel.Error);
                m_cardClient.Set(StatusLevel.Error, "Missing", "OpenProStreetClient.asi is not in scripts/.", "Install", () => InstallClient(false));
            }
            else if (featureBranch && m_latest != null && !string.Equals(installedProduct, m_latest.Version, StringComparison.OrdinalIgnoreCase))
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "v" + shownInstalled, StatusLevel.Warn);
                m_cardClient.Set(StatusLevel.Warn, "Update", "Installed " + shownInstalled + ". Branch '" + branch + "' (" + (m_latest.Version ?? "latest") + ") is ready.", "Switch", () => InstallClient(true));
            }
            else if (!featureBranch && m_latest != null && (hasFbInstalled || (latest != null && latest > installed)))
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "v" + shownInstalled, StatusLevel.Warn);
                m_cardClient.Set(StatusLevel.Warn, hasFbInstalled ? "Switch" : "Update", hasFbInstalled
                    ? ("Feature build " + shownInstalled + " installed. Stable " + Game.Show(latest) + " is available.")
                    : ("Version " + shownInstalled + " installed; " + Game.Show(latest) + " is available."),
                    hasFbInstalled ? "Switch" : "Update", () => InstallClient(true));
            }
            else if (!sdk)
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "v" + shownInstalled, StatusLevel.Warn);
                m_cardClient.Set(StatusLevel.Warn, "Incomplete", "Version " + shownInstalled + " installed, but discord_game_sdk.dll is missing.", "Repair", () => InstallClient(false));
            }
            else if (m_latest != null)
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "v" + shownInstalled, StatusLevel.Ok);
                m_cardClient.Set(StatusLevel.Ok, "Up to date", "Version " + shownInstalled + (featureBranch ? " (" + branch + ")" : "") + " is current.");
            }
            else
            {
                Ui.SetPill(m_headerVersionPill, m_headerVersionText, "v" + shownInstalled, StatusLevel.Ok);
                m_cardClient.Set(StatusLevel.Ok, "Installed", "Version " + shownInstalled + (featureBranch ? " (" + branch + ")" : "") + (m_latestFailed ? ". Update check offline." : ". Checking updates..."));
            }

            if (Game.FindFile(Scripts, Game.XtendedInputAsi) != null)
                m_cardControllers.Set(StatusLevel.Ok, "On", "NFS-XtendedInput active for Xbox, PlayStation and Steam controllers.", "Turn off",
                    () => Run("Turning controller support off...", () => Downloads.RemoveXtendedInput(m_gameDir)));
            else
                m_cardControllers.Set(StatusLevel.Neutral, "Off", "DirectInput default. Turn on for modern XInput / Steam Input controllers.", "Turn on",
                    () => Run("Turning controller support on...", () => Downloads.InstallXtendedInput(m_gameDir, true)));

            if (Game.FindFile(Scripts, Game.HdReflectionsAsi) != null)
                m_cardHdReflections.Set(StatusLevel.Ok, "On", "NFSPSHDReflections increases vehicle reflection resolution.", "Turn off",
                    () => Run("Turning HD reflections off...", () => Downloads.RemoveHdReflections(m_gameDir)));
            else
                m_cardHdReflections.Set(StatusLevel.Neutral, "Off", "Using ProStreet's built-in 256 px vehicle reflections.", "Turn on",
                    () => Run("Turning HD reflections on...", () => Downloads.InstallHdReflections(m_gameDir, true)));

            List<TexturePacks.Pack> packs = TexturePacks.Installed(m_gameDir);
            if (packs.Count == 0)
                m_cardTextures.Set(StatusLevel.Neutral, "None", "Load TexMod (.tpf / .zip) texture packs without launching TexMod.", "Add pack", AddTexturePack);
            else
                m_cardTextures.Set(StatusLevel.Ok, packs.Count + " active", string.Join(", ", packs.Select(p => p.Name + " (" + p.Textures + ")")), "Manage", ManageTexturePacks);

            if (Dxvk.IsInstalled(m_gameDir))
                m_cardDxvk.Set(StatusLevel.Ok, "On", "DXVK (" + Dxvk.InstalledVersion(m_gameDir) + ") translating DirectX 9 to Vulkan.", "Turn off",
                    () => Run("Turning DXVK off...", () => Dxvk.Remove(m_gameDir)));
            else if (Dxvk.HasOtherDll(m_gameDir))
                m_cardDxvk.Set(StatusLevel.Warn, "Custom d3d9", "Another d3d9.dll (e.g. DX9 ReShade) is next to nfs.exe. Remove it to use DXVK.");
            else
                m_cardDxvk.Set(StatusLevel.Neutral, "Off", "Using native DirectX 9. Enable DXVK for Vulkan rendering.", "Turn on",
                    () => Run("Downloading DXVK...", () => Dxvk.Install(m_gameDir)));

            if (OperatingSystem.IsWindows())
            {
                bool inSteam = m_steam != null && exe != null && m_steam.HasShortcut(exe);
                if (m_steam == null) m_cardSteam.Set(StatusLevel.Neutral, "Optional", "Steam was not found on this PC.");
                else if (inSteam) m_cardSteam.Set(StatusLevel.Ok, "Added", "Shortcut added to your Steam library.");
                else m_cardSteam.Set(StatusLevel.Neutral, "Not added", "Optional: launch via Steam for overlay and controller profiles.", "Add shortcut", () => AddToSteam(true));
                m_steamPlay.IsVisible = m_steam != null && exe != null;
                m_steamPlay.Content = inSteam ? "Play via Steam" : "Add to Steam";
            }
            else
            {
                if (m_steam == null) m_cardSteam.Set(StatusLevel.Error, "Missing", "Install Steam, start it once and sign in.");
                else if (exe != null && m_steam.HasShortcut(exe))
                {
                    string tool = m_steam.CompatToolOf(Steam.ShortcutAppId(exe));
                    if (tool != null) m_cardSteam.Set(StatusLevel.Ok, "Ready", "In Steam library with " + (m_steam.ProtonTools().FirstOrDefault(t => t.Name == tool)?.DisplayName ?? tool) + ".");
                    else m_cardSteam.Set(StatusLevel.Warn, "No Proton", "Shortcut exists in Steam, but Proton is not enabled for it.", "Enable Proton", () => AddToSteam());
                }
                else
                {
                    m_cardSteam.Set(StatusLevel.Warn, "Not added", "Add OpenProStreet to Steam so it runs with Proton.", "Add to Steam", () => AddToSteam());
                }
            }

            string fusion = Game.FindFile(Scripts, "NFSProStreet.FusionFix.asi"), rpc = Game.FindFile(Scripts, "ProStreetRPC.asi");
            m_conflictPath = fusion ?? rpc;
            m_conflictBanner.IsVisible = m_conflictPath != null;
            if (fusion != null)
            {
                m_conflictBannerText.Text = "NFSProStreet.FusionFix.asi conflicts with OpenProStreetClient and causes crashes or broken menus.";
                m_conflictDisableBtn.Content = "Disable FusionFix";
            }
            else if (rpc != null)
            {
                m_conflictBannerText.Text = "ProStreetRPC.asi is an older standalone plugin that conflicts with OpenProStreetClient.";
                m_conflictDisableBtn.Content = "Disable ProStreetRPC";
            }

            bool cardsEnabled = !m_busy;
            foreach (ComponentCard c in new[] { m_cardGame, m_cardLoader, m_cardMultiFix, m_cardClient, m_cardControllers, m_cardHdReflections, m_cardTextures, m_cardDxvk, m_cardSteam })
                c.ActionEnabled = cardsEnabled;
            if (m_conflictDisableBtn != null) m_conflictDisableBtn.IsEnabled = cardsEnabled;

            if (OperatingSystem.IsWindows() && !Game.IsWritable(m_gameDir))
            {
                m_admin.IsVisible = true;
                m_admin.IsEnabled = !m_busy;
                SetStatus("Game folder is read-only. Restart as admin to make changes.", Ui.Warning);
            }
            else
            {
                m_admin.IsVisible = false;
                if (!m_busy && m_status.Text.StartsWith("Game folder is read-only", StringComparison.Ordinal))
                    SetStatus("Ready to launch");
            }
        }

        void UpdateBranchBanner(string branch, bool featureBranch, string installedFeatureBuild)
        {
            if (m_branchBanner == null) return;
            m_branchBanner.IsVisible = featureBranch || installedFeatureBuild != null;
            if (!m_branchBanner.IsVisible) return;
            string installedBranch = Downloads.FeatureBranchOf(installedFeatureBuild);
            string text;
            if (installedFeatureBuild != null && featureBranch)
                text = "Feature build " + installedFeatureBuild + " is active (branch '" + branch + "').";
            else if (installedFeatureBuild != null)
                text = "Feature build " + installedFeatureBuild + (installedBranch != null ? " ('" + installedBranch + "')" : "") + " is installed while update channel is master.";
            else
                text = "Update channel is set to experimental branch '" + branch + "'.";
            m_branchBannerText.Text = text + " Feature builds may be unstable or blocked by production servers.";
            m_returnToMaster.IsEnabled = !m_busy;
        }

        async Task ReturnToMaster()
        {
            if (m_busy) return;
            LauncherSettings.ClientBranch = "master";
            if (m_clientBranch != null)
            {
                SelectComboValue(m_clientBranch, "master", (m_clientBranch.ItemsSource as IEnumerable<string>)?.ToArray() ?? new[] { "master" });
                m_clientBranchCustom.Text = "";
                m_clientBranchNote.Foreground = Ui.Idle;
                m_clientBranchNote.Text = "Active branch: master";
            }
            m_updateOffered = true;
            await InstallClient(true);
            RefreshHome();
        }

        async Task CheckForUpdate()
        {
            string branch = LauncherSettings.ClientBranch;
            m_latestFailed = false;
            try { m_latest = await Task.Run(() => Downloads.LatestClient(branch)); }
            catch (Exception) { m_latest = null; m_latestFailed = true; }
            RefreshHome();
            if (!Game.IsGameDir(m_gameDir)) return;
            string clientAsi = Game.FindFile(Scripts, Game.ClientAsi);
            Version installed = Game.FileVersionOf(clientAsi);
            string installedProduct = Game.ProductVersionOf(clientAsi);
            Version latest = m_latest != null ? Downloads.ParseVersion(m_latest.Version) : null;
            if (installed == null || latest == null || Downloads.IsDefaultBranch(branch) && latest <= installed || m_updateOffered) return;
            if (!Downloads.IsDefaultBranch(branch) && string.Equals(installedProduct, m_latest.Version, StringComparison.OrdinalIgnoreCase)) return;
            m_updateOffered = true;
            string latestText = !string.IsNullOrEmpty(m_latest.Version) ? m_latest.Version : Game.Show(latest);
            if (await Dialog.Ask(this, "Update available", "OpenProStreet client " + latestText + " (" + branch + ") is out. You have " + (installedProduct ?? Game.Show(installed)) + ". Update now?", "Update", "Not now"))
                await InstallClient(true);
        }

        async Task CheckLauncherUpdate()
        {
            Build build;
            try { build = await Task.Run(Downloads.LatestLauncher); }
            catch (Exception) { return; }
            Version latest = Downloads.ParseVersion(build.Version), current = Downloads.ParseVersion(AppInfo.Version);
            if (latest == null || current == null || latest <= current) return;
            if (!await Dialog.Ask(this, "Launcher update", "OpenProStreet Launcher " + build.Version + " is out. You have " + AppInfo.Version + ". Update now?", "Update", "Not now"))
                return;
            m_busy = true;
            SetStatus("Updating the launcher...");
            SetFooterProgress(true, -1);
            UpdateFooterVisibility();
            string result;
            try { result = await Task.Run(() => SelfInstall.Update(false)); }
            catch (Exception e)
            {
                SetStatus("");
                await Dialog.Show(this, "Couldn't update the launcher", e.Message);
                return;
            }
            finally
            {
                m_busy = false;
                SetFooterProgress(false);
                RefreshHome();
            }
            SetStatus("Launcher updated.");
            if (await Dialog.Ask(this, "Launcher updated", result.Trim() + " Restart it now?", "Restart", "Later"))
            {
                try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SelfInstall.CurrentBinary) { UseShellExecute = false }); }
                catch (Exception) { }
                Close();
            }
        }

        Task InstallClient(bool replace)
        {
            string baseMessage = replace ? "Updating the client..." : "Installing the client...";
            return Run(baseMessage, (setStep, setProgress) =>
            {
                Build build = m_latest ?? Downloads.LatestClient(LauncherSettings.ClientBranch);
                m_latest = build;
                Downloads.InstallClient(Scripts, build, replace, p =>
                {
                    setProgress(p);
                    if (p >= 0) setStep($"{baseMessage} {Math.Round(p * 100):0}%");
                });
                setProgress(-1);
                if (Game.FindFile(Scripts, Game.XtendedInputAsi) != null)
                {
                    setStep("Updating controller support...");
                    Downloads.InstallXtendedInput(m_gameDir, replace);
                }
                if (Game.FindFile(Scripts, Game.HdReflectionsAsi) != null)
                {
                    setStep("Updating HD reflections...");
                    Downloads.InstallHdReflections(m_gameDir, replace);
                }
            });
        }

        async Task<bool> EnsureWritable()
        {
            if (!OperatingSystem.IsWindows() || Game.IsWritable(m_gameDir)) return true;
            if (await Dialog.Ask(this, "Admin rights needed", "The game folder can only be changed with admin rights. Restart the launcher as admin?", "Restart", "Cancel"))
                RestartAsAdmin();
            return false;
        }

        void RestartAsAdmin()
        {
            try
            {
                System.Diagnostics.ProcessStartInfo info = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = true, Verb = "runas" };
                if (m_gameDir != null) { info.ArgumentList.Add("-gamedir"); info.ArgumentList.Add(m_gameDir); }
                System.Diagnostics.Process.Start(info);
                Close();
            }
            catch (Exception) { }
        }

        async Task Disable(string path)
        {
            if (!await EnsureWritable()) return;
            try
            {
                string disabled = path + ".disabled";
                if (File.Exists(disabled)) File.Delete(disabled);
                File.Move(path, disabled);
                SetStatus("Disabled " + Path.GetFileName(path) + ". Remove .disabled from its name to turn it back on.");
            }
            catch (Exception e) { await Dialog.Show(this, "Couldn't disable it", e.Message); }
            RefreshHome();
        }

        Task Run(string message, Action work) => Run(message, (_, _) => work());

        async Task Run(string message, Action<Action<string>, Action<double>> work)
        {
            if (m_busy) return;
            if (!await EnsureWritable()) return;
            m_busy = true;
            SetStatus(message);
            SetFooterProgress(true, -1);
            m_play.IsEnabled = false;
            m_steamPlay.IsEnabled = false;
            if (m_admin != null) m_admin.IsEnabled = false;
            UpdateFooterVisibility();
            try
            {
                void ReportStep(string step) => Dispatcher.UIThread.Post(() => SetStatus(step));
                void ReportProgress(double fraction) => Dispatcher.UIThread.Post(() => SetFooterProgress(true, fraction));
                await Task.Run(() => work(ReportStep, ReportProgress));
                SetStatus("Done.");
            }
            catch (Exception e)
            {
                SetStatus("");
                await Dialog.Show(this, "Something went wrong", e.Message);
            }
            finally
            {
                m_busy = false;
                SetFooterProgress(false);
                RefreshHome();
            }
        }

        async Task AutoInstallDependencies()
        {
            if (!Game.IsGameDir(m_gameDir) || !Game.HasGameData(m_gameDir)) return;
            string exe = Game.ExePath(m_gameDir);
            await Run("Setting up OpenProStreet dependencies...", (setStep, setProgress) =>
            {
                if (OperatingSystem.IsLinux() && exe != null && Game.IsSupportedExe(exe) && ExeFix.Needed(exe))
                {
                    setStep("Fixing nfs.exe for Proton...");
                    setProgress(-1);
                    ExeFix.Apply(exe);
                }
                setStep("Installing Ultimate ASI Loader...");
                Downloads.InstallLoader(m_gameDir, true, setProgress);
                setStep("Installing XNFSPS MultiFix...");
                setProgress(-1);
                Downloads.InstallMultiFix(Scripts);
                setStep("Installing OpenProStreet client...");
                Build build = m_latest ?? Downloads.LatestClient(LauncherSettings.ClientBranch);
                m_latest = build;
                Downloads.InstallClient(Scripts, build, false, setProgress);
                if (Game.FindFile(Scripts, Game.XtendedInputAsi) == null)
                {
                    setStep("Installing controller support...");
                    setProgress(-1);
                    Downloads.InstallXtendedInput(m_gameDir, false);
                }
            });
            await SyncServerModsAsync(respectToggle: true);
        }

        async Task AddTexturePack()
        {
            string file = await PickFile("TexMod texture pack", "*.tpf", "*.zip");
            if (file == null) return;
            await Run("Unpacking the texture pack. A large one takes a moment...", () => TexturePacks.Install(m_gameDir, file));
        }

        async Task ManageTexturePacks()
        {
            Func<Task> next = null;
            Window w = new Window
            {
                Title = "Texture packs",
                Width = 520,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
            };
            StackPanel list = new StackPanel { Spacing = 8 };
            foreach (TexturePacks.Pack pack in TexturePacks.Installed(m_gameDir))
            {
                string name = pack.Name;
                Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                StackPanel text = Ui.Stack(2, Ui.Text(name, "row-text"),
                    Ui.Text(pack.Textures + " textures · " + Math.Max(1, pack.Bytes / (1024 * 1024)) + " MB", "compact-hint"));
                text.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(text);
                Button remove = Ui.DangerButton("Remove", true, () =>
                {
                    next = () => Run("Removing the texture pack...", () => TexturePacks.Remove(m_gameDir, name));
                    w.Close();
                });
                Grid.SetColumn(remove, 1);
                row.Children.Add(remove);
                Border item = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(12, 10),
                    Child = row,
                };
                Ui.Bind(item, Border.BackgroundProperty, "Surface2Brush");
                Ui.Bind(item, Border.BorderBrushProperty, "DividerBrush");
                list.Children.Add(item);
            }
            Grid buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,Auto"), HorizontalAlignment = HorizontalAlignment.Right };
            Button addBtn = Ui.Button("Add pack...", false, () => { next = AddTexturePack; w.Close(); });
            Button closeBtn = Ui.Button("Close", true, () => w.Close());
            addBtn.MinWidth = 100;
            closeBtn.MinWidth = 88;
            buttons.Children.Add(addBtn);
            Grid.SetColumn(closeBtn, 2);
            buttons.Children.Add(closeBtn);

            Border outer = new Border
            {
                Padding = new Thickness(20),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Child = Ui.Stack(14, Ui.Text("Texture packs", "card-title"),
                    Ui.Text("When two packs replace the same texture, the one later in the alphabet wins. Changes apply next launch.", "compact"),
                    list, buttons),
            };
            Ui.Bind(outer, Border.BackgroundProperty, "Surface1Brush");
            Ui.Bind(outer, Border.BorderBrushProperty, "DividerBrush");
            w.Content = outer;
            await w.ShowDialog(this);
            if (next != null) await next();
        }

        async Task UninstallGame()
        {
            if (m_busy || !OperatingSystem.IsLinux() || !GameUninstall.IsInLauncherPrefix(m_gameDir)) return;
            string prefix = LauncherSettings.PrefixDir;
            if (!await Dialog.Ask(this, "Uninstall the game",
                    "This deletes " + prefix + ": the game, every mod and file in its folder, the client's settings and saved login, and the prefix's Windows settings. " +
                    "If the game is running, it's closed. The Steam entry stays, and installing again from Disc Install uses it." +
                    "\n\nThis can't be undone.", "Uninstall", "Cancel", true))
                return;
            ProtonTool tool = m_steam?.ProtonTools().FirstOrDefault();
            bool done = false;
            await Run("Uninstalling the game...", () =>
            {
                GameUninstall.Uninstall(tool, prefix);
                done = true;
            });
            if (!done) return;
            m_gameDir = null;
            SetStatus("");
            ShowPage(m_homePage);
            await Dialog.Show(this, "Game uninstalled", "The prefix is gone. Install the game again from Disc Install.");
        }

        async Task<string> PickFile(string title, params string[] patterns)
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType(title) { Patterns = patterns }, FilePickerFileTypes.All },
            });
            return files.Count > 0 ? files[0].TryGetLocalPath() : null;
        }

        async Task ChooseFolder()
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select your Need for Speed ProStreet folder (the one with nfs.exe)" });
            if (folders.Count == 0) return;
            string dir = folders[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(dir) || !Game.IsGameDir(dir))
            {
                await Dialog.Show(this, "Not the game folder", "There's no nfs.exe in that folder. Pick the folder that has nfs.exe in it.");
                return;
            }
            m_gameDir = dir.TrimEnd('/', '\\');
            LauncherSettings.GameDir = m_gameDir;
            if (m_page.Content == m_settingsPage) LoadSettings();
            else if (m_page.Content == m_modsPage) RefreshMods();
            RefreshHome();
            await AutoInstallDependencies();
        }

        async Task ReplaceExe()
        {
            if (!await EnsureWritable()) return;
            string file = await PickFile("nfs.exe version 1.1", "*.exe", "*.EXE");
            if (file == null) return;
            if (!Game.IsSupportedExe(file))
            {
                await Dialog.Show(this, "Not the right nfs.exe", "That file isn't the unpacked version 1.1 the client needs. The \"Battery\" 1.1 No-CD exe works.");
                return;
            }
            await Run("Putting your nfs.exe in place...", () =>
            {
                string exe = Game.ExePath(m_gameDir);
                if (!File.Exists(exe + ".original")) File.Copy(exe, exe + ".original");
                File.Copy(file, exe, true);
                if (OperatingSystem.IsLinux() && ExeFix.Needed(exe)) ExeFix.Apply(exe);
            });
        }

        async Task<bool> AddToSteam(bool restartSteam = false)
        {
            if (m_steam == null)
            {
                await Dialog.Show(this, "Steam not found", OperatingSystem.IsWindows()
                    ? "Steam isn't installed, or hasn't been started on this PC yet."
                    : "Install Steam, start it once and sign in, then try again.");
                return false;
            }
            if (m_steam.AccountConfigDirs().Count == 0)
            {
                await Dialog.Show(this, "No Steam account", "No Steam account has signed in on this PC yet. Sign in to Steam once, then try again.");
                return false;
            }
            ProtonTool tool = null;
            if (OperatingSystem.IsLinux())
            {
                tool = m_steam.ProtonTools().FirstOrDefault();
                if (tool == null)
                {
                    await Dialog.Show(this, "No Proton installed", "Steam has no Proton yet. In Steam, search your library for \"Proton Experimental\" and install it, then try again.");
                    return false;
                }
            }
            bool wasRunning = Steam.IsRunning();
            if (!await CloseSteam()) return false;
            bool ok = false;
            await Run("Adding the game to Steam...", () =>
            {
                new Setup(m_steam, _ => { }, _ => { }).AddToSteam(m_gameDir, tool, IconFile());
                ok = true;
            });
            if (ok)
            {
                if (OperatingSystem.IsLinux() && tool != null)
                    SetStatus("Added to Steam as \"" + Steam.AppName + "\", with " + tool.DisplayName + ".");
                else
                    SetStatus("Added \"" + Steam.AppName + "\" to Steam.");
                if (restartSteam && wasRunning)
                {
                    try { m_steam.Start(); }
                    catch (Exception) { }
                }
            }
            return ok;
        }

        async Task<bool> CloseSteam()
        {
            if (!Steam.IsRunning()) return true;
            if (!await Dialog.Ask(this, "Close Steam", "Steam has to be closed to add a game to it, and starts again afterwards. Close Steam now?", "Close Steam", "Cancel")) return false;
            SetStatus("Closing Steam...");
            bool closed = await Task.Run(m_steam.Close);
            if (!closed) await Dialog.Show(this, "Steam is still open", "Steam didn't close. Close it yourself, then try again.");
            return closed;
        }

        static string IconFile()
        {
            try
            {
                string file = Path.Combine(LauncherSettings.DataDir, "icon.png");
                Directory.CreateDirectory(LauncherSettings.DataDir);
                using Stream s = AssetLoader.Open(new Uri("avares://OpenProStreetLauncher/assets/logo.png"));
                using FileStream f = File.Create(file);
                s.CopyTo(f);
                return file;
            }
            catch (Exception) { return ""; }
        }

        // Records how the game ended in launches.log (part of the diagnostics bundle) and says so when
        // it crashed, since a crash otherwise just looks like the game closing.
        async Task WatchGame(System.Diagnostics.Process game)
        {
            DateTime started = DateTime.Now;
            int code;
            try
            {
                await game.WaitForExitAsync();
                code = game.ExitCode;
            }
            catch (Exception) { return; }
            finally { game.Dispose(); }
            DateTime ended = DateTime.Now;
            Diagnostics.RecordGameExit(LauncherSettings.DataDir, started, ended, code, "Play");
            if (Diagnostics.IsCrashExit(code))
                SetStatus($"The game crashed ({Diagnostics.ExitCodeName(code)}, 0x{unchecked((uint)code):X8}). Settings → Diagnostics bundle collects what's needed to fix it.", Ui.Danger);
            else
                SetStatus("The game closed.");
        }

        async Task Play()
        {
            string exe = Game.ExePath(m_gameDir);
            if (exe == null) { await Dialog.Show(this, "Can't start the game", "There's no nfs.exe in " + m_gameDir); return; }
            if (!Game.HasGameData(m_gameDir))
            {
                await Dialog.Show(this, "Can't start the game", Game.IsDiscCopy(m_gameDir)
                    ? "This folder is a copy of the game DVD, not an installed game, so the game would crash right away. Install the game, then choose the folder it was installed in (usually C:\\Program Files (x86)\\Electronic Arts\\Need for Speed ProStreet)."
                    : "The game's data (GLOBAL\\GlobalMemoryFile.bin) is missing from " + m_gameDir + ", so the game would crash right away. Choose the folder the game is installed in.");
                return;
            }
            bool ready = Game.LoaderUsable(m_gameDir) && Game.FindFile(Scripts, Game.ClientAsi) != null && Game.FindFile(Scripts, Game.MultiFixAsi) != null;
            if (!ready && !await Dialog.Ask(this, "Not ready", "Some parts are missing, so OpenProStreet won't work. Start the game anyway?", "Start", "Cancel")) return;

            await SyncServerModsAsync(respectToggle: true);

            if (OperatingSystem.IsWindows())
            {
                try
                {
                    System.Diagnostics.Process game = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe) { WorkingDirectory = m_gameDir, UseShellExecute = true });
                    LauncherSettings.GameDir = m_gameDir;
                    SetStatus("Starting the game...");
                    if (game != null) _ = WatchGame(game);
                }
                catch (Exception ex)
                {
                    await Dialog.Show(this, "Couldn't start the game", ex.Message);
                }
                return;
            }

            if (m_steam == null) { await Dialog.Show(this, "Can't start the game", "The game runs through Steam. Install Steam, start it once and sign in."); return; }
            if (ExeFix.Needed(exe))
            {
                try { ExeFix.Apply(exe); }
                catch (Exception e) { await Dialog.Show(this, "Couldn't fix nfs.exe", "It would crash in Proton without the fix. " + e.Message); return; }
                RefreshHome();
            }
            if (!m_steam.HasShortcut(exe) && !await AddToSteam()) return;
            try
            {
                m_steam.Start(Steam.RunUrl(Steam.ShortcutAppId(exe)));
                SetStatus("Starting the game through Steam...");
            }
            catch (Exception e) { await Dialog.Show(this, "Couldn't start Steam", e.Message); }
        }

        async Task SteamPlay()
        {
            string exe = Game.ExePath(m_gameDir);
            if (m_steam == null || exe == null) return;
            if (!m_steam.HasShortcut(exe))
            {
                await AddToSteam(true);
                RefreshHome();
                return;
            }
            if (!Game.HasGameData(m_gameDir))
            {
                await Dialog.Show(this, "Can't start the game", "The game's data (GLOBAL\\GlobalMemoryFile.bin) is missing from " + m_gameDir + ", so the game would crash right away. Choose the folder the game is installed in.");
                return;
            }
            bool ready = Game.LoaderUsable(m_gameDir) && Game.FindFile(Scripts, Game.ClientAsi) != null && Game.FindFile(Scripts, Game.MultiFixAsi) != null;
            if (!ready && !await Dialog.Ask(this, "Not ready", "Some parts are missing, so OpenProStreet won't work. Start the game anyway?", "Start", "Cancel")) return;

            await SyncServerModsAsync(respectToggle: true);
            try
            {
                m_steam.Start(Steam.RunUrl(Steam.ShortcutAppId(exe)));
                LauncherSettings.GameDir = m_gameDir;
                SetStatus("Starting the game through Steam...");
            }
            catch (Exception e) { await Dialog.Show(this, "Couldn't start Steam", e.Message); }
        }

        // ---- Install from disc (Linux) ----

        Control BuildInstall()
        {
            StackPanel page = Page();
            page.Spacing = 14;
            page.Children.Add(Ui.Stack(4,
                Ui.Text("Disc Install & Proton", "h1"),
                Ui.Text("Install from your DVD image inside Proton, patch to 1.1, add OpenProStreet plugins, and create the Steam shortcut.", "subtitle")));

            m_iso = PathBox();
            m_patch = PathBox();
            m_nocd = PathBox();
            m_nocdNote = Ui.Text("", "compact-hint");
            m_nocdNote.IsVisible = false;

            m_tool = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            m_installButton = Ui.Button("Start installation", true, async () => await Install());
            m_installButton.HorizontalAlignment = HorizontalAlignment.Right;

            Border installerCard = Ui.SectionCard("Install from disc image", Icons.Download,
                Field("Disc image (.iso)", m_iso, "Your Need for Speed: ProStreet game DVD as an .iso file.", async () =>
                {
                    string f = await PickFile("Disc image", "*.iso", "*.ISO");
                    if (f != null) m_iso.Text = f;
                }),
                Field("1.1 patch (optional)", m_patch, "Official 1.1 patch .exe. Leave blank if your disc is already patched.", async () =>
                {
                    string f = await PickFile("1.1 patch", "*.exe", "*.EXE");
                    if (f != null) m_patch.Text = f;
                }),
                Field("nfs.exe 1.1 (No-CD)", m_nocd, "Unpacked 1.1 No-CD executable (the \"Battery\" release works).", async () =>
                {
                    string f = await PickFile("nfs.exe version 1.1", "*.exe", "*.EXE");
                    if (f == null) return;
                    m_nocd.Text = f;
                    bool ok = Game.IsSupportedExe(f);
                    m_nocdNote.IsVisible = true;
                    m_nocdNote.Text = ok ? "Verified: supported 1.1 executable." : "This isn't the unpacked 1.1 executable OpenProStreet needs.";
                    m_nocdNote.Foreground = ok ? Ui.Success : Ui.Danger;
                }),
                m_nocdNote,
                Ui.Stack(6, Ui.Text("Proton version", "field-label"), m_tool),
                Spaced(m_installButton, 6, 0));

            m_stepText = Ui.Text("Waiting to start", "row-text");
            m_progress = new ProgressBar { Minimum = 0, Maximum = 1, IsVisible = false };
            m_stepLog = new StackPanel { Spacing = 6 };
            m_installNote = Ui.Text("", "compact");
            m_installLogCard = Ui.MonitorCard("Installation progress", Icons.Terminal, null,
                new Border
                {
                    Padding = new Thickness(14),
                    Child = Ui.Stack(10, m_stepText, m_progress, m_stepLog, m_installNote),
                });
            m_installLogCard.IsVisible = false;

            m_extExe = PathBox();
            m_extExeNote = Ui.Text("", "compact");
            m_runExeButton = Ui.Button("Run in prefix", false, async () => await RunExternalExe());
            m_runExeButton.HorizontalAlignment = HorizontalAlignment.Right;

            Border toolCard = Ui.SectionCard("Run a Windows tool in prefix", Icons.Terminal,
                Ui.Text("Launch a Windows utility such as a save editor inside the game's Proton prefix using the Proton build chosen above.", "compact"),
                Field("Windows program (.exe)", m_extExe, "Choose any .exe file to run in the game's Wine/Proton prefix.", async () =>
                {
                    string f = await PickFile("Windows program", "*.exe", "*.EXE");
                    if (f != null)
                    {
                        m_extExe.Text = f;
                        m_extExeNote.Text = "";
                    }
                }),
                m_runExeButton,
                m_extExeNote);

            page.Children.Add(installerCard);
            page.Children.Add(m_installLogCard);
            page.Children.Add(toolCard);
            return ScrollablePage(page);
        }

        static TextBox PathBox() => new TextBox { IsReadOnly = true, Watermark = "Not chosen" };

        static Control Field(string label, TextBox box, string hint, Func<Task> choose)
        {
            Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
            row.Children.Add(box);
            Button b = Ui.Button("Browse...", false, async () => await choose());
            b.MinHeight = 32;
            b.Height = 32;
            b.FontSize = 13;
            Grid.SetColumn(b, 2);
            row.Children.Add(b);
            return Ui.Stack(6, Ui.Text(label, "field-label"), row, Ui.Text(hint, "compact-hint"));
        }

        void RefreshTools()
        {
            List<ProtonTool> tools = m_steam?.ProtonTools() ?? new List<ProtonTool>();
            m_tool.ItemsSource = tools.Select(t => t.DisplayName).ToList();
            m_tool.Tag = tools;
            if (tools.Count > 0 && m_tool.SelectedIndex < 0) m_tool.SelectedIndex = 0;
            m_tool.PlaceholderText = m_steam == null ? "Steam isn't installed" : "No Proton installed in Steam";
        }

        void LogStep(string text, IBrush dot)
        {
            StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            line.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = dot, VerticalAlignment = VerticalAlignment.Center });
            line.Children.Add(Ui.Text(text, "compact"));
            m_stepLog.Children.Add(line);
        }

        async Task Install()
        {
            if (m_busy) return;
            List<ProtonTool> tools = m_tool.Tag as List<ProtonTool>;
            ProtonTool tool = tools != null && m_tool.SelectedIndex >= 0 ? tools[m_tool.SelectedIndex] : null;
            string problem =
                m_steam == null ? "Install Steam, start it once and sign in." :
                tool == null ? "Install Proton in Steam first: search your library for \"Proton Experimental\"." :
                string.IsNullOrEmpty(m_iso.Text) ? "Choose your disc image." :
                string.IsNullOrEmpty(m_nocd.Text) ? "Choose the nfs.exe 1.1 to use." :
                !Game.IsSupportedExe(m_nocd.Text) ? "That nfs.exe isn't the unpacked 1.1 exe the client needs." : null;
            if (problem != null) { await Dialog.Show(this, "Not ready to install", problem); return; }
            if (Game.IsGameDir(WinePrefix.FindGame(LauncherSettings.PrefixDir)) &&
                !await Dialog.Ask(this, "Already installed", "The game is already installed in the launcher's prefix. Run the installer again anyway?", "Install again", "Cancel"))
                return;

            InstallPlan plan = new InstallPlan { IsoPath = m_iso.Text, PatchPath = string.IsNullOrEmpty(m_patch.Text) ? null : m_patch.Text, NoCdPath = m_nocd.Text, Tool = tool };
            m_busy = true;
            m_installLogCard.IsVisible = true;
            m_installButton.IsEnabled = false;
            if (m_runExeButton != null) m_runExeButton.IsEnabled = false;
            m_stepLog.Children.Clear();
            m_installNote.Text = "";
            string current = null;
            void Step(string text) => Dispatcher.UIThread.Post(() =>
            {
                if (current != null) LogStep(current, Ui.Success);
                current = text;
                m_stepText.Text = text;
                m_progress.IsVisible = true;
                m_progress.IsIndeterminate = true;
            });
            void Progress(double value) => Dispatcher.UIThread.Post(() =>
            {
                m_progress.IsIndeterminate = value < 0;
                if (value >= 0) m_progress.Value = value;
            });
            try
            {
                Setup setup = new Setup(m_steam, Step, Progress);
                string gameDir = await Task.Run(() => setup.Install(plan));
                m_gameDir = gameDir;
                Step("Adding the game to Steam");
                bool added = await CloseSteam();
                if (added) await Task.Run(() => setup.AddToSteam(gameDir, tool, IconFile()));
                Dispatcher.UIThread.Post(() =>
                {
                    if (current != null) LogStep(current, added ? Ui.Success : Ui.Warning);
                    current = null;
                    m_progress.IsVisible = false;
                    m_stepText.Text = "Installed";
                    m_installNote.Text = added ? "Everything's in place. Go to Dashboard and press Play." : "Installed. Add it to Steam from Dashboard when you're ready.";
                });
            }
            catch (Exception e)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (current != null) LogStep(current, Ui.Danger);
                    m_progress.IsVisible = false;
                    m_stepText.Text = "The install stopped";
                    m_installNote.Text = e.Message;
                    m_installNote.Foreground = Ui.Danger;
                });
            }
            finally
            {
                m_busy = false;
                m_installButton.IsEnabled = true;
                if (m_runExeButton != null) m_runExeButton.IsEnabled = true;
                RefreshHome();
            }
        }

        string ResolvePrefixDir()
        {
            if (!string.IsNullOrEmpty(m_gameDir))
            {
                string normalized = Path.GetFullPath(m_gameDir).Replace('\\', '/');
                int idx = normalized.IndexOf("/pfx/drive_c", StringComparison.OrdinalIgnoreCase);
                if (idx > 0)
                {
                    string detected = normalized.Substring(0, idx);
                    if (Directory.Exists(detected)) return detected;
                }
            }
            return LauncherSettings.PrefixDir;
        }

        async Task RunExternalExe()
        {
            if (m_busy) return;
            List<ProtonTool> tools = m_tool.Tag as List<ProtonTool>;
            ProtonTool tool = tools != null && m_tool.SelectedIndex >= 0 ? tools[m_tool.SelectedIndex] : null;
            string prefix = ResolvePrefixDir();
            string exe = m_extExe.Text;
            string problem =
                m_steam == null ? "Install Steam, start it once and sign in." :
                tool == null ? "Install Proton in Steam first: search your library for \"Proton Experimental\"." :
                string.IsNullOrEmpty(exe) || !File.Exists(exe) ? "Choose a Windows .exe file to run." :
                !Directory.Exists(prefix) ? "No game prefix found yet. Install the game first." : null;
            if (problem != null) { await Dialog.Show(this, "Not ready to run", problem); return; }

            m_busy = true;
            m_runExeButton.IsEnabled = false;
            m_installButton.IsEnabled = false;
            m_extExeNote.Foreground = Ui.Idle;
            m_extExeNote.Text = "Running " + Path.GetFileName(exe) + " in " + prefix + "...";
            try
            {
                int code = await Task.Run(() => Proton.RunAndWait(m_steam, tool, prefix, exe, null, Path.GetDirectoryName(exe)));
                m_extExeNote.Text = code == 0
                    ? Path.GetFileName(exe) + " finished."
                    : code == 53
                        ? Path.GetFileName(exe) + " exited with code 53 (missing Windows DLL, e.g. VB6/VC++ runtime)."
                        : Path.GetFileName(exe) + " exited with code " + code + ".";
                m_extExeNote.Foreground = code == 0 ? Ui.Success : Ui.Warning;
                RefreshHome();
            }
            catch (Exception e)
            {
                m_extExeNote.Text = e.Message;
                m_extExeNote.Foreground = Ui.Danger;
            }
            finally
            {
                m_busy = false;
                m_runExeButton.IsEnabled = true;
                m_installButton.IsEnabled = true;
            }
        }

        // ---- Mods (Card Grid) ----

        sealed class ModCard : Border
        {
            readonly TextBlock m_statusText;
            readonly Border m_statusPill;
            readonly Button m_download, m_install, m_remove;

            public ModPack Pack { get; }

            public ModCard(ModPack pack, Action<ModPack> onDownload, Func<ModPack, Task> onInstall, Func<ModPack, Task> onRemove)
            {
                Pack = pack;
                Classes.Add("card");
                Padding = new Thickness(16);

                TextBlock title = Ui.Text(pack.Name, "card-title");
                title.VerticalAlignment = VerticalAlignment.Center;
                m_statusPill = Ui.StatusPill(out m_statusText, "Available", "Surface3Brush", "TextSecondaryBrush");

                Grid head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
                head.Children.Add(title);
                Grid.SetColumn(m_statusPill, 1);
                head.Children.Add(m_statusPill);

                Border kindChip = new Border
                {
                    Child = Ui.Text(pack.Kind == ModKind.RimPack ? "Rim Pack" : "Car Pack", "badge"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                kindChip.Classes.Add("chip");
                TextBlock creator = Ui.Text("by " + pack.Creator, "compact-hint");
                creator.VerticalAlignment = VerticalAlignment.Center;
                StackPanel meta = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                meta.Children.Add(kindChip);
                meta.Children.Add(creator);

                TextBlock summary = Ui.Text(pack.Summary, "compact");
                TextBlock url = Ui.Text(pack.Url, "mono");
                url.TextTrimming = TextTrimming.CharacterEllipsis;
                ToolTip.SetTip(url, pack.Url);

                m_download = Ui.CompactButton("Download", false, () => onDownload(pack));
                m_install = Ui.CompactButton("Install...", true, () => _ = onInstall(pack));
                m_remove = Ui.DangerButton("Remove", true, () => _ = onRemove(pack));
                m_remove.IsVisible = false;

                StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
                actions.Children.Add(m_download);
                actions.Children.Add(m_install);
                actions.Children.Add(m_remove);

                DockPanel dock = new DockPanel { LastChildFill = true };
                StackPanel top = Ui.Stack(8, head, meta, summary, url);
                DockPanel.SetDock(actions, Dock.Bottom);
                dock.Children.Add(actions);
                dock.Children.Add(top);
                Child = dock;
            }

            public void Update(ModInstallStatus st, bool canInstall)
            {
                m_install.IsEnabled = canInstall;
                m_remove.IsEnabled = canInstall;
                if (st.Installed)
                {
                    string countLabel = Pack.Kind == ModKind.RimPack ? "asset pack" : st.InstalledCount + "/" + st.TotalCount + " cars";
                    Ui.SetPill(m_statusPill, m_statusText, "Installed · " + Math.Max(1, st.Bytes / (1024 * 1024)) + " MB (" + countLabel + ")", StatusLevel.Ok);
                    m_install.Content = "Reinstall...";
                    m_install.Classes.Set("primary", false);
                    m_remove.IsVisible = true;
                }
                else if (st.Partial)
                {
                    Ui.SetPill(m_statusPill, m_statusText, "Partial " + st.InstalledCount + "/" + st.TotalCount, StatusLevel.Warn);
                    m_install.Content = "Install...";
                    m_install.Classes.Set("primary", true);
                    m_remove.IsVisible = true;
                }
                else
                {
                    Ui.SetPill(m_statusPill, m_statusText, "Not installed", StatusLevel.Neutral);
                    m_install.Content = "Install...";
                    m_install.Classes.Set("primary", true);
                    m_remove.IsVisible = false;
                }
            }

            public void SetBusy(bool busy, bool canInstall)
            {
                m_install.IsEnabled = !busy && canInstall;
                m_remove.IsEnabled = !busy && canInstall;
            }
        }

        Control BuildMods()
        {
            StackPanel page = Page();
            page.Spacing = 14;

            Button syncServerMods = Ui.CompactButton("Sync server mods", false, SyncServerModsManual);
            syncServerMods.VerticalAlignment = VerticalAlignment.Center;
            Button openFolder = Ui.CompactButton("Open folder", false, OpenModsFolder);
            openFolder.VerticalAlignment = VerticalAlignment.Center;

            Grid head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            head.Children.Add(Ui.Stack(4,
                Ui.Text("Mods", "h1"),
                Ui.Text("Download curated car and rim packs, then select the archive here to extract cleanly into OpenProStreet's runtime MODS loader.", "subtitle")));
            StackPanel headActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Center,
            };
            headActions.Children.Add(syncServerMods);
            headActions.Children.Add(openFolder);
            Grid.SetColumn(headActions, 1);
            head.Children.Add(headActions);
            page.Children.Add(head);

            m_modsFolder = Ui.Text("", "mono");
            page.Children.Add(Ui.SourceChip(Icons.Folder, "MODS folder:", m_modsFolder));

            m_autoSyncMods = new CheckBox
            {
                Content = "Automatically install & update server mods on startup and before Play",
                IsChecked = LauncherSettings.AutoSyncServerMods,
            };
            m_autoSyncMods.IsCheckedChanged += (_, _) =>
            {
                LauncherSettings.AutoSyncServerMods = m_autoSyncMods.IsChecked ?? true;
            };
            page.Children.Add(m_autoSyncMods);

            m_modCards.Clear();
            foreach (ModPack pack in Mods.Catalog)
                m_modCards.Add(new ModCard(pack, OpenModPage, InstallMod, RemoveMod));
            page.Children.Add(TwoColumnGrid(m_modCards.Cast<Control>().ToArray()));

            m_serverModsList = new StackPanel { Spacing = 8 };
            page.Children.Add(Ui.SectionCard("Server & SDK Mods", Icons.Package,
                Ui.Text("Installed in OpenProStreetMods/. Managed server mods update automatically when Auto-Install is on in the panel.", "compact"),
                m_serverModsList));

            m_modsProgress = new ProgressBar { Minimum = 0, Maximum = 1, IsIndeterminate = true, IsVisible = false };
            m_modsNote = Ui.Text("", "compact");
            page.Children.Add(Ui.Stack(8, m_modsProgress, m_modsNote));
            return ScrollablePage(page);
        }

        void RefreshMods()
        {
            if (m_autoSyncMods != null) m_autoSyncMods.IsChecked = LauncherSettings.AutoSyncServerMods;
            string target = Mods.DefaultInstallDir(m_gameDir);
            bool canInstall = !string.IsNullOrEmpty(target);
            m_modsFolder.Text = canInstall ? target : "Set up or choose your game folder on Dashboard first";
            ToolTip.SetTip(m_modsFolder, target ?? "");
            foreach (ModCard card in m_modCards)
                card.Update(Mods.StatusOf(card.Pack, m_gameDir), !m_busy && canInstall);

            if (m_serverModsList == null) return;
            m_serverModsList.Children.Clear();
            List<InstalledSdkMod> sdkMods = ServerMods.InstalledSdkMods(m_gameDir);
            if (sdkMods.Count == 0)
            {
                m_serverModsList.Children.Add(Ui.Text(
                    Game.IsGameDir(m_gameDir)
                        ? "No SDK mods installed in OpenProStreetMods/ yet."
                        : "Choose or install your game folder on Dashboard first.",
                    "compact"));
                return;
            }

            foreach (InstalledSdkMod mod in sdkMods)
            {
                Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2, 0, 2) };
                string meta = string.IsNullOrEmpty(mod.Version)
                    ? mod.Folder
                    : $"v{mod.Version} · {mod.Folder}";
                row.Children.Add(Ui.Stack(2,
                    Ui.Text(mod.Name, "body"),
                    Ui.Text(meta, "mono")));

                Border pill = Ui.StatusPill(out TextBlock pillText, mod.IsManaged ? "Server" : "Local", "Surface3Brush", "TextSecondaryBrush");
                Ui.SetPill(pill, pillText, mod.IsManaged ? "Server" : "Local", mod.IsManaged ? StatusLevel.Ok : StatusLevel.Neutral);
                Grid.SetColumn(pill, 1);
                row.Children.Add(pill);
                m_serverModsList.Children.Add(row);
            }
        }

        void OpenModPage(ModPack pack) => OpenExternal(pack.Url);

        async Task SyncServerModsAsync(bool respectToggle)
        {
            if (!Game.IsGameDir(m_gameDir)) return;
            if (respectToggle && !LauncherSettings.AutoSyncServerMods) return;
            if (m_activeModSync != null)
            {
                await m_activeModSync;
                return;
            }

            async Task RunSync()
            {
                m_syncingMods = true;
                m_play.IsEnabled = false;
                m_steamPlay.IsEnabled = false;
                SetStatus("Synchronizing mods with server...");
                SetFooterProgress(true, -1);
                UpdateFooterVisibility();
                try
                {
                    ClientSettings cs = ClientSettings.Load(ClientSettings.PathIn(m_gameDir));
                    ServerModSyncResult res = await Task.Run(() => ServerMods.Sync(
                        m_gameDir,
                        cs,
                        msg => Dispatcher.UIThread.Post(() => SetStatus("Synchronizing mods with server: " + msg)),
                        p => Dispatcher.UIThread.Post(() => SetFooterProgress(true, p))));
                    if (res.Installed > 0 || res.Updated > 0 || res.Removed > 0)
                        SetStatus(res.Summary);
                    else
                        SetStatus("Ready to launch");
                }
                catch (Exception ex)
                {
                    // Non-fatal: still let the user launch offline or if the server HTTP port is unreachable.
                    SetStatus("Server mod sync skipped: " + ex.Message);
                }
                finally
                {
                    m_syncingMods = false;
                    m_activeModSync = null;
                    SetFooterProgress(false);
                    RefreshHome();
                    if (m_page.Content == m_modsPage) RefreshMods();
                }
            }

            m_activeModSync = RunSync();
            await m_activeModSync;
        }

        async void SyncServerModsManual()
        {
            if (string.IsNullOrEmpty(m_gameDir))
            {
                await Dialog.Show(this, "No game folder", "Choose or install Need for Speed: ProStreet first.");
                return;
            }
            m_modsProgress.IsVisible = true;
            m_modsProgress.IsIndeterminate = true;
            m_modsNote.Text = "Synchronizing mods with server...";
            try
            {
                ClientSettings cs = ClientSettings.Load(ClientSettings.PathIn(m_gameDir));
                ServerModSyncResult res = await Task.Run(() => ServerMods.Sync(
                    m_gameDir,
                    cs,
                    msg => Dispatcher.UIThread.Post(() => m_modsNote.Text = msg),
                    p => Dispatcher.UIThread.Post(() =>
                    {
                        if (p < 0) m_modsProgress.IsIndeterminate = true;
                        else { m_modsProgress.IsIndeterminate = false; m_modsProgress.Value = Math.Clamp(p, 0.0, 1.0); }
                    })));
                m_modsNote.Text = res.Summary;
            }
            catch (Exception ex)
            {
                m_modsNote.Text = "Failed to sync server mods: " + ex.Message;
            }
            finally
            {
                m_modsProgress.IsVisible = false;
                m_modsProgress.IsIndeterminate = true;
                RefreshMods();
            }
        }

        async void OpenModsFolder()
        {
            string dir = Mods.DefaultInstallDir(m_gameDir);
            if (string.IsNullOrEmpty(dir))
            {
                await Dialog.Show(this, "No mods folder yet", "Choose or install Need for Speed: ProStreet first so the launcher knows where to place MODS.");
                return;
            }
            try
            {
                Directory.CreateDirectory(dir);
                OpenExternal(dir);
            }
            catch (Exception e)
            {
                await Dialog.Show(this, "Couldn't open folder", e.Message);
            }
        }

        async void OpenExternal(string target)
        {
            try
            {
                if (OperatingSystem.IsWindows())
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
                }
                else
                {
                    var psi = new System.Diagnostics.ProcessStartInfo("xdg-open") { UseShellExecute = false };
                    psi.ArgumentList.Add(target);
                    System.Diagnostics.Process.Start(psi);
                }
            }
            catch (Exception e)
            {
                await Dialog.Show(this, "Couldn't open link", e.Message);
            }
        }

        async Task InstallMod(ModPack pack)
        {
            if (m_busy) return;
            string targetDir = Mods.DefaultInstallDir(m_gameDir);
            if (string.IsNullOrEmpty(targetDir))
            {
                await Dialog.Show(this, "No mods folder yet", "Choose or install the game first before installing mods.");
                return;
            }

            string archive = await PickFile(pack.Name + " archive", "*.zip", "*.rar", "*.7z", "*.ZIP", "*.RAR", "*.7Z");
            if (archive == null) return;

            m_busy = true;
            foreach (ModCard card in m_modCards) card.SetBusy(true, false);
            m_modsProgress.IsVisible = true;
            m_modsNote.Foreground = Ui.Idle;
            m_modsNote.Text = "Preparing " + pack.Name + "...";

            try
            {
                await Task.Run(() => Mods.Install(pack, archive, targetDir, msg =>
                    Dispatcher.UIThread.Post(() => m_modsNote.Text = msg)));
                m_modsNote.Foreground = Ui.Success;
                m_modsNote.Text = pack.Name + " installed cleanly into " + targetDir + ".";
            }
            catch (ModLinkException ex)
            {
                m_modsNote.Foreground = Ui.Warning;
                m_modsNote.Text = "Archive contains an external download link.";
                if (await Dialog.Ask(this, "Download full archive first", ex.Message + "\n\n" + ex.Url, "Open link", "Cancel"))
                    OpenExternal(ex.Url);
            }
            catch (Exception e)
            {
                m_modsNote.Foreground = Ui.Danger;
                m_modsNote.Text = "Failed: " + e.Message;
                await Dialog.Show(this, "Couldn't install " + pack.Name, e.Message);
            }
            finally
            {
                m_busy = false;
                m_modsProgress.IsVisible = false;
                RefreshMods();
            }
        }

        async Task RemoveMod(ModPack pack)
        {
            if (m_busy) return;
            if (!await Dialog.Ask(this, "Remove " + pack.Name, "Delete the extracted " + pack.Name + " files from OpenProStreet's MODS folder? Vanilla game files stay untouched.", "Remove", "Cancel", true))
                return;

            m_busy = true;
            foreach (ModCard card in m_modCards) card.SetBusy(true, false);
            m_modsProgress.IsVisible = true;
            m_modsNote.Foreground = Ui.Idle;
            m_modsNote.Text = "Removing " + pack.Name + "...";
            try
            {
                await Task.Run(() => Mods.Remove(pack, m_gameDir));
                m_modsNote.Foreground = Ui.Success;
                m_modsNote.Text = pack.Name + " removed.";
            }
            catch (Exception e)
            {
                m_modsNote.Foreground = Ui.Danger;
                m_modsNote.Text = "Failed: " + e.Message;
                await Dialog.Show(this, "Couldn't remove " + pack.Name, e.Message);
            }
            finally
            {
                m_busy = false;
                m_modsProgress.IsVisible = false;
                RefreshMods();
            }
        }

        // ---- Settings (Categorized Studio Layout) ----

        Control BuildSettings()
        {
            m_catButtons.Clear();
            m_catPanels.Clear();
            m_catNeedsGame.Clear();

            StackPanel railList = new StackPanel { Spacing = 3 };
            void AddCategory(string label, string iconData, Control panel, bool needsGame)
            {
                int index = m_catPanels.Count;
                StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9 };
                content.Children.Add(Ui.Icon(iconData, 15, "TextSecondaryBrush"));
                content.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });

                Button btn = new Button { Content = content };
                btn.Classes.Add("subnav");
                btn.Click += (s, e) => SelectSettingsCategory(index);

                m_catButtons.Add(btn);
                m_catPanels.Add(panel);
                m_catNeedsGame.Add(needsGame);
                railList.Children.Add(btn);
                panel.IsVisible = false;
            }

            // 1. Online & Account
            m_autoLogin = new CheckBox { Content = "Log in automatically when opening OpenProStreet" };
            m_username = new TextBox { Watermark = "OpenProStreet username" };
            m_password = new TextBox { Watermark = "Password", PasswordChar = '•' };
            m_autoLogin.IsCheckedChanged += (s, e) => m_username.IsEnabled = m_password.IsEnabled = m_autoLogin.IsChecked == true;
            Grid accountGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
            accountGrid.Children.Add(Ui.Stack(5, Ui.Text("Username", "field-label"), m_username));
            Control passField = Ui.Stack(5, Ui.Text("Password", "field-label"), m_password);
            Grid.SetColumn(passField, 2);
            accountGrid.Children.Add(passField);
            TextBlock accountHint = Ui.Text(OperatingSystem.IsWindows()
                ? "Encrypted with Windows DPAPI for your Windows user."
                : "Saved in scripts/OpenProStreetClient.ini in your game folder.", "compact-hint");

            m_serverMode = new SegmentedControl(new[] { "OpenProStreet (" + ClientSettings.DefaultAddress + ")", "Custom server", "Local LAN" });
            m_serverMode.SelectionChanged += _ => UpdateServerInputs();
            m_useEaNation = new CheckBox { Content = "Use EA Nation online mode (friends, ranked matchmaking, leaderboards)" };
            m_useEaNation.IsCheckedChanged += (s, e) => UpdateServerInputs();

            m_address = new TextBox { Watermark = "play.example.com" };
            m_port = new TextBox { Watermark = ClientSettings.DefaultPort.ToString() };
            m_eaNationPort = new TextBox { Watermark = ClientSettings.DefaultEaNationPort.ToString() };
            m_eaNationHttpPort = new TextBox { Watermark = ClientSettings.DefaultEaNationHttpPort.ToString() };

            Grid customTop = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,130") };
            customTop.Children.Add(Ui.Stack(5, Ui.Text("Server address", "field-label"), m_address));
            Control udpWrap = Ui.Stack(5, Ui.Text("UDP port", "field-label"), m_port);
            Grid.SetColumn(udpWrap, 2);
            customTop.Children.Add(udpWrap);

            Grid customBottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,10,*") };
            customBottom.Children.Add(Ui.Stack(5, Ui.Text("FESL TCP port", "field-label"), m_eaNationPort));
            Control httpWrap = Ui.Stack(5, Ui.Text("HTTP port", "field-label"), m_eaNationHttpPort);
            Grid.SetColumn(httpWrap, 2);
            customBottom.Children.Add(httpWrap);

            m_customServerPanel = Ui.Stack(10, customTop, customBottom);

            m_discordInvites = new CheckBox { Content = "Allow Discord Rich Presence invites (Join / Ask to Join)" };
            Border onlineCat = SettingsCategoryStack(
                Ui.SectionCard("Account & Auto-Login", Icons.User, m_autoLogin, accountGrid, accountHint),
                Ui.SectionCard("Server & EA Nation", Icons.Wifi, m_serverMode, m_useEaNation, m_customServerPanel),
                Ui.SectionCard("Discord Rich Presence", Icons.MessageSquare, m_discordInvites,
                    Ui.Text("Lets Discord friends join your Race Day or ask to join. Turn off for view-only presence.", "compact-hint")));
            AddCategory("Online & Account", Icons.Wifi, onlineCat, true);

            // 2. Gameplay & Driving
            m_tank = new CheckBox { Content = "No tank slapper (prevents high-speed weaving)" };
            m_speed = new CheckBox { Content = "No speed limiter (engine & gearing determine top speed)" };
            Border gameplayCat = SettingsCategoryStack(
                Ui.SectionCard("Car Physics Fixes", Icons.Wrench, TwoColumnGrid(m_tank, m_speed)),
                BuildGearboxSection(),
                BuildCameraSection());
            AddCategory("Gameplay & Driving", Icons.Gauge, gameplayCat, true);

            // 3. Display & Visuals
            m_borderless = new CheckBox { Content = "Borderless fullscreen window" };
            m_vibration = new CheckBox { Content = "Disable camera vibration" };
            m_uncap = new CheckBox { Content = "Uncap race framerate (removes 30 fps lock)" };
            m_console = new CheckBox { Content = "Show debug console window" };
            Border displayCat = SettingsCategoryStack(
                Ui.SectionCard("Window & Performance", Icons.Monitor, TwoColumnGrid(m_borderless, m_uncap, m_vibration, m_console)),
                BuildAtmosphereSection());
            AddCategory("Display & Visuals", Icons.Monitor, displayCat, true);

            // 4. Overlay & HUD
            Border overlayCat = SettingsCategoryStack(BuildOverlaySection());
            AddCategory("Overlay & HUD", Icons.Layers, overlayCat, true);

            // 5. Updates & Channel
            Border updatesCat = OperatingSystem.IsWindows()
                ? SettingsCategoryStack(BuildUpdateBranchSection(), BuildLauncherInstallSection())
                : SettingsCategoryStack(BuildUpdateBranchSection());
            AddCategory("Updates & Channel", Icons.GitBranch, updatesCat, false);

            // 6. Appearance & Debug
            m_settingsTheme = new SegmentedControl(new[] { "Dark", "Light", "System" }, ThemeIndex(LauncherSettings.Theme));
            m_settingsTheme.SelectionChanged += idx => SetLauncherTheme(IndexTheme(idx));
            Border themeCard = Ui.SectionCard("Launcher Theme", Icons.Palette,
                Ui.Text("Choose Dark studio theme, Light theme, or follow your operating system setting.", "compact"),
                m_settingsTheme);

            m_verbose = new CheckBox { Content = "Detailed client log ([Log] Verbose)" };
            m_colour = new CheckBox { Content = "Coloured console output" };
            m_dumpEvents = new CheckBox { Content = "Dump event_catalog.json (for server admins)" };
            Border debugCard = Ui.SectionCard("Logging & Developer Tools", Icons.Terminal,
                TwoColumnGrid(m_verbose, m_colour, m_dumpEvents));

            Border appearanceCat = SettingsCategoryStack(themeCard, debugCard, BuildDiagnosticsSection());
            AddCategory("Appearance & Debug", Icons.Palette, appearanceCat, false);

            // Left category rail
            TextBlock catHeading = Ui.Micro("Settings");
            catHeading.Margin = new Thickness(10, 0, 0, 8);
            StackPanel railWrap = Ui.Stack(2, catHeading, railList);
            Border rail = new Border
            {
                Child = railWrap,
                Padding = new Thickness(12, 20, 12, 16),
                BorderThickness = new Thickness(0, 0, 1, 0),
            };
            Ui.Bind(rail, Border.BackgroundProperty, "BackgroundBrush");
            Ui.Bind(rail, Border.BorderBrushProperty, "DividerBrush");

            // Empty banner when game folder isn't set yet (shown in game-INI categories, never blocks non-game tabs)
            m_settingsNoGameBanner = Ui.EmptyStateCard(
                Icons.Folder,
                "Game folder needed for client settings",
                "Select your Need for Speed: ProStreet folder to edit scripts/OpenProStreetClient.ini and game fixes.",
                "Choose game folder",
                () => _ = ChooseFolder());
            m_settingsNoGameBanner.Margin = new Thickness(0, 0, 0, 16);
            m_settingsNoGameBanner.IsVisible = false;

            StackPanel contentHost = new StackPanel { Margin = new Thickness(28, 22, 28, 28), Spacing = 0 };
            contentHost.Children.Add(m_settingsNoGameBanner);
            StackPanel panelStack = new StackPanel { Spacing = 0 };
            foreach (Control p in m_catPanels) panelStack.Children.Add(p);
            m_settingsGameContent = panelStack;
            contentHost.Children.Add(panelStack);

            // Bottom pinned footer (Defaults + Save)
            m_settingsNote = Ui.Text("", "compact");
            m_settingsNote.VerticalAlignment = VerticalAlignment.Center;
            Button defaults = Ui.Button("Defaults", false, () =>
            {
                ClientSettings d = new ClientSettings { AutoLogin = m_autoLogin.IsChecked == true, Username = m_username.Text ?? "", Password = m_password.Text ?? "" };
                ShowSettings(d);
                m_settingsNote.Text = "Defaults loaded. Click Save to apply.";
            });
            Button save = Ui.Button("Save", true, async () => await SaveSettings());
            defaults.MinWidth = 88;
            save.MinWidth = 88;
            Grid buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,10,Auto"), HorizontalAlignment = HorizontalAlignment.Right };
            buttons.Children.Add(defaults);
            Grid.SetColumn(save, 2);
            buttons.Children.Add(save);

            Grid footerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(28, 12, 28, 12) };
            footerGrid.Children.Add(m_settingsNote);
            Grid.SetColumn(buttons, 1);
            footerGrid.Children.Add(buttons);

            Border settingsFooter = new Border { Child = footerGrid, BorderThickness = new Thickness(0, 1, 0, 0) };
            Ui.Bind(settingsFooter, Border.BackgroundProperty, "Surface1Brush");
            Ui.Bind(settingsFooter, Border.BorderBrushProperty, "DividerBrush");

            DockPanel rightPane = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(settingsFooter, Dock.Bottom);
            rightPane.Children.Add(settingsFooter);
            rightPane.Children.Add(ScrollablePage(contentHost));

            Grid layout = new Grid { ColumnDefinitions = new ColumnDefinitions("204,*") };
            layout.Children.Add(rail);
            Grid.SetColumn(rightPane, 1);
            layout.Children.Add(rightPane);

            SelectSettingsCategory(0);
            return layout;
        }

        static Border SettingsCategoryStack(params Control[] cards)
        {
            StackPanel stack = new StackPanel { Spacing = 16 };
            foreach (Control c in cards) stack.Children.Add(c);
            return new Border { Child = stack };
        }

        void SelectSettingsCategory(int index)
        {
            m_activeSettingsCat = Math.Clamp(index, 0, m_catPanels.Count - 1);
            for (int i = 0; i < m_catPanels.Count; i++)
            {
                bool active = i == m_activeSettingsCat;
                m_catPanels[i].IsVisible = active;
                m_catButtons[i].Classes.Set("active", active);
            }
            UpdateSettingsEmptyState();
        }

        void UpdateSettingsEmptyState()
        {
            if (m_settingsNoGameBanner == null) return;
            bool have = Game.IsGameDir(m_gameDir);
            bool needsGame = m_activeSettingsCat < m_catNeedsGame.Count && m_catNeedsGame[m_activeSettingsCat];
            m_settingsNoGameBanner.IsVisible = !have && needsGame;
            m_catPanels[m_activeSettingsCat].IsEnabled = have || !needsGame;
        }

        Control BuildLauncherInstallSection()
        {
            m_installText = Ui.Text("", "compact");
            m_installButton2 = Ui.CompactButton("Install", false, async () => await InstallLauncher());
            m_uninstallButton = Ui.DangerButton("Uninstall", true, async () => await UninstallLauncher());
            StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 4, 0, 0) };
            buttons.Children.Add(m_installButton2);
            buttons.Children.Add(m_uninstallButton);
            return Ui.SectionCard("Launcher Installation", Icons.Download, m_installText, buttons);
        }

        void ShowInstallState()
        {
            if (m_installText == null) return;
            bool have = Game.IsGameDir(m_gameDir);
            bool installed = have && WindowsInstall.IsInstalled(m_gameDir);
            bool running = installed && WindowsInstall.IsRunningInstalled(m_gameDir);
            if (!have) m_installText.Text = "Set up the game folder first.";
            else if (running) m_installText.Text = "Installed in " + WindowsInstall.InstallDir(m_gameDir) + ", with a Start menu shortcut.";
            else if (installed) m_installText.Text = "Installed in " + WindowsInstall.InstallDir(m_gameDir) + ". Click Replace to update it with this executable.";
            else m_installText.Text = "Install the launcher inside " + WindowsInstall.DirName + " with a Start menu entry and automatic self-updates.";
            m_installButton2.Content = installed && !running ? "Replace" : "Install";
            m_installButton2.IsVisible = !running;
            m_installButton2.IsEnabled = have;
            m_uninstallButton.IsVisible = installed;
        }

        async Task InstallLauncher()
        {
            if (!Game.IsGameDir(m_gameDir) || !await EnsureWritable()) return;
            try
            {
                await Task.Run(() => WindowsInstall.Install(m_gameDir));
                LauncherSettings.GameDir = m_gameDir;
            }
            catch (Exception e)
            {
                await Dialog.Show(this, "Couldn't install the launcher", e.Message);
                return;
            }
            ShowInstallState();
            string exe = WindowsInstall.InstalledExe(m_gameDir);
            if (!await Dialog.Ask(this, "Launcher installed", "Installed in " + WindowsInstall.InstallDir(m_gameDir) + ", and added to the Start menu as \"OpenProStreet Launcher\". Start the installed launcher now? This one closes, and you can delete it.", "Start it", "Later"))
                return;
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = WindowsInstall.InstallDir(m_gameDir) };
                info.ArgumentList.Add("-gamedir");
                info.ArgumentList.Add(m_gameDir);
                System.Diagnostics.Process.Start(info);
                Close();
            }
            catch (Exception e) { await Dialog.Show(this, "Couldn't start the installed launcher", e.Message); }
        }

        async Task UninstallLauncher()
        {
            if (!Game.IsGameDir(m_gameDir) || !await EnsureWritable()) return;
            bool running = WindowsInstall.IsRunningInstalled(m_gameDir);
            if (!await Dialog.Ask(this, "Uninstall the launcher", "This removes " + WindowsInstall.InstallDir(m_gameDir) + " and the Start menu entry. The game, the client and your settings stay." +
                                  (running ? " This launcher closes afterwards; to use it again, run a downloaded OpenProStreetLauncher.exe." : ""), "Uninstall", "Cancel", true))
                return;
            try
            {
                await Task.Run(() => WindowsInstall.Uninstall(m_gameDir));
            }
            catch (Exception e)
            {
                await Dialog.Show(this, "Couldn't uninstall the launcher", e.Message);
                return;
            }
            if (running)
            {
                Close();
                return;
            }
            ShowInstallState();
            m_settingsNote.Text = "The launcher is uninstalled.";
        }

        static Control SliderRow(string label, Slider slider, string unit)
        {
            TextBlock name = Ui.Text(label, "compact");
            name.VerticalAlignment = VerticalAlignment.Center;
            TextBlock value = Ui.Text("", "mono");
            value.VerticalAlignment = VerticalAlignment.Center;
            value.TextAlignment = TextAlignment.Right;
            value.Width = 52;
            slider.TickFrequency = 1;
            slider.IsSnapToTickEnabled = true;
            slider.Margin = new Thickness(12, 0, 8, 0);
            void Show() => value.Text = ((int)Math.Round(slider.Value)) + unit;
            slider.PropertyChanged += (s, e) => { if (e.Property == Slider.ValueProperty) Show(); };
            Show();
            Grid g = new Grid { ColumnDefinitions = new ColumnDefinitions("210,*,Auto") };
            g.Children.Add(name);
            Grid.SetColumn(slider, 1);
            g.Children.Add(slider);
            Grid.SetColumn(value, 2);
            g.Children.Add(value);
            return g;
        }

        Control BuildGearboxSection()
        {
            m_reshifted = new CheckBox { Content = "Enable ReShifted dynamic automatic gearbox" };
            m_shiftStyle = new SegmentedControl(new[] { "Adaptive", "Classic" });
            m_shiftStyle.SelectionChanged += _ => UpdateGearboxVisibility();
            m_shiftMemory = new CheckBox { Content = "Remember recent hard driving" };
            m_shiftCoast = new CheckBox { Content = "Coast downshift off throttle" };
            m_shiftQuick = new CheckBox { Content = "Quicker shifts when driving hard" };
            m_shiftSkip = new CheckBox { Content = "Kickdown can skip gears" };
            m_shiftIndicator = new CheckBox { Content = "Show ECO / SPORT HUD indicator" };

            m_shortShift = new Slider { Minimum = 10, Maximum = 55 };
            m_sportShift = new Slider { Minimum = 88, Maximum = 99 };
            m_ecoThrottle = new Slider { Minimum = 0, Maximum = 80 };
            m_sportThrottle = new Slider { Minimum = 10, Maximum = 100 };
            m_quickShiftTime = new Slider { Minimum = 30, Maximum = 100 };
            m_ecoThrottle.PropertyChanged += (s, e) =>
            {
                if (e.Property == Slider.ValueProperty && m_sportThrottle.Value < m_ecoThrottle.Value + 10) m_sportThrottle.Value = m_ecoThrottle.Value + 10;
            };
            m_sportThrottle.PropertyChanged += (s, e) =>
            {
                if (e.Property == Slider.ValueProperty && m_ecoThrottle.Value > m_sportThrottle.Value - 10) m_ecoThrottle.Value = Math.Max(0, m_sportThrottle.Value - 10);
            };

            m_quickShiftTimeRow = SliderRow("Hard-driving shift time", m_quickShiftTime, "%");
            m_shiftAdaptiveOptions = Ui.Stack(8,
                TwoColumnGrid(m_shiftMemory, m_shiftCoast, m_shiftSkip, m_shiftQuick),
                m_quickShiftTimeRow);

            m_shiftOptions = Ui.Stack(12,
                Ui.Stack(5, Ui.Text("Shift style", "field-label"), m_shiftStyle),
                m_shiftAdaptiveOptions,
                m_shiftIndicator,
                Ui.HorizontalRule(),
                SliderRow("Gentle shift point", m_shortShift, "%"),
                SliderRow("Sport redline safety", m_sportShift, "%"),
                SliderRow("Eco throttle ceiling", m_ecoThrottle, "%"),
                SliderRow("Sport throttle threshold", m_sportThrottle, "%"));

            m_reshifted.IsCheckedChanged += (s, e) => UpdateGearboxVisibility();
            return Ui.SectionCard("ReShifted Automatic Gearbox", Icons.Gauge, m_reshifted, m_shiftOptions);
        }

        static readonly string[] OverlayPositions = { "TopLeft", "TopRight", "BottomLeft", "BottomRight" };
        static readonly string[] OverlayHotkeys =
        {
            "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
            "Tab", "Insert", "Home", "End", "Delete", "PageUp", "PageDown"
        };

        static Control ComboField(string label, ComboBox combo)
        {
            combo.HorizontalAlignment = HorizontalAlignment.Stretch;
            return Ui.Stack(5, Ui.Text(label, "field-label"), combo);
        }

        static void SelectComboValue(ComboBox combo, string value, string[] defaults)
        {
            List<string> items = new List<string>(defaults);
            string trimmed = (value ?? "").Trim();
            string matched = items.FirstOrDefault(x => string.Equals(x, trimmed, StringComparison.OrdinalIgnoreCase));
            if (matched == null && trimmed.Length > 0)
            {
                items.Add(trimmed);
                matched = trimmed;
            }
            combo.ItemsSource = items;
            combo.SelectedItem = matched ?? items[0];
        }

        static string SelectedComboValue(ComboBox combo, string fallback) => (combo.SelectedItem as string) ?? fallback;

        Control BuildOverlaySection()
        {
            m_overlay = new CheckBox { Content = "Enable in-game overlay (standings, notifications, F4 menu)" };
            m_notifications = new CheckBox { Content = "Race notifications & XP popups" };
            m_overlayLobbyCars = new CheckBox { Content = "Lobby drivers & selected cars" };
            m_overlayPaceBar = new CheckBox { Content = "Live race pace bar" };
            m_scoreboard = new CheckBox { Content = "Live scoreboard on hold" };
            m_overlayPing = new CheckBox { Content = "Server & player ping (ms)" };
            m_overlayChat = new CheckBox { Content = "In-game room chat messages" };
            m_overlayScale = new Slider { Minimum = 50, Maximum = 200 };
            m_overlayPosition = new ComboBox();
            m_overlayToggleKey = new ComboBox();
            m_overlayScoreboardKey = new ComboBox();
            m_overlaySettingsKey = new ComboBox();

            m_overlayOptions = Ui.Stack(12,
                TwoColumnGrid(m_notifications, m_overlayLobbyCars, m_overlayPaceBar, m_scoreboard, m_overlayPing, m_overlayChat),
                Ui.HorizontalRule(),
                SliderRow("Overlay scale", m_overlayScale, "%"),
                TwoColumnGrid(
                    ComboField("Corner position", m_overlayPosition),
                    ComboField("Toggle HUD hotkey", m_overlayToggleKey),
                    ComboField("Scoreboard hotkey", m_overlayScoreboardKey),
                    ComboField("Settings menu hotkey", m_overlaySettingsKey)));

            m_overlay.IsCheckedChanged += (s, e) => m_overlayOptions.IsVisible = m_overlay.IsChecked == true;
            return Ui.SectionCard("HUD Overlay & Hotkeys", Icons.Layers, m_overlay, m_overlayOptions);
        }

        Control BuildAtmosphereSection()
        {
            m_atmosphere = new CheckBox { Content = "Enable day, dusk and night sky & shader presets (F8 / F9 in game)" };
            m_atmosphereLook = new SegmentedControl(new[] { "Day", "Dusk", "Night" });
            m_atmosphereOptions = Ui.Stack(5, Ui.Text("Starting preset", "field-label"), m_atmosphereLook);
            m_atmosphere.IsCheckedChanged += (s, e) => m_atmosphereOptions.IsVisible = m_atmosphere.IsChecked == true;
            return Ui.SectionCard("Atmosphere & Sky", Icons.Sun, m_atmosphere, m_atmosphereOptions);
        }

        Control BuildCameraSection()
        {
            m_rightStickOrbit = new CheckBox { Content = "Enable right-stick camera orbit around the car (controller)" };
            m_orbitBlockShift = new CheckBox { Content = "Block automatic shifts while orbiting" };
            m_orbitInvertX = new CheckBox { Content = "Invert horizontal orbit (X)" };
            m_orbitInvertY = new CheckBox { Content = "Invert vertical orbit (Y)" };
            m_orbitDeadzone = new Slider { Minimum = 5, Maximum = 90 };
            m_orbitSnapTime = new Slider { Minimum = 0, Maximum = 1000 };
            m_orbitBackTime = new Slider { Minimum = 0, Maximum = 5000 };

            m_cameraOptions = Ui.Stack(10,
                TwoColumnGrid(m_orbitBlockShift, m_orbitInvertX, m_orbitInvertY),
                SliderRow("Stick deadzone", m_orbitDeadzone, "%"),
                SliderRow("Snap delay", m_orbitSnapTime, " ms"),
                SliderRow("Return speed", m_orbitBackTime, " ms"));
            m_rightStickOrbit.IsCheckedChanged += (s, e) => m_cameraOptions.IsVisible = m_rightStickOrbit.IsChecked == true;
            return Ui.SectionCard("Controller Camera Orbit", Icons.Camera, m_rightStickOrbit, m_cameraOptions);
        }

        Control BuildUpdateBranchSection()
        {
            TextBlock desc = Ui.Text("Select which OneDev branch OpenProStreetClient updates come from. Leave on \"master\" for stable releases.", "compact");
            m_clientBranch = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            m_clientBranch.ItemTemplate = new FuncDataTemplate<string>((branch, _) =>
            {
                StackPanel line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
                line.Children.Add(new TextBlock { Text = branch, VerticalAlignment = VerticalAlignment.Center });
                string meta = branch != null && m_branchBuilds.TryGetValue(branch, out BranchBuild b) ? b.Describe() : "";
                if (meta.Length > 0)
                {
                    TextBlock detail = Ui.Text(meta, "compact-hint");
                    detail.VerticalAlignment = VerticalAlignment.Center;
                    line.Children.Add(detail);
                }
                return line;
            });
            m_clientBranch.SelectionChanged += (s, e) => ShowSelectedBranchBuild();
            m_clientBranchCustom = new TextBox { Watermark = "Or enter a custom branch name (optional)" };
            m_clientBranchNote = Ui.Text("", "compact");

            Button refreshBtn = Ui.CompactButton("Refresh", false, async () => await RefreshClientBranches());
            Button switchBtn = Ui.CompactButton("Apply branch", true, async () => await ApplySelectedBranch());
            Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto,8,Auto") };
            row.Children.Add(m_clientBranch);
            Grid.SetColumn(refreshBtn, 2);
            Grid.SetColumn(switchBtn, 4);
            row.Children.Add(refreshBtn);
            row.Children.Add(switchBtn);
            return Ui.SectionCard("Client Update Branch", Icons.GitBranch, desc, row, m_clientBranchCustom, m_clientBranchNote);
        }

        string ResolveSelectedBranch()
        {
            string custom = (m_clientBranchCustom?.Text ?? "").Trim();
            if (custom.Length > 0) return custom;
            string picked = SelectedComboValue(m_clientBranch, "master");
            return string.IsNullOrWhiteSpace(picked) ? "master" : picked;
        }

        async Task RefreshClientBranches()
        {
            string current = LauncherSettings.ClientBranch;
            m_clientBranchNote.Foreground = Ui.Idle;
            m_clientBranchNote.Text = "Loading branches from OneDev...";
            try
            {
                BranchBuild[] builds = await Task.Run(Downloads.ClientBranchBuilds);
                m_branchBuilds = builds.ToDictionary(b => b.Branch, b => b, StringComparer.OrdinalIgnoreCase);
                string[] list = builds.Select(b => b.Branch).ToArray();
                SelectComboValue(m_clientBranch, current, list);
                m_clientBranchNote.Foreground = Ui.Success;
                m_clientBranchNote.Text = $"Found {list.Length} branch(es). Active: {current}" + BranchBuildSuffix(current);
            }
            catch (Exception)
            {
                SelectComboValue(m_clientBranch, current, new[] { "master" });
                m_clientBranchNote.Foreground = Ui.Warning;
                m_clientBranchNote.Text = "Couldn't load branches from OneDev. Active: " + current;
            }
        }

        string BranchBuildSuffix(string branch)
        {
            string meta = branch != null && m_branchBuilds.TryGetValue(branch, out BranchBuild b) ? b.Describe() : "";
            return meta.Length > 0 ? " (latest build: " + meta + ")" : "";
        }

        void ShowSelectedBranchBuild()
        {
            string picked = SelectedComboValue(m_clientBranch, null);
            if (picked == null || !m_branchBuilds.ContainsKey(picked)) return;
            string active = LauncherSettings.ClientBranch;
            m_clientBranchNote.Foreground = Ui.Idle;
            m_clientBranchNote.Text = string.Equals(picked, active, StringComparison.OrdinalIgnoreCase)
                ? "Active: " + active + BranchBuildSuffix(active)
                : "Selected '" + picked + "'" + BranchBuildSuffix(picked) + ". Click Apply branch to switch.";
        }

        async Task ApplySelectedBranch()
        {
            string chosen = ResolveSelectedBranch();
            LauncherSettings.ClientBranch = chosen;
            m_clientBranchCustom.Text = "";
            SelectComboValue(m_clientBranch, chosen, (m_clientBranch.ItemsSource as IEnumerable<string>)?.ToArray() ?? new[] { "master" });
            m_latest = null;
            m_latestFailed = false;
            m_updateOffered = false;
            m_clientBranchNote.Foreground = Ui.Idle;
            m_clientBranchNote.Text = "Checking builds on '" + chosen + "'...";
            RefreshHome();
            await CheckForUpdate();
            if (m_latest != null)
            {
                m_clientBranchNote.Foreground = Ui.Success;
                m_clientBranchNote.Text = "Selected '" + chosen + "' (latest: " + (m_latest.Version ?? "#" + m_latest.Number) + "). Go to Dashboard to install.";
            }
            else
            {
                m_clientBranchNote.Foreground = Ui.Warning;
                m_clientBranchNote.Text = "No successful build found yet on '" + chosen + "'.";
            }
        }

        Control BuildDiagnosticsSection()
        {
            TextBlock desc = Ui.Text("Bundles configs, logs and race telemetry into a .zip archive. Saved account passwords and identity.key are never included.", "compact");
            m_diagnosticsNote = Ui.Text("", "compact");
            m_diagnosticsNote.VerticalAlignment = VerticalAlignment.Center;
            Button bundleBtn = Ui.CompactButton("Save diagnostics bundle...", false, async () => await SaveDiagnosticsBundle());
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(bundleBtn);
            row.Children.Add(m_diagnosticsNote);
            return Ui.SectionCard("Diagnostics Bundle", Icons.LifeBuoy, desc, row);
        }

        async Task SaveDiagnosticsBundle()
        {
            var picked = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save OpenProStreet diagnostics bundle",
                SuggestedFileName = Diagnostics.DefaultFileName(),
                DefaultExtension = "zip",
                FileTypeChoices = new[] { new FilePickerFileType("ZIP archive") { Patterns = new[] { "*.zip" } } }
            });
            string path = picked?.TryGetLocalPath();
            if (string.IsNullOrEmpty(path)) return;

            m_diagnosticsNote.Foreground = Ui.Idle;
            m_diagnosticsNote.Text = "Collecting files...";
            try
            {
                DiagnosticsResult result = await Task.Run(() => Diagnostics.CreateBundle(m_gameDir, path));
                m_diagnosticsNote.Foreground = Ui.Success;
                m_diagnosticsNote.Text = $"Saved {result.FilesIncluded} file(s) to {Path.GetFileName(path)}";
            }
            catch (Exception e)
            {
                m_diagnosticsNote.Foreground = Ui.Danger;
                m_diagnosticsNote.Text = "Failed";
                await Dialog.Show(this, "Couldn't save diagnostics", e.Message);
            }
        }

        void UpdateGearboxVisibility()
        {
            m_shiftOptions.IsVisible = m_reshifted.IsChecked == true;
            m_shiftAdaptiveOptions.IsVisible = m_shiftStyle.SelectedIndex == 0;
            m_quickShiftTimeRow.IsVisible = m_shiftQuick.IsChecked == true;
        }

        void LoadSettings()
        {
            string branch = LauncherSettings.ClientBranch;
            SelectComboValue(m_clientBranch, branch, new[] { "master" });
            m_clientBranchCustom.Text = "";
            m_clientBranchNote.Foreground = Ui.Idle;
            m_clientBranchNote.Text = "Active branch: " + branch;
            _ = RefreshClientBranches();

            int themeIdx = ThemeIndex(LauncherSettings.Theme);
            if (m_settingsTheme != null) m_settingsTheme.SelectedIndex = themeIdx;
            if (m_sidebarTheme != null) m_sidebarTheme.SelectedIndex = themeIdx;

            UpdateSettingsEmptyState();
            ShowInstallState();

            bool have = Game.IsGameDir(m_gameDir);
            if (!have)
            {
                m_settingsNote.Text = "Select your game folder to edit client settings.";
                return;
            }
            string ini = ClientSettings.PathIn(m_gameDir);
            ShowSettings(ClientSettings.Load(ini));
            bool? console = ConsoleWindow.Shown(m_gameDir);
            m_console.IsChecked = console == true;
            m_console.IsEnabled = console != null;
            bool? uncapped = Framerate.Uncapped(m_gameDir);
            m_uncap.IsChecked = uncapped != false;
            m_uncap.IsEnabled = uncapped != null;
            m_settingsNote.Text = File.Exists(ini) ? "Loaded scripts/" + Game.ClientIni : "scripts/" + Game.ClientIni + " will be created on Save.";
        }

        void UpdateServerInputs()
        {
            int mode = m_serverMode.SelectedIndex; // 0 = Default, 1 = Custom, 2 = LAN
            bool isLan = mode == 2;
            bool isCustom = mode == 1;
            m_useEaNation.IsEnabled = !isLan;
            m_customServerPanel.IsVisible = isCustom;
            m_address.IsEnabled = m_port.IsEnabled = isCustom;
            m_eaNationPort.IsEnabled = m_eaNationHttpPort.IsEnabled = isCustom && m_useEaNation.IsChecked == true;
        }

        void ShowSettings(ClientSettings s)
        {
            string host = s.EaNationHost.Length > 0
                ? s.EaNationHost
                : (s.Address.Length > 0 ? s.Address : (s.UseEaNation ? ClientSettings.DefaultAddress : ""));
            bool isLan = host.Length == 0;
            bool custom = !isLan && !(string.Equals(host, ClientSettings.DefaultAddress, StringComparison.OrdinalIgnoreCase) &&
                                      s.Port == ClientSettings.DefaultPort &&
                                      s.EaNationPort == ClientSettings.DefaultEaNationPort &&
                                      s.EaNationHttpPort == ClientSettings.DefaultEaNationHttpPort);
            m_serverMode.SelectedIndex = isLan ? 2 : (custom ? 1 : 0);
            m_useEaNation.IsChecked = s.UseEaNation;
            m_address.Text = custom ? host : "";
            m_port.Text = custom && s.Port != ClientSettings.DefaultPort ? s.Port.ToString() : "";
            m_eaNationPort.Text = custom && s.EaNationPort != ClientSettings.DefaultEaNationPort ? s.EaNationPort.ToString() : "";
            m_eaNationHttpPort.Text = custom && s.EaNationHttpPort != ClientSettings.DefaultEaNationHttpPort ? s.EaNationHttpPort.ToString() : "";
            UpdateServerInputs();

            m_tank.IsChecked = s.NoTankSlapper;
            m_speed.IsChecked = s.NoSpeedLimiter;
            m_borderless.IsChecked = s.Borderless;
            m_vibration.IsChecked = s.NoCameraVibration;
            m_verbose.IsChecked = s.Verbose;
            m_colour.IsChecked = s.Colour;
            m_dumpEvents.IsChecked = s.DumpEvents;

            m_overlay.IsChecked = s.Overlay;
            m_notifications.IsChecked = s.OverlayNotifications;
            m_overlayLobbyCars.IsChecked = s.OverlayLobbyCars;
            m_overlayPaceBar.IsChecked = s.OverlayPaceBar;
            m_scoreboard.IsChecked = s.OverlayScoreboard;
            m_overlayPing.IsChecked = s.OverlayPing;
            m_overlayChat.IsChecked = s.OverlayChat;
            m_overlayScale.Value = s.OverlayScale;
            SelectComboValue(m_overlayPosition, s.OverlayPosition, OverlayPositions);
            SelectComboValue(m_overlayToggleKey, s.OverlayToggleKey, OverlayHotkeys);
            SelectComboValue(m_overlayScoreboardKey, s.OverlayScoreboardKey, OverlayHotkeys);
            SelectComboValue(m_overlaySettingsKey, s.OverlaySettingsKey, OverlayHotkeys);
            m_overlayOptions.IsVisible = s.Overlay;

            m_discordInvites.IsChecked = s.DiscordInvites;

            m_atmosphere.IsChecked = s.AtmosphereEnabled;
            m_atmosphereLook.SelectedIndex = string.Equals(s.AtmosphereStart, "Night", StringComparison.OrdinalIgnoreCase) ? 2
                : string.Equals(s.AtmosphereStart, "Dusk", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            m_atmosphereOptions.IsVisible = s.AtmosphereEnabled;

            m_rightStickOrbit.IsChecked = s.RightStickOrbit;
            m_orbitBlockShift.IsChecked = s.OrbitBlockShift;
            m_orbitInvertX.IsChecked = s.OrbitInvertX;
            m_orbitInvertY.IsChecked = s.OrbitInvertY;
            m_orbitDeadzone.Value = s.OrbitDeadzone;
            m_orbitSnapTime.Value = s.OrbitSnapTime;
            m_orbitBackTime.Value = s.OrbitBackTime;
            m_cameraOptions.IsVisible = s.RightStickOrbit;

            m_reshifted.IsChecked = s.ReShifted;
            m_shiftStyle.SelectedIndex = s.ShiftStyle == 1 ? 1 : 0;
            m_shiftMemory.IsChecked = s.SportMemory;
            m_shiftCoast.IsChecked = s.CoastDownshift;
            m_shiftQuick.IsChecked = s.QuickShift;
            m_shiftSkip.IsChecked = s.SkipGears;
            m_shiftIndicator.IsChecked = s.ShiftIndicator;
            m_shortShift.Value = s.ShortShift;
            m_sportShift.Value = s.SportShift;
            m_ecoThrottle.Value = s.EcoThrottle;
            m_sportThrottle.Value = Math.Max(s.SportThrottle, s.EcoThrottle + 10);
            m_quickShiftTime.Value = s.QuickShiftTime;
            UpdateGearboxVisibility();

            m_autoLogin.IsChecked = s.AutoLogin;
            m_username.Text = s.Username;
            m_password.Text = s.Password;
            m_username.IsEnabled = m_password.IsEnabled = s.AutoLogin;
        }

        async Task SaveSettings()
        {
            if (!Game.IsGameDir(m_gameDir))
            {
                m_settingsNote.Text = "Theme & launcher preferences are saved immediately. Select a game folder for client INI settings.";
                return;
            }
            if (!await EnsureWritable()) return;

            ClientSettings s = new ClientSettings();
            int srvMode = m_serverMode.SelectedIndex;
            if (srvMode == 2) // Local LAN
            {
                s.Address = "";
                s.UseEaNation = false;
                s.EaNationHost = "";
            }
            else
            {
                s.UseEaNation = m_useEaNation.IsChecked == true;
                s.EaNationHost = "";
                if (srvMode == 1) // Custom
                {
                    s.Address = (m_address.Text ?? "").Trim();
                    if (s.Address.Length == 0) { await Dialog.Show(this, "No address", "Enter the server's address, or pick another option."); return; }
                    string portText = (m_port.Text ?? "").Trim();
                    if (portText.Length > 0)
                    {
                        if (!int.TryParse(portText, out int port) || port < 1 || port > 65535) { await Dialog.Show(this, "Port", "The UDP port has to be a number from 1 to 65535."); return; }
                        s.Port = port;
                    }
                    string feslText = (m_eaNationPort.Text ?? "").Trim();
                    if (feslText.Length > 0)
                    {
                        if (!int.TryParse(feslText, out int feslPort) || feslPort < 1 || feslPort > 65535) { await Dialog.Show(this, "FESL TCP port", "The FESL TCP port has to be a number from 1 to 65535."); return; }
                        s.EaNationPort = feslPort;
                    }
                    string httpText = (m_eaNationHttpPort.Text ?? "").Trim();
                    if (httpText.Length > 0)
                    {
                        if (!int.TryParse(httpText, out int httpPort) || httpPort < 1 || httpPort > 65535) { await Dialog.Show(this, "HTTP port", "The HTTP port has to be a number from 1 to 65535."); return; }
                        s.EaNationHttpPort = httpPort;
                    }
                }
            }

            s.NoTankSlapper = m_tank.IsChecked == true;
            s.NoSpeedLimiter = m_speed.IsChecked == true;
            s.Borderless = m_borderless.IsChecked == true;
            s.NoCameraVibration = m_vibration.IsChecked == true;
            s.Verbose = m_verbose.IsChecked == true;
            s.Colour = m_colour.IsChecked == true;
            s.DumpEvents = m_dumpEvents.IsChecked == true;
            s.Overlay = m_overlay.IsChecked == true;
            s.OverlayNotifications = m_notifications.IsChecked == true;
            s.OverlayLobbyCars = m_overlayLobbyCars.IsChecked == true;
            s.OverlayPaceBar = m_overlayPaceBar.IsChecked == true;
            s.OverlayScoreboard = m_scoreboard.IsChecked == true;
            s.OverlayPing = m_overlayPing.IsChecked == true;
            s.OverlayChat = m_overlayChat.IsChecked == true;
            s.OverlayScale = (int)Math.Round(m_overlayScale.Value);
            s.OverlayPosition = SelectedComboValue(m_overlayPosition, "TopRight");
            s.OverlayToggleKey = SelectedComboValue(m_overlayToggleKey, "F3");
            s.OverlayScoreboardKey = SelectedComboValue(m_overlayScoreboardKey, "Tab");
            s.OverlaySettingsKey = SelectedComboValue(m_overlaySettingsKey, "F4");
            s.DiscordInvites = m_discordInvites.IsChecked == true;
            s.AtmosphereEnabled = m_atmosphere.IsChecked == true;
            s.AtmosphereStart = m_atmosphereLook.SelectedIndex == 2 ? "Night" : m_atmosphereLook.SelectedIndex == 1 ? "Dusk" : "Day";
            s.RightStickOrbit = m_rightStickOrbit.IsChecked == true;
            s.OrbitBlockShift = m_orbitBlockShift.IsChecked == true;
            s.OrbitInvertX = m_orbitInvertX.IsChecked == true;
            s.OrbitInvertY = m_orbitInvertY.IsChecked == true;
            s.OrbitDeadzone = (int)Math.Round(m_orbitDeadzone.Value);
            s.OrbitSnapTime = (int)Math.Round(m_orbitSnapTime.Value);
            s.OrbitBackTime = (int)Math.Round(m_orbitBackTime.Value);
            s.ReShifted = m_reshifted.IsChecked == true;
            s.ShiftStyle = m_shiftStyle.SelectedIndex == 1 ? 1 : 2;
            s.SportMemory = m_shiftMemory.IsChecked == true;
            s.CoastDownshift = m_shiftCoast.IsChecked == true;
            s.QuickShift = m_shiftQuick.IsChecked == true;
            s.SkipGears = m_shiftSkip.IsChecked == true;
            s.ShiftIndicator = m_shiftIndicator.IsChecked == true;
            s.ShortShift = (int)Math.Round(m_shortShift.Value);
            s.SportShift = (int)Math.Round(m_sportShift.Value);
            s.EcoThrottle = (int)Math.Round(m_ecoThrottle.Value);
            s.SportThrottle = (int)Math.Round(m_sportThrottle.Value);
            s.QuickShiftTime = (int)Math.Round(m_quickShiftTime.Value);
            s.AutoLogin = m_autoLogin.IsChecked == true;
            s.Username = (m_username.Text ?? "").Trim();
            s.Password = m_password.Text ?? "";
            if (s.AutoLogin && (s.Username.Length == 0 || s.Password.Length == 0))
            {
                await Dialog.Show(this, "Automatic login", "Enter your OpenProStreet name and password, or turn automatic login off.");
                return;
            }
            try
            {
                s.Save(ClientSettings.PathIn(m_gameDir));
                string chosenBranch = ResolveSelectedBranch();
                bool branchChanged = !string.Equals(chosenBranch, LauncherSettings.ClientBranch, StringComparison.OrdinalIgnoreCase);
                LauncherSettings.ClientBranch = chosenBranch;
                if (branchChanged)
                {
                    m_latest = null;
                    m_latestFailed = false;
                    m_updateOffered = false;
                    _ = CheckForUpdate();
                }
                if (ConsoleWindow.Shown(m_gameDir) is bool shown && shown != (m_console.IsChecked == true))
                    ConsoleWindow.Set(m_gameDir, m_console.IsChecked == true);
                if (Framerate.Uncapped(m_gameDir) is bool uncapped && uncapped != (m_uncap.IsChecked == true))
                    Framerate.Set(m_gameDir, m_uncap.IsChecked == true);
                m_settingsNote.Foreground = Ui.Success;
                m_settingsNote.Text = "Saved to scripts/" + Game.ClientIni + ".";
            }
            catch (Exception e) { await Dialog.Show(this, "Couldn't save", e.Message); }
        }

        // ---- Screenshots, for checking the layout ----

        async Task SaveScreenshots(string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var (name, page) in new[] { ("home", m_homePage), ("install", m_installPage), ("mods", m_modsPage), ("settings", m_settingsPage) })
            {
                ShowPage(page);
                await Task.Delay(300);
                CapturePng(Path.Combine(dir, name + ".png"));
            }
            // Capture additional settings categories so every redesigned view can be inspected.
            ShowPage(m_settingsPage);
            for (int i = 1; i < m_catPanels.Count; i++)
            {
                SelectSettingsCategory(i);
                await Task.Delay(150);
                CapturePng(Path.Combine(dir, $"settings-cat-{i}.png"));
            }
        }

        void CapturePng(string path)
        {
            double scale = RenderScaling;
            PixelSize size = new PixelSize(Math.Max(1, (int)(Bounds.Width * scale)), Math.Max(1, (int)(Bounds.Height * scale)));
            using RenderTargetBitmap bmp = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
            bmp.Render(this);
            bmp.Save(path);
        }
    }
}
