using HarmonyLib;
using UnityEngine;

public class TraitBreastPump : TraitShackle
{
    private const int ContainerWidth = 2;
    private const int ContainerHeight = 2;

    public override bool AllowTraining => false;

    public override bool IsContainer => true;

    public override bool CanOpenContainer => true;

    public override string IDInvStyle => "crate";

    public override void OnCreate(int lv)
    {
        base.OnCreate(lv);
        EnsureContainerSize();
    }

    public override void OnSetOwner()
    {
        base.OnSetOwner();
        EnsureContainerSize();
    }

    public override void TrySetAct(ActPlan plan)
    {
        if (owner.c_lockLv > 0)
        {
            plan.TrySetAct(new AI_OpenLock
            {
                target = owner.Thing
            }, owner);
            return;
        }

        if (!owner.IsInstalled || !CanOpenContainer)
        {
            return;
        }

        plan.TrySetAct("actContainer", delegate
        {
            LayerInventory.CreateContainer(owner.Thing);
            return false;
        }, owner, CursorSystem.Container, 1);
    }

    public override void OnUninstall()
    {
        ReleaseTarget();
        base.OnUninstall();
    }

    public override void OnDie()
    {
        ReleaseTarget();
        base.OnDie();
    }

    internal void ReleaseTarget()
    {
        if (owner == null)
        {
            return;
        }

        int targetUid = owner.c_uidRefCard;
        try
        {
            Chara target = BreastPumpLogic.FindChara(targetUid);
            if (target != null && target.isRestrained)
            {
                if (target.IsAliveInCurrentZone)
                {
                    target.TryUnrestrain(force: true);
                }
                else
                {
                    target.isRestrained = false;
                }
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[BreastPump] Failed to release the restrained unit: " + exception);
        }
        finally
        {
            owner.c_uidRefCard = 0;
        }
    }

    internal void ClearTargetReference(int targetUid)
    {
        if (owner != null && owner.c_uidRefCard == targetUid)
        {
            owner.c_uidRefCard = 0;
        }
    }

    private void EnsureContainerSize()
    {
        if (owner?.things != null)
        {
            owner.things.SetSize(ContainerWidth, ContainerHeight);
        }
    }
}

[HarmonyPatch(typeof(ActRestrain), nameof(ActRestrain.CanPerform))]
internal static class BreastPumpSingleTargetPatch
{
    private static void Postfix(ActRestrain __instance, ref bool __result)
    {
        if (!__result || !(__instance.shackle is TraitBreastPump pump) || pump.owner == null)
        {
            return;
        }

        int targetUid = pump.owner.c_uidRefCard;
        if (targetUid == 0)
        {
            return;
        }

        Chara current = BreastPumpLogic.FindChara(targetUid);
        if (current == null || !current.isRestrained)
        {
            pump.owner.c_uidRefCard = 0;
            return;
        }

        __result = false;
    }
}

[HarmonyPatch(typeof(Card), nameof(Card.TryUnrestrain))]
internal static class BreastPumpUnrestrainPatch
{
    private static bool Prefix(Card __instance, bool force, out TraitBreastPump __state)
    {
        Chara target = __instance?.Chara;
        __state = target?.GetRestrainer() as TraitBreastPump
            ?? BreastPumpLogic.FindDeviceFor(target);

        // Chara.Tick calls TryUnrestrain() without force when a simulated
        // character does not consume a turn. A BreastPump restraint must
        // survive that automatic cleanup while the player is away.
        if (!force && __state != null)
        {
            return false;
        }

        return true;
    }

    private static void Postfix(Card __instance, TraitBreastPump __state)
    {
        if (__state == null || __instance == null || __instance.isRestrained)
        {
            return;
        }

        __state.ClearTargetReference(__instance.uid);
        __instance.Chara?.ChooseNewGoal();
    }
}

[HarmonyPatch(typeof(Zone), nameof(Zone.AddGlobalCharasOnActivate))]
internal static class BreastPumpZoneActivationPatch
{
    private static void Postfix()
    {
        try
        {
            if (EClass._map?.things == null)
            {
                return;
            }

            foreach (Thing thing in EClass._map.things)
            {
                if (!(thing?.trait is TraitBreastPump pump) || pump.owner == null)
                {
                    continue;
                }

                int targetUid = pump.owner.c_uidRefCard;
                if (targetUid == 0)
                {
                    continue;
                }

                Chara target = BreastPumpLogic.FindChara(targetUid);
                if (target == null || target.currentZone != EClass.pc.currentZone || !pump.owner.IsInstalled
                    || pump.owner.pos == null || !pump.owner.pos.IsValid)
                {
                    continue;
                }

                if (target.pos == null || !target.pos.Equals(pump.owner.pos.x, pump.owner.pos.z))
                {
                    target.MoveImmediate(pump.owner.pos, focus: false, cancelAI: true);
                }

                pump.Restrain(target);
                Debug.Log("[BreastPump] Restored restraint and position after zone activation for UID " + target.uid + ".");
            }
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[BreastPump] Failed to restore restraints after zone activation: " + exception);
        }
    }
}
