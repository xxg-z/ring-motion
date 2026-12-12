using UnityEngine;

namespace RingPark
{
    /// <summary>第三人称追尾相机：平常跟在身后，标题/关卡初始界面时绕着角色慢慢转。</summary>
    public class ChaseCam : MonoBehaviour
    {
        public Transform target;
        public float distance = 6.0f;
        public float height = 3.3f;
        public float lookAhead = 7f;
        public float lookHeight = 1.25f;

        public bool orbit;
        public float orbitRadius = 9.5f;
        public float orbitHeight = 4.6f;
        public float orbitSpeed = 16f;

        public float SpeedFactor { get; set; }

        Vector3 vel;
        float orbitAngle, shake;
        Camera cam;

        void Awake() { cam = GetComponent<Camera>(); }

        public void Shake(float t) { shake = Mathf.Max(shake, t); }

        public void Snap()
        {
            if (target == null) return;
            Vector3 want = Want();
            transform.position = want;
            Vector3 look = target.position + new Vector3(0f, lookHeight, orbit ? 0f : lookAhead);
            if ((look - transform.position).sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(look - transform.position, Vector3.up);
        }

        Vector3 Want()
        {
            if (target == null) return transform.position;
            if (orbit)
            {
                float rad = orbitAngle * Mathf.Deg2Rad;
                return target.position + new Vector3(Mathf.Sin(rad) * orbitRadius, orbitHeight, -Mathf.Cos(rad) * orbitRadius);
            }
            return target.position + new Vector3(0f, height, -distance);
        }

        void LateUpdate()
        {
            if (target == null) return;
            if (orbit) orbitAngle += Time.deltaTime * orbitSpeed;

            Vector3 want = Want();
            // 简单防穿墙：从角色往相机方向射线，碰到东西就拉近
            if (!orbit)
            {
                Vector3 head = target.position + new Vector3(0f, lookHeight, 0f);
                Vector3 dir = want - head;
                float dist = dir.magnitude;
                if (dist > 0.2f)
                {
                    RaycastHit hit;
                    if (Physics.Raycast(head, dir / dist, out hit, dist, ~0, QueryTriggerInteraction.Ignore))
                        want = hit.point - dir / dist * 0.45f;
                }
            }
            transform.position = Vector3.SmoothDamp(transform.position, want, ref vel, orbit ? 0.5f : 0.11f);

            Vector3 look = target.position + new Vector3(0f, lookHeight, orbit ? 0f : lookAhead);
            Vector3 toTarget = look - transform.position;
            if (toTarget.sqrMagnitude > 0.001f)
            {
                var q = Quaternion.LookRotation(toTarget, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, q, 1f - Mathf.Exp(-(orbit ? 3.5f : 11f) * Time.deltaTime));
            }

            if (shake > 0f)
            {
                transform.position += Random.insideUnitSphere * shake * 0.45f;
                shake = Mathf.Max(0f, shake - Time.deltaTime);
            }

            if (cam != null)
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 58f + SpeedFactor * 12f, 1f - Mathf.Exp(-4f * Time.deltaTime));
        }
    }
}
