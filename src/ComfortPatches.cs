using HarmonyLib;
using Il2Cpp;
using MelonLoader;

namespace CoastalHordeSurvival
{
    /// <summary>Тяжёлое дыхание: игра повторяет выдох каждые две секунды, пока игрок устал или перегружен. Пар изо рта остаётся.</summary>
    [HarmonyPatch(typeof(Breath), nameof(Breath.PlayBreathEffect))]
    internal static class PatchBreathScope
    {
        internal static bool Inside;
        private static void Prefix() => Inside = true;
        private static void Postfix() => Inside = false;
    }

    [HarmonyPatch(typeof(PlayerVoice), nameof(PlayerVoice.Play), new[] { typeof(Il2CppAK.Wwise.Event), typeof(Il2CppVoice.Priority), typeof(PlayerVoice.Options), typeof(Il2CppSystem.Action) })]
    internal static class PatchBreathSound
    {
        private static bool _logged;

        private static bool Prefix(ref uint __result)
        {
            if (!PatchBreathScope.Inside || WaveDirector.Phase == SurvivalPhase.Inactive) return true;
            if (!_logged) MelonLogger.Msg("[CoastalHorde] Заглушено тяжёлое дыхание.");
            _logged = true;
            __result = 0;
            return false;
        }
    }

    /// <summary>Окно сна открыто во время осады: предупредить, сколько можно спать.</summary>
    [HarmonyPatch(typeof(Panel_Rest), nameof(Panel_Rest.Enable), new[] { typeof(bool), typeof(bool) })]
    internal static class PatchRestPanel
    {
        private static void Postfix(bool enable) => WaveDirector.OnRestPanel(enable);
    }

    [HarmonyPatch(typeof(Panel_Rest), nameof(Panel_Rest.Enable), new[] { typeof(bool) })]
    internal static class PatchRestPanelShort
    {
        private static void Postfix(bool enable) => WaveDirector.OnRestPanel(enable);
    }
}
