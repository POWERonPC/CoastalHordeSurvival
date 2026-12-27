using System;
using System.Collections;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AI;

namespace CoastalHordeSurvival
{
    public enum SurvivalPhase
    {
        Inactive = 0,
        ScavengePrep = 1,
        WavePausedIndoors = 2,
        WaveCombat = 3,
        InterWaveBreather = 4,
        ExtractionToQuonset = 5,
        CampaignVictory = 6
    }

    public class TrackedWavePredator
    {
        public BaseAi Ai;
        public FrozenZombieEntity Zombie;
        public IntPtr NativePtr;
        public PredatorKind Kind;
        public float SpawnTime;
        public Vector3 LastProgressPos;
        public float LastProgressCheckTime;
        public float FleeingAccumulatedSeconds;
        public Vector3 LastWatchdogPos;
        public float FloatingOrFrozenSeconds;

        // последнее известное состояние: при выходе через дверь модель исчезает раньше, чем мод успевает её спросить
        public float HpFraction = 1f;
        public bool MaskBroken;

        public int Grabs;
        public float NextRetreatTime;
        public float NextPounceWarnTime;
        public float NextStalkTime;
        public bool VoiceStopped;

        public float WayCheckTime;
        public float WayCheckDist;
        public Vector3 WayCheckPos;
        public Vector3 WayCheckPlayer;
        public int Detours;
        public Vector3? Goal;
            public float NextOrderTime;
        public Vector3 OrderPos;
        public int Order;
        public int Orders;
        public bool OrderLogged;

        public void RememberWounds()
        {
            if (Zombie != null)
            {
                HpFraction = Zombie.CurrentHp / Mathf.Max(1f, Zombie.MaxHp);
                MaskBroken = Zombie.BoneMaskObject != null && Zombie.BoneArmorHitsRemaining <= 0;
            }
            else if (Ai != null) HpFraction = Ai.m_CurrentHP / Mathf.Max(1f, Ai.m_MaxHP);
        }

        public bool IsUndead => Zombie != null || WaveDefinitions.IsUndeadWalkerKind(Kind);

        public Vector3 GetPosition()
        {
            if (Zombie != null) return Zombie.Position;
            if (Ai != null) return Ai.transform.position;
            return Vector3.zero;
        }

        public bool IsDeadOrDestroyed()
        {
            if (Zombie != null)
                return Zombie.IsDead || Zombie.Root == null;
            return Ai == null || !Ai.gameObject.activeInHierarchy || Ai.GetAiMode() == AiMode.Dead;
        }
    }

    public static partial class WaveDirector
    {
        public static SurvivalPhase Phase = SurvivalPhase.Inactive;
        public static int CurrentWaveNumber = 0;
        public static float CountdownTimer = 150f;
        public static int TotalWaveEnemyCount = 0;
        public static int TotalKillsAllWaves = 0;
        public static string CurrentWeatherLabel = "Ясно";
        public static WaveBlueprint ActiveBlueprint;
        public static bool IsFinalAuroraSiegeActive = false;
        public static float RunElapsedSeconds = 0f;
        public static bool ShowVictoryBannerCard = false;

        public static bool IsPausedIndoors = false;
        public static bool IsPausedTimedAction = false;
        public static string PauseReasonRu = string.Empty;

        public static bool IsAnyPauseActive => IsPausedIndoors || IsPausedTimedAction;

        public const float DefaultScavengePrepSeconds = 150f;
        public const float InterWaveBreatherSeconds = 115f;

        public static readonly List<TrackedWavePredator> LivingWavePredators = new List<TrackedWavePredator>();

        // Authoritative list of unslain threats in the current wave — preserved 100% across doorway 'Empty' unloads!
        private static readonly List<PredatorKind> _authoritativeRemainingPredators = new List<PredatorKind>();
        private static readonly List<PredatorKind> _pausedRemainingPredators = new List<PredatorKind>();
        private static readonly Dictionary<string, GameObject> _wildlifePrefabCache = new Dictionary<string, GameObject>(StringComparer.OrdinalIgnoreCase);

        private static string _currentScene = string.Empty;
        private static bool _isOutdoorSceneActivelyLoaded = false;
        private static float _nextAiRedirectTime = 0f;
        private static float _lastAiTickTime = 0f;
        private static int _lastWarnedSecond = -1;
        private static bool _spawningCoroutineActive = false;
        private static int _spawnGenerationId = 0;
        private static float _outdoorStableSinceTime = 0f;
        private static float _nextRoofCheckTime = 0f;
        private static bool _cachedRoofShelter = false;
        private static float _continuousRoofShelterSeconds = 0f;
        private static bool _roofShelterCommitted = false;
        private static float _struggleRecoveryUntilTime = 0f;
        private static float _nextCabinFeverClearTime = 0f;

        public static bool IsPlayerInStruggleOrRecoveryGrace()
        {
            try
            {
                var ps = GameManager.GetPlayerStruggleComponent();
                if (ps != null && ps.m_Active)
                {
                    _struggleRecoveryUntilTime = Time.time + 2.8f;
                    return true;
                }
            }
            catch { }

            return Time.time < _struggleRecoveryUntilTime;
        }

        public static int PausedRemainingEnemyCount => _pausedRemainingPredators.Count > 0
            ? _pausedRemainingPredators.Count
            : _authoritativeRemainingPredators.Count;

        public static int CurrentWaveAliveOrRemainingCount => Phase == SurvivalPhase.WavePausedIndoors
            ? PausedRemainingEnemyCount
            : Mathf.Max(LivingWavePredators.Count, _authoritativeRemainingPredators.Count);

        public static bool IsDenseFogOrBlizzardActive()
        {
            if (ActiveBlueprint == null || Phase == SurvivalPhase.ScavengePrep)
                return false;
            return ActiveBlueprint.Weather == WeatherStage.DenseFog
                || ActiveBlueprint.Weather == WeatherStage.Blizzard
                || ActiveBlueprint.Weather == WeatherStage.ElectrostaticFog;
        }

        public static void StartNewSurvivalRun(string activeScene)
        {
            RunStore.ForgetPending();
            ResetRunExtras();
            _currentScene = activeScene ?? string.Empty;
            _isOutdoorSceneActivelyLoaded = WaveDefinitions.IsOutdoorCoastalScene(_currentScene);
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            ClearActiveWavePredators();
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();

            CurrentWaveNumber = 0;
            TotalKillsAllWaves = 0;
            IsFinalAuroraSiegeActive = false;
            RunElapsedSeconds = 0f;
            ShowVictoryBannerCard = false;
            AchievementManager.ResetPerRunCounters();
            Phase = SurvivalPhase.ScavengePrep;
            CountdownTimer = DefaultScavengePrepSeconds;
            _lastWarnedSecond = -1;

            RefreshPauseStates();
            StartAtDawn();

            if (_isOutdoorSceneActivelyLoaded)
            {
                RebuildOutdoorObjects();
                ApplyWeatherStage(WeatherStage.Clear, WindStrength.Calm, forceNightAurora: false);
            }
            else if (WaveDefinitions.IsCoastalHighwayScene(_currentScene, runAlreadyActive: true))
            {
                LootCacheManager.MaybeSpawnIndoorBuildingStash(_currentScene);
            }

            CurrentWeatherLabel = "Ясно (подготовка)";

            if (IsPausedIndoors)
                Announce($"ОПЕРАЦИЯ «{RunMode.TitleUpper}»: Таймер на паузе в помещении! Возьмите снаряжение и выходите зажигать маяки на шоссе!", 6.5f);
            else
                Announce($"ОПЕРАЦИЯ «{RunMode.TitleUpper}»: Зажгите маяки (золотые фонари на столбах), отбивая волны, и прорвитесь в Гараж «Куонсет»!", 6.5f);
        }

        public static void StopSurvivalRun()
        {
            if (Phase != SurvivalPhase.Inactive)
            {
                // забег не бросаем: F5 продолжит его с этого же места
                ManualPaused = true;
                _manualPausePhase = Phase;
                AddLivingWounds(_wounds);
                if (_pausedRemainingPredators.Count == 0)
                    _pausedRemainingPredators.AddRange(_authoritativeRemainingPredators);
            }
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            Phase = SurvivalPhase.Inactive;
            ClearActiveWavePredators();
            LootCacheManager.ClearOutdoorBeaconVisuals();
            SignalBonfireManager.ClearSceneBonfireObjects();
            var (weather, wind, aurora) = (_weatherNow, _windNow, _auroraNow);
            ApplyWeatherStage(WeatherStage.PartlyCloudy, WindStrength.SlightlyWindy, forceNightAurora: false);
            (_weatherNow, _windNow, _auroraNow) = (weather, wind, aurora);
            Announce($"Операция «{RunMode.TitleUpper.ToLower()}» на паузе. Прогресс сохранён (F5 – продолжить, Alt+F5 – начать заново).", 4f);
        }

        public static void OnDoorwayUnloadTransition()
        {
            _isOutdoorSceneActivelyLoaded = false;
            _spawnGenerationId++;
            _spawningCoroutineActive = false;

            if (Phase == SurvivalPhase.WaveCombat)
            {
                IsPausedIndoors = true;
                PauseReasonRu = "в здании";
                PauseActiveWaveForShelter(silentAnnouncement: true);
            }
            else
            {
                FrozenZombieManager.ClearAllZombies();
            }
        }

