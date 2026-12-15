using UnityEngine;

/// Runtime render settings for the upgraded apartment look (built-in pipeline).
public class RenderQuality : MonoBehaviour
{
    void Awake()
    {
        QualitySettings.antiAliasing = 4;
        QualitySettings.pixelLightCount = 10;
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowResolution = ShadowResolution.VeryHigh;
        QualitySettings.shadowDistance = 30f;
        QualitySettings.shadowCascades = 2;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.vSyncCount = 1;
    }
}
