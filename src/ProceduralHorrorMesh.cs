using System;
using System.Collections.Generic;
using UnityEngine;

namespace CoastalHordeSurvival
{
    /// <summary>
    /// Generates organic, wrinkled, tattered 3D cloth & claw meshes at runtime so Frozen Walkers
    /// have draped hoods, hunched ragged winter coats with torn hems, wrinkled sleeves/trousers,
    /// and gnarled claws — ZERO blocky Cubes, Cylinder rings, or untextured tubes!
    /// </summary>
    public static class ProceduralHorrorMesh
    {
        public static Mesh CreateTatteredCoatTorso(float widthScale, float coatTailDrop, int seed)
        {
            const int segs = 16;
            const int rings = 9;

            // Vertical profile from torn knee-level coat hem (-coatTailDrop) up to closed fur neck collar (+0.53m)
            float[] ringY =
            {
                -coatTailDrop,
                -coatTailDrop * 0.45f,
                0.02f,
                0.13f,
                0.25f,
                0.36f,
                0.44f,
                0.49f,
                0.535f
            };

            float[] ringRx =
            {
                0.23f * widthScale,
                0.21f * widthScale,
                0.19f * widthScale,
                0.185f * widthScale,
                0.215f * widthScale,
                0.245f * widthScale,
                0.235f * widthScale,
                0.155f * widthScale,
                0.095f * widthScale
            };

            float[] ringRz =
            {
                0.165f * widthScale,
                0.155f * widthScale,
                0.145f * widthScale,
                0.145f * widthScale,
                0.160f * widthScale,
                0.165f * widthScale,
                0.150f * widthScale,
                0.115f * widthScale,
                0.085f * widthScale
            };

            // Slight hunched forward curve in upper spine/shoulders
            float[] ringZOffset =
            {
                -0.01f,
                0.00f,
                0.00f,
                0.01f,
                0.022f,
                0.038f,
                0.048f,
                0.055f,
                0.060f
            };

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            float fSeed = seed * 1.73f;

            for (int r = 0; r < rings; r++)
            {
                float v = r / (float)(rings - 1);
                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float ang = u * Mathf.PI * 2f;

                    float wrinkle = 1.0f
                        + 0.065f * Mathf.Sin(ang * 3f + r * 0.9f + fSeed)
                        + 0.045f * Mathf.Cos(ang * 5f - r * 1.3f + fSeed * 0.7f);

                    float y = ringY[r];
                    // Jagged torn coat-tail rips on bottom two rings
                    if (r == 0)
                    {
                        float tear = 0.065f * Mathf.Sin(ang * 5f + fSeed) + 0.045f * Mathf.Cos(ang * 8f - fSeed);
                        y += tear;
                    }
                    else if (r == 1)
                    {
                        y += 0.025f * Mathf.Sin(ang * 5f + fSeed);
                    }

                    // Asymmetric hunched shoulder droop (one shoulder slightly lower/twisted)
                    if (r >= 5 && r <= 7)
                    {
                        y += Mathf.Cos(ang + fSeed) * 0.022f;
                    }

                    float x = Mathf.Cos(ang) * ringRx[r] * wrinkle;
                    float z = Mathf.Sin(ang) * ringRz[r] * wrinkle + ringZOffset[r];

                    verts.Add(new Vector3(x, y, z));
                    uvs.Add(new Vector2(u * 2.0f, v * 1.6f));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;

                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);

                    // Double-sided lower torn coat-tails so rips never look hollow from below
                    if (r <= 1)
                    {
                        tris.Add(i0); tris.Add(i1); tris.Add(i2);
                        tris.Add(i1); tris.Add(i3); tris.Add(i2);
                    }
                }
            }

            // Cap neck top so there is never an open hole
            int topCenterIdx = verts.Count;
            verts.Add(new Vector3(0f, ringY[rings - 1] + 0.01f, ringZOffset[rings - 1]));
            uvs.Add(new Vector2(0.5f, 1f));
            int topRingStart = (rings - 1) * stride;
            for (int s = 0; s < segs; s++)
            {
                tris.Add(topRingStart + s);
                tris.Add(topCenterIdx);
                tris.Add(topRingStart + s + 1);
            }

