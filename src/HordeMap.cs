using System;
using System.IO;
using Il2Cpp;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MelonLoader;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>Карта Прибрежного шоссе: 12 костров, гараж, известные тайники и сам игрок. Открывается по F1.</summary>
    public static class HordeMap
    {
        // границы картинки coast_map.jpg в мировых координатах, 1 пиксель = 1 метр
        public const float MinX = -1050f, MaxX = 1100f, MinZ = -520f, MaxZ = 1300f;
        public static readonly Vector3 Quonset = new Vector3(767.5f, 24.6f, 649.5f);

        public static bool Visible;
        private static bool _loadTried;
        private static Texture2D _map, _disc, _arrow, _dark;
        private static GUIStyle _num, _row, _title;
        private static int _font = -1;
        private static Vector3 _lastOutdoorPos;
        private static float _lastYaw;
        private static bool _hasPos;

        /// <summary>Доля картинки: (0,0) – левый верхний угол, север сверху.</summary>
        public static Vector2 ToMap(float x, float z) => new Vector2((x - MinX) / (MaxX - MinX), (MaxZ - z) / (MaxZ - MinZ));

        public static byte[] ReadMapBytes()
        {
            using var s = typeof(HordeMap).Assembly.GetManifestResourceStream("CoastalHordeSurvival.coast_map.jpg");
            if (s == null) return null;
            using var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }

        public static void TrackPlayer(bool outdoors)
        {
            if (!outdoors) return;
            Transform pt = GameManager.GetPlayerTransform();
            if (pt == null) return;
            _lastOutdoorPos = pt.position;
            _lastYaw = pt.eulerAngles.y;
            _hasPos = true;
        }

        public static void Forget()
        {
            _hasPos = false;
            Visible = false;
        }

        private static Texture2D Draw(int size, Func<float, float, Color> at)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    t.SetPixel(x, y, at((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f));
            t.Apply();
            return t;
        }

        private static void Ensure(float ui)
        {
            if (!_loadTried)
            {
                _loadTried = true;
                try
                {
                    byte[] bytes = ReadMapBytes();
                    var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    if (bytes != null && ImageConversion.LoadImage(t, (Il2CppStructArray<byte>)bytes)) _map = t;
                    else MelonLogger.Error("[CoastalHorde] Картинка карты не загрузилась.");
                }
                catch (Exception ex) { MelonLogger.Error($"[CoastalHorde] Карта: {ex.Message}"); }
            }
            if (_disc == null)
                _disc = Draw(48, (x, y) =>
                {
                    float r = Mathf.Sqrt(x * x + y * y);
                    if (r > 0.96f) return Color.clear;
                    return r > 0.74f ? new Color(0.06f, 0.07f, 0.09f, 1f) : Color.white;
                });
            if (_arrow == null)
                _arrow = Draw(48, (x, y) =>
                {
                    // остриё вверх, снизу вырез
                    float half = (0.92f - y) * 0.42f;
                    bool body = y > -0.9f && Mathf.Abs(x) < half && y > -0.9f + (0.42f - Mathf.Min(0.42f, Mathf.Abs(x))) * 1.1f;
                    bool core = body && Mathf.Abs(x) < half - 0.13f && y > -0.72f + (0.42f - Mathf.Min(0.42f, Mathf.Abs(x))) * 1.1f;
                    return core ? new Color(0.86f, 0.12f, 0.10f, 1f) : body ? Color.white : Color.clear;
                });
            if (_dark == null)
            {
                _dark = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                _dark.SetPixel(0, 0, new Color(0.05f, 0.07f, 0.10f, 0.94f));
                _dark.Apply();
            }
            int font = Mathf.RoundToInt(14f * ui);
            if (_font == font && _num != null) return;
            _font = font;
            _num = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = font, fontStyle = FontStyle.Bold };
            _num.normal.textColor = new Color(0.08f, 0.08f, 0.10f, 1f);
            _row = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleLeft, fontSize = Mathf.RoundToInt(13f * ui), wordWrap = false };
            _title = new GUIStyle(_row) { fontSize = Mathf.RoundToInt(17f * ui), fontStyle = FontStyle.Bold };
            _title.normal.textColor = new Color(1f, 0.88f, 0.55f, 1f);
        }

        private static void Icon(Rect map, Vector3 world, float size, Texture2D tex, Color color)
        {
            Vector2 p = ToMap(world.x, world.z);
            GUI.color = color;
            GUI.DrawTexture(new Rect(map.x + p.x * map.width - size / 2f, map.y + p.y * map.height - size / 2f, size, size), tex);
            GUI.color = Color.white;
        }

        public static void DrawOnGUI(float ui)
        {
            if (!Visible) return;
            Ensure(ui);
            Color old = GUI.color;

            float legend = 430f * ui, pad = 16f * ui;
            float mapH = Mathf.Min(Screen.height * 0.80f, (Screen.width - legend - pad * 5f) * (MaxZ - MinZ) / (MaxX - MinX));
            float mapW = mapH * (MaxX - MinX) / (MaxZ - MinZ);
            float w = mapW + legend + pad * 3f, h = mapH + pad * 2f;
            float x0 = (Screen.width - w) * 0.5f, y0 = Mathf.Max(100f * ui, (Screen.height - h) * 0.6f);

            GUI.DrawTexture(new Rect(x0, y0, w, h), _dark);
            var map = new Rect(x0 + pad, y0 + pad, mapW, mapH);
            if (_map != null) GUI.DrawTexture(map, _map);

            foreach (var c in LootCacheManager.KnownCaches())
                Icon(map, c.pos, 11f * ui, _disc, c.claimed ? new Color(0.62f, 0.62f, 0.62f, 0.9f) : new Color(0.95f, 0.25f, 0.18f, 1f));

            float lx = map.xMax + pad, ly = y0 + pad;
            GUI.Label(new Rect(lx, ly, legend, 26f * ui), $"КОСТРЫ: {SignalBonfireManager.LitBonfireCount} / {SignalBonfireManager.TotalBonfiresRequired}   ({HordeRules.DifficultyRu(RunMode.Difficulty)})", _title);
            ly += 34f * ui;
            foreach (var bp in SignalBonfireManager.GetRunBlueprints())
            {
                bool lit = SignalBonfireManager.IsBonfireLit(bp.Index), kindling = !lit && SignalBonfireManager.IsKindling(bp.Index);
                Color col = lit ? new Color(1f, 0.58f, 0.12f, 1f) : kindling ? new Color(1f, 0.90f, 0.35f, 1f) : new Color(0.93f, 0.95f, 0.97f, 1f);
                float size = 27f * ui;
                Vector2 p = ToMap(bp.ApproxWorldPos.x, bp.ApproxWorldPos.z);
                Icon(map, bp.ApproxWorldPos, size, _disc, col);
                GUI.Label(new Rect(map.x + p.x * map.width - size, map.y + p.y * map.height - size / 2f, size * 2f, size), (bp.Index + 1).ToString(), _num);

                GUI.color = col;
                GUI.DrawTexture(new Rect(lx, ly, 24f * ui, 24f * ui), _disc);
                GUI.color = Color.white;
                GUI.Label(new Rect(lx - 6f * ui, ly, 36f * ui, 24f * ui), (bp.Index + 1).ToString(), _num);
                _row.normal.textColor = lit ? new Color(1f, 0.74f, 0.40f, 1f) : new Color(0.88f, 0.93f, 0.97f, 1f);
                GUI.Label(new Rect(lx + 32f * ui, ly - 6f * ui, legend - 32f * ui, 20f * ui), bp.NameRu, _row);
                _row.normal.textColor = new Color(0.62f, 0.70f, 0.78f, 1f);
                string task = BonfireTasks.MapTextRu(bp.Index);
                string state = lit ? "горит" : kindling ? "разгорается" 
                    : task.Length > 0 ? task : "награда: " + HordeRules.GiftNameRu(HordeRules.GiftFor(bp.Index));
                GUI.Label(new Rect(lx + 32f * ui, ly + 11f * ui, legend - 32f * ui, 18f * ui), state, _row);
                ly += 39f * ui;
            }

            // костёр №12 стоит у самого гаража, поэтому значок гаража приподнят над ним
            Vector2 q = ToMap(Quonset.x, Quonset.z);
            var gr = new Rect(map.x + q.x * map.width - 11f * ui, map.y + q.y * map.height - 36f * ui, 22f * ui, 22f * ui);
            GUI.color = new Color(0.30f, 0.92f, 0.62f, 1f);
            GUI.DrawTexture(gr, _disc);
            GUI.color = Color.white;
            GUI.Label(gr, "Г", _num);

            ly += 6f * ui;
            Legend(ref ly, lx, ui, legend, _disc, new Color(0.30f, 0.92f, 0.62f, 1f), "Г – гараж «Куонсет», сюда после финала");
            Legend(ref ly, lx, ui, legend, _disc, new Color(0.95f, 0.25f, 0.18f, 1f), "разведанный тайник или сброс");
            Legend(ref ly, lx, ui, legend, _disc, new Color(0.62f, 0.62f, 0.62f, 1f), "открытый тайник");
            Legend(ref ly, lx, ui, legend, _arrow, Color.white, "вы");
            _row.normal.textColor = new Color(1f, 0.88f, 0.55f, 1f);
            GUI.Label(new Rect(lx, y0 + h - 34f * ui, legend, 22f * ui), "F1 – достижения, ещё раз F1 – закрыть. Игра не на паузе!", _row);

            if (_hasPos)
            {
                Vector2 p = ToMap(_lastOutdoorPos.x, _lastOutdoorPos.z);
                var pivot = new Vector2(map.x + Mathf.Clamp01(p.x) * map.width, map.y + Mathf.Clamp01(p.y) * map.height);
                float s = 34f * ui;
                Matrix4x4 m = GUI.matrix;
                GUIUtility.RotateAroundPivot(_lastYaw, pivot);
                GUI.DrawTexture(new Rect(pivot.x - s / 2f, pivot.y - s / 2f, s, s), _arrow);
                GUI.matrix = m;
            }
            GUI.color = old;
        }

        private static void Legend(ref float y, float x, float ui, float width, Texture2D tex, Color color, string text)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x + 4f * ui, y + 2f * ui, 16f * ui, 16f * ui), tex);
            GUI.color = Color.white;
            _row.normal.textColor = new Color(0.80f, 0.86f, 0.92f, 1f);
            GUI.Label(new Rect(x + 32f * ui, y, width - 32f * ui, 20f * ui), text, _row);
            y += 23f * ui;
        }
    }
}
