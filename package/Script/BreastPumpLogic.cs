using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

internal static class BreastPumpLogic
{
    private const string LastSettlementKey = "BreastPump.LastSettlement";
    private const int BreedingPolicyId = 2827;
    private const int ProbabilityBase = 2500;
    private const string RecipeId = "990008";

    internal static Chara FindChara(int uid)
    {
        if (uid == 0)
        {
            return null;
        }

        Chara local = EClass._map?.charas?.FirstOrDefault(chara => chara.uid == uid);
        if (local != null)
        {
            return local;
        }

        return EClass.game?.cards?.globalCharas?.Values?.FirstOrDefault(chara => chara.uid == uid);
    }

    internal static TraitBreastPump FindDeviceFor(Chara target)
    {
        if (target == null)
        {
            return null;
        }

        TraitBreastPump nearby = target.pos?.FindThing<TraitBreastPump>();
        if (nearby?.owner?.c_uidRefCard == target.uid)
        {
            return nearby;
        }

        return EClass._map?.things?
            .Select(thing => thing.trait as TraitBreastPump)
            .FirstOrDefault(pump => pump?.owner?.c_uidRefCard == target.uid);
    }

    internal static bool IsLinkedTarget(TraitBreastPump pump, out Chara target)
    {
        target = null;
        if (pump?.owner == null || pump.owner.c_uidRefCard == 0)
        {
            return false;
        }

        target = FindChara(pump.owner.c_uidRefCard);
        if (target == null || !target.isRestrained || !target.IsAliveInCurrentZone
            || !target.IsPCFaction || target.pos == null || pump.owner.pos == null
            || !target.pos.Equals(pump.owner.pos.x, pump.owner.pos.z))
        {
            target = null;
            return false;
        }

        return true;
    }

    internal static void Settle(FactionBranch branch, VirtualDate date)
    {
        if (branch?.owner == null || branch.owner != EClass._zone || !branch.owner.IsPCFaction
            || EClass._map == null || !IsSettlementHour(date.hour))
        {
            return;
        }

        int settlementTime = date.GetRaw();
        TraitBreastPump[] pumps = EClass._map.things
            .Where(thing => thing.IsInstalled && thing.trait is TraitBreastPump)
            .Select(thing => (TraitBreastPump)thing.trait)
            .ToArray();

        foreach (TraitBreastPump pump in pumps)
        {
            SettlePump(branch, pump, settlementTime);
        }
    }

    internal static void RestockPetMerchant(Trait merchant)
    {
        if (merchant?.owner == null || merchant.owner.id != "merchant_pet")
        {
            return;
        }

        Thing chest = merchant.owner.things.Find("chest_merchant");
        if (chest == null || chest.things.Any(IsRecipeBook))
        {
            return;
        }

        Thing book = ThingGen.CreateRecipe(RecipeId);
        if (book == null)
        {
            return;
        }

        chest.AddThing(book, tryStack: false);
        if (book.parent != chest)
        {
            book.Destroy();
            Debug.LogError("[BreastPump] Could not add the recipe book to the animal tamer's stock.");
        }
    }

    internal static bool IsRecipeBook(Thing thing)
    {
        return thing != null && thing.id == "rp_random" && thing.GetStr(53) == RecipeId;
    }

    internal static bool IsSettlementHour(int hour)
    {
        return hour == 0 || hour == 6 || hour == 12 || hour == 18;
    }

