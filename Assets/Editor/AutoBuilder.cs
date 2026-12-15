using System;
using System.IO;
using Scavenger.Network;
using UnityEditor;
using UnityEngine;

namespace Scavenger.Editor
{
    public class AutoBuilder
    {
        // 씬 경로 정의
        private static readonly string[] ClientScenes = {
            "Assets/Scenes/LoginScene.unity",
            "Assets/Scenes/OutgameScene.unity",
            "Assets/Scenes/LoadingScene.unity",
            "Assets/Scenes/ServerBootScene.unity",
            "Assets/Scenes/IngameScene.unity"
        };

        private static readonly string[] ServerScenes = {
            "Assets/Scenes/ServerBootScene.unity",
            "Assets/Scenes/IngameScene.unity"
        };

        [MenuItem("Build/1. Build Windows Client (Dev)")]
        public static void BuildWindowsClientDev()
        {
            BuildWindowsClient(isDevelopment: true);
        }

        [MenuItem("Build/2. Build Windows Client (Release)")]
        public static void BuildWindowsClientRelease()
        {
            BuildWindowsClient(isDevelopment: false);
        }

        [MenuItem("Build/3. Build Android Client (Dev)")]
        public static void BuildAndroidClientDev()
        {
            BuildAndroidClient(isDevelopment: true, autoRun: false);
        }

        [MenuItem("Build/4. Build and Run Android Client (Dev)")]
        public static void BuildAndRunAndroidClientDev()
        {
            BuildAndroidClient(isDevelopment: true, autoRun: true);
        }

        [MenuItem("Build/5. Build Android Client (Release)")]
        public static void BuildAndroidClientRelease()
        {
            BuildAndroidClient(isDevelopment: false, autoRun: false);
        }

        [MenuItem("Build/6. Build and Run Android Client (Release)")]
        public static void BuildAndRunAndroidClientRelease()
        {
            BuildAndroidClient(isDevelopment: false, autoRun: true);
        }

        [MenuItem("Build/7. Build Linux Dedicated Server")]
        public static void BuildLinuxServer()
        {
            // 백엔드가 직접 실행할 수 있도록 상위 폴더의 ScavengerServer 안으로 바로 빌드합니다. (윈도우/맥 공통 호환을 위해 상대 경로 사용)
            string buildPath = "../ScavengerServer/LinuxServer/linuxBuild.x86_64";
            EnsureDirectoryExists(buildPath);

            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Standalone;
            EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.StandaloneLinux64;
            EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Server;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneLinux64);

            var buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = ServerScenes,
                locationPathName = buildPath,
                target = BuildTarget.StandaloneLinux64,
                subtarget = (int)StandaloneBuildSubtarget.Server, // 데디케이티드 서버로 명시
                options = BuildOptions.None
            };

