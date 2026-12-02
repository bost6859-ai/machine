using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace LeyVerde
{
    public class RegulationDef : Def
    {
        public List<ThingDef> plants = new List<ThingDef>();
        public List<ThingDef> items = new List<ThingDef>();
    }

    [DefOf]
    public static class LV_DefOf
    {
        public static FactionDef LV_Law;
        public static FactionDef LV_BlackMarket;
        public static ThoughtDef LV_Jailed;
        public static RegulationDef LV_Regulation;
        public static PawnKindDef Town_Guard;
        static LV_DefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(LV_DefOf)); }
    }

    public class LeyVerdeSettings : ModSettings
    {
        public int maxPlants = 20;
        public float maxKg = 2f;
        public float jailDays = 4f;
        public int fineSilver = 300;
        public float warnDays = 3f;

        public override void ExposeData()
        {
            Scribe_Values.Look(ref maxPlants, "maxPlants", 20);
            Scribe_Values.Look(ref maxKg, "maxKg", 2f);
            Scribe_Values.Look(ref jailDays, "jailDays", 4f);
            Scribe_Values.Look(ref fineSilver, "fineSilver", 300);
            Scribe_Values.Look(ref warnDays, "warnDays", 3f);
        }
    }

    public class LeyVerdeMod : Mod
    {
        public static LeyVerdeSettings S;

        public LeyVerdeMod(ModContentPack content) : base(content)
        {
            S = GetSettings<LeyVerdeSettings>();
            new Harmony("tunombre.leyverde").PatchAll();
        }

        public override string SettingsCategory() => "Ley Verde";

        public override void DoSettingsWindowContents(Rect rect)
        {
            var l = new Listing_Standard();
            l.Begin(rect);
            l.Label("Límite de plantas reguladas: " + S.maxPlants);
            S.maxPlants = (int)l.Slider(S.maxPlants, 1, 300);
            l.Label("Límite de producto regulado (kg): " + S.maxKg.ToString("F1"));
            S.maxKg = Mathf.Round(l.Slider(S.maxKg, 0.1f, 20f) * 10f) / 10f;
            l.Label("Días de aviso antes de la inspección: " + S.warnDays.ToString("F1"));
            S.warnDays = Mathf.Round(l.Slider(S.warnDays, 0.5f, 15f) * 2f) / 2f;
            l.Label("Días en la cárcel: " + S.jailDays.ToString("F1"));
            S.jailDays = Mathf.Round(l.Slider(S.jailDays, 1f, 30f) * 2f) / 2f;
            l.Label("Multa (plata): " + S.fineSilver);
            S.fineSilver = (int)(Mathf.Round(l.Slider(S.fineSilver, 0, 3000) / 50f) * 50f);
            l.End();
        }
    }

    public static class Regulation
    {
        static HashSet<ThingDef> all;

        public static bool IsRegulated(ThingDef d)
        {
            if (all == null)
            {
                all = new HashSet<ThingDef>();
                all.UnionWith(LV_DefOf.LV_Regulation.plants);
                all.UnionWith(LV_DefOf.LV_Regulation.items);
            }
            return d != null && all.Contains(d);
        }

        public static IEnumerable<Map> HomeMaps()
        {
            foreach (Map m in Find.Maps)
                if (m.IsPlayerHome) yield return m;
        }

        public static List<Plant> RegulatedCrops()
        {
            var list = new List<Plant>();
            foreach (Map m in HomeMaps())
                foreach (ThingDef def in LV_DefOf.LV_Regulation.plants)
                    foreach (Thing t in m.listerThings.ThingsOfDef(def))
                        if (t is Plant p && p.Spawned && p.IsCrop) list.Add(p);
            return list;
        }

        public static List<Thing> RegulatedItems()
        {
            var list = new List<Thing>();
            foreach (Map m in HomeMaps())
                foreach (ThingDef def in LV_DefOf.LV_Regulation.items)
                    list.AddRange(m.listerThings.ThingsOfDef(def));
            return list;
        }

        public static void Count(out int plants, out float kg)
        {
            plants = RegulatedCrops().Count;
            kg = 0f;
            foreach (Thing t in RegulatedItems())
                kg += t.def.BaseMass * t.stackCount;
        }
    }
}
