using System;
using System.Collections.Generic;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.AI;

namespace CoastalHordeSurvival
{
    /// <summary>Туши, которые не легли, и звери, застрявшие по дороге к игроку.</summary>
    public static partial class WaveDirector
    {
        private sealed class Corpse
        {
            public BaseAi Ai;
            public PredatorKind Kind;
            public Transform Bone;
            public float HeightAtDeath;
            public float KilledAt;
            public int Tries;
        }

        private static readonly List<Corpse> _corpses = new List<Corpse>();
        private static float _nextCorpseCheck;

        private static void WatchCorpse(TrackedWavePredator entry)
        {
            if (entry.Zombie != null || entry.Ai == null) return;
            try
            {
                if (!entry.Ai.gameObject.activeInHierarchy) return;
                Wake(entry.Ai);
                SetDead(entry.Ai);
                Transform bone = FindBone(entry.Ai);
                if (bone == null) return;
                _corpses.Add(new Corpse { Ai = entry.Ai, Kind = entry.Kind, Bone = bone, HeightAtDeath = bone.position.y - entry.Ai.transform.position.y, KilledAt = Time.time });
            }
            catch (Exception ex) { MelonLogger.Warning($"[CoastalHorde] Туша {entry.Kind}: {ex.Message}"); }
        }

