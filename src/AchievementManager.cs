using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Il2Cpp;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

namespace CoastalHordeSurvival
{
    public enum AchievementId
    {
        FirstBlood = 0,
        Firekeeper = 1,
        FlareRunner = 2,
        HalfwayBeacons = 3,
        AllTwelveBeacons = 4,
        UndeadHeadhunter = 5,
        ShatteredCrown = 6,
        LongshotSniper = 7,
        DeadeyeStreak = 8,
        SilentArcher = 9,
        TitanSlayer = 10,
        CougarHunter = 11,
        AuroraVictor = 12,
        HolidayHomecoming = 13
    }

    public class AchievementSpec
    {
        public AchievementId Id;
        public string Key;
        public string TitleRu;
        public string DescriptionRu;

        public AchievementSpec(AchievementId id, string key, string titleRu, string descRu)
        {
            Id = id;
            Key = key;
            TitleRu = titleRu;
            DescriptionRu = descRu;
        }
    }

    public class AchievementSaveData
    {
        public List<string> UnlockedKeys { get; set; } = new List<string>();
        public int LifetimeKills { get; set; } = 0;
        public int LifetimeBonfiresLit { get; set; } = 0;
        public int LifetimeVictories { get; set; } = 0;
    }

    /// <summary>
    /// Persistent In-Game Achievement System ("Достижения Операции") with animated golden TLD toast cards,
    /// authentic 'Play_FeatUnlocked' audio stinger, tactical micro-rewards, and an F3 showcase panel!
    /// </summary>
    public static class AchievementManager
    {
        public static readonly List<AchievementSpec> AllSpecs = new List<AchievementSpec>
        {
            new AchievementSpec(AchievementId.FirstBlood,        "first_blood",        "Первая кровь на шоссе",     "Уничтожить первую угрозу в режиме обороны"),
            new AchievementSpec(AchievementId.Firekeeper,        "firekeeper",         "Хранитель огня",            "Зажечь первый Сигнальный костёр спасения"),
            new AchievementSpec(AchievementId.FlareRunner,       "flare_runner",       "Пламя на бегу",             "Зажечь Сигнальный костёр горящим фаером прямо во время боя с волной"),
            new AchievementSpec(AchievementId.HalfwayBeacons,    "halfway_beacons",    "Экватор операции",          "Зажечь 6 Сигнальных костров за один забег"),
            new AchievementSpec(AchievementId.AllTwelveBeacons,  "all_twelve_beacons", "Двенадцать маяков",         "Зажечь все 12 Сигнальных костров (тяжёлая сложность)"),
            new AchievementSpec(AchievementId.UndeadHeadhunter,  "undead_headhunter",  "Упокоитель мерзлоты",       "Сразить восставшего мертвеца точным выстрелом в голову"),
            new AchievementSpec(AchievementId.ShatteredCrown,    "shattered_crown",    "Расколотая корона",         "Разбить рогатый череп Вендиго или медвежью маску Исполина"),
            new AchievementSpec(AchievementId.LongshotSniper,    "longshot_sniper",    "Снайпер ледяного залива",   "Уложить мертвеца или Вендиго хедшотом с дистанции свыше 35 м"),
            new AchievementSpec(AchievementId.DeadeyeStreak,     "deadeye_streak",     "Пять черепов",              "Сделать 5 хедшотов по нежити в течение одного забега"),
            new AchievementSpec(AchievementId.SilentArcher,      "silent_archer",      "Бесшумный лучник",          "Уничтожить 5 угроз из охотничьего или спортивного лука за забег"),
            new AchievementSpec(AchievementId.TitanSlayer,       "titan_slayer",       "Гроза гигантов",            "Одолеть медведя гризли или сохатого лося в штормовой волне"),
            new AchievementSpec(AchievementId.CougarHunter,      "cougar_hunter",      "Охотник на тень пурги",     "Уничтожить пуму на Прибрежном шоссе"),
            new AchievementSpec(AchievementId.AuroraVictor,      "aurora_victor",      "Триумф под Авророй",        "Отразить Финальный штурм орды Полярной Авроры"),
            new AchievementSpec(AchievementId.HolidayHomecoming, "holiday_homecoming", "С Новым годом, Куонсет!",   "Победить в операции, добравшись до праздничного Гаража «Куонсет»")
        };

        private static readonly HashSet<string> _unlockedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<AchievementSpec> _toastQueue = new Queue<AchievementSpec>();
        private static AchievementSaveData _saveData = new AchievementSaveData();

