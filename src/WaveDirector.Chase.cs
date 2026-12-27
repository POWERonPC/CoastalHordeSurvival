using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>События костров и погоня после финала. Враги выходят тем же путём, что и засады.</summary>
    public static partial class WaveDirector
    {
        // ---------- погоня ----------

        public static readonly Vector3 QuonsetDoor = new Vector3(767.5f, 24.6f, 649.5f);
        private static int _chaseDone;
        private static float _chaseRoad = -1f;
        private static float _chaseNext;

        /// <summary>Идёт бой по дороге к гаражу. Войти в гараж и победить можно и посреди него.</summary>
        public static bool ChaseActive => _ambushActive && _ambushReturnPhase == SurvivalPhase.ExtractionToQuonset;

        private static void ResetChase()
        {
            _chaseDone = 0;
            _chaseRoad = -1f;
            _chaseNext = 0f;
        }

        private static void UpdateChase()
        {
            if (IsAnyPauseActive || !_isOutdoorSceneActivelyLoaded || GraceSecondsLeft > 0f || _rescuePending || IsPlayerInStruggleOrRecoveryGrace()) return;
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null) return;
            float left = Vector3.Distance(pt.position, QuonsetDoor);
            if (_chaseRoad < left) _chaseRoad = left;
            if (Time.time < _chaseNext || !HordeRules.ChaseDue(_chaseDone, _chaseRoad, left)) return;
            int stage = _chaseDone++;
            var kinds = HordeRules.ChaseKinds(stage, RunMode.Difficulty);
            MelonLogger.Msg($"[CoastalHorde] Погоня {stage + 1}/{HordeRules.ChaseStages}: до гаража {left:F0} из {_chaseRoad:F0} м, врагов {kinds.Count}.");
            CallEnemies(kinds, stage == 2 ? "ЗАСЛОН У ГАРАЖА" : "ПОГОНЯ", string.Empty);
            Announce(HordeRules.ChaseTextRu(stage), 5f);
        }

        /// <summary>Первые две погони выходят со спины, заслон – со стороны гаража.</summary>
        private static float ChaseBearing(Vector3 player)
        {
            Vector3 d = _chaseDone >= HordeRules.ChaseStages ? QuonsetDoor - player : player - QuonsetDoor;
            return Mathf.Atan2(d.z, d.x);
        }

        public static string GetChaseText(string radar)
        {
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null) return radar;
            string road = $"ГАРАЖ: {Vector3.Distance(pt.position, QuonsetDoor):F0}м ({DirectionRu(QuonsetDoor)}), войдите внутрь для победы";
            return string.IsNullOrEmpty(radar) ? road : $"{road}   |   {radar}";
        }

        // ---------- события костров ----------

        private static int _skyBonfire = -1;
        private static (WeatherStage stage, WindStrength wind, bool aurora) _skyBefore, _skyEvent;

        public static void OnKindlingHalf(int bonfire)
        {
            var e = HordeRules.EventFor(bonfire);
            if (e != null) CallEvent(e.Half, SignalBonfireManager.LitBonfireCount);
        }

        /// <summary>Возвращает false, если у костра нет своего события.</summary>
        private static bool StartBonfireEvent(int bonfire, bool viaFlare, int litBefore)
        {
            var e = HordeRules.EventFor(bonfire);
            if (e == null) return false;
            if (!viaFlare) StartEventSky(bonfire, e.Sky);
            var plan = new System.Collections.Generic.List<PredatorKind>(e.Start);
            if (viaFlare) plan.AddRange(e.Half); // фаер зажигает сразу, и приходят тоже все сразу
            MelonLogger.Msg($"[CoastalHorde] Событие «{e.TitleRu}» (фаер={viaFlare}).");
            CallEvent(plan, litBefore);
            return true;
        }

        private static void CallEvent(System.Collections.Generic.IEnumerable<PredatorKind> plan, int litBefore)
        {
            if (IsFinalAuroraSiegeActive || Phase == SurvivalPhase.Inactive || Phase == SurvivalPhase.ExtractionToQuonset || Phase == SurvivalPhase.CampaignVictory) return;
            if (litBefore >= SignalBonfireManager.TotalBonfiresRequired - 1) return; // последний костёр сразу начинает финал
            var kinds = HordeRules.EventKinds(plan, HordeRules.LitForDifficulty(litBefore, RunMode.Bonfires), RunMode.Difficulty, LivingWavePredators.Count);
            if (kinds.Count > 0) CallEnemies(kinds, "ЗАСАДА У КОСТРА", "Огонь виден издалека!");
        }

        private static void StartEventSky(int bonfire, EventSky sky)
        {
            if (sky == EventSky.None || (Phase != SurvivalPhase.ScavengePrep && Phase != SurvivalPhase.InterWaveBreather)) return;
            EndEventSky(_skyBonfire);
            _skyBefore = (_weatherNow, _windNow, _auroraNow);
            _skyEvent = sky == EventSky.Blizzard ? (WeatherStage.Blizzard, WindStrength.Blizzard, false)
                : sky == EventSky.Fog ? (WeatherStage.DenseFog, WindStrength.SlightlyWindy, false)
                : sky == EventSky.Gale ? (WeatherStage.HeavySnow, WindStrength.VeryWindy, false)
                : (WeatherStage.ElectrostaticFog, WindStrength.SlightlyWindy, false);
            _skyBonfire = bonfire;
            ApplyWeatherStage(_skyEvent.stage, _skyEvent.wind, _skyEvent.aurora);
        }

        /// <summary>Костёр зажжён, погас или брошен: возвращаем прежнюю погоду, если её уже не сменила волна.</summary>
        public static void EndEventSky(int bonfire)
        {
            if (_skyBonfire < 0 || bonfire != _skyBonfire) return;
            _skyBonfire = -1;
            if (_ambushActive && ActiveBlueprint != null)
            {
                ActiveBlueprint.Weather = _skyBefore.stage;
                ActiveBlueprint.Wind = _skyBefore.wind;
                ActiveBlueprint.ForceNightAurora = _skyBefore.aurora;
            }
            if ((_weatherNow, _windNow, _auroraNow) != _skyEvent) return;
            if (_isOutdoorSceneActivelyLoaded) ApplyWeatherStage(_skyBefore.stage, _skyBefore.wind, _skyBefore.aurora);
            else (_weatherNow, _windNow, _auroraNow) = _skyBefore;
        }

        /// <summary>Игрок ушёл от недогоревшего костра.</summary>
        public static void LeaveEventSky(int bonfire, float dist)
        {
            if (bonfire == _skyBonfire && dist > 60f) EndEventSky(bonfire);
        }
    }
}
