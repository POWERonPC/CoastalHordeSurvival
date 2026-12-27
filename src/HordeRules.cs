using System;
using System.Collections.Generic;
using System.Linq;

namespace CoastalHordeSurvival
{
    /// <summary>Чем награждает костёр.</summary>
    public enum BonfireGift { Scout, Arsenal, Ward, Heal }

    /// <summary>Рана врага, которую надо вернуть ему при следующем появлении.</summary>
    public class Wound
    {
        public PredatorKind Kind;
        public float HpFraction = 1f;
        public bool MaskBroken;
        public int Grabs;
    }

    /// <summary>
    /// Правила забега без обращений к игре: их гоняет проект CoastalHordeSurvival.Tests.
    /// </summary>
    public static partial class HordeRules
    {
        public const int MaxTier = 8;
        public const int FinalStages = 3;
        public const float KindleSeconds = 45f;
        public const float KindleRadius = 30f;
        public const float TailSeconds = 45f;
        public const float FinalTailSeconds = 90f;
        public const float TailDistance = 40f;
        public const int MaxLivingWithLure = 8;
        public const int MenuLure = 2;
        public const int FlareLure = 4;

        /// <summary>
        /// Ступень сложности. Растёт с номером волны, но не обгоняет зажжённые костры больше чем на две.
        /// Если игрок застрял, ступени чередуются, чтобы одна и та же волна не шла подряд.
        /// </summary>
        public static int WaveTier(int waveNumber, int litBonfires)
        {
            int wave = Math.Max(1, waveNumber);
            int cap = Math.Min(MaxTier, Math.Max(0, litBonfires) + 2);
            if (wave <= cap) return wave;
            return (wave - cap) % 2 == 0 ? cap : Math.Max(1, cap - 1);
        }

        public static string RenumberTitle(string title, int waveNumber)
        {
            int colon = string.IsNullOrEmpty(title) ? -1 : title.IndexOf(':');
            return colon < 0 ? $"ВОЛНА {waveNumber}" : $"ВОЛНА {waveNumber}{title.Substring(colon)}";
        }

        /// <summary>Оберег: волна теряет треть врагов, начиная с самых многочисленных. Хотя бы один остаётся.</summary>
        public static void WeakenByThird(List<WaveEnemyGroup> groups)
        {
            int total = groups.Sum(g => g.Count);
            int remove = Math.Min(total - 1, (int)Math.Ceiling(total / 3.0));
            for (int i = 0; i < remove; i++)
                groups.OrderByDescending(g => g.Count).First().Count--;
            groups.RemoveAll(g => g.Count <= 0);
        }

        public static BonfireGift GiftFor(int bonfireIndex)
        {
            switch (bonfireIndex)
            {
                case 0: case 4: case 11: return BonfireGift.Scout;
                case 1: case 7: case 9: return BonfireGift.Arsenal;
                case 2: case 5: case 8: return BonfireGift.Ward;
                default: return BonfireGift.Heal;
            }
        }

        public static string GiftNameRu(BonfireGift gift)
        {
            switch (gift)
            {
                case BonfireGift.Scout: return "разведка";
                case BonfireGift.Arsenal: return "патроны";
                case BonfireGift.Ward: return "оберег";
                default: return "лечение";
            }
        }

        /// <summary>Кто приходит на свет. litBefore – сколько костров горело до этого.</summary>
        public static List<PredatorKind> LureKinds(int litBefore, int count)
        {
            PredatorKind[] pool;
            if (litBefore < 3) pool = new[] { PredatorKind.Wolf, PredatorKind.StarvingWolf };
            else if (litBefore < 6) pool = new[] { PredatorKind.Timberwolf, PredatorKind.FrozenWalker };
            else if (litBefore < 9) pool = new[] { PredatorKind.ArmedFrozenWalker, PredatorKind.Timberwolf };
            else pool = new[] { PredatorKind.ArmedFrozenWalker, PredatorKind.AuroraTimberwolf, PredatorKind.WendigoFrozenWalker, PredatorKind.AuroraTimberwolf };
            var list = new List<PredatorKind>();
            for (int i = 0; i < count; i++) list.Add(pool[i % pool.Length]);
            return list;
        }

