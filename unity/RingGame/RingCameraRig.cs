using UnityEngine;

namespace RingGame
{
    /// <summary>
    /// First person view. Yaw only changes when the ring actually turns, so the view never
    /// spins on its own while standing, walking, jumping or attacking.
    /// </summary>
    public class RingCameraRig : MonoBehaviour
    {
        public Transform target;
        public RingGestures gestures;

        [Header("Mode")]
        public bool firstPerson = true;

        [Header("First person")]
        public float eyeHeight = 1.58f;
        public float eyeForward = 0.12f;
        public float fixedPitch = -4f;
        public float turnSpeed = 115f;
        public float headBobAmount = 0.025f;
        public float headBobSpeed = 8.5f;

        [Header("Third person fallback")]
        public float distance = 6.4f;
        public float height = 3.2f;
        public float lookHeight = 1.6f;
        public float lookAhead = 2.5f;
        public float followSharpness = 9f;
        public LayerMask occlusionMask = ~0;

        [Header("FOV")]
        public float fovBase = 72f;
        public float fovBoost = 6f;

        [Header("Shake (position only)")]
        public float shake;
        public float shakeScale = 0.12f;

        public float Yaw { get; private set; }
        public float Pitch { get; private set; }

        Camera cam;
        float fovNow;
        float bobPhase;

        void Awake()
        {
            cam = GetComponent<Camera>();
            if (cam == null) cam = gameObject.AddComponent<Camera>();
            cam.fieldOfView = fovBase;
            fovNow = fovBase;
            Pitch = 14f;
            occlusionMask = BuildOcclusionMask();
            if (GetComponent<AudioListener>() == null && FindObjectOfType<AudioListener>() == null)
                gameObject.AddComponent<AudioListener>();
        }

        static LayerMask BuildOcclusionMask()
        {
            int mask = 0;
            foreach (var name in new[] { "CameraCollider", "Environment", "Terrain", "Level", "Collider" })
            {
                int l = LayerMask.NameToLayer(name);
                if (l >= 0) mask |= 1 << l;
            }
            return mask != 0 ? mask : ~0;
        }

        public void SnapBehind()
        {
            if (target == null) return;
            Yaw = target.eulerAngles.y;
            Pitch = 12f;
        }

        void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            bool playing = RingGameDirector.I == null || RingGameDirector.I.IsPlaying;
            float steer = gestures != null ? gestures.Steer : 0f;

            if (firstPerson) UpdateFirstPerson(dt, playing, steer);
            else UpdateThirdPerson(dt, playing, steer);

            float want = fovBase;
            if (RingGameDirector.I != null && RingGameDirector.I.Raging) want = fovBase + fovBoost;
            fovNow = Mathf.Lerp(fovNow, want, 1f - Mathf.Exp(-3f * dt));
            if (cam != null) cam.fieldOfView = fovNow;
        }

        void UpdateFirstPerson(float dt, bool playing, float steer)
        {
            if (playing)
            {
                if (gestures != null) Yaw += gestures.ConsumeYaw(turnSpeed * dt);
                if (Mathf.Abs(steer) > 0.02f) Yaw += steer * turnSpeed * dt;
            }
            Yaw = Mathf.Repeat(Yaw, 360f);

            // body always faces the way we look
            target.rotation = Quaternion.Euler(0f, Yaw, 0f);

            // gentle head bob while walking, nothing when idle
            float fwd = gestures != null ? gestures.Forward : 0f;
            if (fwd > 0.05f && playing) bobPhase += dt * headBobSpeed * Mathf.Lerp(0.6f, 1.2f, fwd);
            float bob = fwd > 0.05f ? Mathf.Sin(bobPhase) * headBobAmount * fwd : Mathf.Lerp(Mathf.Sin(bobPhase) * 0, 0f, 1f);

            Vector3 eye = target.position + Vector3.up * eyeHeight
                          + Quaternion.Euler(0f, Yaw, 0f) * Vector3.forward * eyeForward
                          + Vector3.up * bob;

            if (shake > 0.001f)
            {
                eye += Random.insideUnitSphere * shake * shakeScale;
                shake = Mathf.Max(0f, shake - dt * 3.5f);
            }
            transform.position = eye;
            transform.rotation = Quaternion.Euler(fixedPitch, Yaw, 0f);
        }

        void UpdateThirdPerson(float dt, bool playing, float steer)
        {
            if (playing)
            {
                if (Mathf.Abs(steer) > 0.05f) Yaw += steer * 110f * dt;
            }

            Quaternion rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -distance);
            Vector3 focus = target.position + Vector3.up * lookHeight;
            Vector3 desired = focus + offset + Vector3.up * (height - lookHeight);

            Vector3 dir = desired - focus;
            float dist = dir.magnitude;
            if (dist > 0.01f)
            {
                RaycastHit hit;
                if (Physics.SphereCast(focus, 0.35f, dir / dist, out hit, dist, occlusionMask, QueryTriggerInteraction.Ignore))
                    desired = focus + dir / dist * Mathf.Max(1.2f, hit.distance - 0.15f);
            }

            transform.position = Vector3.Lerp(transform.position, desired, 1f - Mathf.Exp(-followSharpness * dt));
            Vector3 lookAt = focus + rot * new Vector3(0f, 0f, lookAhead);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookAt - transform.position), 1f - Mathf.Exp(-8f * dt));

            if (shake > 0.001f)
            {
                transform.position += Random.insideUnitSphere * shake * shakeScale;
                shake = Mathf.Max(0f, shake - dt * 3.5f);
            }
        }

        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }
    }
}
