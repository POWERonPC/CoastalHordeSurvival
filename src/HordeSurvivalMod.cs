using System;
using Il2Cpp;
using MelonLoader;
using UnityEngine;

[assembly: MelonInfo(typeof(CoastalHordeSurvival.HordeSurvivalMod), "CoastalHordeSurvival", "1.15.0", "POWERonPC & Antigravity")]
[assembly: MelonGame("Hinterland", "TheLongDark")]

namespace CoastalHordeSurvival
{
    public class HordeSurvivalMod : MelonMod
    {
        private string _activeScene = string.Empty;
        private bool _showTacticalHud = true;
        private bool _imguiSupported = true;
        private GUIStyle _headerStyle;
        private GUIStyle _subStyle;
        private Texture2D _bgTex;
        private Texture2D _accentTex;

        public override void OnInitializeMelon()
        {
            ApplyPsuSafeFrameCap();
            AchievementManager.EnsureInitialized();
            NightLight.Init();
            RunMode.Init();
            LoggerInstance.Msg("[CoastalHordeSurvival v1.15.0] «12 костров»: сохранение забега, возврат к огню, карта, финал в три этапа.");
            LoggerInstance.Msg("[CoastalHordeSurvival v1.15.0] Hotkeys: F1 = Map / Achievements | Ctrl+F1 = Difficulty | Shift+F1 = Short Run (6 Bonfires) | F4 = HUD | Ctrl+F4 = Night Brightness | F5 = Pause | Ctrl+F5 = Supply Drop | Alt+F5 = Restart | Alt+F9 = Light Bonfire | F10 = Next Wave | Alt+F10 = Zombie Wave");
        }

        private static void ApplyPsuSafeFrameCap()
        {
            try
            {
                QualitySettings.vSyncCount = 1;
                Application.targetFrameRate = 60;
            }
            catch { }
        }

        public override void OnSceneWasInitialized(int buildIndex, string sceneName)
        {
            ApplyPsuSafeFrameCap();
            if (string.IsNullOrEmpty(sceneName)) return;

            if (sceneName.StartsWith("MainMenu", StringComparison.OrdinalIgnoreCase) ||
                sceneName.Equals("Boot", StringComparison.OrdinalIgnoreCase))
            {
                _activeScene = sceneName;
                WaveDirector.DropRunSilently();
                HordeMap.Forget();
                RunStore.ForgetPending();
                return;
            }

            if (sceneName.Equals("Empty", StringComparison.OrdinalIgnoreCase))
            {
                WaveDirector.OnDoorwayUnloadTransition();
                return;
            }

            if (WaveDefinitions.IsAdditiveSubScene(sceneName))
                return;

            _activeScene = sceneName;
            LoggerInstance.Msg($"[CoastalHordeSurvival] Active base scene: '{_activeScene}'");
            WaveDirector.OnSceneInitialized(_activeScene);
        }