        /// <summary>Сколько врагов добавить, чтобы вокруг игрока не стало больше предела.</summary>
        public static int LureCount(bool viaFlare, int livingNow, int litBefore, int totalBonfires)
        {
            if (litBefore >= totalBonfires - 1) return 0; // последний костёр сразу начинает финал
            int want = viaFlare ? FlareLure : MenuLure;
            return Math.Max(0, Math.Min(want, MaxLivingWithLure - livingNow));
        }

        /// <summary>Боеприпасов вдвое меньше, на тяжёлой втрое, на лёгкой столько же. Остальное как было.</summary>
        public static int ScarceUnits(string gearId, int units, int difficulty = Normal)
        {
            bool ammo = gearId != null && (gearId.Contains("Ammo") || gearId.Contains("Arrow"));
            return !ammo || difficulty <= Easy ? units : Math.Max(1, difficulty == Normal ? (units + 1) / 2 : (units + 2) / 3);
        }

        /// <summary>Счётчик «хвоста»: растёт, пока осталось 1–2 далёких врага, иначе обнуляется.</summary>
        public static float NextTail(float tail, float dt, bool spawning, int living, int remaining, float nearestMeters)
        {
            bool isTail = !spawning && living > 0 && living <= 2 && remaining <= 2 && nearestMeters > TailDistance;
            return isTail ? tail + dt : 0f;
        }

        /// <summary>Забирает из запаса самую тяжёлую рану этого вида врага.</summary>
        public static Wound TakeWound(List<Wound> pool, PredatorKind kind)
        {
            Wound worst = null;
            foreach (var w in pool)
                if (w.Kind == kind && (worst == null || w.HpFraction < worst.HpFraction)) worst = w;
            if (worst != null) pool.Remove(worst);
            return worst;
        }

        // ---------- туши и застрявшие звери ----------

        public const float CorpseCheckSeconds = 3.5f;

        /// <summary>Таз лежащей туши опускается хотя бы на треть.</summary>
        public static bool CorpseStands(float heightAtDeath, float height) => heightAtDeath > 0.2f && height > heightAtDeath * 0.7f;

        public const float StuckSeconds = 14f;
        public const float StuckMeters = 35f;
        public const float WayEndMeters = 14f;
        public const int MaxDetours = 3;

        /// <summary>Зверь не приближается: стоит на месте или топчется вдоль преграды, пока игрок никуда не ушёл.</summary>
        public static bool IsStuck(float dist, float moved, float gained, float playerMoved)
            => dist >= StuckMeters && gained < 5f && (moved < 4f || playerMoved < 12f);

        /// <summary>Игра отвергает цель ближе 2 м от цели другого зверя.</summary>
        public const float GoalSpacing = 2.4f;
        public const int GoalSpots = 21;

        /// <summary>Запасные точки вокруг игрока: 7 на круге 3,2 м, потом 14 на круге 6,2 м; сначала со стороны зверя.</summary>
        public static (float angle, float radius) GoalSpot(int i)
        {
            bool inner = i < 7;
            int n = inner ? i : i - 7, count = inner ? 7 : 14;
            int side = (n + 1) / 2 * (n % 2 == 0 ? 1 : -1);
            return (side * 2f * (float)Math.PI / count, inner ? 3.2f : 6.2f);
        }

        public const float OrderSeconds = 2.5f;

        /// <summary>За время между приказами зверь почти не сдвинулся: приказ не сработал.</summary>
        public static bool OrderFailed(float moved) => moved < 1.5f;

        // ---------- свет костра ----------

        /// <summary>Днём свой свет костра почти не нужен: снег и так яркий. Фон ночью около 0,02, днём 0,35–0,68.</summary>
        public static float BonfireLightFactor(float ambient)
        {
            float t = Math.Max(0f, Math.Min(1f, (ambient - 0.06f) / (0.35f - 0.06f)));
            return 1f + (0.2f - 1f) * t;
        }

        // ---------- схватки ----------