            return FinalizeMesh("HorrorTatteredParka", verts, uvs, tris);
        }

        /// <summary>
        /// Deep draped ragged hood/cowl that wraps over the crown, back, and sides of the skull,
        /// leaving an irregular shadowed front opening (+Z) so there is NEVER a floating ring or naked skull top.
        /// </summary>
        public static Mesh CreateDeepRaggedHood(Vector3 center, float radiusX, float radiusY, float radiusZ, int seed)
        {
            const int uSteps = 14;
            const int vSteps = 10;
            float fSeed = seed * 2.17f;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            // Azimuth sweeps from front-right edge (+40 deg from +Z) around the sides & back (-Z) to front-left edge (-40 deg from +Z)
            // Note: in Unity, +Z is angle PI/2 in (cos, sin) XZ plane; front opening is centered at PI/2.
            float startAz = Mathf.PI * 0.5f + 0.58f;
            float endAz = Mathf.PI * 2.5f - 0.58f;

            for (int iv = 0; iv <= vSteps; iv++)
            {
                float tv = iv / (float)vSteps; // 0 = lower neck collar tuck, 1 = overhanging brow / crown peak
                float elev = Mathf.Lerp(-0.86f, 1.50f, tv);

                for (int iu = 0; iu <= uSteps; iu++)
                {
                    float tu = iu / (float)uSteps;
                    float az = Mathf.Lerp(startAz, endAz, tu);

                    float cosEl = Mathf.Cos(elev);
                    float sinEl = Mathf.Sin(elev);

                    float fold = 1.0f
                        + 0.045f * Mathf.Sin(az * 4f + fSeed)
                        + 0.030f * Mathf.Cos(elev * 5f + az * 2f - fSeed);

                    float x = Mathf.Cos(az) * cosEl * radiusX * fold;
                    float y = sinEl * radiusY * fold;
                    float z = Mathf.Sin(az) * cosEl * radiusZ * fold;

                    // Overhanging pointed widow's-peak hood brow in front
                    if (tv > 0.66f)
                    {
                        float browPush = (tv - 0.66f) / 0.34f;
                        z += browPush * radiusZ * 0.56f;
                        y -= browPush * radiusY * 0.16f;
                    }

                    // Smoothly tuck lower hood cowl downward into coat collar (NEVER flare sideways like an umbrella!)
                    if (tv < 0.28f)
                    {
                        float tuck = (0.28f - tv) / 0.28f;
                        x *= (1f - tuck * 0.10f);
                        y -= tuck * radiusY * 0.32f;
                        z -= tuck * radiusZ * 0.08f;
                    }

                    verts.Add(center + new Vector3(x, y, z));
                    uvs.Add(new Vector2(tu * 1.4f, tv * 1.4f));
                }
            }

            int stride = uSteps + 1;
            int outerVertCount = verts.Count;

            // Duplicate vertices slightly inset for dark inner hood lining (double-sided!)
            for (int i = 0; i < outerVertCount; i++)
            {
                Vector3 dir = (verts[i] - center);
                verts.Add(center + dir * 0.94f);
                uvs.Add(uvs[i]);
            }

            for (int iv = 0; iv < vSteps; iv++)
            {
                for (int iu = 0; iu < uSteps; iu++)
                {
                    int a = iv * stride + iu;
                    int b = a + 1;
                    int c = a + stride;
                    int d = c + 1;

                    // Outer surface
                    tris.Add(a); tris.Add(c); tris.Add(b);
                    tris.Add(b); tris.Add(c); tris.Add(d);

                    // Inner surface (reversed winding)
                    int ia = outerVertCount + a;
                    int ib = outerVertCount + b;
                    int ic = outerVertCount + c;
                    int id = outerVertCount + d;
                    tris.Add(ia); tris.Add(ib); tris.Add(ic);
                    tris.Add(ib); tris.Add(id); tris.Add(ic);
                }
            }

            return FinalizeMesh("HorrorDeepHood", verts, uvs, tris);
        }

        /// <summary>
        /// Organic wrinkled sleeve or trouser segment extending downward from Y=0 to Y=-length.
        /// </summary>
        public static Mesh CreateWrinkledLimbSegment(float rTop, float rMid, float rBot, float length, int seed, bool tatteredCuff)
        {
            const int segs = 10;
            const int rings = 6;
            float fSeed = seed * 1.37f;

            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            for (int r = 0; r < rings; r++)
            {
                float t = r / (float)(rings - 1);
                float radius = t < 0.5f
                    ? Mathf.Lerp(rTop, rMid, t * 2f)
                    : Mathf.Lerp(rMid, rBot, (t - 0.5f) * 2f);

                for (int s = 0; s <= segs; s++)
                {
                    float u = s / (float)segs;
                    float ang = u * Mathf.PI * 2f;

                    float crease = 1.0f + 0.08f * Mathf.Sin(ang * 3f + r * 1.7f + fSeed)
                                        + 0.05f * Mathf.Cos(t * Mathf.PI * 4f + ang * 2f);
                    float y = -t * length;
                    if (tatteredCuff && r == rings - 1)
                    {
                        y -= 0.028f * Mathf.Abs(Mathf.Sin(ang * 4f + fSeed));
                    }

                    verts.Add(new Vector3(Mathf.Cos(ang) * radius * crease, y, Mathf.Sin(ang) * radius * crease));
                    uvs.Add(new Vector2(u, t * 1.4f));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings - 1; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;

                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            return FinalizeMesh("HorrorWrinkledLimb", verts, uvs, tris);
        }

        /// <summary>
        /// Gnarled frostbitten claw hand with elongated hooked fingers.
        /// </summary>
        public static Mesh CreateGnarledClawHand()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void AddTaperedFinger(Vector3 root, Vector3 mid, Vector3 tip, float rBase, float rMid)
            {
                const int sides = 5;
                int baseStart = verts.Count;
                Vector3[] pts = { root, mid, tip };
                float[] rads = { rBase, rMid, 0.004f };

                for (int p = 0; p < 3; p++)
                {
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = (s / (float)sides) * Mathf.PI * 2f;
                        verts.Add(pts[p] + new Vector3(Mathf.Cos(a) * rads[p], 0f, Mathf.Sin(a) * rads[p]));
                        uvs.Add(new Vector2(s / (float)sides, p * 0.5f));
                    }
                }

                int st = sides + 1;
                for (int p = 0; p < 2; p++)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        int i0 = baseStart + p * st + s;
                        int i1 = i0 + 1;
                        int i2 = i0 + st;
                        int i3 = i2 + 1;
                        tris.Add(i0); tris.Add(i1); tris.Add(i2);
                        tris.Add(i1); tris.Add(i3); tris.Add(i2);
                    }
                }
            }

            // Palm core
            AddTaperedFinger(new Vector3(0f, 0.02f, 0f), new Vector3(0f, -0.05f, 0.01f), new Vector3(0f, -0.09f, 0.015f), 0.042f, 0.038f);
            // 4 hooked claw fingers + thumb
            AddTaperedFinger(new Vector3(-0.028f, -0.07f, 0.01f), new Vector3(-0.034f, -0.13f, 0.035f), new Vector3(-0.030f, -0.175f, 0.012f), 0.013f, 0.009f);
            AddTaperedFinger(new Vector3(-0.009f, -0.075f, 0.015f), new Vector3(-0.010f, -0.145f, 0.042f), new Vector3(-0.008f, -0.195f, 0.016f), 0.014f, 0.009f);
            AddTaperedFinger(new Vector3(0.011f, -0.075f, 0.015f), new Vector3(0.013f, -0.142f, 0.040f), new Vector3(0.011f, -0.188f, 0.015f), 0.013f, 0.009f);
            AddTaperedFinger(new Vector3(0.028f, -0.07f, 0.008f), new Vector3(0.034f, -0.125f, 0.032f), new Vector3(0.030f, -0.165f, 0.010f), 0.011f, 0.008f);
            AddTaperedFinger(new Vector3(-0.036f, -0.035f, 0.018f), new Vector3(-0.055f, -0.085f, 0.042f), new Vector3(-0.046f, -0.122f, 0.030f), 0.014f, 0.009f);

            return FinalizeMesh("HorrorGnarledClaw", verts, uvs, tris);
        }

        /// <summary>
        /// Sculpted symmetrical 10-point jagged branching stag/wendigo bone antlers (~0.72m wide span)
        /// so the Wendigo silhouette has unmistakable terrifying branching horns rising from its bone skull mask!
        /// </summary>
        public static Mesh CreateWendigoAntlerCrown()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();

            void AddCurvedBoneTine(Vector3[] path, float[] radii)
            {
                const int sides = 6;
                int baseStart = verts.Count;
                int count = path.Length;

                for (int p = 0; p < count; p++)
                {
                    Vector3 tangent;
                    if (p == 0) tangent = (path[1] - path[0]).normalized;
                    else if (p == count - 1) tangent = (path[p] - path[p - 1]).normalized;
                    else tangent = (path[p + 1] - path[p - 1]).normalized;

                    Vector3 upRef = Mathf.Abs(Vector3.Dot(tangent, Vector3.up)) > 0.92f ? Vector3.forward : Vector3.up;
                    Vector3 sideA = Vector3.Cross(tangent, upRef).normalized;
                    Vector3 sideB = Vector3.Cross(tangent, sideA).normalized;

                    for (int s = 0; s <= sides; s++)
                    {
                        float a = (s / (float)sides) * Mathf.PI * 2f;
                        Vector3 offset = (sideA * Mathf.Cos(a) + sideB * Mathf.Sin(a)) * radii[p];
                        verts.Add(path[p] + offset);
                        uvs.Add(new Vector2(s / (float)sides, p / (float)(count - 1)));
                    }
                }

                int st = sides + 1;
                for (int p = 0; p < count - 1; p++)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        int i0 = baseStart + p * st + s;
                        int i1 = i0 + 1;
                        int i2 = i0 + st;
                        int i3 = i2 + 1;
                        tris.Add(i0); tris.Add(i2); tris.Add(i1);
                        tris.Add(i1); tris.Add(i2); tris.Add(i3);
                    }
                }
            }

            for (int sign = -1; sign <= 1; sign += 2)
            {
                float sx = sign;
                // Main sweeping antler beam (rises out, slightly back, then sweeps forward & up to sharp crown point)
                AddCurvedBoneTine(
                    new[]
                    {
                        new Vector3(0.045f * sx, 0.00f, 0.01f),
                        new Vector3(0.135f * sx, 0.07f, -0.03f),
                        new Vector3(0.245f * sx, 0.16f, -0.04f),
                        new Vector3(0.325f * sx, 0.27f, 0.02f),
                        new Vector3(0.355f * sx, 0.39f, 0.09f)
                    },
                    new[] { 0.022f, 0.018f, 0.015f, 0.011f, 0.003f });

                // Forward menacing brow tine
                AddCurvedBoneTine(
                    new[]
                    {
                        new Vector3(0.105f * sx, 0.05f, -0.01f),
                        new Vector3(0.130f * sx, 0.11f, 0.09f),
                        new Vector3(0.115f * sx, 0.18f, 0.17f)
                    },
                    new[] { 0.014f, 0.010f, 0.003f });

                // Mid upward bayonet tine
                AddCurvedBoneTine(
                    new[]
                    {
                        new Vector3(0.215f * sx, 0.13f, -0.03f),
                        new Vector3(0.235f * sx, 0.25f, 0.04f),
                        new Vector3(0.220f * sx, 0.35f, 0.10f)
                    },
                    new[] { 0.013f, 0.009f, 0.003f });

                // Upper inner royal fork tine
                AddCurvedBoneTine(
                    new[]
                    {
                        new Vector3(0.300f * sx, 0.24f, 0.00f),
                        new Vector3(0.285f * sx, 0.35f, -0.02f),
                        new Vector3(0.265f * sx, 0.44f, 0.02f)
                    },
                    new[] { 0.011f, 0.008f, 0.003f });

                // Outer rear jagged spur
                AddCurvedBoneTine(
                    new[]
                    {
                        new Vector3(0.265f * sx, 0.18f, -0.04f),
                        new Vector3(0.355f * sx, 0.23f, -0.10f),
                        new Vector3(0.405f * sx, 0.31f, -0.11f)
                    },
                    new[] { 0.011f, 0.008f, 0.003f });
            }

            return FinalizeMesh("HorrorWendigoAntlers", verts, uvs, tris);
        }

        private static Mesh FinalizeMesh(string name, List<Vector3> verts, List<Vector2> uvs, List<int> tris)
        {
            var mesh = new Mesh
            {
                name = name,
                vertices = verts.ToArray(),
                uv = uvs.ToArray(),
                triangles = tris.ToArray()
            };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
