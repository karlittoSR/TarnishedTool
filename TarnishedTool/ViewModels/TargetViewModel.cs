using System;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Input;
using TarnishedTool.Core;
using TarnishedTool.Enums;
using TarnishedTool.GameIds;
using TarnishedTool.Interfaces;
using TarnishedTool.Utilities;
using TarnishedTool.Views.Windows;

namespace TarnishedTool.ViewModels
{
    public class TargetViewModel : BaseViewModel
    {
        private bool _customHpHasBeenSet = true;
        private nint _currentTargetChrIns;

        private float _targetDesiredSpeed = -1f;
        private const float DefaultSpeed = 1f;
        private const float Epsilon = 0.0001f;

        private AttackInfoWindow _attackInfoWindow;
        private AttackInfoViewModel _attackInfoViewModel;
        private DpsOverlayWindow _dpsOverlayWindow;

        private ResistancesWindow _resistancesWindowWindow;

        private DefensesWindow _defensesWindow;

        private readonly SpEffectViewModel _spEffectViewModel = new();
        private SpEffectsWindow _spEffectsWindow;

        private readonly PhaseTransitionViewModel _phaseTransitionViewModel;

        private readonly ITargetService _targetService;
        private readonly IEnemyService _enemyService;
        private readonly IAttackInfoService _attackInfoService;

        private readonly HotkeyManager _hotkeyManager;
        private readonly ISpEffectService _spEffectService;
        private readonly IEmevdService _emevdService;
        private readonly IGameTickService _gameTickService;
        private readonly IAiWindowService _aiWindowService;
        private readonly IAiService _aiService;
        private readonly IHotkeyNotificationService _notificationService;

        private DateTime _forceActSequenceLastExecuted = DateTime.MinValue;
        private static readonly TimeSpan ForceActSequenceCooldown = TimeSpan.FromSeconds(2);
        private int[] _managedForceActSequence = Array.Empty<int>();
        private int _managedForceActSequenceIndex;
        private int _managedForceActSequenceLastSeenAct;
        private bool _isManagedForceActSequenceActive;
        private bool _isAutoForceActSequenceArmed;
        private int? _autoForceActSequenceThinkParamId;
        private nint _autoForceActSequenceLastAppliedChrIns;

        private readonly IChrInsService _chrInsService;
        private bool _isAttached;

        // The locked-on slot holds an address, and that instance is destroyed by a boss revive,
        // a death or any reload. The EntityId identifies the same placed enemy across those, so
        // the target can be found again without locking on. 0 when the target has none.
        private uint _lastTargetEntityId;
        private DateTime _nextReacquireAttempt = DateTime.MinValue;
        private static readonly TimeSpan ReacquireInterval = TimeSpan.FromSeconds(1);

        private bool _isDisableAllExceptTargetInstalled;

        public TargetViewModel(ITargetService targetService, IStateService stateService, IEnemyService enemyService,
            IAttackInfoService attackInfoService, HotkeyManager hotkeyManager, ISpEffectService spEffectService,
            IEmevdService emevdService, IGameTickService gameTickService, IAiWindowService aiWindowService,
            IEventService eventService, IChrInsService chrInsService, IAiService aiService,
            IHotkeyNotificationService notificationService = null)
        {
            _targetService = targetService;
            _enemyService = enemyService;
            _attackInfoService = attackInfoService;

            _attackInfoViewModel = new AttackInfoViewModel();

            _hotkeyManager = hotkeyManager;
            _spEffectService = spEffectService;
            _emevdService = emevdService;
            _gameTickService = gameTickService;
            _aiWindowService = aiWindowService;
            _notificationService = notificationService;
            _aiService = aiService;
            _chrInsService = chrInsService;
            _phaseTransitionViewModel = new PhaseTransitionViewModel(targetService, emevdService, eventService,
                chrInsService, spEffectService, aiService);
            RegisterHotkeys();

            ShowPoise = SettingsManager.Default.ResistancesShowPoise;
            ShowSleep = SettingsManager.Default.ResistancesShowSleep;
            ShowPoison = SettingsManager.Default.ResistancesShowPoison;
            ShowRot = SettingsManager.Default.ResistancesShowRot;
            ShowFrost = SettingsManager.Default.ResistancesShowFrost;
            ShowBleed = SettingsManager.Default.ResistancesShowBleed;
            ShowMadness = SettingsManager.Default.ResistancesShowMadness;
            ShowDeathBlight = SettingsManager.Default.ResistancesShowDeathBlight;
            ShowCombatInfo = SettingsManager.Default.ResistancesShowCombatInfo;

            stateService.Subscribe(State.Attached, () => _isAttached = true);
            stateService.Subscribe(State.Loaded, OnGameLoaded);
            stateService.Subscribe(State.NotLoaded, OnGameNotLoaded);
            stateService.Subscribe(State.Detached, OnGameDetached);

            SetHpCommand = new DelegateCommand(SetHp);
            SetHpPercentageCommand = new DelegateCommand(SetHpPercentage);
            SetCustomHpCommand = new DelegateCommand(SetCustomHp);
            ForActSequenceCommand = new DelegateCommand(ForceActSequence);
            KillAllCommand = new DelegateCommand(KillAllBesidesTarget);
            ResetPositionCommand = new DelegateCommand(ResetPosition);
            TriggerPhaseCommand = new DelegateCommand(() => _phaseTransitionViewModel.TriggerPhase());
            PlayAnimationCommand = new DelegateCommand(PlayAnimation);
        }

        #region Commands

        public ICommand SetHpCommand { get; set; }
        public ICommand SetHpPercentageCommand { get; set; }
        public ICommand SetCustomHpCommand { get; set; }
        public ICommand ForActSequenceCommand { get; set; }
        public ICommand KillAllCommand { get; set; }
        public ICommand ResetPositionCommand { get; set; }
        public ICommand TriggerPhaseCommand { get; set; }
        public ICommand PlayAnimationCommand { get; set; }

        #endregion

        #region Properties

        private bool _areOptionsEnabled;

        public bool AreOptionsEnabled
        {
            get => _areOptionsEnabled;
            set => SetProperty(ref _areOptionsEnabled, value);
        }

        private bool _isValidTarget;

        public bool IsValidTarget
        {
            get => _isValidTarget;
            set => SetProperty(ref _isValidTarget, value);
        }

        private bool _isTargetOptionsEnabled;

        public bool IsTargetOptionsEnabled
        {
            get => _isTargetOptionsEnabled;
            set
            {
                if (!SetProperty(ref _isTargetOptionsEnabled, value)) return;
                if (value)
                {
                    // Can be checked before the game runs: the hook goes in once a world is loaded.
                    if (AreOptionsEnabled) _targetService.ToggleTargetHook(true);
                    _gameTickService.Subscribe(TargetTick);
                }
                else
                {
                    _gameTickService.Unsubscribe(TargetTick);
                    IsShowAiInfoEnabled = false;
                    IsShowDefensesEnabled = false;
                    IsShowAttackInfoEnabled = false;
                    IsShowDpsEnabled = false;
                    IsShowSpEffectEnabled = false;
                    IsRepeatActEnabled = false;
                    IsResistancesWindowOpen = false;
                    IsFreezeHealthEnabled = false;
                    IsDisableAllExceptTargetEnabled = false;
                    IsNoStaggerEnabled = false;
                    IsDrawCritViewEnabled = false;
                    IsDrawBackstabViewEnabled = false;
                    if (AreOptionsEnabled) _targetService.ToggleTargetHook(false);
                }

                RefreshResistancesWindow();
            }
        }

        private float _currentPoise;

        public float CurrentPoise
        {
            get => _currentPoise;
            set => SetProperty(ref _currentPoise, value);
        }

        private float _maxPoise;

        public float MaxPoise
        {
            get => _maxPoise;
            set => SetProperty(ref _maxPoise, value);
        }

        private float _poiseTimer;

        public float PoiseTimer
        {
            get => _poiseTimer;
            set => SetProperty(ref _poiseTimer, value);
        }

        private bool _showPoise;

