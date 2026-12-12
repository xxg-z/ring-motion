using UnityEngine;

namespace RingPark
{
    /// <summary>
    /// 资源调色板：把 3D Game Kit 的模型/动作/环境预置体集中引用起来，
    /// 由 Editor 脚本（RingPark/Setup）自动生成到 Resources 下，
    /// 运行期用 Resources.Load 取，避免复制预制体、也避免 Resources 里散落一堆 Kit 资源。
    /// </summary>
    [CreateAssetMenu(fileName = "ParkourPalette", menuName = "RingPark/Palette")]
    public class ParkourPalette : ScriptableObject
    {
        [Header("角色")]
        public GameObject ellenModel;      // Ellen.fbx 直接实例化（只有骨骼+蒙皮，没有 Kit 的玩法脚本）
        public Avatar ellenAvatar;

        [Header("动作（Humanoid）")]
        public AnimationClip clipRun;
        public AnimationClip clipIdle;
        public AnimationClip clipJump;
        public AnimationClip clipLand;
        public AnimationClip clipDeath;
        public AnimationClip clipHit;

        [Header("跑道地块")]
        public GameObject[] groundTiles;

        [Header("路旁装饰")]
        public GameObject[] vegetation;
        public GameObject[] props;
        public GameObject[] rocks;

        [Header("玩法件")]
        public GameObject crystalPrefab;
        public GameObject boxPrefab;       // 可击破石障
        public GameObject hurdlePrefab;    // 需要跳过去的矮石
        public GameObject gatePrefab;      // 终点门

        [Header("环境")]
        public GameObject skyboxPrefab;
        public GameObject cloudsPrefab;
        public GameObject distantTerrainPrefab;
        public GameObject firefliesPrefab;
        public GameObject dustPrefab;
        public GameObject butterflyPrefab;
    }
}