        private static bool _loaded = false;
        private static string _saveFilePath;

        private static AchievementSpec _activeToast;
        private static float _activeToastTimer = 0f;
        private const float ToastDurationSeconds = 5.6f;

        public static bool ShowPanel = false;

        // Per-run counters
        private static int _runUndeadHeadshots = 0;
        private static int _runBowKills = 0;

        private static Texture2D _cardBgTex;
        private static Texture2D _goldBorderTex;
        private static GUIStyle _toastBadgeStyle;
        private static GUIStyle _toastTitleStyle;
        private static GUIStyle _toastDescStyle;
        private static GUIStyle _panelRowTitleStyle;
        private static GUIStyle _panelRowDescStyle;
        private static int _cachedScaleFont = -1;

        public static int UnlockedCount => _unlockedKeys.Count;
        public static int TotalCount => AllSpecs.Count;

        public static void EnsureInitialized()
        {
            if (_loaded) return;
            _loaded = true;

            try
            {
                string userDataDir = MelonEnvironment.UserDataDirectory;
                _saveFilePath = Path.Combine(userDataDir, "CoastalHorde_Achievements.json");
                if (File.Exists(_saveFilePath))
                {
                    string json = File.ReadAllText(_saveFilePath);
                    var loaded = JsonSerializer.Deserialize<AchievementSaveData>(json);
                    if (loaded != null)
                    {
                        _saveData = loaded;
                        if (_saveData.UnlockedKeys != null)
                        {
                            foreach (var k in _saveData.UnlockedKeys)
                            {
                                if (!string.IsNullOrEmpty(k))
                                    _unlockedKeys.Add(k);
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MelonLogger.Warning($"[CoastalHorde] Achievements load warning: {ex.Message}");
            }
        }

        private static void SaveToDisk()
        {
            try
            {
                if (string.IsNullOrEmpty(_saveFilePath)) return;
                _saveData.UnlockedKeys = new List<string>(_unlockedKeys);
                var opts = new JsonSerializerOptions { WriteIndented = true };
                File.WriteAllText(_saveFilePath, JsonSerializer.Serialize(_saveData, opts));
            }
            catch { }
        }

        public static void ResetPerRunCounters()
        {
            EnsureInitialized();
            _runUndeadHeadshots = 0;
            _runBowKills = 0;
        }

        public static bool IsUnlocked(AchievementId id)
        {
            EnsureInitialized();
            var spec = GetSpec(id);
            return spec != null && _unlockedKeys.Contains(spec.Key);
        }

        private static AchievementSpec GetSpec(AchievementId id)
        {
            for (int i = 0; i < AllSpecs.Count; i++)
                if (AllSpecs[i].Id == id) return AllSpecs[i];
            return null;
        }

        public static bool Unlock(AchievementId id)
        {
            EnsureInitialized();
            var spec = GetSpec(id);
            if (spec == null || _unlockedKeys.Contains(spec.Key))
                return false;

            _unlockedKeys.Add(spec.Key);
            SaveToDisk();

            _toastQueue.Enqueue(spec);
            MelonLogger.Msg($"[CoastalHorde] ★ ACHIEVEMENT UNLOCKED ({UnlockedCount}/{TotalCount}): {spec.TitleRu} — {spec.DescriptionRu}");
            return true;
        }

        public static void OnBonfireLit(int litNow, bool viaFlareShortcut, bool duringActiveWaveCombat, Vector3 bonfirePos)
        {
            EnsureInitialized();
            _saveData.LifetimeBonfiresLit++;
            SaveToDisk();

            Unlock(AchievementId.Firekeeper);

            if (viaFlareShortcut && duringActiveWaveCombat)
            {
                Unlock(AchievementId.FlareRunner);
            }

            if (litNow >= 6)
            {
                if (Unlock(AchievementId.HalfwayBeacons))
                {
                    var pm = GameManager.GetPlayerManagerComponent();
                    if (pm != null)
                    {
                        LootCacheManager.SpawnSingleGearItem(pm, "GEAR_EmergencyStim", 1, bonfirePos + new Vector3(0f, 0.12f, -0.85f));
                    }
                }
            }

            if (litNow >= HordeRules.AllBonfires)
            {
                Unlock(AchievementId.AllTwelveBeacons);
            }
        }

        public static void OnZombieHeadshotKill(float distanceMeters, string weaponLabelRu)
        {
            EnsureInitialized();
            _runUndeadHeadshots++;

            Unlock(AchievementId.UndeadHeadhunter);

            if (distanceMeters >= 35f)
            {
                Unlock(AchievementId.LongshotSniper);
            }

            if (_runUndeadHeadshots >= 5)
            {
                Unlock(AchievementId.DeadeyeStreak);
            }
        }

        public static void OnWaveEnemyKilled(PredatorKind kind)
        {
            EnsureInitialized();
            _saveData.LifetimeKills++;
            SaveToDisk();

            Unlock(AchievementId.FirstBlood);

            if (kind == PredatorKind.Bear || kind == PredatorKind.ChallengeBear || kind == PredatorKind.AuroraBear || kind == PredatorKind.Moose)
            {
                Unlock(AchievementId.TitanSlayer);
            }

            if (kind == PredatorKind.Cougar || kind == PredatorKind.AuroraCougar)
            {
                Unlock(AchievementId.CougarHunter);
            }

            // Check if player currently holds a Bow in hands for SilentArcher!
            try
            {
                var pm = GameManager.GetPlayerManagerComponent();
                var item = pm != null ? pm.m_ItemInHands : null;
                if (item != null && item.name != null && item.name.IndexOf("Bow", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _runBowKills++;
                    if (_runBowKills >= 5)
                    {
                        Unlock(AchievementId.SilentArcher);
                    }
                }
            }
            catch { }
        }

        public static void OnCampaignVictory()
        {
            EnsureInitialized();
            _saveData.LifetimeVictories++;
            SaveToDisk();
            Unlock(AchievementId.HolidayHomecoming);
        }

        public static void OnUpdate(float dt)
        {
            EnsureInitialized();

            if (_activeToast == null && _toastQueue.Count > 0)
            {
                _activeToast = _toastQueue.Dequeue();
                _activeToastTimer = ToastDurationSeconds;

                // Play authentic TLD Feat Unlocked chime + subtle sprint/warmth morale boost!
                try
                {
                    GameAudioManager.PlaySound("Play_FeatUnlocked", GameManager.GetPlayerObject());
                    GameManager.GetPlayerMovementComponent()?.AddSprintStamina(25f);
                }
                catch { }
            }

            if (_activeToast != null)
            {
                _activeToastTimer -= dt;
                if (_activeToastTimer <= 0f)
                {
                    _activeToast = null;
                }
            }
        }

        private static void EnsureGuiStyles(float uiScale)
        {
            int baseFont = Mathf.RoundToInt(14f * uiScale);
            if (_cardBgTex == null)
            {
                _cardBgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _cardBgTex.SetPixel(0, 0, new Color(0.06f, 0.08f, 0.12f, 0.92f));
                _cardBgTex.Apply();
            }

            if (_goldBorderTex == null)
            {
                _goldBorderTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _goldBorderTex.SetPixel(0, 0, Color.white);
                _goldBorderTex.Apply();
            }

            if (_toastTitleStyle == null || _cachedScaleFont != baseFont)
            {
                _cachedScaleFont = baseFont;

                _toastBadgeStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = Mathf.RoundToInt(12.5f * uiScale),
                    fontStyle = FontStyle.Bold
                };
                _toastBadgeStyle.normal.textColor = new Color(1.0f, 0.84f, 0.28f, 1.0f);

                _toastTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = Mathf.RoundToInt(16f * uiScale),
                    fontStyle = FontStyle.Bold
                };
                _toastTitleStyle.normal.textColor = new Color(1.0f, 0.97f, 0.86f, 1.0f);

                _toastDescStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = Mathf.RoundToInt(12.5f * uiScale),
                    fontStyle = FontStyle.Normal,
                    wordWrap = true
                };
                _toastDescStyle.normal.textColor = new Color(0.82f, 0.92f, 0.98f, 0.96f);

                _panelRowTitleStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = Mathf.RoundToInt(13.5f * uiScale),
                    fontStyle = FontStyle.Bold
                };

                _panelRowDescStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleLeft,
                    fontSize = Mathf.RoundToInt(11.5f * uiScale),
                    fontStyle = FontStyle.Normal
                };
            }
        }

