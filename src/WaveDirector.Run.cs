using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Забег целиком: сохранение, возврат к огню, засады у костра, этапы финала, закрытие хвоста волны.</summary>
    public static partial class WaveDirector
    {
        public const float RescueGraceSeconds = 25f;
        public const float FinalRespiteSeconds = 30f;

        public static bool ManualPaused = false;
        public static int FinalStage = 0;
        public static bool WardReady = false;
        public static bool IsAmbush => _ambushActive;
        public static bool IsOutdoors => _isOutdoorSceneActivelyLoaded;
        public static float GraceSecondsLeft => Mathf.Max(0f, _graceUntil - Time.time);

        private static SurvivalPhase _manualPausePhase;
        private static readonly List<Wound> _wounds = new List<Wound>();
        private static bool _ambushActive;
        private static SurvivalPhase _ambushReturnPhase;
        private static float _ambushReturnTimer;
        private static int _reinforcePending;
        private static int _reinforceGeneration = -1;
        private static float _tailSeconds;
        private static float _graceUntil;
        private static bool _rescuePending;
        private static int _saveTries;
        private static float _saveNextTry;
        private static WeatherStage _weatherNow = WeatherStage.Clear;
        private static WindStrength _windNow = WindStrength.Calm;
        private static bool _auroraNow;

        /// <summary>Ещё есть враги, которые только выходят на поле.</summary>
        private static bool SpawningNow => _spawningCoroutineActive
            || (_reinforcePending > 0 && _reinforceGeneration == _spawnGenerationId)
            || _cougarReturns.Count > 0;

        private static void ResetRunExtras()
        {
            ManualPaused = false;
            FinalStage = 0;
            WardReady = false;
            _wounds.Clear();
            _ambushActive = false;
            _skyBonfire = -1;
            ResetChase();
            _reinforcePending = 0;
            _tailSeconds = 0f;
            _graceUntil = 0f;
            _rescuePending = false;
            _saveTries = 0;
            _messages.Clear();
            _restPanelOpen = false;
            ResetStruggleExtras();
            ResetWaveExtras();
            RunMode.LoadChoice();
            BonfireTasks.Reset();
        }

        /// <summary>Выход в меню или загрузка: забыть забег, ничего не показывая.</summary>
        public static void DropRunSilently()
        {
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            Phase = SurvivalPhase.Inactive;
            IsFinalAuroraSiegeActive = false;
            ShowVictoryBannerCard = false;
            ActiveBlueprint = null;
            CurrentWaveNumber = 0;
            LivingWavePredators.Clear();
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();
            ResetRunExtras();
            FrozenZombieManager.ClearAllZombies();
            LootCacheManager.ResetAllSessionState();
            SignalBonfireManager.ResetAllSessionState();
        }

        // ---------- пауза по F5 ----------

        public static void ResumeOrStart(string scene)
        {
            if (RunStore.HasPending)
            {
                RunStore.ApplyPending();
                return;
            }
            if (!ManualPaused)
            {
                StartNewSurvivalRun(scene);
                return;
            }
            ManualPaused = false;
            Phase = _manualPausePhase == SurvivalPhase.WaveCombat ? SurvivalPhase.WavePausedIndoors : _manualPausePhase;
            RebuildOutdoorObjects();
            if (_isOutdoorSceneActivelyLoaded) ApplyWeatherStage(_weatherNow, _windNow, _auroraNow);
            RefreshPauseStates();
            _outdoorStableSinceTime = Time.time;
            Announce($"Операция продолжается: костры {SignalBonfireManager.LitBonfireCount}/{SignalBonfireManager.TotalBonfiresRequired}, волна {CurrentWaveNumber}.", 4f);
        }

        private static void RebuildOutdoorObjects()
        {
            if (!_isOutdoorSceneActivelyLoaded) return;
            LootCacheManager.ClearOutdoorBeaconVisuals();
            SignalBonfireManager.ClearSceneBonfireObjects();
            LootCacheManager.OnSceneTransition(_currentScene);
            SignalBonfireManager.OnSceneTransition();
            LootCacheManager.EnsureCoastalRegionCachesSpawned();
            SignalBonfireManager.EnsureSignalBonfiresSpawned();
        }

        // ---------- сохранение ----------

        public static RunData CaptureRun()
        {
            if (Phase == SurvivalPhase.Inactive && !ManualPaused) return null;
            var d = new RunData
            {
                Phase = ManualPaused ? _manualPausePhase : Phase,
                ManualPaused = ManualPaused,
                Wave = CurrentWaveNumber,
                Countdown = CountdownTimer,
                Kills = TotalKillsAllWaves,
                ElapsedSeconds = RunElapsedSeconds,
                WaveTotal = TotalWaveEnemyCount,
                Blueprint = ActiveBlueprint,
                Remaining = new List<PredatorKind>(_pausedRemainingPredators.Count > 0 ? _pausedRemainingPredators : _authoritativeRemainingPredators),
                Wounds = new List<Wound>(_wounds),
                Final = IsFinalAuroraSiegeActive,
                FinalStage = FinalStage,
                Ambush = _ambushActive,
                AmbushReturnPhase = _ambushReturnPhase,
                AmbushReturnTimer = _ambushReturnTimer,
                Ward = WardReady,
                Difficulty = RunMode.Difficulty,
                Bonfires = RunMode.Bonfires,
                ShelterLeft = _shelterLeft,
                ShelterStrikes = _shelterStrikes,
                RingLeft = _ringLeft,
                ChaseDone = _chaseDone,
                ChaseRoad = _chaseRoad
            };
            BonfireTasks.Export(d);
            AddLivingWounds(d.Wounds);
            SignalBonfireManager.Export(d);
            LootCacheManager.Export(d);
            return d;
        }

        public static void RestoreRun(RunData d)
        {
            DropRunSilently();
            HordeRules.ReplaceStormCougars(d);
            CurrentWaveNumber = d.Wave;
            CountdownTimer = d.Countdown;
            TotalKillsAllWaves = d.Kills;
            RunElapsedSeconds = d.ElapsedSeconds;
            TotalWaveEnemyCount = d.WaveTotal;
            ActiveBlueprint = d.Blueprint;
            _authoritativeRemainingPredators.AddRange(d.Remaining);
            _pausedRemainingPredators.AddRange(d.Remaining);
            _wounds.AddRange(d.Wounds);
            IsFinalAuroraSiegeActive = d.Final;
            FinalStage = d.FinalStage;
            _ambushActive = d.Ambush;
            _ambushReturnPhase = d.AmbushReturnPhase;
            _ambushReturnTimer = d.AmbushReturnTimer;
            WardReady = d.Ward;
            RunMode.Difficulty = Mathf.Clamp(d.Difficulty, HordeRules.Easy, HordeRules.Hard);
            RunMode.Bonfires = HordeRules.BonfiresFromSave(d.Bonfires, d.ShortRun, RunMode.Difficulty, d.Lit);
            _shelterLeft = d.ShelterLeft;
            _shelterStrikes = d.ShelterStrikes;
            _ringLeft = d.RingLeft;
            _chaseDone = d.ChaseDone;
            _chaseRoad = d.ChaseRoad;
            BonfireTasks.Import(d);
            _lastWarnedSecond = -1;
            AchievementManager.ResetPerRunCounters();
            SignalBonfireManager.Import(d);
            LootCacheManager.Import(d);
            CurrentWeatherLabel = ActiveBlueprint != null ? ActiveBlueprint.WeatherNameRu : "Ясно (подготовка)";
            if (ActiveBlueprint != null)
            {
                _weatherNow = ActiveBlueprint.Weather;
                _windNow = ActiveBlueprint.Wind;
                _auroraNow = ActiveBlueprint.ForceNightAurora;
            }

            if (d.ManualPaused)
            {
                ManualPaused = true;
                _manualPausePhase = d.Phase;
                Announce($"Операция «{RunMode.TitleUpper.ToLower()}» стоит на паузе (F5 – продолжить).", 5f);
                return;
            }
            Phase = d.Phase == SurvivalPhase.WaveCombat ? SurvivalPhase.WavePausedIndoors : d.Phase;
            _graceUntil = Time.time + 12f;
            Announce($"Забег восстановлен: костры {d.Lit.Count}/{SignalBonfireManager.TotalBonfiresRequired}, волна {d.Wave}, убито {d.Kills}.", 6f);
        }

        /// <summary>Просит игру сохраниться; если сейчас нельзя, пробует ещё несколько раз.</summary>
        private static void RequestSave()
        {
            _saveTries = 4;
            _saveNextTry = Time.time + 1.5f;
        }

        private static void UpdateSaveRequest()
        {
            if (_saveTries <= 0 || Time.time < _saveNextTry || _rescuePending || IsPlayerInStruggleOrRecoveryGrace()) return;
            _saveTries--;
            float asked = Time.time;
            _saveNextTry = asked + 8f;
            try { GameManager.TriggerSurvivalSaveAndDisplayHUDMessage(); }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Сохранение после костра: {ex.Message}"); }
            MelonCoroutines.Start(ConfirmSave(asked));
        }

        private static IEnumerator ConfirmSave(float asked)
        {
            yield return new WaitForSeconds(6f);
            if (RunStore.LastWriteTime >= asked) _saveTries = 0;
            else if (_saveTries <= 0) MelonLogger.Warning("[CoastalHorde] Игра не дала сохраниться после костра; прогресс запишется при следующем сохранении.");
        }

        // ---------- раны ----------

        private static void AddLivingWounds(List<Wound> into)
        {
            foreach (var p in LivingWavePredators)
            {
                try
                {
                    bool gone = p.Zombie != null ? p.Zombie.Root == null : p.Ai == null;
                    if (!gone)
                    {
                        if (p.IsDeadOrDestroyed()) continue;
                        p.RememberWounds();
                    }
                    if (p.HpFraction < 0.99f || p.MaskBroken || p.Grabs > 0)
                        into.Add(new Wound { Kind = p.Kind, Grabs = p.Grabs, HpFraction = Mathf.Clamp(p.HpFraction, 0.05f, 1f), MaskBroken = p.MaskBroken });
                }
                catch { }
            }
            foreach (var c in _cougarReturns)
                into.Add(new Wound { Kind = c.Kind, HpFraction = c.HpFraction, Grabs = c.Grabs });
        }

        private static void ApplyStoredWound(TrackedWavePredator p)
        {
            var w = HordeRules.TakeWound(_wounds, p.Kind);
            if (w == null) return;
            p.Grabs = w.Grabs;
            p.HpFraction = w.HpFraction;
            try
            {
                if (p.Zombie != null)
                {
                    p.Zombie.CurrentHp = p.Zombie.MaxHp * w.HpFraction;
                    if (w.MaskBroken)
                    {
                        p.Zombie.BoneArmorHitsRemaining = 0;
                        if (p.Zombie.BoneMaskObject != null) p.Zombie.BoneMaskObject.SetActive(false);
                    }
                }
                else if (p.Ai != null) p.Ai.m_CurrentHP = p.Ai.m_MaxHP * w.HpFraction;
                MelonLogger.Msg($"[CoastalHorde] {p.Kind} возвращается раненым: {w.HpFraction * 100f:F0}% ОЗ.");
            }
            catch { }
        }

        /// <summary>Выпускает врага. Если модель не создалась, вычёркивает его, чтобы волна не зависла.</summary>
        private static bool SpawnOne(PredatorKind kind, float angle)
        {
            int before = LivingWavePredators.Count;
            if (WaveDefinitions.IsUndeadWalkerKind(kind)) SpawnSingleUndeadWalker(kind, angle);
            else SpawnSinglePredatorDirect(kind, angle);
            if (LivingWavePredators.Count > before)
            {
                ApplyStoredWound(LivingWavePredators[LivingWavePredators.Count - 1]);
                return true;
            }
            RemoveOneFromAuthoritativeRemaining(kind);
            MelonLogger.Warning($"[CoastalHorde] {kind} не появился и снят со счёта волны.");
            return false;
        }

        // ---------- розжиг: на свет идут враги ----------

        public static void OnBonfireFlameSeen(ActiveSignalBonfire bonfire, bool viaFlare)
        {
            if (IsFinalAuroraSiegeActive || Phase == SurvivalPhase.ExtractionToQuonset || Phase == SurvivalPhase.CampaignVictory) return;
            int lit = SignalBonfireManager.LitBonfireCount - (bonfire.IsLit ? 1 : 0);
            if (StartBonfireEvent(bonfire.Index, viaFlare, lit)) return;
            int n = HordeRules.LureCount(viaFlare, LivingWavePredators.Count, lit, SignalBonfireManager.TotalBonfiresRequired);
            if (n <= 0) return;
            CallEnemies(HordeRules.LureKinds(HordeRules.LitForDifficulty(lit, RunMode.Bonfires), n), "ЗАСАДА У КОСТРА", "Огонь виден издалека!");
        }

        /// <summary>Враги сверх волны: в бою – подкрепление, в передышке – короткая засада.</summary>
        private static void CallEnemies(List<PredatorKind> kinds, string titleRu, string subtitleRu)
        {
            int n = kinds.Count;

            if (Phase == SurvivalPhase.WaveCombat || Phase == SurvivalPhase.WavePausedIndoors)
            {
                _authoritativeRemainingPredators.AddRange(kinds);
                TotalWaveEnemyCount += n;
                if (Phase == SurvivalPhase.WavePausedIndoors) _pausedRemainingPredators.AddRange(kinds);
                else StartReinforcements(kinds);
                return;
            }

            // передышка или подготовка: короткая засада, таймер волны потом пойдёт с того же места
            _ambushActive = true;
            _ambushReturnPhase = Phase;
            _ambushReturnTimer = CountdownTimer;
            ResetWaveExtras();
            _wounds.Clear();
            _tailSeconds = 0f;
            _pausedRemainingPredators.Clear();
            _authoritativeRemainingPredators.Clear();
            _authoritativeRemainingPredators.AddRange(kinds);
            TotalWaveEnemyCount = n;
            LivingWavePredators.Clear();
            ActiveBlueprint = new WaveBlueprint
            {
                WaveNumber = CurrentWaveNumber,
                TitleRu = titleRu,
                SubtitleRu = subtitleRu,
                Weather = _weatherNow,
                Wind = _windNow,
                WeatherNameRu = CurrentWeatherLabel,
                ForceNightAurora = _auroraNow
            };
            Phase = SurvivalPhase.WaveCombat;
            _lastAiTickTime = Time.time;
            _spawnGenerationId++;
            _spawningCoroutineActive = false;
            StartReinforcements(kinds);
        }

        private static void StartReinforcements(List<PredatorKind> kinds)
        {
            if (_reinforceGeneration != _spawnGenerationId) _reinforcePending = 0;
            _reinforceGeneration = _spawnGenerationId;
            _reinforcePending += kinds.Count;
            MelonCoroutines.Start(ReinforceCoroutine(kinds, _spawnGenerationId));
        }

        private static IEnumerator ReinforceCoroutine(List<PredatorKind> kinds, int generation)
        {
            yield return new WaitForSeconds(4f);
            Transform pt = GameManager.GetPlayerTransform();
            Vector3 me = pt != null ? pt.position : Vector3.zero;
            float bearing = ChaseActive ? ChaseBearing(me) : ChooseWaveAssaultBearing(me);
            for (int i = 0; i < kinds.Count; i++)
            {
                while (generation == _spawnGenerationId && Phase == SurvivalPhase.WaveCombat
                       && (IsPausedTimedAction || IsPlayerInStruggleOrRecoveryGrace()))
                    yield return new WaitForSeconds(0.3f);
                // уход в укрытие меняет поколение: недошедшие враги выйдут вместе с остальными при возврате
                if (generation != _spawnGenerationId || Phase != SurvivalPhase.WaveCombat) yield break;
                SpawnOne(kinds[i], bearing + (i % 2 == 0 ? 0.35f : -0.35f) * (1 + i / 2));
                _reinforcePending--;
                yield return new WaitForSeconds(1.2f);
            }
        }

        // ---------- конец волны ----------

        private static void OnWaveCleared()
        {
            BonfireTasks.OnFightWon();
            _tailSeconds = 0f;
            _wounds.Clear();
            if (_ambushActive)
            {
                bool chase = ChaseActive;
                _ambushActive = false;
                _spawnGenerationId++;
                _authoritativeRemainingPredators.Clear();
                _pausedRemainingPredators.Clear();
                Phase = _ambushReturnPhase;
                CountdownTimer = Mathf.Max(20f, _ambushReturnTimer);
                _lastWarnedSecond = -1;
                _chaseNext = Time.time + HordeRules.ChasePauseSeconds;
                Announce(chase ? "Погоня отбита! Скорее в гараж «Куонсет»!" : "Засада отбита. Передышка продолжается.", 4f);
            }
            else if (IsFinalAuroraSiegeActive)
            {
                if (FinalStage >= HordeRules.FinalStages) BeginQuonsetExtractionPhase();
                else BeginFinalRespite();
            }
            else if (SignalBonfireManager.AllBonfiresLit) LaunchFinalAuroraExtractionSiege();
            else BeginInterWaveBreather();
        }

        private static void UpdateTail(float dt, Vector3 playerPos)
        {
            float nearest = float.MaxValue;
            foreach (var p in LivingWavePredators)
                nearest = Mathf.Min(nearest, Vector3.Distance(p.GetPosition(), playerPos));
            _tailSeconds = HordeRules.NextTail(_tailSeconds, dt, SpawningNow, LivingWavePredators.Count, _authoritativeRemainingPredators.Count, nearest);
            if (_tailSeconds < (IsFinalAuroraSiegeActive ? HordeRules.FinalTailSeconds : HordeRules.TailSeconds)) return;

            MelonLogger.Msg($"[CoastalHorde] Хвост волны закрыт: осталось {LivingWavePredators.Count}, ближайший в {nearest:F0} м.");
            _spawnGenerationId++;
            ClearActiveWavePredators();
            _authoritativeRemainingPredators.Clear();
            Announce("Последние враги отстали и ушли в метель.", 3.5f);
            OnWaveCleared();
        }

        // ---------- финал в три этапа ----------

        private static void BeginFinalRespite()
        {
            Phase = SurvivalPhase.InterWaveBreather;
            CountdownTimer = FinalRespiteSeconds;
            _lastWarnedSecond = -1;
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();
            try
            {
                GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(25f, DamageSource.Unspecified);
                GameManager.GetPlayerMovementComponent()?.AddSprintStamina(100f);
                GameManager.GetPlayerManagerComponent()?.ApplyFreezingBuff(30f, 0.7f, 1.0f, 2.0f);
            }
            catch { }
            Announce($"ФИНАЛ: этап {FinalStage} из {HordeRules.FinalStages} отбит! (+25% ОЗ) Следующий через {FinalRespiteSeconds:F0} сек.", 6f);
        }

        private static void LaunchFinalStage(int stage)
        {
            FinalStage = stage;
            var bp = WaveDefinitions.BuildFinalStage(stage, CurrentWaveNumber);
            HordeRules.ScaleEnemies(bp.Enemies, RunMode.Difficulty);
            if (!IsPausedIndoors && _isOutdoorSceneActivelyLoaded)
            {
                LaunchBlueprintNow(bp);
                return;
            }
            ResetWaveExtras();
            ActiveBlueprint = bp;
            CurrentWeatherLabel = bp.WeatherNameRu;
            var ordered = OrderWaveByTacticalEchelons(bp);
            _wounds.Clear();
            _authoritativeRemainingPredators.Clear();
            _pausedRemainingPredators.Clear();
            _authoritativeRemainingPredators.AddRange(ordered);
            _pausedRemainingPredators.AddRange(ordered);
            TotalWaveEnemyCount = ordered.Count;
            Phase = SurvivalPhase.WavePausedIndoors;
        }

        // ---------- возврат к огню вместо смерти ----------

        public static bool CanFireSave() => Phase != SurvivalPhase.Inactive && Phase != SurvivalPhase.CampaignVictory && SignalBonfireManager.LitBonfireCount > 0
            && WaveDefinitions.IsCoastalHighwayScene(_currentScene, runAlreadyActive: true);

        private static float _rescueSafeUntil;

        /// <summary>Первые секунды после возврата к огню: падение и старые раны не убивают второй раз.</summary>
        public static bool JustRescued => Time.time < _rescueSafeUntil;

        /// <summary>Ровное свободное место у костра. Просто «3,6 м к югу» на острове попадало внутрь скалы: игрок падал и разбивался.</summary>
        private static Vector3 RescueSpot(Vector3 fire)
        {
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < 12; i++)
                {
                    float a = Mathf.PI + i * Mathf.PI / 6f, r = 3.4f + ring * 0.9f;
                    Vector3 want = fire + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r;
                    if (!UnityEngine.AI.NavMesh.SamplePosition(want, out var hit, 1.6f, UnityEngine.AI.NavMesh.AllAreas)) continue;
                    Vector3 p = LootCacheManager.SnapToGroundIgnoringDynamic(hit.position + Vector3.up * 0.3f);
                    float flat = Vector3.ProjectOnPlane(p - fire, Vector3.up).magnitude;
                    if (flat < 2.8f || Mathf.Abs(p.y - fire.y) > 1.2f || Mathf.Abs(p.y - hit.position.y) > 0.6f) continue;
                    if (Physics.CheckCapsule(p + Vector3.up * 0.6f, p + Vector3.up * 1.6f, 0.3f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    return p;
                }
            MelonLogger.Warning("[CoastalHorde] Возврат к огню: ровного места у костра нет, ставлю на прежнее.");
            return LootCacheManager.SnapToGroundIgnoringDynamic(fire + new Vector3(0f, 0.3f, -3.6f));
        }

        public static void RequestFireRescue()
        {
            if (_rescuePending) return;
            if (JustRescued)
            {
                // только что вернулся к огню: второй раз не переносим, просто поднимаем на ноги
                HealAfterRescue();
                return;
            }
            _rescuePending = true;
            MelonLogger.Msg("[CoastalHorde] Смертельный урон: огонь возвращает игрока.");
        }

        private static void UpdateFireRescue()
        {
            if (!_rescuePending) return;
            // Схватка должна доиграть до возврата управления. Новую звери не начнут (AttacksHeld),
            // а зависшую закончит UpdateStruggle, поэтому своего предела времени здесь нет.
            if (_struggleActive) return;
            _rescuePending = false;

            Transform pt = GameManager.GetPlayerTransform();
            Vector3 from = pt != null ? pt.position : Vector3.zero;
            bool outdoors = _isOutdoorSceneActivelyLoaded;
            bool inVehicle = false;
            try { var v = GameManager.GetPlayerInVehicle(); inVehicle = v != null && v.IsInside(); } catch { }

            var fire = SignalBonfireManager.FindLitForRescue(from, outdoors);
            bool final = IsFinalAuroraSiegeActive || SignalBonfireManager.AllBonfiresLit;
            bool fresh = !final && fire.HasValue && SignalBonfireManager.IsFresh(fire.Value.index);
            bool keepFire = final || fresh;

            _rescueSafeUntil = Time.time + HordeRules.RescueSafeSeconds;
            HealAfterRescue();
            if (outdoors && !inVehicle && fire.HasValue)
            {
                Vector3 firePos = fire.Value.pos; // дальше 2,55 м, иначе фаер в руке сразу зажжёт костёр снова
                Vector3 to = RescueSpot(firePos) + Vector3.up * 0.1f;
                try
                {
                    GameManager.GetPlayerManagerComponent().TeleportPlayer(to, Quaternion.LookRotation(Vector3.ProjectOnPlane(firePos - to, Vector3.up)));
                }
                catch (Exception ex) { MelonLogger.Error($"[CoastalHorde] Перенос к костру не удался: {ex.Message}"); }
            }

            if (Phase == SurvivalPhase.WaveCombat || Phase == SurvivalPhase.WavePausedIndoors)
            {
                if (IsFinalAuroraSiegeActive)
                {
                    // этап финала начинается заново
                    ResetWaveExtras();
                    _spawnGenerationId++;
                    _spawningCoroutineActive = false;
                    ClearActiveWavePredators();
                    _wounds.Clear();
                    _pausedRemainingPredators.Clear();
                    _authoritativeRemainingPredators.Clear();
                    _authoritativeRemainingPredators.AddRange(OrderWaveByTacticalEchelons(ActiveBlueprint));
                    _pausedRemainingPredators.AddRange(_authoritativeRemainingPredators);
                    TotalWaveEnemyCount = _authoritativeRemainingPredators.Count;
                    Phase = SurvivalPhase.WavePausedIndoors;
                }
                else if (Phase == SurvivalPhase.WaveCombat) PauseActiveWaveForShelter(silentAnnouncement: true);
            }
            _graceUntil = Time.time + RescueGraceSeconds;

            string name = "дальний костёр";
            if (fire.HasValue)
            {
                name = $"«{fire.Value.name}»";
                if (!keepFire) SignalBonfireManager.Extinguish(fire.Value.index);
            }
            Announce(Phase == SurvivalPhase.ExtractionToQuonset ? "ОГОНЬ ВЕРНУЛ ВАС К ЖИЗНИ. Идите в гараж «Куонсет»!" : fresh
                ? $"ОГОНЬ ВЕРНУЛ ВАС К ЖИЗНИ. Костёр {name} только что разгорелся и устоял!" : keepFire
                ? $"ОГОНЬ ВЕРНУЛ ВАС К ЖИЗНИ. Орда отступила на {RescueGraceSeconds:F0} сек, бой начнётся заново."
                : $"ОГОНЬ ВЕРНУЛ ВАС К ЖИЗНИ, но костёр {name} погас. Зажгите его снова! ({SignalBonfireManager.LitBonfireCount}/{SignalBonfireManager.TotalBonfiresRequired})", 8f);
            RequestSave();
        }

        private static void HealAfterRescue()
        {
            void Try(string what, Action a)
            {
                try { a(); } catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Возврат к огню, {what}: {ex.Message}"); }
            }
            CureWounds();
            Try("здоровье", () => { var c = GameManager.GetConditionComponent(); c.m_CurrentHP = c.m_MaxHP * 0.45f; });
            Try("холод", () => GameManager.GetFreezingComponent().m_CurrentFreezing = 0f);
            Try("переохлаждение", () => GameManager.GetHypothermiaComponent().HypothermiaEnd(false));
            Try("силы", () => GameManager.GetPlayerMovementComponent().AddSprintStamina(100f));
            Try("тепло", () => GameManager.GetPlayerManagerComponent().ApplyFreezingBuff(60f, 0.85f, 1.5f, 4.0f));
        }

        /// <summary>Кровотечение, рваные раны, заражение.</summary>
        public static void CureWounds()
        {
            try { var x = GameManager.GetSevereLacerations(); if (x != null && x.HasAffliction()) x.Cure(AfflictionOptions.None); } catch { }
            try { var x = GameManager.GetBloodLossComponent(); if (x != null && x.GetAfflictionsCount() > 0) x.Cure(); } catch { }
            try { var x = GameManager.GetInfectionRiskComponent(); if (x != null && x.HasInfectionRisk()) x.Cure(); } catch { }
            try { var x = GameManager.GetInfectionComponent(); if (x != null && x.HasInfection()) x.Cure(); } catch { }
        }

        /// <summary>Новый забег начинается на рассвете, если сейчас вечер или ночь.</summary>
        private static void StartAtDawn()
        {
            try
            {
                var tod = GameManager.GetTimeOfDayComponent();
                float t = tod.GetNormalizedTime();
                if (t < 0.27f || t > 0.6f) tod.SetNormalizedTime(0.30f);
            }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Рассвет не выставлен: {ex.Message}"); }
        }
    }
}
