using System;
using System.Collections.Generic;
using System.Linq;

namespace CoastalHordeSurvival
{
    /// <summary>Особое условие костра.</summary>
    public enum BonfireTask { None, Den, Pair }

    /// <summary>Сложность, короткий забег, осада дома, круг огня и задания костров. Без обращений к игре.</summary>
    public static partial class HordeRules
    {
        public const float RescueSafeSeconds = 8f;

        // ---------- длина забега ----------

        public const int AllBonfires = 12;
        public const int ShortBonfires = 6;

        /// <summary>Все 12 костров – только на тяжёлой. На лёгкой 6, на обычной 8.</summary>
        public static int BonfiresFor(int difficulty) => difficulty <= Easy ? ShortBonfires : difficulty == Normal ? 8 : AllBonfires;

        /// <summary>Забег короче двенадцати костров идёт по востоку карты: последние номера, финал у гаража.</summary>
        public static bool InRun(int bonfireIndex, int total) => bonfireIndex >= AllBonfires - total;

        /// <summary>Чем короче забег, тем больше весит каждый костёр: к концу враги той же силы, что и в полном.</summary>
        public static int LitForDifficulty(int lit, int total) => lit * AllBonfires / total;

        /// <summary>
        /// Длина забега из сохранения. До версии 2 обычная и лёгкая сложность шли на все 12 костров:
        /// такой забег укорачиваем, если ни один зажжённый костёр не выпадает и остаётся что зажигать.
        /// </summary>
        public static int BonfiresFromSave(int saved, bool shortRun, int difficulty, List<int> lit)
        {
            if (saved >= ShortBonfires && saved <= AllBonfires) return saved;
            if (shortRun) return ShortBonfires;
            int want = BonfiresFor(difficulty);
            return lit.Count < want && lit.All(i => InRun(i, want)) ? want : AllBonfires;
        }

        // ---------- сложность ----------

        public const int Easy = 0, Normal = 1, Hard = 2;

        public static string DifficultyRu(int d) => d <= Easy ? "лёгкая" : d == Normal ? "обычная" : "тяжёлая";

        /// <summary>Урон игроку от зверей и мертвецов.</summary>
        public static float DamageScale(int d) => d <= Easy ? 0.7f : d == Normal ? 1f : 1.3f;

        /// <summary>На лёгкой врагов на четверть меньше, на тяжёлой – на четверть больше. Крупных зверей не прибавляем.</summary>
        public static void ScaleEnemies(List<WaveEnemyGroup> groups, int d)
        {
            int total = groups.Sum(g => g.Count);
            if (d == Normal || total == 0) return;
            int n = (int)Math.Ceiling(total * 0.25);
            for (int i = 0; i < n; i++)
            {
                if (d <= Easy)
                {
                    if (groups.Sum(g => g.Count) <= 1) break;
                    groups.OrderByDescending(g => g.Count).First().Count--;
                }
                else
                {
                    var small = groups.Where(g => !IsBigBeast(g.Kind) && g.Count > 0).OrderBy(g => g.Count).FirstOrDefault();
                    if (small == null) break;
                    small.Count++;
                }
            }
            groups.RemoveAll(g => g.Count <= 0);
        }

        // ---------- осада дома ----------

        public const float ShelterWarnSeconds = 45f;
        public const float ShelterLastWarnSeconds = 15f;
        public const int ShelterMaxStrikes = 2;
        public const int ShelterReinforcements = 2;

        /// <summary>Сколько можно просидеть в укрытии за одну волну.</summary>
        public static float ShelterSeconds(int d) => d <= Easy ? 180f : d == Normal ? 120f : 75f;

        /// <summary>Сон и ожидание идут быстро, поэтому час игрового времени стоит не меньше минуты.</summary>
        public static float ShelterSpent(float realSeconds, float gameHours) => Math.Max(realSeconds, Math.Max(0f, gameHours) * 60f);

        /// <summary>Сколько часов можно проспать, чтобы запас укрытия не кончился.</summary>
        public static int SafeSleepHours(float shelterLeft) => Math.Max(0, (int)Math.Ceiling(shelterLeft / 60f) - 1);

        /// <summary>Только что зажжённый костёр не гаснет, когда возвращает игрока к жизни.</summary>
        public const float FreshFireSeconds = 60f;

        // ---------- места костров ----------

        /// <summary>До версии 2 костры 1–4 стояли внутри скал. В старых сохранениях их место берётся заново.</summary>
        public const int LayoutVersion = 2;
        public static readonly int[] MovedBonfires = { 0, 1, 2, 3 };

        // ---------- круг огня ----------

        public const float RingRadius = 14f;
        public const float RingWolfDistance = 22f;
        public const float RingSeconds = 45f;
        public const float RingUndeadSpeed = 0.75f;
        public const float RingUndeadDamageTaken = 1.35f;
        public const float RingUndeadDamageDealt = 0.7f;

        /// <summary>Огня боятся только волки. Медведь, лось и пума идут сквозь него.</summary>
        public static bool FearsFire(PredatorKind k) => k == PredatorKind.Wolf || k == PredatorKind.StarvingWolf || k == PredatorKind.AuroraWolf
            || k == PredatorKind.Timberwolf || k == PredatorKind.AuroraTimberwolf;

        // ---------- задания костров ----------

        /// <summary>Подсказка у закрытого костра видна только рядом с ним.</summary>
        public const float ExplainMeters = 12f;
        public const float DenRadius = 40f;
        public const int DenGuards = 4;
        public const float PairSeconds = 180f;

        public static BonfireTask TaskFor(int bonfireIndex)
        {
            switch (bonfireIndex)
            {
                case 2: case 9: return BonfireTask.Den;
                case 6: case 7: return BonfireTask.Pair;
                default: return BonfireTask.None;
            }
        }

        public static int PairOf(int bonfireIndex) => bonfireIndex == 6 ? 7 : bonfireIndex == 7 ? 6 : -1;

        public static string TaskNameRu(BonfireTask t)
        {
            switch (t)
            {
                case BonfireTask.Den: return "рядом логово: сначала перебить стражу";
                case BonfireTask.Pair: return "два огня: 7 и 8 подряд, на второй 3 минуты";
                default: return string.Empty;
            }
        }

        public static string ClockRu(float seconds)
        {
            int s = Math.Max(0, (int)Math.Ceiling(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
