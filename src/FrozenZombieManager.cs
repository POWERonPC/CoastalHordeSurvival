using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AI;

namespace CoastalHordeSurvival
{
    public enum ZombieVisualArchetype
    {
        ImpaledHoodedDrifter = 0,   // Hunched dark-hooded corpse impaled with hunting arrows, dragging frozen leg
        TwitchingKnifeCrawler = 1,  // Low contorted spasming pilot corpse darting in erratic zig-zag bursts
        HollowRibcageSawyer = 2,    // Tall gaunt figure with exposed human ribcage bones & bloody hacksaw
        ButcherLumberjack = 3,      // Broad heavy timberjack in weathered coat wielding bloody hatchet
        AntleredStagWendigo = 4,    // Towering 1.98m horror crowned with real TLD antlered Stag Skull + bone armor!
        BearSkullJuggernaut = 5     // Massive 2.05m brute crowned with real TLD Bear Skull + heavy bone armor!
    }

    public class FrozenZombieEntity
    {
        public int InstanceId;
        public PredatorKind Kind;
        public ZombieVisualArchetype Archetype;
        public GameObject Root;
        public NavMeshAgent Agent;

        public SphereCollider HeadCollider;
        public CapsuleCollider BodyCollider;

        // Articulated 3D Joints
        public Transform BodyRootPivot;
        public Transform PelvisPivot;
        public Transform SpinePivot;
        public Transform HeadPivot;
        public Transform LeftArmPivot;
        public Transform RightArmPivot;
        public Transform LeftForearmPivot;
        public Transform RightForearmPivot;
        public Transform LeftLegPivot;
        public Transform RightLegPivot;
        public Transform LeftKneePivot;
        public Transform RightKneePivot;

        // Optional Bone Skull Mask (Stag/Bear Wendigo armor shattered on 1st headshot!)
        public GameObject BoneMaskObject;
        public int BoneArmorHitsRemaining;

        public Renderer LeftEyeRenderer;
        public Renderer RightEyeRenderer;
        public Light EyeGlowLight;

        public float MaxHp;
        public float CurrentHp;
        public float BaseMoveSpeed;
        public float BaseHunchPitch;
        public float MeleeDamage;
        public bool IsDead;
        public bool IsAuroraFrenzied;
        public bool HasMeleeWeapon;
        public bool IsErraticSprinter;

        public float WalkPhase;
        public float LimpAsymmetry;
        public float HeadTwitchSeed;
        public float StaggerTimer;
        public float AttackCooldownTimer;
        public float AttackWindupTimer;
        public bool AttackStrikeDelivered;
        public float DeathTime;
        public float NextDestRefreshTime;
        public float NextGroanTime;
        public Vector3 LastProgressPos;
        public float LastProgressCheckTime;

        public Vector3 Position => Root != null ? Root.transform.position : Vector3.zero;
    }

    public static class FrozenZombieManager
    {
        public static readonly List<FrozenZombieEntity> ActiveZombies = new List<FrozenZombieEntity>();
        private static readonly Dictionary<IntPtr, FrozenZombieEntity> _colliderToZombie = new Dictionary<IntPtr, FrozenZombieEntity>();

        private static int _nextZombieId = 1;
        private static bool _assetsInitialized = false;
        private static int _wildlifeAgentTypeId = 0;
        private static bool _hasWildlifeAgentType = false;

        private static readonly List<Material> _corpseMaterials = new List<Material>();
        private static Material _frostBoneClawMaterial;
        private static Material _weatheredAntlerBoneMaterial;
        private static Shader _litFallbackShader;
        private static Shader _unlitShader;

        private static GameObject _humanSkullPrefabA;
        private static GameObject _humanSkullPrefabB;
        private static GameObject _stagSkullAntlersPrefab;
        private static GameObject _bearSkullPrefab;
        private static GameObject _humanRibcageBonesPrefab;

        private static GameObject _bloodyHatchetPrefab;
        private static GameObject _bloodyImprovisedHatchetPrefab;
        private static GameObject _bloodyHacksawPrefab;
        private static GameObject _bloodyKnifePrefab;
        private static GameObject _bootVisualTemplate;
        private static GameObject _arrowVisualTemplate;

        private static Mesh _sharedClawHandMesh;
        private static Mesh _sharedWendigoAntlerMesh;

        private static void EnsureAssetsLoaded()
        {
            if (_assetsInitialized) return;
            _assetsInitialized = true;

            _unlitShader = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default");
            _litFallbackShader = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse") ?? _unlitShader;

            try
            {
                var wolfAgentGo = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)"WILDLIFE_Wolf_NavMeshAgent").WaitForCompletion();
                if (wolfAgentGo != null)
                {
                    var nma = wolfAgentGo.GetComponent<NavMeshAgent>() ?? wolfAgentGo.GetComponentInChildren<NavMeshAgent>(true);
                    if (nma != null)
                    {
                        _wildlifeAgentTypeId = nma.agentTypeID;
                        _hasWildlifeAgentType = true;
                    }
                }
            }
            catch { }

            string[] matKeys =
            {
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_crashcorpse_hmm_006.mat",
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_corspe_pilot_weathered.mat",
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_crashcorpse_hmm_010.mat",
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_foresttalker_male_001_body.mat",
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_crashcorpse_hmf_013.mat",
                "Assets/ArtAssets/Characters/Corpses/Materials/MAT_crashcorpse_hmf_005.mat"
            };

            for (int i = 0; i < matKeys.Length; i++)
            {
                try
                {
                    var m = Addressables.LoadAssetAsync<Material>((Il2CppSystem.String)matKeys[i]).WaitForCompletion();
                    if (m != null) _corpseMaterials.Add(m);
                }
                catch { }
            }

            if (_litFallbackShader != null)
            {
                _frostBoneClawMaterial = new Material(_litFallbackShader) { color = new Color(0.24f, 0.27f, 0.29f) };
                _weatheredAntlerBoneMaterial = new Material(_litFallbackShader) { color = new Color(0.56f, 0.54f, 0.49f) };
                if (_corpseMaterials.Count == 0)
                {
                    _corpseMaterials.Add(new Material(_litFallbackShader) { color = new Color(0.18f, 0.21f, 0.20f) });
                }
            }

            // Real TLD Skulls, Antlers, Bear Skulls & Human Ribcage Bones!
            _humanSkullPrefabA = TryLoadPrefab("Assets/ArtAssets/Env/Objects/OBJ_Bones/OBJ_BoneHumanSkullA_Prefab.prefab");
            _humanSkullPrefabB = TryLoadPrefab("Assets/ArtAssets/Env/Objects/OBJ_Bones/OBJ_BoneHumanSkullRudiger_Prefab.prefab");
            _stagSkullAntlersPrefab = TryLoadPrefab("Assets/ArtAssets/Env/Objects/OBJ_Bones/OBJ_BoneStagSkullA_Prefab.prefab");
            _bearSkullPrefab = TryLoadPrefab("Assets/ArtAssets/Env/Objects/OBJ_Bones/OBJ_BonesBearSkullA_Prefab.prefab");
            _humanRibcageBonesPrefab = TryLoadPrefab("Assets/ArtAssets/Env/Objects/OBJ_Bones/OBJ_BonesHumanBodyB.prefab");

            // Real TLD Bloody Horror Weapons!
            _bloodyHatchetPrefab = TryLoadPrefab("Assets/ArtAssets/Characters/NPC/Props/Cine_Harvest_Hatchet.prefab");
            _bloodyImprovisedHatchetPrefab = TryLoadPrefab("Assets/ArtAssets/Characters/NPC/Props/Cine_Harvest_HatchetImprovised.prefab");
            _bloodyHacksawPrefab = TryLoadPrefab("Assets/ArtAssets/Characters/NPC/Props/Cine_Harvest_Hacksaw.prefab");
            _bloodyKnifePrefab = TryLoadPrefab("Assets/ArtAssets/Characters/NPC/Props/Cine_Harvest_Knife.prefab");

