using System;
using System.Collections.Generic;
using System.Reflection;
using EModding.Helper.Runtime;
using HarmonyLib;
using UnityEngine;

internal static class BreastPumpEntry
{
    private const string HarmonyId = "nyaacaster.breastpump";
    private static readonly TypeInfo[] CustomTraits =
    {
        typeof(TraitBreastPump).GetTypeInfo()
    };

    private static Harmony harmony;

    public static void EScriptLoad()
    {
        if (harmony != null)
        {
            return;
        }

        try
        {
            harmony = new Harmony(HarmonyId);
            RegisterCustomTraits();
            harmony.PatchAll(Assembly.GetExecutingAssembly());
            if (EClass.game != null && EClass.game.player != null)
            {
                int migrated = BreastPumpLogic.MigrateRecipeReferences();
                if (migrated > 0)
                {
                    Debug.Log("[BreastPump] Migrated " + migrated + " legacy recipe references during script load.");
                }
            }
            Debug.Log("[BreastPump] Script entry loaded.");
        }
        catch (Exception exception)
        {
            harmony?.UnpatchSelf();
            harmony = null;
            UnregisterCustomTraits();
            Debug.LogError("[BreastPump] Script entry failed to load: " + exception);
            throw;
        }
    }

    public static void EScriptUnload()
    {
        harmony?.UnpatchSelf();
        harmony = null;
        UnregisterCustomTraits();
        Debug.Log("[BreastPump] Script entry unloaded.");
    }

    private static void RegisterCustomTraits()
    {
        foreach (TypeInfo traitType in CustomTraits)
        {
            ClearTraitCaches(traitType.Name);
            TypeQualifier.Declared.Add(traitType);
            ClassCache.modTypes.Add(traitType);
        }
    }

    private static void UnregisterCustomTraits()
    {
        foreach (TypeInfo traitType in CustomTraits)
        {
            TypeQualifier.Declared.Remove(traitType);
            ClassCache.modTypes.Remove(traitType);
            ClearTraitCaches(traitType.Name);
        }
    }

    private static void ClearTraitCaches(string name)
    {
        ClassCache.caches.dict.Remove(name);
        FieldInfo cacheField = typeof(TypeQualifier).GetField(
            "_qualifiedResults", BindingFlags.NonPublic | BindingFlags.Static);
        var qualifiedTypes = cacheField?.GetValue(null) as IDictionary<string, Type>;
        qualifiedTypes?.Remove(name);
    }
}
