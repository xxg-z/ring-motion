using System.Collections.Generic;
using UnityEngine;

namespace RingPark
{
    public enum HazardKind { Hurdle, Wall, Mover }

    public class Hazard
    {
        public HazardKind kind;
        public GameObject go;
        public float z, halfDepth, halfWidth, x, topY;
        public bool broken;
        // 移动障碍
        public float baseX, amp, speed, phase;
        public bool spins;

        public void Tick(float t)
        {
            if (kind != HazardKind.Mover || go == null) return;
            x = baseX + Mathf.Sin(t * speed + phase) * amp;
            var p = go.transform.position;
            p.x = x;
            go.transform.position = p;
            if (spins) go.transform.Rotate(Vector3.up, 90f * Time.deltaTime, Space.World);
        }
    }

    public class CrystalPick
    {
        public GameObject go;
        public Vector3 basePos;
        public bool taken;
        public float phase;
    }

    /// <summary>
    /// 程序化生成一条 3D 跑酷跑道：地面、缺口、矮障、石障、移动障碍、水晶、终点门、环境装饰。
    /// 全部使用 3D Game Kit 的美术资源，运行时按包围盒自动缩放对齐，保证路面永远在 y=0。
    /// </summary>
    public class TrackBuilder
    {
        public const float TrackWidth = 10.4f;
        public const float HalfLane = 3.9f;

        public GameObject root;
        Transform statics, dynamic, cols;
        readonly List<float[]> tiles = new List<float[]>();   // [zStart, depth]
        public readonly List<Hazard> hazards = new List<Hazard>();
        public readonly List<CrystalPick> crystals = new List<CrystalPick>();
        public float finishZ;
        public float levelLength;
        public Vector3 spawn = new Vector3(0f, 0.2f, 3f);

        ParkourPalette pal;
        System.Random rng;

        public void Build(LevelDef lv, Transform parent, ParkourPalette palette, int seed)
        {
            pal = palette;
            rng = new System.Random(seed);
            levelLength = lv.length;

            root = new GameObject("Track_L" + lv.index);
            root.transform.SetParent(parent, false);
            statics = NewChild("Statics");
            dynamic = NewChild("Dynamic");
            cols = NewChild("Cols");

            BuildEnvironment(lv);

            // ---- 起跑区 ----
            float z = 0f;
            for (int i = 0; i < 3; i++) z += SpawnGround(z, TrackWidth, 13f);
            spawn = new Vector3(0f, 0.15f, 4f);

            float progT = 0f;
            float lastGapEnd = 0f;
            while (z < lv.length)
            {
                progT = Mathf.Clamp01(z / Mathf.Max(1f, lv.length));
                float diff = 0.55f + 0.65f * progT;   // 越往后越密

                float r = (float)rng.NextDouble();
                float pGap = lv.gapChance * diff;
                float pHurdle = lv.hurdleChance * diff;
                float pWall = lv.wallChance * (0.6f + 0.8f * progT);
                float pMover = lv.moverChance * (0.5f + 0.9f * progT);

                if (r < pGap && z - lastGapEnd > 18f)
                {
                    // 缺口：跳过
                    float gapLen = Mathf.Clamp(lv.baseSpeed * 0.46f, 5.0f, 8.6f) + (float)rng.NextDouble() * 1.2f;
                    SpawnCrystalArc(z, gapLen, 4);
                    z += gapLen;
                    lastGapEnd = z;
                    z += SpawnGround(z, TrackWidth, 9f);
                }
                else if (r < pGap + pHurdle)
                {
                    z = SpawnGround(z, TrackWidth, 12f);
                    SpawnHurdles(z - 6.5f, lv);
                }
                else if (r < pGap + pHurdle + pWall)
                {
                    z = SpawnGround(z, TrackWidth, 13f);
                    SpawnWall(z - 6.0f);
                    z = SpawnGround(z, TrackWidth, 9f);
                }
                else if (r < pGap + pHurdle + pWall + pMover)
                {
                    z = SpawnGround(z, TrackWidth, 13f);
                    SpawnMover(z - 6.0f);
                    z = SpawnGround(z, TrackWidth, 8f);
                }
                else
                {
                    // 平跑段 + 顺路水晶
                    int n = 1 + rng.Next(0, 2);
                    for (int i = 0; i < n; i++)
                    {
                        z += SpawnGround(z, TrackWidth, 12f);
                        if (rng.NextDouble() < 0.55)
                            SpawnCrystalLine(z - 6f - 3f * (1 - i), lv.baseSpeed);
                    }
                }
            }

            // ---- 终点区 ----
            for (int i = 0; i < 3; i++) z += SpawnGround(z, TrackWidth, 13f);
            finishZ = z - 10f;
            SpawnGate(finishZ);

            StaticBatchingUtility.Combine(statics.gameObject);
        }

