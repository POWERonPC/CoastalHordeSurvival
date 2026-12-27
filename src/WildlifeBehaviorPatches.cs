using System;
using HarmonyLib;
using Il2Cpp;
using Il2CppTLD.AI;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>
    /// 1. Silences annoying repetitive pack-howling spam (WolfHowlController) during wave survival so wolves stalk and attack cleanly.
    /// 2. Prevents CougarManager.MaybeAimNearMiss from throwing ArgumentNullException in vp_Bullet.Start or playing phantom Cougar snarls when shooting zombies!
    /// </summary>
    public static class WildlifeBehaviorPatches
    {
        [HarmonyPatch(typeof(WolfHowlController), nameof(WolfHowlController.RequestHowl))]
        public static class SuppressWolfRequestHowlPatch
        {
            public static bool Prefix()
            {
                if (WaveDirector.Phase != SurvivalPhase.Inactive)
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(PackManager), nameof(PackManager.MaybeStartHowl))]
        public static class SuppressTimberwolfPackStartHowlPatch
        {
            public static bool Prefix()
            {
                if (WaveDirector.Phase != SurvivalPhase.Inactive)
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(AiBaseWolf), nameof(AiBaseWolf.EnterHowl))]
        public static class SuppressAiBaseWolfEnterHowlPatch
        {
            public static bool Prefix()
            {
                if (WaveDirector.Phase != SurvivalPhase.Inactive)
                    return false;
                return true;
            }
        }

        [HarmonyPatch(typeof(CougarManager), nameof(CougarManager.MaybeAimNearMiss))]
        public static class SafeCougarNearMissPatch
        {
            public static bool Prefix()
            {
                // Wave-spawned Cougars don't use vanilla DLC01 territory threat dictionaries (which threw ArgumentNullException on key=null
                // inside vp_Bullet.Start and triggered phantom Cougar vocalizations when shooting at zombies!).
                if (WaveDirector.Phase != SurvivalPhase.Inactive)
                    return false;
                return true;
            }
        }

        /// <summary>
        /// У пум волны нет территории, и эта функция падала с ошибкой прямо внутри конца схватки (PlayerStruggle.BreakStruggle):
        /// пума не убегала и застывала, экран не светлел.
        /// </summary>
        [HarmonyPatch(typeof(CougarManager), nameof(CougarManager.MaybeIncreaseThreatLevel))]
        public static class SafeCougarThreatPatch
        {
            public static bool Prefix() => WaveDirector.Phase == SurvivalPhase.Inactive;
        }

        /// <summary>Во время схватки, возврата к огню и передышки после них звери не начинают новую схватку.</summary>
        [HarmonyPatch(typeof(BaseAi), nameof(BaseAi.MaybeApplyAttack))]
        public static class HoldAttackPatch
        {
            public static bool Prefix(BaseAi __instance) => !WaveDirector.AttacksHeld && !WaveDirector.FireStops(__instance);
        }

        [HarmonyPatch(typeof(AiCougar), nameof(AiCougar.DoPassingAttackDamage))]
        public static class HoldCougarSwipePatch
        {
            public static bool Prefix() => !WaveDirector.AttacksHeld;
        }

        /// <summary>Скулёж и далёкие голоса волков (правило – HordeRules.MuteAnimalSound).</summary>
        [HarmonyPatch(typeof(GameAudioManager), nameof(GameAudioManager.Play3DSound), new[] { typeof(string), typeof(GameObject) })]
        public static class AnimalVoicePatch
        {
            private static readonly System.Collections.Generic.HashSet<string> _logged = new System.Collections.Generic.HashSet<string>();

            public static bool Prefix(string soundID, GameObject go, ref uint __result)
            {
                if (WaveDirector.Phase == SurvivalPhase.Inactive || soundID == null || go == null) return true;
                var player = GameManager.GetPlayerTransform();
                if (player == null) return true;
                float meters = Vector3.Distance(player.position, go.transform.position);
                if (!HordeRules.MuteAnimalSound(soundID, meters)) return true;
                if (_logged.Add(soundID)) MelonLoader.MelonLogger.Msg($"[CoastalHorde] Заглушён звук {soundID} ({meters:F0} м).");
                __result = 0;
                return false;
            }
        }
    }
}
