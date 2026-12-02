using HarmonyLib;
using RimWorld;
using Verse;

namespace LeyVerde
{
    static class BlackMarket
    {
        public static bool InSession =>
            TradeSession.Active && TradeSession.trader != null &&
            TradeSession.trader.Faction != null &&
            TradeSession.trader.Faction.def == LV_DefOf.LV_BlackMarket;
    }

    // Vender producto regulado a comerciantes normales está prohibido.
    [HarmonyPatch(typeof(TradeUtility), nameof(TradeUtility.EverPlayerSellable))]
    static class Patch_EverPlayerSellable
    {
        static void Postfix(ThingDef def, ref bool __result)
        {
            if (__result && Regulation.IsRegulated(def) && !BlackMarket.InSession)
                __result = false;
        }
    }

    // Tratar con el mercado negro te vuelve sospechoso.
    [HarmonyPatch(typeof(TradeDeal), nameof(TradeDeal.TryExecute))]
    static class Patch_TradeDeal
    {
        static void Postfix(bool __result)
        {
            if (__result && BlackMarket.InSession)
                LawTracker.Instance?.NoteTrafficking();
        }
    }
}
