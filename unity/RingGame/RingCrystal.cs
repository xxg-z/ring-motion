using UnityEngine;
using Gamekit3D;

namespace RingGame
{
    /// <summary>能量水晶：靠近（挤压跑过去）自动收集，HUD 计数 +1。</summary>
    public class RingCrystal : MonoBehaviour
    {
        Vector3 basePos;
        float phase;

        public static RingCrystal Create(GameObject visual, Vector3 pos, Transform parent)
        {
            GameObject go = visual != null ? Instantiate(visual, pos, Quaternion.Euler(0, Random.Range(0f, 360f), 0), parent) : null;
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                go.transform.position = pos;
                go.transform.localScale = new Vector3(0.45f, 0.8f, 0.45f);
            }
            go.name = "能量水晶";

            // 去掉 3D Game Kit 原本的库存脚本，避免和自制收集逻辑打架
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb != null && !(mb is RingCrystal)) Destroy(mb);
            }
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) Destroy(col);

            var trigger = go.AddComponent<SphereCollider>();
            trigger.isTrigger = true;
            trigger.radius = 1.4f;
            var rc = go.AddComponent<RingCrystal>();
            rc.basePos = go.transform.position;
            rc.phase = Random.value * 6.28f;
            return rc;
        }

        void Update()
        {
            transform.Rotate(0f, 70f * Time.deltaTime, 0f, Space.World);
            transform.position = basePos + Vector3.up * Mathf.Sin(Time.time * 2.2f + phase) * 0.18f;
        }

        void OnTriggerEnter(Collider other)
        {
            var pc = other.GetComponentInParent<PlayerController>();
            if (pc == null) return;
            if (RingGameDirector.I != null) RingGameDirector.I.CollectCrystal(this);
        }
    }
}