        public static void OnSceneInitialized(string sceneName)
        {
            _currentScene = sceneName ?? string.Empty;
            _isOutdoorSceneActivelyLoaded = WaveDefinitions.IsOutdoorCoastalScene(_currentScene);
            _cachedRoofShelter = false;
            _continuousRoofShelterSeconds = 0f;
            _roofShelterCommitted = false;
            LootCacheManager.OnSceneTransition(_currentScene);
            SignalBonfireManager.OnSceneTransition();

            bool runActive = (Phase != SurvivalPhase.Inactive);
            if (!WaveDefinitions.IsCoastalHighwayScene(_currentScene, runActive || RunStore.ReloadPending || RunStore.HasPending))
                return;

            // Check Grand Finale Victory Trigger: Entering Festive Quonset Garage during Extraction!
            if ((Phase == SurvivalPhase.ExtractionToQuonset || ChaseActive) &&
                _currentScene.Equals("QuonsetGasStation", StringComparison.OrdinalIgnoreCase))
            {
                CompleteCampaignVictoryInsideQuonset();
                return;
            }

            if (!_isOutdoorSceneActivelyLoaded)
            {
                IsPausedIndoors = true;
                PauseReasonRu = "в здании";
                if (Phase == SurvivalPhase.WaveCombat)
                {
                    PauseActiveWaveForShelter(silentAnnouncement: false);
                }
                else if (Phase == SurvivalPhase.WavePausedIndoors)
                {
                    Announce($"{(_ambushActive ? "ЗАСАДА" : $"ВОЛНА {CurrentWaveNumber}")} НА ПАУЗЕ (в здании). Осталось угроз снаружи: {PausedRemainingEnemyCount} / {TotalWaveEnemyCount}.", 4.5f);
                }
            }
            else
            {
                _outdoorStableSinceTime = Time.time;
            }

            MelonCoroutines.Start(DelayedSceneReadyCoroutine(_currentScene));
        }

        private static IEnumerator DelayedSceneReadyCoroutine(string targetScene)
        {
            yield return new WaitForSeconds(1.1f);
            if (!string.Equals(_currentScene, targetScene, StringComparison.OrdinalIgnoreCase))
                yield break;

            _isOutdoorSceneActivelyLoaded = WaveDefinitions.IsOutdoorCoastalScene(_currentScene);
            while (RunStore.ReloadPending)
            {
                yield return new WaitForSeconds(0.5f);
                if (!string.Equals(_currentScene, targetScene, StringComparison.OrdinalIgnoreCase)) yield break;
            }
            RunStore.ApplyPending();
            RefreshPauseStates();

            if (Phase == SurvivalPhase.Inactive)
            {
                if (ManualPaused) yield break;
                if (WaveDefinitions.IsCoastalHighwayScene(_currentScene, runAlreadyActive: false))
                {
                    StartNewSurvivalRun(_currentScene);
                }
                yield break;
            }

            if (_isOutdoorSceneActivelyLoaded)
            {
                LootCacheManager.EnsureCoastalRegionCachesSpawned();
                SignalBonfireManager.EnsureSignalBonfiresSpawned();

                if (Phase == SurvivalPhase.ExtractionToQuonset || Phase == SurvivalPhase.CampaignVictory)
                {
                    ApplyWeatherStage(WeatherStage.ClearAurora, WindStrength.SlightlyWindy, forceNightAurora: true);
                }
                else if (ActiveBlueprint != null && (Phase == SurvivalPhase.WaveCombat || Phase == SurvivalPhase.WavePausedIndoors))
                {
                    ApplyWeatherStage(ActiveBlueprint.Weather, ActiveBlueprint.Wind, ActiveBlueprint.ForceNightAurora);
                }
            }
            else
            {
                LootCacheManager.MaybeSpawnIndoorBuildingStash(_currentScene);
            }
        }

        public static void ForceSkipToNextWave()
        {
            if (Phase == SurvivalPhase.Inactive)
            {
                ResumeOrStart(_currentScene);
            }

            RefreshPauseStates();

            if (Phase == SurvivalPhase.ExtractionToQuonset)
            {
                Announce("Финальный штурм Авроры уже отбит! Зайдите внутрь праздничного Гаража «Куонсет» для ПОБЕДЫ!", 4.0f);
                return;
            }
            if (Phase == SurvivalPhase.CampaignVictory)
            {
                ShowVictoryBannerCard = true;
                Announce("Операция завершена победой! Нажмите Alt+F5, если хотите начать новый забег.", 3.5f);
                return;
            }

            if (Phase == SurvivalPhase.ScavengePrep || Phase == SurvivalPhase.InterWaveBreather)
            {
                if (IsPausedIndoors)
                {
                    CountdownTimer = 0.5f;
                    Announce($"Таймер сброшен! Выйдите из укрытия ({PauseReasonRu}) наружу — волна атакует сразу!", 4.0f);
                }
                else
                {
                    CountdownTimer = 0.1f;
                }
            }
            else if (Phase == SurvivalPhase.WavePausedIndoors)
            {
                Announce($"Волна {CurrentWaveNumber} ждёт снаружи (осталось {PausedRemainingEnemyCount} из {TotalWaveEnemyCount})! Выйдите из помещения для боя!", 3.5f);
            }
            else if (Phase == SurvivalPhase.WaveCombat && _authoritativeRemainingPredators.Count == 0 && !SpawningNow)
            {
                OnWaveCleared();
            }
            else
            {
                Announce($"Сначала отбейте текущую волну (осталось угроз: {CurrentWaveAliveOrRemainingCount})!", 2.8f);
            }
        }

        /// <summary>
        /// Instant on-demand Zombie Horde Wave (Alt + F10) so the player can summon Frozen Walkers anytime!
        /// </summary>
        public static void ForceLaunchZombieWaveNow()
        {
            if (Phase == SurvivalPhase.Inactive)
            {
                ResumeOrStart(_currentScene);
            }

            RefreshPauseStates();

            if (Phase == SurvivalPhase.ExtractionToQuonset)
            {
                Announce("Финальный штурм Авроры уже отбит! Зайдите внутрь праздничного Гаража «Куонсет» для ПОБЕДЫ!", 4.0f);
                return;
            }
            if (Phase == SurvivalPhase.CampaignVictory)
            {
                ShowVictoryBannerCard = true;
                Announce("Операция завершена победой! Нажмите Alt+F5, если хотите начать новый забег.", 3.5f);
                return;
            }
            if (ChaseActive)
            {
                Announce("За вами погоня: бегите в гараж «Куонсет»!", 3f);
                return;
            }
            if (IsFinalAuroraSiegeActive)
            {
                Announce("Идёт финальный штурм: волну мертвецов сейчас вызвать нельзя.", 3f);
                return;
            }
            ClearActiveWavePredators();
            _ambushActive = false;
            _wounds.Clear();

            if (CurrentWaveNumber < 4)
                CurrentWaveNumber = 4;
            else
                CurrentWaveNumber++;

            var zombieBp = WaveDefinitions.BuildSpecialZombieHordeWave(CurrentWaveNumber);
            HordeRules.ScaleEnemies(zombieBp.Enemies, RunMode.Difficulty);
            ResetWaveExtras();

            if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
            {
                ActiveBlueprint = zombieBp;
                CurrentWeatherLabel = zombieBp.WeatherNameRu;
                _authoritativeRemainingPredators.Clear();
                _pausedRemainingPredators.Clear();
                foreach (var g in zombieBp.Enemies)
                {
                    for (int c = 0; c < g.Count; c++)
                    {
                        _authoritativeRemainingPredators.Add(g.Kind);
                        _pausedRemainingPredators.Add(g.Kind);
                    }
                }
                TotalWaveEnemyCount = _authoritativeRemainingPredators.Count;
                Phase = SurvivalPhase.WavePausedIndoors;
                Announce("ВОЛНА ОЖИВШИХ МЕРТВЕЦОВ ГОТОВА СНАРУЖИ! Выйдите из помещения, чтобы принять бой!", 5.0f);
                return;
            }

            LaunchBlueprintNow(zombieBp);
        }