    private static void SettlePump(FactionBranch branch, TraitBreastPump pump, int settlementTime)
    {
        if (pump?.owner == null || !pump.owner.IsInstalled || pump.owner.pos == null)
        {
            return;
        }

        if (!IsLinkedTarget(pump, out Chara target))
        {
            int staleTargetUid = pump.owner.c_uidRefCard;
            Chara staleTarget = FindChara(staleTargetUid);
            if (staleTarget != null && staleTarget.isRestrained)
            {
                if (staleTarget.IsAliveInCurrentZone)
                {
                    staleTarget.TryUnrestrain(force: true);
                }
                else
                {
                    staleTarget.isRestrained = false;
                }
            }
            pump.owner.c_uidRefCard = 0;
            return;
        }

        if (pump.owner.GetInt(LastSettlementKey) == settlementTime)
        {
            return;
        }
        pump.owner.SetInt(LastSettlementKey, (int)settlementTime);

        int policyLevel = branch.Evalue(BreedingPolicyId);
        int randomUpperBound = ProbabilityBase - (int)Math.Floor(Math.Sqrt(policyLevel * 100.0));
        if (target.race.breeder < EClass.rnd(randomUpperBound))
        {
            return;
        }

        Thing milk = target.MakeMilk(effect: false, num: 1, addToZone: false);
        StoreMilk(pump, milk);
    }

    private static void StoreMilk(TraitBreastPump pump, Thing milk)
    {
        if (pump?.owner == null || milk == null)
        {
            return;
        }

        try
        {
            if (!pump.owner.things.IsFull(milk, recursive: false, tryStack: true))
            {
                Thing stored = pump.owner.AddThing(milk);
                if (stored?.parent == pump.owner)
                {
                    return;
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogError("[BreastPump] Could not store milk in the container: " + exception);
        }

        if (EClass._zone != null && pump.owner.pos != null)
        {
            EClass._zone.AddCard(milk, pump.owner.pos);
        }
    }
}

[HarmonyPatch(typeof(FactionBranch), nameof(FactionBranch.OnSimulateHour))]
internal static class BreastPumpSettlementPatch
{
    private static void Postfix(FactionBranch __instance, VirtualDate date)
    {
        try
        {
            BreastPumpLogic.Settle(__instance, date);
        }
        catch (Exception exception)
        {
            Debug.LogError("[BreastPump] Hourly milk settlement failed: " + exception);
        }
    }
}

[HarmonyPatch(typeof(Trait), nameof(Trait.OnBarter))]
internal static class BreastPumpMerchantRestockPatch
{
    private static void Prefix(Trait __instance, out bool __state)
    {
        __state = false;
        if (__instance?.owner == null || __instance.owner.id != "merchant_pet" || EClass.world == null)
        {
            return;
        }

        __state = EClass.world.date.IsExpired(__instance.owner.c_dateStockExpire)
            && !(__instance.RestockDay < 0 && __instance.owner.isRestocking);
    }

    private static void Postfix(Trait __instance, bool __state)
    {
        if (!__state)
        {
            return;
        }

        try
        {
            BreastPumpLogic.RestockPetMerchant(__instance);
        }
        catch (Exception exception)
        {
            Debug.LogError("[BreastPump] Could not restock the animal tamer's recipe book: " + exception);
        }
    }
}

[HarmonyPatch(typeof(Thing), nameof(Thing.GetPrice), new[]
{
    typeof(CurrencyType), typeof(bool), typeof(PriceType), typeof(Chara)
})]
internal static class BreastPumpRecipePricePatch
{
    private static void Postfix(Thing __instance, bool sell, ref int __result)
    {
        if (sell || !BreastPumpLogic.IsRecipeBook(__instance))
        {
            return;
        }

        ShopTransaction transaction = ShopTransaction.current;
        if (transaction?.trader?.Chara?.id == "merchant_pet")
        {
            __result = 100;
        }
    }
}

[HarmonyPatch(typeof(ShopTransaction), nameof(ShopTransaction.GetPrice), new[]
{
    typeof(Thing), typeof(int), typeof(bool)
})]
internal static class BreastPumpShopQuotePatch
{
    private static void Postfix(ShopTransaction __instance, Thing t, int n, bool sell, ref int __result)
    {
        if (!sell && n > 0 && __instance?.trader?.Chara?.id == "merchant_pet"
            && BreastPumpLogic.IsRecipeBook(t))
        {
            __result = (int)Math.Min(int.MaxValue, (long)n * 100L);
        }
    }
}
