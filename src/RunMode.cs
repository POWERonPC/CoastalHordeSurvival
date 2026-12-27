using Il2Cpp;
using HarmonyLib;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Сложность и длина забега. Выбор хранится в настройках, а у начатого забега – в его сохранении.</summary>
    public static class RunMode
    {
        private static MelonPreferences_Entry<int> _difficulty;
        private static MelonPreferences_Entry<bool> _short;

        public static int Difficulty = HordeRules.Normal;
        public static int Bonfires = HordeRules.BonfiresFor(HordeRules.Normal);

        public static string TitleUpper => $"{Bonfires} КОСТРОВ";
        public static string Summary => $"Сложность: {HordeRules.DifficultyRu(Difficulty)} (Ctrl+F1)   |   Забег: {Bonfires} костров (Shift+F1)";

        public static void Init()
        {
            var c = MelonPreferences.CreateCategory("CoastalHordeSurvival");
            _difficulty = c.CreateEntry("Difficulty", HordeRules.Normal);
            _short = c.CreateEntry("ShortRun", false);
            LoadChoice();
        }

        /// <summary>Новый забег берёт то, что выбрано в настройках.</summary>
        public static void LoadChoice()
        {
            if (_difficulty == null) return;
            Difficulty = Mathf.Clamp(_difficulty.Value, HordeRules.Easy, HordeRules.Hard);
            Bonfires = Chosen;
        }

        private static int Chosen => _short.Value ? HordeRules.ShortBonfires : HordeRules.BonfiresFor(_difficulty.Value);

        private static void ApplyLength()
        {
            if (!WaveDirector.CanChangeLength || Bonfires == Chosen) return;
            Bonfires = Chosen;
            SignalBonfireManager.RebuildForMode();
        }

        public static void NextDifficulty()
        {
            Difficulty = (Difficulty + 1) % 3;
            _difficulty.Value = Difficulty;
            MelonPreferences.Save();
            ApplyLength();
            WaveDirector.Announce(WaveDirector.CanChangeLength
                ? $"Сложность: {HordeRules.DifficultyRu(Difficulty)}, костров: {Bonfires}."
                : $"Сложность: {HordeRules.DifficultyRu(Difficulty)}. Врагов станет иначе со следующей волны, костров в этом забеге по-прежнему {Bonfires}.", 5f);
        }

        public static void ToggleLength()
        {
            // считаем от выбора, а не от текущего забега: иначе второе нажатие посреди забега ничего бы не меняло
            bool want = !_short.Value;
            _short.Value = want;
            MelonPreferences.Save();
            string what = want ? "короткий, 6 костров" : $"{HordeRules.BonfiresFor(_difficulty.Value)} костров, по сложности";
            if (WaveDirector.CanChangeLength)
            {
                ApplyLength();
                WaveDirector.Announce($"Забег: {what}.", 4f);
            }
            else WaveDirector.Announce($"Следующий забег: {what}. Начать его сейчас – Alt+F5.", 4.5f);
        }
    }

    /// <summary>Сложность меняет урон от зверей. Урон мертвецов считается в FrozenZombieManager.</summary>
    [HarmonyPatch(typeof(Condition), nameof(Condition.AddHealth), new[] { typeof(float), typeof(DamageSource), typeof(bool) })]
    internal static class PatchAnimalDamage
    {
        private static void Prefix(ref float hp, DamageSource cause)
        {
            if (hp >= 0f || WaveDirector.Phase == SurvivalPhase.Inactive) return;
            if (cause == DamageSource.Wolf || cause == DamageSource.Bear || cause == DamageSource.Cougar) hp *= HordeRules.DamageScale(RunMode.Difficulty);
        }
    }
}
