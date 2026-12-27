using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AI;

namespace CoastalHordeSurvival
{
    public class ActiveCacheMarker
    {
        public int CacheKey;
        public string NameRu;
        public Vector3 Position;
        public GameObject MarkerRoot;
        public GameObject BeaconFxGroup;
        public FlareItem SignalFlare;
        public GameObject SignalFlareObj;
        public Light SignalBeaconLight;
        public Renderer SignalTipCoreRenderer;
        public Campfire SurvivorCampfire;
        public Fire SurvivorFire;
        public bool Claimed;
        public bool IsSupplyDrop;
        public bool BeaconCurrentlyVisible;
    }

    public static class LootCacheManager
    {
        // Only activate burning flares & campfire FX within local 115-175m radius (saves FPS and keeps distant horizon natural)
        public const float MaxBeaconVisibleClearMeters = 175f;
        public const float MaxBeaconVisibleFogMeters = 115f;

        public static readonly List<ActiveCacheMarker> ActiveCaches = new List<ActiveCacheMarker>();
        private static readonly HashSet<string> _lootedInteriorScenes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<int> _claimedStaticCacheKeys = new HashSet<int>();
        private static readonly Dictionary<int, Vector3> _lockedGroundPositions = new Dictionary<int, Vector3>();

        private static readonly HashSet<int> _scoutedCacheKeys = new HashSet<int>();
        private static bool _outdoorGearSpawnedForSession = false;
        private static bool _outdoorBeaconsBuiltForCurrentSceneLoad = false;
        private static bool _starterWarmClothingClaimed = false;

        // Clean, non-serializing templates (kept inactive under DontDestroyOnLoad so BreakDown/GearManager never serialize duplicates!)
        private static GameObject _cleanCrateTemplate;
        private static GameObject _redFlarePrefab;
        private static GameObject _blueFlarePrefab;
        private static GameObject _campfirePrefab;
        private static Material _stakeWoodMat;
        private static Material _redFlareCoreMat;
        private static Material _blueFlareCoreMat;

        public static void ResetAllSessionState()
        {
            ClearOutdoorBeaconVisuals();
            _lootedInteriorScenes.Clear();
            _claimedStaticCacheKeys.Clear();
            _scoutedCacheKeys.Clear();
            _lockedGroundPositions.Clear();
            _outdoorGearSpawnedForSession = false;
            _outdoorBeaconsBuiltForCurrentSceneLoad = false;
            _starterWarmClothingClaimed = false;
        }

        public static void OnSceneTransition(string sceneName)
        {
            ActiveCaches.Clear();
            _outdoorBeaconsBuiltForCurrentSceneLoad = false;
        }

        private static void AppendStarterWarmExpeditionKit(List<LootEntrySpec> targetList)
        {
            targetList.Add(new LootEntrySpec("GEAR_MilitaryParka", 1, "GEAR_HeavyParka"));
            targetList.Add(new LootEntrySpec("GEAR_CowichanSweater", 1, "GEAR_HeavyWoolSweater"));
            targetList.Add(new LootEntrySpec("GEAR_InsulatedPants", 1, "GEAR_CombatPants"));
            targetList.Add(new LootEntrySpec("GEAR_InsulatedBoots", 1, "GEAR_MuklukBoots"));
            targetList.Add(new LootEntrySpec("GEAR_Gauntlets", 1, "GEAR_Mittens"));
            targetList.Add(new LootEntrySpec("GEAR_Balaclava", 1, "GEAR_Toque"));
            targetList.Add(new LootEntrySpec("GEAR_ClimbingSocks", 1, "GEAR_WoolSocks"));
            targetList.Add(new LootEntrySpec("GEAR_MooseHideBag", 1)); // +5 kg carry capacity right away!
        }

        private static void AppendFieldTraumaMedkit(List<LootEntrySpec> targetList, int variantSeed)
        {
            // Core wound treatment + drinking water after struggles: Antiseptic, Lichen Dressings, Bandages, Painkillers & Water!
            targetList.Add(new LootEntrySpec("GEAR_BottleHydrogenPeroxide", 1));
            targetList.Add(new LootEntrySpec("GEAR_OldMansBeardDressing", 3));
            targetList.Add(new LootEntrySpec("GEAR_HeavyBandage", 3));
            targetList.Add(new LootEntrySpec("GEAR_BottlePainKillers", 2));
            targetList.Add(new LootEntrySpec("GEAR_Water500ml", 1));

            switch (Mathf.Abs(variantSeed) % 3)
            {
                case 0:
                    targetList.Add(new LootEntrySpec("GEAR_BottleAntibiotics", 1));
                    targetList.Add(new LootEntrySpec("GEAR_BirchbarkTea", 2));
                    break;
                case 1:
                    targetList.Add(new LootEntrySpec("GEAR_RoseHipTea", 2));
                    targetList.Add(new LootEntrySpec("GEAR_BirchbarkTea", 1));
                    targetList.Add(new LootEntrySpec("GEAR_SodaEnergy", 1));
                    break;
                default:
                    targetList.Add(new LootEntrySpec("GEAR_BottleAntibiotics", 1));
                    targetList.Add(new LootEntrySpec("GEAR_ReishiTea", 2));
                    targetList.Add(new LootEntrySpec("GEAR_EmergencyStim", 1));
                    break;
            }
        }

        public static void EnsureCoastalRegionCachesSpawned()
        {
            if (_outdoorBeaconsBuiltForCurrentSceneLoad) return;
            _outdoorBeaconsBuiltForCurrentSceneLoad = true;

            var pm = GameManager.GetPlayerManagerComponent();
            if (pm == null) return;

            bool spawnActualGear = !_outdoorGearSpawnedForSession;
            _outdoorGearSpawnedForSession = true;

            var blueprints = WaveDefinitions.BuildCoastalHighwayCaches();

            // Clean up any legacy stacked/floating OBJ_BoxCrateA duplicates from previous versions in existing saves!
            CleanupLegacyStackedCrates(blueprints);

            int count = 0;
            for (int idx = 0; idx < blueprints.Count; idx++)
            {
                var bp = blueprints[idx];
                if (!_lockedGroundPositions.TryGetValue(idx, out Vector3 groundPos))
                {
                    groundPos = FindSafeOpenGroundPosition(bp.WorldPos);
                    _lockedGroundPositions[idx] = groundPos;
                }

                bool alreadyClaimed = _claimedStaticCacheKeys.Contains(idx);
                // Keep static weapon caches marked cleanly by Red Signal Flares (no auto-lit campfires on regular caches so the 12 Signal Bonfires stand out unmistakably!)
                SpawnCacheCluster(pm, idx, bp.NameRu, groundPos, bp.Items,
                    spawnGearItems: spawnActualGear,
                    alreadyClaimed: alreadyClaimed,
                    isSupplyDrop: false,
                    includeCampfire: false);
                count++;
            }

            // Guarantee an immediate starter weapon + warm clothing cache 16m ahead if player spawned >75m from all 20 landmarks!
            if (spawnActualGear)
            {
                Transform playerTr = GameManager.GetPlayerTransform();
                if (playerTr != null)
                {
                    Vector3 pPos = playerTr.position;
                    float nearest = float.MaxValue;
                    foreach (var c in ActiveCaches)
                    {
                        float d = Vector3.Distance(pPos, c.Position);
                        if (d < nearest) nearest = d;
                    }

                    if (nearest > 75f)
                    {
                        Vector3 forward = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up).normalized;
                        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
                        Vector3 starterPos = FindSafeOpenGroundPosition(pPos + forward * 16f);
                        _lockedGroundPositions[999] = starterPos;

                        var starterLoot = new List<LootEntrySpec>
                        {
                            new LootEntrySpec("GEAR_Rifle_Vaughns", 1, "GEAR_Rifle"),
                            new LootEntrySpec("GEAR_RifleAmmoBox", 20, "GEAR_RifleAmmoSingle"),
                            new LootEntrySpec("GEAR_Revolver", 1),
                            new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"),
                            new LootEntrySpec("GEAR_FlareA", 2),
                            new LootEntrySpec("GEAR_CoffeeCup", 2)
                        };
                        AppendFieldTraumaMedkit(starterLoot, 0);
                        AppendStarterWarmExpeditionKit(starterLoot);

                        SpawnCacheCluster(pm, 999, "Стартовый лагерь бойца (Костёр + Оружие + Тёплая одежда)", starterPos,
                            starterLoot, spawnGearItems: true, alreadyClaimed: false, isSupplyDrop: false, includeCampfire: true);
                        count++;
                    }
                }
            }
            else if (_lockedGroundPositions.TryGetValue(999, out Vector3 savedStarterPos))
            {
                // Rebuild visual crate + campfire/flare at starter cache on scene return without re-spawning gear
                bool starterClaimed = _claimedStaticCacheKeys.Contains(999);
                SpawnCacheCluster(pm, 999, "Стартовый лагерь бойца", savedStarterPos,
                    new List<LootEntrySpec>(), spawnGearItems: false, alreadyClaimed: starterClaimed, isSupplyDrop: false, includeCampfire: true);
                count++;
            }

