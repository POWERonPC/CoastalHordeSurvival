using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Особые костры: логово со стражей и два огня подряд.</summary>
    public static class BonfireTasks
    {
        private static readonly HashSet<int> _densCleared = new HashSet<int>();
        private static int _denActive = -1;
        private static int _pairFirst = -1;
        private static float _pairLeft;
        private static readonly HashSet<int> _pairGifted = new HashSet<int>();
        private static float _nextExplain;

        public static void Reset()
        {
            _densCleared.Clear();
            _denActive = -1;
            _pairFirst = -1;
            _pairLeft = 0f;
            _pairGifted.Clear();
            _nextExplain = 0f;
        }

        public static void Export(RunData d)
        {
            d.DensCleared = new List<int>(_densCleared);
            d.DenActive = _denActive;
            d.PairFirst = _pairFirst;
            d.PairLeft = _pairLeft;
            d.PairGifted = new List<int>(_pairGifted);
        }

        public static void Import(RunData d)
        {
            Reset();
            foreach (int i in d.DensCleared) _densCleared.Add(i);
            _denActive = d.DenActive;
            _pairFirst = d.PairFirst;
            _pairLeft = d.PairLeft;
            foreach (int i in d.PairGifted) _pairGifted.Add(i);
        }

        /// <summary>Костёр нельзя зажечь, пока не выполнено его условие.</summary>
        public static bool IsLocked(int index) => HordeRules.TaskFor(index) == BonfireTask.Den && !_densCleared.Contains(index);

        public static void ExplainLock(ActiveSignalBonfire b)
        {
            if (Time.time < _nextExplain) return;
            _nextExplain = Time.time + 20f;
            WaveDirector.Announce("Стража логова ещё жива. Огонь уже горит: добейте её, и костёр засчитается сам.", 5f);
        }

        /// <summary>Каждый кадр под открытым небом, пока забег идёт.</summary>
        public static void Update(float dt, Vector3 playerPos)
        {
            if (WaveDirector.IsAnyPauseActive || WaveDirector.GraceSecondsLeft > 0f) return;
            bool quiet = WaveDirector.Phase == SurvivalPhase.ScavengePrep || WaveDirector.Phase == SurvivalPhase.InterWaveBreather;
            bool fight = WaveDirector.Phase == SurvivalPhase.WaveCombat;
            if (!quiet && !fight) return;

            if (_denActive < 0 && !WaveDirector.IsFinalAuroraSiegeActive)
                foreach (var b in SignalBonfireManager.ActiveBonfires)
                {
                    if (b.IsLit || HordeRules.TaskFor(b.Index) != BonfireTask.Den || _densCleared.Contains(b.Index)) continue;
                    if (Vector3.Distance(playerPos, b.Position) > HordeRules.DenRadius) continue;
                    _denActive = b.Index;
                    MelonLogger.Msg($"[CoastalHorde] Логово у костра «{b.NameRu}».");
                    WaveDirector.CallDenGuards();
                    break;
                }

            if (_pairLeft <= 0f || !quiet) return;
            if (SignalBonfireManager.IsKindling(HordeRules.PairOf(_pairFirst))) return;
            _pairLeft -= dt;
            if (_pairLeft > 0f) return;
            int gone = _pairFirst;
            string name = SignalBonfireManager.NameOf(gone);
            SignalBonfireManager.Extinguish(gone); // вызовет OnExtinguished и снимет отсчёт
            WaveDirector.Announce($"Второй огонь не зажжён вовремя: костёр «{name}» погас. Зажгите оба подряд!", 6f);
        }

        public static void OnFightWon()
        {
            if (_denActive < 0) return;
            _densCleared.Add(_denActive);
            string name = SignalBonfireManager.NameOf(_denActive);
            WaveDirector.AnnounceImportant(SignalBonfireManager.IsLitEarly(_denActive)
                ? $"Логово разбито! Костёр «{name}» уже горит и засчитан."
                : $"Логово разбито! Костёр «{name}» можно зажигать.", 5f);
            _denActive = -1;
        }

        /// <summary>Возвращает приписку к сообщению о зажжённом костре.</summary>
        public static string OnLit(int index)
        {
            int other = HordeRules.PairOf(index);
            if (other < 0) return string.Empty;
            if (SignalBonfireManager.IsBonfireLit(other) || !HordeRules.InRun(other, RunMode.Bonfires))
            {
                _pairFirst = -1;
                _pairLeft = 0f;
                return string.Empty;
            }
            _pairFirst = index;
            _pairLeft = HordeRules.PairSeconds;
            return $" ДВА ОГНЯ: зажгите «{SignalBonfireManager.NameOf(other)}» за 3 минуты, иначе этот погаснет!";
        }

        /// <summary>Награду за парный костёр дают один раз, иначе её можно собирать, раз за разом упуская время.</summary>
        public static bool GiftAllowed(int index) => HordeRules.PairOf(index) < 0 || _pairGifted.Add(index);

        public static void OnExtinguished(int index)
        {
            if (index != _pairFirst) return;
            _pairFirst = -1;
            _pairLeft = 0f;
        }

        public static string GetPairText(Transform player)
        {
            if (_pairLeft <= 0f || player == null) return string.Empty;
            int other = HordeRules.PairOf(_pairFirst);
            Vector3 pos = SignalBonfireManager.PositionOf(other);
            return $"ДВА ОГНЯ: зажгите «{SignalBonfireManager.NameOf(other)}» — {Vector3.Distance(player.position, pos):F0}м ({WaveDirector.DirectionRu(pos)}), осталось {HordeRules.ClockRu(_pairLeft)}";
        }

        /// <summary>Подсказка вместо обычной стрелки, если ближайший костёр ждёт условия.</summary>
        public static string GetLockText(ActiveSignalBonfire b, Transform player)
        {
            if (!IsLocked(b.Index)) return string.Empty;
            if (SignalBonfireManager.IsLitEarly(b.Index)) return $"Костёр «{b.NameRu}» горит и засчитается, когда падёт стража логова";
            return $"ЛОГОВО у костра «{b.NameRu}» — {Vector3.Distance(player.position, b.Position):F0}м ({WaveDirector.DirectionRu(b.Position)}): перебейте стражу";
        }

        /// <summary>Строка для карты.</summary>
        public static string MapTextRu(int index)
        {
            var t = HordeRules.TaskFor(index);
            var e = HordeRules.EventFor(index);
            if (e != null) return SignalBonfireManager.IsBonfireLit(index) ? string.Empty : "событие: " + e.TitleRu;
            if (t == BonfireTask.None || (t != BonfireTask.Pair && !IsLocked(index))) return string.Empty;
            return HordeRules.TaskNameRu(t);
        }
    }
}