        public static void DrawOnGUI(float uiScale)
        {
            EnsureInitialized();
            if (_activeToast == null && !ShowPanel)
                return;

            EnsureGuiStyles(uiScale);

            if (_activeToast != null)
            {
                DrawActiveToast(uiScale);
            }

            if (ShowPanel)
            {
                DrawShowcasePanel(uiScale);
            }
        }

        private static void DrawActiveToast(float uiScale)
        {
            float elapsed = ToastDurationSeconds - _activeToastTimer;
            float fade = 1.0f;
            if (elapsed < 0.35f) fade = Mathf.Clamp01(elapsed / 0.35f);
            else if (_activeToastTimer < 0.65f) fade = Mathf.Clamp01(_activeToastTimer / 0.65f);

            float w = 450f * uiScale;
            float h = 92f * uiScale;
            float slideOffset = (1f - fade) * 40f * uiScale;
            float x = Screen.width - w - 26f * uiScale + slideOffset;
            float y = 110f * uiScale;

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.DrawTexture(new Rect(x, y, w, h), _cardBgTex);

            GUI.color = new Color(1.0f, 0.82f, 0.22f, 0.98f * fade);
            GUI.DrawTexture(new Rect(x, y, 5f * uiScale, h), _goldBorderTex);
            GUI.DrawTexture(new Rect(x, y, w, 2f * uiScale), _goldBorderTex);

            GUI.color = new Color(1f, 1f, 1f, fade);
            GUI.Label(new Rect(x + 16f * uiScale, y + 7f * uiScale, w - 28f * uiScale, 22f * uiScale),
                $"★ ДОСТИЖЕНИЕ ОТКРЫТО!  ({UnlockedCount} / {TotalCount})", _toastBadgeStyle);
            GUI.Label(new Rect(x + 16f * uiScale, y + 29f * uiScale, w - 28f * uiScale, 26f * uiScale),
                $"«{_activeToast.TitleRu}»", _toastTitleStyle);
            GUI.Label(new Rect(x + 16f * uiScale, y + 54f * uiScale, w - 28f * uiScale, 32f * uiScale),
                _activeToast.DescriptionRu, _toastDescStyle);

            GUI.color = prev;
        }