            MelonLogger.Msg($"[CoastalHorde] Outdoor caches ready: {count} (spawnedFreshGear={spawnActualGear}, native flares & campfires active).");
        }

        private static void CleanupLegacyStackedCrates(List<WeaponCacheBlueprint> blueprints)
        {
            try
            {
                var bdList = BreakDown.m_BreakDownObjects;
                if (bdList == null || bdList.Count == 0) return;

                int removed = 0;
                for (int i = bdList.Count - 1; i >= 0; i--)
                {
                    var bd = bdList[i];
                    if (bd == null || bd.gameObject == null) continue;

                    string n = bd.gameObject.name ?? string.Empty;
                    if (n.IndexOf("OBJ_BoxCrateA", StringComparison.OrdinalIgnoreCase) < 0)
                        continue;

                    Vector3 pos = bd.transform.position;
                    bool shouldRemove = IsPositionOnOrInsideStructure(pos);

                    if (!shouldRemove)
                    {
                        for (int b = 0; b < blueprints.Count; b++)
                        {
                            Vector3 refPos = blueprints[b].WorldPos;
                            float dx = pos.x - refPos.x;
                            float dz = pos.z - refPos.z;
                            if ((dx * dx + dz * dz) <= 900f) // 30m radius around any mod cache landmark
                            {
                                shouldRemove = true;
                                break;
                            }
                        }
                    }

                    if (shouldRemove)
                    {
                        bdList.RemoveAt(i);
                        try { BreakDown.m_BreakDownItemsToSerialize?.Remove(bd); } catch { }
                        UnityEngine.Object.DestroyImmediate(bd.gameObject);
                        removed++;
                    }
                }

                if (removed > 0)
                    MelonLogger.Msg($"[CoastalHorde] Cleaned up {removed} legacy stacked/floating crate(s).");
            }
            catch { }
        }

