using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Осада дома во время волны и круг огня у горящего костра.</summary>
    public static partial class WaveDirector
    {
        private static float _shelterLeft = -1f; // меньше нуля – запас полный
        private static int _shelterStrikes;
        private static float _shelterHours = -1f;
        private static float _ringLeft = HordeRules.RingSeconds;
        private static float _ringUsedAt = -10f;
        private static bool _ringOutSaid;

        /// <summary>Каждая волна, засада и этап финала начинаются с полным запасом.</summary>
        private static void ResetWaveExtras()
        {
            _beastGrabs.Clear();
            _shelterLeft = -1f;
            _shelterStrikes = 0;
            _shelterHours = -1f;
            _ringLeft = HordeRules.RingSeconds;
            _ringUsedAt = -10f;
            _ringOutSaid = false;
        }

        public static bool CanChangeLength => Phase == SurvivalPhase.ScavengePrep && CurrentWaveNumber == 0
            && SignalBonfireManager.LitBonfireCount == 0 && !SignalBonfireManager.AnyKindling;

        // ---------- осада ----------

        public static float ShelterLeft => _shelterLeft < 0f ? HordeRules.ShelterSeconds(RunMode.Difficulty) : _shelterLeft;

        private static bool FireAtStake => !ChaseActive && !IsFinalAuroraSiegeActive && SignalBonfireManager.LitBonfireCount >= 2;

        public static string GetShelterText()
        {
            if (!IsPausedIndoors) return "Прогресс волны и зажжённых костров сохранён! Подлечитесь и выходите продолжать операцию!";
            if (_restPanelOpen) return GetSleepWarning();
            if (_shelterStrikes >= HordeRules.ShelterMaxStrikes) return "Орда сделала своё дело и ждёт снаружи. Подлечитесь и выходите!";
            return $"ОСАДА: укрытие продержится {HordeRules.ClockRu(ShelterLeft)}, потом {(FireAtStake ? "орда погасит один из костров" : "к орде придёт подкрепление")}. Сон тратит запас быстрее";
        }

        private static bool _restPanelOpen;

        /// <summary>Игрок открыл или закрыл окно сна.</summary>
        public static void OnRestPanel(bool open)
        {
            bool was = _restPanelOpen;
            _restPanelOpen = open;
            if (open && !was && Phase == SurvivalPhase.WavePausedIndoors && IsPausedIndoors) Announce(GetSleepWarning(), 6f);
        }

        private static string GetSleepWarning()
        {
            if (_shelterStrikes >= HordeRules.ShelterMaxStrikes) return "МОЖНО СПАТЬ: до конца этой волны орда больше ничего не погасит";
            int h = HordeRules.SafeSleepHours(ShelterLeft);
            string loss = FireAtStake ? "орда погасит один костёр" : "к орде придёт подкрепление";
            return h > 0 ? $"ОСАДА! Безопасно спать не больше {h} ч, дольше: {loss}" : $"ОСАДА! Спать опасно: за первый же час {loss}";
        }

        private static void UpdateShelterPressure()
        {
            if (!IsPausedIndoors || _rescuePending || GraceSecondsLeft > 0f || _shelterStrikes >= HordeRules.ShelterMaxStrikes)
            {
                _shelterHours = -1f;
                return;
            }
            float hours;
            try { hours = GameManager.GetTimeOfDayComponent().GetHoursPlayedNotPaused(); } catch { hours = _shelterHours; }
            float before = ShelterLeft;
            _shelterLeft = Mathf.Max(0f, before - HordeRules.ShelterSpent(Time.deltaTime, _shelterHours < 0f ? 0f : hours - _shelterHours));
            _shelterHours = hours;

            bool Crossed(float mark) => before > mark && _shelterLeft <= mark;
            if (_shelterLeft <= 0f) ShelterStrike();
            else if (Crossed(HordeRules.ShelterLastWarnSeconds))
                KnockOnDoor($"Дверь трещит! Ещё {HordeRules.ShelterLastWarnSeconds:F0} сек, и {(FireAtStake ? "орда уйдёт гасить костёр" : "к ней придёт подкрепление")}.");
            else if (Crossed(HordeRules.ShelterWarnSeconds))
                KnockOnDoor("Мертвецы ломятся в дверь. Долго здесь не отсидеться!");
        }

        private static void KnockOnDoor(string text)
        {
            try { GameAudioManager.PlaySound("Play_SndMechDoorWoodLocked01", GameManager.GetPlayerObject()); } catch { }
            Announce(text, 4.5f);
        }

        private static void ShelterStrike()
        {
            _shelterStrikes++;
            _shelterLeft = -1f;
            Transform pt = GameManager.GetPlayerTransform();
            var fire = FireAtStake ? SignalBonfireManager.FindLitForRescue(pt != null ? pt.position : Vector3.zero, _isOutdoorSceneActivelyLoaded) : null;
            if (fire.HasValue)
            {
                SignalBonfireManager.Extinguish(fire.Value.index);
                _shelterStrikes = HordeRules.ShelterMaxStrikes; // больше одного костра за волну не гаснет
                KnockOnDoor($"Орда погасила костёр «{fire.Value.name}», пока вы сидели в укрытии! ({SignalBonfireManager.LitBonfireCount}/{SignalBonfireManager.TotalBonfiresRequired})");
                return;
            }
            var kinds = HordeRules.LureKinds(LitForDifficulty, HordeRules.ShelterReinforcements);
            if (_pausedRemainingPredators.Count == 0) _pausedRemainingPredators.AddRange(_authoritativeRemainingPredators);
            _pausedRemainingPredators.AddRange(kinds);
            _authoritativeRemainingPredators.Clear();
            _authoritativeRemainingPredators.AddRange(_pausedRemainingPredators);
            TotalWaveEnemyCount += kinds.Count;
            KnockOnDoor($"К орде снаружи пришло подкрепление: +{kinds.Count}.");
        }

        private static int LitForDifficulty => HordeRules.LitForDifficulty(SignalBonfireManager.LitBonfireCount, RunMode.Bonfires);

        // ---------- круг огня ----------

        /// <summary>Игрок стоит у горящего костра, и огонь ещё отпугивает волков.</summary>
        private static bool RingHolds(Vector3 playerPos, out Vector3 fire)
            => SignalBonfireManager.TryFindLitFire(playerPos, HordeRules.RingRadius, out fire) && _ringLeft > 0f;

        /// <summary>Волк подошёл к огню: отгоняем. Возвращает true, если обычное наведение на игрока сейчас не нужно.</summary>
        private static bool HoldWolfByFire(TrackedWavePredator entry, Vector3 playerPos)
        {
            if (!HordeRules.FearsFire(entry.Kind) || IsHoldingPlayer(entry.Ai) || !RingHolds(playerPos, out Vector3 fire)) return false;
            if (Vector3.Distance(entry.Ai.transform.position, fire) > HordeRules.RingWolfDistance) return false;
            _ringUsedAt = Time.time;
            if (Time.time >= entry.NextRetreatTime)
            {
                entry.NextRetreatTime = Time.time + 3f;
                entry.Ai.FleeFrom(fire);
            }
            return true;
        }

        /// <summary>Огонь тратится, только пока удерживает волков, иначе у костра можно было бы стоять вечно.</summary>
        private static void UpdateRing(float dt)
        {
            if (_ringLeft <= 0f || Time.time - _ringUsedAt > 1f) return;
            _ringLeft -= dt;
            if (_ringLeft > 0f || _ringOutSaid) return;
            _ringOutSaid = true;
            Announce("Волки привыкли к огню и больше его не боятся. До следующей волны!", 4f);
        }

        /// <summary>Нападение этого зверя сейчас удерживает огонь.</summary>
        public static bool FireStops(BaseAi ai)
        {
            if (Phase != SurvivalPhase.WaveCombat || _ringLeft <= 0f || ai == null) return false;
            foreach (var p in LivingWavePredators)
            {
                if (p.Ai == null || p.Ai.Pointer != ai.Pointer) continue;
                Transform pt = GameManager.GetPlayerTransform();
                return pt != null && HordeRules.FearsFire(p.Kind) && RingHolds(pt.position, out _);
            }
            return false;
        }

        private static string GetRingText(Vector3 playerPos)
        {
            if (!SignalBonfireManager.TryFindLitFire(playerPos, HordeRules.RingRadius, out _)) return string.Empty;
            return _ringLeft > 0f
                ? $"КРУГ ОГНЯ: волки боятся ещё {Mathf.CeilToInt(_ringLeft)} сек, мертвецы слабее"
                : "КРУГ ОГНЯ: мертвецы слабее, волки уже не боятся";
        }

        // ---------- стража логова ----------

        public static void CallDenGuards()
        {
            int n = Math.Max(2, Math.Min(HordeRules.DenGuards, HordeRules.MaxLivingWithLure - LivingWavePredators.Count));
            CallEnemies(HordeRules.LureKinds(LitForDifficulty, n), "СТРАЖА ЛОГОВА", "Вы подошли слишком близко!");
            Announce("ЛОГОВО! Стража идёт на вас. Перебейте её, и костёр можно будет зажечь.", 5.5f);
        }
    }
}