        public const float WolfGraceSeconds = 12f;
        public const float BigBeastGraceSeconds = 20f;
        public const float UndeadGraceSeconds = 7f;
        public const float StruggleStuckSeconds = 75f;
        public const float BigBeastWaitSeconds = 45f;
        public const float CougarReturnSeconds = 45f;
        public const float CougarReturnAloneSeconds = 25f;
        public const int CougarMaxGrabs = 2;
        public const int BeastMaxGrabs = 2;

        public static bool IsBigBeast(PredatorKind k) => k == PredatorKind.Cougar || k == PredatorKind.AuroraCougar
            || k == PredatorKind.Bear || k == PredatorKind.ChallengeBear || k == PredatorKind.AuroraBear || k == PredatorKind.Moose;

        /// <summary>В схватке игрок бьёт в ответ: пума теряет треть полного здоровья.</summary>
        public static float CougarHpAfterGrab(float hpFraction) => Math.Max(0f, hpFraction - 0.34f);

        public static bool CougarGivesUp(float hpFraction, int grabs) => grabs >= CougarMaxGrabs || hpFraction <= 0.05f;

        /// <summary>Забеги, сохранённые до 1.10, могли остановиться на волне, где пума выходит в пургу: её место занимает лесной волк.</summary>
        public static void ReplaceStormCougars(RunData d)
        {
            if (d.Blueprint == null || !IsBlind(d.Blueprint.Weather.ToString())) return;
            for (int i = 0; i < d.Remaining.Count; i++)
                if (d.Remaining[i] == PredatorKind.Cougar) d.Remaining[i] = PredatorKind.Timberwolf;
            foreach (var g in d.Blueprint.Enemies)
                if (g.Kind == PredatorKind.Cougar) g.Kind = PredatorKind.Timberwolf;
            d.Wounds.RemoveAll(w => w.Kind == PredatorKind.Cougar);
        }

        public static bool IsBlind(string weather) => weather == "Blizzard" || weather == "DenseFog" || weather == "ElectrostaticFog";

        // ---------- ночь ----------

        public const int NightLevels = 3;
        public const int DefaultNightLevel = 1;

        /// <summary>Фоновый свет ночи. В игре ночью 0,02, днём 0,35–0,68.</summary>
        public static float NightAmbient(int level) => level <= 0 ? 0f : level == 1 ? 0.10f : 0.18f;

        /// <summary>Цвет дали: на её фоне видны силуэты. В игре ночью 0,02.</summary>
        public static float NightFog(int level) => level <= 0 ? 0f : level == 1 ? 0.045f : 0.08f;

        public static string NightLevelRu(int level) => level <= 0 ? "как в игре" : level == 1 ? "светлее" : "самая светлая";

        // ---------- звук ----------

        public const float VoiceMeters = 40f;

        /// <summary>
        /// Какие звуки зверей не пускать. Скулёж волка длится до 16 секунд и слышен за полкилометра,
        /// поэтому убран совсем; остальные голоса – только вблизи. Бой, раны и смерть слышны всегда.
        /// </summary>
        public static bool MuteAnimalSound(string sound, float meters)
        {
            if (string.IsNullOrEmpty(sound) || sound.IndexOf("wolf", StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (sound.Contains("Whine")) return true;
            if (sound.Contains("Attack") || sound.Contains("Die") || sound.Contains("Hit") || sound.Contains("Yelp")
                || sound.Contains("Struggle") || sound.Contains("Grapple")) return false;
            return meters > VoiceMeters;
        }

        public static string DirectionRu(float signedAngle)
        {
            float a = Math.Abs(signedAngle);
            if (a <= 25f) return "ПРЯМО";
            if (a > 125f) return "ПОЗАДИ";
            string side = signedAngle > 0f ? "СПРАВА" : "СЛЕВА";
            return a <= 75f ? "ВПЕРЕДИ-" + side : side;
        }

        /// <summary>Файл забега относится к другой игре, если часы сильно расходятся.</summary>
        public static bool IsForeignSave(float savedHours, float hoursNow) => Math.Abs(savedHours - hoursNow) > 0.5f;
    }
}
