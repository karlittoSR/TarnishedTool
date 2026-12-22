using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using TarnishedTool.Enums;
using TarnishedTool.Interfaces;
using TarnishedTool.Memory;
using TarnishedTool.Services;
using TarnishedTool.Utilities;
using TarnishedTool.ViewModels;
using TarnishedTool.Views.Tabs;
using static TarnishedTool.Memory.Offsets;
using UtilityTab = TarnishedTool.Views.Tabs.UtilityTab;

namespace TarnishedTool
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow
    {
        private readonly IMemoryService _memoryService;
        private readonly IStateService _stateService;
        private readonly IDlcService _dlcService;
        private HookManager _hookManager;
        private HotkeyManager _hotkeyManager;
        private IReminderService _reminderService;
        private IGoldLineService _goldLineService;

        private PlayerViewModel _playerViewModel;
        private EnemyViewModel _enemyViewModel;
        private UtilityViewModel _utilityViewModel;
        private TargetViewModel _targetViewModel;
        private TravelViewModel _travelViewModel;

        private readonly DispatcherTimer _gameLoadedTimer;

        public MainWindow()
        {
            _memoryService = new MemoryService();
            _memoryService.StartAutoAttach();
            InitializeComponent();
            
            var savedLeft = SettingsManager.Default.WindowLeft;
            var savedTop = SettingsManager.Default.WindowTop;
            if ((savedLeft != 0 || savedTop != 0) && IsOnVisibleScreen(savedLeft, savedTop))
            {
                Left = savedLeft;
                Top = savedTop;
            }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _stateService = new StateService(_memoryService);

            _hookManager = new HookManager(_memoryService, _stateService);
            _hotkeyManager = new HotkeyManager(_memoryService);
            var hotkeyManager = _hotkeyManager;

            IActionRequestService actionRequestService = new ActionRequestService(_memoryService, _hookManager);
            IParamService paramService = new ParamService(_memoryService);
            IReminderService reminderService = new ReminderService(_memoryService, _hookManager, _stateService);
            _reminderService = reminderService;
            IChrInsService chrInsService = new ChrInsService(_memoryService);
            ITravelService travelService = new TravelService(_memoryService, _hookManager);
            IPlayerService playerService =
                new PlayerService(_memoryService, _hookManager, travelService, paramService, chrInsService, actionRequestService);
            IUtilityService utilityService = new UtilityService(_memoryService, _hookManager, playerService, actionRequestService);
            IEventService eventService = new EventService(_memoryService, _hookManager, reminderService);
            IAttackInfoService attackInfoService = new AttackInfoService(_memoryService, _hookManager);
            ITargetService targetService =
                new TargetService(_memoryService, _hookManager, playerService, reminderService, chrInsService);
            IEnemyService enemyService = new EnemyService(_memoryService, _hookManager, reminderService);
            ISettingsService settingsService = new SettingsService(_memoryService);
            _dlcService = new DlcService(_memoryService);
            IEzStateService ezStateService = new EzStateService(_memoryService);
            IItemService itemService = new ItemService(_memoryService);
            IParamRepository paramRepository = new ParamRepository();
            IEquipService equipService = new EquipService(_memoryService, itemService);
            IFlaskService flaskService = new FlaskService(ezStateService, _memoryService);
            IInventoryService inventoryService =
                new InventoryService(_memoryService, paramService, paramRepository, ezStateService, itemService);
            ISpellLoadoutService spellLoadoutService =
                new SpellLoadoutService(_memoryService, _dlcService);
            ICharacterSnapshotService characterSnapshotService =
                new CharacterSnapshotService(
                    equipService, playerService, flaskService, inventoryService, spellLoadoutService);
            ISpEffectService spEffectService = new SpEffectService(_memoryService, reminderService);
            IEmevdService emevdService = new EmevdService(_memoryService);
            IEventLogReader eventLogReader = new EventLogReader(_memoryService);
            IGameTickService gameTickService = new GameTickService(_stateService);
            IAiService aiService = new AiService(_memoryService);
            IAiWindowService aiWindowService = new AiWindowService(aiService, gameTickService, spEffectService);
            IDamageService damageService = new DamageService(_memoryService, _hookManager, reminderService);
            _goldLineService = new GoldLineService(_memoryService);

            // Create notification service
            IHotkeyNotificationService hotkeyNotificationService = new HotkeyNotificationService();

            PlayerViewModel playerViewModel = new PlayerViewModel(
                playerService, _stateService, hotkeyManager,
                eventService, spEffectService, emevdService,
                _dlcService, ezStateService, gameTickService, paramService,
                damageService, hotkeyNotificationService
            );
            _playerViewModel = playerViewModel;

            TravelViewModel travelViewModel = new TravelViewModel(
                travelService, eventService, _stateService,
                _dlcService, emevdService, playerService,
                gameTickService, hotkeyManager, hotkeyNotificationService
            );
            _travelViewModel = travelViewModel;

            EnemyViewModel enemyViewModel = new EnemyViewModel(
                enemyService, _stateService, hotkeyManager, emevdService,
                _dlcService, spEffectService, paramService, playerService,
                eventService, reminderService, travelService, chrInsService, gameTickService,
                hotkeyNotificationService
            );
            _enemyViewModel = enemyViewModel;

            TargetViewModel targetViewModel = new TargetViewModel(
                targetService, _stateService, enemyService,
                attackInfoService, hotkeyManager, spEffectService,
                emevdService, gameTickService, aiWindowService, eventService, chrInsService, aiService,
                hotkeyNotificationService
            );
            _targetViewModel = targetViewModel;

            EventViewModel eventViewModel = new EventViewModel(
                eventService, _stateService, itemService, _dlcService,
                ezStateService, emevdService, hotkeyManager,
                utilityService, eventLogReader, hotkeyNotificationService
            );

            UtilityViewModel utilityViewModel = new UtilityViewModel(
                utilityService, _stateService, ezStateService,
                playerService, hotkeyManager, playerViewModel,
                _dlcService, spEffectService, flaskService, paramService,
                emevdService, hotkeyNotificationService, _memoryService
            );
            _utilityViewModel = utilityViewModel;
            utilityViewModel.SetTargetViewModel(targetViewModel);
            targetViewModel.SetUtilityViewModel(utilityViewModel);

            ItemViewModel itemViewModel = new ItemViewModel(
                itemService, _dlcService, _stateService, eventService, hotkeyManager, hotkeyNotificationService
            );

            AdvancedViewModel advancedViewModel = new AdvancedViewModel(
                itemService, _stateService,
                paramService, paramRepository, spEffectService, playerService,
                hotkeyManager, gameTickService, reminderService, aiService,
                utilityService, chrInsService, aiWindowService, eventService, eventLogReader,
                hotkeyNotificationService,
                characterSnapshotService,
                _goldLineService
            );

            // Wire the Line Comparison "Reset zone on Restore to Start" toggle to the
            // proven in-place boss-revive + area-reload + rest logic.
            advancedViewModel.LineComparison.SetZoneResetAction(enemyViewModel.ResetZoneInPlace);
            advancedViewModel.LineComparison.SetRestAction(enemyViewModel.RestAndRefresh);
            advancedViewModel.LineComparison.SetOpenEventLoggerAction(eventViewModel.OpenEventLogger);

            var activateOnLaunchManager = new ActivateOnLaunchManager();
            
            ActivateOnLaunchViewModel activateOnLaunchViewModel = new ActivateOnLaunchViewModel(
                playerViewModel,enemyViewModel,utilityViewModel, travelViewModel, eventViewModel, itemViewModel,activateOnLaunchManager,_stateService
            );

            SettingsViewModel settingsViewModel = new SettingsViewModel(
                settingsService, hotkeyManager, _stateService, activateOnLaunchViewModel, reminderService
            );

            var playerTab = new PlayerTab(playerViewModel);
            var travelTab = new TravelTab(travelViewModel);
            var enemyTab = new EnemyTab(enemyViewModel);
            var targetTab = new TargetTab(targetViewModel);
            var utilityTab = new UtilityTab(utilityViewModel);
            var itemTab = new ItemTab(itemViewModel);
            var eventTab = new EventTab(eventViewModel);
            var advancedTab = new AdvancedTab(advancedViewModel);
            var settingsTab = new SettingsTab(settingsViewModel);


            MainTabControl.Items.Add(new TabItem { Header = "Player", Content = playerTab });
            MainTabControl.Items.Add(new TabItem { Header = "Travel", Content = travelTab });
            MainTabControl.Items.Add(new TabItem { Header = "Enemies", Content = enemyTab });
            MainTabControl.Items.Add(new TabItem { Header = "Target", Content = targetTab });
            MainTabControl.Items.Add(new TabItem { Header = "Utility", Content = utilityTab });
            MainTabControl.Items.Add(new TabItem { Header = "Event", Content = eventTab });
            MainTabControl.Items.Add(new TabItem { Header = "Items", Content = itemTab });
            MainTabControl.Items.Add(new TabItem { Header = "Advanced", Content = advancedTab });
            MainTabControl.Items.Add(new TabItem { Header = "Settings", Content = settingsTab });

            MainTabControl.SelectionChanged += MainTabControl_SelectionChanged;

            _stateService.Publish(State.AppStart);

            Closing += MainWindow_Closing;

            _gameLoadedTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(25)
            };
            _gameLoadedTimer.Tick += Timer_Tick;
            _gameLoadedTimer.Start();

            VersionChecker.UpdateVersionText(AppVersion);

            if (SettingsManager.Default.EnableUpdateChecks)
            {
                VersionChecker.CheckForUpdates(this);
            }
        }

        private bool _loaded;
        private bool _hasAllocatedMemory;
        private bool _appliedOneTimeFeatures;
        private bool _hasPublishedLoaded;
        private bool _hasPublishedFadedIn;
        private bool _hasCheckedPatch;
        private DateTime? _attachedTime;

        private void Timer_Tick(object sender, EventArgs e)
        {
            if (_memoryService.IsAttached)
            {
                IsAttachedText.Text = "Attached to game";
                IsAttachedText.Foreground = (SolidColorBrush)Application.Current.Resources["AttachedBrush"];

                if (!_attachedTime.HasValue)
                {
                    _attachedTime = DateTime.Now;
                    return;
                }

                if ((DateTime.Now - _attachedTime.Value).TotalSeconds < 2)
                    return;

                if (!_hasCheckedPatch)
                {
                    var knownVersion = PatchManager.Initialize(_memoryService);
                    var aobScanner = new AobScanner(_memoryService);
                    if (!knownVersion)
                    {
                        aobScanner.QueueFallbackPatterns();
                        aobScanner.Run();
                    }

                    // Character apply functions are AOB-scanned on every version;
                    // the version offset tables intentionally do not carry them.
                    aobScanner.ScanEquipFunctions();
                    aobScanner.ScanVersionDependentFields();

                    AddressReport.Write(
                        PatchManager.DetectedFileVersion, _memoryService.BaseAddress, !knownVersion);

                    // The addresses are known only now, so let the controls bound to
                    // them re-evaluate: what could not be found greys out.
                    FeatureSupport.Refresh();

#if DEBUG
                    Print(_memoryService.BaseAddress);
                    Console.WriteLine($@"Base: 0x{(long)_memoryService.BaseAddress:X}");
#endif
                    _hasCheckedPatch = true;

                    // Reported after the scan, never before: the notice is modal, and
                    // raising it from Offsets.Initialize blocked the very scan it
                    // announces until the user clicked OK. Shown once per game
                    // version -- it is news the day the game updates, and nagging
                    // every single launch after that.
                    if (!knownVersion &&
                        SettingsManager.Default.UnknownVersionNoticeShownFor != PatchManager.DetectedFileVersion)
                    {
                        SettingsManager.Default.UnknownVersionNoticeShownFor = PatchManager.DetectedFileVersion;
                        SettingsManager.Default.Save();

                        var unavailable = FeatureSupport.UnavailableFeatures();
                        var missingList = unavailable.Count > 0
                            ? "These could not be located on this build and are disabled:\n  \u2022 " +
                              string.Join("\n  \u2022 ", unavailable) + "\n\nEverything else works.\n\n"
                            : "";

                        MsgBox.Show(
                            $"The game updated to {PatchManager.DetectedFileVersion}, which this version of " +
                            "the tool has no address table for, so the addresses were located by pattern " +
                            $"scan instead.\n\n{missingList}" +
                            "This notice is shown once per game version. A full address report is in:\n" +
                            $"{DiagnosticsLogger.LogPath}\n\n" +
                            "Please report this game version on GitHub.",
                            "New game version");
                    }
                }

                
                if (!_hasAllocatedMemory)
                {
                    _memoryService.AllocCodeCave();
#if DEBUG
                    Console.WriteLine($@"Code cave: 0x{(long)CodeCaveOffsets.Base:X}");
#endif
                    _stateService.Publish(State.Attached);
                    _hasAllocatedMemory = true;
                }

                if (_stateService.IsLoaded())
                {
                    if (!_hasPublishedFadedIn && _hasPublishedLoaded && IsFadedIn())
                    {
                        _stateService.Publish(State.FadedIn);
                        _hasPublishedFadedIn = true;
                    }

                    if (_loaded) return;
                    _loaded = true;
                    _dlcService.CheckDlc();
                    _stateService.Publish(State.Loaded);
                    _hasPublishedLoaded = true;
                    CheckIfGameStart();
                    if (_appliedOneTimeFeatures) return;
                    _stateService.Publish(State.FirstLoaded);
                    _appliedOneTimeFeatures = true;
                }
                else if (_loaded)
                {
                    _stateService.Publish(State.NotLoaded);
                    _loaded = false;
                    _hasPublishedLoaded = false;
                    _hasPublishedFadedIn = false;
                }
            }
            else
            {
                _hasCheckedPatch = false;
                _loaded = false;
                _attachedTime = null;
                _hasAllocatedMemory = false;
                _appliedOneTimeFeatures = false;
                _hasPublishedLoaded = false;
                _hasPublishedFadedIn = false;
                // The game process is gone, so the code cave address is no longer valid.
                // Clear it so nothing (hotkeys, toggles) can use the stale address after
                // the game is relaunched but before a new cave is allocated.
                CodeCaveOffsets.Base = IntPtr.Zero;
                _goldLineService.Forget();
                _stateService.Publish(State.Detached);
                IsAttachedText.Text = "Not attached";
                IsAttachedText.Foreground = (SolidColorBrush)Application.Current.Resources["NotAttachedBrush"];
            }
        }

        private bool IsFadedIn() =>
            _memoryService.Read<byte>(_memoryService.Read<nint>(MenuMan.Base) + MenuMan.IsFading) == 0;

        private void CheckIfGameStart()
        {
            var igt = _memoryService.Read<uint>(_memoryService.Read<nint>(GameDataMan.Base) + GameDataMan.Igt);
            if (igt < 5000) _stateService.Publish(State.OnNewGameStart);
        }

        private void MainWindow_Closing(object sender, CancelEventArgs e)
        {
            if (_memoryService.IsAttached)
            {
                // Stop the timer and keyboard hook before resetting so no pending
                // BeginInvoke actions can re-enable features after our reset completes.
                _gameLoadedTimer.Stop();
                _hotkeyManager.Stop();
                RestoreVanillaState();
            }

            var bounds = WindowState == WindowState.Normal
                ? new Rect(Left, Top, ActualWidth, ActualHeight)
                : RestoreBounds;
            SettingsManager.Default.WindowLeft = bounds.Left;
            SettingsManager.Default.WindowTop = bounds.Top;
            SettingsManager.Default.Save();
        }

        private static bool IsOnVisibleScreen(double left, double top)
        {
            const double minVisibleX = 100;
            const double minVisibleY = 30;
            var vLeft = SystemParameters.VirtualScreenLeft;
            var vTop = SystemParameters.VirtualScreenTop;
            var vRight = vLeft + SystemParameters.VirtualScreenWidth;
            var vBottom = vTop + SystemParameters.VirtualScreenHeight;
            return left + minVisibleX > vLeft
                   && left < vRight - minVisibleX
                   && top + minVisibleY > vTop
                   && top < vBottom - minVisibleY;
        }

        private void LaunchGame_Click(object sender, RoutedEventArgs e) =>
            Task.Run(ExeManager.LaunchGame);

        // Restores everything the tool changed in the game process. Runs when the tool
        // closes so the game is left in a clean vanilla state.
        private void RestoreVanillaState()
        {
            // Reset each ViewModel individually so a failure in one doesn't prevent the others.
            // Only write vanilla values back to memory when the game world is loaded (player pointer valid).
            // On the main menu after a quitout the pointers are null and writing would crash.
            if (_loaded)
            {
                TryReset(_playerViewModel.ResetToggles);
                TryReset(_enemyViewModel.ResetToggles);
                TryReset(_utilityViewModel.ResetToggles);
                TryReset(_targetViewModel.ResetToggles);
                TryReset(_travelViewModel.ResetToggles);
            }
            else if (_utilityViewModel.IsGameAttached)
            {
                // Game speed is a global, not a world value: it can be changed from the
                // main menu, so it is restored there too.
                TryReset(_utilityViewModel.ResetGameSpeed);
            }

            // Restore the loading-screen title FMG entry before the handle is closed,
            // otherwise the reminder text keeps appearing on random loading screens
            // until the game is restarted.
            try { _reminderService.RestoreReminder(); } catch { }

            try { _hookManager.UninstallAllHooks(); } catch { }

            // Ends the Segment Timer gold line thread before its memory goes away.
            try { _goldLineService.Stop(); } catch { }

            try
            {
                if (CodeCaveOffsets.Base != IntPtr.Zero)
                {
                    _memoryService.FreeMem(CodeCaveOffsets.Base);
                    CodeCaveOffsets.Base = IntPtr.Zero;
                }
            }
            catch { }

            _memoryService.Detach();

            // Always reset UI toggles so checkboxes reflect vanilla state,
            // even when memory writes were skipped (e.g. main menu after quitout).
            if (!_loaded)
            {
                TryReset(_playerViewModel.ResetToggles);
                TryReset(_enemyViewModel.ResetToggles);
                TryReset(_utilityViewModel.ResetToggles);
                TryReset(_targetViewModel.ResetToggles);
                TryReset(_travelViewModel.ResetToggles);
            }

            _hasAllocatedMemory = false;
            _appliedOneTimeFeatures = false;
            _hasPublishedLoaded = false;
            _hasPublishedFadedIn = false;
            _hasCheckedPatch = false;
            _loaded = false;
            _attachedTime = null;
        }

        private static void TryReset(Action reset)
        {
            try { reset(); }
            catch { }
        }

        private void CheckUpdate_Click(object sender, RoutedEventArgs e) =>
            VersionChecker.CheckForUpdates(this, true);

        private void MainTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Inner TabControls and ComboBoxes bubble their own SelectionChanged up to here.
            if (ReferenceEquals(e.Source, MainTabControl)
                && MainTabControl.Template?.FindName("PART_TabScroll", MainTabControl) is ScrollViewer tabScroll)
            {
                tabScroll.ScrollToTop();
            }

            if (e.Source is TabControl && MainTabControl.SelectedItem is TabItem selectedTab)
            {
                if (selectedTab.Header.ToString() == "Event")
                {
                    _stateService.Publish(State.EventTabActivated);
                }
            }
        }
    }
}