        Transform NewChild(string n)
        {
            var go = new GameObject(n);
            go.transform.SetParent(root.transform, false);
            return go.transform;
        }

        // ---------------------------------------------------------------- 地面
        float SpawnGround(float zStart, float width, float minDepth)
        {
            GameObject prefab = Pick(pal.groundTiles);
            GameObject inst = Instantiate(prefab, statics, 0f);
            if (inst == null) return minDepth;

            float yaw = rng.Next(0, 4) * 90f;
            inst.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            Bounds b = BoundsOf(inst);
            float s = Mathf.Max(width / Mathf.Max(0.01f, b.size.x), minDepth / Mathf.Max(0.01f, b.size.z));
            inst.transform.localScale = inst.transform.localScale * s;
            b = BoundsOf(inst);

            float depth = b.size.z;
            inst.transform.position += new Vector3(-b.center.x, -b.max.y, zStart - b.min.z);

            // 碰撞盒（顶面固定在 y=0）
            var colGo = new GameObject("GroundCol");
            colGo.transform.SetParent(cols, false);
            var bc = colGo.AddComponent<BoxCollider>();
            bc.size = new Vector3(width, 3f, depth);
            colGo.transform.position = new Vector3(0f, -1.5f, zStart + depth * 0.5f);

            tiles.Add(new[] { zStart, depth });
            DecorateTile(zStart, depth);
            return depth;
        }

        void DecorateTile(float z0, float depth)
        {
            // 路侧植被（离路心至少 8 米，避免挡镜头）
            int n = 1 + rng.Next(0, 3);
            for (int i = 0; i < n; i++)
            {
                var prefab = Pick(pal.vegetation);
                if (prefab == null) continue;
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                float x = side * (8f + (float)rng.NextDouble() * 12f);
                float z = z0 + (float)rng.NextDouble() * depth;
                var go = Instantiate(prefab, statics, 0f);
                if (go == null) continue;
                go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                ScaleToHeight(go, 3.2f + (float)rng.NextDouble() * 4.2f);
                PlaceOnGround(go, new Vector3(x, -0.3f, z));
            }

            // 小花小草
            if (rng.NextDouble() < 0.75)
            {
                var prefab = Pick(pal.props);
                if (prefab != null)
                {
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    var go = Instantiate(prefab, statics, 0f);
                    if (go != null)
                    {
                        go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                        ScaleToHeight(go, 0.5f + (float)rng.NextDouble() * 1.2f);
                        PlaceOnGround(go, new Vector3(side * (TrackWidth * 0.5f - 0.6f - (float)rng.NextDouble() * 2.2f), 0f,
                                                      z0 + (float)rng.NextDouble() * depth));
                    }
                }
            }

            // 远处岩壁 / 悬空石，制造浮空古道的纵深感
            if (rng.NextDouble() < 0.9)
            {
                var prefab = Pick(pal.rocks);
                if (prefab != null)
                {
                    float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                    var go = Instantiate(prefab, statics, 0f);
                    if (go != null)
                    {
                        go.transform.rotation = Quaternion.Euler(
                            (float)rng.NextDouble() * 25f - 12f, (float)rng.NextDouble() * 360f, (float)rng.NextDouble() * 25f - 12f);
                        ScaleToMaxDim(go, 12f + (float)rng.NextDouble() * 16f);
                        go.transform.position = new Vector3(side * (20f + (float)rng.NextDouble() * 34f),
                                                           -12f - (float)rng.NextDouble() * 16f,
                                                           z0 + (float)rng.NextDouble() * depth);
                    }
                }
            }
        }

