using System;
using System.Collections.Generic;
using System.Linq;

namespace CoastalHordeSurvival
{
    /// <summary>Погода на время розжига.</summary>
    public enum EventSky { None, Blizzard, Fog, Gale, Glimmer }

    /// <summary>Своё событие костра: что происходит, пока он разгорается.</summary>
    public sealed class BonfireEvent
    {
        public string TitleRu;
        public string TextRu;
        public EventSky Sky;
        public float Radius = HordeRules.KindleRadius;
        public PredatorKind[] Start = Array.Empty<PredatorKind>();
        public PredatorKind[] Half = Array.Empty<PredatorKind>();
    }

    /// <summary>События костров и погоня на пути к гаражу. Без обращений к игре.</summary>
    public static partial class HordeRules
    {
        private static readonly Dictionary<int, BonfireEvent> _events = new Dictionary<int, BonfireEvent>
        {
            [0] = new BonfireEvent { TitleRu = "Белая мгла", TextRu = "налетает пурга, врагов слышно раньше, чем видно", Sky = EventSky.Blizzard,
                Start = new[] { PredatorKind.Wolf, PredatorKind.StarvingWolf }, Half = new[] { PredatorKind.Timberwolf } },
            [1] = new BonfireEvent { TitleRu = "Ночная смена", TextRu = "мёртвые лесорубы возвращаются на лесопилку",
                Start = new[] { PredatorKind.ArmedFrozenWalker, PredatorKind.ArmedFrozenWalker }, Half = new[] { PredatorKind.ArmedFrozenWalker } },
            [3] = new BonfireEvent { TitleRu = "Пропавшая артель", TextRu = "рыбаки идут на огонь двумя группами",
                Start = new[] { PredatorKind.FrozenWalker, PredatorKind.FrozenWalker }, Half = new[] { PredatorKind.FrozenWalker, PredatorKind.FrozenWalker } },
            [4] = new BonfireEvent { TitleRu = "Большая стая", TextRu = "остров окружает стая лесных волков",
                Start = new[] { PredatorKind.Timberwolf, PredatorKind.Timberwolf, PredatorKind.Timberwolf }, Half = new[] { PredatorKind.Timberwolf, PredatorKind.Timberwolf } },
            [5] = new BonfireEvent { TitleRu = "Хозяин тумана", TextRu = "лёд накрывает туман, и в нём бродит лось", Sky = EventSky.Fog,
                Start = new[] { PredatorKind.StarvingWolf }, Half = new[] { PredatorKind.Moose } },
            [8] = new BonfireEvent { TitleRu = "Ветер с залива", TextRu = "ветер сбивает пламя: держитесь ближе 8 м", Sky = EventSky.Gale, Radius = 8f,
                Start = new[] { PredatorKind.Timberwolf }, Half = new[] { PredatorKind.FrozenWalker } },
            [10] = new BonfireEvent { TitleRu = "Светящийся туман", TextRu = "между домами бродят звери Авроры", Sky = EventSky.Glimmer,
                Start = new[] { PredatorKind.AuroraWolf, PredatorKind.AuroraWolf }, Half = new[] { PredatorKind.AuroraFrozenWalker } },
            [11] = new BonfireEvent { TitleRu = "Рогатый у маяка", TextRu = "сначала мертвецы, а за ними вендиго",
                Start = new[] { PredatorKind.FrozenWalker, PredatorKind.FrozenWalker }, Half = new[] { PredatorKind.WendigoFrozenWalker } }
        };

        /// <summary>У логова и парных костров своё задание, события у них нет.</summary>
        public static BonfireEvent EventFor(int bonfireIndex) => _events.TryGetValue(bonfireIndex, out var e) ? e : null;

        public static float KindleRadiusFor(int bonfireIndex) => EventFor(bonfireIndex)?.Radius ?? KindleRadius;

        /// <summary>Кто приходит: в начале забега слабее, на лёгкой на одного меньше, на тяжёлой на одного больше.</summary>
        public static List<PredatorKind> EventKinds(IEnumerable<PredatorKind> plan, int litFor12, int difficulty, int livingNow)
        {
            var list = plan.ToList();
            if (list.Count == 0) return list;
            if (litFor12 < 3)
                list = list.Take(2).Select(k => IsBigBeast(k) ? PredatorKind.StarvingWolf : IsUndead(k) ? PredatorKind.FrozenWalker : k).ToList();
            if (difficulty <= Easy && list.Count > 1) list.RemoveAt(list.Count - 1);
            else if (difficulty >= Hard) list.Add(IsBigBeast(list[0]) || list[0] == PredatorKind.WendigoFrozenWalker ? PredatorKind.Timberwolf : list[0]);
            int room = Math.Max(0, MaxLivingWithLure - livingNow);
            return list.Take(room).ToList();
        }

        private static bool IsUndead(PredatorKind k) => k == PredatorKind.FrozenWalker || k == PredatorKind.ArmedFrozenWalker
            || k == PredatorKind.WendigoFrozenWalker || k == PredatorKind.AuroraFrozenWalker;

        // ---------- погоня ----------

        public const int ChaseStages = 3;
        public const float ChaseMinRoad = 160f;
        public const float ChasePauseSeconds = 15f;

        /// <summary>Пора ли выпускать следующую погоню. done – сколько уже было, road – сколько метров было до гаража в начале.</summary>
        public static bool ChaseDue(int done, float road, float left)
        {
            if (left < 30f) return false; // у самых дверей не мешаем
            switch (done)
            {
                case 0: return road >= 70f && road - left >= 30f;
                case 1: return road >= ChaseMinRoad && left <= road * 0.6f;
                case 2: return road >= ChaseMinRoad && left <= Math.Max(85f, road * 0.25f);
                default: return false;
            }
        }

        public static List<PredatorKind> ChaseKinds(int stage, int difficulty)
        {
            var list = stage == 0 ? new List<PredatorKind> { PredatorKind.AuroraTimberwolf, PredatorKind.AuroraTimberwolf }
                : stage == 1 ? new List<PredatorKind> { PredatorKind.ArmedFrozenWalker, PredatorKind.AuroraWolf, PredatorKind.ArmedFrozenWalker }
                : new List<PredatorKind> { PredatorKind.WendigoFrozenWalker, PredatorKind.AuroraWolf };
            if (difficulty <= Easy) list.RemoveAt(list.Count - 1);
            else if (difficulty >= Hard) list.Add(PredatorKind.AuroraWolf);
            return list;
        }

        public static string ChaseTextRu(int stage) => stage == 0 ? "Стая взяла след! Можно не биться: бегите к гаражу."
            : stage == 1 ? "Мертвецы идут по пятам. До гаража уже недалеко!"
            : "Впереди заслон: вендиго стережёт дорогу к гаражу!";
    }
}
