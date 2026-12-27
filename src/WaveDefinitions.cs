using System;
using System.Collections.Generic;
using Il2Cpp;
using UnityEngine;

namespace CoastalHordeSurvival
{
    public enum PredatorKind
    {
        Wolf,
        StarvingWolf,
        Timberwolf,
        Moose,
        Bear,
        ChallengeBear,
        Cougar,
        AuroraWolf,
        AuroraTimberwolf,
        AuroraBear,
        AuroraCougar,
        FrozenWalker,
        ArmedFrozenWalker,
        WendigoFrozenWalker,
        AuroraFrozenWalker
    }

    public class LootEntrySpec
    {
        public string GearId;
        public string FallbackGearId;
        public int Units;

        public LootEntrySpec(string gearId, int units = 1, string fallback = null)
        {
            GearId = gearId;
            Units = units;
            FallbackGearId = fallback;
        }
    }

    public class WeaponCacheBlueprint
    {
        public string NameRu;
        public Vector3 WorldPos;
        public Color BeaconColor;
        public List<LootEntrySpec> Items = new List<LootEntrySpec>();
    }

    public class WaveEnemyGroup
    {
        public PredatorKind Kind;
        public int Count;

        public WaveEnemyGroup(PredatorKind kind, int count)
        {
            Kind = kind;
            Count = count;
        }
    }

    public class WaveBlueprint
    {
        public int WaveNumber;
        public string TitleRu;
        public string SubtitleRu;
        public WeatherStage Weather;
        public WindStrength Wind;
        public string WeatherNameRu;
        public bool ForceNightAurora;
        public List<WaveEnemyGroup> Enemies = new List<WaveEnemyGroup>();
    }

    public static class WaveDefinitions
    {
        public static bool IsUndeadWalkerKind(PredatorKind kind)
        {
            return kind == PredatorKind.FrozenWalker
                || kind == PredatorKind.ArmedFrozenWalker
                || kind == PredatorKind.WendigoFrozenWalker
                || kind == PredatorKind.AuroraFrozenWalker;
        }