        void PlaceOnGround(GameObject go, Vector3 posTop)
        {
            Bounds b = BoundsOf(go);
            go.transform.position += new Vector3(posTop.x - b.center.x, posTop.y - b.min.y, posTop.z - b.center.z);
        }

        // ---------------------------------------------------------------- 障碍
        void SpawnHurdles(float z, LevelDef lv)
        {
            int count = lv.index >= 6 ? (rng.NextDouble() < 0.45 ? 2 : 1) : 1;
            for (int i = 0; i < count; i++)
            {
                var holder = new GameObject("Hurdle");
                holder.transform.SetParent(dynamic, false);
                float zz = z + i * 3.4f;
                float width = 3.6f + (float)rng.NextDouble() * 2.6f;
                int rocks = 3 + rng.Next(0, 3);
                for (int k = 0; k < rocks; k++)
                {
                    float t = (k + 0.5f) / rocks;
                    float lx = -width * 0.5f + t * width;
                    var prefab = pal.hurdlePrefab != null ? pal.hurdlePrefab : Pick(pal.rocks);
                    if (prefab == null) break;
                    var go = Instantiate(prefab, holder.transform, 0f);
                    if (go == null) continue;
                    go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    ScaleToHeight(go, 1.05f + (float)rng.NextDouble() * 0.45f);
                    PlaceOnGround(go, new Vector3(lx + (float)rng.NextDouble() * 0.4f, 0f, zz + (float)rng.NextDouble() * 0.5f));
                    go.transform.SetParent(holder.transform, true);
                }

                float halfW = Mathf.Min(HalfLane - 0.3f, width * 0.5f);
                float x = count == 1
                    ? ((float)rng.NextDouble() * 2f - 1f) * (HalfLane - halfW)
                    : (i == 0 ? -(HalfLane * 0.55f) : HalfLane * 0.55f);
                holder.transform.position = new Vector3(x, 0f, 0f);

                hazards.Add(new Hazard
                {
                    kind = HazardKind.Hurdle, go = holder,
                    z = zz, halfDepth = 1.5f, halfWidth = halfW, x = x, topY = 1.35f
                });
            }
        }

        void SpawnWall(float z)
        {
            var prefab = pal.boxPrefab != null ? pal.boxPrefab : pal.hurdlePrefab;
            if (prefab == null) return;
            var holder = new GameObject("Wall");
            holder.transform.SetParent(dynamic, false);
            holder.transform.position = new Vector3(0f, 0f, z);

            int n = 6;
            float boxW = TrackWidth / n;
            for (int k = 0; k < n; k++)
            {
                var go = Instantiate(prefab, holder.transform, 0f);
                if (go == null) continue;
                FitToSize(go, boxW * 1.02f, 2.5f + (float)rng.NextDouble() * 0.4f, 1.7f);
                PlaceOnGround(go, new Vector3(-TrackWidth * 0.5f + (k + 0.5f) * boxW, 0f, z));
                go.transform.SetParent(holder.transform, true);
            }
            hazards.Add(new Hazard
            {
                kind = HazardKind.Wall, go = holder, z = z,
                halfDepth = 1.1f, halfWidth = TrackWidth * 0.5f, x = 0f, topY = 2.4f
            });
        }