        public static void MaybeSpawnIndoorBuildingStash(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName) || WaveDefinitions.IsOutdoorCoastalScene(sceneName)) return;
            if (!WaveDefinitions.IsCoastalHighwayScene(sceneName, runAlreadyActive: true)) return;

            string visitKey = sceneName;
            if (_lootedInteriorScenes.Contains(visitKey)) return;
            _lootedInteriorScenes.Add(visitKey);

            var pm = GameManager.GetPlayerManagerComponent();
            Transform playerTr = GameManager.GetPlayerTransform();
            if (pm == null || playerTr == null) return;

            Vector3 fwd = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 dropCenter = SnapToGroundIgnoringDynamic(playerTr.position + fwd * 1.30f);

            var rng = new System.Random(Environment.TickCount ^ sceneName.GetHashCode());
            var items = new List<LootEntrySpec>();

            if (sceneName.Equals("QuonsetGasStation", StringComparison.OrdinalIgnoreCase))
            {
                items.Add(new LootEntrySpec("GEAR_Rifle_Barbs", 1, "GEAR_Rifle"));
                items.Add(new LootEntrySpec("GEAR_RifleAmmoBox", 25, "GEAR_RifleAmmoSingle"));
                items.Add(new LootEntrySpec("GEAR_RevolverFancy", 1, "GEAR_Revolver"));
                items.Add(new LootEntrySpec("GEAR_RevolverAmmoBox", 24, "GEAR_RevolverAmmoSingle"));
                items.Add(new LootEntrySpec("GEAR_NoiseMaker", 3, "GEAR_FlareA"));
                items.Add(new LootEntrySpec("GEAR_TechnicalBackpack", 1, "GEAR_MooseHideBag"));
                items.Add(new LootEntrySpec("GEAR_CoffeeCup", 2));
                AppendFieldTraumaMedkit(items, 2);
            }
            else
            {
                int roll = rng.Next(4);
                switch (roll)
                {
                    case 0:
                        items.Add(new LootEntrySpec("GEAR_RevolverGreen", 1, "GEAR_Revolver"));
                        items.Add(new LootEntrySpec("GEAR_RevolverAmmoBox", 20, "GEAR_RevolverAmmoSingle"));
                        items.Add(new LootEntrySpec("GEAR_CoffeeCup", 2));
                        break;
                    case 1:
                        items.Add(new LootEntrySpec("GEAR_Rifle_Vaughns", 1, "GEAR_Rifle"));
                        items.Add(new LootEntrySpec("GEAR_RifleAmmoBox", 18, "GEAR_RifleAmmoSingle"));
                        items.Add(new LootEntrySpec("GEAR_CoffeeCup", 1));
                        break;
                    case 2:
                        items.Add(new LootEntrySpec("GEAR_Bow_Manufactured", 1, "GEAR_Bow"));
                        items.Add(new LootEntrySpec("GEAR_ArrowManufactured", 10, "GEAR_Arrow"));
                        items.Add(new LootEntrySpec("GEAR_Revolver", 1));
                        items.Add(new LootEntrySpec("GEAR_RevolverAmmoBox", 18, "GEAR_RevolverAmmoSingle"));
                        items.Add(new LootEntrySpec("GEAR_MRE", 1));
                        break;
                    default:
                        items.Add(new LootEntrySpec("GEAR_FlareGun", 1));
                        items.Add(new LootEntrySpec("GEAR_FlareGunAmmoSingle", 6));
                        items.Add(new LootEntrySpec("GEAR_RevolverStubNosed", 1, "GEAR_Revolver"));
                        items.Add(new LootEntrySpec("GEAR_RevolverAmmoBox", 18, "GEAR_RevolverAmmoSingle"));
                        break;
                }
                AppendFieldTraumaMedkit(items, roll);
            }

            bool addedWarmKit = false;
            if (!_starterWarmClothingClaimed)
            {
                _starterWarmClothingClaimed = true;
                addedWarmKit = true;
                AppendStarterWarmExpeditionKit(items);
            }

            SpawnLootCircle(pm, dropCenter, addedWarmKit ? 0.50f : 0.36f, items);
            try
            {
                string msg = addedWarmKit
                    ? "Стартовый комплект бойца: оружие, патроны и тёплая зимняя экипировка перед вами!"
                    : "В помещении найден оружейный запас выживших!";
                HUDMessage.AddMessage(msg, 4.0f, true, true);
            }
            catch { }
        }

        public static ActiveCacheMarker SpawnEmergencySupplyDropNearPlayer(int completedWave)
        {
            var pm = GameManager.GetPlayerManagerComponent();
            Transform playerTr = GameManager.GetPlayerTransform();
            if (pm == null || playerTr == null) return null;

            Vector3 pPos = playerTr.position;
            Vector3 dropPos = FindSafeOpenGroundPosition(pPos + Vector3.forward * 34f);

            for (int attempt = 0; attempt < 22; attempt++)
            {
                float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float dist = UnityEngine.Random.Range(24f, 44f);
                Vector3 candidate = pPos + new Vector3(Mathf.Cos(ang) * dist, 4f, Mathf.Sin(ang) * dist);
                if (TryValidateOpenGroundPoint(candidate, out Vector3 safeGround) && Vector3.Distance(safeGround, pPos) >= 18f)
                {
                    dropPos = safeGround;
                    break;
                }
            }

            var loot = new List<LootEntrySpec>
            {
                new LootEntrySpec("GEAR_RifleAmmoBox", 18 + completedWave * 3, "GEAR_RifleAmmoSingle"),
                new LootEntrySpec("GEAR_RevolverAmmoBox", 20 + completedWave * 3, "GEAR_RevolverAmmoSingle"),
                new LootEntrySpec("GEAR_FlareGunAmmoSingle", 4 + completedWave / 2),
                new LootEntrySpec("GEAR_ArrowManufactured", 8, "GEAR_Arrow"),
                new LootEntrySpec("GEAR_NoiseMaker", 2, "GEAR_BlueFlare"),
                new LootEntrySpec("GEAR_CoffeeCup", 2)
            };
            AppendFieldTraumaMedkit(loot, completedWave);

            if (completedWave == 1)
                loot.Add(new LootEntrySpec("GEAR_TechnicalBackpack", 1, "GEAR_MooseHideBag"));
            else if (completedWave == 2)
                loot.Add(new LootEntrySpec("GEAR_BallisticVest", 1, "GEAR_FlareGun"));
            else if (completedWave == 4)
                loot.Add(new LootEntrySpec("GEAR_BearSpear", 1, "GEAR_Rifle_Curators"));

            // Late-wave supply drops (Wave 3+) include spare warm outer gear in case Bears/Cougars shredded pants, boots, or headwear!
            if (completedWave >= 3)
            {
                switch (completedWave % 3)
                {
                    case 0:
                        loot.Add(new LootEntrySpec("GEAR_InsulatedBoots", 1, "GEAR_CombatBoots"));
                        loot.Add(new LootEntrySpec("GEAR_Balaclava", 1, "GEAR_Toque"));
                        break;
                    case 1:
                        loot.Add(new LootEntrySpec("GEAR_InsulatedPants", 1, "GEAR_CombatPants"));
                        loot.Add(new LootEntrySpec("GEAR_Gauntlets", 1, "GEAR_Mittens"));
                        break;
                    default:
                        loot.Add(new LootEntrySpec("GEAR_MilitaryParka", 1, "GEAR_HeavyParka"));
                        loot.Add(new LootEntrySpec("GEAR_ClimbingSocks", 1, "GEAR_WoolSocks"));
                        break;
                }
            }

            string label = $"Сброс припасов #{completedWave} (Синий морской фаер)";
            return SpawnCacheCluster(pm, 1000 + completedWave, label, dropPos,
                loot, spawnGearItems: true, alreadyClaimed: false, isSupplyDrop: true, includeCampfire: false);
        }

        private static ActiveCacheMarker SpawnCacheCluster(
            PlayerManager pm,
            int cacheKey,
            string nameRu,
            Vector3 groundPos,
            List<LootEntrySpec> items,
            bool spawnGearItems,
            bool alreadyClaimed,
            bool isSupplyDrop,
            bool includeCampfire)
        {
            var markerRoot = new GameObject("HordeCache_" + cacheKey);
            markerRoot.transform.position = groundPos;

            // 1. Spawn ONE compact non-serializing wooden crate (scaled 0.62x so its footprint is only ~0.32m radius)
            TrySpawnSingleCleanCrate(markerRoot.transform, groundPos);

            // 2. High-Visibility Mounted Burning Flare on a 1.18m angled wooden survivor stake (NEVER buried in snow or dark!)
            var beaconFxGroup = new GameObject("NativeBeaconFX");
            beaconFxGroup.transform.SetParent(markerRoot.transform, false);

            FlareItem signalFlare = null;
            GameObject flareObj = null;
            Light beaconLight = null;
            Renderer tipCoreRenderer = null;
            if (!alreadyClaimed)
            {
                Vector3 stakeBasePos = SnapToGroundIgnoringDynamic(groundPos + new Vector3(0.68f, 0.05f, 0.42f));
                flareObj = TrySpawnNativeBurningSignalFlare(
                    markerRoot.transform,
                    beaconFxGroup.transform,
                    stakeBasePos,
                    useBlueMarineFlare: isSupplyDrop,
                    out signalFlare,
                    out beaconLight,
                    out tipCoreRenderer);
            }

            Campfire campfireComp = null;
            Fire fireComp = null;
            if (includeCampfire)
            {
                Vector3 firePos = SnapToGroundIgnoringDynamic(groundPos + new Vector3(-1.32f, 0.02f, 0.38f));
                TrySpawnNativeSurvivorCampfire(beaconFxGroup.transform, firePos, out campfireComp, out fireComp);
            }

            beaconFxGroup.SetActive(false);

            // 3. Lay ALL gear cleanly on open snow in a wide semicircle IN FRONT of the crate (0.88m-1.26m away — NEVER inside or under the crate!)
            if (spawnGearItems && items != null && items.Count > 0)
            {
                ArrangeCacheLootCleanlyAroundCrate(pm, groundPos, items);
            }

            var marker = new ActiveCacheMarker
            {
                CacheKey = cacheKey,
                NameRu = nameRu,
                Position = groundPos,
                MarkerRoot = markerRoot,
                BeaconFxGroup = beaconFxGroup,
                SignalFlare = signalFlare,
                SignalFlareObj = flareObj,
                SignalBeaconLight = beaconLight,
                SignalTipCoreRenderer = tipCoreRenderer,
                SurvivorCampfire = campfireComp,
                SurvivorFire = fireComp,
                Claimed = alreadyClaimed,
                IsSupplyDrop = isSupplyDrop,
                BeaconCurrentlyVisible = false
            };
            ActiveCaches.Add(marker);
            return marker;
        }

        private static void ArrangeCacheLootCleanlyAroundCrate(PlayerManager pm, Vector3 groundPos, List<LootEntrySpec> items)
        {
            var innerArc = new List<LootEntrySpec>();
            var middleArc = new List<LootEntrySpec>();
            var outerArc = new List<LootEntrySpec>();

            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                bool isBulkyOrClothing = it.GearId.IndexOf("Parka", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Coat", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Sweater", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Pants", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Boots", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Vest", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Backpack", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("MooseHideBag", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Gauntlet", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Balaclava", StringComparison.OrdinalIgnoreCase) >= 0
                    || it.GearId.IndexOf("Socks", StringComparison.OrdinalIgnoreCase) >= 0;

                if (!isBulkyOrClothing && innerArc.Count < 5)
                    innerArc.Add(it);
                else if (middleArc.Count < 6)
                    middleArc.Add(it);
                else
                    outerArc.Add(it);
            }

            void LayArc(List<LootEntrySpec> arcItems, float radius, float halfSpreadRad)
            {
                for (int i = 0; i < arcItems.Count; i++)
                {
                    float t = (arcItems.Count <= 1) ? 0.5f : (i / (float)(arcItems.Count - 1));
                    float ang = Mathf.Lerp(-halfSpreadRad, halfSpreadRad, t) - Mathf.PI * 0.5f;
                    Vector3 gPos = SnapToGroundIgnoringDynamic(groundPos + new Vector3(Mathf.Cos(ang) * radius, 0.08f, Mathf.Sin(ang) * radius));
                    SpawnSingleGearItem(pm, arcItems[i].GearId, arcItems[i].Units, gPos + Vector3.up * 0.04f, arcItems[i].FallbackGearId);
                }
            }

            // Three spacious open-snow arcs (0.90m, 1.25m, 1.60m) in front of the 0.62x crate — zero overlap, 100% easy pickup!
            LayArc(innerArc, 0.90f, 1.15f);
            LayArc(middleArc, 1.25f, 1.28f);
            LayArc(outerArc, 1.60f, 1.35f);
        }

        public static GameObject SpawnDecorativeWindbreakCrate(Transform parent, Vector3 pos, float yawDeg, float scale)
        {
            var inst = TrySpawnSingleCleanCrate(parent, pos);
            if (inst != null)
            {
                inst.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
                inst.transform.localScale = Vector3.one * scale;
            }
            return inst;
        }

        private static GameObject TrySpawnSingleCleanCrate(Transform parent, Vector3 pos)
        {
            try
            {
                if (_cleanCrateTemplate == null)
                {
                    Il2CppSystem.Object key = (Il2CppSystem.String)"Assets/ArtAssets/Env/Objects/OBJ_IndustrialDeco/OBJ_BoxCrateA_Prefab.prefab";
                    var rawPrefab = Addressables.LoadAssetAsync<GameObject>(key).WaitForCompletion();
                    if (rawPrefab != null)
                    {
                        // Create a clean inactive master template with BreakDown completely stripped so BreakDown.Awake NEVER runs on clones!
                        var holder = new GameObject("HordeCleanCrateTemplateHolder");
                        holder.SetActive(false);
                        UnityEngine.Object.DontDestroyOnLoad(holder);

                        _cleanCrateTemplate = UnityEngine.Object.Instantiate(rawPrefab, holder.transform);
                        _cleanCrateTemplate.name = "HordeSupplyCrate";

                        var bds = _cleanCrateTemplate.GetComponentsInChildren<BreakDown>(true);
                        if (bds != null)
                        {
                            for (int i = 0; i < bds.Length; i++)
                            {
                                if (bds[i] == null) continue;
                                try { BreakDown.m_BreakDownObjects?.Remove(bds[i]); } catch { }
                                try { BreakDown.m_BreakDownItemsToSerialize?.Remove(bds[i]); } catch { }
                                UnityEngine.Object.DestroyImmediate(bds[i]);
                            }
                        }

                        var guids = _cleanCrateTemplate.GetComponentsInChildren<ObjectGuid>(true);
                        if (guids != null)
                        {
                            for (int i = 0; i < guids.Length; i++)
                                if (guids[i] != null) UnityEngine.Object.DestroyImmediate(guids[i]);
                        }
                    }
                }

                if (_cleanCrateTemplate != null)
                {
                    var inst = UnityEngine.Object.Instantiate(_cleanCrateTemplate, pos, Quaternion.Euler(0f, 18f, 0f), parent);
                    inst.transform.localScale = Vector3.one * 0.62f;
                    inst.SetActive(true);
                    return inst;
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Crate template warning: {ex.Message}");
            }
            return null;
        }

        private static void EnsureBeaconMaterials()
        {
            if (_stakeWoodMat == null)
            {
                Shader lit = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse") ?? Shader.Find("Unlit/Color");
                if (lit != null)
                    _stakeWoodMat = new Material(lit) { color = new Color(0.27f, 0.20f, 0.14f) };
            }

            Shader unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            if (unlit != null)
            {
                if (_redFlareCoreMat == null)
                    _redFlareCoreMat = new Material(unlit) { color = new Color(1.0f, 0.26f, 0.14f) };
                if (_blueFlareCoreMat == null)
                    _blueFlareCoreMat = new Material(unlit) { color = new Color(0.18f, 0.78f, 1.0f) };
            }
        }

        private static void ForceActivateFlareChildParticlesAndLights(GameObject flareRoot, FlareItem flare)
        {
            if (flareRoot == null) return;

            try
            {
                if (flare != null && flare.m_FlareCapMeshObject != null)
                    flare.m_FlareCapMeshObject.SetActive(false);
            }
            catch { }

            try
            {
                var pSystems = flareRoot.GetComponentsInChildren<ParticleSystem>(true);
                if (pSystems != null)
                {
                    for (int i = 0; i < pSystems.Length; i++)
                    {
                        var ps = pSystems[i];
                        if (ps == null) continue;
                        ps.gameObject.SetActive(true);
                        if (!ps.isPlaying)
                            ps.Play(true);
                    }
                }
            }
            catch { }

            try
            {
                var lights = flareRoot.GetComponentsInChildren<Light>(true);
                if (lights != null)
                {
                    for (int i = 0; i < lights.Length; i++)
                    {
                        if (lights[i] != null)
                        {
                            lights[i].gameObject.SetActive(true);
                            lights[i].enabled = true;
                        }
                    }
                }
            }
            catch { }
        }

        private static GameObject TrySpawnNativeBurningSignalFlare(
            Transform staticStakeParent,
            Transform activeFxParent,
            Vector3 stakeGroundPos,
            bool useBlueMarineFlare,
            out FlareItem flareOut,
            out Light beaconLightOut,
            out Renderer tipCoreOut)
        {
            flareOut = null;
            beaconLightOut = null;
            tipCoreOut = null;
            EnsureBeaconMaterials();

            // 1. Spawn a 1.18m angled wooden marker stake next to the crate so snowbanks & rocks NEVER hide the burning flare!
            var stake = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(stake.GetComponent<Collider>());
            stake.name = "HordeFlareMarkerStake";
            stake.transform.SetParent(staticStakeParent, false);
            stake.transform.position = stakeGroundPos + Vector3.up * 0.58f;
            stake.transform.localRotation = Quaternion.Euler(7f, 20f, -8f);
            stake.transform.localScale = new Vector3(0.055f, 0.60f, 0.055f);
            if (_stakeWoodMat != null)
                stake.GetComponent<Renderer>().sharedMaterial = _stakeWoodMat;

            Vector3 flareMountPos = stakeGroundPos + new Vector3(0.08f, 1.18f, 0.06f);
            Vector3 flareTipPos = flareMountPos + new Vector3(0.04f, 0.14f, 0.02f);

            // 2. Guaranteed high-visibility flickering Magnesium Point Light + glowing flare-tip flame core!
            // (Works 100% reliably in blizzards, dense fog, and dark forests even when GearManager doesn't tick unregistered GearItems!)
            var lightGo = new GameObject(useBlueMarineFlare ? "HordeBlueMarineFlareLight" : "HordeRedRoadFlareLight");
            lightGo.transform.SetParent(activeFxParent, false);
            lightGo.transform.position = flareTipPos + Vector3.up * 0.10f;
            var ptLight = lightGo.AddComponent<Light>();
            ptLight.type = LightType.Point;
            ptLight.shadows = LightShadows.None;
            ptLight.color = useBlueMarineFlare
                ? new Color(0.12f, 0.68f, 1.0f)   // Vivid Marine Cyan-Blue
                : new Color(1.0f, 0.20f, 0.10f);  // Vivid Crimson Road-Flare Red
            ptLight.range = useBlueMarineFlare ? 17.5f : 14.5f;
            ptLight.intensity = useBlueMarineFlare ? 3.2f : 2.7f;
            beaconLightOut = ptLight;

            var tipSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(tipSphere.GetComponent<Collider>());
            tipSphere.name = "HordeBurningFlareTipCore";
            tipSphere.transform.SetParent(activeFxParent, false);
            tipSphere.transform.position = flareTipPos;
            tipSphere.transform.localScale = Vector3.one * 0.085f;
            tipCoreOut = tipSphere.GetComponent<Renderer>();
            if (tipCoreOut != null)
            {
                tipCoreOut.sharedMaterial = useBlueMarineFlare ? _blueFlareCoreMat : _redFlareCoreMat;
            }

            // 3. Instantiate real TLD GEAR_BlueFlare / GEAR_FlareA body onto the top of the stake & force-enable its child smoke/sparks!
            try
            {
                if (useBlueMarineFlare && _blueFlarePrefab == null)
                {
                    _blueFlarePrefab = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"GEAR_BlueFlare").WaitForCompletion();
                }
                else if (!useBlueMarineFlare && _redFlarePrefab == null)
                {
                    _redFlarePrefab = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"GEAR_FlareA").WaitForCompletion();
                }

                GameObject prefab = useBlueMarineFlare ? _blueFlarePrefab : _redFlarePrefab;
                if (prefab == null) return lightGo;

                Quaternion tiltRot = Quaternion.Euler(-68f, 25f, -12f); // Pointing upward/outward on top of the stake!
                GameObject inst = UnityEngine.Object.Instantiate(prefab, flareMountPos, tiltRot, activeFxParent);
                inst.name = useBlueMarineFlare ? "HordeSignalMarineFlare" : "HordeSignalRoadFlare";

                var gi = inst.GetComponent<GearItem>();
                if (gi != null)
                {
                    try { GearManager.Remove(gi); } catch { }
                }

                var rbs = inst.GetComponentsInChildren<Rigidbody>(true);
                if (rbs != null)
                {
                    for (int i = 0; i < rbs.Length; i++)
                    {
                        if (rbs[i] != null)
                        {
                            rbs[i].isKinematic = true;
                            rbs[i].useGravity = false;
                        }
                    }
                }

                var cols = inst.GetComponentsInChildren<Collider>(true);
                if (cols != null)
                {
                    for (int i = 0; i < cols.Length; i++)
                        if (cols[i] != null) cols[i].enabled = false;
                }

                var flare = inst.GetComponent<FlareItem>() ?? inst.GetComponentInChildren<FlareItem>(true);
                if (flare != null)
                {
                    flare.m_BurnLifetimeMinutes = 999999f;
                    try { flare.Ignite(); } catch { }
                    flareOut = flare;
                }

                ForceActivateFlareChildParticlesAndLights(inst, flare);
                return inst;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Native signal flare warning: {ex.Message}");
                return lightGo;
            }
        }

        private static GameObject TrySpawnNativeSurvivorCampfire(Transform parent, Vector3 pos, out Campfire campfireOut, out Fire fireOut)
        {
            campfireOut = null;
            fireOut = null;
            try
            {
                if (_campfirePrefab == null)
                {
                    _campfirePrefab = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"INTERACTIVE_CampFire").WaitForCompletion();
                }
                if (_campfirePrefab == null) return null;

                GameObject inst = UnityEngine.Object.Instantiate(_campfirePrefab, pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), parent);
                inst.name = "HordeSurvivorCampfire";

                var fire = inst.GetComponent<Fire>() ?? inst.GetComponentInChildren<Fire>(true);
                var cf = inst.GetComponent<Campfire>() ?? inst.GetComponentInChildren<Campfire>(true);

                if (fire != null)
                {
                    fire.m_SkipSerialization = true;
                    fire.m_IsPerpetual = true;
                    fire.m_StartLit = true;
                    fire.m_BurnMinutesIfLit = 999999f;
                }

                if (cf != null)
                {
                    try { cf.SetState(CampfireState.Lit); } catch { }
                    // Prevent Campfire list from serializing duplicate campfires into the player's save!
                    try { Campfire.s_ActiveCampfires?.Remove(cf); } catch { }
                }

                if (fire != null)
                {
                    try { fire.TurnOn(null, false); } catch { }
                    try { fire.FireStateSet(FireState.FullBurn); } catch { }
                    try { fire.m_FX?.TriggerStage(FireState.FullBurn, true, true); } catch { }
                }

                campfireOut = cf;
                fireOut = fire;
                return inst;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Native survivor campfire warning: {ex.Message}");
                return null;
            }
        }

        private static void SpawnLootCircle(PlayerManager pm, Vector3 center, float radius, List<LootEntrySpec> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                var spec = items[i];
                float ang = (i / (float)Mathf.Max(1, items.Count)) * Mathf.PI * 2f;
                float ringR = (items.Count <= 1) ? 0f : radius;
                Vector3 pos = center + new Vector3(Mathf.Cos(ang) * ringR, 0.03f, Mathf.Sin(ang) * ringR);
                SpawnSingleGearItem(pm, spec.GearId, spec.Units, pos, spec.FallbackGearId);
            }
        }

        public static GearItem SpawnSingleGearItem(PlayerManager pm, string gearId, int units, Vector3 pos, string fallbackId = null)
        {
            units = HordeRules.ScarceUnits(gearId, units, RunMode.Difficulty);
            GearItem gi = null;
            try
            {
                gi = pm.InstantiateItemAtLocation(gearId, Mathf.Max(1, units), pos, false);
            }
            catch { }

            if (gi == null && !string.IsNullOrEmpty(fallbackId))
            {
                try
                {
                    gi = pm.InstantiateItemAtLocation(fallbackId, Mathf.Max(1, units), pos, false);
                }
                catch { }
            }

            if (gi != null)
            {
                try
                {
                    if (gi.m_StackableItem != null && units > 1)
                        gi.m_StackableItem.m_Units = units;

                    if (gi.m_GunItem != null)
                        gi.m_GunItem.FillClipAtCondition(100);
                }
                catch { }
            }

            return gi;
        }

        private static void SetBeaconGroupVisible(ActiveCacheMarker c, bool visible)
        {
            if (c.BeaconCurrentlyVisible == visible) return;
            c.BeaconCurrentlyVisible = visible;

            if (c.BeaconFxGroup != null)
            {
                c.BeaconFxGroup.SetActive(visible);
            }

            if (visible)
            {
                // Re-ensure signal flare child smoke/sparks & point light are actively burning when entering visibility radius!
                if (!c.Claimed)
                {
                    if (c.SignalFlareObj != null)
                        c.SignalFlareObj.SetActive(true);
                    if (c.SignalBeaconLight != null)
                        c.SignalBeaconLight.enabled = true;
                    if (c.SignalTipCoreRenderer != null)
                        c.SignalTipCoreRenderer.enabled = true;

                    if (c.SignalFlare != null)
                    {
                        try
                        {
                            c.SignalFlare.m_BurnLifetimeMinutes = 999999f;
                            if (!c.SignalFlare.IsBurning())
                                c.SignalFlare.Ignite();
                        }
                        catch { }
                    }
                    ForceActivateFlareChildParticlesAndLights(c.SignalFlareObj, c.SignalFlare);
                }

                if (c.SurvivorFire != null)
                {
                    try
                    {
                        c.SurvivorFire.m_IsPerpetual = true;
                        if (!c.SurvivorFire.IsBurning())
                        {
                            c.SurvivorFire.TurnOn(null, false);
                            c.SurvivorFire.m_FX?.TriggerStage(FireState.FullBurn, true, true);
                        }
                    }
                    catch { }
                }
            }
        }

        public static void UpdateCacheProximityAndPulse(float time)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return;
            Vector3 pPos = playerTr.position;

            bool heavyFog = WaveDirector.IsDenseFogOrBlizzardActive();
            float maxRange = heavyFog ? MaxBeaconVisibleFogMeters : MaxBeaconVisibleClearMeters;

            for (int i = 0; i < ActiveCaches.Count; i++)
            {
                var c = ActiveCaches[i];
                if (c.MarkerRoot == null) continue;

                float dist = Vector3.Distance(pPos, c.Position);

                if (!c.Claimed && dist < 3.8f)
                {
                    c.Claimed = true;
                    if (!c.IsSupplyDrop)
                        _claimedStaticCacheKeys.Add(c.CacheKey);

                    // Guarantee full warm expedition clothing + Moose-Hide Satchel (+5 kg) on the VERY FIRST cache claimed anywhere on the map!
                    bool giftedFirstWarmKit = false;
                    if (!_starterWarmClothingClaimed)
                    {
                        _starterWarmClothingClaimed = true;
                        if (c.CacheKey != 999)
                        {
                            var pm = GameManager.GetPlayerManagerComponent();
                            if (pm != null)
                            {
                                var warmBonus = new List<LootEntrySpec>();
                                AppendStarterWarmExpeditionKit(warmBonus);
                                SpawnLootCircle(pm, SnapToGroundIgnoringDynamic(c.Position + new Vector3(0f, 0.08f, -1.05f)), 0.48f, warmBonus);
                                giftedFirstWarmKit = true;
                            }
                        }
                    }

                    // Extinguish & hide the signal flare + beacon light once claimed so looted crates are immediately distinguishable!
                    if (c.SignalFlare != null)
                    {
                        try { c.SignalFlare.ForceExtinguish(); } catch { }
                    }
                    if (c.SignalFlareObj != null)
                    {
                        c.SignalFlareObj.SetActive(false);
                    }
                    if (c.SignalBeaconLight != null)
                    {
                        c.SignalBeaconLight.enabled = false;
                    }
                    if (c.SignalTipCoreRenderer != null)
                    {
                        c.SignalTipCoreRenderer.enabled = false;
                    }

                    if (giftedFirstWarmKit)
                        WaveDirector.Announce($"Тайник открыт: {c.NameRu} + Стартовая тёплая одежда и Сумка из лосиной шкуры (+5 кг)!", 4.2f);
                    else
                        WaveDirector.Announce($"Тайник открыт: {c.NameRu}!", 2.8f);
                }

                float allowedRange = c.Claimed
                    ? 45f // Claimed campfires only stay warm & visible when you're within 45m
                    : (c.IsSupplyDrop ? maxRange + 25f : maxRange);

                SetBeaconGroupVisible(c, dist <= allowedRange);

                // Live natural magnesium flare flicker while active & unclaimed!
                if (!c.Claimed && c.BeaconCurrentlyVisible)
                {
                    float flicker = Mathf.Sin(time * 19.3f + c.CacheKey) * 0.35f + Mathf.Cos(time * 31.7f + c.CacheKey * 2) * 0.22f;
                    if (c.SignalBeaconLight != null)
                    {
                        float baseInt = c.IsSupplyDrop ? 3.25f : 2.75f;
                        c.SignalBeaconLight.intensity = Mathf.Max(1.8f, baseInt + flicker);
                    }
                    if (c.SignalTipCoreRenderer != null)
                    {
                        float s = 0.082f + Mathf.Abs(flicker) * 0.025f;
                        c.SignalTipCoreRenderer.transform.localScale = Vector3.one * s;
                    }
                }
            }
        }

        // ---------- разведка, карта, сохранение ----------

        /// <summary>Отмечает на карте ближайшие неоткрытые тайники. Возвращает, сколько добавлено.</summary>
        public static int ScoutNearest(Vector3 from, int count)
        {
            var list = new List<KeyValuePair<float, int>>();
            var all = WaveDefinitions.BuildCoastalHighwayCaches();
            for (int i = 0; i < all.Count; i++)
                if (!_claimedStaticCacheKeys.Contains(i) && !_scoutedCacheKeys.Contains(i))
                    list.Add(new KeyValuePair<float, int>(Vector3.Distance(from, CachePosition(i, all[i])), i));
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            int n = Math.Min(count, list.Count);
            for (int i = 0; i < n; i++) _scoutedCacheKeys.Add(list[i].Value);
            return n;
        }

        public static Vector3 StaticCachePosition(int key) => CachePosition(key, WaveDefinitions.BuildCoastalHighwayCaches()[key]);

        private static Vector3 CachePosition(int key, WeaponCacheBlueprint bp)
            => _lockedGroundPositions.TryGetValue(key, out Vector3 p) ? p : bp.WorldPos;

        /// <summary>Тайники, которые игрок видит на карте: разведанные и уже открытые.</summary>
        public static List<(Vector3 pos, bool claimed)> KnownCaches()
        {
            var known = new List<(Vector3, bool)>();
            var all = WaveDefinitions.BuildCoastalHighwayCaches();
            for (int i = 0; i < all.Count; i++)
            {
                bool claimed = _claimedStaticCacheKeys.Contains(i);
                if (claimed || _scoutedCacheKeys.Contains(i)) known.Add((CachePosition(i, all[i]), claimed));
            }
            foreach (var c in ActiveCaches)
                if (c.IsSupplyDrop && !c.Claimed) known.Add((c.Position, false));
            return known;
        }

        public static void Export(RunData d)
        {
            d.CachesClaimed = new List<int>(_claimedStaticCacheKeys);
            d.CachesScouted = new List<int>(_scoutedCacheKeys);
            d.InteriorsLooted = new List<string>(_lootedInteriorScenes);
            d.CacheGearSpawned = _outdoorGearSpawnedForSession;
            d.WarmKitGiven = _starterWarmClothingClaimed;
            foreach (var kv in _lockedGroundPositions) d.CachePositions[kv.Key] = new[] { kv.Value.x, kv.Value.y, kv.Value.z };
        }

        public static void Import(RunData d)
        {
            ResetAllSessionState();
            foreach (int i in d.CachesClaimed) _claimedStaticCacheKeys.Add(i);
            foreach (int i in d.CachesScouted) _scoutedCacheKeys.Add(i);
            foreach (string s in d.InteriorsLooted) _lootedInteriorScenes.Add(s);
            foreach (var kv in d.CachePositions) _lockedGroundPositions[kv.Key] = new Vector3(kv.Value[0], kv.Value[1], kv.Value[2]);
            _outdoorGearSpawnedForSession = d.CacheGearSpawned;
            _starterWarmClothingClaimed = d.WarmKitGiven;
        }

        public static string GetShortNearestSupplyHint(Vector3 playerPos)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            ActiveCacheMarker best = null;
            float bestScore = float.MaxValue;
            float bestActualDist = float.MaxValue;

            foreach (var c in ActiveCaches)
            {
                if (c.Claimed || c.MarkerRoot == null) continue;
                float d = Vector3.Distance(playerPos, c.Position);
                float score = (c.IsSupplyDrop && d <= 95f) ? (d * 0.65f) : d;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestActualDist = d;
                    best = c;
                }
            }
            if (best == null || bestActualDist > MaxBeaconVisibleClearMeters) return string.Empty;

            string dirTag = playerTr != null
                ? $" ({SignalBonfireManager.FormatRelativeDirectionRu(playerTr, playerPos, best.Position)})"
                : string.Empty;

            string flareTag = best.IsSupplyDrop ? "Сброс (синий фаер на вешке)" : "Тайник (красный фаер на вешке)";
            return $"{flareTag}: {bestActualDist:F0}м{dirTag}";
        }

        public static string GetNearestUnclaimedCacheRadarText()
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null || ActiveCaches.Count == 0) return string.Empty;

            Vector3 pPos = playerTr.position;
            ActiveCacheMarker best = null;
            float bestScore = float.MaxValue;

            foreach (var c in ActiveCaches)
            {
                if (c.Claimed || c.MarkerRoot == null) continue;
                float dist = Vector3.Distance(pPos, c.Position);
                // Only prioritize nearby supply drops (<95m); never point 360m backwards to an old uncollected drop!
                float score = (c.IsSupplyDrop && dist <= 95f) ? (dist * 0.65f) : dist;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            if (best == null) return "Все тайники на шоссе открыты!  [Ctrl+F5 — вызвать сброс боеприпасов]";

            float actualDist = Vector3.Distance(pPos, best.Position);
            Vector3 toTarget = Vector3.ProjectOnPlane(best.Position - pPos, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up).normalized;
            float signedAngle = Vector3.SignedAngle(fwd, toTarget, Vector3.up);

            string relDir;
            if (Mathf.Abs(signedAngle) <= 25f) relDir = "ПРЯМО";
            else if (signedAngle > 25f && signedAngle <= 75f) relDir = "ВПЕРЕДИ-СПРАВА";
            else if (signedAngle > 75f && signedAngle <= 125f) relDir = "СПРАВА";
            else if (signedAngle < -25f && signedAngle >= -75f) relDir = "ВПЕРЕДИ-СЛЕВА";
            else if (signedAngle < -75f && signedAngle >= -125f) relDir = "СЛЕВА";
            else relDir = "ПОЗАДИ";

            string flareType = best.IsSupplyDrop ? "синий фаер + костёр" : "сигнальный фаер";
            float rangeCap = WaveDirector.IsDenseFogOrBlizzardActive() ? MaxBeaconVisibleFogMeters : MaxBeaconVisibleClearMeters;
            if (actualDist <= rangeCap)
                return $"Рядом тайник ({flareType}): {best.NameRu} — {actualDist:F0}м ({relDir})";
            else
                return $"Ближайший ориентир с тайником: {best.NameRu} — {actualDist:F0}м ({relDir})";
        }

        public static void ClearOutdoorBeaconVisuals()
        {
            foreach (var c in ActiveCaches)
            {
                if (c.SurvivorCampfire != null)
                {
                    try { Campfire.s_ActiveCampfires?.Remove(c.SurvivorCampfire); } catch { }
                }
                if (c.MarkerRoot != null)
                    UnityEngine.Object.Destroy(c.MarkerRoot);
            }
            ActiveCaches.Clear();
        }

        private static readonly string[] _structureNameKeywords =
        {
            "House", "Cabin", "Roof", "Chimney", "Porch", "Stair", "Step", "Deck", "Railing", "Fence",
            "Quonset", "GasStation", "Garage", "Trailer", "Barn", "Lookout", "Tower", "Shed", "Fishing",
            "Hut", "Pier", "Dock", "Bridge", "Car", "Truck", "Sedan", "Pickup", "Tractor", "Vehicle",
            "Boat", "Ship", "Log", "Lumber", "Plank", "Pallet", "Barrel", "Sign", "Pole", "Power", "Tree"
        };

        /// <summary>
        /// Returns true if a collider belongs to any building, roof, porch, cabin, fishing hut, trailer, bridge, car, or tree.
        /// Natural terrain, snow, road, rock, and bay ice return false!
        /// </summary>
        public static bool IsStructureOrRoofCollider(Collider col)
        {
            if (col == null) return false;
            try
            {
                if (string.Equals(col.GetIl2CppType()?.Name, "TerrainCollider", StringComparison.Ordinal))
                    return false;
            }
            catch { }

            Transform cur = col.transform;
            int depth = 0;
            while (cur != null && depth < 10)
            {
                string n = cur.name;
                if (!string.IsNullOrEmpty(n))
                {
                    // Explicit terrain / ice / road / rock surfaces are valid ground unless parented under a building
                    for (int k = 0; k < _structureNameKeywords.Length; k++)
                    {
                        if (n.IndexOf(_structureNameKeywords[k], StringComparison.OrdinalIgnoreCase) >= 0)
                            return true;
                    }
                }
                cur = cur.parent;
                depth++;
            }
            return false;
        }

        private static bool IsPositionOnOrInsideStructure(Vector3 pos)
        {
            try
            {
                // Check surface directly underneath OR roof directly overhead
                var downHits = Physics.RaycastAll(pos + Vector3.up * 1.2f, Vector3.down, 2.5f);
                if (downHits != null)
                {
                    for (int i = 0; i < downHits.Length; i++)
                    {
                        var c = downHits[i].collider;
                        if (c == null || c.isTrigger || c.GetComponentInParent<BreakDown>() != null) continue;
                        if (IsStructureOrRoofCollider(c)) return true;
                    }
                }
            }
            catch { }
            return false;
        }

        private static bool HasOpenSkyAndYardClearance(Vector3 groundPt)
        {
            try
            {
                // 1. Open-sky check: ZERO roofs, porches, bridges, car roofs, or tree trunks overhead up to 22m!
                var skyHits = Physics.SphereCastAll(groundPt + Vector3.up * 0.55f, 0.75f, Vector3.up, 22f);
                if (skyHits != null)
                {
                    for (int i = 0; i < skyHits.Length; i++)
                    {
                        var col = skyHits[i].collider;
                        if (col == null || col.isTrigger) continue;
                        if (col.GetComponentInParent<GearItem>() != null || col.GetComponentInParent<BaseAi>() != null) continue;
                        if (IsModOwnedTransform(col.transform)) continue;
                        return false; // Anything solid directly overhead disqualifies this spot!
                    }
                }

                // 2. Horizontal yard clearance: keep at least 2.25m away from cabin/house walls, fishing-hut doors, trailers & cars!
                var nearby = Physics.OverlapSphere(groundPt + Vector3.up * 0.90f, 2.25f);
                if (nearby != null)
                {
                    for (int i = 0; i < nearby.Length; i++)
                    {
                        var col = nearby[i];
                        if (col == null || col.isTrigger) continue;
                        if (IsModOwnedTransform(col.transform)) continue;
                        if (IsStructureOrRoofCollider(col))
                            return false;
                    }
                }
            }
            catch { }
            return true;
        }

        /// <summary>
        /// Точка внутри скалы. Луч снизу вверх изнутри модели её не видит, поэтому смотрим сверху вниз:
        /// если до земли встретилось что-то твёрдое, место закрыто.
        /// </summary>
        private static bool IsBuriedInRock(Vector3 ground)
        {
            try
            {
                var hits = Physics.RaycastAll(ground + Vector3.up * 60f, Vector3.down, 59.2f);
                for (int i = 0; hits != null && i < hits.Length; i++)
                {
                    var col = hits[i].collider;
                    if (col == null || col.isTrigger) continue;
                    if (col.GetComponentInParent<GearItem>() != null || col.GetComponentInParent<BaseAi>() != null) continue;
                    if (IsModOwnedTransform(col.transform)) continue;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool TryValidateOpenGroundPoint(Vector3 candidate, out Vector3 safeGround)
        {
            safeGround = candidate;
            if (!NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 18f, NavMesh.AllAreas))
                return false;

            if (!TrySnapToNaturalTerrainOnly(navHit.position, out Vector3 naturalGround))
                return false;

            // Reject if snapped surface is >1.6m away vertically from the walkable NavMesh (prevents roof->ground mismatch!)
            if (Mathf.Abs(naturalGround.y - navHit.position.y) > 1.6f)
                return false;

            if (IsBuriedInRock(naturalGround) || !HasOpenSkyAndYardClearance(naturalGround))
                return false;

            safeGround = naturalGround;
            return true;
        }

        /// <summary>
        /// Guaranteed open-yard / open-ice finder: NEVER places a crate on a house roof, porch, car, or blocking a cabin door!
        /// Searches concentric rings (0m -> 6m -> 11m -> 17m -> 24m -> 32m) until it finds walkable NavMesh on true natural ground
        /// with 100% unobstructed sky overhead and 2.25m horizontal clearance from all walls/structures.
        /// </summary>
        public static Vector3 FindSafeOpenGroundPosition(Vector3 approxPos)
        {
            if (TryValidateOpenGroundPoint(approxPos, out Vector3 directSafe))
                return directSafe;

            float[] ringRadii = { 6f, 11f, 17f, 24f, 32f };
            const int spokes = 12;

            for (int r = 0; r < ringRadii.Length; r++)
            {
                float rad = ringRadii[r];
                for (int s = 0; s < spokes; s++)
                {
                    float ang = (s / (float)spokes) * Mathf.PI * 2f + (r * 0.26f);
                    Vector3 probe = approxPos + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    if (TryValidateOpenGroundPoint(probe, out Vector3 ringSafe))
                        return ringSafe;
                }
            }

            return FindTrueTerrainGround(approxPos);
        }

        public static Vector3 FindTrueTerrainGround(Vector3 approxPos)
        {
            Vector3 basePos = approxPos;
            if (NavMesh.SamplePosition(approxPos, out NavMeshHit navHit, 28f, NavMesh.AllAreas))
            {
                basePos = navHit.position;
            }
            if (TrySnapToNaturalTerrainOnly(basePos, out Vector3 natural))
                return natural;
            return SnapToGroundIgnoringDynamic(basePos);
        }

        public static Vector3 SnapToGround(Vector3 approxPos)
        {
            return SnapToGroundIgnoringDynamic(approxPos);
        }

        private static bool IsModOwnedTransform(Transform t)
        {
            Transform root = t;
            int depth = 0;
            while (root != null && depth < 8)
            {
                string rn = root.name;
                if (!string.IsNullOrEmpty(rn) && (
                    rn.StartsWith("Horde", StringComparison.OrdinalIgnoreCase) ||
                    rn.StartsWith("FrozenWalker", StringComparison.OrdinalIgnoreCase) ||
                    rn.IndexOf("BoxCrate", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    rn.IndexOf("Player", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return true;
                }
                root = root.parent;
                depth++;
            }
            return false;
        }

        private static bool TrySnapToNaturalTerrainOnly(Vector3 approxPos, out Vector3 terrainPoint)
        {
            terrainPoint = approxPos;
            try
            {
                Vector3 origin = approxPos + Vector3.up * 3.5f;
                var hits = Physics.RaycastAll(origin, Vector3.down, 16.0f);
                if (hits != null && hits.Length > 0)
                {
                    float bestY = float.MinValue;
                    bool found = false;

                    for (int i = 0; i < hits.Length; i++)
                    {
                        var h = hits[i];
                        var col = h.collider;
                        if (col == null || col.isTrigger) continue;
                        if (col.GetComponentInParent<GearItem>() != null) continue;
                        if (col.GetComponentInParent<BaseAi>() != null) continue;
                        if (col.GetComponentInParent<BreakDown>() != null) continue;
                        if (IsModOwnedTransform(col.transform)) continue;
                        if (IsStructureOrRoofCollider(col)) continue;

                        if (h.point.y <= approxPos.y + 1.5f && h.point.y > bestY)
                        {
                            bestY = h.point.y;
                            terrainPoint = h.point;
                            found = true;
                        }
                    }
                    return found;
                }
            }
            catch { }
            return false;
        }

        public static Vector3 SnapToGroundIgnoringDynamic(Vector3 approxPos)
        {
            if (TrySnapToNaturalTerrainOnly(approxPos, out Vector3 natural))
                return natural;

            try
            {
                Vector3 origin = approxPos + Vector3.up * 2.6f;
                var hits = Physics.RaycastAll(origin, Vector3.down, 12.0f);
                if (hits != null && hits.Length > 0)
                {
                    float bestY = float.MinValue;
                    Vector3 bestPoint = approxPos;
                    bool found = false;

                    for (int i = 0; i < hits.Length; i++)
                    {
                        var h = hits[i];
                        var col = h.collider;
                        if (col == null || col.isTrigger) continue;

                        if (col.GetComponentInParent<GearItem>() != null) continue;
                        if (col.GetComponentInParent<BaseAi>() != null) continue;
                        if (col.GetComponentInParent<BreakDown>() != null) continue;
                        if (IsModOwnedTransform(col.transform)) continue;

                        if (h.point.y <= approxPos.y + 1.4f && h.point.y > bestY)
                        {
                            bestY = h.point.y;
                            bestPoint = h.point;
                            found = true;
                        }
                    }

                    if (found)
                        return bestPoint;
                }
            }
            catch { }

            return approxPos;
        }
    }
}
