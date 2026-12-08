using UnityEngine;
using UnityEngine.Rendering;

/// <summary>로컬 플레이어 또는 활성 카메라가 보스방에 있을 때만 보스 아레나 Post-Processing 볼륨을 적용합니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Volume))]
public class BossArenaVolumeBlender : MonoBehaviour
{
    private static readonly int ShadowTintId = Shader.PropertyToID("_ScavengerShadowTint");

    [SerializeField] private BossRoomTrigger roomTrigger;
    [SerializeField, Min(0.05f)] private float blendDuration = 0.6f;
    [SerializeField] private Color arenaShadowTint = new Color(0.025f, 0.032f, 0.048f, 1f);

    private Volume _volume;

    private void Awake()
    {
        _volume = GetComponent<Volume>();
        if (_volume != null)
            _volume.weight = 0f;
    }

    private void OnDisable()
    {
        if (_volume != null)
            _volume.weight = 0f;
    }

    private void LateUpdate()
    {
        if (_volume == null || roomTrigger == null)
            return;

        bool inside = roomTrigger.IsLocalPlayerInside;
        if (!inside)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 camPos = cam.transform.position;
                Vector3 camProbe = new Vector3(camPos.x, roomTrigger.transform.position.y + 1f, camPos.z);
                inside = roomTrigger.ContainsPoint(camProbe);
            }
        }

        float targetWeight = inside ? 1f : 0f;
        _volume.weight = Mathf.MoveTowards(_volume.weight, targetWeight, Time.unscaledDeltaTime / blendDuration);

        if (_volume.weight > 0.0001f)
        {
            // StageVisualEnvironment.Update()가 매 프레임 기본 섀도우 틴트를 먼저 기록한 뒤 보스방 비율만큼 어둡게 덮어씁니다.
            Color baseTint = Shader.GetGlobalColor(ShadowTintId);
            Shader.SetGlobalColor(ShadowTintId, Color.Lerp(baseTint, arenaShadowTint, _volume.weight));
        }
    }
}