        public override void OnUpdate()
        {
            RunStore.PollAfterLoad(_activeScene);
            WaveDirector.UpdateCorpses();
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

            if (ctrl && Input.GetKeyDown(KeyCode.F11))
            {
                LoggerInstance.Msg("[CoastalHordeSurvival] Ctrl+F11 -> loading CoastalRegion via uConsole...");
                try
                {
                    uConsole.RunCommandSilent("scene CoastalRegion");
                }
                catch (Exception ex)
                {
                    LoggerInstance.Warning($"[CoastalHordeSurvival] Scene load failed: {ex.Message}");
                }
                return;
            }

            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (ctrl && !alt && Input.GetKeyDown(KeyCode.F1)) RunMode.NextDifficulty();
            else if (shift && !alt && Input.GetKeyDown(KeyCode.F1)) RunMode.ToggleLength();
            else if (!ctrl && !alt && Input.GetKeyDown(KeyCode.F1))
            {
                // карта -> достижения -> закрыто
                if (HordeMap.Visible)
                {
                    HordeMap.Visible = false;
                    AchievementManager.ShowPanel = true;
                }
                else if (AchievementManager.ShowPanel) AchievementManager.ShowPanel = false;
                else HordeMap.Visible = WaveDirector.Phase != SurvivalPhase.Inactive;
            }

            if (Input.GetKeyDown(KeyCode.F4))
            {
                if (ctrl) NightLight.NextLevel();
                else _showTacticalHud = !_showTacticalHud;
            }

            if (Input.GetKeyDown(KeyCode.F5))
            {
                if (ctrl)
                {
                    if (WaveDefinitions.IsOutdoorCoastalScene(_activeScene))
                    {
                        LootCacheManager.SpawnEmergencySupplyDropNearPlayer(Mathf.Max(1, WaveDirector.CurrentWaveNumber));
                        WaveDirector.Announce("Вызван экстренный сброс оружия и боеприпасов (ищите синий морской фаер и костёр рядом)!", 4.0f);
                    }
                    else
                    {
                        LootCacheManager.MaybeSpawnIndoorBuildingStash(_activeScene + "_bonus_" + Time.frameCount);
                    }
                }
                else if (alt)
                {
                    LootCacheManager.ResetAllSessionState();
                    SignalBonfireManager.ResetAllSessionState();
                    WaveDirector.StartNewSurvivalRun(_activeScene);
                }
                else
                {
                    if (WaveDirector.Phase == SurvivalPhase.Inactive)
                        WaveDirector.ResumeOrStart(_activeScene);
                    else
                        WaveDirector.StopSurvivalRun();
                }
            }

            // F10 = Next Wave | Alt+F10 = Launch Special Frozen Undead (ZOMBIE) Wave immediately!
            if (!ctrl && Input.GetKeyDown(KeyCode.F10))
            {
                if (alt)
                    WaveDirector.ForceLaunchZombieWaveNow();
                else
                    WaveDirector.ForceSkipToNextWave();
            }

            // Alt+F9 = Debug/test ignite nearest unlit Signal Bonfire (only when CoastalHordeSurvival is active)
            if (alt && !ctrl && Input.GetKeyDown(KeyCode.F9) && WaveDirector.Phase != SurvivalPhase.Inactive)
            {
                SignalBonfireManager.ForceIgniteNearestUnlitBonfireDebug();
            }

            // Dismiss center victory summary card or achievements window with Enter / Space
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                if (WaveDirector.ShowVictoryBannerCard)
                    WaveDirector.ShowVictoryBannerCard = false;
            }

            if (!GameManager.m_IsPaused && WaveDirector.Phase != SurvivalPhase.Inactive)
            {
                AchievementManager.OnUpdate(Time.deltaTime);
                HordeMap.TrackPlayer(WaveDefinitions.IsOutdoorCoastalScene(_activeScene));
            }

            WaveDirector.OnUpdate();
        }

        private void EnsureHudResources(int headerFont, int subFont)
        {
            if (_bgTex == null)
            {
                _bgTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _bgTex.hideFlags = HideFlags.HideAndDontSave;
                _bgTex.SetPixel(0, 0, new Color(0.05f, 0.08f, 0.12f, 0.84f));
                _bgTex.Apply();
            }

            if (_accentTex == null)
            {
                _accentTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _accentTex.hideFlags = HideFlags.HideAndDontSave;
                _accentTex.SetPixel(0, 0, Color.white);
                _accentTex.Apply();
            }

            if (_headerStyle == null || _headerStyle.fontSize != headerFont)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = headerFont,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Clip
                };
                _headerStyle.normal.textColor = new Color(1.0f, 0.93f, 0.74f, 0.99f);

