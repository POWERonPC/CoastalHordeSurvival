using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Всё, что нужно, чтобы продолжить забег после загрузки.</summary>
    public class RunData
    {
        public int Version = 1; // 2 пишет SignalBonfireManager.Export
        public float SavedHours;

        public SurvivalPhase Phase;
        public bool ManualPaused;
        public int Wave;
        public float Countdown;
        public int Kills;
        public float ElapsedSeconds;
        public int WaveTotal;
        public WaveBlueprint Blueprint;
        public List<PredatorKind> Remaining = new List<PredatorKind>();
        public List<Wound> Wounds = new List<Wound>();
        public bool Final;
        public int FinalStage;
        public bool Ambush;
        public SurvivalPhase AmbushReturnPhase;
        public float AmbushReturnTimer;
        public bool Ward;
        public int Difficulty = HordeRules.Normal;
        public bool ShortRun; // до версии 2, теперь Bonfires
        public int Bonfires;
        public float ShelterLeft = -1f;
        public int ShelterStrikes;
        public float RingLeft = HordeRules.RingSeconds;
        public int ChaseDone;
        public float ChaseRoad = -1f;
        public List<int> DensCleared = new List<int>();
        public int DenActive = -1;
        public List<int> LitEarly = new List<int>();
        public int PairFirst = -1;
        public float PairLeft;
        public List<int> PairGifted = new List<int>();

        public List<int> Lit = new List<int>();
        public Dictionary<int, float[]> BonfirePositions = new Dictionary<int, float[]>();
        public Dictionary<int, float> Kindling = new Dictionary<int, float>();
        public List<int> KitsOwed = new List<int>();
        public bool BonfireKitsSpawned;

        public List<int> CachesClaimed = new List<int>();
        public List<int> CachesScouted = new List<int>();
        public Dictionary<int, float[]> CachePositions = new Dictionary<int, float[]>();
        public List<string> InteriorsLooted = new List<string>();
        public bool CacheGearSpawned;
        public bool WarmKitGiven;
    }

    /// <summary>
    /// Забег хранится рядом с сохранением игры и пишется только вместе с ним,
    /// поэтому загрузка старого сохранения откатывает и костры.
    /// </summary>
    public static class RunStore
    {
        public static readonly JsonSerializerOptions Json = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
        private static bool _reloadPending;
        private static RunData _pending;
        private static float _nextPoll;
        private static int _polls;
        public static bool ReloadPending => _reloadPending;
        public static float LastWriteTime = -1f;

        private static string FileFor(string save)
        {
            string safe = string.Concat(save.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
            return Path.Combine(MelonEnvironment.UserDataDirectory, "CoastalHorde", "saves", safe + ".json");
        }

        private static string CurrentSave()
        {
            try { return SaveGameSystem.GetCurrentSaveName() ?? ""; } catch { return ""; }
        }

        private static float HoursNow()
        {
            try { return GameManager.GetTimeOfDayComponent().GetHoursPlayedNotPaused(); } catch { return 0f; }
        }

        /// <summary>Игра начинает загружать сохранение: текущий забег больше не действует.</summary>
        public static void OnGameLoadRequested()
        {
            _reloadPending = true;
            _pending = null;
            _nextPoll = 0f;
            _polls = 0;
            WaveDirector.DropRunSilently();
        }

        public static void WriteFor(string save)
        {
            if (string.IsNullOrEmpty(save)) return;
            try
            {
                // забег ещё ждёт возвращения на побережье: переписываем его с новыми часами, иначе он устареет
                RunData data = _pending ?? WaveDirector.CaptureRun();
                if (data == null) return;
                data.SavedHours = HoursNow();
                string file = FileFor(save);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                string tmp = file + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(data, Json));
                File.Move(tmp, file, true);
                LastWriteTime = Time.time;
                MelonLogger.Msg($"[CoastalHorde] Забег записан вместе с сохранением '{save}': костры {data.Lit.Count}/{data.Bonfires}, волна {data.Wave}.");
            }
            catch (Exception ex) { MelonLogger.Error($"[CoastalHorde] Забег не записан: {ex.Message}"); }
        }

        public static bool HasPending => _pending != null;

        /// <summary>
        /// После загрузки ждёт, пока игра вернёт свои часы, и сверяет с ними файл забега.
        /// Вызывается каждый кадр в любом регионе; сам забег применяется позже, на побережье.
        /// </summary>
        public static void PollAfterLoad(string scene)
        {
            if (!_reloadPending || Time.time < _nextPoll) return;
            if (string.IsNullOrEmpty(scene) || scene.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase)
                || scene.Equals("Boot", StringComparison.OrdinalIgnoreCase) || GameManager.GetPlayerTransform() == null) return;
            _nextPoll = Time.time + 0.5f;
            _polls++;

            string save = CurrentSave();
            string file = save.Length == 0 ? null : FileFor(save);
            if (file == null || !File.Exists(file))
            {
                if (_polls < 4) return;
                _reloadPending = false;
                MelonLogger.Msg($"[CoastalHorde] Для '{save}' сохранённого забега нет.");
                return;
            }
            try
            {
                var data = JsonSerializer.Deserialize<RunData>(File.ReadAllText(file), Json);
                float now = HoursNow();
                if (data != null && !HordeRules.IsForeignSave(data.SavedHours, now))
                {
                    _pending = data;
                    _reloadPending = false;
                    MelonLogger.Msg($"[CoastalHorde] Файл забега для '{save}' подходит.");
                    return;
                }
                if (_polls < 24) return; // около 12 секунд на восстановление часов
                MelonLogger.Warning($"[CoastalHorde] Файл забега от другой игры ({data?.SavedHours:F1} ч против {now:F1} ч), отложен в .bak.");
            }
            catch (Exception ex) { MelonLogger.Error($"[CoastalHorde] Файл забега не читается ({file}): {ex.Message}"); }
            _reloadPending = false;
            try { File.Copy(file, file + ".bak", true); } catch { }
        }

        /// <summary>Возвращает проверенный забег, если он ждёт.</summary>
        public static void ApplyPending()
        {
            if (_pending == null) return;
            var data = _pending;
            _pending = null;
            WaveDirector.RestoreRun(data);
        }

        public static void ForgetPending() => _pending = null;
    }

    [HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.SaveGame), new[] { typeof(string), typeof(string) })]
    internal static class PatchSave
    {
        private static void Postfix(string name) => RunStore.WriteFor(name);
    }

    /// <summary>Асинхронное сохранение может идти мимо SaveGame; повторная запись безвредна.</summary>
    [HarmonyPatch(typeof(SaveGameSystem), nameof(SaveGameSystem.SaveGlobalData))]
    internal static class PatchSaveGlobal
    {
        private static void Postfix() => RunStore.WriteFor(SaveGameSystem.GetCurrentSaveName());
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.LoadSaveGameSlot), new[] { typeof(string), typeof(int) })]
    internal static class PatchLoad
    {
        private static void Prefix() => RunStore.OnGameLoadRequested();
    }

    /// <summary>
    /// Звери волны не должны попасть в сохранение игры: иначе после загрузки они останутся на карте лишними.
    /// На время записи убираем их из общего списка и сразу возвращаем.
    /// </summary>
    [HarmonyPatch(typeof(BaseAiManager), nameof(BaseAiManager.Serialize))]
    internal static class PatchSerializeAis
    {
        private static void Prefix(out List<BaseAi> __state)
        {
            __state = new List<BaseAi>();
            try
            {
                var all = BaseAiManager.m_BaseAis;
                if (all == null) return;
                foreach (var p in WaveDirector.LivingWavePredators)
                    if (p.Ai != null && all.Remove(p.Ai)) __state.Add(p.Ai);
            }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Звери волны не исключены из сохранения: {ex.Message}"); }
        }

        private static void Finalizer(List<BaseAi> __state)
        {
            if (__state == null) return;
            foreach (var ai in __state)
                try { BaseAiManager.m_BaseAis.Add(ai); } catch { }
        }
    }

    /// <summary>Пока горит хотя бы один костёр, смертельный урон оставляет 1 ОЗ, а огонь возвращает игрока.</summary>
    [HarmonyPatch(typeof(Condition), nameof(Condition.AddHealth), new[] { typeof(float), typeof(DamageSource), typeof(bool) })]
    internal static class PatchLethalDamage
    {
        private static void Postfix(Condition __instance)
        {
            if (__instance.m_CurrentHP > 0.5f || !WaveDirector.CanFireSave()) return;
            __instance.m_CurrentHP = 1f;
            WaveDirector.RequestFireRescue();
        }
    }

    /// <summary>Перенос к костру не должен засчитываться как падение.</summary>
    [HarmonyPatch(typeof(FallDamage), nameof(FallDamage.ApplyFallDamage))]
    internal static class PatchFallAfterRescue
    {
        private static bool Prefix() => !WaveDirector.JustRescued;
    }

    [HarmonyPatch(typeof(Condition), nameof(Condition.PlayerDeath))]
    internal static class PatchPlayerDeath
    {
        private static bool Prefix(Condition __instance)
        {
            if (!WaveDirector.CanFireSave()) return true;
            __instance.m_CurrentHP = 1f;
            WaveDirector.RequestFireRescue();
            return false;
        }
    }
}