        private static void DrawShowcasePanel(float uiScale)
        {
            float pw = 960f * uiScale;
            float ph = 520f * uiScale;
            float px = (Screen.width - pw) * 0.5f;
            float py = (Screen.height - ph) * 0.52f;

            GUI.DrawTexture(new Rect(px, py, pw, ph), _cardBgTex);

            Color prev = GUI.color;
            GUI.color = new Color(1.0f, 0.82f, 0.24f, 0.96f);
            GUI.DrawTexture(new Rect(px, py, pw, 3f * uiScale), _goldBorderTex);
            GUI.DrawTexture(new Rect(px, py + ph - 3f * uiScale, pw, 3f * uiScale), _goldBorderTex);
            GUI.color = prev;

            GUI.Label(new Rect(px + 24f * uiScale, py + 14f * uiScale, pw - 48f * uiScale, 28f * uiScale),
                $"★ ДОСТИЖЕНИЯ ОПЕРАЦИИ «ПРИБРЕЖНОЕ ШОССЕ»:  {UnlockedCount} / {TotalCount}     |     Всего фрагов: {_saveData.LifetimeKills}   |   Костров: {_saveData.LifetimeBonfiresLit}   |   Побед: {_saveData.LifetimeVictories}     [F1 — закрыть]",
                _toastBadgeStyle);

            int rowsPerCol = 7;
            float colWidth = (pw - 60f * uiScale) * 0.5f;
            float rowHeight = 62f * uiScale;
            float startY = py + 54f * uiScale;

            for (int i = 0; i < AllSpecs.Count; i++)
            {
                var s = AllSpecs[i];
                bool unlocked = _unlockedKeys.Contains(s.Key);

                int col = i / rowsPerCol;
                int row = i % rowsPerCol;
                float rx = px + 24f * uiScale + col * (colWidth + 12f * uiScale);
                float ry = startY + row * rowHeight;

                _panelRowTitleStyle.normal.textColor = unlocked
                    ? new Color(1.0f, 0.88f, 0.36f, 1.0f)
                    : new Color(0.58f, 0.64f, 0.70f, 0.85f);

                _panelRowDescStyle.normal.textColor = unlocked
                    ? new Color(0.86f, 0.95f, 1.0f, 0.95f)
                    : new Color(0.50f, 0.56f, 0.62f, 0.78f);

                string mark = unlocked ? "[★]" : "[  ]";
                GUI.Label(new Rect(rx, ry, colWidth, 24f * uiScale), $"{mark}  {s.TitleRu}", _panelRowTitleStyle);
                GUI.Label(new Rect(rx + 28f * uiScale, ry + 22f * uiScale, colWidth - 28f * uiScale, 26f * uiScale), s.DescriptionRu, _panelRowDescStyle);
            }
        }
    }
}
