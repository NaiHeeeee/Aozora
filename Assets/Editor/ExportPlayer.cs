// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Linq;
using UnityEditor;
using LumaDeck;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

internal static class ExportPlayer
{
    const string Directory = "Assets/Generated";
    const string Urp = "Packages/com.unity.render-pipelines.universal";

    static void ConfigureRenderer()
    {
        var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(Directory + "/Forward.asset");
        if (!asset)
        {
            var data = ScriptableObject.CreateInstance<UniversalRendererData>();
            ResourceReloader.ReloadAllNullIn(data, Urp);
            AssetDatabase.CreateAsset(data, Directory + "/Renderer.asset");
            asset = UniversalRenderPipelineAsset.Create(data);
            asset.supportsHDR = false;
            asset.supportsCameraOpaqueTexture = true;
            asset.supportsCameraDepthTexture = true;
            AssetDatabase.CreateAsset(asset, Directory + "/Forward.asset");
        }
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(Directory + "/Renderer.asset");
        renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(Urp + "/Runtime/Data/PostProcessData.asset");
        EditorUtility.SetDirty(renderer);
        GraphicsSettings.defaultRenderPipeline = asset;
        QualitySettings.renderPipeline = asset;
    }

    public static void Windows()
    {
        if (!AssetDatabase.IsValidFolder(Directory)) AssetDatabase.CreateFolder("Assets", "Generated");
        ConfigureRenderer();
        PlayerSettings.productName = AppIdentity.Name;
        PlayerSettings.companyName = LumaDeck.Library.ProfileName;
        PlayerSettings.SplashScreen.showUnityLogo = false;
        PlayerSettings.SplashScreen.show = false;
        PlayerSettings.usePlayerLog = true;
        EditorUserBuildSettings.development = false;
        EditorUserBuildSettings.allowDebugging = false;
        EditorUserBuildSettings.connectProfiler = false;
        EditorUserBuildSettings.waitForManagedDebugger = false;
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Aozora.png");
        if (!icon || PlayerSettings.SplashScreen.show || PlayerSettings.SplashScreen.showUnityLogo)
            throw new InvalidOperationException("Check Aozora icon and splash screen settings.");
        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        Debug.Log($"AOZORA_BUILD unity={Application.unityVersion} splash={PlayerSettings.SplashScreen.show} logo={PlayerSettings.SplashScreen.showUnityLogo} development={EditorUserBuildSettings.development} icon={icon.width}");
        PlayerSettings.bundleVersion = "1.0.0";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.defaultIsNativeResolution = false;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        const BuildTarget platform = BuildTarget.StandaloneWindows64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(platform, false);
        PlayerSettings.SetGraphicsAPIs(platform, new[] { GraphicsDeviceType.Direct3D11 });
        const string entry = Directory + "/Viewer.unity";
        if (!AssetDatabase.LoadAssetAtPath<SceneAsset>(entry))
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var camera = new GameObject(AppIdentity.ShortName, typeof(Camera));
            camera.AddComponent<LumaDeck.Viewer>();
            if (!EditorSceneManager.SaveScene(scene, entry)) throw new Exception("Cannot save startup scene");
        }
        AssetDatabase.SaveAssets();
        var args = Environment.GetCommandLineArgs();
        bool test = Array.IndexOf(args, "-lumaPreferenceTest") >= 0;
        bool portable = Array.IndexOf(args, "-lumaPortable") >= 0;
        bool withSpine = Array.IndexOf(args, "-aozoraWithSpine") >= 0;
        if (portable && test) throw new ArgumentException("Portable and PreferenceCheck are separate builds.");
        string folder = portable ? (withSpine ? "PortableSpine" : "Portable") : test ? "PreferenceCheck" : "Windows";
        var target = NamedBuildTarget.Standalone;
        var arguments = PlayerSettings.GetAdditionalCompilerArguments(target);
        // Map the compiler's CodeView paths without changing editor debugging.
        var root = System.IO.Path.GetFullPath(".").Replace(",", ",,").Replace("=", "==");
        try
        {
            PlayerSettings.SetAdditionalCompilerArguments(target, arguments.Append($"-pathmap:\"{root}=/_/Aozora\"").ToArray());
            // A separate product keeps Unity's native preferences out of the normal player's profile.
            if (test) PlayerSettings.productName = AppIdentity.TestName;
            var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { entry },
                locationPathName = $"Build/{folder}/{AppIdentity.FileName}",
                target = platform,
                options = BuildOptions.None,
                extraScriptingDefines = portable ? new[] { "LUMA_PORTABLE" }
                    : withSpine ? new[] { "AOZORA_SPINE_TESTS" } : Array.Empty<string>()
            });
            if (result.summary.result != BuildResult.Succeeded) throw new Exception(result.summary.result.ToString());
            System.IO.File.WriteAllText($"Build/{folder}/Aozora.version",
                $"Aozora Windows-x64 {(withSpine ? "Spine" : "Base")} {PlayerSettings.bundleVersion}");
        }
        finally
        {
            PlayerSettings.SetAdditionalCompilerArguments(target, arguments);
            if (test) PlayerSettings.productName = AppIdentity.Name;
        }
        Debug.Log("LUMA_BUILD_SUCCESS");
    }
}
