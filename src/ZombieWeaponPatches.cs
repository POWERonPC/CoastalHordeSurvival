using System;
using HarmonyLib;
using Il2Cpp;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>
    /// Connects all native TLD weapons (Rifles, Revolvers, Bows & Arrows, Flare Gun Shells, and Noisemaker Grenades)
    /// directly to FrozenZombieManager hitboxes with full headshot detection!
    /// </summary>
    public static class ZombieWeaponPatches
    {
        [HarmonyPatch(typeof(vp_Bullet), nameof(vp_Bullet.Start))]
        public static class VpBulletStartPatch
        {
            public static void Postfix(vp_Bullet __instance)
            {
                try
                {
                    if (__instance == null || FrozenZombieManager.ActiveZombies.Count == 0)
                        return;

                    Vector3 origin = __instance.transform.position;
                    Vector3 dir = __instance.transform.forward;
                    float maxRange = Mathf.Clamp(__instance.Range > 1f ? __instance.Range : 220f, 20f, 280f);

                    // Slight 0.065m bullet sphere-cast along exact bullet ray for crisp iron-sight hit registration!
                    var hits = Physics.SphereCastAll(origin, 0.065f, dir, maxRange);
                    if (hits == null || hits.Length == 0) return;

                    // Find closest solid wall/terrain distance AND closest zombie hitbox distance
                    float closestBlockerDist = float.MaxValue;
                    float closestZombieDist = float.MaxValue;
                    FrozenZombieEntity hitZombie = null;
                    bool hitHead = false;
                    RaycastHit bestZombieHit = default;

                    for (int i = 0; i < hits.Length; i++)
                    {
                        var h = hits[i];
                        var col = h.collider;
                        if (col == null || col.isTrigger) continue;

                        if (FrozenZombieManager.TryFindZombieByCollider(col, out FrozenZombieEntity z, out bool isHead))
                        {
                            // Prioritize headshot if the bullet ray clips both head and upper shoulder within 0.28m
                            float effectiveDist = isHead ? (h.distance - 0.28f) : h.distance;
                            if (effectiveDist < closestZombieDist)
                            {
                                closestZombieDist = effectiveDist;
                                hitZombie = z;
                                hitHead = isHead;
                                bestZombieHit = h;
                            }
                        }
                        else
                        {
                            // Ignore player's own character controller & loose gear items
                            if (h.distance > 0.8f &&
                                col.GetComponentInParent<PlayerManager>() == null &&
                                col.GetComponentInParent<vp_FPSPlayer>() == null &&
                                col.GetComponentInParent<GearItem>() == null &&
                                h.distance < closestBlockerDist)
                            {
                                closestBlockerDist = h.distance;
                            }
                        }
                    }

                    if (hitZombie != null && bestZombieHit.distance <= closestBlockerDist + 0.15f)
                    {
                        bool isRevolver = (__instance.m_GunType == GunType.Revolver);
                        float baseDmg = isRevolver ? 48f : 98f;
                        string weaponName = isRevolver ? "Револьвер" : "Винтовка";

                        try { __instance.SpawnImpactEffects(bestZombieHit); } catch { }
                        FrozenZombieManager.ApplyWeaponDamage(hitZombie, baseDmg, hitHead, bestZombieHit.point, weaponName);
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(ArrowItem), nameof(ArrowItem.HandleCollisionWithObject))]
        public static class ArrowCollisionPatch
        {
            public static void Postfix(ArrowItem __instance, GameObject collider, Vector3 collisionPoint)
            {
                try
                {
                    if (collider == null || FrozenZombieManager.ActiveZombies.Count == 0)
                        return;

                    var col = collider.GetComponent<Collider>();
                    if (FrozenZombieManager.TryFindZombieByCollider(col, out FrozenZombieEntity z, out bool isHead))
                    {
                        if (!isHead && collisionPoint.y >= z.Position.y + 1.44f)
                            isHead = true;

                        FrozenZombieManager.ApplyWeaponDamage(z, 108f, isHead, collisionPoint, "Лук");
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(FlareGunRoundItem), nameof(FlareGunRoundItem.HandleCollisionWithObject))]
        public static class FlareGunCollisionPatch
        {
            public static void Postfix(GameObject colliderGO, Vector3 collisionPoint)
            {
                try
                {
                    if (colliderGO == null || FrozenZombieManager.ActiveZombies.Count == 0)
                        return;

                    var col = colliderGO.GetComponent<Collider>();
                    if (FrozenZombieManager.TryFindZombieByCollider(col, out FrozenZombieEntity z, out bool isHead))
                    {
                        FrozenZombieManager.ApplyWeaponDamage(z, 195f, isHead, collisionPoint, "Сигнальная ракетница");
                    }
                }
                catch { }
            }
        }

        [HarmonyPatch(typeof(NoiseMakerItem), nameof(NoiseMakerItem.PerformDamageToAllInRange))]
        public static class NoiseMakerBlastPatch
        {
            public static void Postfix(NoiseMakerItem __instance)
            {
                try
                {
                    if (__instance == null || FrozenZombieManager.ActiveZombies.Count == 0)
                        return;

                    float radius = Mathf.Max(6.5f, __instance.m_AIDamageRadius);
                    FrozenZombieManager.ApplyExplosionDamageInRadius(__instance.transform.position, radius, 225f);
                }
                catch { }
            }
        }
    }
}