        /// <summary>Далёкому зверю игра выключает анимацию, и смерть может не проиграться.</summary>
        private static void Wake(BaseAi ai)
        {
            ai.m_ImposterDistanceOnScreen = Mathf.Max(ai.m_ImposterDistanceOnScreen, 400f);
            ai.m_ImposterDistanceOffScreen = Mathf.Max(ai.m_ImposterDistanceOffScreen, 400f);
            ai.m_ImposterAnimatorDisabled = false;
            Animator a = ai.m_Animator;
            if (a == null) return;
            a.enabled = true;
            a.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        private static Transform FindBone(BaseAi ai)
        {
            Transform best = null;
            int rank = 9;
            foreach (Transform t in ai.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                int r = n.Contains("pelvis") || n.Contains("hips") ? 0 : n.Contains("spine") ? 1 : n.Contains("head") ? 2 : 9;
                if (r < rank) { rank = r; best = t; }
            }
            return best;
        }

        public static void UpdateCorpses()
        {
            if (_corpses.Count == 0 || Time.time < _nextCorpseCheck) return;
            _nextCorpseCheck = Time.time + 0.5f;
            for (int i = _corpses.Count - 1; i >= 0; i--)
            {
                Corpse c = _corpses[i];
                try
                {
                    if (c.Ai == null || c.Bone == null || !c.Ai.gameObject.activeInHierarchy) { _corpses.RemoveAt(i); continue; }
                    // сразу после выстрела игра может сбросить признак смерти, поэтому первые секунды повторяем его
                    if (Time.time - c.KilledAt < 2.5f) SetDead(c.Ai);
                    if (Time.time - c.KilledAt < HordeRules.CorpseCheckSeconds * (c.Tries + 1)) continue;
                    float height = c.Bone.position.y - c.Ai.transform.position.y;
                    if (!HordeRules.CorpseStands(c.HeightAtDeath, height))
                    {
                        if (c.Tries > 0) MelonLogger.Msg($"[CoastalHorde] Туша {c.Kind} легла, попытка {c.Tries}.");
                        _corpses.RemoveAt(i);
                        continue;
                    }
                    LayDown(c, height);
                    if (++c.Tries >= 3) _corpses.RemoveAt(i);
                }
                catch (Exception ex)
                {
                    MelonLogger.Warning($"[CoastalHorde] Туша {c.Kind}: {ex.Message}");
                    _corpses.RemoveAt(i);
                }
            }
        }

        private static void LayDown(Corpse c, float height)
        {
            Animator a = c.Ai.m_Animator;
            MelonLogger.Msg($"[CoastalHorde] Туша {c.Kind} стоит (попытка {c.Tries + 1}): режим {c.Ai.GetAiMode()}, кость {c.Bone.name} {c.HeightAtDeath:F2} -> {height:F2} м, " +
                (a == null ? "аниматора нет" : $"аниматор {(a.enabled ? "включён" : "выключен")}, скорость {a.speed:F2}") + $", образ издалека {c.Ai.m_Imposter}.");
            Wake(c.Ai);
            if (c.Tries >= 2 || a == null)
            {
                // последнее средство: кладём тушу на бок
                c.Ai.transform.rotation = c.Ai.transform.rotation * Quaternion.Euler(0f, 0f, 90f);
                c.Ai.transform.position += Vector3.up * 0.35f;
                return;
            }
            if (a.speed < 0.1f) a.speed = 1f;
            if (c.Tries == 1) a.Rebind();
            SetDead(c.Ai);
        }

        private static void SetDead(BaseAi ai)
        {
            Animator a = ai.m_Animator;
            if (a == null) return;
            foreach (AnimatorControllerParameter p in a.parameters)
                if (p.type == AnimatorControllerParameterType.Bool && (p.nameHash == ai.m_AnimParameter_Dead || p.nameHash == ai.m_AnimParameter_Corpse))
                    a.SetBool(p.nameHash, true);
        }

        // ---------- дорога к игроку ----------

        /// <summary>
        /// Ведёт зверя к игроку. Приказ «проверь место» игра молча бросала, и зверь стоял в режиме Wander:
        /// теперь цель – точка, до которой есть дорога, а если зверь не сдвинулся, следующий приказ отдаётся другим способом.
        /// </summary>
        private static void LeadToPlayer(TrackedWavePredator entry, AiMode mode, Vector3 aiPos, Vector3 playerPos, float dist)
        {
            if (Time.time < entry.NextOrderTime) return;
            BaseAi ai = entry.Ai;
            MoveAgent ma = ai.GetMoveAgent();
            if (entry.Orders > 0)
            {
                float moved = Vector3.Distance(aiPos, entry.OrderPos);
                if (HordeRules.OrderFailed(moved))
                {
                    if (entry.Orders <= 6) MelonLogger.Msg($"[CoastalHorde] {entry.Kind} не пошёл ({OrderNameRu(entry.Order)}): режим {mode}, до игрока {dist:F0} м, " +
                        (ma == null ? "проводника нет." : $"проводник {(ma.IsEnabled() ? "включён" : "выключен")}, на сетке {ma.IsOnNavMesh()}, путь {ma.HasPath()}/{ma.GetPathState()}."));
                    entry.Order = (entry.Order + 1) % 3;
                }
                else if (!entry.OrderLogged)
                {
                    entry.OrderLogged = true;
                    MelonLogger.Msg($"[CoastalHorde] {entry.Kind} идёт ({OrderNameRu(entry.Order)}), режим {mode}, {moved:F0} м за {HordeRules.OrderSeconds:F1} с.");
                }
            }
            entry.Orders++;
            entry.OrderPos = aiPos;
            entry.NextOrderTime = Time.time + HordeRules.OrderSeconds;

            if (ma != null)
            {
                if (!ma.IsEnabled()) ma.Enable(true);
                if (!ma.IsOnNavMesh()) ma.Warp(aiPos, 22f, true, NavMesh.AllAreas);
            }
            Vector3 goal = OwnGoal(entry, aiPos, WayGoal(aiPos, playerPos));
            entry.Goal = goal;
            switch (entry.Order)
            {
                case 0:
                    ai.ForceInvestigatePos(goal);
                    if (mode == AiMode.Investigate) ai.SetInvestigatePos(goal);
                    else ai.SetAiMode(AiMode.Investigate);
                    break;
                case 1:
                    ai.StartPath(goal, Mathf.Max(ai.m_StalkCatchUpSpeed, 3f), null);
                    break;
                default:
                    ai.ForceWanderToPoint(goal);
                    break;
            }
        }

        private static string OrderNameRu(int order) => order == 0 ? "проверить место" : order == 1 ? "прямой путь" : "брести к точке";

        /// <summary>
        /// У каждого зверя своя точка рядом с игроком. Игра (MoveAgent.IsDestinationSafe) молча отбрасывает приказ,
        /// если другой живой зверь уже идёт в место ближе 2 м, поэтому к одной точке шёл только первый.
        /// </summary>
        private static Vector3 OwnGoal(TrackedWavePredator entry, Vector3 from, Vector3 goal)
        {
            var taken = new List<Vector3>();
            foreach (var other in LivingWavePredators)
            {
                if (other == entry || other.Zombie != null || other.Ai == null) continue;
                if (other.Goal.HasValue) taken.Add(other.Goal.Value);
                try
                {
                    MoveAgent ma = other.Ai.GetMoveAgent();
                    if (ma != null && ma.HasPath()) taken.Add(ma.GetDestination());
                }
                catch { }
            }
            if (IsFree(goal, taken)) return goal;
            Vector3 back = Vector3.ProjectOnPlane(from - goal, Vector3.up);
            float start = Mathf.Atan2(back.x, back.z);
            for (int i = 0; i < HordeRules.GoalSpots; i++)
            {
                var (angle, radius) = HordeRules.GoalSpot(i);
                Vector3 spot = goal + new Vector3(Mathf.Sin(start + angle), 0f, Mathf.Cos(start + angle)) * radius;
                if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.5f, NavMesh.AllAreas) && IsFree(hit.position, taken)) return hit.position;
            }
            return goal;
        }

        private static bool IsFree(Vector3 spot, List<Vector3> taken)
        {
            foreach (Vector3 t in taken)
                if (Vector3.Distance(spot, t) < HordeRules.GoalSpacing) return false;
            return true;
        }

