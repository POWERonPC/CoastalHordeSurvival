using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace CoastalHordeSurvival
{
    public class SignalBonfireBlueprint
    {
        public int Index;
        public string NameRu;
        public Vector3 ApproxWorldPos;

        public SignalBonfireBlueprint(int index, string nameRu, float x, float y, float z)
        {
            Index = index;
            NameRu = nameRu;
            ApproxWorldPos = new Vector3(x, y, z);
        }
    }

    public class ActiveSignalBonfire
    {
        public int Index;
        public string NameRu;
        public Vector3 Position;
        public GameObject Root;
        public Campfire CampfireComp;
        public Fire FireComp;
        public GameObject UnlitBlueFlareObj;
        public FlareItem UnlitBlueFlare;
        public Light PostBeaconLight;
        public Vector3 PostLightHome;
        public GameObject BeaconVisualGroup;
        public bool IsLit;
        public bool Kindling;
        public float KindleSeconds;
        public bool BeaconVisible;
    }

    /// <summary>
    /// Manages the 12 Signal Bonfires ("12 Сигнальных Костров Спасения") across Coastal Highway.
    /// Supports BOTH classic TLD Fire-Starting UI (100% wind-shielded even in Wave 6 blizzards, with matches/accelerant/wood beside the pit)
    /// AND fast tactical ignition by holding or dropping a burning Road/Marine Flare or Torch within 2.5m of the bonfire!
    /// Once lit, each Signal Bonfire burns perpetually across doorway transitions and grants healing + warmth + tactical rewards.
    /// </summary>
    public static class SignalBonfireManager
    {
        public static int TotalBonfiresRequired => RunMode.Bonfires;
        public const float MaxSignalBeaconClearRange = 235f;
        public const float MaxSignalBeaconFogRange = 160f;

        public static readonly List<ActiveSignalBonfire> ActiveBonfires = new List<ActiveSignalBonfire>();
        private static readonly HashSet<int> _litBonfireIndices = new HashSet<int>();
        private static readonly Dictionary<int, Vector3> _lockedBonfirePositions = new Dictionary<int, Vector3>();

        private static readonly Dictionary<int, float> _kindling = new Dictionary<int, float>();
        private static readonly HashSet<int> _kitsOwed = new HashSet<int>();
        private static readonly HashSet<int> _litEarly = new HashSet<int>(); // огонь у логова уже горит, стража ещё жива
        private static readonly Dictionary<int, float> _litAt = new Dictionary<int, float>();
        public static string LastGiftText = string.Empty;

        private static bool _bonfireFuelSpawnedForSession = false;
        private static bool _bonfiresBuiltForCurrentSceneLoad = false;

        private static GameObject _campfirePrefab;
        private static GameObject _lanternPrefab;
        private static Material _postWoodMaterial;
        private static Material _amberLanternCoreMat;

        public static int LitBonfireCount => _litBonfireIndices.Count;
        public static bool AllBonfiresLit => _litBonfireIndices.Count >= TotalBonfiresRequired;

        public static List<SignalBonfireBlueprint> GetCoastalBonfireBlueprints()
        {
            return new List<SignalBonfireBlueprint>
            {
                new SignalBonfireBlueprint(0,  "Смотровая площадка у верхнего трейлера", -220.5f, 121.0f, 1146.0f),
                new SignalBonfireBlueprint(1,  "Лесопилка «Сортировка брёвен»",          -25.5f,   25.4f,  852.5f),
                new SignalBonfireBlueprint(2,  "Западный кордон шоссе",                  -455.5f,  25.3f,  901.8f),
                new SignalBonfireBlueprint(3,  "Рыбацкий причал и лагерь",               -629.2f,  23.7f,  538.0f),
                new SignalBonfireBlueprint(4,  "Кроличий остров",                        -254.0f,  70.5f,  310.0f),
                new SignalBonfireBlueprint(5,  "Западный ледовый рубеж залива",          -172.0f,  23.1f,  560.0f),
                new SignalBonfireBlueprint(6,  "Сердце замёрзшего залива",                 98.0f,  23.1f,  325.0f),
                new SignalBonfireBlueprint(7,  "Остров Мизантропа",                       341.0f,  51.2f,  248.0f),
                new SignalBonfireBlueprint(8,  "Восточный ледовый рубеж",                 406.0f,  23.1f,  506.0f),
                new SignalBonfireBlueprint(9,  "Полицейский блокпост на шоссе",           428.0f,  25.5f,  824.0f),
                new SignalBonfireBlueprint(10, "Коттеджи у восточного берега",            924.0f,  46.5f,  486.0f),
                new SignalBonfireBlueprint(11, "Главный маяк у АЗС «Куонсет»",            763.5f,  24.4f,  634.5f)
            };
        }

        /// <summary>Костры этого забега: сколько их, решает сложность.</summary>
        public static List<SignalBonfireBlueprint> GetRunBlueprints()
            => GetCoastalBonfireBlueprints().FindAll(b => HordeRules.InRun(b.Index, RunMode.Bonfires));

        public static bool AnyKindling => _kindling.Count > 0;

        public static string NameOf(int index) => GetCoastalBonfireBlueprints()[index].NameRu;

        public static Vector3 PositionOf(int index)
            => _lockedBonfirePositions.TryGetValue(index, out Vector3 p) ? p : GetCoastalBonfireBlueprints()[index].ApproxWorldPos;

        public static bool TryFindLitFire(Vector3 from, float radius, out Vector3 fire)
        {
            foreach (var b in ActiveBonfires)
                if (b.IsLit && (b.Position - from).sqrMagnitude <= radius * radius) { fire = b.Position; return true; }
            fire = Vector3.zero;
            return false;
        }

        /// <summary>Сменилась длина забега до первого костра: строим набор костров заново.</summary>
        public static void RebuildForMode()
        {
            if (!WaveDirector.IsOutdoors) return;
            ClearSceneBonfireObjects();
            _bonfiresBuiltForCurrentSceneLoad = false;
            EnsureSignalBonfiresSpawned();
        }

        public static void ResetAllSessionState()
        {
            ClearSceneBonfireObjects();
            _litBonfireIndices.Clear();
            _lockedBonfirePositions.Clear();
            _kindling.Clear();
            _kitsOwed.Clear();
            _litEarly.Clear();
            _litAt.Clear();
            _bonfireFuelSpawnedForSession = false;
            _bonfiresBuiltForCurrentSceneLoad = false;
        }

        public static void OnSceneTransition()
        {
            ActiveBonfires.Clear();
            _bonfiresBuiltForCurrentSceneLoad = false;
        }

        public static void ClearSceneBonfireObjects()
        {
            for (int i = 0; i < ActiveBonfires.Count; i++)
            {
                var b = ActiveBonfires[i];
                if (b.CampfireComp != null)
                {
                    try { Campfire.s_ActiveCampfires?.Remove(b.CampfireComp); } catch { }
                }
                if (b.Root != null)
                {
                    UnityEngine.Object.Destroy(b.Root);
                }
            }
            ActiveBonfires.Clear();
        }

        public static bool IsNearAnySignalBonfire(Vector3 worldPos, float maxRadius = 5.2f)
        {
            float rSq = maxRadius * maxRadius;
            for (int i = 0; i < ActiveBonfires.Count; i++)
            {
                var b = ActiveBonfires[i];
                if (b == null) continue;
                if ((b.Position - worldPos).sqrMagnitude <= rSq)
                    return true;
            }
            return false;
        }

        public static bool IsPlayerNearAnySignalBonfire(float maxRadius = 5.2f)
        {
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null) return false;
            return IsNearAnySignalBonfire(pt.position, maxRadius);
        }

        public static void EnsureSignalBonfiresSpawned()
        {
            if (_bonfiresBuiltForCurrentSceneLoad) return;
            _bonfiresBuiltForCurrentSceneLoad = true;

            var pm = GameManager.GetPlayerManagerComponent();
            if (pm == null) return;

            EnsureAssetsLoaded();

            bool spawnFuelKit = !_bonfireFuelSpawnedForSession;
            _bonfireFuelSpawnedForSession = true;

            if (spawnFuelKit) // дрова костров, которых нет в коротком забеге, дадим, если игрок вернётся к полному
                foreach (var bp in GetCoastalBonfireBlueprints())
                    if (!HordeRules.InRun(bp.Index, RunMode.Bonfires)) _kitsOwed.Add(bp.Index);

            var blueprints = GetRunBlueprints();
            for (int i = 0; i < blueprints.Count; i++)
            {
                var bp = blueprints[i];
                if (!_lockedBonfirePositions.TryGetValue(bp.Index, out Vector3 groundPos))
                {
                    groundPos = LootCacheManager.FindSafeOpenGroundPosition(bp.ApproxWorldPos);
                    _lockedBonfirePositions[bp.Index] = groundPos;
                }

                bool alreadyLit = _litBonfireIndices.Contains(bp.Index);
                SpawnSingleSignalBonfire(pm, bp, groundPos, alreadyLit, (spawnFuelKit || _kitsOwed.Contains(bp.Index)) && !alreadyLit);
                _kitsOwed.Remove(bp.Index);
            }

            MelonLogger.Msg($"[CoastalHorde] Signal Bonfires ready: {ActiveBonfires.Count} (lit={LitBonfireCount}/{TotalBonfiresRequired}).");
        }

        private static void EnsureAssetsLoaded()
        {
            if (_campfirePrefab == null)
            {
                try
                {
                    _campfirePrefab = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"INTERACTIVE_CampFire").WaitForCompletion();
                }
                catch { }
            }

            if (_lanternPrefab == null)
            {
                try
                {
                    _lanternPrefab = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"GEAR_KeroseneLampB").WaitForCompletion();
                }
                catch { }
            }

            if (_postWoodMaterial == null)
            {
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse") ?? Shader.Find("Unlit/Color");
                if (sh != null)
                {
                    _postWoodMaterial = new Material(sh) { color = new Color(0.26f, 0.20f, 0.15f) };
                }
            }

            if (_amberLanternCoreMat == null)
            {
                Shader unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
                if (unlit != null)
                {
                    _amberLanternCoreMat = new Material(unlit) { color = new Color(1.0f, 0.78f, 0.22f) };
                }
            }
        }

        private static void SpawnSingleSignalBonfire(PlayerManager pm, SignalBonfireBlueprint bp, Vector3 groundPos, bool alreadyLit, bool spawnFuelItems)
        {
            var root = new GameObject($"HordeSignalBonfire_{bp.Index}");
            root.transform.position = groundPos;

            // 1. Real interactive TLD Campfire stone pit at center (starts unlit Placed unless already conquered!)
            Campfire cfComp = null;
            Fire fireComp = null;
            if (_campfirePrefab != null)
            {
                try
                {
                    var cfObj = UnityEngine.Object.Instantiate(_campfirePrefab, groundPos, Quaternion.identity, root.transform);
                    cfObj.name = $"HordeObjectiveCampfire_{bp.Index}";
                    fireComp = cfObj.GetComponent<Fire>() ?? cfObj.GetComponentInChildren<Fire>(true);
                    cfComp = cfObj.GetComponent<Campfire>() ?? cfObj.GetComponentInChildren<Campfire>(true);

                    if (fireComp != null)
                    {
                        fireComp.m_SkipSerialization = true;
                    }
                    if (cfComp != null)
                    {
                        // Do not serialize into vanilla save file so saves stay 100% clean
                        try { Campfire.s_ActiveCampfires?.Remove(cfComp); } catch { }
                    }

                    if (alreadyLit)
                    {
                        PromoteCampfireToEternalRoaringBeacon(cfComp, fireComp);
                    }
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[CoastalHorde] Signal bonfire #{bp.Index} spawn warning: {ex.Message}");
                }
            }

            // 2. Physical Windbreak + 2.35m Survivor Signal Post 1.25m behind the fire pit (leaves front 270 deg completely open!)
            BuildSignalPostAndWindbreak(root.transform, groundPos, alreadyLit,
                out GameObject beaconGroup, out GameObject blueFlareObj, out FlareItem blueFlare, out Light postLight);

            // 3. Fire-starting kit laid cleanly in a front semicircle (0.95m out) so player always has matches, accelerant, wood, and a road flare!
            if (spawnFuelItems)
            {
                var fuelKit = new List<LootEntrySpec>
                {
                    new LootEntrySpec("GEAR_WoodMatches", 12, "GEAR_PackMatches"),
                    new LootEntrySpec("GEAR_Accelerant", 1),
                    new LootEntrySpec("GEAR_Firelog", 1, "GEAR_Hardwood"),
                    new LootEntrySpec("GEAR_Softwood", 2),
                    new LootEntrySpec("GEAR_Tinder", 2, "GEAR_BarkTinder"),
                    new LootEntrySpec("GEAR_FlareA", 1),
                    new LootEntrySpec("GEAR_BirchbarkTea", 1)
                };

                for (int i = 0; i < fuelKit.Count; i++)
                {
                    float t = i / (float)(fuelKit.Count - 1);
                    float ang = Mathf.Lerp(-1.15f, 1.15f, t) - Mathf.PI * 0.5f;
                    Vector3 itemPos = LootCacheManager.SnapToGroundIgnoringDynamic(
                        groundPos + new Vector3(Mathf.Cos(ang) * 0.96f, 0.08f, Mathf.Sin(ang) * 0.96f));
                    LootCacheManager.SpawnSingleGearItem(pm, fuelKit[i].GearId, fuelKit[i].Units, itemPos + Vector3.up * 0.04f, fuelKit[i].FallbackGearId);
                }
            }

            ActiveBonfires.Add(new ActiveSignalBonfire
            {
                Index = bp.Index,
                NameRu = bp.NameRu,
                Position = groundPos,
                Root = root,
                CampfireComp = cfComp,
                FireComp = fireComp,
                UnlitBlueFlareObj = blueFlareObj,
                UnlitBlueFlare = blueFlare,
                PostBeaconLight = postLight,
                PostLightHome = postLight != null ? postLight.transform.position : groundPos,
                BeaconVisualGroup = beaconGroup,
                IsLit = alreadyLit,
                Kindling = !alreadyLit && _kindling.ContainsKey(bp.Index),
                KindleSeconds = _kindling.TryGetValue(bp.Index, out float kindled) ? kindled : 0f,
                BeaconVisible = false
            });
        }

        private static void BuildSignalPostAndWindbreak(
            Transform parent,
            Vector3 groundPos,
            bool alreadyLit,
            out GameObject beaconGroup,
            out GameObject blueFlareObj,
            out FlareItem blueFlare,
            out Light postLight)
        {
            blueFlareObj = null;
            blueFlare = null;
            postLight = null;

            // L-shaped wooden windbreak behind (+Z) the stone pit
            Vector3 backPos = LootCacheManager.SnapToGroundIgnoringDynamic(groundPos + new Vector3(0f, 0.05f, 1.25f));
            LootCacheManager.SpawnDecorativeWindbreakCrate(parent,
                LootCacheManager.SnapToGroundIgnoringDynamic(groundPos + new Vector3(-0.55f, 0.05f, 1.18f)), 24f, 0.54f);
            LootCacheManager.SpawnDecorativeWindbreakCrate(parent,
                LootCacheManager.SnapToGroundIgnoringDynamic(groundPos + new Vector3(0.55f, 0.05f, 1.18f)), -24f, 0.54f);

            // Tall 2.35m wooden signal pole + crossarm so unlit bonfires look like authentic wilderness distress beacons!
            var pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(pole.GetComponent<Collider>());
            pole.name = "HordeSignalBeaconPole";
            pole.transform.SetParent(parent, false);
            pole.transform.position = backPos + Vector3.up * 1.15f;
            pole.transform.localRotation = Quaternion.Euler(3f, 0f, -2f);
            pole.transform.localScale = new Vector3(0.085f, 1.18f, 0.085f);
            if (_postWoodMaterial != null) pole.GetComponent<Renderer>().sharedMaterial = _postWoodMaterial;

            var crossArm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            UnityEngine.Object.DestroyImmediate(crossArm.GetComponent<Collider>());
            crossArm.name = "HordeSignalCrossArm";
            crossArm.transform.SetParent(parent, false);
            crossArm.transform.position = backPos + Vector3.up * 2.18f;
            crossArm.transform.localRotation = Quaternion.Euler(0f, 0f, 86f);
            crossArm.transform.localScale = new Vector3(0.055f, 0.36f, 0.055f);
            if (_postWoodMaterial != null) crossArm.GetComponent<Renderer>().sharedMaterial = _postWoodMaterial;

            beaconGroup = new GameObject("SignalPostBeaconFX");
            beaconGroup.transform.SetParent(parent, false);

            // Hang a real TLD Storm Lantern + glowing Amber-Gold Beacon on top of the 2.2m crossarm!
            // Distinct color hierarchy:
            //   - Warm Amber-Gold Lantern on tall T-post = Unlit Signal Bonfire (1..12)
            //   - Vivid Blue Marine Flare on 1.2m stake  = Inter-Wave Supply Drop
            //   - Vivid Red Road Flare on 1.2m stake     = Static Weapon Cache
            Vector3 lanternMountPos = backPos + new Vector3(0.26f, 2.02f, -0.04f);
            if (_lanternPrefab != null)
            {
                try
                {
                    var lanternObj = UnityEngine.Object.Instantiate(_lanternPrefab, lanternMountPos, Quaternion.identity, parent);
                    lanternObj.name = "HordeBonfirePostLantern";

                    var gi = lanternObj.GetComponent<GearItem>();
                    if (gi != null)
                    {
                        try { GearManager.Remove(gi); } catch { }
                    }

                    var rbs = lanternObj.GetComponentsInChildren<Rigidbody>(true);
                    if (rbs != null)
                        for (int i = 0; i < rbs.Length; i++)
                            if (rbs[i] != null) { rbs[i].isKinematic = true; rbs[i].useGravity = false; }

                    var cols = lanternObj.GetComponentsInChildren<Collider>(true);
                    if (cols != null)
                        for (int i = 0; i < cols.Length; i++)
                            if (cols[i] != null) cols[i].enabled = false;
                }
                catch { }
            }

            if (!alreadyLit)
            {
                var coreBulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.DestroyImmediate(coreBulb.GetComponent<Collider>());
                coreBulb.name = "HordeBonfireLanternGlowCore";
                coreBulb.transform.SetParent(beaconGroup.transform, false);
                coreBulb.transform.position = lanternMountPos + Vector3.up * 0.12f;
                coreBulb.transform.localScale = Vector3.one * 0.095f;
                if (_amberLanternCoreMat != null)
                    coreBulb.GetComponent<Renderer>().sharedMaterial = _amberLanternCoreMat;
                blueFlareObj = coreBulb;
            }

            var lightGo = new GameObject("HordeSignalPostLight");
            lightGo.transform.SetParent(beaconGroup.transform, false);
            lightGo.transform.position = lanternMountPos + new Vector3(0f, 0.10f, -0.08f);
            postLight = lightGo.AddComponent<Light>();
            postLight.type = LightType.Point;
            postLight.shadows = LightShadows.None;
            ConfigurePostLightAppearance(postLight, alreadyLit, 0f);

            beaconGroup.SetActive(false);
        }

        public const float BonfireLightRange = 45f;
        public const float BonfireLightHeight = 9f;

        /// <summary>Свет горящего костра поднят над огнём: снизу он освещал бы только снег под ногами. Вешка светит со своего места.</summary>
        private static void UpdatePostLight(ActiveSignalBonfire b, float time)
        {
            bool burning = b.IsLit || b.Kindling;
            ConfigurePostLightAppearance(b.PostBeaconLight, burning, time);
            if (!b.IsLit && b.Kindling) b.PostBeaconLight.range = BonfireLightRange * 0.7f; // огонь ещё разгорается
            b.PostBeaconLight.renderMode = burning ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
            b.PostBeaconLight.transform.position = burning ? b.Position + Vector3.up * BonfireLightHeight : b.PostLightHome;
        }

        private static void ConfigurePostLightAppearance(Light lt, bool isLit, float time)
        {
            if (lt == null) return;
            if (isLit)
            {
                lt.color = new Color(1.0f, 0.58f, 0.18f);
                lt.range = BonfireLightRange;
                lt.intensity = (2.1f + Mathf.Sin(time * 5.3f) * 0.10f + Mathf.Sin(time * 8.9f) * 0.06f) * HordeRules.BonfireLightFactor(NightLight.GameAmbient); // ровнее: теперь мерцает всё поле боя
            }
            else
            {
                // Warm pulsing Amber-Gold Signal Lantern on the tall T-post (never confused with Blue Supply Drops or Red Weapon Caches!)
                lt.color = new Color(1.0f, 0.76f, 0.18f);
                lt.range = 20f;
                lt.intensity = 1.8f + Mathf.Sin(time * 4.5f) * 0.85f;
            }
        }

        private static void PromoteCampfireToEternalRoaringBeacon(Campfire cf, Fire fire)
        {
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
                try { Campfire.s_ActiveCampfires?.Remove(cf); } catch { }
            }

            if (fire != null)
            {
                try
                {
                    if (!fire.IsBurning())
                        fire.TurnOn(null, false);
                }
                catch { }
                try { fire.FireStateSet(FireState.FullBurn); } catch { }
                try { fire.m_FX?.TriggerStage(FireState.FullBurn, true, true); } catch { }
            }
        }

        public static void UpdateBonfires(float time)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return;
            Vector3 pPos = playerTr.position;

            bool heavyFog = WaveDirector.IsDenseFogOrBlizzardActive();
            float visRange = heavyFog ? MaxSignalBeaconFogRange : MaxSignalBeaconClearRange;

            bool playerHoldingLitIgnitionSource = IsPlayerHoldingLitFlareOrTorch();

            for (int i = 0; i < ActiveBonfires.Count; i++)
            {
                var b = ActiveBonfires[i];
                if (b == null || b.Root == null) continue;

                float dist = Vector3.Distance(pPos, b.Position);
                bool shouldShowBeacon = b.IsLit ? (dist <= 165f) : (dist <= visRange);

                if (b.BeaconVisible != shouldShowBeacon)
                {
                    b.BeaconVisible = shouldShowBeacon;
                    if (b.BeaconVisualGroup != null)
                        b.BeaconVisualGroup.SetActive(shouldShowBeacon);

                    if (shouldShowBeacon)
                    {
                        if (!b.IsLit && b.UnlitBlueFlare != null)
                        {
                            try
                            {
                                b.UnlitBlueFlare.m_BurnLifetimeMinutes = 999999f;
                                if (!b.UnlitBlueFlare.IsBurning())
                                    b.UnlitBlueFlare.Ignite();
                            }
                            catch { }
                        }
                        else if (b.IsLit && b.FireComp != null)
                        {
                            PromoteCampfireToEternalRoaringBeacon(b.CampfireComp, b.FireComp);
                        }
                    }
                }

                if (b.BeaconVisible && b.PostBeaconLight != null)
                {
                    UpdatePostLight(b, time + b.Index);
                }

                if (b.IsLit)
                {
                    // Ensure blizzard never extinguishes an already-conquered Signal Bonfire
                    if (dist < 60f && b.FireComp != null && !b.FireComp.IsBurning())
                    {
                        PromoteCampfireToEternalRoaringBeacon(b.CampfireComp, b.FireComp);
                    }
                    continue;
                }

                if (b.Kindling)
                {
                    UpdateKindling(b, dist);
                    continue;
                }

                // Check Ignition Method 1: Player lit the campfire via standard TLD Fire-Start UI!
                bool litViaMenu = false;
                if (b.FireComp != null)
                {
                    try
                    {
                        litViaMenu = b.FireComp.IsBurning();
                    }
                    catch { }
                }

                // Check Ignition Method 2: Fast tactical ignition by approaching within 2.55m holding a burning Flare/Torch,
                // OR dropping/throwing a burning Flare/Torch within 2.35m of the soaked signal pyre!
                bool litViaFlareOrTorch = false;
                if (!litViaMenu && dist <= 8.5f && WaveDirector.GraceSecondsLeft <= 0f)
                {
                    if (playerHoldingLitIgnitionSource && dist <= 2.55f)
                    {
                        litViaFlareOrTorch = true;
                    }
                    else if (IsDroppedLitFlareOrTorchNear(b.Position, 2.35f))
                    {
                        litViaFlareOrTorch = true;
                    }
                }

                bool locked = BonfireTasks.IsLocked(b.Index);
                if (!locked && _litEarly.Contains(b.Index))
                    CompleteSignalBonfireIgnition(b, viaFlareShortcut: false);
                else if ((litViaFlareOrTorch || litViaMenu) && locked)
                {
                    if (HordeRules.TaskFor(b.Index) == BonfireTask.Den) _litEarly.Add(b.Index);
                    if (dist <= HordeRules.ExplainMeters) BonfireTasks.ExplainLock(b);
                }
                else if (litViaFlareOrTorch)
                    CompleteSignalBonfireIgnition(b, viaFlareShortcut: true);
                else if (litViaMenu)
                    BeginKindling(b);
            }
        }

        public static void ForceIgniteNearestUnlitBonfireDebug()
        {
            Transform pt = GameManager.GetPlayerTransform();
            Vector3 pPos = pt != null ? pt.position : Vector3.zero;

            ActiveSignalBonfire nearest = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < ActiveBonfires.Count; i++)
            {
                var b = ActiveBonfires[i];
                if (b == null || b.IsLit) continue;
                float d = Vector3.Distance(pPos, b.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = b;
                }
            }

            if (nearest != null)
            {
                CompleteSignalBonfireIgnition(nearest, viaFlareShortcut: true);
            }
        }

        private static bool IsPlayerHoldingLitFlareOrTorch()
        {
            try
            {
                var pm = GameManager.GetPlayerManagerComponent();
                var item = pm != null ? pm.m_ItemInHands : null;
                if (item == null) return false;

                if (item.m_FlareItem != null && item.m_FlareItem.IsBurning())
                    return true;
                if (item.m_TorchItem != null && item.m_TorchItem.IsBurning())
                    return true;
            }
            catch { }
            return false;
        }

        private static bool IsDroppedLitFlareOrTorchNear(Vector3 bonfirePos, float radius)
        {
            try
            {
                var cols = Physics.OverlapSphere(bonfirePos + Vector3.up * 0.35f, radius);
                if (cols == null) return false;
                for (int i = 0; i < cols.Length; i++)
                {
                    var c = cols[i];
                    if (c == null) continue;
                    var gi = c.GetComponentInParent<GearItem>();
                    if (gi == null) continue;
                    // Ignore our own mounted post flare (which is 2.2m up and unregistered)
                    if (gi.gameObject.name.StartsWith("Horde", StringComparison.OrdinalIgnoreCase)) continue;

                    if (gi.m_FlareItem != null && gi.m_FlareItem.IsBurning())
                        return true;
                    if (gi.m_TorchItem != null && gi.m_TorchItem.IsBurning())
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static void CompleteSignalBonfireIgnition(ActiveSignalBonfire b, bool viaFlareShortcut)
        {
            if (b.IsLit) return;
            b.IsLit = true;
            b.Kindling = false;
            _kindling.Remove(b.Index);
            _litBonfireIndices.Add(b.Index);
            _litEarly.Remove(b.Index);
            _litAt[b.Index] = Time.time;
            WaveDirector.EndEventSky(b.Index);

            PromoteCampfireToEternalRoaringBeacon(b.CampfireComp, b.FireComp);

            // Switch off top blue signal flare once the bonfire itself is roaring!
            if (b.UnlitBlueFlare != null)
            {
                try { b.UnlitBlueFlare.ForceExtinguish(); } catch { }
            }
            if (b.UnlitBlueFlareObj != null)
            {
                b.UnlitBlueFlareObj.SetActive(false);
            }
            if (b.PostBeaconLight != null)
            {
                UpdatePostLight(b, Time.time);
            }

            // Grant survivor checkpoint recovery: +10% HP, actively restore body warmth (-45% freezing), clear frostbite/hypothermia risk, full stamina & sound!
            try
            {
                GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(10f, DamageSource.Unspecified);
                GameManager.GetFreezingComponent()?.AddFreezing(-45f);
                GameManager.GetFrostbiteComponent()?.FrostbiteEnd();
                GameManager.GetHypothermiaComponent()?.HypothermiaEnd(false);
                GameManager.GetPlayerMovementComponent()?.AddSprintStamina(100f);
                GameManager.GetPlayerManagerComponent()?.ApplyFreezingBuff(40f, 0.75f, 1.0f, 3.0f);
                GameAudioManager.PlaySound("Play_FireSuccess", GameManager.GetPlayerObject());
            }
            catch { }

            int litNow = LitBonfireCount;

            if (BonfireTasks.GiftAllowed(b.Index)) GrantGift(b);
            else LastGiftText = "Награду за него вы уже получили.";
            LastGiftText += BonfireTasks.OnLit(b.Index);

            MelonLogger.Msg($"[CoastalHorde] Signal Bonfire LIT ({litNow}/{TotalBonfiresRequired}): {b.NameRu} (viaFlare={viaFlareShortcut})");
            AchievementManager.OnBonfireLit(litNow, viaFlareShortcut, WaveDirector.Phase == SurvivalPhase.WaveCombat && !WaveDirector.IsAmbush, b.Position);
            if (viaFlareShortcut) WaveDirector.OnBonfireFlameSeen(b, viaFlare: true);
            WaveDirector.OnSignalBonfireLit(b, litNow, TotalBonfiresRequired);
        }

        // ---------- розжиг ----------

        private static void KeepBurning(ActiveSignalBonfire b)
        {
            if (b.FireComp == null) return;
            try
            {
                b.FireComp.m_IsPerpetual = true;
                if (!b.FireComp.IsBurning()) b.FireComp.TurnOn(null, false);
            }
            catch { }
        }

        private static void BeginKindling(ActiveSignalBonfire b)
        {
            b.Kindling = true;
            b.KindleSeconds = 0f;
            _kindling[b.Index] = 0f;
            KeepBurning(b);
            MelonLogger.Msg($"[CoastalHorde] Розжиг: {b.NameRu}.");
            var e = HordeRules.EventFor(b.Index);
            WaveDirector.Announce(e == null
                ? $"ОГОНЬ ЗАНЯЛСЯ! Держитесь у костра {HordeRules.KindleSeconds:F0} сек, пока он разгорится. На свет идут враги!"
                : $"«{e.TitleRu.ToUpper()}»: {e.TextRu}. Держитесь у костра {HordeRules.KindleSeconds:F0} сек!", 6.5f);
            WaveDirector.OnBonfireFlameSeen(b, viaFlare: false);
        }

        private static void UpdateKindling(ActiveSignalBonfire b, float dist)
        {
            if (dist < 60f) KeepBurning(b);
            WaveDirector.LeaveEventSky(b.Index, dist);
            if (dist > HordeRules.KindleRadiusFor(b.Index) || WaveDirector.IsAnyPauseActive || WaveDirector.GraceSecondsLeft > 0f
                || WaveDirector.IsPlayerInStruggleOrRecoveryGrace()) return;
            float before = b.KindleSeconds;
            b.KindleSeconds += Time.deltaTime;
            _kindling[b.Index] = b.KindleSeconds;
            if (before < HordeRules.KindleSeconds * 0.5f && b.KindleSeconds >= HordeRules.KindleSeconds * 0.5f) WaveDirector.OnKindlingHalf(b.Index);
            if (b.KindleSeconds >= HordeRules.KindleSeconds)
                CompleteSignalBonfireIgnition(b, viaFlareShortcut: false);
        }

        /// <summary>Строка для панели, если рядом разгорается костёр.</summary>
        public static string GetKindlingText()
        {
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null) return string.Empty;
            foreach (var b in ActiveBonfires)
            {
                if (!b.Kindling || b.IsLit) continue;
                float d = Vector3.Distance(pt.position, b.Position);
                if (d > 150f) continue;
                int left = Mathf.CeilToInt(HordeRules.KindleSeconds - b.KindleSeconds);
                return d <= HordeRules.KindleRadiusFor(b.Index)
                    ? $"ОГОНЬ РАЗГОРАЕТСЯ: ещё {left} сек, не отходите"
                    : $"ОГОНЬ ЖДЁТ: ещё {left} сек, вернитесь к костру ({d:F0}м, {FormatRelativeDirectionRu(pt, pt.position, b.Position)})";
            }
            return string.Empty;
        }

        // ---------- награды ----------

        private static void GrantGift(ActiveSignalBonfire b)
        {
            var gift = HordeRules.GiftFor(b.Index);
            var pm = GameManager.GetPlayerManagerComponent();
            Vector3 at = LootCacheManager.SnapToGroundIgnoringDynamic(b.Position + new Vector3(0f, 0.08f, -1.28f));
            void Drop(string id, int n, float dx, float dz, string fallback = null)
            {
                if (pm != null) LootCacheManager.SpawnSingleGearItem(pm, id, n, at + new Vector3(dx, 0.04f, dz), fallback);
            }
            switch (gift)
            {
                case BonfireGift.Arsenal:
                    Drop("GEAR_RifleAmmoBox", 24, -0.22f, 0f, "GEAR_RifleAmmoSingle");
                    Drop("GEAR_RevolverAmmoBox", 30, 0.22f, 0f, "GEAR_RevolverAmmoSingle");
                    Drop("GEAR_FlareGunAmmoSingle", 6, 0f, -0.22f);
                    LastGiftText = "Награда: патроны у огня.";
                    break;
                case BonfireGift.Ward:
                    WaveDirector.WardReady = true;
                    LastGiftText = "Награда: оберег, в следующей волне врагов на треть меньше.";
                    break;
                case BonfireGift.Scout:
                    int seen = LootCacheManager.ScoutNearest(b.Position, 5);
                    LastGiftText = seen > 0 ? $"Награда: разведка, тайников на карте (F1): +{seen}." : "Награда: разведка, все тайники уже на карте.";
                    break;
                default:
                    WaveDirector.CureWounds();
                    try { GameManager.GetConditionComponent()?.AddHealthWithNoHudNotification(35f, DamageSource.Unspecified); } catch { }
                    Drop("GEAR_HeavyBandage", 2, -0.22f, 0f);
                    Drop("GEAR_BottleHydrogenPeroxide", 1, 0.22f, 0f);
                    LastGiftText = "Награда: лечение, раны закрыты (+35% ОЗ).";
                    break;
            }
        }

        // ---------- возврат после смерти ----------

        public static (int index, string name, Vector3 pos)? FindLitForRescue(Vector3 from, bool byDistance)
        {
            (int index, string name, Vector3 pos)? best = null;
            float bestDist = float.MaxValue;
            foreach (var bp in GetRunBlueprints())
            {
                if (!_litBonfireIndices.Contains(bp.Index)) continue;
                Vector3 pos = _lockedBonfirePositions.TryGetValue(bp.Index, out Vector3 p) ? p : bp.ApproxWorldPos;
                // в помещении координаты другие, поэтому гаснет просто первый горящий
                float d = byDistance ? Vector3.Distance(from, pos) : bp.Index;
                if (d < bestDist) { bestDist = d; best = (bp.Index, bp.NameRu, pos); }
            }
            return best;
        }

        /// <summary>Костёр отдал огонь: гаснет, и у него снова лежит набор для розжига.</summary>
        public static void Extinguish(int index)
        {
            _litBonfireIndices.Remove(index);
            _litEarly.Remove(index);
            _litAt.Remove(index);
            _kindling.Remove(index);
            BonfireTasks.OnExtinguished(index);
            WaveDirector.EndEventSky(index);
            _kitsOwed.Add(index);
            int at = ActiveBonfires.FindIndex(b => b.Index == index);
            if (at < 0) return;
            var old = ActiveBonfires[at];
            ActiveBonfires.RemoveAt(at);
            if (old.Root != null) UnityEngine.Object.Destroy(old.Root);
            var pm = GameManager.GetPlayerManagerComponent();
            var bp = GetCoastalBonfireBlueprints().Find(x => x.Index == index);
            if (pm == null || bp == null) return;
            PutOutFlaresNear(old.Position, 2.6f);
            SpawnSingleSignalBonfire(pm, bp, old.Position, alreadyLit: false, spawnFuelItems: true);
            _kitsOwed.Remove(index);
        }

        /// <summary>Брошенный рядом фаер иначе тут же зажёг бы костёр снова.</summary>
        private static void PutOutFlaresNear(Vector3 pos, float radius)
        {
            try
            {
                var cols = Physics.OverlapSphere(pos + Vector3.up * 0.35f, radius);
                for (int i = 0; cols != null && i < cols.Length; i++)
                {
                    var gi = cols[i] != null ? cols[i].GetComponentInParent<GearItem>() : null;
                    if (gi == null || gi.gameObject.name.StartsWith("Horde", StringComparison.OrdinalIgnoreCase)) continue;
                    if (gi.m_FlareItem != null && gi.m_FlareItem.IsBurning()) gi.m_FlareItem.ForceExtinguish();
                    if (gi.m_TorchItem != null && gi.m_TorchItem.IsBurning()) gi.m_TorchItem.Extinguish(TorchState.Extinguished);
                }
            }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Фаер у костра не погашен: {ex.Message}"); }
        }

        // ---------- сохранение и карта ----------

        public static bool IsBonfireLit(int index) => _litBonfireIndices.Contains(index);
        public static bool IsKindling(int index) => _kindling.ContainsKey(index);
        public static bool IsLitEarly(int index) => _litEarly.Contains(index);

        /// <summary>Костёр загорелся меньше минуты назад.</summary>
        public static bool IsFresh(int index) => _litAt.TryGetValue(index, out float at) && Time.time - at < HordeRules.FreshFireSeconds;

        public static void Export(RunData d)
        {
            d.Version = HordeRules.LayoutVersion;
            d.Lit = new List<int>(_litBonfireIndices);
            d.LitEarly = new List<int>(_litEarly);
            d.Kindling = new Dictionary<int, float>(_kindling);
            d.KitsOwed = new List<int>(_kitsOwed);
            d.BonfireKitsSpawned = _bonfireFuelSpawnedForSession;
            foreach (var kv in _lockedBonfirePositions) d.BonfirePositions[kv.Key] = new[] { kv.Value.x, kv.Value.y, kv.Value.z };
        }

        public static void Import(RunData d)
        {
            ResetAllSessionState();
            foreach (int i in d.Lit) _litBonfireIndices.Add(i);
            foreach (int i in d.KitsOwed) _kitsOwed.Add(i);
            foreach (var kv in d.Kindling) _kindling[kv.Key] = kv.Value;
            foreach (var kv in d.BonfirePositions) _lockedBonfirePositions[kv.Key] = new Vector3(kv.Value[0], kv.Value[1], kv.Value[2]);
            _bonfireFuelSpawnedForSession = d.BonfireKitsSpawned;
            foreach (int i in d.LitEarly) _litEarly.Add(i);
            if (d.Version >= HordeRules.LayoutVersion) return;
            foreach (int i in HordeRules.MovedBonfires)
            {
                _lockedBonfirePositions.Remove(i);
                if (d.BonfireKitsSpawned && !_litBonfireIndices.Contains(i)) _kitsOwed.Add(i); // прежний набор остался в скале
            }
            MelonLogger.Msg("[CoastalHorde] Старое сохранение: костры 1–4 перенесены из скал на открытые места.");
        }

        public static string GetNearestUnlitBonfireCompassText()
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return string.Empty;

            Vector3 pPos = playerTr.position;
            ActiveSignalBonfire nearest = null;
            float bestDist = float.MaxValue;

            for (int i = 0; i < ActiveBonfires.Count; i++)
            {
                var b = ActiveBonfires[i];
                if (b == null || b.IsLit) continue;
                float d = Vector3.Distance(pPos, b.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    nearest = b;
                }
            }

            if (nearest == null)
            {
                if (AllBonfiresLit)
                    return "ВСЕ СИГНАЛЬНЫЕ КОСТРЫ ЗАЖЖЕНЫ!";
                return $"Сигнальные костры: {LitBonfireCount} / {TotalBonfiresRequired} (выйдите на шоссе для навигации)";
            }

            string locked = BonfireTasks.GetLockText(nearest, playerTr);
            if (locked.Length > 0) return locked;
            string relDir = FormatRelativeDirectionRu(playerTr, pPos, nearest.Position);
            return $"Сигнальный костёр ({LitBonfireCount}/{TotalBonfiresRequired}): {nearest.NameRu} — {bestDist:F0}м ({relDir})";
        }

        public static string GetQuonsetExtractionCompassText()
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            if (playerTr == null) return "ЭВАКУАЦИЯ: Зайдите внутрь праздничного Гаража «Куонсет»!";

            Vector3 quonsetDoorPos = WaveDirector.QuonsetDoor;
            Vector3 pPos = playerTr.position;
            float dist = Vector3.Distance(pPos, quonsetDoorPos);
            string relDir = FormatRelativeDirectionRu(playerTr, pPos, quonsetDoorPos);
            return $"ЭВАКУАЦИЯ В НОВОГОДНИЙ ГАРАЖ «КУОНСЕТ»: {dist:F0}м ({relDir}) — зайдите внутрь для ПОБЕДЫ!";
        }

        public static string FormatRelativeDirectionRu(Transform playerTr, Vector3 fromPos, Vector3 targetPos)
        {
            Vector3 toTarget = Vector3.ProjectOnPlane(targetPos - fromPos, Vector3.up).normalized;
            Vector3 fwd = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up).normalized;
            float signedAngle = Vector3.SignedAngle(fwd, toTarget, Vector3.up);

            if (Mathf.Abs(signedAngle) <= 25f) return "ПРЯМО";
            if (signedAngle > 25f && signedAngle <= 75f) return "ВПЕРЕДИ-СПРАВА";
            if (signedAngle > 75f && signedAngle <= 125f) return "СПРАВА";
            if (signedAngle < -25f && signedAngle >= -75f) return "ВПЕРЕДИ-СЛЕВА";
            if (signedAngle < -75f && signedAngle >= -125f) return "СЛЕВА";
            return "ПОЗАДИ";
        }
    }

    /// <summary>
    /// Harmony Windbreak Patches: Guarantees the 12 Signal Bonfires can ALWAYS be lit via the classic TLD Fire-Starting UI
    /// even during Wave 5-7 Hurricane Blizzards (never blocked by "Too windy to start a fire")!
    /// </summary>
    public static class SignalBonfireWindPatches
    {
        [HarmonyPatch(typeof(Campfire), nameof(Campfire.TooWindyToStart))]
        public static class CampfireTooWindyPatch
        {
            public static void Postfix(Campfire __instance, ref bool __result)
            {
                try
                {
                    if (__result && __instance != null && SignalBonfireManager.IsNearAnySignalBonfire(__instance.transform.position, 5.2f))
                    {
                        __result = false;
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(Wind), nameof(Wind.IsPositionOccludedFromWind))]
        public static class WindOccludedPatch
        {
            public static void Postfix(Vector3 pos, ref bool __result)
            {
                try
                {
                    if (!__result && SignalBonfireManager.IsNearAnySignalBonfire(pos, 5.2f))
                    {
                        __result = true;
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(Wind), nameof(Wind.TooWindyForPlayerAction))]
        public static class WindTooWindyActionPatch
        {
            public static void Postfix(ref bool __result)
            {
                try
                {
                    if (__result && SignalBonfireManager.IsPlayerNearAnySignalBonfire(5.2f))
                    {
                        __result = false;
                    }
                }
                catch { }
            }
        }
    }
}
