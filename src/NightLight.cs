using System;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>
    /// Светлые ночи во время забега. Игра каждый кадр заново смешивает цвета времени суток и тут же их применяет;
    /// мод поднимает их до нижнего предела. Дневные значения намного выше предела, поэтому день не меняется.
    /// </summary>
    public static class NightLight
    {
        private static MelonPreferences_Entry<int> _level;
        private static bool _logged;

        public static int Level => _level == null ? HordeRules.DefaultNightLevel : Mathf.Clamp(_level.Value, 0, HordeRules.NightLevels - 1);

        public static void Init()
        {
            _level = MelonPreferences.CreateCategory("CoastalHordeSurvival").CreateEntry("NightBrightness", HordeRules.DefaultNightLevel);
        }

        public static void NextLevel()
        {
            _level.Value = (Level + 1) % HordeRules.NightLevels;
            MelonPreferences.Save();
            WaveDirector.Announce($"Яркость ночи: {HordeRules.NightLevelRu(Level)}. Сменить – Ctrl+F4.", 3f);
        }

        public static bool Active => Level > 0 && WaveDirector.Phase != SurvivalPhase.Inactive && WaveDirector.IsOutdoors;

        /// <summary>Яркость фона, которую игра поставила сама, до осветления ночи.</summary>
        public static float GameAmbient { get; private set; }

        public static void Remember(TODStateData s)
        {
            if (s != null) GameAmbient = s.m_AmbientLight.maxColorComponent;
        }

        public static void Apply(TODStateData s)
        {
            if (s == null) return;
            if (!_logged && s.m_AmbientLight.r < 0.03f)
            {
                _logged = true;
                MelonLogger.Msg($"[CoastalHorde] Ночь до осветления: фон {s.m_AmbientLight.r:F3}, туман {s.m_FogColor.g:F3}, луна {s.m_MoonLightIntensity:F2}; уровень {Level}.");
            }
            float k = HordeRules.NightAmbient(Level), f = HordeRules.NightFog(Level);
            s.m_AmbientLight = Floor(s.m_AmbientLight, k);
            s.m_FogColor = Floor(s.m_FogColor, f);
            s.m_SkyFogColor = Floor(s.m_SkyFogColor, f);
        }

        /// <summary>Холодный лунный оттенок: синего чуть больше, красного чуть меньше.</summary>
        private static Color Floor(Color c, float v) => new Color(Mathf.Max(c.r, v * 0.78f), Mathf.Max(c.g, v), Mathf.Max(c.b, v * 1.35f), c.a);
    }

    [HarmonyPatch(typeof(ActiveEnvironment), nameof(ActiveEnvironment.Refresh))]
    internal static class PatchNightLight
    {
        private static void Postfix(ActiveEnvironment __instance, bool isIndoors)
        {
            if (isIndoors) return;
            NightLight.Remember(__instance.m_TodState);
            if (NightLight.Active) NightLight.Apply(__instance.m_TodState);
        }
    }
}