        /// <summary>Самая близкая к игроку точка, куда зверь может дойти: сам игрок бывает на брёвнах, крыльце или скале.</summary>
        private static Vector3 WayGoal(Vector3 from, Vector3 player)
        {
            if (!NavMesh.SamplePosition(player, out NavMeshHit b, 8f, NavMesh.AllAreas)) return player;
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 6f, NavMesh.AllAreas)) return b.position;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path)) return b.position;
            var corners = path.corners;
            return corners.Length > 1 ? corners[corners.Length - 1] : b.position;
        }

        // ---------- медведь и лось: не больше двух захватов за волну ----------

        private static readonly Dictionary<PredatorKind, int> _beastGrabs = new Dictionary<PredatorKind, int>();

        private static void CountBeastGrab(int index)
        {
            var entry = LivingWavePredators[index];
            _beastGrabs.TryGetValue(entry.Kind, out int grabs);
            _beastGrabs[entry.Kind] = ++grabs;
            if (grabs < HordeRules.BeastMaxGrabs) return;
            _beastGrabs[entry.Kind] = 0;
            DestroyPredatorObjectCompletely(entry.Ai);
            LivingWavePredators.RemoveAt(index);
            RemoveOneFromAuthoritativeRemaining(entry.Kind);
            Announce($"Вы отбились: {WaveDefinitions.GetPredatorNameRu(entry.Kind)} уходит и больше не вернётся! Осталось угроз: {_authoritativeRemainingPredators.Count} / {TotalWaveEnemyCount}", 4.5f);
        }

        // ---------- застрявшие ----------

        /// <summary>Зверь упёрся в брёвна или обрыв и не приближается: выводим его туда, откуда есть путь к игроку.</summary>
        private static void FreeStuckBeast(TrackedWavePredator entry, AiMode mode, Vector3 aiPos, Vector3 playerPos, float dist)
        {
            if (entry.WayCheckTime <= 0f || mode == AiMode.Attack || mode == AiMode.Struggle || dist < HordeRules.StuckMeters)
            {
                StartWayCheck(entry, aiPos, playerPos, dist);
                return;
            }
            if (Time.time - entry.WayCheckTime < HordeRules.StuckSeconds) return;
            float moved = Vector3.Distance(aiPos, entry.WayCheckPos), playerMoved = Vector3.Distance(playerPos, entry.WayCheckPlayer), gained = entry.WayCheckDist - dist;
            if (!HordeRules.IsStuck(dist, moved, gained, playerMoved) || entry.Detours >= HordeRules.MaxDetours)
            {
                StartWayCheck(entry, aiPos, playerPos, dist);
                return;
            }
            if (InPlayerView(aiPos)) return; // не исчезает на глазах: ждём, пока игрок отвернётся

            float rear = GetPlayerCameraForwardAngleRad(out _, out _) + Mathf.PI;
            for (int i = 0; i < 6; i++)
            {
                Vector3 spot = FindPerimeterNavMeshPoint(playerPos, rear + UnityEngine.Random.Range(-1.2f, 1.2f), 48f, 70f);
                if (InPlayerView(spot) || !HasWay(spot, playerPos)) continue;
                RelocatePredatorToNavMesh(entry.Ai, spot);
                entry.NextOrderTime = 0f;
                entry.Orders = 0;
                LeadToPlayer(entry, mode, spot, playerPos, Vector3.Distance(spot, playerPos));
                entry.Detours++;
                entry.LastProgressPos = spot;
                entry.LastProgressCheckTime = Time.time;
                _tailSeconds = 0f;
                MelonLogger.Msg($"[CoastalHorde] {entry.Kind} застрял в {dist:F0} м ({mode}, прошёл {moved:F0} м), обход {entry.Detours}: теперь в {Vector3.Distance(spot, playerPos):F0} м.");
                StartWayCheck(entry, spot, playerPos, Vector3.Distance(spot, playerPos));
                return;
            }
            MelonLogger.Msg($"[CoastalHorde] {entry.Kind} застрял в {dist:F0} м ({mode}), обхода к игроку нет.");
            StartWayCheck(entry, aiPos, playerPos, dist);
        }

        private static void StartWayCheck(TrackedWavePredator entry, Vector3 aiPos, Vector3 playerPos, float dist)
        {
            entry.WayCheckTime = Time.time;
            entry.WayCheckPos = aiPos;
            entry.WayCheckPlayer = playerPos;
            entry.WayCheckDist = dist;
        }

        private static bool InPlayerView(Vector3 pos)
        {
            GetPlayerCameraForwardAngleRad(out Vector3 eye, out Vector3 gaze);
            Vector3 dir = Vector3.ProjectOnPlane(pos - eye, Vector3.up);
            return Vector3.Angle(gaze, dir) < 55f && !IsLineOfSightOccludedByTerrain(eye, pos);
        }

        /// <summary>Дорога доходит до игрока или хотя бы на расстояние выстрела: сам он может стоять на брёвнах.</summary>
        private static bool HasWay(Vector3 from, Vector3 to)
        {
            if (!NavMesh.SamplePosition(from, out NavMeshHit a, 4f, NavMesh.AllAreas) || !NavMesh.SamplePosition(to, out NavMeshHit b, 8f, NavMesh.AllAreas)) return false;
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path)) return false;
            var corners = path.corners;
            return corners.Length > 0 && Vector3.Distance(corners[corners.Length - 1], to) < HordeRules.WayEndMeters;
        }
    }
}