            _bootVisualTemplate = BuildCleanGearVisualTemplate("GEAR_CombatBoots", "ZombieCombatBootMesh")
                               ?? BuildCleanGearVisualTemplate("GEAR_WorkBoots", "ZombieWorkBootMesh");
            _arrowVisualTemplate = BuildCleanGearVisualTemplate("GEAR_Arrow", "ZombieImpaledArrowMesh");

            _sharedClawHandMesh = ProceduralHorrorMesh.CreateGnarledClawHand();
            _sharedWendigoAntlerMesh = ProceduralHorrorMesh.CreateWendigoAntlerCrown();
        }

        private static GameObject TryLoadPrefab(string key)
        {
            try
            {
                return Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)key).WaitForCompletion();
            }
            catch
            {
                return null;
            }
        }

        private static GameObject BuildCleanGearVisualTemplate(string gearKey, string templateName)
        {
            try
            {
                var raw = Addressables.LoadAssetAsync<GameObject>((Il2CppSystem.String)gearKey).WaitForCompletion();
                if (raw == null) return null;

                var holder = new GameObject(templateName + "_Holder");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);

                var clone = UnityEngine.Object.Instantiate(raw, holder.transform);
                clone.name = templateName;

                var gi = clone.GetComponent<GearItem>();
                if (gi != null)
                {
                    try { GearManager.Remove(gi); } catch { }
                    UnityEngine.Object.DestroyImmediate(gi);
                }

                var arrows = clone.GetComponentsInChildren<ArrowItem>(true);
                if (arrows != null)
                    for (int i = 0; i < arrows.Length; i++)
                        if (arrows[i] != null) UnityEngine.Object.DestroyImmediate(arrows[i]);

                StripNonVisualComponents(clone);

                var guids = clone.GetComponentsInChildren<ObjectGuid>(true);
                if (guids != null)
                    for (int i = 0; i < guids.Length; i++)
                        if (guids[i] != null) UnityEngine.Object.DestroyImmediate(guids[i]);

                return clone;
            }
            catch
            {
                return null;
            }
        }

        private static ZombieVisualArchetype SelectArchetype(PredatorKind kind, int instanceId)
        {
            switch (kind)
            {
                case PredatorKind.ArmedFrozenWalker:
                    return (instanceId % 3 == 0)
                        ? ZombieVisualArchetype.HollowRibcageSawyer
                        : ZombieVisualArchetype.ButcherLumberjack;

                case PredatorKind.WendigoFrozenWalker:
                    return ZombieVisualArchetype.AntleredStagWendigo;

                case PredatorKind.AuroraFrozenWalker:
                    return (instanceId % 2 == 0)
                        ? ZombieVisualArchetype.BearSkullJuggernaut
                        : ZombieVisualArchetype.AntleredStagWendigo;

                default: // PredatorKind.FrozenWalker — diverse mix of 3 terrifying corpse silhouettes!
                    int pick = instanceId % 3;
                    if (pick == 0) return ZombieVisualArchetype.ImpaledHoodedDrifter;
                    if (pick == 1) return ZombieVisualArchetype.TwitchingKnifeCrawler;
                    return ZombieVisualArchetype.HollowRibcageSawyer;
            }
        }

        public static FrozenZombieEntity SpawnFrozenWalker(PredatorKind kind, Vector3 spawnPos, Vector3 playerPos)
        {
            EnsureAssetsLoaded();

            int id = _nextZombieId++;
            ZombieVisualArchetype arch = SelectArchetype(kind, id);

            var root = new GameObject($"FrozenWalker_{id}_{arch}");
            root.transform.position = spawnPos;

            Vector3 lookVec = Vector3.ProjectOnPlane(playerPos - spawnPos, Vector3.up);
            if (lookVec.sqrMagnitude > 0.05f)
                root.transform.rotation = Quaternion.LookRotation(lookVec.normalized, Vector3.up);

            var entity = new FrozenZombieEntity
            {
                InstanceId = id,
                Kind = kind,
                Archetype = arch,
                Root = root,
                WalkPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                LimpAsymmetry = UnityEngine.Random.Range(0.25f, 0.72f),
                HeadTwitchSeed = UnityEngine.Random.Range(0f, 100f),
                LastProgressPos = spawnPos,
                LastProgressCheckTime = Time.time,
                NextGroanTime = Time.time + UnityEngine.Random.Range(2.0f, 6.5f)
            };

            ConfigureStatsByArchetype(entity);
            BuildOrganicHorrorRig(entity);
            SetupHitboxColliders(entity);
            SetupNavMeshAgent(entity, spawnPos, playerPos);

            ActiveZombies.Add(entity);
            return entity;
        }

        private static void ConfigureStatsByArchetype(FrozenZombieEntity z)
        {
            float heightVar = UnityEngine.Random.Range(0.96f, 1.05f);

            switch (z.Archetype)
            {
                case ZombieVisualArchetype.ImpaledHoodedDrifter:
                    z.MaxHp = 130f;
                    z.BaseMoveSpeed = 2.35f;
                    z.BaseHunchPitch = 20f;
                    z.MeleeDamage = 15f;
                    z.HasMeleeWeapon = false;
                    z.LimpAsymmetry = 0.75f; // Heavy dragging frozen leg!
                    z.Root.transform.localScale = new Vector3(0.96f, 1.00f, 0.96f) * heightVar;
                    break;

                case ZombieVisualArchetype.TwitchingKnifeCrawler:
                    z.MaxHp = 115f;
                    z.BaseMoveSpeed = 3.25f;
                    z.BaseHunchPitch = 38f; // Low grotesque hunch!
                    z.MeleeDamage = 16f;
                    z.HasMeleeWeapon = true;
                    z.IsErraticSprinter = true;
                    z.Root.transform.localScale = new Vector3(0.92f, 0.91f, 0.92f) * heightVar;
                    break;

                case ZombieVisualArchetype.HollowRibcageSawyer:
                    z.MaxHp = 155f;
                    z.BaseMoveSpeed = 2.60f;
                    z.BaseHunchPitch = 16f;
                    z.MeleeDamage = 19f;
                    z.HasMeleeWeapon = true;
                    z.Root.transform.localScale = new Vector3(0.90f, 1.06f, 0.90f) * heightVar; // Tall & gaunt!
                    break;

                case ZombieVisualArchetype.ButcherLumberjack:
                    z.MaxHp = 175f;
                    z.BaseMoveSpeed = 2.65f;
                    z.BaseHunchPitch = 14f;
                    z.MeleeDamage = 22f;
                    z.HasMeleeWeapon = true;
                    z.Root.transform.localScale = new Vector3(1.08f, 1.03f, 1.06f) * heightVar; // Broad heavy shoulders!
                    break;

                case ZombieVisualArchetype.AntleredStagWendigo:
                    z.MaxHp = 240f;
                    z.BaseMoveSpeed = 3.05f;
                    z.BaseHunchPitch = 18f;
                    z.MeleeDamage = 25f;
                    z.HasMeleeWeapon = true;
                    z.BoneArmorHitsRemaining = 1; // 1st headshot cracks the Stag Skull mask!
                    z.IsAuroraFrenzied = (z.Kind == PredatorKind.AuroraFrozenWalker);
                    z.Root.transform.localScale = new Vector3(0.95f, 1.13f, 0.95f); // Towering 2.0m antlered silhouette!
                    break;

                case ZombieVisualArchetype.BearSkullJuggernaut:
                    z.MaxHp = 295f;
                    z.BaseMoveSpeed = 2.85f;
                    z.BaseHunchPitch = 15f;
                    z.MeleeDamage = 28f;
                    z.HasMeleeWeapon = true;
                    z.BoneArmorHitsRemaining = 1; // 1st headshot shatters the Bear Skull helm!
                    z.IsAuroraFrenzied = true;
                    z.Root.transform.localScale = new Vector3(1.16f, 1.15f, 1.14f); // Massive hulking horror!
                    break;
            }

            z.CurrentHp = z.MaxHp;
        }

        private static void BuildOrganicHorrorRig(FrozenZombieEntity z)
        {
            int matIdx = ((int)z.Archetype + z.InstanceId) % Mathf.Max(1, _corpseMaterials.Count);
            Material primaryClothMat = _corpseMaterials[matIdx];
            Material secondaryClothMat = _corpseMaterials[(matIdx + 2) % Mathf.Max(1, _corpseMaterials.Count)];
            Material clawMat = _frostBoneClawMaterial ?? secondaryClothMat;

            int seed = z.InstanceId * 31 + (int)z.Archetype * 7;

            z.BodyRootPivot = CreateJoint(z.Root.transform, "BodyRootPivot", Vector3.zero);
            z.PelvisPivot = CreateJoint(z.BodyRootPivot, "PelvisPivot", new Vector3(0f, 0.90f, 0f));
            z.SpinePivot = CreateJoint(z.PelvisPivot, "SpinePivot", new Vector3(0f, 0.04f, 0f));

            // 1. Sculpted Organic Tattered Winter Coat Torso (with natural sloped shoulders & jagged torn coat-tails!)
            float coatWidth = (z.Archetype == ZombieVisualArchetype.ButcherLumberjack || z.Archetype == ZombieVisualArchetype.BearSkullJuggernaut)
                ? 1.14f
                : (z.Archetype == ZombieVisualArchetype.HollowRibcageSawyer || z.Archetype == ZombieVisualArchetype.AntleredStagWendigo ? 0.90f : 1.0f);
            float tailDrop = (z.Archetype == ZombieVisualArchetype.AntleredStagWendigo) ? 0.34f : 0.20f;

            CreateCustomMeshObject(z.SpinePivot, "TatteredWinterCoat",
                ProceduralHorrorMesh.CreateTatteredCoatTorso(coatWidth, tailDrop, seed),
                Vector3.zero, Vector3.zero, primaryClothMat);

            // Optional protruding human ribcage bones on gaunt Sawyer & Wendigo archetypes!
            if ((z.Archetype == ZombieVisualArchetype.HollowRibcageSawyer || z.Archetype == ZombieVisualArchetype.AntleredStagWendigo)
                && _humanRibcageBonesPrefab != null)
            {
                try
                {
                    var ribs = UnityEngine.Object.Instantiate(_humanRibcageBonesPrefab, z.SpinePivot);
                    StripNonVisualComponents(ribs);
                    ribs.transform.localPosition = new Vector3(0f, 0.27f, 0.09f);
                    ribs.transform.localRotation = Quaternion.Euler(82f, 0f, 0f);
                    NormalizeMeshToSize(ribs, 0.36f);
                }
                catch { }
            }

            // Optional impaled hunting arrows protruding out of the corpse's back & shoulder!
            if ((z.Archetype == ZombieVisualArchetype.ImpaledHoodedDrifter || z.Archetype == ZombieVisualArchetype.TwitchingKnifeCrawler)
                && _arrowVisualTemplate != null)
            {
                TryAttachImpaledArrow(z.SpinePivot, new Vector3(-0.09f, 0.38f, -0.11f), new Vector3(-28f, 165f, 14f));
                if (z.InstanceId % 2 == 0)
                    TryAttachImpaledArrow(z.SpinePivot, new Vector3(0.11f, 0.26f, -0.13f), new Vector3(18f, -155f, -22f));
            }

            // 2. HeadPivot: Seated snugly inside the 0.53m coat collar (Y=0.475) so there is NEVER a floating neck gap!
            z.HeadPivot = CreateJoint(z.SpinePivot, "HeadPivot", new Vector3(0f, 0.475f, 0.055f));
            AttachSkullHoodAndEyes(z, primaryClothMat, secondaryClothMat, seed);

            // 3. Organic Wrinkled Sleeves & Gnarled Frostbitten Claws + Bloody Horror Weapons
            float shoulderX = 0.23f * coatWidth;
            z.LeftArmPivot = CreateJoint(z.SpinePivot, "LeftArmPivot", new Vector3(-shoulderX, 0.44f, 0.04f));
            CreateCustomMeshObject(z.LeftArmPivot, "LeftUpperSleeve",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.075f, 0.066f, 0.058f, 0.30f, seed + 1, false),
                Vector3.zero, Vector3.zero, primaryClothMat);
            z.LeftForearmPivot = CreateJoint(z.LeftArmPivot, "LeftForearmPivot", new Vector3(0f, -0.29f, 0f));
            CreateCustomMeshObject(z.LeftForearmPivot, "LeftLowerSleeve",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.058f, 0.050f, 0.045f, 0.27f, seed + 2, true),
                Vector3.zero, Vector3.zero, primaryClothMat);
            CreateCustomMeshObject(z.LeftForearmPivot, "LeftGnarledClaw", _sharedClawHandMesh,
                new Vector3(0f, -0.26f, 0f), new Vector3(-15f, 0f, 0f), clawMat);

            z.RightArmPivot = CreateJoint(z.SpinePivot, "RightArmPivot", new Vector3(shoulderX, 0.44f, 0.04f));
            CreateCustomMeshObject(z.RightArmPivot, "RightUpperSleeve",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.075f, 0.066f, 0.058f, 0.30f, seed + 3, false),
                Vector3.zero, Vector3.zero, primaryClothMat);
            z.RightForearmPivot = CreateJoint(z.RightArmPivot, "RightForearmPivot", new Vector3(0f, -0.29f, 0f));
            CreateCustomMeshObject(z.RightForearmPivot, "RightLowerSleeve",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.058f, 0.050f, 0.045f, 0.27f, seed + 4, true),
                Vector3.zero, Vector3.zero, primaryClothMat);
            var rightClaw = CreateCustomMeshObject(z.RightForearmPivot, "RightGnarledClaw", _sharedClawHandMesh,
                new Vector3(0f, -0.26f, 0f), new Vector3(-15f, 0f, 0f), clawMat);

            if (z.HasMeleeWeapon)
            {
                AttachHorrorMeleeWeapon(z, rightClaw.transform);
            }

            // 4. Organic Wrinkled Snow-Trousers & Real 3D Combat Boots
            z.LeftLegPivot = CreateJoint(z.BodyRootPivot, "LeftLegPivot", new Vector3(-0.115f, 0.88f, 0f));
            CreateCustomMeshObject(z.LeftLegPivot, "LeftTrouserThigh",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.092f, 0.080f, 0.070f, 0.44f, seed + 5, false),
                Vector3.zero, Vector3.zero, secondaryClothMat);
            z.LeftKneePivot = CreateJoint(z.LeftLegPivot, "LeftKneePivot", new Vector3(0f, -0.43f, 0f));
            CreateCustomMeshObject(z.LeftKneePivot, "LeftTrouserCalf",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.070f, 0.062f, 0.056f, 0.41f, seed + 6, true),
                Vector3.zero, Vector3.zero, secondaryClothMat);
            AttachBootMesh(z.LeftKneePivot, new Vector3(0f, -0.41f, 0.03f), clawMat);

            z.RightLegPivot = CreateJoint(z.BodyRootPivot, "RightLegPivot", new Vector3(0.115f, 0.88f, 0f));
            CreateCustomMeshObject(z.RightLegPivot, "RightTrouserThigh",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.092f, 0.080f, 0.070f, 0.44f, seed + 7, false),
                Vector3.zero, Vector3.zero, secondaryClothMat);
            z.RightKneePivot = CreateJoint(z.RightLegPivot, "RightKneePivot", new Vector3(0f, -0.43f, 0f));
            CreateCustomMeshObject(z.RightKneePivot, "RightTrouserCalf",
                ProceduralHorrorMesh.CreateWrinkledLimbSegment(0.070f, 0.062f, 0.056f, 0.41f, seed + 8, true),
                Vector3.zero, Vector3.zero, secondaryClothMat);
            AttachBootMesh(z.RightKneePivot, new Vector3(0f, -0.41f, 0.03f), clawMat);
        }

        private static void AttachSkullHoodAndEyes(FrozenZombieEntity z, Material hoodMat, Material scarfMat, int seed)
        {
            Vector3 targetHeadCenter = new Vector3(0f, 0.125f, 0.015f);
            Vector3 skullSize = new Vector3(0.18f, 0.22f, 0.21f);

            GameObject skullPrefab = ((z.InstanceId % 2 == 0) && _humanSkullPrefabB != null)
                ? _humanSkullPrefabB
                : _humanSkullPrefabA;

            if (skullPrefab != null)
            {
                try
                {
                    var skull = UnityEngine.Object.Instantiate(skullPrefab, z.HeadPivot);
                    StripNonVisualComponents(skull);
                    skull.transform.localPosition = Vector3.zero;
                    skull.transform.localRotation = Quaternion.identity;
                    NormalizeMeshToSize(skull, 0.215f);
                    ApplyWeatheredFrostBoneTint(skull, new Color(0.54f, 0.56f, 0.57f));

                    // Measure actual bounds in HeadPivot space so eyes & hood NEVER misalign!
                    if (TryGetLocalBounds(z.HeadPivot, skull, out Bounds lb))
                    {
                        Vector3 shift = targetHeadCenter - lb.center;
                        skull.transform.localPosition += shift;
                        skullSize = lb.size;
                    }
                }
                catch { }
            }

            // Tightly fitted deep draped hood wrapping snugly over crown & collar (NO wide sideways umbrella flare!)
            Mesh hoodMesh = ProceduralHorrorMesh.CreateDeepRaggedHood(
                targetHeadCenter + new Vector3(0f, -0.008f, -0.008f),
                Mathf.Clamp(skullSize.x * 0.57f, 0.102f, 0.118f),
                Mathf.Clamp(skullSize.y * 0.62f, 0.128f, 0.146f),
                Mathf.Clamp(skullSize.z * 0.60f, 0.118f, 0.136f),
                seed);
            CreateCustomMeshObject(z.HeadPivot, "DeepRaggedHood", hoodMesh, Vector3.zero, Vector3.zero, hoodMat);

            // Subtle recessed pinpoint embers DEEP inside the skull's actual eye orbits (never floating outside cheeks!)
            bool showFaintSocketEmbers = z.IsAuroraFrenzied
                || z.Archetype == ZombieVisualArchetype.AntleredStagWendigo
                || z.Archetype == ZombieVisualArchetype.BearSkullJuggernaut
                || (z.InstanceId % 2 == 1);

            if (showFaintSocketEmbers && _unlitShader != null)
            {
                Color emberCol = z.IsAuroraFrenzied
                    ? new Color(0.16f, 0.88f, 0.62f)
                    : (z.Archetype == ZombieVisualArchetype.AntleredStagWendigo || z.Archetype == ZombieVisualArchetype.BearSkullJuggernaut
                        ? new Color(0.92f, 0.24f, 0.06f)
                        : new Color(0.45f, 0.72f, 0.78f));

                Material emberMat = new Material(_unlitShader) { color = emberCol };

                float eyeX = Mathf.Clamp(skullSize.x * 0.18f, 0.028f, 0.038f);
                float eyeY = targetHeadCenter.y + skullSize.y * 0.075f;
                float eyeZ = targetHeadCenter.z + skullSize.z * 0.27f;

                var le = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.DestroyImmediate(le.GetComponent<Collider>());
                le.transform.SetParent(z.HeadPivot, false);
                le.transform.localPosition = new Vector3(-eyeX, eyeY, eyeZ);
                le.transform.localScale = Vector3.one * 0.011f; // Tiny pinpoint ember deep inside dark socket!
                z.LeftEyeRenderer = le.GetComponent<Renderer>();
                z.LeftEyeRenderer.sharedMaterial = emberMat;

                var re = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                UnityEngine.Object.DestroyImmediate(re.GetComponent<Collider>());
                re.transform.SetParent(z.HeadPivot, false);
                re.transform.localPosition = new Vector3(eyeX, eyeY, eyeZ);
                re.transform.localScale = Vector3.one * 0.011f;
                z.RightEyeRenderer = re.GetComponent<Renderer>();
                z.RightEyeRenderer.sharedMaterial = emberMat;

                if (z.IsAuroraFrenzied || z.BoneArmorHitsRemaining > 0)
                {
                    var lgo = new GameObject("SubtleSocketRimLight");
                    lgo.transform.SetParent(z.HeadPivot, false);
                    lgo.transform.localPosition = new Vector3(0f, eyeY, eyeZ + 0.06f);
                    var lt = lgo.AddComponent<Light>();
                    lt.type = LightType.Point;
                    lt.color = emberCol;
                    lt.range = 1.35f;
                    lt.intensity = z.IsAuroraFrenzied ? 0.65f : 0.35f;
                    lt.shadows = LightShadows.None;
                    z.EyeGlowLight = lt;
                }
            }

            // Elite Horror Masks: Real TLD Stag Skull + Sculpted 10-Point Jagged Bone Antlers (Wendigo) or Bear Skull (Juggernaut)!
            if (z.Archetype == ZombieVisualArchetype.AntleredStagWendigo)
            {
                try
                {
                    var maskGroup = new GameObject("WendigoSkullAndAntlersGroup");
                    maskGroup.transform.SetParent(z.HeadPivot, false);
                    maskGroup.transform.localPosition = Vector3.zero;

                    if (_stagSkullAntlersPrefab != null)
                    {
                        var stagSkull = UnityEngine.Object.Instantiate(_stagSkullAntlersPrefab, maskGroup.transform);
                        StripNonVisualComponents(stagSkull);
                        stagSkull.transform.localPosition = Vector3.zero;
                        // Pitch snout forward (+Z) and scale to realistic 0.26m animal skull size (NOT 0.78m vertical pillar!)
                        stagSkull.transform.localRotation = Quaternion.Euler(68f, 0f, 0f);
                        NormalizeMeshToSize(stagSkull, 0.26f);
                        ApplyWeatheredFrostBoneTint(stagSkull, new Color(0.58f, 0.56f, 0.52f));
                        if (TryGetLocalBounds(z.HeadPivot, stagSkull, out Bounds sb))
                        {
                            Vector3 desired = targetHeadCenter + new Vector3(0f, 0.01f, 0.075f);
                            stagSkull.transform.localPosition += (desired - sb.center);
                        }
                    }

                    if (_sharedWendigoAntlerMesh != null)
                    {
                        CreateCustomMeshObject(maskGroup.transform, "WendigoBranchingAntlers",
                            _sharedWendigoAntlerMesh,
                            targetHeadCenter + new Vector3(0f, 0.065f, 0.01f),
                            Vector3.zero,
                            _weatheredAntlerBoneMaterial ?? hoodMat);
                    }

                    z.BoneMaskObject = maskGroup;
                }
                catch { }
            }
            else if (z.Archetype == ZombieVisualArchetype.BearSkullJuggernaut && _bearSkullPrefab != null)
            {
                try
                {
                    var bearMask = UnityEngine.Object.Instantiate(_bearSkullPrefab, z.HeadPivot);
                    StripNonVisualComponents(bearMask);
                    bearMask.transform.localPosition = Vector3.zero;
                    bearMask.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                    NormalizeMeshToSize(bearMask, 0.31f);
                    ApplyWeatheredFrostBoneTint(bearMask, new Color(0.55f, 0.54f, 0.50f));
                    if (TryGetLocalBounds(z.HeadPivot, bearMask, out Bounds bb))
                    {
                        Vector3 desired = targetHeadCenter + new Vector3(0f, 0.02f, 0.065f);
                        bearMask.transform.localPosition += (desired - bb.center);
                    }
                    z.BoneMaskObject = bearMask;
                }
                catch { }
            }
        }

        private static void AttachHorrorMeleeWeapon(FrozenZombieEntity z, Transform handParent)
        {
            GameObject weaponPrefab = null;
            float targetSize = 0.44f;

            switch (z.Archetype)
            {
                case ZombieVisualArchetype.TwitchingKnifeCrawler:
                    weaponPrefab = _bloodyKnifePrefab ?? _bloodyHatchetPrefab;
                    targetSize = 0.32f;
                    break;

                case ZombieVisualArchetype.HollowRibcageSawyer:
                    weaponPrefab = _bloodyHacksawPrefab ?? _bloodyImprovisedHatchetPrefab;
                    targetSize = 0.46f;
                    break;

                case ZombieVisualArchetype.AntleredStagWendigo:
                case ZombieVisualArchetype.BearSkullJuggernaut:
                    weaponPrefab = _bloodyImprovisedHatchetPrefab ?? _bloodyHatchetPrefab;
                    targetSize = 0.52f;
                    break;

                default:
                    weaponPrefab = (z.InstanceId % 2 == 0 && _bloodyHatchetPrefab != null)
                        ? _bloodyHatchetPrefab
                        : (_bloodyImprovisedHatchetPrefab ?? _bloodyHacksawPrefab);
                    targetSize = 0.46f;
                    break;
            }

            if (weaponPrefab == null) return;

            try
            {
                var wep = UnityEngine.Object.Instantiate(weaponPrefab, handParent);
                StripNonVisualComponents(wep);
                wep.transform.localPosition = new Vector3(0f, -0.08f, 0.14f);
                wep.transform.localRotation = Quaternion.Euler(78f, 0f, 0f);
                NormalizeMeshToSize(wep, targetSize);
            }
            catch { }
        }

        private static void TryAttachImpaledArrow(Transform spineParent, Vector3 localPos, Vector3 localEuler)
        {
            try
            {
                var arr = UnityEngine.Object.Instantiate(_arrowVisualTemplate, spineParent);
                arr.SetActive(true);
                arr.transform.localPosition = localPos;
                arr.transform.localRotation = Quaternion.Euler(localEuler);
                NormalizeMeshToSize(arr, 0.62f);
            }
            catch { }
        }

        private static void AttachBootMesh(Transform kneeParent, Vector3 localPos, Material fallbackMat)
        {
            if (_bootVisualTemplate != null)
            {
                try
                {
                    var boot = UnityEngine.Object.Instantiate(_bootVisualTemplate, kneeParent);
                    boot.SetActive(true);
                    boot.transform.localPosition = localPos;
                    boot.transform.localRotation = Quaternion.identity;
                    NormalizeMeshToSize(boot, 0.25f);
                    return;
                }
                catch { }
            }

            var fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            UnityEngine.Object.DestroyImmediate(fallback.GetComponent<Collider>());
            fallback.transform.SetParent(kneeParent, false);
            fallback.transform.localPosition = localPos;
            fallback.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            fallback.transform.localScale = new Vector3(0.11f, 0.13f, 0.10f);
            if (fallbackMat != null) fallback.GetComponent<Renderer>().sharedMaterial = fallbackMat;
        }

        private static GameObject CreateCustomMeshObject(Transform parent, string name, Mesh mesh,
            Vector3 localPos, Vector3 localEuler, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);

            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            if (mat != null) mr.sharedMaterial = mat;
            return go;
        }

        private static bool TryGetLocalBounds(Transform referenceRoot, GameObject target, out Bounds localBounds)
        {
            localBounds = default;
            var renderers = target.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return false;

            bool hasAny = false;
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);

            for (int i = 0; i < renderers.Length; i++)
            {
                Bounds wb = renderers[i].bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                for (int dx = -1; dx <= 1; dx += 2)
                {
                    for (int dy = -1; dy <= 1; dy += 2)
                    {
                        for (int dz = -1; dz <= 1; dz += 2)
                        {
                            Vector3 lp = referenceRoot.InverseTransformPoint(c + new Vector3(e.x * dx, e.y * dy, e.z * dz));
                            min = Vector3.Min(min, lp);
                            max = Vector3.Max(max, lp);
                            hasAny = true;
                        }
                    }
                }
            }

            if (!hasAny) return false;
            localBounds = new Bounds((min + max) * 0.5f, max - min);
            return true;
        }

        private static void ApplyWeatheredFrostBoneTint(GameObject go, Color frostTint)
        {
            if (go == null) return;
            try
            {
                var renderers = go.GetComponentsInChildren<Renderer>(true);
                if (renderers == null) return;
                for (int i = 0; i < renderers.Length; i++)
                {
                    var r = renderers[i];
                    if (r == null || r.sharedMaterial == null) continue;
                    var matClone = new Material(r.sharedMaterial);
                    if (matClone.HasProperty("_Color"))
                        matClone.SetColor("_Color", frostTint);
                    if (matClone.HasProperty("_BaseColor"))
                        matClone.SetColor("_BaseColor", frostTint);
                    r.sharedMaterial = matClone;
                }
            }
            catch { }
        }

        private static void StripNonVisualComponents(GameObject go)
        {
            var cols = go.GetComponentsInChildren<Collider>(true);
            if (cols != null)
                for (int i = 0; i < cols.Length; i++)
                    if (cols[i] != null) UnityEngine.Object.DestroyImmediate(cols[i]);

            var rbs = go.GetComponentsInChildren<Rigidbody>(true);
            if (rbs != null)
                for (int i = 0; i < rbs.Length; i++)
                    if (rbs[i] != null) UnityEngine.Object.DestroyImmediate(rbs[i]);
        }

        private static void NormalizeMeshToSize(GameObject go, float targetMaxDimension)
        {
            var renderers = go.GetComponentsInChildren<Renderer>(true);
            if (renderers == null || renderers.Length == 0) return;

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);

            float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (maxDim > 0.001f)
            {
                float factor = targetMaxDimension / maxDim;
                go.transform.localScale = go.transform.localScale * factor;
            }
        }

        private static Transform CreateJoint(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void SetupHitboxColliders(FrozenZombieEntity z)
        {
            var bodyGo = new GameObject("HordeZombie_BodyHitbox");
            bodyGo.layer = 0;
            bodyGo.transform.SetParent(z.BodyRootPivot, false);
            bodyGo.transform.localPosition = new Vector3(0f, 0.72f, 0f);
            var bodyCol = bodyGo.AddComponent<CapsuleCollider>();
            bodyCol.radius = 0.25f;
            bodyCol.height = 1.38f;
            bodyCol.direction = 1;
            z.BodyCollider = bodyCol;
            _colliderToZombie[bodyCol.Pointer] = z;

            // Realistic tight skull hitbox (0.145m radius) attached to HeadPivot so headshots require crisp aim!
            var headGo = new GameObject("HordeZombie_HeadHitbox");
            headGo.layer = 0;
            headGo.transform.SetParent(z.HeadPivot, false);
            headGo.transform.localPosition = new Vector3(0f, 0.125f, 0.015f);
            var headCol = headGo.AddComponent<SphereCollider>();
            headCol.radius = 0.145f;
            z.HeadCollider = headCol;
            _colliderToZombie[headCol.Pointer] = z;
        }

        private static void SetupNavMeshAgent(FrozenZombieEntity z, Vector3 spawnPos, Vector3 playerPos)
        {
            try
            {
                var agent = z.Root.AddComponent<NavMeshAgent>();
                if (_hasWildlifeAgentType)
                    agent.agentTypeID = _wildlifeAgentTypeId;

                agent.radius = 0.36f;
                agent.height = 1.80f;
                agent.speed = z.BaseMoveSpeed;
                agent.angularSpeed = 260f;
                agent.acceleration = 11f;
                agent.stoppingDistance = 1.45f;
                agent.autoBraking = false;

                if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 12f, NavMesh.AllAreas))
                {
                    agent.Warp(hit.position);
                }

                if (agent.isOnNavMesh)
                {
                    agent.SetDestination(playerPos);
                }
                z.Agent = agent;
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Walker NavMeshAgent setup fallback: {ex.Message}");
            }
        }

        public static bool TryFindZombieByCollider(Collider col, out FrozenZombieEntity zombie, out bool isHeadshot)
        {
            zombie = null;
            isHeadshot = false;
            if (col == null) return false;

            if (_colliderToZombie.TryGetValue(col.Pointer, out zombie) && zombie != null && !zombie.IsDead)
            {
                isHeadshot = (zombie.HeadCollider != null && col.Pointer == zombie.HeadCollider.Pointer)
                    || col.name.IndexOf("Head", StringComparison.OrdinalIgnoreCase) >= 0;
                return true;
            }
            return false;
        }

        public static void ApplyWeaponDamage(FrozenZombieEntity z, float baseDamage, bool isHeadshot, Vector3 hitPoint, string weaponLabelRu)
        {
            if (z == null || z.IsDead || z.Root == null) return;

            z.AttackWindupTimer = 0f;
            if (SignalBonfireManager.TryFindLitFire(z.Position, HordeRules.RingRadius, out _)) baseDamage *= HordeRules.RingUndeadDamageTaken;

            // Stag-Skull Wendigo & Bear-Skull Juggernaut Bone Mask Armor: 1st headshot shatters the bone skull mask!
            if (isHeadshot && z.BoneArmorHitsRemaining > 0)
            {
                z.BoneArmorHitsRemaining--;
                z.CurrentHp -= baseDamage * 1.15f;
                z.StaggerTimer = 0.85f;
                PlayHorrorAudioEvent(z, "Play_BoneCrack");
                AchievementManager.Unlock(AchievementId.ShatteredCrown);

                if (z.BoneMaskObject != null)
                {
                    z.BoneMaskObject.SetActive(false);
                }

                PushZombieBackward(z, 0.55f);

                if (z.CurrentHp <= 0f)
                {
                    KillZombie(z, wasHeadshot: true, weaponLabelRu);
                }
                else
                {
                    WaveDirector.Announce($"КОСТЯНАЯ МАСКА РАСКОЛОТА ({weaponLabelRu})! Добивайте монстра вторым выстрелом!", 2.8f);
                }
                return;
            }

            float finalDamage = isHeadshot ? (baseDamage * 2.85f) : baseDamage;
            z.CurrentHp -= finalDamage;
            z.StaggerTimer = isHeadshot ? 0.65f : 0.42f;

            // Pure frozen-corpse & bone impact audio — ZERO wolf or cougar sound effects!
            if (isHeadshot)
            {
                PlayHorrorAudioEvent(z, "Play_BoneCrack");
            }
            else
            {
                PlayHorrorAudioEvent(z, "Play_KnockdownHit");
            }

            PushZombieBackward(z, isHeadshot ? 0.42f : 0.22f);

            if (z.CurrentHp <= 0f)
            {
                KillZombie(z, isHeadshot, weaponLabelRu);
            }
            else if (isHeadshot)
            {
                int hpPct = Mathf.Clamp(Mathf.RoundToInt((z.CurrentHp / z.MaxHp) * 100f), 1, 99);
                WaveDirector.Announce($"КРИТИЧЕСКИЙ ХЕДШОТ! {GetArchetypeDisplayNameRu(z)} ранен (ОЗ: {hpPct}%)", 2.0f);
            }
        }

        private static void PushZombieBackward(FrozenZombieEntity z, float pushMeters)
        {
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null || z?.Root == null) return;

            Vector3 pushDir = Vector3.ProjectOnPlane(z.Root.transform.position - pt.position, Vector3.up).normalized;
            if (pushDir.sqrMagnitude > 0.01f)
            {
                if (z.Agent != null && z.Agent.enabled && z.Agent.isOnNavMesh)
                    z.Agent.Move(pushDir * pushMeters);
                else
                    z.Root.transform.position = LootCacheManager.SnapToGroundIgnoringDynamic(z.Root.transform.position + pushDir * pushMeters);
            }
        }

        public static void ApplyExplosionDamageInRadius(Vector3 blastCenter, float radius, float maxDamage)
        {
            for (int i = ActiveZombies.Count - 1; i >= 0; i--)
            {
                var z = ActiveZombies[i];
                if (z == null || z.IsDead || z.Root == null) continue;

                float d = Vector3.Distance(blastCenter, z.Root.transform.position);
                if (d <= radius)
                {
                    float falloff = Mathf.Clamp01(1f - (d / Mathf.Max(0.5f, radius)) * 0.65f);
                    z.BoneArmorHitsRemaining = 0;
                    ApplyWeaponDamage(z, maxDamage * falloff, isHeadshot: d < 2.2f, z.Root.transform.position + Vector3.up, "Взрыв гранаты");
                }
            }
        }

        public static string GetArchetypeDisplayNameRu(FrozenZombieEntity z)
        {
            if (z == null) return "Замёрзший мертвец";
            switch (z.Archetype)
            {
                case ZombieVisualArchetype.ImpaledHoodedDrifter: return "Пронзённый стрелами мертвец";
                case ZombieVisualArchetype.TwitchingKnifeCrawler: return "Скрюченный бегун с ножом";
                case ZombieVisualArchetype.HollowRibcageSawyer: return "Иссохший мертвец с пилой";
                case ZombieVisualArchetype.ButcherLumberjack: return "Обезумевший лесоруб";
                case ZombieVisualArchetype.AntleredStagWendigo: return "Вендиго в оленьем черепе";
                case ZombieVisualArchetype.BearSkullJuggernaut: return "Исполин в медвежьем черепе";
                default: return WaveDefinitions.GetPredatorNameRu(z.Kind);
            }
        }

        private static void KillZombie(FrozenZombieEntity z, bool wasHeadshot, string weaponLabelRu)
        {
            z.IsDead = true;
            z.CurrentHp = 0f;
            z.DeathTime = Time.time;

            if (z.Agent != null)
            {
                try
                {
                    if (z.Agent.isOnNavMesh) z.Agent.isStopped = true;
                    z.Agent.enabled = false;
                }
                catch { }
            }

            if (z.HeadCollider != null)
            {
                _colliderToZombie.Remove(z.HeadCollider.Pointer);
                z.HeadCollider.enabled = false;
            }
            if (z.BodyCollider != null)
            {
                _colliderToZombie.Remove(z.BodyCollider.Pointer);
                z.BodyCollider.enabled = false;
            }

            if (z.EyeGlowLight != null) z.EyeGlowLight.enabled = false;
            if (z.LeftEyeRenderer != null) z.LeftEyeRenderer.enabled = false;
            if (z.RightEyeRenderer != null) z.RightEyeRenderer.enabled = false;

            PlayHorrorAudioEvent(z, "Play_BodyfallLarge");

            if (wasHeadshot)
            {
                float killDist = 0f;
                Transform pt = GameManager.GetPlayerTransform();
                if (pt != null && z.Root != null)
                    killDist = Vector3.Distance(pt.position, z.Root.transform.position);

                AchievementManager.OnZombieHeadshotKill(killDist, weaponLabelRu);
                WaveDirector.Announce($"ХЕДШОТ ({weaponLabelRu})! {GetArchetypeDisplayNameRu(z)} рухнул в снег!", 2.5f);
            }
        }

        public static void SetAllZombiesPaused(bool paused)
        {
            for (int i = 0; i < ActiveZombies.Count; i++)
            {
                var z = ActiveZombies[i];
                if (z == null || z.IsDead || z.Agent == null) continue;
                try
                {
                    if (z.Agent.enabled && z.Agent.isOnNavMesh)
                        z.Agent.isStopped = paused;
                }
                catch { }
            }
        }

        public static void UpdateAllZombies(float dt, bool holdForTimeLapse)
        {
            Transform playerTr = GameManager.GetPlayerTransform();
            Vector3 playerPos = playerTr != null ? playerTr.position : Vector3.zero;

            for (int i = ActiveZombies.Count - 1; i >= 0; i--)
            {
                var z = ActiveZombies[i];
                if (z == null || z.Root == null)
                {
                    ActiveZombies.RemoveAt(i);
                    continue;
                }

                if (z.IsDead)
                {
                    float elapsedDead = Time.time - z.DeathTime;
                    float maxCorpseLinger = SignalBonfireManager.IsNearAnySignalBonfire(z.Root.transform.position, 2.8f) ? 3.5f : 12.0f;
                    if (z.BodyRootPivot != null && elapsedDead < 0.6f)
                    {
                        float t = Mathf.Clamp01(elapsedDead / 0.42f);
                        float collapsePitch = Mathf.Lerp(0f, -88f, t * t);
                        float sideRoll = (z.InstanceId % 2 == 0 ? 15f : -15f) * t;
                        z.BodyRootPivot.localRotation = Quaternion.Euler(collapsePitch, 0f, sideRoll);
                    }
                    else if (elapsedDead > maxCorpseLinger)
                    {
                        UnityEngine.Object.Destroy(z.Root);
                        ActiveZombies.RemoveAt(i);
                    }
                    continue;
                }

                if (holdForTimeLapse)
                {
                    if (z.Agent != null && z.Agent.enabled && z.Agent.isOnNavMesh)
                        z.Agent.isStopped = true;

                    // If player is locked in a Wolf/Cougar struggle cutscene, keep walkers >= 3.8m back so they don't stand on top of the player!
                    if (playerTr != null && WaveDirector.IsPlayerInStruggleOrRecoveryGrace())
                    {
                        float sDist = Vector3.Distance(z.Root.transform.position, playerPos);
                        if (sDist < 3.8f)
                        {
                            PushZombieBackward(z, (3.8f - sDist) * Mathf.Clamp01(dt * 4f));
                        }
                    }

                    z.LastProgressCheckTime = Time.time;
                    continue;
                }

                if (playerTr == null) continue;

                UpdateLivingZombieMovementAndAttack(z, playerTr, playerPos, dt);
                AnimateLivingZombieJoints(z, dt);
            }
        }

        private static float _nextUndeadVoice;

        private static void UpdateLivingZombieMovementAndAttack(FrozenZombieEntity z, Transform playerTr, Vector3 playerPos, float dt)
        {
            if (z.StaggerTimer > 0f)
                z.StaggerTimer = Mathf.Max(0f, z.StaggerTimer - dt);

            if (z.AttackCooldownTimer > 0f)
                z.AttackCooldownTimer = Mathf.Max(0f, z.AttackCooldownTimer - dt);

            Vector3 zPos = z.Root.transform.position;
            float dist = Vector3.Distance(zPos, playerPos);

            float speedMult = 1.0f;
            if (z.StaggerTimer > 0f)
            {
                speedMult = 0.16f;
            }
            else if (z.IsErraticSprinter)
            {
                // Unsettling horror burst-sprint rhythm: sudden rapid darting followed by eerie twitch-hesitation!
                float burstWave = Mathf.Sin(Time.time * 2.8f + z.HeadTwitchSeed);
                speedMult = burstWave > -0.35f ? 1.25f : 0.45f;
            }
            else if (dist < 7.5f && z.AttackWindupTimer <= 0f)
            {
                speedMult = 1.20f;
            }

            if (!z.IsAuroraFrenzied)
            {
                try
                {
                    var fm = GameManager.GetFireManagerComponent();
                    if (fm != null && fm.GetDistanceToClosestFire(zPos) < 3.5f)
                        speedMult *= 0.68f;
                    else if (SignalBonfireManager.TryFindLitFire(zPos, HordeRules.RingRadius, out _))
                        speedMult *= HordeRules.RingUndeadSpeed;
                }
                catch { }
            }

            float targetSpeed = z.BaseMoveSpeed * speedMult;

            // Compute pursuit destination (with eerie lateral zig-zag weave for TwitchingKnifeCrawlers at 4-22m range!)
            Vector3 navTarget = playerPos;
            if (z.IsErraticSprinter && dist > 3.5f && dist < 24f)
            {
                Vector3 toPlayer = Vector3.ProjectOnPlane(playerPos - zPos, Vector3.up).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, toPlayer);
                float weave = Mathf.Sin(Time.time * 2.4f + z.HeadTwitchSeed) * Mathf.Clamp(dist * 0.16f, 0.5f, 2.4f);
                navTarget = playerPos + side * weave;
            }

            bool movedByNavMesh = false;
            if (z.Agent != null && z.Agent.enabled && z.Agent.isOnNavMesh)
            {
                movedByNavMesh = true;
                z.Agent.isStopped = (dist <= 1.48f);
                z.Agent.speed = targetSpeed;

                if (Time.time >= z.NextDestRefreshTime)
                {
                    z.NextDestRefreshTime = Time.time + 0.38f;
                    z.Agent.SetDestination(navTarget);
                }
            }

            if (!movedByNavMesh && dist > 1.48f)
            {
                Vector3 dir = Vector3.ProjectOnPlane(navTarget - zPos, Vector3.up).normalized;
                if (dir.sqrMagnitude > 0.01f)
                {
                    Vector3 next = LootCacheManager.SnapToGroundIgnoringDynamic(zPos + dir * (targetSpeed * dt));
                    z.Root.transform.position = next;
                    z.Root.transform.rotation = Quaternion.Slerp(z.Root.transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
                }
            }
            else if (dist < 5.5f)
            {
                Vector3 dir = Vector3.ProjectOnPlane(playerPos - zPos, Vector3.up);
                if (dir.sqrMagnitude > 0.01f)
                {
                    z.Root.transform.rotation = Quaternion.Slerp(z.Root.transform.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), dt * 8f);
                }
            }

            // Anti-stuck ONLY when genuinely immobile for 18s far away — NEVER warp in front of the player!
            if (Time.time - z.LastProgressCheckTime > 18f)
            {
                float moved = Vector3.Distance(z.Root.transform.position, z.LastProgressPos);
                z.LastProgressPos = z.Root.transform.position;
                z.LastProgressCheckTime = Time.time;

                if (dist > 82f && moved < 1.0f)
                {
                    Vector3 camFwd = Vector3.ProjectOnPlane(playerTr.forward, Vector3.up);
                    try
                    {
                        var cam = GameManager.GetMainCamera();
                        if (cam != null) camFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
                    }
                    catch { }

                    float rearBase = camFwd.sqrMagnitude > 0.01f
                        ? Mathf.Atan2(camFwd.z, camFwd.x) + Mathf.PI
                        : UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                    float ang = rearBase + UnityEngine.Random.Range(-0.60f, 0.60f);
                    float farDist = UnityEngine.Random.Range(74f, 92f);
                    Vector3 flank = LootCacheManager.FindTrueTerrainGround(playerPos + new Vector3(Mathf.Cos(ang) * farDist, 3f, Mathf.Sin(ang) * farDist));
                    if (z.Agent != null && z.Agent.enabled && z.Agent.isOnNavMesh)
                        z.Agent.Warp(flank);
                    else
                        z.Root.transform.position = flank;
                }
            }

            // Хруст льда выдаёт подходящего мертвеца. Все звуки мертвецов обязаны быть короткими:
            // «Play_Bones» и «Play_Harvesting*» в игре бесконечные и сами не замолкают.
            if (Time.time >= z.NextGroanTime && Time.time >= _nextUndeadVoice && dist < 28f)
            {
                z.NextGroanTime = Time.time + UnityEngine.Random.Range(10f, 18f);
                _nextUndeadVoice = Time.time + 5f;
                PlayHorrorAudioEvent(z, "Play_IceCrackingDistant");
            }

            // Melee Windup & Slash
            if (z.AttackWindupTimer > 0f)
            {
                z.AttackWindupTimer += dt;
                if (!z.AttackStrikeDelivered && z.AttackWindupTimer >= 0.40f)
                {
                    z.AttackStrikeDelivered = true;
                    if (dist <= 2.25f && !WaveDirector.IsAnyPauseActive)
                    {
                        InflictZombieMeleeHitOnPlayer(z);
                    }
                }
                if (z.AttackWindupTimer >= 0.78f)
                {
                    z.AttackWindupTimer = 0f;
                    z.AttackStrikeDelivered = false;
                    z.AttackCooldownTimer = 1.30f;
                }
            }
            else if (dist <= 1.95f && z.AttackCooldownTimer <= 0f && z.StaggerTimer <= 0f)
            {
                z.AttackWindupTimer = 0.01f;
                PlayHorrorAudioEvent(z, "Play_TorchSwing"); // замах слышно: можно отскочить
                z.AttackStrikeDelivered = false;
            }
        }

        private static void InflictZombieMeleeHitOnPlayer(FrozenZombieEntity z)
        {
            try
            {
                bool weak = SignalBonfireManager.TryFindLitFire(z.Position, HordeRules.RingRadius, out _);
                // Use DamageSource.Unspecified + visceral bone/cloth hit sounds (NEVER DamageSource.Wolf or Play_FP_Struggle_Wolf_*)!
                GameManager.GetConditionComponent()?.AddHealth(-z.MeleeDamage * HordeRules.DamageScale(RunMode.Difficulty) * (weak ? HordeRules.RingUndeadDamageDealt : 1f), DamageSource.Unspecified, true);
                GameManager.GetFreezingComponent()?.AddFreezing(6.5f);

                var cam = GameManager.GetVpFPSCamera();
                if (cam != null)
                {
                    cam.AddForce2(new Vector3(UnityEngine.Random.Range(-2.1f, 2.1f), -2.6f, -1.8f));
                    cam.AddRollForce(UnityEngine.Random.Range(-9f, 9f));
                }

                GameAudioManager.PlaySound("Play_BodyHitHeavy", GameManager.GetPlayerObject());
            }
            catch { }
        }

        private static void AnimateLivingZombieJoints(FrozenZombieEntity z, float dt)
        {
            float currentSpeed = (z.Agent != null && z.Agent.enabled && z.Agent.isOnNavMesh)
                ? z.Agent.velocity.magnitude
                : z.BaseMoveSpeed;

            float moveFactor = Mathf.Clamp01(currentSpeed / Mathf.Max(0.5f, z.BaseMoveSpeed));
            z.WalkPhase += dt * (2.5f + currentSpeed * 2.0f);

            float s = Mathf.Sin(z.WalkPhase);
            float c = Mathf.Cos(z.WalkPhase);

            // Asymmetric dragging-leg undead gait
            float leftHipPitch = s * 33f * moveFactor;
            float rightHipPitch = -s * (24f * (1f - z.LimpAsymmetry * 0.48f)) * moveFactor + (8f * z.LimpAsymmetry * moveFactor);
            float leftKneeBend = Mathf.Max(0f, -c) * 36f * moveFactor + 7f;
            float rightKneeBend = Mathf.Max(0f, c) * (22f * (1f - z.LimpAsymmetry * 0.35f)) * moveFactor + 15f;

            if (z.LeftLegPivot != null) z.LeftLegPivot.localRotation = Quaternion.Euler(leftHipPitch, 0f, -2f);
            if (z.RightLegPivot != null) z.RightLegPivot.localRotation = Quaternion.Euler(rightHipPitch, 0f, 3f);
            if (z.LeftKneePivot != null) z.LeftKneePivot.localRotation = Quaternion.Euler(leftKneeBend, 0f, 0f);
            if (z.RightKneePivot != null) z.RightKneePivot.localRotation = Quaternion.Euler(rightKneeBend, 0f, 0f);

            // Hunched crooked torso + violent backward recoil when shot!
            float staggerSnap = (z.StaggerTimer > 0f) ? (-36f * (z.StaggerTimer / 0.6f)) : 0f;
            float spinePitch = z.BaseHunchPitch + Mathf.Sin(z.WalkPhase * 2f) * 5.0f * moveFactor + staggerSnap;
            float crookedLean = (z.InstanceId % 2 == 0 ? 1f : -1f) * (5.5f * z.LimpAsymmetry);
            float spineRoll = crookedLean + c * 8.5f * moveFactor;
            float spineYaw = s * 7.0f * moveFactor;
            if (z.SpinePivot != null)
                z.SpinePivot.localRotation = Quaternion.Euler(spinePitch, spineYaw, spineRoll);

            if (z.PelvisPivot != null)
            {
                float crouchDrop = z.IsErraticSprinter ? 0.08f : 0f;
                float bobY = (0.89f - crouchDrop) - Mathf.Abs(s) * 0.055f * moveFactor;
                z.PelvisPivot.localPosition = new Vector3(0f, bobY, 0f);
            }

            // Unsettling horror head spasms & broken-neck tilt
            if (z.HeadPivot != null)
            {
                float brokenNeckBase = (z.InstanceId % 2 == 0 ? 13f : -14f);
                float spasm = (Mathf.Sin(Time.time * 17.3f + z.HeadTwitchSeed) > 0.89f)
                    ? UnityEngine.Random.Range(-18f, 18f)
                    : 0f;
                float twitchTilt = brokenNeckBase + Mathf.Sin(Time.time * 2.9f + z.HeadTwitchSeed) * 7f + spasm;
                // Counter-pitch head upward so eyes still stare forward at the player despite hunched spine!
                float headPitch = -z.BaseHunchPitch * 0.65f + Mathf.Cos(Time.time * 2.2f + z.HeadTwitchSeed) * 5f;
                z.HeadPivot.localRotation = Quaternion.Euler(headPitch, -spineYaw * 0.65f, twitchTilt);
            }

            // Arms: crooked clawing reach / dragging heavy weapon at side -> terrifying overhead cleave at < 2m!
            if (z.LeftArmPivot != null && z.RightArmPivot != null)
            {
                float leftReach = -62f + (-s * 16f * moveFactor);
                z.LeftArmPivot.localRotation = Quaternion.Euler(leftReach, 10f, -8f);
                if (z.LeftForearmPivot != null)
                    z.LeftForearmPivot.localRotation = Quaternion.Euler(-24f, 0f, 0f);

                if (z.AttackWindupTimer > 0f)
                {
                    float rightPitch = z.AttackWindupTimer < 0.38f
                        ? Mathf.Lerp(-55f, -152f, z.AttackWindupTimer / 0.38f)
                        : Mathf.Lerp(-152f, -12f, Mathf.Clamp01((z.AttackWindupTimer - 0.38f) / 0.20f));
                    z.RightArmPivot.localRotation = Quaternion.Euler(rightPitch, -8f, 8f);
                    if (z.RightForearmPivot != null)
                        z.RightForearmPivot.localRotation = Quaternion.Euler(-26f, 0f, 0f);
                }
                else
                {
                    // Butcher/Wendigo drags heavy bloody axe lower at side (-36 deg) while stalkers reach forward (-72 deg)
                    bool dragLowWeapon = z.Archetype == ZombieVisualArchetype.ButcherLumberjack
                                      || z.Archetype == ZombieVisualArchetype.BearSkullJuggernaut;
                    float baseRightPitch = dragLowWeapon ? -34f : -72f;
                    float rightReach = baseRightPitch + (s * 16f * moveFactor);
                    z.RightArmPivot.localRotation = Quaternion.Euler(rightReach, -6f, 8f);
                    if (z.RightForearmPivot != null)
                        z.RightForearmPivot.localRotation = Quaternion.Euler(dragLowWeapon ? -34f : -22f, 0f, 0f);
                }
            }
        }

        private static void PlayHorrorAudioEvent(FrozenZombieEntity z, string wwiseEventName)
        {
            if (z?.Root == null || string.IsNullOrEmpty(wwiseEventName)) return;
            try
            {
                GameAudioManager.Play3DSound(wwiseEventName, z.Root);
            }
            catch { }
        }

        public static void ClearAllZombies()
        {
            _colliderToZombie.Clear();
            for (int i = ActiveZombies.Count - 1; i >= 0; i--)
            {
                var z = ActiveZombies[i];
                if (z?.Root != null)
                {
                    UnityEngine.Object.Destroy(z.Root);
                }
            }
            ActiveZombies.Clear();
        }
    }
}
