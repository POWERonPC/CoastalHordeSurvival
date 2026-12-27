using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>
    /// Схватки со зверями: зверя, который держит игрока, нельзя убирать со сцены (камера игры привязана к нему,
    /// и без него экран остаётся чёрным), а после схватки игроку положена передышка.
    /// </summary>
    public static partial class WaveDirector
    {
        private class CougarReturn
        {
            public PredatorKind Kind;
            public float HpFraction;
            public int Grabs;
            public float SecondsLeft;
            public bool Warned;
        }

        private static readonly List<CougarReturn> _cougarReturns = new List<CougarReturn>();
        private static readonly List<BaseAi> _destroyAfterStruggle = new List<BaseAi>();
        private static bool _struggleActive;
        private static IntPtr _strugglePartner = IntPtr.Zero;
        private static float _struggleStartedAt;
        private static float _attackGraceUntil;
        private static float _undeadHoldUntil;

        /// <summary>Сколько ещё секунд звери не нападают после схватки.</summary>
        public static float AttackGraceLeft => Mathf.Max(0f, _attackGraceUntil - Time.time);

        /// <summary>Сейчас никто не может начать новую схватку.</summary>
        public static bool AttacksHeld => Phase != SurvivalPhase.Inactive
            && (_struggleActive || _rescuePending || Time.time < _attackGraceUntil || Time.time < _graceUntil);

        private static bool UndeadHeld => _struggleActive || _rescuePending || Time.time < _undeadHoldUntil;

        private static bool IsCougar(PredatorKind k) => k == PredatorKind.Cougar || k == PredatorKind.AuroraCougar;

        private static void ResetStruggleExtras()
        {
            _cougarReturns.Clear();
            _attackGraceUntil = 0f;
            _undeadHoldUntil = 0f;
        }

        private static bool IsHoldingPlayer(BaseAi ai)
        {
            try
            {
                var ps = GameManager.GetPlayerStruggleComponent();
                return ps != null && ps.m_Active && ps.m_PartnerBaseAi != null && ps.m_PartnerBaseAi.Pointer == ai.Pointer;
            }
            catch { return false; }
        }

        /// <summary>Следит за схваткой от захвата до возврата управления. Вызывается каждый кадр.</summary>
        private static void UpdateStruggle()
        {
            PlayerStruggle ps = null;
            bool active = false;
            try
            {
                ps = GameManager.GetPlayerStruggleComponent();
                active = ps != null && ps.m_Active;
                if (active)
                {
                    var partner = ps.m_PartnerBaseAi;
                    if (!_struggleActive)
                    {
                        _struggleStartedAt = Time.time;
                        _strugglePartner = partner != null ? partner.Pointer : IntPtr.Zero;
                        MelonLogger.Msg($"[CoastalHorde] Схватка: {(partner != null ? partner.name : "?")}.");
                    }
                    bool stuck = Time.time - _struggleStartedAt > HordeRules.StruggleStuckSeconds;
                    if (partner == null || stuck)
                    {
                        ForceEndStruggle(ps, partner == null ? "зверь исчез" : "затянулась");
                        active = false;
                    }
                }
            }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Проверка схватки: {ex.Message}"); }

            bool ended = _struggleActive && !active;
            _struggleActive = active;
            if (!ended) return;

            for (int i = 0; i < _destroyAfterStruggle.Count; i++) DestroyPredatorObjectCompletely(_destroyAfterStruggle[i]);
            _destroyAfterStruggle.Clear();
            if (Phase != SurvivalPhase.Inactive) OnStruggleEnded();
            _strugglePartner = IntPtr.Zero;
        }

        /// <summary>Возвращает камеру, свет и управление, если игра сама закончить схватку уже не может.</summary>
        private static void ForceEndStruggle(PlayerStruggle ps, string why)
        {
            MelonLogger.Warning($"[CoastalHorde] Схватка прервана ({why}): возвращаю камеру и управление.");
            try { ps.GetUpAnimationComplete(); }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Конец схватки: {ex.Message}"); }
            if (!ps.m_Active) return;
            ps.m_Active = false;
            try { GameManager.GetPlayerManagerComponent().SetControlMode(PlayerControlMode.Normal); } catch { }
            try { CameraFade.FadeIn(0.5f, 0f, null); } catch { }
        }

        private static void OnStruggleEnded()
        {
            _undeadHoldUntil = Time.time + HordeRules.UndeadGraceSeconds;
            int index = LivingWavePredators.FindIndex(p => p.Ai != null && p.Ai.Pointer == _strugglePartner);
            bool big = index >= 0 && HordeRules.IsBigBeast(LivingWavePredators[index].Kind);
            float grace = big ? HordeRules.BigBeastGraceSeconds : HordeRules.WolfGraceSeconds;
            _attackGraceUntil = Time.time + grace;
            MelonLogger.Msg($"[CoastalHorde] Схватка окончена, звери не нападают {grace:F0} сек.");
            if (index >= 0 && IsCougar(LivingWavePredators[index].Kind) && !LivingWavePredators[index].IsDeadOrDestroyed()) SendCougarAway(index, grabbed: true);
            else if (big && !LivingWavePredators[index].IsDeadOrDestroyed()) CountBeastGrab(index);
        }

        /// <summary>Пума после броска уходит, теряет силы и возвращается с предупреждением. После второго броска не возвращается.</summary>
        private static void SendCougarAway(int index, bool grabbed)
        {
            var entry = LivingWavePredators[index];
            entry.RememberWounds();
            int grabs = entry.Grabs + (grabbed ? 1 : 0);
            float hp = grabbed ? HordeRules.CougarHpAfterGrab(entry.HpFraction) : entry.HpFraction;
            DestroyPredatorObjectCompletely(entry.Ai);
            LivingWavePredators.RemoveAt(index);

            if (grabbed && HordeRules.CougarGivesUp(hp, grabs))
            {
                RemoveOneFromAuthoritativeRemaining(entry.Kind);
                TotalKillsAllWaves++;
                GrantKillAdrenalineBoost();
                AchievementManager.OnWaveEnemyKilled(entry.Kind);
                Announce($"Вы отбились: {WaveDefinitions.GetPredatorNameRu(entry.Kind)} ушла и больше не вернётся! Осталось угроз: {_authoritativeRemainingPredators.Count} / {TotalWaveEnemyCount}", 4.5f);
                return;
            }
            bool alone = LivingWavePredators.Count == 0 && !_spawningCoroutineActive;
            _cougarReturns.Add(new CougarReturn
            {
                Kind = entry.Kind,
                HpFraction = hp,
                Grabs = grabs,
                SecondsLeft = !grabbed ? 8f : alone ? HordeRules.CougarReturnAloneSeconds : HordeRules.CougarReturnSeconds
            });
            if (grabbed) Announce("Пума отскочила в темноту. Перевяжитесь: у вас есть время.", 4.5f);
        }

        private static void UpdateCougarReturns(float dt)
        {
            for (int i = _cougarReturns.Count - 1; i >= 0; i--)
            {
                var r = _cougarReturns[i];
                r.SecondsLeft -= dt;
                if (!r.Warned && r.SecondsLeft <= 8f)
                {
                    r.Warned = true;
                    Announce("Пума возвращается. Приготовьтесь стрелять!", 4f);
                }
                if (r.SecondsLeft > 0f || AttacksHeld) continue;
                _cougarReturns.RemoveAt(i);
                float rear = GetPlayerCameraForwardAngleRad(out _, out _) + (UnityEngine.Random.value < 0.5f ? 1.1f : -1.1f);
                int before = LivingWavePredators.Count;
                SpawnSinglePredatorDirect(r.Kind, rear);
                if (LivingWavePredators.Count == before)
                {
                    RemoveOneFromAuthoritativeRemaining(r.Kind);
                    continue;
                }
                var back = LivingWavePredators[LivingWavePredators.Count - 1];
                back.Grabs = r.Grabs;
                back.HpFraction = r.HpFraction;
                back.Ai.m_CurrentHP = back.Ai.m_MaxHP * r.HpFraction;
            }
        }

        /// <summary>Крупные звери выходят по одному: второй ждёт, пока с первым не покончено.</summary>
        private static bool BigBeastOnField()
        {
            if (_cougarReturns.Count > 0) return true;
            foreach (var p in LivingWavePredators)
                if (HordeRules.IsBigBeast(p.Kind) && !p.IsDeadOrDestroyed()) return true;
            return false;
        }

        /// <summary>Пока действует передышка, зверь рядом отходит, а не стоит над игроком.</summary>
        private static void KeepAwayDuringGrace(TrackedWavePredator entry, Vector3 playerPos, float dist)
        {
            if (dist > 30f || Time.time < entry.NextRetreatTime || IsHoldingPlayer(entry.Ai)) return;
            entry.NextRetreatTime = Time.time + 4f;
            entry.Ai.FleeFrom(playerPos);
        }

        private static void WarnAboutPounce(TrackedWavePredator entry, AiMode mode, float dist)
        {
            if (!IsCougar(entry.Kind) || mode != AiMode.Attack || dist < 8f || dist > 70f || Time.time < entry.NextPounceWarnTime) return;
            entry.NextPounceWarnTime = Time.time + 15f;
            Announce($"ПУМА БРОСАЕТСЯ: {DirectionRu(entry.GetPosition())}!", 3f);
            try { GameAudioManager.Play3DSound("play_Cougar_prefabWildlifeCougar_Spawn", entry.Ai.gameObject); } catch { }
        }

        /// <summary>Зверь далеко: его голос не должен звучать над ухом.</summary>
        private static void UpdateVoiceRange(TrackedWavePredator entry, float dist)
        {
            if (entry.VoiceStopped)
            {
                if (dist < HordeRules.VoiceMeters) entry.VoiceStopped = false;
                return;
            }
            if (dist < HordeRules.VoiceMeters + 10f) return;
            entry.VoiceStopped = true;
            entry.Ai.StopLoopingAudio();
            GameAudioManager.StopAllSoundsFromGameObject(entry.Ai.gameObject);
        }

        public static string DirectionRu(Vector3 target)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return string.Empty;
            Vector3 to = Vector3.ProjectOnPlane(target - playerTr.position, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up).normalized;
            return HordeRules.DirectionRu(Vector3.SignedAngle(fwd, to, Vector3.up));
        }
    }
}