        public static void OnUpdate()
        {
            if (GameManager.m_IsPaused) return;
            if (Phase != SurvivalPhase.Inactive || _destroyAfterStruggle.Count > 0) UpdateStruggle();
            if (Phase == SurvivalPhase.Inactive) return;
            UpdateMessages();
            if (!WaveDefinitions.IsCoastalHighwayScene(_currentScene, runAlreadyActive: true)) return;

            UpdateFireRescue();
            UpdateSaveRequest();

            bool wasIndoors = IsPausedIndoors;
            RefreshPauseStates();
            if (wasIndoors && !IsPausedIndoors)
            {
                _outdoorStableSinceTime = Time.time;
            }

            if (Phase != SurvivalPhase.CampaignVictory)
            {
                RunElapsedSeconds += Time.deltaTime;
            }

            if (_isOutdoorSceneActivelyLoaded)
            {
                LootCacheManager.UpdateCacheProximityAndPulse(Time.time);
                SignalBonfireManager.UpdateBonfires(Time.time);
                Transform me = GameManager.GetPlayerTransform();
                if (me != null) BonfireTasks.Update(Time.deltaTime, me.position);
                // Hold undead melee & pursuit while paused OR while locked in a wildlife struggle cutscene (+2.8s recovery grace!)
                bool holdZombies = IsPausedTimedAction || IsPausedIndoors || UndeadHeld || IsPlayerInStruggleOrRecoveryGrace();
                FrozenZombieManager.UpdateAllZombies(Time.deltaTime, holdForTimeLapse: holdZombies);
            }

            if (Time.time >= _nextCabinFeverClearTime)
            {
                _nextCabinFeverClearTime = Time.time + 15f;
                try { GameManager.GetCabinFeverComponent()?.ClearCabinFeverRisk(); } catch { }
            }

            switch (Phase)
            {
                case SurvivalPhase.ScavengePrep:
                case SurvivalPhase.InterWaveBreather:
                    UpdateCountdownPhase();
                    break;

                case SurvivalPhase.WavePausedIndoors:
                    UpdateShelterPressure();
                    UpdatePausedWaveIndoors();
                    break;

                case SurvivalPhase.WaveCombat:
                    UpdateActiveWaveCombat();
                    break;

                case SurvivalPhase.ExtractionToQuonset:
                    UpdateChase();
                    break;

                case SurvivalPhase.CampaignVictory:
                    break;
            }
        }

        public static void OnSignalBonfireLit(ActiveSignalBonfire bonfire, int litCount, int totalRequired)
        {
            if (Phase == SurvivalPhase.ExtractionToQuonset || Phase == SurvivalPhase.CampaignVictory)
                return;

            if (litCount < totalRequired)
            {
                Announce($"КОСТЁР ЗАЖЖЁН: {litCount} / {totalRequired} («{bonfire.NameRu}»)! {SignalBonfireManager.LastGiftText}", 6.0f);
                RequestSave();
                return;
            }

            // ALL 12 SIGNAL BONFIRES ARE LIT! Launch the Climactic Final Aurora Extraction Siege!
            if (!IsFinalAuroraSiegeActive)
            {
                LaunchFinalAuroraExtractionSiege();
            }
        }

        private static void LaunchFinalAuroraExtractionSiege()
        {
            IsFinalAuroraSiegeActive = true;
            _ambushActive = false;
            _tailSeconds = 0f;
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            ClearActiveWavePredators();

            CurrentWaveNumber = Mathf.Max(7, CurrentWaveNumber + 1);
            if (_isOutdoorSceneActivelyLoaded)
            {
                LootCacheManager.SpawnEmergencySupplyDropNearPlayer(CurrentWaveNumber);
            }

            if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
            {
                LaunchFinalStage(1);
                RequestSave();
                Announce("ВСЕ КОСТРЫ ЗАЖЖЕНЫ! Снаружи начинается ФИНАЛЬНЫЙ ШТУРМ АВРОРЫ — выйдите и отбейте последнюю орду!", 6.5f);
                return;
            }

            LaunchFinalStage(1);
            RequestSave();
            Announce("ВСЕ КОСТРЫ ГОРЯТ! ФИНАЛЬНЫЙ ШТУРМ АВРОРЫ: отбейте три этапа и прорывайтесь в праздничный Гараж «Куонсет»!", 7.0f);
        }

        private static void BeginQuonsetExtractionPhase()
        {
            IsFinalAuroraSiegeActive = false;
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            ClearActiveWavePredators();
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();

            Phase = SurvivalPhase.ExtractionToQuonset;
            ResetChase();
            _chaseNext = Time.time + 12f;
            CurrentWeatherLabel = "Сияние Победы (Аврора)";
            ApplyWeatherStage(WeatherStage.ClearAurora, WindStrength.SlightlyWindy, forceNightAurora: true);

            try
            {
                GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(30f, DamageSource.Unspecified);
                GameManager.GetPlayerMovementComponent()?.AddSprintStamina(100f);
                GameManager.GetPlayerManagerComponent()?.ApplyFreezingBuff(60f, 0.85f, 1.5f, 4.0f);
            }
            catch { }

            Announce("ФИНАЛЬНЫЙ ШТУРМ АВРОРЫ ОТБИТ! ЭВАКУАЦИЯ: бегите в Гараж «Куонсет», орда пойдёт по следу!", 8.0f);
            AchievementManager.Unlock(AchievementId.AuroraVictor);
        }

        private static void CompleteCampaignVictoryInsideQuonset()
        {
            IsFinalAuroraSiegeActive = false;
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            ClearActiveWavePredators();
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();

            _ambushActive = false;
            Phase = SurvivalPhase.CampaignVictory;
            ShowVictoryBannerCard = true;
            AchievementManager.OnCampaignVictory();

            try
            {
                GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(100f, DamageSource.Unspecified);
                GameManager.GetPlayerMovementComponent()?.AddSprintStamina(100f);
                GameAudioManager.PlaySound("Play_FireSuccess", GameManager.GetPlayerObject());
            }
            catch { }

            int mins = (int)(RunElapsedSeconds / 60f);
            int secs = (int)(RunElapsedSeconds % 60f);
            MelonLogger.Msg($"[CoastalHorde] === CAMPAIGN VICTORY === {SignalBonfireManager.LitBonfireCount}/{SignalBonfireManager.TotalBonfiresRequired} Bonfires Lit | Difficulty={RunMode.Difficulty} | Waves={CurrentWaveNumber} | Kills={TotalKillsAllWaves} | Time={mins:00}:{secs:00}");
            Announce("ПОБЕДА! Все сигнальные костры зажжены, орда Авроры разбита, вы в праздничном Гараже «Куонсет»!", 9.0f);
        }

        private static void RefreshPauseStates()
        {
            IsPausedIndoors = CheckIndoorsOrShelter(out string shelterReason);
            IsPausedTimedAction = CheckBusyOrTimeAcceleratedAction(out string actionReason, includeInventoryOverlays: Phase != SurvivalPhase.WaveCombat);

            if (IsPausedIndoors)
                PauseReasonRu = shelterReason;
            else if (IsPausedTimedAction)
                PauseReasonRu = actionReason;
            else
                PauseReasonRu = string.Empty;
        }

        private static bool CheckIndoorsOrShelter(out string reasonRu)
        {
            reasonRu = string.Empty;

            if (!WaveDefinitions.IsOutdoorCoastalScene(_currentScene))
            {
                reasonRu = "в здании";
                return true;
            }

            try
            {
                var weather = GameManager.GetWeatherComponent();
                if (weather != null && (weather.IsIndoorEnvironment() || weather.IsIndoorScene()))
                {
                    reasonRu = "в помещении";
                    return true;
                }
            }
            catch { }

            try
            {
                var pm = GameManager.GetPlayerManagerComponent();
                if (pm != null && (pm.m_IndoorSpaceTrigger != null || pm.IndoorSpaceTriggerCount > 0))
                {
                    reasonRu = "в укрытии";
                    return true;
                }
            }
            catch { }

            try
            {
                var piv = GameManager.GetPlayerInVehicle();
                if (piv != null && (piv.IsInside() || piv.IsEntering()))
                {
                    reasonRu = "в автомобиле";
                    return true;
                }
            }
            catch { }

            try
            {
                var ssm = GameManager.GetSnowShelterManager();
                if (ssm != null && (ssm.PlayerInShelter() || ssm.PlayerEnteringShelter()))
                {
                    reasonRu = "в снежном укрытии";
                    return true;
                }
            }
            catch { }

            if (Time.time >= _nextRoofCheckTime)
            {
                _nextRoofCheckTime = Time.time + 0.30f;
                _cachedRoofShelter = CheckOverheadCabinRoof();
            }

            // Hysteresis (4.2s debounce) on open-door Ice Fishing Huts / porches so peeking out the doorway to shoot
            // NEVER spam-resets the outdoor wave or despawns/heals enemies mid-fight!
            if (_cachedRoofShelter && !IsPlayerInStruggleOrRecoveryGrace())
            {
                _continuousRoofShelterSeconds += Time.deltaTime;
                if (_continuousRoofShelterSeconds >= 4.2f)
                    _roofShelterCommitted = true;
            }
            else if (!_cachedRoofShelter)
            {
                _continuousRoofShelterSeconds = 0f;
                _roofShelterCommitted = false;
            }

            if (_roofShelterCommitted)
            {
                reasonRu = "в рыбацкой хижине";
                return true;
            }

            return false;
        }

        private static bool CheckBusyOrTimeAcceleratedAction(out string reasonRu, bool includeInventoryOverlays)
        {
            reasonRu = string.Empty;

            try
            {
                var tod = GameManager.GetTimeOfDayComponent();
                if (tod != null && tod.IsTimeLapseActive())
                {
                    reasonRu = "действие / ускорение времени";
                    return true;
                }
            }
            catch { }

            try
            {
                var pt = GameManager.GetPassTime();
                if (pt != null && pt.IsPassingTime())
                {
                    reasonRu = "ожидание / отдых";
                    return true;
                }
            }
            catch { }

            if (includeInventoryOverlays)
            {
                try
                {
                    if (InterfaceManager.IsOverlayActiveImmediate())
                    {
                        reasonRu = "снаряжение / готовка / ремесло";
                        return true;
                    }
                }
                catch { }
            }

            return false;
        }