        public static bool IsAdditiveSubScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return true;
            if (sceneName.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase)) return false;
            return sceneName.IndexOf('_') >= 0;
        }

        public static bool IsCoastalHighwayScene(string sceneName, bool runAlreadyActive = false)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            if (sceneName.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase) ||
                sceneName.Equals("Boot", StringComparison.OrdinalIgnoreCase) ||
                sceneName.Equals("Empty", StringComparison.OrdinalIgnoreCase))
                return false;

            if (sceneName.StartsWith("CoastalRegion", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("QuonsetGasStation", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("CoastalHouse", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("LakeCabin", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("WoodCabin", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("FishingCabin", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("Trailer", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("CampTrailer", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("Lookout", StringComparison.OrdinalIgnoreCase)
                || sceneName.StartsWith("Barn", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (runAlreadyActive && !IsOtherMajorOutdoorRegion(sceneName))
            {
                return true;
            }

            return false;
        }

        private static bool IsOtherMajorOutdoorRegion(string sceneName)
        {
            return sceneName.EndsWith("Region", StringComparison.OrdinalIgnoreCase)
                && !sceneName.StartsWith("CoastalRegion", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsOutdoorCoastalScene(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;
            return sceneName.StartsWith("CoastalRegion", StringComparison.OrdinalIgnoreCase);
        }

        public static string GetWildlifeAddressableKey(PredatorKind kind, out string fallbackKey, out bool isAuroraVariant)
        {
            fallbackKey = "WILDLIFE_Wolf";
            isAuroraVariant = false;

            switch (kind)
            {
                case PredatorKind.Wolf:
                    return "WILDLIFE_Wolf";

                case PredatorKind.StarvingWolf:
                    return "WILDLIFE_Wolf_Starving";

                case PredatorKind.Timberwolf:
                    return "WILDLIFE_Wolf_grey";

                case PredatorKind.Moose:
                    fallbackKey = "WILDLIFE_Bear";
                    return "WILDLIFE_Moose";

                case PredatorKind.Bear:
                    return "WILDLIFE_Bear";

                case PredatorKind.ChallengeBear:
                    fallbackKey = "WILDLIFE_Bear";
                    return "WILDLIFE_BearHuntedChallenge";

                case PredatorKind.Cougar:
                    fallbackKey = "WILDLIFE_Wolf_grey";
                    return "WILDLIFE_CougarA";

                case PredatorKind.AuroraWolf:
                    isAuroraVariant = true;
                    return "WILDLIFE_Wolf_aurora";

                case PredatorKind.AuroraTimberwolf:
                    isAuroraVariant = true;
                    fallbackKey = "WILDLIFE_Wolf_aurora";
                    return "WILDLIFE_Wolf_grey_aurora";

                case PredatorKind.AuroraBear:
                    isAuroraVariant = true;
                    fallbackKey = "WILDLIFE_Bear";
                    return "WILDLIFE_Bear_aurora";

                case PredatorKind.AuroraCougar:
                    isAuroraVariant = true;
                    fallbackKey = "WILDLIFE_Wolf_grey_aurora";
                    return "WILDLIFE_CougarA_Aurora";

                default:
                    return "WILDLIFE_Wolf";
            }
        }

        public static string GetPredatorNameRu(PredatorKind kind)
        {
            switch (kind)
            {
                case PredatorKind.Wolf: return "Волк";
                case PredatorKind.StarvingWolf: return "Истощённый волк";
                case PredatorKind.Timberwolf: return "Лесной волк";
                case PredatorKind.Moose: return "Лось";
                case PredatorKind.Bear: return "Медведь гризли";
                case PredatorKind.ChallengeBear: return "Легендарный гризли";
                case PredatorKind.Cougar: return "Пума";
                case PredatorKind.AuroraWolf: return "Аврора-волк";
                case PredatorKind.AuroraTimberwolf: return "Аврора-лесной волк";
                case PredatorKind.AuroraBear: return "Аврора-медведь";
                case PredatorKind.AuroraCougar: return "Аврора-пума";
                case PredatorKind.FrozenWalker: return "Замёрзший мертвец";
                case PredatorKind.ArmedFrozenWalker: return "Мясник-лесоруб";
                case PredatorKind.WendigoFrozenWalker: return "Вендиго в оленьем черепе";
                case PredatorKind.AuroraFrozenWalker: return "Исполин Авроры";
                default: return "Хищник";
            }
        }

        public static WaveBlueprint BuildSpecialZombieHordeWave(int waveNum)
        {
            return new WaveBlueprint
            {
                WaveNumber = waveNum,
                TitleRu = $"ВОЛНА {waveNum}: ВОССТАВШИЕ ИЗ МЕРЗЛОТЫ",
                SubtitleRu = "Из тумана идут замёрзшие мертвецы, мясники и рогатый Вендиго! Цельтесь в голову!",
                Weather = WeatherStage.ElectrostaticFog,
                Wind = WindStrength.Windy,
                WeatherNameRu = "Зловещий туман",
                Enemies =
                {
                    new WaveEnemyGroup(PredatorKind.FrozenWalker, 3),
                    new WaveEnemyGroup(PredatorKind.ArmedFrozenWalker, 2),
                    new WaveEnemyGroup(PredatorKind.WendigoFrozenWalker, 1),
                    new WaveEnemyGroup(PredatorKind.AuroraFrozenWalker, 1)
                }
            };
        }

        /// <summary>Финал в три этапа: стая, мертвецы, хозяева залива.</summary>
        public static WaveBlueprint BuildFinalStage(int stage, int waveNum)
        {
            var bp = new WaveBlueprint
            {
                WaveNumber = waveNum,
                Weather = WeatherStage.ClearAurora,
                Wind = WindStrength.Windy,
                WeatherNameRu = "Полярная Аврора (Финал)",
                ForceNightAurora = true
            };
            switch (stage)
            {
                case 1:
                    bp.TitleRu = "ФИНАЛ 1/3: СТАЯ СИЯНИЯ";
                    bp.SubtitleRu = "Все маяки горят, и первыми на свет приходят волки Авроры!";
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.AuroraTimberwolf, 3));
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.AuroraWolf, 2));
                    break;
                case 2:
                    bp.TitleRu = "ФИНАЛ 2/3: МЁРТВЫЕ ИДУТ НА СВЕТ";
                    bp.SubtitleRu = "Лёд отпускает тех, кто не дождался спасения. Цельтесь в голову!";
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.ArmedFrozenWalker, 4));
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.AuroraFrozenWalker, 2));
                    break;
                default:
                    bp.TitleRu = "ФИНАЛ 3/3: ХОЗЯЕВА ЗАЛИВА";
                    bp.SubtitleRu = "Вендиго, пума и два медведя. Выстоите – и дорога к «Куонсету» свободна!";
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.AuroraCougar, 1));
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.WendigoFrozenWalker, 1));
                    bp.Enemies.Add(new WaveEnemyGroup(PredatorKind.AuroraBear, 2));
                    break;
            }
            return bp;
        }

        public static WaveBlueprint GetWave(int waveNumber)
        {
            switch (waveNumber)
            {
                case 1:
                    return new WaveBlueprint
                    {
                        WaveNumber = 1,
                        TitleRu = "ВОЛНА 1: РАЗВЕДЧИКИ СТАИ",
                        SubtitleRu = "Волчья стая взяла ваш след и идёт на сближение! Начинается снегопад.",
                        Weather = WeatherStage.LightSnow,
                        Wind = WindStrength.SlightlyWindy,
                        WeatherNameRu = "Лёгкий снегопад",
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.Wolf, 4),
                            new WaveEnemyGroup(PredatorKind.StarvingWolf, 1)
                        }
                    };

                case 2:
                    return new WaveBlueprint
                    {
                        WaveNumber = 2,
                        TitleRu = "ВОЛНА 2: ГОЛОДНАЯ СТАЯ",
                        SubtitleRu = "Крупная стая волков и истощённые хищники окружают вас!",
                        Weather = WeatherStage.HeavySnow,
                        Wind = WindStrength.Windy,
                        WeatherNameRu = "Густой снегопад",
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.Wolf, 5),
                            new WaveEnemyGroup(PredatorKind.StarvingWolf, 2)
                        }
                    };

                case 3:
                    return new WaveBlueprint
                    {
                        WaveNumber = 3,
                        TitleRu = "ВОЛНА 3: СЕРЫЙ ТЕРРОР",
                        SubtitleRu = "Опустился ледяной туман. Из пелены атакует стая лесных волков!",
                        Weather = WeatherStage.DenseFog,
                        Wind = WindStrength.Windy,
                        WeatherNameRu = "Ледяной туман",
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.Timberwolf, 5)
                        }
                    };

                case 4:
                    return new WaveBlueprint
                    {
                        WaveNumber = 4,
                        TitleRu = "ВОЛНА 4: ВОССТАВШИЕ ИЗ МЕРЗЛОТЫ",
                        SubtitleRu = "Мерцающий туман поднял замёрзших мертвецов и рогатого Вендиго! Цельтесь в голову!",
                        Weather = WeatherStage.ElectrostaticFog,
                        Wind = WindStrength.Windy,
                        WeatherNameRu = "Электростатический туман",
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.FrozenWalker, 3),
                            new WaveEnemyGroup(PredatorKind.ArmedFrozenWalker, 2),
                            new WaveEnemyGroup(PredatorKind.WendigoFrozenWalker, 1)
                        }
                    };

                case 5:
                    return new WaveBlueprint
                    {
                        WaveNumber = 5,
                        TitleRu = "ВОЛНА 5: ЯРОСТЬ СОХАТЫХ И ГРИЗЛИ",
                        SubtitleRu = "Штормовой ветер! На прорыв идут разъярённые лоси, медведь и волки!",
                        Weather = WeatherStage.HeavySnow,
                        Wind = WindStrength.VeryWindy,
                        WeatherNameRu = "Штормовой снегопад",
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.Moose, 2),
                            new WaveEnemyGroup(PredatorKind.Bear, 1),
                            new WaveEnemyGroup(PredatorKind.Wolf, 2)
                        }
                    };

                case 6:
                    return new WaveBlueprint
                    {
                        WaveNumber = 6,
                        TitleRu = "ВОЛНА 6: ПРОКЛЯТАЯ БУРЯ",
                        SubtitleRu = "Снежная буря! Сквозь пургу идут гризли, лесные волки, мясники и Вендиго в оленьем черепе!",
                        Weather = WeatherStage.Blizzard,
                        Wind = WindStrength.Blizzard,
                        WeatherNameRu = "Снежная буря",
                        Enemies =
                        {
                            // пумы здесь нет намеренно: в пурге её не видно до самого броска
                            new WaveEnemyGroup(PredatorKind.Timberwolf, 2),
                            new WaveEnemyGroup(PredatorKind.Bear, 1),
                            new WaveEnemyGroup(PredatorKind.ArmedFrozenWalker, 2),
                            new WaveEnemyGroup(PredatorKind.WendigoFrozenWalker, 1)
                        }
                    };

                case 7:
                    return new WaveBlueprint
                    {
                        WaveNumber = 7,
                        TitleRu = "ВОЛНА 7: НОЧЬ АРМИИ АВРОРЫ",
                        SubtitleRu = "Небо вспыхнуло Авророй! Одержимые мертвецы и светящиеся хищники идут на штурм!",
                        Weather = WeatherStage.ClearAurora,
                        Wind = WindStrength.Windy,
                        WeatherNameRu = "Полярная Аврора",
                        ForceNightAurora = true,
                        Enemies =
                        {
                            new WaveEnemyGroup(PredatorKind.AuroraFrozenWalker, 5),
                            new WaveEnemyGroup(PredatorKind.AuroraBear, 1),
                            new WaveEnemyGroup(PredatorKind.AuroraCougar, 1),
                            new WaveEnemyGroup(PredatorKind.AuroraTimberwolf, 3)
                        }
                    };

                default:
                    int extra = waveNumber - 7;
                    bool auroraWave = (waveNumber % 2 == 1);
                    return new WaveBlueprint
                    {
                        WaveNumber = waveNumber,
                        TitleRu = $"ВОЛНА {waveNumber}: ЛЕДЯНОЙ АПОКАЛИПСИС",
                        SubtitleRu = auroraWave
                            ? "Армия одержимых мертвецов и хищников под Северным сиянием!"
                            : "Ураганный буран! Ходоки с топорами, легендарные медведи, стая и лоси!",
                        Weather = auroraWave ? WeatherStage.ClearAurora : WeatherStage.Blizzard,
                        Wind = auroraWave ? WindStrength.VeryWindy : WindStrength.Blizzard,
                        WeatherNameRu = auroraWave ? "Штормовая Аврора" : "Экстремальный буран",
                        ForceNightAurora = auroraWave,
                        Enemies =
                        {
                            new WaveEnemyGroup(auroraWave ? PredatorKind.AuroraFrozenWalker : PredatorKind.ArmedFrozenWalker, 4 + extra),
                            new WaveEnemyGroup(auroraWave ? PredatorKind.AuroraBear : PredatorKind.ChallengeBear, 1 + extra / 2),
                            new WaveEnemyGroup(auroraWave ? PredatorKind.AuroraCougar : PredatorKind.ArmedFrozenWalker, 1),
                            new WaveEnemyGroup(PredatorKind.Moose, 1 + extra / 3),
                            new WaveEnemyGroup(auroraWave ? PredatorKind.AuroraTimberwolf : PredatorKind.Timberwolf, 3 + extra)
                        }
                    };
            }
        }

        public static List<WeaponCacheBlueprint> BuildCoastalHighwayCaches()
        {
            Color redFlare = new Color(0.95f, 0.16f, 0.08f);
            Color orangeGold = new Color(0.98f, 0.45f, 0.05f);
            Color royalPurple = new Color(0.72f, 0.16f, 0.92f);

            var list = new List<WeaponCacheBlueprint>();

            void AddCache(string name, float x, float y, float z, Color col, params LootEntrySpec[] items)
            {
                var bp = new WeaponCacheBlueprint
                {
                    NameRu = name,
                    WorldPos = new Vector3(x, y, z),
                    BeaconColor = col
                };
                bp.Items.AddRange(items);
                list.Add(bp);
            }

            // 1-6: Coastal Townsite & Quonset Gas Station Hub
            AddCache("АЗС «Куонсет» — Бензоколонки (Винтовка Барб + Парка + Аптечка)", 759.5f, 24.4f, 643.8f, redFlare,
                new LootEntrySpec("GEAR_Rifle_Barbs", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 20, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 15, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_HeavyParka", 1, "GEAR_MilitaryParka"),
                new LootEntrySpec("GEAR_InsulatedBoots", 1, "GEAR_CombatBoots"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BirchbarkTea", 2));

            AddCache("АЗС «Куонсет» — Пикап у двора (Бронежилет + Револьвер + Медицина)", 778.8f, 24.8f, 658.2f, orangeGold,
                new LootEntrySpec("GEAR_BallisticVest", 1, "GEAR_DownVest"),
                new LootEntrySpec("GEAR_RevolverStubNosed", 1, "GEAR_Revolver"),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_CombatPants", 1, "GEAR_WorkPants"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 3),
                new LootEntrySpec("GEAR_BottlePainKillers", 2),
                new LootEntrySpec("GEAR_BottleAntibiotics", 1));

            AddCache("Прибрежный посёлок — Двор у Дома C (Спортивный лук + Свитер + Антисептик)", 711.5f, 24.2f, 584.0f, royalPurple,
                new LootEntrySpec("GEAR_Bow_Manufactured", 1, "GEAR_Bow"),
                new LootEntrySpec("GEAR_ArrowManufactured", 12, "GEAR_Arrow"),
                new LootEntrySpec("GEAR_CowichanSweater", 1, "GEAR_HeavyWoolSweater"),
                new LootEntrySpec("GEAR_InsulatedPants", 1, "GEAR_CombatPants"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 2),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_RoseHipTea", 2));

            AddCache("Прибрежный посёлок — Восточный седан (Револьвер Охотника + Гранаты + Аптечка)", 789.4f, 25.7f, 688.6f, redFlare,
                new LootEntrySpec("GEAR_RevolverFancy", 1, "GEAR_Revolver"),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_NoiseMaker", 3, "GEAR_FlareA"),
                new LootEntrySpec("GEAR_BottlePainKillers", 2),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BirchbarkTea", 1));

            AddCache("Прибрежный посёлок — Северный перекрёсток (Ракетница + Рюкзак +5 кг)", 785.4f, 26.2f, 765.2f, orangeGold,
                new LootEntrySpec("GEAR_FlareGun", 1),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 8),
                new LootEntrySpec("GEAR_TechnicalBackpack", 1, "GEAR_MooseHideBag"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_MRE", 1));

            AddCache("Поляна у восточного коттеджа (Винтовка Хранителя + Унты + Медицина)", 934.0f, 47.5f, 494.5f, royalPurple,
                new LootEntrySpec("GEAR_Rifle_Curators", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_MuklukBoots", 1, "GEAR_InsulatedBoots"),
                new LootEntrySpec("GEAR_MilitaryParka", 1),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_BottleAntibiotics", 1),
                new LootEntrySpec("GEAR_BirchbarkTea", 2));

            // 7-13: Highway Corridor, Roadblocks, Log Sort & Fishing Camp
            AddCache("Полицейский блокпост на шоссе (Бункерная винтовка + Гранаты + Аптечка)", 417.6f, 25.6f, 834.0f, orangeGold,
                new LootEntrySpec("GEAR_Rifle_Trader", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_NoiseMaker", 3, "GEAR_FlareA"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 3),
                new LootEntrySpec("GEAR_BottlePainKillers", 2));

            AddCache("Восточный обвал шоссе (Медвежье копьё + Ракетница + Медицина)", 687.2f, 35.1f, -422.2f, redFlare,
                new LootEntrySpec("GEAR_BearSpear", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_FlareGun", 1),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 6),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_EmergencyStim", 1));

            AddCache("Сортировка брёвен — Площадка у трейлера (Винтовка Вона + Парка + Антисептик)", -31.5f, 25.2f, 862.5f, redFlare,
                new LootEntrySpec("GEAR_Rifle_Vaughns", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_HeavyParka", 1, "GEAR_MilitaryParka"),
                new LootEntrySpec("GEAR_InsulatedPants", 1, "GEAR_CombatPants"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_SodaEnergy", 2));

            AddCache("Сортировка брёвен — Обочина у шоссе (Револьвер Лесника + Аптечка)", -66.5f, 24.8f, 872.0f, orangeGold,
                new LootEntrySpec("GEAR_RevolverGreen", 1, "GEAR_Revolver"),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_Gauntlets", 1),
                new LootEntrySpec("GEAR_Balaclava", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BottlePainKillers", 2),
                new LootEntrySpec("GEAR_RoseHipTea", 2));

            AddCache("Шоссе у Рыбацкого лагеря — Седан (Карабин + Экипировка + Медицина)", -467.0f, 25.1f, 891.0f, redFlare,
                new LootEntrySpec("GEAR_Rifle", 1),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_MilitaryParka", 1),
                new LootEntrySpec("GEAR_InsulatedBoots", 1),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BirchbarkTea", 2));

            AddCache("Рыбацкий причал (Лук Древодела + Ракетница + Антисептик)", -614.0f, 27.6f, 510.5f, royalPurple,
                new LootEntrySpec("GEAR_Bow_Woodwrights", 1, "GEAR_Bow"),
                new LootEntrySpec("GEAR_ArrowManufactured", 12, "GEAR_Arrow"),
                new LootEntrySpec("GEAR_FlareGun", 1),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 6),
                new LootEntrySpec("GEAR_CowichanSweater", 1),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_BottleAntibiotics", 1),
                new LootEntrySpec("GEAR_MRE", 1));

            AddCache("Западный въезд на шоссе (Снайперский арсенал + Броня + Полевая аптечка)", -940.5f, 35.8f, 329.5f, orangeGold,
                new LootEntrySpec("GEAR_Rifle_Curators", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 30, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_BallisticVest", 1, "GEAR_InsulatedVest"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 3),
                new LootEntrySpec("GEAR_BottlePainKillers", 2),
                new LootEntrySpec("GEAR_EmergencyStim", 1));

            // 14-20: Islands, Frozen Bay Fishing Huts & High Overlooks (all placed cleanly on open ground/ice away from roofs & doors!)
            AddCache("Остров Мизантропа — Поляна у тропы (Винтовка Барб + Парка + Аптечка)", 351.0f, 52.8f, 238.5f, orangeGold,
                new LootEntrySpec("GEAR_Rifle_Barbs", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_CougarClawKnife", 1),
                new LootEntrySpec("GEAR_HeavyParka", 1, "GEAR_MilitaryParka"),
                new LootEntrySpec("GEAR_MuklukBoots", 1, "GEAR_InsulatedBoots"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BirchbarkTea", 2));

            AddCache("Кроличий остров — Береговая поляна (Бушкрафт-лук + Револьвер + Медицина)", -264.0f, 71.5f, 302.0f, royalPurple,
                new LootEntrySpec("GEAR_Bow_Bushcraft", 1, "GEAR_Bow"),
                new LootEntrySpec("GEAR_ArrowManufactured", 12, "GEAR_Arrow"),
                new LootEntrySpec("GEAR_RevolverFancy", 1, "GEAR_Revolver"),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_PremiumWinterCoat", 1, "GEAR_MilitaryParka"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_RoseHipTea", 2));

            AddCache("Рыбацкая хижина на льду — Восток (Револьвер + Гранаты + Антисептик)", 396.5f, 23.1f, 498.0f, redFlare,
                new LootEntrySpec("GEAR_Revolver", 1),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_NoiseMaker", 3, "GEAR_FlareA"),
                new LootEntrySpec("GEAR_MilitaryParka", 1),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 2),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_CoffeeCup", 2));

            AddCache("Рыбацкая хижина на льду — Центр залива (Винтовка + Ракетница + Аптечка)", 86.5f, 23.1f, 315.5f, orangeGold,
                new LootEntrySpec("GEAR_Rifle", 1),
                new LootEntrySpec("GEAR_RifleAmmoBox", 20, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_FlareGun", 1),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 6),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 3),
                new LootEntrySpec("GEAR_BottlePainKillers", 2),
                new LootEntrySpec("GEAR_BirchbarkTea", 2));

            AddCache("Рыбацкая хижина на льду — Запад (Лук + Револьвер + Медицина)", -183.0f, 23.2f, 552.5f, redFlare,
                new LootEntrySpec("GEAR_Bow_Manufactured", 1, "GEAR_Bow"),
                new LootEntrySpec("GEAR_ArrowManufactured", 12, "GEAR_Arrow"),
                new LootEntrySpec("GEAR_Revolver", 1),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 20, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_InsulatedBoots", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BottleAntibiotics", 1),
                new LootEntrySpec("GEAR_ReishiTea", 2));

            AddCache("Верхний трейлер у смотровой (Винтовка Вона + Кошки + Рюкзак +5 кг)", -225.0f, 120.5f, 1138.0f, redFlare,
                new LootEntrySpec("GEAR_Rifle_Vaughns", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_Crampons", 1),
                new LootEntrySpec("GEAR_TechnicalBackpack", 1, "GEAR_MooseHideBag"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_HeavyBandage", 2),
                new LootEntrySpec("GEAR_BottlePainKillers", 2));

            AddCache("Хребет крушения самолёта (Элитный авиасброс + Полная медицина)", 1059.5f, 122.5f, 369.5f, orangeGold,
                new LootEntrySpec("GEAR_Rifle_Trader", 1, "GEAR_Rifle"),
                new LootEntrySpec("GEAR_RifleAmmoBox", 35, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_FlareGun", 1),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 8),
                new LootEntrySpec("GEAR_BearSkinCoat", 1, "GEAR_HeavyParka"),
                new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1),
                new LootEntrySpec("GEAR_OldMansBeardDressing", 3),
                new LootEntrySpec("GEAR_HeavyBandage", 3),
                new LootEntrySpec("GEAR_BirchbarkTea", 2),
                new LootEntrySpec("GEAR_EmergencyStim", 1),
                new LootEntrySpec("GEAR_MRE", 2));

            return list;
        }
    }
}
