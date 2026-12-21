#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace YutArena.Online
{
    public static class OnlineLiveVerificationBuild
    {
        public static void Build()
        {
            var args = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(args, "-buildOutput");
            if (output < 0 || output + 1 >= args.Length) throw new ArgumentException("Missing build output");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = args[output + 1], target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development
            });
            if (report.summary.result != BuildResult.Succeeded) throw new InvalidOperationException("Live QA build failed: " + report.summary.result);
        }
    }
}
#endif