        private static bool CheckOverheadCabinRoof()
        {
            try
            {
                Transform pt = GameManager.GetPlayerTransform();
                if (pt == null) return false;

                Vector3 origin = pt.position + Vector3.up * 0.75f;
                if (Physics.Raycast(origin, Vector3.up, out RaycastHit hit, 3.3f))
                {
                    Transform cur = hit.collider != null ? hit.collider.transform : null;
                    int depth = 0;
                    while (cur != null && depth < 6)
                    {
                        string n = cur.name;
                        if (!string.IsNullOrEmpty(n) && (
                            n.IndexOf("FishingCabin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("FishingHut", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Lookout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Cabin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            n.IndexOf("Trailer", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            return true;
                        }
                        cur = cur.parent;
                        depth++;
                    }
                }
            }
            catch { }
            return false;
        }

        private static void UpdateCountdownPhase()
        {
            if (IsPausedIndoors || IsPausedTimedAction || !_isOutdoorSceneActivelyLoaded)
                return;

            if (Time.time < _graceUntil) return;
            CountdownTimer -= Time.deltaTime;
            int sec = Mathf.CeilToInt(CountdownTimer);

            if ((sec == 60 || sec == 30 || sec == 10) && sec != _lastWarnedSecond)
            {
                _lastWarnedSecond = sec;
                if (IsFinalAuroraSiegeActive)
                {
                    if (sec == 10) Announce($"ФИНАЛ: этап {FinalStage + 1} из {HordeRules.FinalStages} через {sec} сек!", 3.2f);
                    return;
                }
                int nextWave = CurrentWaveNumber + 1;
                var nextBp = PlanWave(nextWave);
                Announce($"До Волны {nextWave} ({nextBp.WeatherNameRu}): {sec} сек!", 3.2f);
            }

            if (CountdownTimer <= 0f && IsFinalAuroraSiegeActive)
            {
                LaunchFinalStage(FinalStage + 1);
            }
            else if (CountdownTimer <= 0f)
            {
                int nextWave = CurrentWaveNumber + 1;
                CurrentWaveNumber = nextWave;
                LaunchFullWaveNow(nextWave);
            }
        }

        private static void PauseActiveWaveForShelter(bool silentAnnouncement = false)
        {
            _spawnGenerationId++;
            _spawningCoroutineActive = false;

            _pausedRemainingPredators.Clear();
            _pausedRemainingPredators.AddRange(_authoritativeRemainingPredators);
            AddLivingWounds(_wounds);

            ClearActiveWavePredators();

            if (_pausedRemainingPredators.Count == 0)
            {
                OnWaveCleared();
                return;
            }

            Phase = SurvivalPhase.WavePausedIndoors;

            if (!silentAnnouncement)
            {
                Announce($"{(_ambushActive ? "ЗАСАДА" : $"ВОЛНА {CurrentWaveNumber}")} НА ПАУЗЕ ({PauseReasonRu}). Осталось угроз: {_pausedRemainingPredators.Count} / {TotalWaveEnemyCount}. Согрейтесь и выходите добить остальных!", 5.0f);
            }
        }

        private static void UpdatePausedWaveIndoors()
        {
            if (IsPausedIndoors || IsPausedTimedAction || !_isOutdoorSceneActivelyLoaded)
                return;

            if (Time.time - _outdoorStableSinceTime < 1.3f || Time.time < _graceUntil || _rescuePending)
                return;

            if (_pausedRemainingPredators.Count == 0 && _authoritativeRemainingPredators.Count == 0)
            {
                OnWaveCleared();
                return;
            }

            var resumeList = new List<PredatorKind>(_pausedRemainingPredators.Count > 0 ? _pausedRemainingPredators : _authoritativeRemainingPredators);
            _pausedRemainingPredators.Clear();
            _authoritativeRemainingPredators.Clear();
            _authoritativeRemainingPredators.AddRange(resumeList);

            Phase = SurvivalPhase.WaveCombat;
            _lastAiTickTime = Time.time;

            if (ActiveBlueprint != null)
            {
                ApplyWeatherStage(ActiveBlueprint.Weather, ActiveBlueprint.Wind, ActiveBlueprint.ForceNightAurora);
            }

            Announce($"БОЙ ПРОДОЛЖАЕТСЯ! {ActiveBlueprint?.TitleRu ?? $"ВОЛНА {CurrentWaveNumber}"} — осталось угроз: {resumeList.Count} / {TotalWaveEnemyCount}!", 4.5f);
            int gen = ++_spawnGenerationId;
            MelonCoroutines.Start(SpawnPredatorListCoroutine(resumeList, preserveTotalCount: true, gen));
        }

        private static void LaunchFullWaveNow(int waveNum)
        {
            var bp = PlanWave(waveNum);
            bool ward = WardReady;
            if (ward)
            {
                HordeRules.WeakenByThird(bp.Enemies);
                WardReady = false;
            }
            LaunchBlueprintNow(bp);
            if (ward) Announce("Оберег костра сработал: врагов в этой волне на треть меньше.", 5f);
        }

        /// <summary>Волна с учётом того, сколько костров уже горит.</summary>
        private static WaveBlueprint PlanWave(int waveNum)
        {
            int tier = HordeRules.WaveTier(waveNum, LitForDifficulty);
            var bp = WaveDefinitions.GetWave(tier);
            HordeRules.ScaleEnemies(bp.Enemies, RunMode.Difficulty);
            bp.WaveNumber = waveNum;
            bp.TitleRu = HordeRules.RenumberTitle(bp.TitleRu, waveNum);
            return bp;
        }

        private static int GetTacticalEchelonPriority(PredatorKind kind, int duplicateIndex)
        {
            // Order waves from fast scouts -> medium assault -> heavy apex bosses, separating duplicate Cougars/Moose/Bears across echelons!
            switch (kind)
            {
                case PredatorKind.StarvingWolf:
                case PredatorKind.Wolf:
                case PredatorKind.AuroraWolf:
                    return 10 + duplicateIndex;

                case PredatorKind.Timberwolf:
                case PredatorKind.AuroraTimberwolf:
                case PredatorKind.FrozenWalker:
                    return 20 + duplicateIndex * 3;

                case PredatorKind.ArmedFrozenWalker:
                case PredatorKind.AuroraFrozenWalker:
                    return 35 + duplicateIndex * 6;

                case PredatorKind.Moose:
                case PredatorKind.Cougar:
                case PredatorKind.AuroraCougar:
                    return 45 + duplicateIndex * 25; // 2nd Moose or 2nd Cougar always pushed to final heavy echelon!

                case PredatorKind.WendigoFrozenWalker:
                case PredatorKind.Bear:
                case PredatorKind.ChallengeBear:
                case PredatorKind.AuroraBear:
                    return 60 + duplicateIndex * 20;

                default:
                    return 30 + duplicateIndex;
            }
        }

        private static List<PredatorKind> OrderWaveByTacticalEchelons(WaveBlueprint bp)
        {
            var tagged = new List<KeyValuePair<int, PredatorKind>>();
            foreach (var g in bp.Enemies)
            {
                for (int c = 0; c < g.Count; c++)
                {
                    tagged.Add(new KeyValuePair<int, PredatorKind>(GetTacticalEchelonPriority(g.Kind, c), g.Kind));
                }
            }

            tagged.Sort((a, b) => a.Key.CompareTo(b.Key));
            var ordered = new List<PredatorKind>(tagged.Count);
            for (int i = 0; i < tagged.Count; i++)
                ordered.Add(tagged[i].Value);
            return ordered;
        }

        private static void LaunchBlueprintNow(WaveBlueprint bp)
        {
            ActiveBlueprint = bp;
            CurrentWeatherLabel = bp.WeatherNameRu;
            _ambushActive = false;
            _tailSeconds = 0f;
            _wounds.Clear();
            _cougarReturns.Clear();
            ResetWaveExtras();
            _pausedRemainingPredators.Clear();
            _authoritativeRemainingPredators.Clear();

            var fullList = OrderWaveByTacticalEchelons(bp);
            _authoritativeRemainingPredators.AddRange(fullList);

            TotalWaveEnemyCount = Mathf.Max(1, fullList.Count);
            Phase = SurvivalPhase.WaveCombat;
            _lastAiTickTime = Time.time;

            ApplyWeatherStage(bp.Weather, bp.Wind, bp.ForceNightAurora);
            Announce($"{bp.TitleRu} — {bp.SubtitleRu}", 5.5f);

            int gen = ++_spawnGenerationId;
            MelonCoroutines.Start(SpawnPredatorListCoroutine(fullList, preserveTotalCount: false, gen));
        }

        private static float GetPlayerCameraForwardAngleRad(out Vector3 eyePos, out Vector3 flatGaze)
        {
            eyePos = Vector3.zero;
            flatGaze = Vector3.forward;

            try
            {
                var cam = GameManager.GetMainCamera();
                if (cam != null)
                {
                    eyePos = cam.transform.position;
                    Vector3 f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                    if (f.sqrMagnitude > 0.01f)
                    {
                        flatGaze = f.normalized;
                        return Mathf.Atan2(flatGaze.z, flatGaze.x);
                    }
                }
            }
            catch { }

            Transform pt = GameManager.GetPlayerTransform();
            if (pt != null)
            {
                eyePos = pt.position + Vector3.up * 1.65f;
                Vector3 f = Vector3.ProjectOnPlane(pt.forward, Vector3.up);
                if (f.sqrMagnitude > 0.01f)
                {
                    flatGaze = f.normalized;
                    return Mathf.Atan2(flatGaze.z, flatGaze.x);
                }
            }

            return 0f;
        }

        private static bool IsLineOfSightOccludedByTerrain(Vector3 eyePos, Vector3 targetGroundPos)
        {
            try
            {
                Vector3 targetChest = targetGroundPos + Vector3.up * 1.15f;
                Vector3 delta = targetChest - eyePos;
                float dist = delta.magnitude;
                if (dist < 5f) return false;

                if (Physics.Raycast(eyePos, delta / dist, out RaycastHit hit, dist - 2.0f))
                {
                    if (hit.collider != null && !hit.collider.isTrigger &&
                        hit.collider.GetComponentInParent<PlayerManager>() == null &&
                        hit.collider.GetComponentInParent<BaseAi>() == null)
                    {
                        return true;
                    }
                }
            }
            catch { }
            return false;
        }

        /// <summary>
        /// Picks a natural distant approach corridor (70-95m out) outside the player's narrow center gaze
        /// so packs/hordes advance coherently from a flank, treeline, ridge, or bay horizon — NEVER popping in right in front of the crosshair
        /// and NEVER encircling 360 degrees at close range!
        /// </summary>
        private static float ChooseWaveAssaultBearing(Vector3 playerPos)
        {
            float gazeRad = GetPlayerCameraForwardAngleRad(out Vector3 eyePos, out Vector3 flatGaze);
            float bestAngle = gazeRad + (UnityEngine.Random.value < 0.5f ? 1.35f : -1.35f);
            float bestScore = float.MinValue;

            const int samples = 12;
            float randomSpin = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

            for (int i = 0; i < samples; i++)
            {
                float candidateAngle = randomSpin + (i / (float)samples) * Mathf.PI * 2f;
                Vector3 dir = new Vector3(Mathf.Cos(candidateAngle), 0f, Mathf.Sin(candidateAngle));
                float angleFromGaze = Vector3.Angle(flatGaze, dir);

                // Never pick an assault axis straight inside the player's direct center gaze (< 46 deg)
                if (angleFromGaze < 46f)
                    continue;

                Vector3 probe = playerPos + dir * 78f + Vector3.up * 6f;
                if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 26f, NavMesh.AllAreas))
                    continue;

                float actualDist = Vector3.Distance(playerPos, hit.position);
                if (actualDist < 54f || actualDist > 120f)
                    continue;

                // Prefer tactical flank angles (52..135 deg) + bonus if behind a ridge/treeline!
                float score = actualDist * 0.4f;
                if (angleFromGaze >= 52f && angleFromGaze <= 138f)
                    score += 28f;
                if (IsLineOfSightOccludedByTerrain(eyePos, hit.position))
                    score += 35f;

                score += UnityEngine.Random.Range(0f, 12f);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestAngle = Mathf.Atan2(hit.position.z - playerPos.z, hit.position.x - playerPos.x);
                }
            }