        void SpawnMover(float z)
        {
            var prefab = pal.boxPrefab != null ? pal.boxPrefab : Pick(pal.rocks);
            if (prefab == null) return;
            var go = Instantiate(prefab, dynamic, 0f);
            if (go == null) return;
            FitToSize(go, 2.7f, 1.9f, 1.7f);
            PlaceOnGround(go, new Vector3(0f, 0f, z));
            hazards.Add(new Hazard
            {
                kind = HazardKind.Mover, go = go, z = z,
                halfDepth = 1.1f, halfWidth = 1.35f, x = 0f, topY = 1.9f,
                baseX = 0f, amp = HalfLane - 0.6f,
                speed = 0.9f + (float)rng.NextDouble() * 0.7f,
                phase = (float)rng.NextDouble() * 6.28f, spins = true
            });
        }

        // ---------------------------------------------------------------- 收集物
        void SpawnCrystalLine(float z, float speed)
        {
            int n = 3 + rng.Next(0, 3);
            float x = (float)rng.NextDouble() * (HalfLane * 1.6f) - HalfLane * 0.8f;
            for (int i = 0; i < n; i++) AddCrystal(new Vector3(x, 1.05f, z + i * 3.4f));
        }

        void SpawnCrystalArc(float zStart, float gapLen, int count)
        {
            for (int i = 0; i < count; i++)
            {
                float t = (i + 1f) / (count + 1f);
                float y = 1.0f + Mathf.Sin(t * Mathf.PI) * 1.5f;
                AddCrystal(new Vector3(0f, y, zStart + t * gapLen));
            }
        }

        void AddCrystal(Vector3 p)
        {
            GameObject go = null;
            if (pal.crystalPrefab != null) go = Instantiate(pal.crystalPrefab, dynamic, 1.1f);
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                var c = go.GetComponent<Collider>(); if (c != null) Object.Destroy(c);
                go.transform.SetParent(dynamic, false);
                go.transform.localScale = Vector3.one * 0.55f;
                go.GetComponent<Renderer>().material.color = new Color(0.45f, 0.95f, 1f);
            }
            go.transform.position = p;
            crystals.Add(new CrystalPick { go = go, basePos = p, phase = (float)rng.NextDouble() * 6.28f });
        }

        void SpawnGate(float z)
        {
            GameObject go = null;
            if (pal.gatePrefab != null)
            {
                go = Instantiate(pal.gatePrefab, dynamic, 0f);
                if (go != null)
                {
                    FitToSize(go, TrackWidth * 1.5f, 8.5f, 3f);
                    PlaceOnGround(go, new Vector3(0f, 0f, z));
                }
            }
            if (go == null)
            {
                go = new GameObject("FinishGate");
                go.transform.SetParent(dynamic, false);
                go.transform.position = new Vector3(0f, 0f, z);
                for (int i = -1; i <= 1; i += 2)
                {
                    var pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(pillar.GetComponent<Collider>());
                    pillar.transform.SetParent(go.transform, false);
                    pillar.transform.localScale = new Vector3(0.8f, 6f, 0.8f);
                    pillar.transform.localPosition = new Vector3(i * 4.6f, 3f, 0f);
                    pillar.GetComponent<Renderer>().material.color = new Color(0.95f, 0.85f, 0.55f);
                }
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(go.transform, false);
                beam.transform.localScale = new Vector3(10f, 0.7f, 0.7f);
                beam.transform.localPosition = new Vector3(0f, 6.2f, 0f);
                beam.GetComponent<Renderer>().material.color = new Color(0.95f, 0.85f, 0.55f);
            }
        }

