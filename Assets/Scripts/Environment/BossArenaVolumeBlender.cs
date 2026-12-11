using UnityEngine;
using UnityEngine.Rendering;

/// <summary>로컬 플레이어 또는 활성 카메라가 보스방에 있을 때만 보스 아레나 Post-Processing 볼륨을 적용합니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Volume))]
public class BossArenaVolumeBlender : MonoBehaviour
{
    private static readonly int DarkZoneWorldToLocalId = Shader.PropertyToID("_ScavengerDarkZoneWorldToLocal");
    private static readonly int DarkZoneCenterId = Shader.PropertyToID("_ScavengerDarkZoneCenter");
    private static readonly int DarkZoneHalfExtentsId = Shader.PropertyToID("_ScavengerDarkZoneHalfExtents");
    private static readonly int DarkZoneTintId = Shader.PropertyToID("_ScavengerDarkZoneTint");

    [SerializeField] private BossRoomTrigger roomTrigger;
    [SerializeField, Min(0.05f)] private float blendDuration = 0.6f;
    [SerializeField] private Color arenaShadowTint = new Color(0.025f, 0.032f, 0.048f, 1f);
    [SerializeField, Min(0.05f)] private float darkZoneFeather = 1.2f;

    private Volume _volume;
    private BoxCollider _triggerBox;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetGlobalDarkZone()
    {
        Shader.SetGlobalVector(DarkZoneHalfExtentsId, Vector4.zero);
    }

    private void Awake()
    {
        _volume = GetComponent<Volume>();
        if (_volume != null)
            _volume.weight = 0f;
    }

    private void OnEnable()
    {
        ApplyDarkZoneUniforms();
    }

    private void OnDisable()
    {
        if (_volume != null)
            _volume.weight = 0f;
        Shader.SetGlobalVector(DarkZoneHalfExtentsId, Vector4.zero);
    }

    private void LateUpdate()
    {
        ApplyDarkZoneUniforms();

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
    }

    private void ApplyDarkZoneUniforms()
    {
        if (roomTrigger == null)
            return;

        if (_triggerBox == null)
            _triggerBox = roomTrigger.GetComponent<BoxCollider>();
        if (_triggerBox == null)
            return;

        Vector3 half = _triggerBox.size * 0.5f;
        Shader.SetGlobalMatrix(DarkZoneWorldToLocalId, roomTrigger.transform.worldToLocalMatrix);
        Shader.SetGlobalVector(DarkZoneCenterId, _triggerBox.center);
        Shader.SetGlobalVector(DarkZoneHalfExtentsId, new Vector4(half.x, half.y, half.z, Mathf.Max(0.05f, darkZoneFeather)));
        Shader.SetGlobalColor(DarkZoneTintId, arenaShadowTint);
    }
}