            return bestAngle;
        }

        private static IEnumerator SpawnPredatorListCoroutine(List<PredatorKind> enemiesToSpawn, bool preserveTotalCount, int generationId)
        {
            _spawningCoroutineActive = true;
            LivingWavePredators.Clear();

            if (!preserveTotalCount)
                TotalWaveEnemyCount = Mathf.Max(1, enemiesToSpawn.Count);

            int totalToSpawn = enemiesToSpawn.Count;

            // Early wolf waves (Waves 1-3) spawn in brisk 3-4 groups; heavy late waves (Waves 5+) use 2-enemy tactical echelons!
            int echelonSize = (CurrentWaveNumber >= 5) ? 2 : 3;
            float interEchelonDelay = (CurrentWaveNumber >= 5) ? 14.0f : (CurrentWaveNumber >= 3 ? 9.5f : 5.5f);

            Transform startPt = GameManager.GetPlayerTransform();
            float baseAssaultBearing = ChooseWaveAssaultBearing(startPt != null ? startPt.position : Vector3.zero);
            int echelonIndex = 0;

            for (int idx = 0; idx < totalToSpawn; idx++)
            {
                if (generationId != _spawnGenerationId || Phase != SurvivalPhase.WaveCombat)
                {
                    if (generationId == _spawnGenerationId) _spawningCoroutineActive = false;
                    yield break;
                }

                // Wait between echelons (after every echelonSize enemies), accelerating early if the player already wiped out the active vanguard!
                if (idx > 0 && (idx % echelonSize == 0))
                {
                    echelonIndex++;
                    float waited = 0f;
                    while (waited < interEchelonDelay)
                    {
                        if (generationId != _spawnGenerationId || Phase != SurvivalPhase.WaveCombat)
                        {
                            if (generationId == _spawnGenerationId) _spawningCoroutineActive = false;
                            yield break;
                        }

                        if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
                        {
                            PauseActiveWaveForShelter();
                            yield break;
                        }

                        if (!IsPausedTimedAction && !IsPlayerInStruggleOrRecoveryGrace())
                        {
                            waited += 0.35f;
                            // If vanguard is already cleared (0 alive), bring the next echelon in after a brief 2.2s beat
                            if (LivingWavePredators.Count == 0 && waited < interEchelonDelay - 2.2f)
                            {
                                waited = interEchelonDelay - 2.2f;
                            }
                        }

                        yield return new WaitForSeconds(0.35f);
                    }

                    Transform midPt = GameManager.GetPlayerTransform();
                    if (midPt != null)
                        baseAssaultBearing = ChooseWaveAssaultBearing(midPt.position);

                    int remainingInReserve = totalToSpawn - idx;
                    if (CurrentWaveNumber >= 4 && remainingInReserve > 0)
                    {
                        Announce($"Из далека приближается новый эшелон волны (в подходе ещё {remainingInReserve})!", 3.2f);
                    }
                }

                while ((IsPausedTimedAction || IsPlayerInStruggleOrRecoveryGrace()) && !IsPausedIndoors && Phase == SurvivalPhase.WaveCombat)
                {
                    yield return new WaitForSeconds(0.30f);
                }
                if (generationId != _spawnGenerationId || Phase != SurvivalPhase.WaveCombat) yield break;

                if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
                {
                    PauseActiveWaveForShelter();
                    yield break;
                }

                PredatorKind kind = enemiesToSpawn[idx];
                float waitedForBeast = 0f;
                while (HordeRules.IsBigBeast(kind) && BigBeastOnField() && waitedForBeast < HordeRules.BigBeastWaitSeconds)
                {
                    yield return new WaitForSeconds(0.35f);
                    if (generationId != _spawnGenerationId || Phase != SurvivalPhase.WaveCombat)
                    {
                        if (generationId == _spawnGenerationId) _spawningCoroutineActive = false;
                        yield break;
                    }
                    if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
                    {
                        PauseActiveWaveForShelter();
                        yield break;
                    }
                    if (!IsPausedTimedAction && !AttacksHeld) waitedForBeast += 0.35f;
                }
                int slotInEchelon = idx % echelonSize;
                float sectorSpread = (echelonSize <= 1) ? 0f : Mathf.Lerp(-0.68f, 0.68f, slotInEchelon / (float)(echelonSize - 1));
                float spawnAngle = baseAssaultBearing + sectorSpread + UnityEngine.Random.Range(-0.14f, 0.14f);

                SpawnOne(kind, spawnAngle);

                yield return new WaitForSeconds(0.85f);
            }

            _spawningCoroutineActive = false;
        }

        private static void SpawnSingleUndeadWalker(PredatorKind kind, float preferredAngleRad)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return;
            Vector3 playerPos = playerTr.position;

            float minDist = (CurrentWaveNumber >= 6) ? 60f : 54f;
            float maxDist = (CurrentWaveNumber >= 6) ? 92f : 84f;
            Vector3 spawnPos = FindPerimeterNavMeshPoint(playerPos, preferredAngleRad, minDist, maxDist);
            var walker = FrozenZombieManager.SpawnFrozenWalker(kind, spawnPos, playerPos);
            if (walker == null) return;

            LivingWavePredators.Add(new TrackedWavePredator
            {
                Zombie = walker,
                Kind = kind,
                SpawnTime = Time.time,
                LastProgressPos = spawnPos,
                LastProgressCheckTime = Time.time
            });

