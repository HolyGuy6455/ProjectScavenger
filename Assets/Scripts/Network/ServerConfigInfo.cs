using UnityEngine;

namespace Scavenger.Network
{
    [System.Serializable]
    public class ServerConfigInfo
    {
        public const string DefaultFallbackUrl = "http://localhost:5000";

        public string ServerUrl;
        public string DevServerUrl;

        public static bool UseDevServerUrl
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return true;
#else
                return false;
#endif
            }
        }

        public string ResolveServerUrl(bool useDevUrl)
        {
            if (useDevUrl && !string.IsNullOrWhiteSpace(DevServerUrl))
            {
                return DevServerUrl.Trim();
            }

            if (!string.IsNullOrWhiteSpace(ServerUrl))
            {
                return ServerUrl.Trim();
            }

            return DefaultFallbackUrl;
        }

        public static string LoadServerUrl()
        {
            var textAsset = Resources.Load<TextAsset>("ServerConfig");
            if (textAsset == null)
            {
                Debug.LogWarning($"[Auth] ServerConfig.json 파일을 찾을 수 없어 기본값({DefaultFallbackUrl})을 사용합니다.");
                return DefaultFallbackUrl;
            }

            var config = JsonUtility.FromJson<ServerConfigInfo>(textAsset.text);
            return config != null ? config.ResolveServerUrl(UseDevServerUrl) : DefaultFallbackUrl;
        }
    }
}