        // ---------------------------------------------------------------- 环境
        void BuildEnvironment(LevelDef lv)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = lv.fogColor;
            RenderSettings.fogDensity = lv.fogDensity;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = lv.fogColor * 1.05f;
            RenderSettings.ambientEquatorColor = lv.fogColor * 0.85f;
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.20f, 0.18f);

            if (pal.skyboxPrefab != null) InstantiateRaw(pal.skyboxPrefab, root.transform, 0f);
            if (pal.dustPrefab != null)
            {
                var go = InstantiateRaw(pal.dustPrefab, root.transform, 0f);
                if (go != null) go.transform.position = new Vector3(0f, 3f, lv.length * 0.35f);
            }
            if (pal.firefliesPrefab != null)
            {
                var go = InstantiateRaw(pal.firefliesPrefab, root.transform, 0f);
                if (go != null) go.transform.position = new Vector3(0f, 2f, lv.length * 0.55f);
            }
            if (pal.butterflyPrefab != null)
            {
                var go = InstantiateRaw(pal.butterflyPrefab, root.transform, 0f);
                if (go != null) go.transform.position = new Vector3(2f, 1.5f, 12f);
            }
            if (RenderSettings.skybox == null)
            {
                var def = Resources.GetBuiltinResource<Material>("Default-Skybox.mat");
                if (def != null)
                {
                    var m = new Material(def);
                    m.SetColor("_SkyTint", lv.fogColor * 0.9f);
                    RenderSettings.skybox = m;
                }
            }
        }

        // ---------------------------------------------------------------- 工具
        GameObject Pick(GameObject[] arr)
        {
            if (arr == null || arr.Length == 0) return null;
            for (int i = 0; i < 6; i++)
            {
                var g = arr[rng.Next(0, arr.Length)];
                if (g != null) return g;
            }
            return null;
        }

        GameObject InstantiateRaw(GameObject prefab, Transform parent, float tint)
        {
            try
            {
                var go = Object.Instantiate(prefab, parent);
                go.name = prefab.name;
                return go;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[RingPark] 实例化失败 " + prefab.name + " : " + e.Message);
                return null;
            }
        }

        GameObject Instantiate(GameObject prefab, Transform parent, float tint)
        {
            try
            {
                var go = Object.Instantiate(prefab, parent);
                go.name = prefab.name;
                Strip(go);
                if (tint > 0f) Tint(go, tint);
                return go;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[RingPark] 实例化失败 " + prefab.name + " : " + e.Message);
                return null;
            }
        }

        /// <summary>把 Kit 自带的玩法脚本/碰撞体/刚体/音频全部停用，只留纯美术（不用 Destroy，避免组件依赖报错刷日志）。</summary>
        static void Strip(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                if (mb is Animator) continue;
                try { mb.enabled = false; } catch { }
            }
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
            {
                if (c == null) continue;
                try { c.enabled = false; } catch { }
            }
            foreach (var r in go.GetComponentsInChildren<Rigidbody>(true))
            {
                if (r == null) continue;
                try { r.isKinematic = true; r.detectCollisions = false; } catch { }
            }
            foreach (var a in go.GetComponentsInChildren<AudioSource>(true))
            {
                if (a == null) continue;
                try { a.enabled = false; } catch { }
            }
            foreach (var lt in go.GetComponentsInChildren<Light>(true))
            {
                if (lt != null && lt.type != LightType.Directional) lt.enabled = false;
            }
        }

        static void Tint(GameObject go, float amount)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null) continue;
                var mats = r.sharedMaterials;
                if (mats == null) continue;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    var m = new Material(mats[i]);
                    if (m.HasProperty("_Color"))
                    {
                        var c = m.GetColor("_Color");
                        m.SetColor("_Color", new Color(c.r * amount, c.g * amount, c.b * amount, c.a));
                    }
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }

        static Bounds BoundsOf(GameObject go)
        {
            bool has = false;
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null || !r.enabled) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (r == null || !r.enabled) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            if (!has)
            {
                Vector3 p = go.transform.position;
                b = new Bounds(p, new Vector3(1f, 1f, 1f));
            }
            return b;
        }

        static void ScaleToHeight(GameObject go, float h)
        {
            Bounds b = BoundsOf(go);
            if (b.size.y < 0.01f) return;
            float s = h / b.size.y;
            if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0.0001f) return;
            go.transform.localScale = go.transform.localScale * s;
        }

        static void ScaleToMaxDim(GameObject go, float target)
        {
            Bounds b = BoundsOf(go);
            float m = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (m < 0.01f) return;
            float s = target / m;
            if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0.0001f) return;
            go.transform.localScale = go.transform.localScale * s;
        }

        static void FitToSize(GameObject go, float width, float height, float depth)
        {
            Bounds b = BoundsOf(go);
            float s = Mathf.Min(width / Mathf.Max(0.01f, b.size.x),
                                Mathf.Min(height / Mathf.Max(0.01f, b.size.y),
                                          depth / Mathf.Max(0.01f, b.size.z)));
            if (float.IsNaN(s) || float.IsInfinity(s) || s <= 0.0001f) s = 1f;
            go.transform.localScale = go.transform.localScale * s;
        }

        // ---------------------------------------------------------------- 目标保底
        /// <summary>关卡如果随机生成的水晶不够，就沿跑道补足，保证关卡目标可完成。</summary>
        public void EnsureCrystals(int need)
        {
            int guard = 0;
            while (crystals.Count < need && guard++ < 200)
            {
                float z = 20f + (float)rng.NextDouble() * Mathf.Max(20f, levelLength - 30f);
                z = SnapToSafe(z);
                float x = ((float)rng.NextDouble() * 2f - 1f) * HalfLane * 0.78f;
                AddCrystal(new Vector3(x, 1.05f, z));
            }
        }

        /// <summary>石障数量保底（目标要求击破 N 面时）。</summary>
        public void EnsureWalls(int need)
        {
            int have = 0;
            for (int i = 0; i < hazards.Count; i++) if (hazards[i].kind == HazardKind.Wall) have++;
            int add = need - have;
            if (add <= 0) return;
            for (int i = 0; i < add; i++)
            {
                float z = SnapToSafe(25f + levelLength * (i + 1f) / (add + 1f));
                bool clash = false;
                for (int k = 0; k < hazards.Count; k++)
                    if (Mathf.Abs(hazards[k].z - z) < 14f) { clash = true; break; }
                if (clash) continue;
                SpawnWall(z);
            }
        }

        float SnapToSafe(float z)
        {
            float result = -1f;
            for (int i = 0; i < tiles.Count; i++)
            {
                float c = tiles[i][0] + tiles[i][1] * 0.4f;
                if (c >= z) { result = c; break; }
            }
            if (result < 0f && tiles.Count > 0)
            {
                var t = tiles[tiles.Count - 1];
                result = t[0] + t[1] * 0.5f;
            }
            return Mathf.Max(6f, result);
        }

        /// <summary>掉下去之后回到最近的落脚点。</summary>
        public Vector3 LastSafePoint(float z)
        {
            float best = 3f;
            for (int i = 0; i < tiles.Count; i++)
            {
                float zs = tiles[i][0], d = tiles[i][1];
                if (zs + d * 0.7f < z) best = zs + d * 0.5f;
            }
            if (best > z - 1f) best = Mathf.Max(3f, z - 8f);
            return new Vector3(0f, 0.4f, best);
        }

        public bool IsOverVoid(float z)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (z >= tiles[i][0] - 0.2f && z <= tiles[i][0] + tiles[i][1] + 0.2f) return false;
            }
            return true;
        }

        public void Tick(float t)
        {
            for (int i = 0; i < hazards.Count; i++) hazards[i].Tick(t);
            for (int i = 0; i < crystals.Count; i++)
            {
                var c = crystals[i];
                if (c.go == null || c.taken) continue;
                c.go.transform.position = c.basePos + new Vector3(0f, Mathf.Sin(t * 2f + c.phase) * 0.18f, 0f);
                c.go.transform.rotation = Quaternion.Euler(0f, t * 55f, 0f);
            }
        }

        public void Destroy()
        {
            if (root != null) Object.Destroy(root);
            hazards.Clear();
            crystals.Clear();
            tiles.Clear();
        }
    }
}