        public bool ShowPoise
        {
            get => _showPoise;
            set
            {
                SetProperty(ref _showPoise, value);
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowPoise = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private int _currentPoison;

        public int CurrentPoison
        {
            get => _currentPoison;
            set => SetProperty(ref _currentPoison, value);
        }

        private int _maxPoison;

        public int MaxPoison
        {
            get => _maxPoison;
            set => SetProperty(ref _maxPoison, value);
        }

        private bool _showPoison;

        public bool ShowPoison
        {
            get => _showPoison;
            set
            {
                SetProperty(ref _showPoison, value);
                OnPropertyChanged(nameof(ShowPoisonAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowPoison = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _isPoisonImmune;

        public bool IsPoisonImmune
        {
            get => _isPoisonImmune;
            set
            {
                SetProperty(ref _isPoisonImmune, value);
                OnPropertyChanged(nameof(ShowPoisonAndNotImmune));
            }
        }

        private int _currentBleed;

        public int CurrentBleed
        {
            get => _currentBleed;
            set => SetProperty(ref _currentBleed, value);
        }

        private int _maxBleed;

        public int MaxBleed
        {
            get => _maxBleed;
            set => SetProperty(ref _maxBleed, value);
        }

        private bool _showBleed;

        public bool ShowBleed
        {
            get => _showBleed;
            set
            {
                SetProperty(ref _showBleed, value);
                OnPropertyChanged(nameof(ShowBleedAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowBleed = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _isBleedImmune;

        public bool IsBleedImmune
        {
            get => _isBleedImmune;
            set
            {
                SetProperty(ref _isBleedImmune, value);
                OnPropertyChanged(nameof(ShowBleedAndNotImmune));
            }
        }

        private int _currentRot;

        public int CurrentRot
        {
            get => _currentRot;
            set => SetProperty(ref _currentRot, value);
        }

        private int _maxRot;

        public int MaxRot
        {
            get => _maxRot;
            set => SetProperty(ref _maxRot, value);
        }

        private bool _showRot;

        public bool ShowRot
        {
            get => _showRot;
            set
            {
                SetProperty(ref _showRot, value);
                OnPropertyChanged(nameof(ShowRotAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowRot = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _isRotImmune;

        public bool IsRotImmune
        {
            get => _isRotImmune;
            set
            {
                SetProperty(ref _isRotImmune, value);
                OnPropertyChanged(nameof(ShowRotAndNotImmune));
            }
        }

        private int _currentFrost;

        public int CurrentFrost
        {
            get => _currentFrost;
            set => SetProperty(ref _currentFrost, value);
        }

        private int _maxFrost;

        public int MaxFrost
        {
            get => _maxFrost;
            set => SetProperty(ref _maxFrost, value);
        }

        private bool _showFrost;

        public bool ShowFrost
        {
            get => _showFrost;
            set
            {
                SetProperty(ref _showFrost, value);
                OnPropertyChanged(nameof(ShowFrostAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowFrost = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _isFrostImmune;

        public bool IsFrostImmune
        {
            get => _isFrostImmune;
            set
            {
                SetProperty(ref _isFrostImmune, value);
                OnPropertyChanged(nameof(ShowFrostAndNotImmune));
            }
        }

        private int _currentSleep;

        public int CurrentSleep
        {
            get => _currentSleep;
            set => SetProperty(ref _currentSleep, value);
        }

        private int _maxSleep;

        public int MaxSleep
        {
            get => _maxSleep;
            set => SetProperty(ref _maxSleep, value);
        }

        private int _currentMadness;

        public int CurrentMadness
        {
            get => _currentMadness;
            set => SetProperty(ref _currentMadness, value);
        }

        private int _maxMadness;

        public int MaxMadness
        {
            get => _maxMadness;
            set => SetProperty(ref _maxMadness, value);
        }

        private bool _showMadness;

        public bool ShowMadness
        {
            get => _showMadness;
            set
            {
                SetProperty(ref _showMadness, value);
                OnPropertyChanged(nameof(ShowMadnessAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowMadness = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private int _currentDeathBlight;

        public int CurrentDeathBlight
        {
            get => _currentDeathBlight;
            set => SetProperty(ref _currentDeathBlight, value);
        }

        private int _maxDeathBlight;

        public int MaxDeathBlight
        {
            get => _maxDeathBlight;
            set => SetProperty(ref _maxDeathBlight, value);
        }

        private bool _showDeathBlight;

        public bool ShowDeathBlight
        {
            get => _showDeathBlight;
            set
            {
                SetProperty(ref _showDeathBlight, value);
                OnPropertyChanged(nameof(ShowDeathBlightAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowDeathBlight = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _showSleep;

        public bool ShowSleep
        {
            get => _showSleep;
            set
            {
                SetProperty(ref _showSleep, value);
                OnPropertyChanged(nameof(ShowSleepAndNotImmune));
                RefreshResistancesWindow();
                SettingsManager.Default.ResistancesShowSleep = value;
                SettingsManager.Default.Save();
                UpdateShowAllState();
            }
        }

        private bool _isSleepImmune;

        public bool IsSleepImmune
        {
            get => _isSleepImmune;
            set
            {
                SetProperty(ref _isSleepImmune, value);
                OnPropertyChanged(nameof(ShowSleepAndNotImmune));
            }
        }

        private bool _isMadnessImmune;

        public bool IsMadnessImmune
        {
            get => _isMadnessImmune;
            set
            {
                SetProperty(ref _isMadnessImmune, value);
                OnPropertyChanged(nameof(ShowMadnessAndNotImmune));
            }
        }

        private bool _isDeathBlightImmune;

        public bool IsDeathBlightImmune
        {
            get => _isDeathBlightImmune;
            set
            {
                SetProperty(ref _isDeathBlightImmune, value);
                OnPropertyChanged(nameof(ShowDeathBlightAndNotImmune));
            }
        }

        private bool _showAllResistances;

        public bool ShowAllResistances
        {
            get => _showAllResistances;
            set
            {
                if (SetProperty(ref _showAllResistances, value))
                {
                    UpdateResistancesDisplay();
                }
            }
        }

        private float _standardDefense;

        public float StandardDefense
        {
            get => _standardDefense;
            set => SetProperty(ref _standardDefense, value);
        }

        private float _slashDefense;

        public float SlashDefense
        {
            get => _slashDefense;
            set => SetProperty(ref _slashDefense, value);
        }

        private float _strikeDefense;

        public float StrikeDefense
        {
            get => _strikeDefense;
            set => SetProperty(ref _strikeDefense, value);
        }

        private float _thrustDefense;

        public float ThrustDefense
        {
            get => _thrustDefense;
            set => SetProperty(ref _thrustDefense, value);
        }

        private float _magicDefense;

        public float MagicDefense
        {
            get => _magicDefense;
            set => SetProperty(ref _magicDefense, value);
        }

        private float _fireDefense;

        public float FireDefense
        {
            get => _fireDefense;
            set => SetProperty(ref _fireDefense, value);
        }

        private float _lightningDefense;

        public float LightningDefense
        {
            get => _lightningDefense;
            set => SetProperty(ref _lightningDefense, value);
        }

        private float _holyDefense;

        public float HolyDefense
        {
            get => _holyDefense;
            set => SetProperty(ref _holyDefense, value);
        }

        private bool _isFreezeAiEnabled;

        public bool IsFreezeAiEnabled
        {
            get => _isFreezeAiEnabled;
            set
            {
                if (SetProperty(ref _isFreezeAiEnabled, value) && CanWriteTarget)
                {
                    _targetService.ToggleTargetAi(_isFreezeAiEnabled);
                }
            }
        }

        private bool _isNoAttackEnabled;

        public bool IsNoAttackEnabled
        {
            get => _isNoAttackEnabled;
            set
            {
                if (SetProperty(ref _isNoAttackEnabled, value) && CanWriteTarget)
                {
                    _targetService.ToggleNoAttack(_isNoAttackEnabled);
                }
            }
        }

        private bool _isNoMoveEnabled;

        public bool IsNoMoveEnabled
        {
            get => _isNoMoveEnabled;
            set
            {
                if (SetProperty(ref _isNoMoveEnabled, value) && CanWriteTarget)
                {
                    _targetService.ToggleNoMove(_isNoMoveEnabled);
                }
            }
        }

        private bool _isRepeatActEnabled;

        public bool IsRepeatActEnabled
        {
            get => _isRepeatActEnabled;
            set
            {
                if (!SetProperty(ref _isRepeatActEnabled, value)) return;
                // A patch of game code, so it only needs the process; re-applied on every load.
                if (!_isAttached) return;
                if (value)
                {
                    StopManagedForceActSequence();
                    _targetService.ToggleRepeatAct(true);
                    int lastAct = _targetService.GetLastAct();
                    if (lastAct != 0) SyncForceAct(lastAct);
                }
                else
                {
                    _targetService.ToggleRepeatAct(false);
                    _targetService.ForceAct(0);
                    SyncForceAct(0);
                }
            }
        }

        private int _forceAct;

        public int ForceAct
        {
            get => _forceAct;
            set
            {
                if (!SetProperty(ref _forceAct, value)) return;
                _targetService.ForceAct(_forceAct);
                if (_forceAct == 0)
                {
                    StopManagedForceActSequence();
                    IsRepeatActEnabled = false;
                }
            }
        }

        private int _lastAct;

        public int LastAct
        {
            get => _lastAct;
            set => SetProperty(ref _lastAct, value);
        }

        private int _currentAnimation;

        public int CurrentAnimation
        {
            get => _currentAnimation;
            set => SetProperty(ref _currentAnimation, value);
        }

        private string _forceAnimationId;

        public string ForceAnimationId
        {
            get => _forceAnimationId;
            set => SetProperty(ref _forceAnimationId, value);
        }

        private string _customHp = "1";

        public string CustomHp
        {
            get => _customHp;
            set
            {
                if (SetProperty(ref _customHp, value))
                {
                    _customHpHasBeenSet = true;
                }
            }
        }

        private int _currentHealth;

        public int CurrentHealth
        {
            get => _currentHealth;
            set
            {
                SetProperty(ref _currentHealth, value);
                OnPropertyChanged(nameof(HealthPercentage));
            }
        }

        private int _maxHealth;

        public int MaxHealth
        {
            get => _maxHealth;
            set
            {
                SetProperty(ref _maxHealth, value);
                OnPropertyChanged(nameof(HealthPercentage));
            }
        }

        public string HealthPercentage => MaxHealth > 0
            ? (CurrentHealth / (double)MaxHealth * 100).ToString("F1")
            : "0.0";

        private bool _isFreezeHealthEnabled;

        public bool IsFreezeHealthEnabled
        {
            get => _isFreezeHealthEnabled;
            set
            {
                if (!SetProperty(ref _isFreezeHealthEnabled, value)) return;
                if (CanWriteTarget) _targetService.ToggleTargetNoDamage(_isFreezeHealthEnabled);
                if (AreOptionsEnabled) _targetService.ToggleNoHeal(_isFreezeHealthEnabled);
            }
        }

        private bool _showCombatInfo;

        public bool ShowCombatInfo
        {
            get => _showCombatInfo;
            set
            {
                if (SetProperty(ref _showCombatInfo, value))
                {
                    SettingsManager.Default.ResistancesShowCombatInfo = value;
                    SettingsManager.Default.Save();
                }
            }
        }

        private float _targetSpeed;

        public float TargetSpeed
        {
            get => _targetSpeed;
            set
            {
                if (SetProperty(ref _targetSpeed, value))
                {
                    _targetService.SetSpeed(value);
                }
            }
        }

        private bool _isTargetingViewEnabled;

        public bool IsTargetingViewEnabled
        {
            get => _isTargetingViewEnabled;
            set
            {
                if (!SetProperty(ref _isTargetingViewEnabled, value)) return;
                if (CanWriteTarget) _targetService.ToggleTargetingView(_isTargetingViewEnabled);
            }
        }

        private bool _isNoStaggerEnabled;

        public bool IsNoStaggerEnabled
        {
            get => _isNoStaggerEnabled;
            set
            {
                if (!SetProperty(ref _isNoStaggerEnabled, value)) return;
                if (AreOptionsEnabled) _targetService.ToggleNoStagger(_isNoStaggerEnabled);
            }
        }

        private bool _isDisableAllExceptTargetEnabled;

        public bool IsDisableAllExceptTargetEnabled
        {
            get => _isDisableAllExceptTargetEnabled;
            set
            {
                if (!SetProperty(ref _isDisableAllExceptTargetEnabled, value)) return;
                SyncDisableAllExceptTargetHook();
            }
        }

        private UtilityViewModel _utilityViewModel;
        private int _actHistPrev0;
        private int _actHistPrev1;
        private int _lastHistAct;

        public int ActHistPrev0 => _actHistPrev0;
        public int ActHistPrev1 => _actHistPrev1;
        public int ActHistoryGeneration { get; private set; }
        public int ForceSeqVersion { get; private set; }
        public bool IsForceActSequenceActive => _isManagedForceActSequenceActive;
        public int ForceActSequenceIndex => _managedForceActSequenceIndex;
        public int[] ForceActSequenceActs => _managedForceActSequence;

        public void SetUtilityViewModel(UtilityViewModel vm) => _utilityViewModel = vm;

        public void UnhookForceActSequence()
        {
            StopManagedForceActSequence();
            _enemyService.UnhookForceAct();
            ForceAct = 0;
        }

        private bool _isShowActsOverlayEnabled;

        public bool IsShowActsOverlayEnabled
        {
            get => _isShowActsOverlayEnabled;
            set
            {
                if (!SetProperty(ref _isShowActsOverlayEnabled, value)) return;
                if (value)
                    _utilityViewModel?.EnableActsOverlay(this);
                else
                    _utilityViewModel?.DisableActsOverlay();
            }
        }

        private string _actSequence;

        public string ActSequence
        {
            get => _actSequence;
            set => SetProperty(ref _actSequence, value);
        }

        private bool _isAutoForceActSequenceEnabled;

        public bool IsAutoForceActSequenceEnabled
        {
            get => _isAutoForceActSequenceEnabled;
            set
            {
                if (!SetProperty(ref _isAutoForceActSequenceEnabled, value)) return;
                // Only the next target gets the sequence, never the one currently focused.
                _isAutoForceActSequenceArmed = false;
            }
        }

        private bool _isShowDefensesEnabled;

        public bool IsShowDefensesEnabled
        {
            get => _isShowDefensesEnabled;
            set
            {
                if (!SetProperty(ref _isShowDefensesEnabled, value)) return;
                if (_isShowDefensesEnabled) OpenDefenseWindow();
                else CloseDefensesWindow();
            }
        }

        private bool _isShowAttackInfoEnabled;

        public bool IsShowAttackInfoEnabled
        {
            get => _isShowAttackInfoEnabled;
            set
            {
                if (SetProperty(ref _isShowAttackInfoEnabled, value))
                {
                    if (_isShowAttackInfoEnabled) OpenAttackInfoWindow();
                    else CloseAttackInfoWindow();

                    if (AreOptionsEnabled)
                        _attackInfoService.ToggleAttackInfoHook(_isShowAttackInfoEnabled || _isShowDpsEnabled);
                }
            }
        }

        private bool _isShowDpsEnabled;

        public bool IsShowDpsEnabled
        {
            get => _isShowDpsEnabled;
            set
            {
                if (SetProperty(ref _isShowDpsEnabled, value))
                {
                    if (_isShowDpsEnabled) OpenDpsOverlay();
                    else CloseDpsOverlay();

                    SettingsManager.Default.ShowDpsOverlay = value;
                    SettingsManager.Default.Save();
                    if (AreOptionsEnabled)
                        _attackInfoService.ToggleAttackInfoHook(_isShowAttackInfoEnabled || _isShowDpsEnabled);
                }
            }
        }

        private bool _isShowSpEffectEnabled;

        public bool IsShowSpEffectEnabled
        {
            get => _isShowSpEffectEnabled;
            set
            {
                if (SetProperty(ref _isShowSpEffectEnabled, value))
                {
                    if (_isShowSpEffectEnabled) OpenSpEffectsWindow();
                    else CloseSpEffectsWindow();
                }
            }
        }

        private bool _isShowAiInfoEnabled;

        public bool IsShowAiInfoEnabled
        {
            get => _isShowAiInfoEnabled;
            set
            {
                if (SetProperty(ref _isShowAiInfoEnabled, value))
                {
                    // The window belongs to one enemy instance: with no live target it opens
                    // when one is locked on.
                    if (_isShowAiInfoEnabled) { if (CanWriteTarget) OpenAiWindow(); }
                    else CloseTargetAiWindow();
                }
            }
        }

        private bool _isDrawCritViewEnabled;

        public bool IsDrawCritViewEnabled
        {
            get => _isDrawCritViewEnabled;
            set
            {
                if (!SetProperty(ref _isDrawCritViewEnabled, value)) return;
                if (CanWriteTarget) _targetService.SetDrawCritView(_isDrawCritViewEnabled);
            }
        }

        private bool _isDrawBackstabViewEnabled;

        public bool IsDrawBackstabViewEnabled
        {
            get => _isDrawBackstabViewEnabled;
            set
            {
                if (!SetProperty(ref _isDrawBackstabViewEnabled, value)) return;
                if (CanWriteTarget) _targetService.SetDrawBackstabView(_isDrawBackstabViewEnabled);
            }
        }

        private float _dist;

        public float Dist
        {
            get => _dist;
            set => SetProperty(ref _dist, value);
        }

        private bool _isResistancesWindowOpen;

        public bool IsResistancesWindowOpen
        {
            get => _isResistancesWindowOpen;
            set
            {
                if (!SetProperty(ref _isResistancesWindowOpen, value)) return;
                if (value)
                    OpenResistancesWindow();
                else
                    CloseResistancesWindow();
            }
        }

        public bool ShowSleepAndNotImmune => ShowSleep && !IsSleepImmune;
        public bool ShowPoisonAndNotImmune => ShowPoison && !IsPoisonImmune;
        public bool ShowRotAndNotImmune => ShowRot && !IsRotImmune;
        public bool ShowFrostAndNotImmune => ShowFrost && !IsFrostImmune;
        public bool ShowBleedAndNotImmune => ShowBleed && !IsBleedImmune;
        public bool ShowMadnessAndNotImmune => ShowMadness && !IsMadnessImmune;
        public bool ShowDeathBlightAndNotImmune => ShowDeathBlight && !IsDeathBlightImmune;

        #endregion

        #region Private Methods

        private void OnGameLoaded()
        {
            _attackInfoViewModel.ResetSession();
            AreOptionsEnabled = true;

            if (IsTargetOptionsEnabled)
            {
                _targetService.ToggleTargetHook(true);
                _gameTickService.Subscribe(TargetTick);
            }

            // Options checked while no world was loaded, or kept across a reload or a game
            // restart. The per-enemy ones are applied when a target is locked on.
            if (_isNoStaggerEnabled) _targetService.ToggleNoStagger(true);
            if (_isFreezeHealthEnabled) _targetService.ToggleNoHeal(true);
            if (_isRepeatActEnabled) _targetService.ToggleRepeatAct(true);

            if (SettingsManager.Default.ShowDpsOverlay && !_isShowDpsEnabled)
            {
                _isShowDpsEnabled = true;
                OnPropertyChanged(nameof(IsShowDpsEnabled));
                OpenDpsOverlay();
            }

            if (_isShowAttackInfoEnabled || _isShowDpsEnabled)
            {
                _attackInfoService.ToggleAttackInfoHook(true);
                _gameTickService.Subscribe(TargetTick);
            }
        }

        private void OnGameNotLoaded()
        {
            _gameTickService.Unsubscribe(TargetTick);
            StopManagedForceActSequence();
            LastAct = 0;
            SyncForceAct(0);
            AreOptionsEnabled = false;
            _enemyService.UnhookForceAct();
            ForgetTargetInstance();
        }

        private void OnGameDetached()
        {
            // Checkboxes are kept, so a game restart picks the same setup back up.
            _attackInfoViewModel.ResetSession();
            OnGameNotLoaded();
            _isAttached = false;
            _isDisableAllExceptTargetInstalled = false;
        }

        // A load screen destroys every enemy instance. Drop the address, so nothing is written
        // through it once the memory is reused, but keep the EntityId to find the enemy again.
        private void ForgetTargetInstance()
        {
            CloseTargetAiWindow();
            _targetService.SetTargetChrIns(0);
            _currentTargetChrIns = 0;
            IsValidTarget = false;
            SyncDisableAllExceptTargetHook();
        }

        private void RegisterHotkeys()
        {
            _hotkeyManager.RegisterAction(HotkeyActions.EnableTargetOptions,
                () => { IsTargetOptionsEnabled = !IsTargetOptionsEnabled; _notificationService?.ShowNotification(HotkeyActions.EnableTargetOptions); });
            _hotkeyManager.RegisterAction(HotkeyActions.KillTarget, () =>
                { ExecuteTargetAction(() => SetHp(0)); _notificationService?.ShowNotification(HotkeyActions.KillTarget); });
            _hotkeyManager.RegisterAction(HotkeyActions.SetTargetMaxHp, () =>
                { ExecuteTargetAction(() => SetHpPercentage(100)); _notificationService?.ShowNotification(HotkeyActions.SetTargetMaxHp); });
            _hotkeyManager.RegisterAction(HotkeyActions.SetTargetCustomHp, () =>
                { ExecuteTargetAction(SetCustomHp); _notificationService?.ShowNotification(HotkeyActions.SetTargetCustomHp); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowAllResistances, () =>
            {
                if (!IsTargetOptionsEnabled) IsTargetOptionsEnabled = true;
                _showAllResistances = !_showAllResistances;
                UpdateResistancesDisplay();
                _notificationService?.ShowNotification(HotkeyActions.ShowAllResistances);
            });
            _hotkeyManager.RegisterAction(HotkeyActions.FreezeTargetHp,
                () => { ExecuteOptionToggle(() => IsFreezeHealthEnabled = !IsFreezeHealthEnabled); _notificationService?.ShowNotification(HotkeyActions.FreezeTargetHp); });
            _hotkeyManager.RegisterAction(HotkeyActions.IncreaseTargetSpeed, () =>
                { ExecuteTargetAction(() => SetSpeed(Math.Min(5, TargetSpeed + 0.25f))); _notificationService?.ShowNotification(HotkeyActions.IncreaseTargetSpeed); });
            _hotkeyManager.RegisterAction(HotkeyActions.DecreaseTargetSpeed, () =>
                { ExecuteTargetAction(() => SetSpeed(Math.Max(0, TargetSpeed - 0.25f))); _notificationService?.ShowNotification(HotkeyActions.DecreaseTargetSpeed); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleTargetSpeed, () =>
                { ExecuteTargetAction(ToggleTargetSpeed); _notificationService?.ShowNotification(HotkeyActions.ToggleTargetSpeed); });
            _hotkeyManager.RegisterAction(HotkeyActions.IncrementForceAct, () =>
                ExecuteTargetAction(() =>
                {
                    if (ForceAct + 1 > 99) ForceAct = 0;
                    else ForceAct += 1;
                    _notificationService?.ShowNotification(HotkeyActions.IncrementForceAct);
                }));
            _hotkeyManager.RegisterAction(HotkeyActions.DecrementForceAct, () =>
                ExecuteTargetAction(() =>
                {
                    if (ForceAct - 1 < 0) ForceAct = 99;
                    else ForceAct -= 1;
                    _notificationService?.ShowNotification(HotkeyActions.DecrementForceAct);
                }));

            _hotkeyManager.RegisterAction(HotkeyActions.SetForceActToZero, () =>
                { ExecuteTargetAction(() => ForceAct = 0); _notificationService?.ShowNotification(HotkeyActions.SetForceActToZero); });
            _hotkeyManager.RegisterAction(HotkeyActions.DisableTargetAi,
                () => { ExecuteOptionToggle(() => IsFreezeAiEnabled = !IsFreezeAiEnabled); _notificationService?.ShowNotification(HotkeyActions.DisableTargetAi, IsFreezeAiEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.DisableAllExceptTargetAi,
                () => { ExecuteOptionToggle(() => IsDisableAllExceptTargetEnabled = !IsDisableAllExceptTargetEnabled); _notificationService?.ShowNotification(HotkeyActions.DisableAllExceptTargetAi, IsDisableAllExceptTargetEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.TargetNoStagger,
                () => { ExecuteOptionToggle(() => IsNoStaggerEnabled = !IsNoStaggerEnabled); _notificationService?.ShowNotification(HotkeyActions.TargetNoStagger, IsNoStaggerEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.TargetRepeatAct,
                () => { ExecuteOptionToggle(() => IsRepeatActEnabled = !IsRepeatActEnabled); _notificationService?.ShowNotification(HotkeyActions.TargetRepeatAct, IsRepeatActEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.TargetTargetingView,
                () => { ExecuteOptionToggle(() => IsTargetingViewEnabled = !IsTargetingViewEnabled); _notificationService?.ShowNotification(HotkeyActions.TargetTargetingView, IsTargetingViewEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowAttackInfo,
                () => { ExecuteWindowAction(() => IsShowAttackInfoEnabled = !IsShowAttackInfoEnabled); _notificationService?.ShowNotification(HotkeyActions.ShowAttackInfo, IsShowAttackInfoEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowDps,
                () => { ExecuteWindowAction(() => IsShowDpsEnabled = !IsShowDpsEnabled); _notificationService?.ShowNotification(HotkeyActions.ShowDps, IsShowDpsEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowDefenses,
                () => { ExecuteWindowAction(() => IsShowDefensesEnabled = !IsShowDefensesEnabled); _notificationService?.ShowNotification(HotkeyActions.ShowDefenses, IsShowDefensesEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowTargetSpEffects,
                () => { ExecuteWindowAction(() => IsShowSpEffectEnabled = !IsShowSpEffectEnabled); _notificationService?.ShowNotification(HotkeyActions.ShowTargetSpEffects, IsShowSpEffectEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ShowActsOverlay,
                () => { ExecuteWindowAction(() => IsShowActsOverlayEnabled = !IsShowActsOverlayEnabled); _notificationService?.ShowNotification(HotkeyActions.ShowActsOverlay, IsShowActsOverlayEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.TargetNoMove,
                () => { ExecuteOptionToggle(() => IsNoMoveEnabled = !IsNoMoveEnabled); _notificationService?.ShowNotification(HotkeyActions.TargetNoMove, IsNoMoveEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.TargetNoAttack,
                () => { ExecuteOptionToggle(() => IsNoAttackEnabled = !IsNoAttackEnabled); _notificationService?.ShowNotification(HotkeyActions.TargetNoAttack, IsNoAttackEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.PopoutResistances,
                () => { ExecuteWindowAction(() => IsResistancesWindowOpen = !IsResistancesWindowOpen); _notificationService?.ShowNotification(HotkeyActions.PopoutResistances); });
            _hotkeyManager.RegisterAction(HotkeyActions.ForceActSequence,
                () => { ExecuteTargetAction(ForceActSequence); _notificationService?.ShowNotification(HotkeyActions.ForceActSequence); });
            _hotkeyManager.RegisterAction(HotkeyActions.KillAllExceptTarget,
                () => { ExecuteTargetAction(KillAllBesidesTarget); _notificationService?.ShowNotification(HotkeyActions.KillAllExceptTarget); });
            _hotkeyManager.RegisterAction(HotkeyActions.ResetTargetPosition,
                () => { ExecuteTargetAction(ResetPosition); _notificationService?.ShowNotification(HotkeyActions.ResetTargetPosition); });
            _hotkeyManager.RegisterAction(HotkeyActions.TogglePoise, () => { ShowPoise = !ShowPoise; _notificationService?.ShowNotification(HotkeyActions.TogglePoise); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleSleep, () => { ShowSleep = !ShowSleep; _notificationService?.ShowNotification(HotkeyActions.ToggleSleep); });
            _hotkeyManager.RegisterAction(HotkeyActions.TogglePoison, () => { ShowPoison = !ShowPoison; _notificationService?.ShowNotification(HotkeyActions.TogglePoison); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleRot, () => { ShowRot = !ShowRot; _notificationService?.ShowNotification(HotkeyActions.ToggleRot); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleFrost, () => { ShowFrost = !ShowFrost; _notificationService?.ShowNotification(HotkeyActions.ToggleFrost); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleBleed, () => { ShowBleed = !ShowBleed; _notificationService?.ShowNotification(HotkeyActions.ToggleBleed); });
            _hotkeyManager.RegisterAction(HotkeyActions.AiInfo, () => { ExecuteTargetAction(OpenAiWindow); _notificationService?.ShowNotification(HotkeyActions.AiInfo, IsShowAiInfoEnabled); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleMadness, () => { ShowMadness = !ShowMadness; _notificationService?.ShowNotification(HotkeyActions.ToggleMadness); });
            _hotkeyManager.RegisterAction(HotkeyActions.ToggleDeathblight, () => { ShowDeathBlight = !ShowDeathBlight; _notificationService?.ShowNotification(HotkeyActions.ToggleDeathblight); });
            _hotkeyManager.RegisterAction(HotkeyActions.DrawStance, () => { IsDrawCritViewEnabled = !IsDrawCritViewEnabled; _notificationService?.ShowNotification(HotkeyActions.DrawStance); });
            _hotkeyManager.RegisterAction(HotkeyActions.DrawBackstab, () => { IsDrawBackstabViewEnabled = !IsDrawBackstabViewEnabled; _notificationService?.ShowNotification(HotkeyActions.DrawBackstab); });
            _hotkeyManager.RegisterAction(HotkeyActions.TriggerNextPhase,
                () => { ExecuteTargetAction(() => _phaseTransitionViewModel.TriggerPhase()); _notificationService?.ShowNotification(HotkeyActions.TriggerNextPhase); });
            _hotkeyManager.RegisterAction(HotkeyActions.PlayAnimation,
                () => { ExecuteTargetAction(PlayAnimation); _notificationService?.ShowNotification(HotkeyActions.PlayAnimation); });
        }

        private void ExecuteTargetAction(Action action)
        {
            if (!IsTargetOptionsEnabled)
            {
                IsTargetOptionsEnabled = true;
                Task.Run(async () =>
                {
                    await Task.Delay(100);
                    if (EnsureValidTarget()) action();
                });
                return;
            }

            if (!IsValidTarget) return;
            action();
        }

        private void ExecuteWindowAction(Action action)
        {
            if (!IsTargetOptionsEnabled)
            {
                IsTargetOptionsEnabled = true;
            }

            action();
        }

        // Options do not need a target: they are remembered and applied when one is locked on.
        private void ExecuteOptionToggle(Action toggle)
        {
            if (!IsTargetOptionsEnabled) IsTargetOptionsEnabled = true;
            toggle();
        }

        private bool EnsureValidTarget() => IsValidTarget || IsTargetValid();

        private void ToggleTargetSpeed()
        {
            if (!AreOptionsEnabled) return;

            if (!IsApproximately(TargetSpeed, DefaultSpeed))
            {
                _targetDesiredSpeed = TargetSpeed;
                SetSpeed(DefaultSpeed);
            }
            else if (_targetDesiredSpeed >= 0)
            {
                SetSpeed(_targetDesiredSpeed);
            }
        }

        private bool IsApproximately(float a, float b) => Math.Abs(a - b) < Epsilon;

        private void SetHp(object parameter)
        {
            if (!AreOptionsEnabled) return;
            _targetService.SetHp(Convert.ToInt32(parameter));
        }

        private void SetHpPercentage(object parameter)
        {
            if (!AreOptionsEnabled) return;
            int healthPercentage = Convert.ToInt32(parameter);
            int newHealth = MaxHealth * healthPercentage / 100;
            _targetService.SetHp(newHealth);
        }

        private void SetCustomHp()
        {
            if (!AreOptionsEnabled) return;
            if (!_customHpHasBeenSet) return;
            var (CustomHp, error) = ParseCustomHp();
            if (CustomHp == null)
            {
                MsgBox.Show(error, "Invalid Input");
                return;
            }

            {
                if (CustomHp > MaxHealth)
                    CustomHp = MaxHealth;

                _targetService.SetHp(CustomHp.Value);
            }
        }

        private (int? value, string error) ParseCustomHp()
        {
            var input = CustomHp?.Trim();
            if (string.IsNullOrEmpty(input))
                return (null, "Please enter a Value");

            if (input.EndsWith("%"))
            {
                if (double.TryParse(input.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture,
                        out var percent))
                    return ((int)(percent / 100.0 * MaxHealth), null);
                return (null, "Invalid percentage format");
            }

            if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var absolute))
                return (absolute, null);

            return (null, "Enter a number or percentage (e.g. 545 or 40%)");
        }

        private void TargetTick()
        {
            nint chrIns = _targetService.GetTargetChrIns();

            // Same address but another enemy: the instance was freed and the memory reused.
            bool isReused = chrIns != 0 && chrIns == _currentTargetChrIns && _lastTargetEntityId != 0
                            && _targetService.GetEntityId() != _lastTargetEntityId;

            if (isReused || !IsTargetValid())
            {
                // The panels keep the last values they showed.
                IsValidTarget = false;
                _isAutoForceActSequenceArmed = true;
                SyncDisableAllExceptTargetHook();
                TryReacquireLastTarget();
                return;
            }

            IsValidTarget = true;
            if (chrIns != _currentTargetChrIns)
            {
                ReleaseTarget(_currentTargetChrIns);
                _lastTargetEntityId = _targetService.GetEntityId();
                _isAutoForceActSequenceArmed = true;
                _actHistPrev0 = 0;
                _actHistPrev1 = 0;
                _lastHistAct = 0;
                ActHistoryGeneration = 0;
#if DEBUG
                uint entityId = _targetService.GetEntityId();
                int npcThinkParamId = _targetService.GetNpcThinkParamId();
                int chrId = _targetService.GetNpcChrId();
                uint npcParamId = _targetService.GetNpcParamId();
                Console.WriteLine(
                    $@"EntityId: {entityId} NpcThinkParamId: {npcThinkParamId} NpcParamId: {npcParamId} ChrId: {chrId}");
                var aiThink = _targetService.GetAiThinkPtr();
                Console.WriteLine($@"Locked on target chrIns: 0x{(long)chrIns:X} AiThink: 0x{(long)aiThink:X}");

#endif
                _phaseTransitionViewModel.OnTargetChanged(_targetService.GetNpcParamId());

                SyncRepeatAct(_targetService.IsTargetRepeating());
                SyncForceAct(_targetService.GetForceAct());

                ApplyOptionsToTarget();

                if (IsShowAiInfoEnabled)
                {
                    if (_currentTargetChrIns != 0 && _aiWindowService.HasAiWindow(_currentTargetChrIns))
                        UpdateAiWindow(_currentTargetChrIns, chrIns);
                    else
                        _aiWindowService.OpenAiWindow(CreateChrInsEntry(chrIns), activate: false);
                }

                _currentTargetChrIns = chrIns;
                RefreshResistancesWindow();
            }

            SyncDisableAllExceptTargetHook();

            ApplyAutoForceActSequence(chrIns);

            CurrentHealth = _targetService.GetCurrentHp();
            MaxHealth = _targetService.GetMaxHp();
            int rawLastAct = _targetService.GetLastAct();
            if (rawLastAct != 0 && rawLastAct != _lastHistAct)
            {
                _actHistPrev0 = _actHistPrev1;
                _actHistPrev1 = _lastHistAct;
                _lastHistAct = rawLastAct;
                ActHistoryGeneration++;
            }
            LastAct = rawLastAct;
            UpdateManagedForceActSequence(rawLastAct);
            CurrentAnimation = _targetService.GetCurrentAnimation();
            TargetSpeed = _targetService.GetSpeed();
            CurrentPoise = _targetService.GetCurrentPoise();
            MaxPoise = _targetService.GetMaxPoise();
            PoiseTimer = _targetService.GetPoiseTimer();
            _phaseTransitionViewModel.OnTick();

            Dist = _targetService.GetDist();

            UpdateResistances();
            UpdateImmunities();
            UpdateDefenses();


            if (IsShowAttackInfoEnabled || IsShowDpsEnabled)
            {
                bool isSessionTarget = _attackInfoViewModel.NotifyTargetChanged(chrIns);
                if (isSessionTarget)
                {
                    var attackInfo = _attackInfoService.PollAttackInfo();
                    if (attackInfo.Count > 0)
                        _attackInfoViewModel.AddAttacks(attackInfo);
                    _attackInfoViewModel.NotifyTarget(CurrentHealth);
                    _attackInfoViewModel.NotifyHpDelta(CurrentHealth, MaxHealth);
                }
                _attackInfoViewModel.RefreshDpsDisplay();
            }

            if (IsShowSpEffectEnabled)
            {
                var spEffects = _spEffectService.GetActiveSpEffectList(chrIns);
                _spEffectViewModel.RefreshEffects(spEffects);
            }
        }

        // Per-target options follow the target: the checkboxes say what is wanted, and whatever
        // is locked on (or found again after a reload) gets it. Options that are off leave the
        // enemy untouched, so the Enemies tab's own flags are never undone from here.
        private void ApplyOptionsToTarget()
        {
            if (_isFreezeAiEnabled) _targetService.ToggleTargetAi(true);
            if (_isNoAttackEnabled) _targetService.ToggleNoAttack(true);
            if (_isNoMoveEnabled) _targetService.ToggleNoMove(true);
            if (_isTargetingViewEnabled) _targetService.ToggleTargetingView(true);
            if (_isFreezeHealthEnabled) _targetService.ToggleTargetNoDamage(true);
            if (_isDrawCritViewEnabled) _targetService.SetDrawCritView(true);
            if (_isDrawBackstabViewEnabled) _targetService.SetDrawBackstabView(true);
        }

        // The previous target goes back to normal, if it still exists. Called before
        // _lastTargetEntityId moves on, so it still names that enemy: an address reused by
        // another character is left alone.
        private void ReleaseTarget(nint chrIns)
        {
            if (chrIns == 0 || !_chrInsService.GetNearbyChrInsEntries().Exists(e => e.ChrIns == chrIns)) return;
            if (_lastTargetEntityId != 0 && _chrInsService.GetEntityId(chrIns) != _lastTargetEntityId) return;

            if (_isFreezeAiEnabled) _chrInsService.ToggleTargetAi(chrIns, false);
            if (_isNoAttackEnabled) _chrInsService.ToggleNoAttack(chrIns, false);
            if (_isNoMoveEnabled) _chrInsService.ToggleNoMove(chrIns, false);
            if (_isTargetingViewEnabled) _chrInsService.ToggleTargetView(chrIns, false);
            if (_isFreezeHealthEnabled) _chrInsService.ToggleNoDamage(chrIns, false);
            if (_isDrawCritViewEnabled) _chrInsService.SetDrawCritView(chrIns, false);
            if (_isDrawBackstabViewEnabled) _chrInsService.SetDrawBackstabView(chrIns, false);
        }

        // Points the locked-on slot back at the last target once it exists again (boss revive,
        // reload, respawn). The next tick then treats it as a new target and applies the options.
        private void TryReacquireLastTarget()
        {
            if (_lastTargetEntityId == 0 || !AreOptionsEnabled) return;

            var now = DateTime.UtcNow;
            if (now < _nextReacquireAttempt) return;
            _nextReacquireAttempt = now + ReacquireInterval;

            foreach (var entry in _chrInsService.GetNearbyChrInsEntries())
            {
                if (_chrInsService.GetEntityId(entry.ChrIns) != _lastTargetEntityId) continue;
                if (_chrInsService.GetMaxHp(entry.ChrIns) <= 0) continue;

                _targetService.SetTargetChrIns(entry.ChrIns);
                return;
            }
        }

        // With no live target this hook would compare every enemy against an empty or stale slot
        // and freeze them all, so it is only in place while the target is live.
        private void SyncDisableAllExceptTargetHook()
        {
            bool shouldBeInstalled = _isDisableAllExceptTargetEnabled && CanWriteTarget;
            if (shouldBeInstalled == _isDisableAllExceptTargetInstalled) return;

            _targetService.ToggleDisableAllExceptTarget(shouldBeInstalled);
            _isDisableAllExceptTargetInstalled = shouldBeInstalled;
        }

        private bool CanWriteTarget => AreOptionsEnabled && IsValidTarget;

        private void SyncForceAct(int forceAct) =>
            SetProperty(ref _forceAct, forceAct, nameof(ForceAct));

        private void SyncRepeatAct(bool isRepeatActEnabled) =>
            SetProperty(ref _isRepeatActEnabled, isRepeatActEnabled, nameof(IsRepeatActEnabled));

        private void StartManagedForceActSequence(int[] acts)
        {
            StopManagedForceActSequence();
            _enemyService.UnhookForceAct();
            _autoForceActSequenceThinkParamId = _targetService.GetNpcThinkParamId();
            _autoForceActSequenceLastAppliedChrIns = _targetService.GetTargetChrIns();
            _managedForceActSequence = acts;
            _managedForceActSequenceIndex = 0;
            _managedForceActSequenceLastSeenAct = _targetService.GetLastAct();
            _isManagedForceActSequenceActive = true;
            SkipManagedForceActSequenceCurrentAct();
            if (!_isManagedForceActSequenceActive)
            {
                _targetService.ForceAct(0);
                SyncForceAct(0);
                ForceSeqVersion++;
                return;
            }

            ApplyManagedForceActSequenceCurrent();
            ForceSeqVersion++;
        }

        private void UpdateManagedForceActSequence(int rawLastAct)
        {
            if (!_isManagedForceActSequenceActive) return;

            int currentAct = _managedForceActSequence[_managedForceActSequenceIndex];
            _targetService.ForceAct(currentAct);

            if (rawLastAct == 0 || rawLastAct == _managedForceActSequenceLastSeenAct) return;

            _managedForceActSequenceLastSeenAct = rawLastAct;
            if (rawLastAct != currentAct) return;

            _managedForceActSequenceIndex++;

            SkipManagedForceActSequenceCurrentAct();

            if (_managedForceActSequenceIndex >= _managedForceActSequence.Length)
            {
                StopManagedForceActSequence();
                _targetService.ForceAct(0);
                SyncForceAct(0);
                return;
            }

            ApplyManagedForceActSequenceCurrent();
        }

        private void SkipManagedForceActSequenceCurrentAct()
        {
            while (_managedForceActSequenceIndex < _managedForceActSequence.Length &&
                   _managedForceActSequence[_managedForceActSequenceIndex] == _managedForceActSequenceLastSeenAct)
            {
                _managedForceActSequenceIndex++;
            }

            if (_managedForceActSequenceIndex >= _managedForceActSequence.Length)
            {
                StopManagedForceActSequence();
            }
        }

        private void ApplyManagedForceActSequenceCurrent()
        {
            int act = _managedForceActSequence[_managedForceActSequenceIndex];
            _targetService.ForceAct(act);
            SyncForceAct(act);
        }

        private void StopManagedForceActSequence()
        {
            if (!_isManagedForceActSequenceActive) return;

            _isManagedForceActSequenceActive = false;
            _managedForceActSequence = Array.Empty<int>();
            _managedForceActSequenceIndex = 0;
            _managedForceActSequenceLastSeenAct = 0;
        }

        private void UpdateResistances()
        {
            var resistData = _targetService.GetAllResistances();
            CurrentPoison = resistData.PoisonCurrent;
            MaxPoison = resistData.PoisonMax;
            CurrentRot = resistData.RotCurrent;
            MaxRot = resistData.RotMax;
            CurrentBleed = resistData.BleedCurrent;
            MaxBleed = resistData.BleedMax;
            CurrentFrost = resistData.FrostCurrent;
            MaxFrost = resistData.FrostMax;
            CurrentSleep = resistData.SleepCurrent;
            MaxSleep = resistData.SleepMax;
            CurrentMadness = resistData.MadnessCurrent;
            MaxMadness = resistData.MadnessMax;
            CurrentDeathBlight = resistData.DeathBlightCurrent;
            MaxDeathBlight = resistData.DeathBlightMax;
        }

        private void UpdateImmunities()
        {
            bool[] immunities = _targetService.GetImmunities();
            IsSleepImmune = immunities[0];
            IsPoisonImmune = immunities[1];
            IsRotImmune = immunities[2];
            IsFrostImmune = immunities[3];
            IsBleedImmune = immunities[4];
            IsMadnessImmune = immunities[5];
            IsDeathBlightImmune = immunities[6];
        }

        private void UpdateDefenses()
        {
            float[] defenses = _targetService.GetDefenses();
            StandardDefense = (1 - defenses[0]) * 100;
            SlashDefense = (1 - defenses[1]) * 100;
            StrikeDefense = (1 - defenses[2]) * 100;
            ThrustDefense = (1 - defenses[3]) * 100;
            MagicDefense = (1 - defenses[4]) * 100;
            FireDefense = (1 - defenses[5]) * 100;
            LightningDefense = (1 - defenses[6]) * 100;
            HolyDefense = (1 - defenses[7]) * 100;
        }

        private bool IsTargetValid()
        {
            long chrIns = _targetService.GetTargetChrIns();
            if (chrIns == 0)
            {
                DiagnosticsLogger.LogThrottled("InvalidTarget-ChrInsZero", "IsTargetValid failed: target chrIns is 0x0");
                return false;
            }

            float health = _targetService.GetCurrentHp();
            float maxHealth = _targetService.GetMaxHp();
            if (health < 0 || maxHealth <= 0 || health > 10000000 || maxHealth > 10000000)
            {
                DiagnosticsLogger.LogThrottled(
                    $"InvalidTarget-Health-{chrIns:X}",
                    $"IsTargetValid failed: chrIns=0x{chrIns:X} health={health} maxHealth={maxHealth}");
                return false;
            }

            if (health > maxHealth * 1.5)
            {
                DiagnosticsLogger.LogThrottled(
                    $"InvalidTarget-HealthRatio-{chrIns:X}",
                    $"IsTargetValid failed: chrIns=0x{chrIns:X} health={health} maxHealth={maxHealth} ratioTooHigh=true");
                return false;
            }

            var position = _targetService.GetLocalCoords();

            if (float.IsNaN(position.X) || float.IsNaN(position.Y) || float.IsNaN(position.Z))
            {
                DiagnosticsLogger.LogThrottled(
                    $"InvalidTarget-NaNPosition-{chrIns:X}",
                    $"IsTargetValid failed: chrIns=0x{chrIns:X} position=({position.X}, {position.Y}, {position.Z}) containsNaN=true");
                return false;
            }

            if (Math.Abs(position.X) > 10000 || Math.Abs(position.Y) > 10000 || Math.Abs(position.Z) > 10000)
            {
                DiagnosticsLogger.LogThrottled(
                    $"InvalidTarget-PositionRange-{chrIns:X}",
                    $"IsTargetValid failed: chrIns=0x{chrIns:X} position=({position.X}, {position.Y}, {position.Z}) outOfRange=true");
                return false;
            }

            return true;
        }

        private void KillAllBesidesTarget() => _targetService.KillAllBesidesTarget();

        private void ForceActSequence()
        {
            var now = DateTime.UtcNow;
            if (now - _forceActSequenceLastExecuted < ForceActSequenceCooldown) return;
            _forceActSequenceLastExecuted = now;

            _isAutoForceActSequenceArmed = false;

            if (!TryParseActSequence(out int[] acts, out string error))
            {
                MsgBox.Show(error);
                return;
            }

            IsRepeatActEnabled = false;

            StartManagedForceActSequence(acts);
        }

        private void ApplyAutoForceActSequence(nint chrIns)
        {
            if (!_isAutoForceActSequenceEnabled || !_isAutoForceActSequenceArmed) return;
            if (_isManagedForceActSequenceActive) return;

            _isAutoForceActSequenceArmed = false;

            if (!IsAutoForceActSequenceTargetEligible(chrIns)) return;
            if (!TryParseActSequence(out int[] acts, out _)) return;

            IsRepeatActEnabled = false;

            StartManagedForceActSequence(acts);
        }

        private bool IsAutoForceActSequenceTargetEligible(nint chrIns)
        {
            // Acts are indices into the target NpcThinkParam, so they only mean something on the
            // enemy the sequence was forced on. A second phase usually swaps the think param.
            if (_autoForceActSequenceThinkParamId.HasValue &&
                _targetService.GetNpcThinkParamId() != _autoForceActSequenceThinkParamId.Value)
                return false;

            // Only replay on a fresh fight, so unlocking and relocking mid fight changes nothing.
            if (chrIns != _autoForceActSequenceLastAppliedChrIns) return true;

            int maxHp = _targetService.GetMaxHp();
            return maxHp > 0 && _targetService.GetCurrentHp() >= maxHp;
        }

        private bool TryParseActSequence(out int[] acts, out string error)
        {
            acts = Array.Empty<int>();

            if (string.IsNullOrWhiteSpace(ActSequence))
            {
                error = "Sequence of acts is empty";
                return false;
            }

            string[] parts = ActSequence.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 10)
            {
                error = "Sequence can contain at most 10 acts";
                return false;
            }

            var parsed = new int[parts.Length];

            for (int i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int act) ||
                    act < 0 || act > 99)
                {
                    error = "Invalid act: " + parts[i];
                    return false;
                }

                parsed[i] = act;
            }

            acts = parsed;
            error = null;
            return true;
        }

        private void OpenDefenseWindow()
        {
            _defensesWindow = new DefensesWindow
            {
                DataContext = this
            };

            _defensesWindow.Closed += (s, e) =>
            {
                _defensesWindow = null;
                _isShowDefensesEnabled = false;
            };
            _defensesWindow.Show();
        }

        private void CloseDefensesWindow()
        {
            if (_defensesWindow == null || !_defensesWindow.IsVisible) return;
            _defensesWindow.Close();
            _defensesWindow = null;
        }

        private void OpenAttackInfoWindow()
        {
            if (_attackInfoWindow != null) return;
            _attackInfoWindow = new AttackInfoWindow
            {
                DataContext = _attackInfoViewModel
            };

            _attackInfoWindow.Closed += (s, e) =>
            {
                _attackInfoWindow = null;
                IsShowAttackInfoEnabled = false;
            };
            _attackInfoWindow.Show();
        }

        private void CloseAttackInfoWindow()
        {
            if (_attackInfoWindow == null || !_attackInfoWindow.IsVisible) return;
            _attackInfoWindow.Close();
            _attackInfoWindow = null;
        }

        private void OpenDpsOverlay()
        {
            if (_dpsOverlayWindow != null) return;
            _dpsOverlayWindow = new DpsOverlayWindow
            {
                DataContext = _attackInfoViewModel
            };
            _dpsOverlayWindow.Closed += (s, e) =>
            {
                _dpsOverlayWindow = null;
                IsShowDpsEnabled = false;
            };
            _dpsOverlayWindow.Show();
        }

        private void CloseDpsOverlay()
        {
            if (_dpsOverlayWindow == null || !_dpsOverlayWindow.IsVisible) return;
            _dpsOverlayWindow.Close();
            _dpsOverlayWindow = null;
        }

        private void UpdateResistancesDisplay()
        {
            if (!IsTargetOptionsEnabled) return;
            if (_showAllResistances)
            {
                ShowPoise = true;
                ShowSleep = true;
                ShowPoison = true;
                ShowRot = true;
                ShowFrost = true;
                ShowBleed = true;
                ShowMadness = true;
                ShowDeathBlight = true;
            }
            else
            {
                ShowPoise = false;
                ShowSleep = false;
                ShowPoison = false;
                ShowRot = false;
                ShowFrost = false;
                ShowBleed = false;
                ShowMadness = false;
                ShowDeathBlight = false;
            }

            RefreshResistancesWindow();
        }

        private void UpdateShowAllState()
        {
            _showAllResistances = ShowPoise && ShowSleep && ShowPoison && ShowRot && ShowFrost && ShowBleed &&
                                  ShowMadness && ShowDeathBlight;
            OnPropertyChanged(nameof(ShowAllResistances));
        }

        private void OpenResistancesWindow()
        {
            if (_resistancesWindowWindow != null && _resistancesWindowWindow.IsVisible) return;

            ShowCombatInfo = SettingsManager.Default.ResistancesShowCombatInfo;

            _resistancesWindowWindow = new ResistancesWindow
            {
                DataContext = this
            };
            _resistancesWindowWindow.Closed += (s, e) => _isResistancesWindowOpen = false;
            _resistancesWindowWindow.Show();
        }

        private void CloseResistancesWindow()
        {
            if (_resistancesWindowWindow == null || !_resistancesWindowWindow.IsVisible) return;
            _resistancesWindowWindow.Close();
            _resistancesWindowWindow = null;
        }

        private void RefreshResistancesWindow()
        {
            // DataContext is already set to 'this' when the window is opened;
            // INotifyPropertyChanged handles all updates automatically.
        }

        private void OpenSpEffectsWindow()
        {
            _spEffectsWindow = new SpEffectsWindow
            {
                DataContext = _spEffectViewModel,
                Title = "Target Active Special Effects"
            };
            _spEffectsWindow.Closed += (s, e) =>
            {
                _spEffectsWindow = null;
                IsShowSpEffectEnabled = false;
            };
            _spEffectsWindow.Show();
        }

        private void CloseSpEffectsWindow()
        {
            if (_spEffectsWindow == null || !_spEffectsWindow.IsVisible) return;
            _spEffectsWindow.Close();
            _spEffectsWindow = null;
        }

        private void ResetPosition()
        {
            var entityId = _targetService.GetEntityId();
            _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ResetCharacterPosition(entityId));
        }

        private void PlayAnimation()
        {
            if (!AreOptionsEnabled) return;
            if (!int.TryParse(ForceAnimationId?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out int animationId))
            {
                MsgBox.Show("Enter a valid animation ID", "Invalid Input");
                return;
            }

            uint entityId = _targetService.GetEntityId();
            _emevdService.ExecuteEmevdCommand(Emevd.EmevdCommands.ForceAnimationPlayback(entityId, animationId));
        }

        private void OpenAiWindow()
        {
            var chrInsEntry = CreateChrInsEntry(_currentTargetChrIns);

            _aiWindowService.OpenAiWindow(chrInsEntry);
        }

        private void UpdateAiWindow(nint oldTarget, nint newTarget)
        {
            var newEntry = CreateChrInsEntry(newTarget);
            _aiWindowService.UpdateAiWindow(oldTarget, newEntry);
        }

        private ChrInsEntry CreateChrInsEntry(nint currentTargetChrIns)
        {
            return new ChrInsEntry(currentTargetChrIns)
            {
                ChrId = _targetService.GetNpcChrId(),
                NpcParamId = _targetService.GetNpcParamId(),
                NpcThinkParamId = _targetService.GetNpcThinkParamId(),
                Name = "Current Target"
            };
        }

        private void CloseTargetAiWindow() => _aiWindowService.CloseSpecificWindow(_currentTargetChrIns);

        #endregion

        #region Public Methods

        public void SetSpeed(double value) => TargetSpeed = (float)value;
        public PhaseTransitionViewModel PhaseTransition => _phaseTransitionViewModel;

        public void ResetToggles()
        {
            IsFreezeAiEnabled = false;
            IsNoAttackEnabled = false;
            IsNoMoveEnabled = false;
            IsRepeatActEnabled = false;
            IsFreezeHealthEnabled = false;
            IsTargetingViewEnabled = false;
            IsNoStaggerEnabled = false;
            IsDisableAllExceptTargetEnabled = false;
            IsShowDefensesEnabled = false;
            IsShowAttackInfoEnabled = false;
            IsShowDpsEnabled = false;
            IsShowSpEffectEnabled = false;
            IsShowAiInfoEnabled = false;
            IsDrawCritViewEnabled = false;
            IsDrawBackstabViewEnabled = false;
            ShowAllResistances = false;
        }

        #endregion
    }
}
