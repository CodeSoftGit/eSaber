using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using IPA;
using IPA.Loader;
using UnityEngine;
using IpaLogger = IPA.Logging.Logger;

namespace eSaber;

[Plugin(RuntimeOptions.DynamicInit)]
internal class Plugin
{
    internal static IpaLogger Log { get; private set; } = null!;
    private Harmony? _harmony;

    // Methods with [Init] are called when the plugin is first loaded by IPA.
    // All the parameters are provided by IPA and are optional.
    // The constructor is called before any method with [Init]. Only use [Init] with one constructor.
    [Init]
    public Plugin(IpaLogger ipaLogger, PluginMetadata pluginMetadata)
    {
        Log = ipaLogger;
        Log.Info($"{pluginMetadata.Name} {pluginMetadata.HVersion} initialized.");
    }
        
    [OnStart]
    public void OnApplicationStart()
    {
        Log.Debug("OnApplicationStart");

        try
        {
            _harmony = new Harmony("com.codesoft.esaber");
            _harmony.PatchAll();
            Log.Info("Harmony patches applied.");
        }
        catch (Exception ex)
        {
            Log.Critical($"Failed to apply Harmony patches: {ex}");
        }
    }

    [OnExit]
    public void OnApplicationQuit()
    {
        Log.Debug("OnApplicationQuit");
        try
        {
            _harmony?.UnpatchSelf();
            Log.Info("Harmony patches removed.");
        }
        catch (Exception ex)
        {
            Log.Warn($"Failed to unpatch Harmony: {ex}");
        }
    }
}

// Harmony patch for MenuEnvironmentManager.ShowEnvironmentType
[HarmonyPatch(typeof(MenuEnvironmentManager))]
[HarmonyPatch("ShowEnvironmentType")]
static class Patch_MenuEnvironmentManager
{
    // cached reflection info
    static readonly FieldInfo? _dataField;
    static readonly Type? _menuEnvObjectType;
    static readonly PropertyInfo? _wrapperProp;

    static Patch_MenuEnvironmentManager()
    {
        try
        {
            _dataField = typeof(MenuEnvironmentManager).GetField("_data", BindingFlags.NonPublic | BindingFlags.Instance);

            _menuEnvObjectType = typeof(MenuEnvironmentManager)
                .GetNestedTypes(BindingFlags.NonPublic | BindingFlags.Public)
                .FirstOrDefault(t => t.Name.IndexOf("MenuEnvironmentObjects", StringComparison.OrdinalIgnoreCase) >= 0);

            if (_menuEnvObjectType != null)
            {
                _wrapperProp = _menuEnvObjectType.GetProperty("wrapper", BindingFlags.Public | BindingFlags.Instance);
            }
            else
            {
                _wrapperProp = null;
                Plugin.Log.Warn("Patch_MenuEnvironmentManager: could not find MenuEnvironmentObjects nested type.");
            }
        }
        catch (Exception ex)
        {
            Plugin.Log.Warn($"Patch_MenuEnvironmentManager static ctor failed: {ex}");
            _dataField = null;
            _menuEnvObjectType = null;
            _wrapperProp = null;
        }
    }

    // Postfix runs after ShowEnvironmentType executes
    static void Postfix(MenuEnvironmentManager __instance, MenuEnvironmentManager.MenuEnvironmentType menuEnvironmentType)
    {
        if (menuEnvironmentType != MenuEnvironmentManager.MenuEnvironmentType.Default)
            return;

        if (_dataField == null || _menuEnvObjectType == null || _wrapperProp == null)
        {
            Plugin.Log.Warn("Patch_MenuEnvironmentManager: reflection info missing, cannot disable BatLogo.");
            return;
        }

        var dataArray = _dataField.GetValue(__instance) as Array;
        if (dataArray == null)
            return;

        foreach (var menuEnvObj in dataArray)
        {
            try
            {
                var wrapper = _wrapperProp.GetValue(menuEnvObj) as GameObject;
                if (wrapper == null)
                    continue;

                // If the actual path differs, change "Logo/BatLogo" here
                var batLogo = wrapper.transform.Find("Logo/BatLogo");
                if (batLogo != null)
                {
                    batLogo.gameObject.SetActive(false);
                    Plugin.Log.Info("Patch_MenuEnvironmentManager: disabled BatLogo.");
                    break; // done
                }
            }
            catch (Exception ex)
            {
                // keep going if one element fails
                Plugin.Log.Warn($"Patch_MenuEnvironmentManager: error while processing wrapper: {ex}");
            }
        }
    }
}