                _subStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = subFont,
                    fontStyle = FontStyle.Normal,
                    wordWrap = false,
                    clipping = TextClipping.Clip
                };
                _subStyle.normal.textColor = new Color(0.85f, 0.95f, 1.0f, 0.96f);
            }
        }

        /// <summary>Панель скрыта (F4), но отсчёт розжига пропустить нельзя.</summary>
        private void DrawKindlingStrip(string text, float uiScale)
        {
            float width = Mathf.Min(Screen.width - 40f, 640f * uiScale), height = 34f * uiScale;
            var rect = new Rect((Screen.width - width) * 0.5f, 20f * uiScale, width, height);
            GUI.DrawTexture(rect, _bgTex);
            _headerStyle.normal.textColor = new Color(1.0f, 0.84f, 0.50f, 0.99f);
            GUI.Label(rect, text, _headerStyle);
        }

        public override void OnGUI()
        {
            if (!_imguiSupported) return;
            if (WaveDirector.Phase == SurvivalPhase.Inactive) return;
            if (!WaveDefinitions.IsCoastalHighwayScene(_activeScene, runAlreadyActive: true)) return;
            if (GameManager.m_IsPaused) return;
            string kindlingAlone = _showTacticalHud ? string.Empty : SignalBonfireManager.GetKindlingText();
            if (!_showTacticalHud && !HordeMap.Visible && kindlingAlone.Length == 0) return;

            try
            {
                float uiScale = Mathf.Clamp(Screen.height / 1080f, 1.0f, 2.5f);
                int headerFont = Mathf.RoundToInt(16f * uiScale);
                int subFont = Mathf.RoundToInt(13.5f * uiScale);
                EnsureHudResources(headerFont, subFont);
                HordeMap.DrawOnGUI(uiScale);
                if (!_showTacticalHud)
                {
                    if (kindlingAlone.Length > 0 && !HordeMap.Visible) DrawKindlingStrip(kindlingAlone, uiScale);
                    return;
                }

                float width = Mathf.Min(Screen.width - 40f, 1280f * uiScale);
                float height = 76f * uiScale;
                float x = (Screen.width - width) * 0.5f;
                float y = 20f * uiScale;

                GUI.DrawTexture(new Rect(x, y, width, height), _bgTex);

                Color accentColor;
                if (WaveDirector.Phase == SurvivalPhase.CampaignVictory)
                    accentColor = new Color(1.0f, 0.84f, 0.24f, 0.98f);
                else if (WaveDirector.Phase == SurvivalPhase.ExtractionToQuonset)
                    accentColor = new Color(0.20f, 0.96f, 0.72f, 0.98f);
                else if (WaveDirector.IsAnyPauseActive || WaveDirector.Phase == SurvivalPhase.WavePausedIndoors)
                    accentColor = new Color(0.22f, 0.88f, 0.58f, 0.95f);
                else if (WaveDirector.Phase == SurvivalPhase.WaveCombat)
                    accentColor = new Color(0.96f, 0.26f, 0.16f, 0.95f);
                else
                    accentColor = new Color(0.96f, 0.72f, 0.20f, 0.95f);

                Color oldGuiCol = GUI.color;
                GUI.color = accentColor;
                GUI.DrawTexture(new Rect(x, y, width, 3f * uiScale), _accentTex);
                GUI.color = oldGuiCol;

                string line1;
                string line2;
                int litBonfires = SignalBonfireManager.LitBonfireCount;
                int reqBonfires = SignalBonfireManager.TotalBonfiresRequired;
                string bonfireBadge = $"Костры: {litBonfires}/{reqBonfires}   |   ★ {AchievementManager.UnlockedCount}/{AchievementManager.TotalCount}   |   [F1] карта";

                if (WaveDirector.Phase == SurvivalPhase.CampaignVictory)
                {
                    int totMins = (int)(WaveDirector.RunElapsedSeconds / 60f);
                    int totSecs = (int)(WaveDirector.RunElapsedSeconds % 60f);
                    _headerStyle.normal.textColor = new Color(1.0f, 0.90f, 0.45f, 1.0f);
                    line1 = $"ПОБЕДА! ПРИБРЕЖНОЕ ШОССЕ СПАСЕНО!   |   Сигнальные костры: {litBonfires}/{reqBonfires}   |   Убито: {WaveDirector.TotalKillsAllWaves}   |   Время: {totMins:00}:{totSecs:00}";
                    line2 = "С Новым годом, выживший! Вы зажгли все маяки, разбили орду Авроры и добрались до праздничного Гаража «Куонсет»!  [Alt+F5 — Новая игра]";
                }
                else if (WaveDirector.Phase == SurvivalPhase.ExtractionToQuonset)
                {
                    _headerStyle.normal.textColor = new Color(0.55f, 1.0f, 0.84f, 1.0f);
                    line1 = $"[ ФИНАЛЬНЫЙ ШТУРМ АВРОРЫ ОТБИТ! ]   |   Костры: {litBonfires}/{reqBonfires}   |   Убито: {WaveDirector.TotalKillsAllWaves}";
                    line2 = SignalBonfireManager.GetQuonsetExtractionCompassText();
                }
                else if (WaveDirector.Phase == SurvivalPhase.ScavengePrep || WaveDirector.Phase == SurvivalPhase.InterWaveBreather)
                {
                    int mins = Mathf.Max(0, (int)(WaveDirector.CountdownTimer / 60f));
                    int secs = Mathf.Max(0, (int)(WaveDirector.CountdownTimer % 60f));
                    int nextW = WaveDirector.CurrentWaveNumber + 1;

                    if (WaveDirector.IsAnyPauseActive)
                    {
                        _headerStyle.normal.textColor = new Color(0.55f, 1.0f, 0.78f, 0.99f);
                        line1 = $"[ ПАУЗА — {WaveDirector.PauseReasonRu.ToUpper()} ]   |   {bonfireBadge}   |   До Волны {nextW}: {mins:00}:{secs:00}   |   Убито: {WaveDirector.TotalKillsAllWaves}";
                        line2 = WaveDirector.IsPausedIndoors
                            ? "Таймер и волны на паузе в укрытии. Подготовьтесь и выходите зажигать сигнальные костры (меню костра или фаером в руке)!"
                            : "Выполняется действие / открыто снаряжение: таймер волны заморожен!";
                    }
                    else
                    {
                        _headerStyle.normal.textColor = new Color(1.0f, 0.93f, 0.74f, 0.99f);
                        string phaseTitle = WaveDirector.IsFinalAuroraSiegeActive
                            ? $"ФИНАЛ: ПЕРЕД ЭТАПОМ {WaveDirector.FinalStage + 1} ИЗ {HordeRules.FinalStages}"
                            : (WaveDirector.Phase == SurvivalPhase.ScavengePrep)
                            ? $"ОПЕРАЦИЯ «{RunMode.TitleUpper}»"
                            : "ПЕРЕДЫШКА";
                        line1 = $"{phaseTitle}   |   {bonfireBadge}   |   До Волны {nextW}: {mins:00}:{secs:00} [F10 — в бой]   |   Убито: {WaveDirector.TotalKillsAllWaves}";
                        string bonfireNav = SignalBonfireManager.GetNearestUnlitBonfireCompassText();
                        string supplyHint = LootCacheManager.GetShortNearestSupplyHint(GameManager.GetPlayerTransform() != null ? GameManager.GetPlayerTransform().position : Vector3.zero);
                        if (WaveDirector.CanChangeLength) supplyHint = RunMode.Summary;
                        line2 = string.IsNullOrEmpty(supplyHint) ? bonfireNav : $"{bonfireNav}   |   {supplyHint}";
                    }
                }
                else if (WaveDirector.Phase == SurvivalPhase.WavePausedIndoors)
                {
                    _headerStyle.normal.textColor = new Color(0.55f, 1.0f, 0.78f, 0.99f);
                    int rem = WaveDirector.PausedRemainingEnemyCount;
                    int tot = Mathf.Max(rem, WaveDirector.TotalWaveEnemyCount);
                    string why = WaveDirector.IsPausedIndoors || WaveDirector.GraceSecondsLeft <= 0f
                        ? WaveDirector.PauseReasonRu.ToUpper()
                        : $"ОРДА ВЕРНЁТСЯ ЧЕРЕЗ {WaveDirector.GraceSecondsLeft:F0} СЕК";
                    line1 = $"[ {(WaveDirector.IsAmbush ? "ЗАСАДА" : $"ВОЛНА {WaveDirector.CurrentWaveNumber}")} НА ПАУЗЕ — {why} ]   |   {bonfireBadge}   |   Снаружи: {rem} / {tot}   |   Убито: {WaveDirector.TotalKillsAllWaves}";
                    line2 = WaveDirector.GetShelterText();
                }
                else
                {
                    int alive = WaveDirector.CurrentWaveAliveOrRemainingCount;
                    int total = Mathf.Max(alive, WaveDirector.TotalWaveEnemyCount);
                    if (WaveDirector.IsPausedTimedAction)
                    {
                        _headerStyle.normal.textColor = new Color(0.55f, 1.0f, 0.78f, 0.99f);
                        line1 = $"[ ПАУЗА НА ВРЕМЯ ДЕЙСТВИЯ ]   |   {bonfireBadge}   |   {WaveDirector.ActiveBlueprint?.TitleRu ?? $"ВОЛНА {WaveDirector.CurrentWaveNumber}"} ({alive} / {total})";
                        line2 = "Розжиг костра / перевязка / снаряжение: продвижение врагов приостановлено до завершения действия!";
                    }
                    else
                    {
                        _headerStyle.normal.textColor = new Color(1.0f, 0.84f, 0.68f, 0.99f);
                        line1 = $"{WaveDirector.ActiveBlueprint?.TitleRu ?? $"ВОЛНА {WaveDirector.CurrentWaveNumber}"}   |   Угроз: {alive} / {total}   |   {bonfireBadge}   |   Убито: {WaveDirector.TotalKillsAllWaves}";
                        line2 = WaveDirector.AttackGraceLeft > 0f
                            ? $"ЗВЕРИ ОТСТУПИЛИ: {WaveDirector.AttackGraceLeft:F0} сек, чтобы перевязаться и перезарядиться"
                            : WaveDirector.GetNearestLivingPredatorRadarText();
                        if (WaveDirector.ChaseActive) line2 = WaveDirector.GetChaseText(line2);
                        if (string.IsNullOrEmpty(line2))
                            line2 = SignalBonfireManager.GetNearestUnlitBonfireCompassText();
                    }
                }

                string kindling = SignalBonfireManager.GetKindlingText();
                if (kindling.Length > 0)
                {
                    string threat = WaveDirector.Phase == SurvivalPhase.WaveCombat ? WaveDirector.GetThreatText() : string.Empty;
                    line2 = threat.Length > 0 ? $"{kindling}   |   {threat}" : kindling;
                }
                else if (!WaveDirector.IsAnyPauseActive && WaveDirector.Phase == SurvivalPhase.InterWaveBreather || WaveDirector.Phase == SurvivalPhase.ScavengePrep)
                {
                    string pair = BonfireTasks.GetPairText(GameManager.GetPlayerTransform());
                    if (pair.Length > 0) line2 = pair;
                }

                GUI.Label(new Rect(x + 16f * uiScale, y + 7f * uiScale, width - 32f * uiScale, 34f * uiScale), line1, _headerStyle);
                GUI.Label(new Rect(x + 16f * uiScale, y + 40f * uiScale, width - 32f * uiScale, 30f * uiScale), line2, _subStyle);

                if (WaveDirector.Phase == SurvivalPhase.CampaignVictory && WaveDirector.ShowVictoryBannerCard)
                {
                    DrawCenteredVictoryCard(uiScale);
                }

                AchievementManager.DrawOnGUI(uiScale);
            }
            catch (Exception ex)
            {
                _imguiSupported = false;
                LoggerInstance.Error($"Панель выключена до перезапуска игры: {ex}");
            }
        }

        private void DrawCenteredVictoryCard(float uiScale)
        {
            float cw = 820f * uiScale;
            float ch = 250f * uiScale;
            float cx = (Screen.width - cw) * 0.5f;
            float cy = (Screen.height - ch) * 0.42f;

            GUI.DrawTexture(new Rect(cx, cy, cw, ch), _bgTex);

            Color old = GUI.color;
            GUI.color = new Color(1.0f, 0.82f, 0.24f, 0.98f);
            GUI.DrawTexture(new Rect(cx, cy, cw, 4f * uiScale), _accentTex);
            GUI.DrawTexture(new Rect(cx, cy + ch - 4f * uiScale, cw, 4f * uiScale), _accentTex);
            GUI.color = old;

            int mins = (int)(WaveDirector.RunElapsedSeconds / 60f);
            int secs = (int)(WaveDirector.RunElapsedSeconds % 60f);

            _headerStyle.normal.textColor = new Color(1.0f, 0.90f, 0.42f, 1.0f);
            GUI.Label(new Rect(cx + 20f * uiScale, cy + 20f * uiScale, cw - 40f * uiScale, 38f * uiScale),
                $"ОПЕРАЦИЯ «{RunMode.TitleUpper}» — ПОБЕДА! СЛОЖНОСТЬ: {HordeRules.DifficultyRu(RunMode.Difficulty).ToUpper()}", _headerStyle);

            _subStyle.normal.textColor = new Color(0.92f, 0.97f, 1.0f, 0.98f);
            GUI.Label(new Rect(cx + 20f * uiScale, cy + 68f * uiScale, cw - 40f * uiScale, 30f * uiScale),
                $"Зажжено сигнальных маяков на Прибрежном шоссе:  {SignalBonfireManager.LitBonfireCount} / {SignalBonfireManager.TotalBonfiresRequired}", _subStyle);
            GUI.Label(new Rect(cx + 20f * uiScale, cy + 102f * uiScale, cw - 40f * uiScale, 30f * uiScale),
                $"Отражено волн (+ Финальный штурм Авроры):  {WaveDirector.CurrentWaveNumber}     |     Уничтожено хищников и нежити:  {WaveDirector.TotalKillsAllWaves}", _subStyle);
            GUI.Label(new Rect(cx + 20f * uiScale, cy + 136f * uiScale, cw - 40f * uiScale, 30f * uiScale),
                $"Чистое время выживания и обороны:  {mins:00}:{secs:00}", _subStyle);

            _subStyle.normal.textColor = new Color(0.58f, 1.0f, 0.80f, 1.0f);
            GUI.Label(new Rect(cx + 20f * uiScale, cy + 186f * uiScale, cw - 40f * uiScale, 34f * uiScale),
                "Enter / Пробел — закрыть окно     |     Alt+F5 — новый забег", _subStyle);
        }
    }
}