            MelonLogger.Msg($"[CoastalHorde] Spawned Undead {kind} at {Vector3.Distance(playerPos, walker.Position):F1}m from player.");
        }

        private static GameObject LoadWildlifePrefab(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_wildlifePrefabCache.TryGetValue(key, out GameObject cached) && cached != null)
                return cached;

            try
            {
                Il2CppSystem.Object addrKey = (Il2CppSystem.String)key;
                var handle = Addressables.LoadAssetAsync<GameObject>(addrKey);
                GameObject prefab = handle.WaitForCompletion();
                if (prefab != null)
                {
                    _wildlifePrefabCache[key] = prefab;
                    MelonLogger.Msg($"[CoastalHorde] Cached wildlife prefab '{key}' -> '{prefab.name}'");
                    return prefab;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Failed loading wildlife key '{key}': {ex.Message}");
            }
            return null;
        }

        private static BaseAi SpawnSinglePredatorDirect(PredatorKind kind, float preferredAngleRad, float overrideHp = -1f)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return null;
            Vector3 playerPos = playerTr.position;

            string primaryKey = WaveDefinitions.GetWildlifeAddressableKey(kind, out string fallbackKey, out bool isAuroraVariant);
            GameObject prefab = LoadWildlifePrefab(primaryKey) ?? LoadWildlifePrefab(fallbackKey);
            if (prefab == null)
            {
                MelonLogger.Error($"[CoastalHorde] Could not load wildlife prefab for {kind} (key='{primaryKey}')");
                return null;
            }

            // Early wolf waves (1-3) spawn at 46-66m so they close in briskly without dragging; heavy late waves (5+) approach from 68-104m!
            float minSpawnDist = (overrideHp > 0f) ? 44f : ((CurrentWaveNumber >= 5) ? 68f : (CurrentWaveNumber == 4 ? 56f : 46f));
            float maxSpawnDist = (overrideHp > 0f) ? 62f : ((CurrentWaveNumber >= 5) ? 104f : (CurrentWaveNumber == 4 ? 82f : 66f));
            Vector3 flankPos = FindPerimeterNavMeshPoint(playerPos, preferredAngleRad, minSpawnDist, maxSpawnDist);
            Vector3 lookVec = Vector3.ProjectOnPlane(playerPos - flankPos, Vector3.up);
            Quaternion spawnRot = lookVec.sqrMagnitude > 0.05f
                ? Quaternion.LookRotation(lookVec.normalized, Vector3.up)
                : Quaternion.identity;

            try
            {
                GameObject go = UnityEngine.Object.Instantiate(prefab, flankPos, spawnRot);
                if (go == null) return null;
                go.SetActive(true);

                BaseAi bai = go.GetComponent<BaseAi>() ?? go.GetComponentInChildren<BaseAi>();
                if (bai == null)
                {
                    MelonLogger.Warning($"[CoastalHorde] Instantiated '{prefab.name}' had no BaseAi component!");
                    UnityEngine.Object.Destroy(go);
                    return null;
                }

                try
                {
                    ObjectGuid.MaybeAttachObjectGuidAndRegister(bai.gameObject, Guid.NewGuid().ToString());
                }
                catch { }

                try
                {
                    if (bai.GetMoveAgent() == null)
                        bai.CreateMoveAgent(null);

                    MoveAgent ma = bai.GetMoveAgent();
                    if (ma != null)
                        ma.Warp(flankPos, 22f, true, NavMesh.AllAreas);
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[CoastalHorde] MoveAgent setup warning on {kind}: {ex.Message}");
                }

                try
                {
                    var allAis = BaseAiManager.m_BaseAis;
                    if (allAis != null && !allAis.Contains(bai))
                        BaseAiManager.Add(bai);
                }
                catch { }

                ConfigurePredatorForHordeAssault(bai, playerPos, flankPos, isAuroraVariant);

                if (overrideHp > 0f)
                {
                    try { bai.m_CurrentHP = overrideHp; } catch { }
                }

                LivingWavePredators.Add(new TrackedWavePredator
                {
                    Ai = bai,
                    NativePtr = bai.Pointer,
                    Kind = kind,
                    SpawnTime = Time.time,
                    LastProgressPos = flankPos,
                    LastProgressCheckTime = Time.time,
                    FleeingAccumulatedSeconds = 0f,
                    LastWatchdogPos = flankPos,
                    FloatingOrFrozenSeconds = 0f
                });

                MelonLogger.Msg($"[CoastalHorde] Spawned {kind} ('{prefab.name}') at {Vector3.Distance(playerPos, bai.transform.position):F1}m from player.");
                return bai;
            }
            catch (Exception ex)
            {
                MelonLogger.Error($"[CoastalHorde] Exception spawning {kind}: {ex}");
                return null;
            }
        }

        private static Vector3 FindPerimeterNavMeshPoint(Vector3 center, float baseAngleRad, float minDist, float maxDist)
        {
            GetPlayerCameraForwardAngleRad(out Vector3 eyePos, out Vector3 flatGaze);
            float hardMinDist = Mathf.Max(38f, minDist - 6f);

            Vector3 bestFallback = Vector3.zero;
            float bestFallbackDist = 0f;

            for (int attempt = 0; attempt < 30; attempt++)
            {
                float jitter = (attempt < 10)
                    ? UnityEngine.Random.Range(-0.36f, 0.36f)
                    : UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float ang = baseAngleRad + jitter;

                Vector3 horizDir = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                float angleFromGaze = Vector3.Angle(flatGaze, horizDir);

                // Never pop into existence directly inside the player's narrow center gaze (< 40 deg) on early attempts unless occluded by terrain!
                float dist = UnityEngine.Random.Range(minDist, maxDist);
                Vector3 candidate = center + horizDir * dist + Vector3.up * 6f;
                candidate = LootCacheManager.SnapToGroundIgnoringDynamic(candidate);

                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 26f, NavMesh.AllAreas))
                {
                    float actualDist = Vector3.Distance(hit.position, center);
                    if (actualDist < hardMinDist || actualDist > 135f)
                        continue;

                    bool occluded = IsLineOfSightOccludedByTerrain(eyePos, hit.position);
                    if (angleFromGaze < 40f && !occluded && attempt < 22)
                    {
                        if (actualDist > bestFallbackDist)
                        {
                            bestFallbackDist = actualDist;
                            bestFallback = hit.position;
                        }
                        continue;
                    }

                    return hit.position;
                }
            }

            if (bestFallbackDist >= 45f)
                return bestFallback;

            // Guaranteed distant fallback behind player's gaze (never close in front!)
            Vector3 rearDir = -flatGaze;
            if (rearDir.sqrMagnitude < 0.01f)
                rearDir = new Vector3(Mathf.Cos(baseAngleRad), 0f, Mathf.Sin(baseAngleRad));
            return LootCacheManager.FindTrueTerrainGround(center + rearDir.normalized * Mathf.Max(68f, minDist));
        }

        private static void RelocatePredatorToNavMesh(BaseAi bai, Vector3 targetPos)
        {
            try
            {
                var ma = bai.GetMoveAgent();
                if (ma != null)
                {
                    ma.Warp(targetPos, 20f, true, NavMesh.AllAreas);
                }
                // переставляем сами, только если игра не перенесла: иначе модель и её проводник расходятся
                if (Vector3.Distance(bai.transform.position, targetPos) > 5f) bai.transform.position = targetPos;
            }
            catch { }
        }

        private static void ConfigurePredatorForHordeAssault(BaseAi bai, Vector3 playerPos, Vector3 spawnPos, bool isAuroraVariant)
        {
            try
            {
                bai.m_SpawnPos = spawnPos;

                if (isAuroraVariant)
                {
                    var am = GameManager.GetAuroraManager();
                    bai.m_WildlifeMode = (am != null && am.AuroraIsActive()) ? WildlifeMode.Aurora : WildlifeMode.Normal;
                    bai.EnableAuroraMaterials(true);
                }
                else
                {
                    bai.m_WildlifeMode = WildlifeMode.Normal;
                }

                bai.m_OverrideXPModeAttackRestrictions = true;
                bai.m_DisableScanForTargets = false;
                bai.m_DetectionRange = 220f;
                bai.m_HearFootstepsRange = 180f;
                bai.m_SmellRange = 240f;
                bai.m_FleeChanceWhenTargetDetected = 0;
                bai.m_ChanceToFleeFromUnseenAttack = 0;
                bai.m_ChanceToFleeAfterProjectileAttack = 0;
                bai.m_StalkingLoseInterestChance = 0f;

                Vector3 lookDir = Vector3.ProjectOnPlane(playerPos - bai.transform.position, Vector3.up);
                if (lookDir.sqrMagnitude > 0.1f)
                    bai.transform.rotation = Quaternion.LookRotation(lookDir.normalized, Vector3.up);

                if (!bai.EnterStalkingModeIfPossible(playerPos))
                {
                    bai.ForceInvestigatePos(playerPos);
                    bai.SetAiMode(AiMode.Investigate);
                }
            }
            catch { }
        }

        private static void HoldPredatorsDuringTimeLapse()
        {
            _lastAiTickTime = Time.time;
            FrozenZombieManager.SetAllZombiesPaused(true);

            for (int i = 0; i < LivingWavePredators.Count; i++)
            {
                var entry = LivingWavePredators[i];
                if (entry.Ai == null || !entry.Ai.gameObject.activeInHierarchy) continue;
                try
                {
                    AiMode m = entry.Ai.GetAiMode();
                    if (m != AiMode.Dead && m != AiMode.Struggle)
                    {
                        entry.Ai.MoveAgentStop();
                    }
                    entry.LastProgressCheckTime = Time.time;
                    entry.WayCheckTime = 0f;
                }
                catch { }
            }
        }

        /// <summary>
        /// Completely removes a BaseAi from BaseAiManager AND destroys its Unity GameObject so orphaned mid-air Cougar rigs
        /// NEVER linger in the scene!
        /// </summary>
        private static void DestroyPredatorObjectCompletely(BaseAi ai)
        {
            if (ai == null) return;
            if (IsHoldingPlayer(ai))
            {
                _destroyAfterStruggle.Add(ai); // камера держится за него: уберём, когда схватка кончится
                return;
            }
            GameObject go = null;
            try { go = ai.gameObject; } catch { }
            try { ai.StopLoopingAudio(); } catch { }
            try { if (go != null) GameAudioManager.StopAllSoundsFromGameObject(go); } catch { }
            try { BaseAiManager.Destroy(ai); } catch { }
            try
            {
                if (go != null)
                    UnityEngine.Object.Destroy(go);
            }
            catch { }
        }

        private static void RemoveOneFromAuthoritativeRemaining(PredatorKind kind)
        {
            int idx = _authoritativeRemainingPredators.IndexOf(kind);
            if (idx >= 0)
                _authoritativeRemainingPredators.RemoveAt(idx);
            else if (_authoritativeRemainingPredators.Count > 0)
                _authoritativeRemainingPredators.RemoveAt(0);
        }

        /// <summary>Начало слежки озвучено голосом зверя, поэтому не чаще раза в 6 секунд.</summary>
        private static bool TryStalk(TrackedWavePredator entry, Vector3 playerPos)
        {
            if (Time.time < entry.NextStalkTime) return false;
            entry.NextStalkTime = Time.time + 6f;
            return entry.Ai.EnterStalkingModeIfPossible(playerPos);
        }

        private static void UpdateActiveWaveCombat()
        {
            if (IsPausedIndoors || !_isOutdoorSceneActivelyLoaded)
            {
                PauseActiveWaveForShelter();
                return;
            }

            if (IsPausedTimedAction)
            {
                HoldPredatorsDuringTimeLapse();
                return;
            }

            float dt = Mathf.Clamp(Time.time - _lastAiTickTime, 0f, 0.5f);
            _lastAiTickTime = Time.time;

            Transform playerTr = GameManager.GetPlayerTransform();
            Vector3 playerPos = playerTr != null ? playerTr.position : Vector3.zero;
            bool doAiRefresh = Time.time >= _nextAiRedirectTime;
            if (doAiRefresh) _nextAiRedirectTime = Time.time + 0.85f;
            UpdateCougarReturns(dt);
            UpdateRing(dt);

            for (int i = LivingWavePredators.Count - 1; i >= 0; i--)
            {
                var entry = LivingWavePredators[i];

                if (entry.IsDeadOrDestroyed())
                {
                    WatchCorpse(entry);
                    LivingWavePredators.RemoveAt(i);
                    RemoveOneFromAuthoritativeRemaining(entry.Kind);
                    TotalKillsAllWaves++;
                    GrantKillAdrenalineBoost();
                    AchievementManager.OnWaveEnemyKilled(entry.Kind);

                    int rem = _authoritativeRemainingPredators.Count;
                    if (rem > 0)
                    {
                        Announce($"Уничтожен: {WaveDefinitions.GetPredatorNameRu(entry.Kind)}! (+Адреналин и тепло)  |  Осталось угроз: {rem} / {TotalWaveEnemyCount}", 2.8f);
                    }
                    continue;
                }

                if (doAiRefresh)
                {
                    try { entry.RememberWounds(); } catch { }
                }

                // Zombie movement & attacks are updated in FrozenZombieManager.UpdateAllZombies
                if (entry.Zombie != null)
                {
                    // If a lone straggler zombie falls completely out of sight (>155m away) at the end of a wave, despawn cleanly rather than warping in front of player!
                    if (!SpawningNow && LivingWavePredators.Count <= 2 && playerTr != null)
                    {
                        float zDist = Vector3.Distance(entry.Zombie.Position, playerPos);
                        if (zDist > 155f)
                        {
                            if (entry.Zombie.Root != null) UnityEngine.Object.Destroy(entry.Zombie.Root);
                            FrozenZombieManager.ActiveZombies.Remove(entry.Zombie);
                            LivingWavePredators.RemoveAt(i);
                            RemoveOneFromAuthoritativeRemaining(entry.Kind);
                            int rem = _authoritativeRemainingPredators.Count;
                            Announce($"Отставший {WaveDefinitions.GetPredatorNameRu(entry.Kind)} затерялся в буре! Осталось: {rem} / {TotalWaveEnemyCount}", 3.0f);
                            continue;
                        }
                    }
                    continue;
                }

                // Wildlife broken-morale / lost-out-of-sight cleanup ONLY if the final lone straggler is hopelessly stuck >125m away
                try
                {
                    AiMode curMode = entry.Ai.GetAiMode();
                    float curDist = playerTr != null ? Vector3.Distance(entry.Ai.transform.position, playerPos) : 0f;
                    bool isHopelesslyFar = (curDist > 135f);

                    if (isHopelesslyFar && !SpawningNow && LivingWavePredators.Count == 1)
                    {
                        entry.FleeingAccumulatedSeconds += dt * 2.0f;
                        if (entry.FleeingAccumulatedSeconds >= 12f)
                        {
                            DestroyPredatorObjectCompletely(entry.Ai);
                            LivingWavePredators.RemoveAt(i);
                            RemoveOneFromAuthoritativeRemaining(entry.Kind);
                            TotalKillsAllWaves++;
                            GrantKillAdrenalineBoost();

                            Announce($"Последний {WaveDefinitions.GetPredatorNameRu(entry.Kind)} скрылся в буре!", 3.2f);
                            continue;
                        }
                    }
                    else
                    {
                        entry.FleeingAccumulatedSeconds = Mathf.Max(0f, entry.FleeingAccumulatedSeconds - dt * 0.5f);
                    }
                }
                catch { }

                if (doAiRefresh && playerTr != null)
                {
                    try
                    {
                        AiMode mode = entry.Ai.GetAiMode();
                        Vector3 aiPos = entry.Ai.transform.position;
                        float dist = Vector3.Distance(aiPos, playerPos);

                        UpdateVoiceRange(entry, dist);
                        if (AttacksHeld)
                        {
                            KeepAwayDuringGrace(entry, playerPos, dist);
                            entry.LastProgressCheckTime = Time.time;
                            entry.WayCheckTime = 0f;
                            continue;
                        }
                        WarnAboutPounce(entry, mode, dist);
                        if (HoldWolfByFire(entry, playerPos))
                        {
                            entry.LastProgressCheckTime = Time.time;
                            entry.WayCheckTime = 0f;
                            continue;
                        }

                        // MID-AIR / FROZEN-RIG WATCHDOG:
                        // Catch any Cougar (or predator) stuck hovering >0.58m above ground or wedged motionless after a pounce/passing attack!
                        if (!IsPlayerInStruggleOrRecoveryGrace())
                        {
                            Vector3 groundPt = LootCacheManager.SnapToGroundIgnoringDynamic(aiPos);
                            bool floatingMidAir = (aiPos.y - groundPt.y) > 0.58f;
                            bool isCougar = (entry.Kind == PredatorKind.Cougar || entry.Kind == PredatorKind.AuroraCougar);

                            bool cougarWedgedClose = isCougar && (
                                mode == AiMode.Disabled ||
                                mode == AiMode.Struggle);

                            if (floatingMidAir || cougarWedgedClose)
                            {
                                entry.FloatingOrFrozenSeconds += 0.85f;
                                if (entry.FloatingOrFrozenSeconds >= 1.6f)
                                {
                                    if (isCougar)
                                    {
                                        SendCougarAway(i, grabbed: false);
                                        continue;
                                    }
                                    else
                                    {
                                        RelocatePredatorToNavMesh(entry.Ai, groundPt);
                                        entry.FloatingOrFrozenSeconds = 0f;
                                    }
                                }
                            }
                            else
                            {
                                entry.FloatingOrFrozenSeconds = 0f;
                            }
                        }

                        // RELENTLESS RE-ENGAGEMENT:
                        // Allow flares/campfires to push wolves back up to 25m, NEVER let them sprint 150m across the map and stay in Flee/Wander!
                        if (mode == AiMode.Idle || mode == AiMode.Wander || mode == AiMode.WanderPaused ||
                            mode == AiMode.Sleep || mode == AiMode.ScratchingAntlers || mode == AiMode.Disabled ||
                            (mode == AiMode.Flee && dist > 25f) ||
                            (mode == AiMode.HoldGround && dist > 30f))
                        {
                            if (dist < 46f && TryStalk(entry, playerPos))
                            {
                                // Stalking actively at medium/close range!
                            }
                            else
                            {
                                LeadToPlayer(entry, mode, aiPos, playerPos, dist);
                            }
                        }
                        else if (mode == AiMode.Investigate)
                        {
                            if (dist < 38f && TryStalk(entry, playerPos))
                            {
                                // Transition cleanly from Investigate into aggressive Stalking!
                            }
                            else
                            {
                                LeadToPlayer(entry, mode, aiPos, playerPos, dist);
                            }
                        }

                        FreeStuckBeast(entry, mode, aiPos, playerPos, dist);

                        // Anti-stuck check ONLY when genuinely immobilized on distant geometry (NEVER warp in front of the player!)
                        if (Time.time - entry.LastProgressCheckTime > 16f)
                        {
                            float moved = Vector3.Distance(entry.Ai.transform.position, entry.LastProgressPos);
                            entry.LastProgressPos = entry.Ai.transform.position;
                            entry.LastProgressCheckTime = Time.time;

                            if (dist > 82f && moved < 1.2f && entry.Detours >= HordeRules.MaxDetours)
                            {
                                if (!SpawningNow && LivingWavePredators.Count <= 2)
                                {
                                    // If only 1-2 stragglers are stuck out of sight at wave end, let them vanish cleanly instead of teleporting!
                                    DestroyPredatorObjectCompletely(entry.Ai);
                                    LivingWavePredators.RemoveAt(i);
                                    RemoveOneFromAuthoritativeRemaining(entry.Kind);
                                    int rem = _authoritativeRemainingPredators.Count;
                                    Announce($"{WaveDefinitions.GetPredatorNameRu(entry.Kind)} отстал и скрылся в метели! Осталось: {rem} / {TotalWaveEnemyCount}", 3.0f);
                                    continue;
                                }
                                else
                                {
                                    // Re-route far behind player's camera view (82-104m behind gaze) so it runs in naturally from afar!
                                    float gazeRad = GetPlayerCameraForwardAngleRad(out _, out _);
                                    float rearAng = gazeRad + Mathf.PI + UnityEngine.Random.Range(-0.65f, 0.65f);
                                    Vector3 newFarFlank = FindPerimeterNavMeshPoint(playerPos, rearAng, 82f, 104f);
                                    RelocatePredatorToNavMesh(entry.Ai, newFarFlank);
                                    entry.Ai.ForceInvestigatePos(playerPos);
                                    entry.Ai.SetAiMode(AiMode.Investigate);
                                }
                            }
                        }
                    }
                    catch { }
                }
            }

            if (!SpawningNow && LivingWavePredators.Count == 0 && _authoritativeRemainingPredators.Count == 0)
            {
                OnWaveCleared();
            }
            else
            {
                UpdateTail(dt, playerPos);
            }
        }

        private static void GrantKillAdrenalineBoost()
        {
            try
            {
                GameManager.GetPlayerMovementComponent()?.AddSprintStamina(38f);
            }
            catch { }

            try
            {
                GameManager.GetPlayerManagerComponent()?.ApplyFreezingBuff(12f, 0.72f, 0.5f, 1.5f);
            }
            catch { }
        }

        private static void BeginInterWaveBreather()
        {
            Phase = SurvivalPhase.InterWaveBreather;
            CountdownTimer = InterWaveBreatherSeconds;
            _lastWarnedSecond = -1;
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();

            try
            {
                GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(15f, DamageSource.Unspecified);
                GameManager.GetPlayerManagerComponent()?.ApplyFreezingBuff(25f, 0.65f, 1.0f, 2.0f);
            }
            catch { }

            ActiveCacheMarker drop = null;
            if (_isOutdoorSceneActivelyLoaded)
            {
                drop = LootCacheManager.SpawnEmergencySupplyDropNearPlayer(CurrentWaveNumber);
            }

            int nextWave = CurrentWaveNumber + 1;
            int lit = SignalBonfireManager.LitBonfireCount;
            int req = SignalBonfireManager.TotalBonfiresRequired;

            if (drop != null)
            {
                float dist = 0f;
                var pt = GameManager.GetPlayerTransform();
                if (pt != null) dist = Vector3.Distance(pt.position, drop.Position);
                Announce($"ВОЛНА {CurrentWaveNumber} ОТБИТА! (+15% ОЗ | Костры: {lit}/{req}) Сброс припасов в {dist:F0}м (синий фаер)! До Волны {nextWave}: {InterWaveBreatherSeconds:F0} сек.", 6.0f);
            }
            else
            {
                Announce($"ВОЛНА {CurrentWaveNumber} ОТБИТА! (+15% ОЗ | Костры: {lit}/{req}) Передышка {InterWaveBreatherSeconds:F0} сек перед Волной {nextWave}.", 5.5f);
            }
        }

        public static string GetNearestLivingPredatorRadarText()
        {
            string threat = GetThreatText();
            Transform playerTr = GameManager.GetPlayerTransform();
            if (threat.Length == 0 || playerTr == null || LivingWavePredators.Count == 0) return threat;
            string ring = GetRingText(playerTr.position);
            string hint = ring.Length > 0 ? ring
                : !SignalBonfireManager.AllBonfiresLit
                ? SignalBonfireManager.GetNearestUnlitBonfireCompassText()
                : LootCacheManager.GetShortNearestSupplyHint(playerTr.position);
            return string.IsNullOrEmpty(hint) ? threat : $"{threat}   |   {hint}";
        }

        /// <summary>Ближайший враг. В тумане и пурге видно только направление, без метров.</summary>
        public static string GetThreatText()
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return string.Empty;
            if (LivingWavePredators.Count == 0)
            {
                if (_cougarReturns.Count > 0) return "Пума кружит где-то рядом...";
                return SpawningNow ? "Враги выходят на периметр..." : string.Empty;
            }

            Vector3 pPos = playerTr.position;
            TrackedWavePredator nearest = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < LivingWavePredators.Count; i++)
            {
                var p = LivingWavePredators[i];
                if (p.IsDeadOrDestroyed()) continue;

                float d = Vector3.Distance(pPos, p.GetPosition());
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = p;
                }
            }

            if (nearest == null) return string.Empty;

            string relDir = DirectionRu(nearest.GetPosition());
            string headshotTip = nearest.IsUndead ? " [В голову!]" : string.Empty;
            return $"Угроза: {WaveDefinitions.GetPredatorNameRu(nearest.Kind)} — {(IsDenseFogOrBlizzardActive() ? string.Empty : $"{bestDist:F0}м ")}({relDir}){headshotTip}";
        }

        public static void ClearActiveWavePredators()
        {
            for (int i = LivingWavePredators.Count - 1; i >= 0; i--)
            {
                var p = LivingWavePredators[i];
                try
                {
                    if (p.Ai != null && p.Ai.GetAiMode() != AiMode.Dead)
                    {
                        DestroyPredatorObjectCompletely(p.Ai);
                    }
                }
                catch { }
            }
            LivingWavePredators.Clear();
            _cougarReturns.Clear();
            FrozenZombieManager.ClearAllZombies();
        }

        public static void ApplyWeatherStage(WeatherStage stage, WindStrength windStrength, bool forceNightAurora)
        {
            _weatherNow = stage;
            _windNow = windStrength;
            _auroraNow = forceNightAurora;
            try
            {
                WeatherTransition.m_SuppressBlizzards = false;

                if (forceNightAurora)
                {
                    var tod = GameManager.GetTimeOfDayComponent();
                    if (tod != null && tod.IsDay())
                    {
                        tod.SetNormalizedTime(0.03f);
                    }
                    var aurora = GameManager.GetAuroraManager();
                    if (aurora != null)
                    {
                        AuroraManager.m_ForceDisable = false;
                        aurora.ForceAuroraNextOpportunity(true, true, 12f);
                        aurora.BoostAurora(true);
                        aurora.m_NormalizedActive = 1.0f;
                    }
                }
                else
                {
                    var aurora = GameManager.GetAuroraManager();
                    if (aurora != null) aurora.BoostAurora(false);
                }

                var wt = GameManager.GetWeatherTransitionComponent();
                if (wt != null)
                {
                    wt.ForceUnmanagedWeatherStage(stage, 5.0f);
                }

                var wind = GameManager.GetWindComponent();
                if (wind != null)
                {
                    wind.StartPhaseImmediate(windStrength, UnityEngine.Random.Range(0f, 360f));
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Weather transition warning: {ex.Message}");
            }
        }

        public static void Announce(string msg, float seconds = 4.0f)
        {
            MelonLogger.Msg($"[CoastalHorde] {msg}");
            if (_messages.Push(msg, seconds, important: false, Time.time)) ShowMessage(msg, seconds);
        }

        /// <summary>Сообщение, которое нельзя пропустить: ждёт своей очереди и не перекрывается другими.</summary>
        public static void AnnounceImportant(string msg, float seconds)
        {
            MelonLogger.Msg($"[CoastalHorde] {msg}");
            if (_messages.Push(msg, seconds, important: true, Time.time)) ShowMessage(msg, seconds);
        }

        private static readonly AnnounceQueue _messages = new AnnounceQueue();

        private static void UpdateMessages()
        {
            if (_messages.TryNext(Time.time, out string text, out float seconds)) ShowMessage(text, seconds);
        }

        private static void ShowMessage(string msg, float seconds)
        {
            try { HUDMessage.AddMessage(msg, seconds, true, true); } catch { }
        }
    }
}