            Debug.Log("[AutoBuilder] Linux Dedicated Server 빌드를 시작합니다...");
            BuildPipeline.BuildPlayer(buildPlayerOptions);
            Debug.Log("[AutoBuilder] Linux Dedicated Server 빌드 완료!");
        }

        [MenuItem("Build/8. Build ALL (Dev)")]
        public static void BuildAllDev()
        {
            Debug.Log("[AutoBuilder] 전체 Dev 자동 빌드를 시작합니다...");
            BuildWindowsClientDev();
            BuildAndroidClientDev();
            BuildLinuxServer();
            Debug.Log("[AutoBuilder] 전체 Dev 빌드가 성공적으로 끝났습니다!");
        }

        private static void BuildWindowsClient(bool isDevelopment)
        {
            if (!ValidateServerConfigForBuild(isDevelopment)) return;

            string buildPath = isDevelopment
                ? "Builds/Windows_Dev/ProjectScavenger.exe"
                : "Builds/Windows/ProjectScavenger.exe";
            EnsureDirectoryExists(buildPath);

            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Standalone;
            EditorUserBuildSettings.selectedStandaloneTarget = BuildTarget.StandaloneWindows64;
            EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Player;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64);

            var buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = ClientScenes,
                locationPathName = buildPath,
                target = BuildTarget.StandaloneWindows64,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = isDevelopment ? BuildOptions.Development : BuildOptions.None
            };

            string modeLabel = isDevelopment ? "Dev" : "Release";
            Debug.Log($"[AutoBuilder] Windows 클라이언트({modeLabel}) 빌드를 시작합니다...");
            BuildPipeline.BuildPlayer(buildPlayerOptions);
            Debug.Log($"[AutoBuilder] Windows 클라이언트({modeLabel}) 빌드 완료!");
        }

        private static void BuildAndroidClient(bool isDevelopment, bool autoRun)
        {
            if (!ValidateServerConfigForBuild(isDevelopment)) return;

            string buildPath = isDevelopment
                ? "Builds/Android_Dev/ProjectScavenger.apk"
                : "Builds/Android/ProjectScavenger.apk";
            EnsureDirectoryExists(buildPath);

            EditorUserBuildSettings.selectedBuildTargetGroup = BuildTargetGroup.Android;
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            BuildOptions options = BuildOptions.None;
            if (isDevelopment)
                options |= BuildOptions.Development;
            if (autoRun)
                options |= BuildOptions.AutoRunPlayer;

            var buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = ClientScenes,
                locationPathName = buildPath,
                target = BuildTarget.Android,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                options = options
            };

            string modeLabel = isDevelopment ? "Dev" : "Release";
            string runLabel = autoRun ? " (Build & Run)" : string.Empty;
            Debug.Log($"[AutoBuilder] Android 클라이언트({modeLabel}){runLabel} 빌드를 시작합니다...");
            BuildPipeline.BuildPlayer(buildPlayerOptions);
            Debug.Log($"[AutoBuilder] Android 클라이언트({modeLabel}){runLabel} 빌드 완료!");
        }

        // 경로의 폴더가 존재하지 않으면 생성해주는 유틸리티 함수
        private static void EnsureDirectoryExists(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private static bool ValidateServerConfigForBuild(bool isDevelopment)
        {
            string configPath = Path.Combine(Application.dataPath, "Resources", "ServerConfig.json");
            if (!File.Exists(configPath))
            {
                if (!isDevelopment)
                {
                    Debug.LogError("[AutoBuilder] Release 빌드 실패: Assets/Resources/ServerConfig.json 파일을 찾을 수 없습니다.");
                    return false;
                }

                Debug.LogWarning($"[AutoBuilder] ServerConfig.json이 없어 Dev 기본값({ServerConfigInfo.DefaultFallbackUrl})을 사용합니다.");
                return true;
            }

            var config = JsonUtility.FromJson<ServerConfigInfo>(File.ReadAllText(configPath));
            if (config == null)
            {
                Debug.LogError("[AutoBuilder] ServerConfig.json 파싱에 실패했습니다.");
                return false;
            }

            string resolvedUrl = config.ResolveServerUrl(isDevelopment);
            string modeLabel = isDevelopment ? "Dev" : "Release";

            if (!isDevelopment)
            {
                if (string.IsNullOrWhiteSpace(config.ServerUrl)
                    || !Uri.TryCreate(config.ServerUrl.Trim(), UriKind.Absolute, out Uri uri)
                    || uri.IsLoopback)
                {
                    Debug.LogError($"[AutoBuilder] Release 빌드 중단: ServerConfig.json의 ServerUrl('{config.ServerUrl}')이 운영 주소가 아닙니다.");
                    return false;
                }
            }

            Debug.Log($"[AutoBuilder] Target ServerUrl ({modeLabel}): {resolvedUrl}");
            return true;
        }

        [MenuItem("Build/7. Deploy to AWS Server")]
        public static void DeployToAWS()
        {
            LaunchWslScript("deploy.sh", "AWS 서버 배포");
        }

        [MenuItem("Build/8. Run Local Dev Server")]
        public static void RunLocalDevServer()
        {
            LaunchWslScript("run-local-dev.sh", "로컬 Develop 서버 실행");
        }

        private static void LaunchWslScript(string scriptName, string actionLabel)
        {
            string projectRoot = Path.GetDirectoryName(UnityEngine.Application.dataPath);
            string scriptDir = File.Exists(Path.Combine(projectRoot, scriptName))
                ? projectRoot
                : Directory.GetParent(projectRoot)?.FullName;

            if (string.IsNullOrEmpty(scriptDir) || !File.Exists(Path.Combine(scriptDir, scriptName)))
            {
                UnityEngine.Debug.LogError($"[AutoBuilder] {scriptName}를 찾을 수 없습니다.");
                return;
            }

            UnityEngine.Debug.Log($"[AutoBuilder] WSL을 통해 {actionLabel}을 시작합니다 ({scriptDir}/{scriptName}). 팝업되는 콘솔 창을 확인해주세요.");

            var startInfo = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "wsl",
                Arguments = $"./{scriptName}",
                WorkingDirectory = scriptDir,
                UseShellExecute = true,
            };

            System.Diagnostics.Process.Start(startInfo);
        }
    }
}
